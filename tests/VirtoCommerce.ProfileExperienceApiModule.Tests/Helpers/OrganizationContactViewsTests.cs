using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.DynamicProperties;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using Xunit;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Helpers;

/// <summary>
/// An organization's contact list shows contacts that are not active members of the organization with their invitation data only.
/// </summary>
public class OrganizationContactViewsTests
{
    private const string OrganizationId = "org-1";

    private readonly Mock<IOrganizationMembershipSearchService> _membershipSearchServiceMock = new();
    private readonly List<OrganizationMembership> _memberships = [];

    public OrganizationContactViewsTests()
    {
        _membershipSearchServiceMock
            .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
            .ReturnsAsync((OrganizationMembershipSearchCriteria criteria, bool _) => new OrganizationMembershipSearchResult
            {
                Results = _memberships.Where(x => x.OrganizationId == criteria.OrganizationId && criteria.UserIds.Contains(x.UserId)).ToList(),
            });
    }

    [Theory]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Invited)]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Rejected)]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Deleted)]
    public async Task GetInactiveMemberIds_ExistingCustomerWithANonActiveMembership_IsInactive(string membershipStatus)
    {
        var contact = CreateContact("contact-1", "Approved", "user-1");
        AddMembership("user-1", membershipStatus);

        var result = await OrganizationContactViews.GetInactiveMemberIdsAsync([contact], OrganizationId, _membershipSearchServiceMock.Object);

        Assert.Contains("contact-1", result);
    }

    [Theory]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Approved)]
    [InlineData("Locked")]
    public async Task GetInactiveMemberIds_ActiveOrLockedMember_IsActive(string membershipStatus)
    {
        var contact = CreateContact("contact-1", "Approved", "user-1");
        AddMembership("user-1", membershipStatus);

        var result = await OrganizationContactViews.GetInactiveMemberIdsAsync([contact], OrganizationId, _membershipSearchServiceMock.Object);

        Assert.DoesNotContain("contact-1", result);
    }

    [Fact]
    public async Task GetInactiveMemberIds_NewInviteeWithoutMembership_IsInactive_AndMemberWithoutMembershipIsActive()
    {
        var invitee = CreateContact("contact-invited", "Invited", "user-1");
        var member = CreateContact("contact-member", "Approved", "user-2");

        var result = await OrganizationContactViews.GetInactiveMemberIdsAsync([invitee, member], OrganizationId, _membershipSearchServiceMock.Object);

        Assert.Equal(["contact-invited"], result);
    }

    [Fact]
    public async Task GetInactiveMemberIds_OneOfSeveralAccountsIsAnActiveMember_IsActive()
    {
        var contact = CreateContact("contact-1", "Approved", "user-1", "user-2");
        AddMembership("user-1", CustomerModuleConstants.MembershipStatuses.Invited);
        AddMembership("user-2", CustomerModuleConstants.MembershipStatuses.Approved);

        var result = await OrganizationContactViews.GetInactiveMemberIdsAsync([contact], OrganizationId, _membershipSearchServiceMock.Object);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetInactiveMemberIds_PageOfContacts_ReadsMembershipsOnce()
    {
        var contacts = Enumerable.Range(1, 20).Select(i => (Member)CreateContact($"contact-{i}", "Approved", $"user-{i}")).ToList();

        await OrganizationContactViews.GetInactiveMemberIdsAsync(contacts, OrganizationId, _membershipSearchServiceMock.Object);

        _membershipSearchServiceMock.Verify(x => x.SearchAsync(
            It.Is<OrganizationMembershipSearchCriteria>(c => c.OrganizationId == OrganizationId && c.UserIds.Count == 20 && c.Take == 20),
            It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public void ToInvitationView_KeepsTheInvitationData_AndLeavesTheProfileOut()
    {
        var contact = CreateContact("contact-1", "Approved", "user-1");
        contact.FirstName = "Jane";
        contact.LastName = "Doe";
        contact.FullName = "Jane Doe";
        contact.Name = "Jane Doe";
        contact.MiddleName = "Q";
        contact.BirthDate = new DateTime(1990, 1, 2);
        contact.About = "about";
        contact.PhotoUrl = "https://example.com/photo.png";
        contact.Phones = ["+100"];
        contact.Emails = ["jane@example.com", "private@example.com"];
        contact.Addresses = [new Address { Line1 = "Main street 1", City = "Town" }];
        contact.Organizations = [OrganizationId, "other-org"];
        contact.AssociatedOrganizations = ["other-org"];
        contact.DynamicProperties = [new DynamicObjectProperty { Name = "TaxNumber" }];
        var account = contact.SecurityAccounts.Single();
        account.UserName = "jane";
        account.PhoneNumber = "+100";
        account.MemberId = "contact-1";
        account.Roles = [new Role { Id = "role-1" }];

        var result = OrganizationContactViews.ToInvitationView(contact, OrganizationId);

        Assert.Equal("contact-1", result.Id);
        Assert.Equal("Approved", result.Status);
        Assert.Equal(["jane@example.com"], result.Emails);
        Assert.Equal([OrganizationId], result.Organizations);
        Assert.Empty(result.AssociatedOrganizations);
        Assert.Equal(string.Empty, result.FirstName);
        Assert.Equal(string.Empty, result.LastName);
        Assert.Equal(string.Empty, result.FullName);
        Assert.Null(result.Name);
        Assert.Null(result.MiddleName);
        Assert.Null(result.BirthDate);
        Assert.Null(result.PhotoUrl);
        Assert.Equal(string.Empty, result.About);
        Assert.Empty(result.Phones);
        Assert.Empty(result.Addresses);
        Assert.Empty(result.DynamicProperties);
        var resultAccount = Assert.Single(result.SecurityAccounts);
        Assert.Equal("user-1", resultAccount.Id);
        Assert.Equal("jane@example.com", resultAccount.Email);
        Assert.Null(resultAccount.MemberId);
        Assert.Null(resultAccount.PhoneNumber);
        Assert.Empty(resultAccount.Roles ?? []);
        // The source contact is not changed
        Assert.Equal("Jane", contact.FirstName);
    }

    private void AddMembership(string userId, string status)
    {
        _memberships.Add(new OrganizationMembership { UserId = userId, OrganizationId = OrganizationId, Status = status });
    }

    private static Contact CreateContact(string id, string status, params string[] userIds)
    {
        return new Contact
        {
            Id = id,
            Status = status,
            Organizations = [OrganizationId],
            SecurityAccounts = userIds.Select(x => new ApplicationUser { Id = x, Email = "jane@example.com" }).ToList(),
        };
    }
}
