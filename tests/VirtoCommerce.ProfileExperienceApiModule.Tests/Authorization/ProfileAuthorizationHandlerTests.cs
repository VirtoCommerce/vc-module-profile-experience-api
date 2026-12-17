using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Moq;
using VirtoCommerce.CustomerModule.Core;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Organization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Vendor;
using VirtoCommerce.ProfileExperienceApiModule.Data.Authorization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models;
using VirtoCommerce.ProfileExperienceApiModule.Data.Queries;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Authorization
{
    public class ProfileAuthorizationHandlerTests
    {
        private const string UserId = "user-1";
        private const string ContactId = "contact-1";
        private const string OrgId = "org-1";
        private const string OtherUserId = "user-2";
        private const string OtherContactId = "contact-2";

        private readonly Mock<IMemberService> _memberServiceMock = new();
        private readonly Mock<IOrganizationMembershipSearchService> _membershipSearchServiceMock = new();
        private readonly Mock<UserManager<ApplicationUser>> _userManagerMock;

        public ProfileAuthorizationHandlerTests()
        {
            ClaimsPrincipalExtensions.UserIdClaimTypes = [ClaimTypes.NameIdentifier];

            _userManagerMock = new Mock<UserManager<ApplicationUser>>(
                new Mock<IUserStore<ApplicationUser>>().Object, null, null, null, null, null, null, null, null);

            _memberServiceMock
                .Setup(x => x.GetByIdAsync(UserId, MemberResponseGroup.Default.ToString()))
                .ReturnsAsync((Member)null);

            _userManagerMock
                .Setup(x => x.FindByIdAsync(UserId))
                .ReturnsAsync(new ApplicationUser { Id = UserId, MemberId = ContactId });

            // No membership overrides unless a test sets one up
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult { Results = [] });
        }

        [Theory]
        [InlineData(ModuleConstants.MembershipStatuses.Invited)]
        [InlineData(ModuleConstants.MembershipStatuses.Rejected)]
        [InlineData(ModuleConstants.MembershipStatuses.Deleted)]
        public async Task ContactAggregate_TargetNotActiveMember_Fails(string targetStatus)
        {
            // Arrange — inviting, rejecting or removing a contact leaves the org in Contact.Organizations
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupTargetContactWithAccount();
            SetupTargetMembership(targetStatus);

            // Act
            var authContext = await HandleAsync(BuildContactResource(OtherContactId), OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task ContactAggregate_TargetApprovedMember_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupTargetContactWithAccount();
            SetupTargetMembership(ModuleConstants.MembershipStatuses.Approved);

            // Act
            var authContext = await HandleAsync(BuildContactResource(OtherContactId), OrgClaim(OrgId));

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task ContactAggregate_CallerRemovedFromOrganization_Fails()
        {
            // Arrange — the caller's own membership was deleted, the org stays in Contact.Organizations
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupMembership(new OrganizationMembership { UserId = UserId, OrganizationId = OrgId, Status = ModuleConstants.MembershipStatuses.Deleted });
            SetupTargetContactWithAccount();
            SetupTargetMembership(ModuleConstants.MembershipStatuses.Approved);

            // Act
            var authContext = await HandleAsync(BuildContactResource(OtherContactId), OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateMemberAddresses_InvitedTarget_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupTargetContactWithAccount();
            SetupTargetMembership(ModuleConstants.MembershipStatuses.Invited);

            // Act
            var authContext = await HandleAsync(new UpdateMemberAddressesCommand(OtherContactId, []), OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UnlockContact_LockedApprovedTarget_Succeeds()
        {
            // Arrange — a locked member is still managed by the organization
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupTargetContactWithAccount();
            SetupTargetMembership(ModuleConstants.MembershipStatuses.Approved, isLocked: true);

            // Act
            var authContext = await HandleAsync(new UnlockOrganizationContactCommand { MemberId = OtherContactId }, OrgClaim(OrgId), OrgEditClaim());

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task RevokeInvite_PendingInvitee_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupTargetContactWithAccount();
            SetupTargetMembership(ModuleConstants.MembershipStatuses.Invited);

            // Act
            var authContext = await HandleAsync(new RevokeOrganizationInviteCommand { MemberId = OtherContactId }, OrgClaim(OrgId), OrgEditClaim());

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task RevokeInvite_ApprovedMember_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupTargetContactWithAccount();
            SetupTargetMembership(ModuleConstants.MembershipStatuses.Approved);

            // Act
            var authContext = await HandleAsync(new RevokeOrganizationInviteCommand { MemberId = OtherContactId }, OrgClaim(OrgId), OrgEditClaim());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task InviteUser_CallerRemovedFromOrganization_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupMembership(new OrganizationMembership { UserId = UserId, OrganizationId = OrgId, Status = ModuleConstants.MembershipStatuses.Deleted });
            _userManagerMock.Setup(x => x.FindByIdAsync(UserId)).ReturnsAsync(new ApplicationUser { Id = UserId, MemberId = ContactId, StoreId = "store-1" });

            // Act
            var authContext = await HandleAsync(new InviteUserCommand { StoreId = "store-1", OrganizationId = OrgId }, InviteClaim());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task InviteUser_OrganizationOtherThanCurrent_Fails()
        {
            // Arrange — the caller is listed in both organizations, the token's permission belongs to the current one
            const string otherOrg = "org-2";
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId, otherOrg] });
            _userManagerMock.Setup(x => x.FindByIdAsync(UserId)).ReturnsAsync(new ApplicationUser { Id = UserId, MemberId = ContactId, StoreId = "store-1" });

            // Act
            var authContext = await HandleAsync(new InviteUserCommand { StoreId = "store-1", OrganizationId = otherOrg }, OrgClaim(OrgId), InviteClaim());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task RemoveMember_OrganizationOtherThanCurrent_Fails()
        {
            // Arrange
            const string otherOrg = "org-2";
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId, otherOrg] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [otherOrg] });

            // Act
            var authContext = await HandleAsync(new RemoveMemberFromOrganizationCommand { ContactId = OtherContactId, OrganizationId = otherOrg }, OrgClaim(OrgId), OrgEditClaim());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateOrganizationAddresses_MemberAddsNewAddress_Succeeds()
        {
            // Arrange — the storefront saves checkout addresses of every buyer to the organization address book
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupOrganizationWithAddress("existing-key");
            var command = new UpdateMemberAddressesCommand(OrgId, [new Address { Line1 = "New" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId));

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateOrganizationAddresses_MemberChangesExistingAddress_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupOrganizationWithAddress("existing-key");
            var command = new UpdateMemberAddressesCommand(OrgId, [new Address { Key = "existing-key", Line1 = "Changed" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateOrganizationAddresses_MaintainerChangesExistingAddress_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupOrganizationWithAddress("existing-key");
            var command = new UpdateMemberAddressesCommand(OrgId, [new Address { Key = "existing-key", Line1 = "Changed" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId), OrgEditClaim());

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateOrganizationAddresses_AddressEditPermission_ChangesExistingAddress()
        {
            // Arrange — xapi:my_organization:address:edit manages the current organization's address book
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupOrganizationWithAddress("existing-key");
            var command = new UpdateMemberAddressesCommand(OrgId, [new Address { Key = "existing-key", Line1 = "Changed" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId), AddressEditClaim());

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task DeleteOrganizationAddresses_AddressEditPermission_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupOrganizationWithAddress("existing-key");
            var command = new DeleteMemberAddressesCommand(OrgId, [new Address { Key = "existing-key" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId), AddressEditClaim());

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task DeleteOrganizationAddresses_AddressEditPermission_OtherOrganization_Fails()
        {
            // Arrange — the permission applies to the token's current organization only
            const string otherOrg = "org-2";
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId, otherOrg] });
            _memberServiceMock
                .Setup(x => x.GetByIdAsync(otherOrg, MemberResponseGroup.WithAddresses.ToString()))
                .ReturnsAsync(new Organization { Id = otherOrg, Addresses = [new Address { Key = "existing-key" }] });
            var command = new DeleteMemberAddressesCommand(otherOrg, [new Address { Key = "existing-key" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId), AddressEditClaim());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateColleagueAddresses_AddressEditPermission_Fails()
        {
            // Arrange — the address permission covers the organization address book, not colleagues' personal addresses
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            _memberServiceMock
                .Setup(x => x.GetByIdAsync(OtherContactId, MemberResponseGroup.WithAddresses.ToString()))
                .ReturnsAsync(new Contact { Id = OtherContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId] });
            var command = new UpdateMemberAddressesCommand(OtherContactId, [new Address { Line1 = "New" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId), AddressEditClaim());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task DeleteOrganizationAddresses_MemberWithoutPermission_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupOrganizationWithAddress("existing-key");
            var command = new DeleteMemberAddressesCommand(OrgId, [new Address { Key = "existing-key" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateColleagueAddresses_WithoutPermission_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            _memberServiceMock
                .Setup(x => x.GetByIdAsync(OtherContactId, MemberResponseGroup.WithAddresses.ToString()))
                .ReturnsAsync(new Contact { Id = OtherContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId] });
            var command = new UpdateMemberAddressesCommand(OtherContactId, [new Address { Line1 = "New" }]);

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task Vendor_RealVendor_Anonymous_Succeeds()
        {
            // Arrange
            SetupCurrentContact(null);

            // Act
            var authContext = await HandleAsync(new VendorAggregate { Member = new Vendor { Id = "vendor-1" } });

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task Vendor_WrapsOtherContact_Anonymous_Fails()
        {
            // Arrange
            SetupCurrentContact(null);

            // Act
            var authContext = await HandleAsync(new VendorAggregate { Member = new Contact { Id = OtherContactId, Organizations = [OrgId] } });

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task Vendor_WrapsOwnContact_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });

            // Act
            var authContext = await HandleAsync(new VendorAggregate { Member = new Contact { Id = ContactId } });

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task Vendor_WrapsForeignOrganization_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });

            // Act
            var authContext = await HandleAsync(new VendorAggregate { Member = new Organization { Id = "foreign-org" } });

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task OrganizationAggregate_ApprovedNoOverride_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId], Status = ModuleConstants.MembershipStatuses.Approved });
            SetupMembership(null);

            // Act
            var authContext = await HandleAsync(BuildOrganizationResource());

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task OrganizationAggregate_GloballyRejected_NoMembershipOverride_Fails()
        {
            // Arrange — the contact was invited/added to the org but rejected/removed globally; no per-org
            // override exists, so the global Rejected status must block access to the org's data.
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId], Status = ModuleConstants.MembershipStatuses.Rejected });
            SetupMembership(null);

            // Act
            var authContext = await HandleAsync(BuildOrganizationResource());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task OrganizationAggregate_MembershipOverrideApproved_SucceedsDespiteGlobalRejected()
        {
            // Arrange — a per-org Approved override wins over the globally Rejected contact status.
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId], Status = ModuleConstants.MembershipStatuses.Rejected });
            SetupMembership(new OrganizationMembership { OrganizationId = OrgId, Status = ModuleConstants.MembershipStatuses.Approved });

            // Act
            var authContext = await HandleAsync(BuildOrganizationResource());

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task OrganizationAggregate_LockedMembership_Fails()
        {
            // Arrange — locked membership blocks access regardless of the (otherwise fine) effective status.
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId], Status = ModuleConstants.MembershipStatuses.Approved });
            SetupMembership(new OrganizationMembership { OrganizationId = OrgId, Status = ModuleConstants.MembershipStatuses.Approved, IsLocked = true });

            // Act
            var authContext = await HandleAsync(BuildOrganizationResource());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task OrganizationAggregate_NotMemberOfOrganization_Fails_WithoutQueryingMemberships()
        {
            // Arrange — the contact was never added to this org's Organizations list at all.
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [], Status = ModuleConstants.MembershipStatuses.Approved });

            // Act
            var authContext = await HandleAsync(BuildOrganizationResource());

            // Assert
            Assert.False(authContext.HasSucceeded);
            _membershipSearchServiceMock.Verify(
                x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()),
                Times.Never);
        }

        [Fact]
        public async Task UpdateContact_Self_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            var command = new UpdateContactCommand { Id = ContactId };

            // Act
            var authContext = await HandleAsync(command);

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        // VCST-6974 #5: editing another member's contact requires the org-edit permission.
        [Fact]
        public async Task UpdateContact_OtherMemberOfCurrentOrg_WithoutOrgEditPermission_Fails()
        {
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId] });
            var command = new UpdateContactCommand { Id = OtherContactId };

            var authContext = await HandleAsync(command, OrgClaim(OrgId));

            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateContact_OtherMemberOfCurrentOrg_WithOrgEditPermission_Succeeds()
        {
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId] });
            var command = new UpdateContactCommand { Id = OtherContactId };

            var authContext = await HandleAsync(command, OrgClaim(OrgId), OrgEditClaim());

            Assert.True(authContext.HasSucceeded);
        }

        // VCST-6974 #9: sharing some OTHER organization is not enough; only the current organization counts.
        [Fact]
        public async Task UpdateContact_OtherMemberSharesDifferentOrg_WithOrgEditPermission_Fails()
        {
            const string otherOrg = "org-2";
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId, otherOrg] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [otherOrg] });
            var command = new UpdateContactCommand { Id = OtherContactId };

            // current organization is OrgId, but the target is only in otherOrg
            var authContext = await HandleAsync(command, OrgClaim(OrgId), OrgEditClaim());

            Assert.False(authContext.HasSucceeded);
        }

        // VCST-6974 #10: removing a member uses the caller's current organization, not an org from the input.
        [Fact]
        public async Task RemoveMember_CallerNotMemberOfTargetOrganization_Fails()
        {
            // The caller shares OrgId with the target but is NOT a member of the target organization ("foreign-org"),
            // so the caller must not be able to remove the target from that foreign organization (VCST-6974 #10).
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId, "foreign-org"] });
            var command = new RemoveMemberFromOrganizationCommand { ContactId = OtherContactId, OrganizationId = "foreign-org" };

            var authContext = await HandleAsync(command, OrgClaim(OrgId), OrgEditClaim());

            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task RemoveMember_EmptyOrganizationId_Fails()
        {
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId] });
            var command = new RemoveMemberFromOrganizationCommand { ContactId = OtherContactId, OrganizationId = null };

            var authContext = await HandleAsync(command, OrgClaim(OrgId), OrgEditClaim());

            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task RemoveMember_CallerAndTargetInOrganization_Succeeds()
        {
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId] });
            var command = new RemoveMemberFromOrganizationCommand { ContactId = OtherContactId, OrganizationId = OrgId };

            var authContext = await HandleAsync(command, OrgClaim(OrgId), OrgEditClaim());

            Assert.True(authContext.HasSucceeded);
        }

        // VCST-6974 #6: an invitation without an organization id no longer bypasses the resource check.
        [Fact]
        public async Task InviteUser_WithoutOrganizationId_Fails()
        {
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            _userManagerMock.Setup(x => x.FindByIdAsync(UserId)).ReturnsAsync(new ApplicationUser { Id = UserId, MemberId = ContactId, StoreId = "store-1" });
            var command = new InviteUserCommand { StoreId = "store-1", OrganizationId = null };

            var authContext = await HandleAsync(command, OrgClaim(OrgId), InviteClaim());

            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task InviteUser_ToOwnOrganization_Succeeds()
        {
            // The invite permission in the token belongs to its current organization, so invites go to that organization (VCST-7207)
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            _userManagerMock.Setup(x => x.FindByIdAsync(UserId)).ReturnsAsync(new ApplicationUser { Id = UserId, MemberId = ContactId, StoreId = "store-1" });
            var command = new InviteUserCommand { StoreId = "store-1", OrganizationId = OrgId };

            var authContext = await HandleAsync(command, OrgClaim(OrgId), InviteClaim());

            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task InviteUser_ToOrganizationCallerIsNotMemberOf_Fails()
        {
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            _userManagerMock.Setup(x => x.FindByIdAsync(UserId)).ReturnsAsync(new ApplicationUser { Id = UserId, MemberId = ContactId, StoreId = "store-1" });
            var command = new InviteUserCommand { StoreId = "store-1", OrganizationId = "foreign-org" };

            var authContext = await HandleAsync(command, InviteClaim());

            Assert.False(authContext.HasSucceeded);
        }

        private static Claim OrgClaim(string organizationId) =>
            new(CustomerModule.Core.ModuleConstants.Security.Claims.OrganizationId, organizationId);

        private static Claim OrgEditClaim() =>
            new(PlatformConstants.Security.Claims.PermissionClaimType, ProfileExperienceApiModule.Data.ModuleConstants.Security.Permissions.MyOrganizationEdit);

        private static Claim AddressEditClaim() =>
            new(PlatformConstants.Security.Claims.PermissionClaimType, ProfileExperienceApiModule.Data.ModuleConstants.Security.Permissions.MyOrganizationAddressEdit);

        private static Claim InviteClaim() =>
            new(PlatformConstants.Security.Claims.PermissionClaimType, ProfileExperienceApiModule.Data.ModuleConstants.Security.Permissions.MyOrganizationUserInvite);

        private void SetupContact(string id, Member member)
        {
            _memberServiceMock
                .Setup(x => x.GetByIdAsync(id, MemberResponseGroup.Default.ToString()))
                .ReturnsAsync(member);
        }


        private void SetupCurrentContact(Contact contact)
        {
            _memberServiceMock
                .Setup(x => x.GetByIdAsync(ContactId, MemberResponseGroup.Default.ToString()))
                .ReturnsAsync(contact);
        }

        private void SetupMembership(OrganizationMembership membership)
        {
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(
                    It.Is<OrganizationMembershipSearchCriteria>(c => c.UserId == UserId && c.OrganizationId == OrgId),
                    It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = membership == null ? [] : [membership],
                });
        }

        private void SetupOrganizationWithAddress(string addressKey)
        {
            _memberServiceMock
                .Setup(x => x.GetByIdAsync(OrgId, MemberResponseGroup.WithAddresses.ToString()))
                .ReturnsAsync(new Organization { Id = OrgId, Addresses = [new Address { Key = addressKey, Line1 = "Existing" }] });
        }

        private void SetupTargetContactWithAccount()
        {
            var contact = new Contact
            {
                Id = OtherContactId,
                Organizations = [OrgId],
                SecurityAccounts = [new ApplicationUser { Id = OtherUserId, MemberId = OtherContactId }],
            };

            SetupContact(OtherContactId, contact);
        }

        private void SetupTargetMembership(string status, bool isLocked = false)
        {
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(
                    It.Is<OrganizationMembershipSearchCriteria>(c => c.UserIds != null && c.UserIds.Contains(OtherUserId) && c.OrganizationId == OrgId),
                    It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = [new OrganizationMembership { UserId = OtherUserId, OrganizationId = OrgId, Status = status, IsLocked = isLocked }],
                });
        }

        [Fact]
        public async Task UpdateMemberDynamicProperties_OwnMember_Succeeds()
        {
            // Arrange: no customer:update permission is needed for the caller's own member
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            var command = new UpdateMemberDynamicPropertiesCommand { MemberId = ContactId };

            // Act
            var authContext = await HandleAsync(command);

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateMemberDynamicProperties_OtherMemberOfSameOrganization_Fails()
        {
            // Arrange: even an organization maintainer changes only their own member
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = [OrgId] });
            var command = new UpdateMemberDynamicPropertiesCommand { MemberId = OtherContactId };

            // Act
            var authContext = await HandleAsync(command, OrgClaim(OrgId), OrgEditClaim());

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task UpdateMemberDynamicProperties_Anonymous_Fails()
        {
            // Arrange
            var command = new UpdateMemberDynamicPropertiesCommand { MemberId = ContactId };
            var authContext = new AuthorizationHandlerContext([new ProfileAuthorizationRequirement()], new ClaimsPrincipal(new ClaimsIdentity()), command);

            // Act
            await CreateHandler().HandleAsync(authContext);

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task CheckDuplicateAddress_Anonymous_Fails()
        {
            // Arrange
            var query = new CheckDuplicateAddressQuery { MemberId = ContactId, Address = new MemberAddress() };
            var authContext = new AuthorizationHandlerContext([new ProfileAuthorizationRequirement()], new ClaimsPrincipal(new ClaimsIdentity()), query);

            // Act
            await CreateHandler().HandleAsync(authContext);

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task CheckDuplicateAddress_OwnContact_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            var query = new CheckDuplicateAddressQuery { MemberId = ContactId, Address = new MemberAddress() };

            // Act
            var authContext = await HandleAsync(query, OrgClaim(OrgId));

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task CheckDuplicateAddress_ContactOfAnotherOrganization_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OtherContactId, new Contact { Id = OtherContactId, Organizations = ["foreign-org"] });
            var query = new CheckDuplicateAddressQuery { MemberId = OtherContactId, Address = new MemberAddress() };

            // Act
            var authContext = await HandleAsync(query, OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task CheckDuplicateAddress_CurrentOrganization_Succeeds()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact(OrgId, new Organization { Id = OrgId });
            var query = new CheckDuplicateAddressQuery { MemberId = OrgId, Address = new MemberAddress() };

            // Act
            var authContext = await HandleAsync(query, OrgClaim(OrgId));

            // Assert
            Assert.True(authContext.HasSucceeded);
        }

        [Fact]
        public async Task CheckDuplicateAddress_OrganizationOtherThanCurrent_Fails()
        {
            // Arrange
            SetupCurrentContact(new Contact { Id = ContactId, Organizations = [OrgId] });
            SetupContact("foreign-org", new Organization { Id = "foreign-org" });
            var query = new CheckDuplicateAddressQuery { MemberId = "foreign-org", Address = new MemberAddress() };

            // Act
            var authContext = await HandleAsync(query, OrgClaim(OrgId));

            // Assert
            Assert.False(authContext.HasSucceeded);
        }

        [Fact]
        public async Task Administrator_AnyResource_SucceedsWithoutLoadingTheCaller()
        {
            // Act: an administrator passes before any branch, whatever the resource
            var authContext = await HandleAsync(new object(), new Claim(ClaimTypes.Role, PlatformConstants.Security.SystemRoles.Administrator));

            // Assert
            Assert.True(authContext.HasSucceeded);
            _userManagerMock.Verify(x => x.FindByIdAsync(It.IsAny<string>()), Times.Never);
        }

        private static ContactAggregate BuildContactResource(string contactId) =>
            new() { Member = new Contact { Id = contactId } };

        private static OrganizationAggregate BuildOrganizationResource() =>
            new() { Member = new Organization { Id = OrgId } };

        private ProfileAuthorizationHandler CreateHandler() =>
            new(_memberServiceMock.Object,
                _membershipSearchServiceMock.Object,
                () => _userManagerMock.Object);

        private async Task<AuthorizationHandlerContext> HandleAsync(object resource, params Claim[] extraClaims)
        {
            var handler = CreateHandler();

            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId), .. extraClaims], "test"));
            var authContext = new AuthorizationHandlerContext([new ProfileAuthorizationRequirement()], principal, resource);

            await handler.HandleAsync(authContext);

            return authContext;
        }
    }
}
