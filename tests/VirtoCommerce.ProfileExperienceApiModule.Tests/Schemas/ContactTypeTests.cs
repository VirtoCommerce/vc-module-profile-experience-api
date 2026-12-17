using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.DataLoader;
using GraphQL.Types;
using GraphQL.Resolvers;
using Microsoft.AspNetCore.Identity;
using Moq;
using VirtoCommerce.CustomerModule.Core;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Services;
using Xunit;
using XapiModuleConstants = VirtoCommerce.Xapi.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Schemas
{
    public class ContactTypeTests
    {
        private const string OrgId = "org-1";

        // No user-id claim types are configured in unit tests, so GetCurrentUserId() yields the anonymous user name
        private static readonly string _currentUserId = XapiModuleConstants.AnonymousUser.UserName;

        private readonly Mock<IOrganizationMembershipSearchService> _membershipSearchServiceMock = new();
        private readonly Mock<ICustomerPreferenceService> _customerPreferenceServiceMock = new();
        private readonly Mock<UserManager<ApplicationUser>> _userManagerMock;
        private readonly Mock<RoleManager<Role>> _roleManagerMock;
        private readonly ContactType _contactType;

        public ContactTypeTests()
        {
            _userManagerMock = new Mock<UserManager<ApplicationUser>>(
                new Mock<IUserStore<ApplicationUser>>().Object, null, null, null, null, null, null, null, null);

            _roleManagerMock = new Mock<RoleManager<Role>>(
                new Mock<IRoleStore<Role>>().Object, null, null, null, null);

            _roleManagerMock.Setup(x => x.Roles).Returns(Enumerable.Empty<Role>().AsQueryable());

            _contactType = new ContactType(
                new Mock<IStoreService>().Object,
                new Mock<IDynamicPropertyResolverService>().Object,
                new Mock<IMemberAddressService>().Object,
                () => _userManagerMock.Object,
                () => _roleManagerMock.Object,
                _customerPreferenceServiceMock.Object,
                new Mock<IMemberAggregateFactory>().Object,
                _membershipSearchServiceMock.Object,
                new DataLoaderContextAccessor { Context = new DataLoaderContext() });
        }

        [Fact]
        public async Task RolesInOrganization_PageOfContacts_FetchesRolesInSingleBatch()
        {
            // Arrange
            _membershipSearchServiceMock
                .Setup(x => x.GetRolesForUsersInOrgAsync(It.IsAny<IList<string>>(), OrgId))
                .ReturnsAsync((IList<string> ids, string _) => ids.ToDictionary(
                    id => id,
                    id => (IReadOnlyCollection<OrganizationRole>)[new OrganizationRole { RoleId = "r1", RoleName = "Admin" }]));

            // Act — resolve the field for a page of 3 contacts, then await the results (triggers the batch)
            var results = await ResolveForContactsAsync("rolesInOrganization", count: 3);

            // Assert — one fetch with the union of all user ids, not one per contact
            _membershipSearchServiceMock.Verify(
                x => x.GetRolesForUsersInOrgAsync(
                    It.Is<IList<string>>(ids =>
                        ids.Count == 3 && ids.Contains("user-1") && ids.Contains("user-2") && ids.Contains("user-3")),
                    OrgId),
                Times.Once);

            Assert.All(results, result =>
            {
                var roles = Assert.IsType<IEnumerable<Role>>(result, exactMatch: false);
                Assert.Equal("r1", roles.Single().Id);
            });
        }

        [Fact]
        public async Task RolesInOrganization_UserWithOnlyGlobalRole_IncludesGlobalRole()
        {
            // Arrange — user-1 has no membership/org-level role but holds a global Identity role
            _membershipSearchServiceMock
                .Setup(x => x.GetRolesForUsersInOrgAsync(It.IsAny<IList<string>>(), OrgId))
                .ReturnsAsync((IList<string> ids, string _) => ids.ToDictionary(
                    id => id,
                    id => (IReadOnlyCollection<OrganizationRole>)[]));

            var globalUser = new ApplicationUser { Id = "user-1" };
            _userManagerMock.Setup(x => x.FindByIdAsync("user-1")).ReturnsAsync(globalUser);
            _userManagerMock.Setup(x => x.GetRolesAsync(globalUser)).ReturnsAsync(["CSR"]);
            _roleManagerMock.Setup(x => x.Roles).Returns(new[] { new Role { Id = "csr-role-id", Name = "CSR" } }.AsQueryable());

            // Act
            var results = await ResolveForContactsAsync("rolesInOrganization", count: 1);

            // Assert
            var roles = Assert.IsType<IEnumerable<Role>>(results.Single(), exactMatch: false);
            Assert.Equal("csr-role-id", roles.Single().Id);
        }

        [Fact]
        public async Task RolesInOrganization_CallerHasNoCurrentOrganization_ReturnsNull()
        {
            // Arrange — no organization_id claim on the caller (e.g. anonymous or org-less user)
            var context = BuildContext(contactId: "contact-1", userId: "user-1", callerOrganizationId: null);

            // Act
            var result = await ResolveFieldAsync("rolesInOrganization", context);

            // Assert
            Assert.Null(result);
            _membershipSearchServiceMock.Verify(
                x => x.GetRolesForUsersInOrgAsync(It.IsAny<IList<string>>(), It.IsAny<string>()),
                Times.Never);
        }

        [Fact]
        public async Task IsLockedInOrganization_PageOfContacts_FetchesLocksInSingleBatch()
        {
            // Arrange — only user-2 has a locked membership; missing keys must resolve to false
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(
                    It.Is<OrganizationMembershipSearchCriteria>(c => c.OrganizationId == OrgId && c.OnlyLocked),
                    It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = [new OrganizationMembership { UserId = "user-2", OrganizationId = OrgId }],
                    TotalCount = 1,
                });

            // Act
            var results = await ResolveForContactsAsync("isLockedInOrganization", count: 3);

            // Assert — one search for the whole page
            _membershipSearchServiceMock.Verify(
                x => x.SearchAsync(
                    It.Is<OrganizationMembershipSearchCriteria>(c =>
                        c.OrganizationId == OrgId &&
                        c.OnlyLocked &&
                        c.UserIds.Count == 3),
                    It.IsAny<bool>()),
                Times.Once);

            Assert.Equal([false, true, false], results.Cast<bool>());
        }

        [Fact]
        public async Task IsLockedInOrganization_CallerHasNoCurrentOrganization_ReturnsFalse()
        {
            // Arrange — no organization_id claim on the caller (e.g. anonymous or org-less user)
            var context = BuildContext(contactId: "contact-1", userId: "user-1", callerOrganizationId: null);

            // Act
            var result = await ResolveFieldAsync("isLockedInOrganization", context);

            // Assert
            Assert.Equal(false, result);
            _membershipSearchServiceMock.Verify(
                x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()),
                Times.Never);
        }

        [Fact]
        public async Task OrganizationsStatusFilter_UsesSourceContactsOwnSecurityAccount_NotCaller()
        {
            // Arrange — the caller (organization_id claim aside, there's no "current user" concept in this
            // resolver anymore) must never influence the filter; only the source contact's own membership does.
            // A membership belonging to a different user id ("other-user") must be ignored.
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(
                    It.Is<OrganizationMembershipSearchCriteria>(c =>
                        c.UserIds.Contains("contact-owner-user") && c.OrganizationIds.Contains(OrgId)),
                    It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = [new OrganizationMembership { UserId = "contact-owner-user", OrganizationId = OrgId, Status = ModuleConstants.MembershipStatuses.Approved }],
                    TotalCount = 1,
                });

            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(
                    It.Is<OrganizationMembershipSearchCriteria>(c => c.UserIds.Contains("other-user")),
                    It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = [new OrganizationMembership { UserId = "other-user", OrganizationId = OrgId, Status = ModuleConstants.MembershipStatuses.Rejected }],
                    TotalCount = 1,
                });

            var context = BuildContext(contactId: "contact-1", userId: "contact-owner-user");

            // Act
            var result = await InvokeResolveMyOrganizationIdsByStatusAsync(
                context, [OrgId], [ModuleConstants.MembershipStatuses.Approved]);

            // Assert
            Assert.Contains(OrgId, result);
        }

        [Fact]
        public async Task OrganizationsStatusFilter_NoMembershipOverride_FallsBackToGlobalContactStatus()
        {
            // Arrange — no membership row at all for this org; the contact's own global status applies
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult { Results = [], TotalCount = 0 });

            var context = BuildContext(contactId: "contact-1", userId: "user-1");
            context.Source.Contact.Status = ModuleConstants.MembershipStatuses.Rejected;

            // Act
            var approvedResult = await InvokeResolveMyOrganizationIdsByStatusAsync(
                context, [OrgId], [ModuleConstants.MembershipStatuses.Approved]);
            var rejectedResult = await InvokeResolveMyOrganizationIdsByStatusAsync(
                context, [OrgId], [ModuleConstants.MembershipStatuses.Rejected]);

            // Assert
            Assert.DoesNotContain(OrgId, approvedResult);
            Assert.Contains(OrgId, rejectedResult);
        }

        [Fact]
        public async Task OrganizationsStatusFilter_LockedMembership_NoLongerHidesTheOrganization()
        {
            // Arrange
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = [new OrganizationMembership
                    {
                        UserId = "user-1",
                        OrganizationId = OrgId,
                        Status = ModuleConstants.MembershipStatuses.Approved,
                        IsLocked = true,
                    }],
                    TotalCount = 1,
                });

            var context = BuildContext(contactId: "contact-1", userId: "user-1");

            // Act
            var lockedResult = await InvokeResolveMyOrganizationIdsByStatusAsync(context, [OrgId], ["Locked"]);
            var approvedResult = await InvokeResolveMyOrganizationIdsByStatusAsync(
                context, [OrgId], [ModuleConstants.MembershipStatuses.Approved]);
            var defaultResult = await InvokeResolveMyOrganizationIdsByStatusAsync(context, [OrgId], null);

            // Assert — VCST-5317: locking no longer excludes the organization from the switcher's
            // candidate list; the client is expected to read isLockedForCurrentUser (OrganizationType)
            // and decide how to present it (e.g. disable selection) instead of the server hiding it.
            Assert.Contains(OrgId, lockedResult);
            Assert.Contains(OrgId, approvedResult);
            Assert.Contains(OrgId, defaultResult);
        }

        [Fact]
        public async Task OrganizationsStatusFilter_NoExplicitStatuses_HidesBlockingStatusesByDefault()
        {
            // Arrange — org-1: rejected membership (should be hidden by default); org-2: approved (should show)
            const string approvedOrgId = "org-2";

            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results =
                    [
                        new OrganizationMembership { UserId = "user-1", OrganizationId = OrgId, Status = ModuleConstants.MembershipStatuses.Rejected },
                        new OrganizationMembership { UserId = "user-1", OrganizationId = approvedOrgId, Status = ModuleConstants.MembershipStatuses.Approved },
                    ],
                    TotalCount = 2,
                });

            var context = BuildContext(contactId: "contact-1", userId: "user-1");

            // Act — no `statuses` argument at all (the raw list/connection default, e.g. a direct query with no filter)
            var result = await InvokeResolveMyOrganizationIdsByStatusAsync(context, [OrgId, approvedOrgId], null);

            // Assert
            Assert.DoesNotContain(OrgId, result);
            Assert.Contains(approvedOrgId, result);
        }

        [Fact]
        public async Task CurrentUserFields_ResolvedInParallel_LookUpCurrentUserOnce()
        {
            // Arrange — organizationId and selectedAddressId both need the current user's member id and are
            // resolved concurrently by GraphQL. The lookup is held open so both resolvers are in flight at once.
            var lookupGate = new TaskCompletionSource<ApplicationUser>();
            var lookups = 0;
            _userManagerMock
                .Setup(x => x.FindByIdAsync(_currentUserId))
                .Returns(() =>
                {
                    Interlocked.Increment(ref lookups);
                    return lookupGate.Task;
                });

            _customerPreferenceServiceMock
                .Setup(x => x.GetValue(_currentUserId, It.Is<IList<string>>(parts => parts.SequenceEqual(new[] { "SelectedAddressId", OrgId }))))
                .ReturnsAsync("address-1");

            var context = BuildContext(contactId: "contact-1", userId: _currentUserId);

            // Act
            var organizationId = ResolveAsObjectAsync("organizationId", context);
            var selectedAddressId = ResolveAsObjectAsync("selectedAddressId", context);
            lookupGate.SetResult(new ApplicationUser { Id = _currentUserId, MemberId = "contact-1" });

            // Assert — one lookup shared by both fields, and both resolve for the current user
            var timeout = TimeSpan.FromSeconds(5);
            Assert.Equal(OrgId, await organizationId.WaitAsync(timeout, TestContext.Current.CancellationToken));
            Assert.Equal("address-1", await selectedAddressId.WaitAsync(timeout, TestContext.Current.CancellationToken));
            Assert.Equal(1, lookups);
        }

        [Fact]
        public async Task CurrentUserFields_CurrentUserNotFound_ResolveNull()
        {
            // Arrange — no identity user for the caller, so there is no member id to compare the contact with
            _userManagerMock.Setup(x => x.FindByIdAsync(_currentUserId)).ReturnsAsync((ApplicationUser)null);

            var context = BuildContext(contactId: "contact-1", userId: _currentUserId);

            // Act
            var organizationId = await ResolveAsObjectAsync("organizationId", context);
            var selectedAddressId = await ResolveAsObjectAsync("selectedAddressId", context);

            // Assert
            Assert.Null(organizationId);
            Assert.Null(selectedAddressId);
        }

        private const string OtherOrgId = "org-2";

        [Theory]
        [InlineData(ModuleConstants.MembershipStatuses.Invited)]
        [InlineData(ModuleConstants.MembershipStatuses.Rejected)]
        [InlineData(ModuleConstants.MembershipStatuses.Deleted)]
        public async Task InvitationView_EveryFieldOutsideTheInvitationFields_ResolvesToAnEmptyValue(string membershipStatus)
        {
            // Arrange — a contact with a full profile, in the member list of an organization it is not an active member of
            SetupMembership(OrgId, membershipStatus);
            var context = BuildListedContext(OrgId);

            // Act / Assert — new fields are covered too: only the allow-list may carry a value
            foreach (var field in _contactType.Fields.Where(f => !ContactType.InvitationViewFields.Contains(f.Name, StringComparer.OrdinalIgnoreCase)))
            {
                var value = await ResolveValueAsync(field, context);

                Assert.True(IsEmpty(value), $"Field '{field.Name}' resolved to '{value}' for a contact whose status is {membershipStatus}.");
            }
        }

        [Fact]
        public async Task InvitationView_Emails_AreTheAccountEmails_AndTheStatusIsShown()
        {
            SetupMembership(OrgId, ModuleConstants.MembershipStatuses.Invited);
            var context = BuildListedContext(OrgId);

            var emails = await ResolveValueAsync(Field("Emails"), context);
            var status = await ResolveValueAsync(Field("statusInOrganization"), context);
            var id = await ResolveValueAsync(Field("Id"), context);

            Assert.Equal(["jane@example.com"], Assert.IsType<IEnumerable<string>>(emails, exactMatch: false));
            Assert.Equal(ModuleConstants.MembershipStatuses.Invited, status);
            Assert.Equal("contact-1", id);
        }

        [Fact]
        public async Task ListedActiveMember_ProfileFields_ResolveAsUsual()
        {
            SetupMembership(OrgId, ModuleConstants.MembershipStatuses.Approved);
            var context = BuildListedContext(OrgId);

            var firstName = await ResolveValueAsync(Field("FirstName"), context);
            var phones = await ResolveValueAsync(Field("Phones"), context);

            Assert.Equal("Jane", firstName);
            Assert.Equal(["+100"], Assert.IsType<IEnumerable<string>>(phones, exactMatch: false));
        }

        [Fact]
        public async Task ContactOutsideAMemberList_ResolvesAsUsual_WithoutReadingMemberships()
        {
            var context = BuildListedContext(organizationId: null);

            var firstName = await ResolveValueAsync(Field("FirstName"), context);

            Assert.Equal("Jane", firstName);
            _membershipSearchServiceMock.Verify(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task MemberListOfAnotherOrganization_UsesTheStatusInThatOrganization()
        {
            // Arrange — the caller's current organization is OrgId, the list is OtherOrgId's: invited there, approved in OrgId
            SetupMembership(OrgId, ModuleConstants.MembershipStatuses.Approved);
            SetupMembership(OtherOrgId, ModuleConstants.MembershipStatuses.Invited);
            var context = BuildListedContext(OtherOrgId);

            // Act
            var firstName = await ResolveValueAsync(Field("FirstName"), context);
            var status = await ResolveValueAsync(Field("statusInOrganization"), context);

            // Assert — the view and the status shown both follow the listed organization
            Assert.True(IsEmpty(firstName));
            Assert.Equal(ModuleConstants.MembershipStatuses.Invited, status);
        }

        [Fact]
        public async Task FieldAddedAfterTheConstructor_GetsTheInvitationView_OnInitialize()
        {
            // Arrange — a field a derived type or an extension would add
            _contactType.AddField(new FieldType
            {
                Name = "extraProfileField",
                Type = typeof(StringGraphType),
                Resolver = new FuncFieldResolver<object>(_ => "secret"),
            });
            _contactType.Initialize(new Schema());
            SetupMembership(OrgId, ModuleConstants.MembershipStatuses.Invited);

            // Act
            var value = await ResolveValueAsync(Field("extraProfileField"), BuildListedContext(OrgId));

            // Assert
            Assert.Null(value);
        }

        [Fact]
        public async Task InvitationView_NonNullFields_GetEmptyValuesOfTheirType()
        {
            // Arrange — non-null fields, typed by Type before the schema is built and by ResolvedType after
            _contactType.AddField(new FieldType { Name = "extraName", Type = typeof(NonNullGraphType<StringGraphType>), Resolver = new FuncFieldResolver<object>(_ => "secret") });
            _contactType.AddField(new FieldType { Name = "extraList", ResolvedType = new NonNullGraphType(new ListGraphType(new StringGraphType())), Resolver = new FuncFieldResolver<object>(_ => new[] { "secret" }) });
            _contactType.AddField(new FieldType { Name = "extraFlag", ResolvedType = new NonNullGraphType(new BooleanGraphType()), Resolver = new FuncFieldResolver<object>(_ => true) });
            _contactType.Initialize(new Schema());
            SetupMembership(OrgId, ModuleConstants.MembershipStatuses.Invited);
            var context = BuildListedContext(OrgId);

            // Act / Assert
            Assert.Equal(string.Empty, await ResolveValueAsync(Field("extraName"), context));
            Assert.Empty(Assert.IsType<IEnumerable<object>>(await ResolveValueAsync(Field("extraList"), context), exactMatch: false));
            Assert.Equal(false, await ResolveValueAsync(Field("extraFlag"), context));
        }

        [Fact]
        public void MemberList_MarksEachContactWithTheListedOrganization()
        {
            var factory = new Mock<IMemberAggregateFactory>();
            factory.Setup(x => x.Create<ContactAggregate>(It.IsAny<Member>())).Returns((Member m) => new ContactAggregate { Member = m });
            var method = typeof(OrganizationType).GetMethod("CreateMemberAggregate", BindingFlags.NonPublic | BindingFlags.Static);

            var aggregate = (ContactAggregate)method!.Invoke(null, [factory.Object, new Contact { Id = "contact-1" }, OtherOrgId]);

            Assert.Equal(OtherOrgId, aggregate!.MembershipOrganizationId);
        }

        private void SetupMembership(string organizationId, string status)
        {
            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(It.Is<OrganizationMembershipSearchCriteria>(c => c.OrganizationId == organizationId && !c.OnlyLocked), It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = [new OrganizationMembership { UserId = "user-1", OrganizationId = organizationId, Status = status }],
                    TotalCount = 1,
                });
        }

        private FieldType Field(string name)
        {
            return _contactType.Fields.First(f => f.Name == name);
        }

        private static async Task<object> ResolveValueAsync(FieldType field, ResolveFieldContext<ContactAggregate> context)
        {
            var result = await field.Resolver.ResolveAsync(new ResolveFieldContext<ContactAggregate>
            {
                Source = context.Source,
                UserContext = context.UserContext,
                FieldDefinition = field,
            });

            return result is IDataLoaderResult dataLoaderResult ? await dataLoaderResult.GetResultAsync() : result;
        }

        private static ResolveFieldContext<ContactAggregate> BuildListedContext(string organizationId)
        {
            var context = BuildContext(contactId: "contact-1", userId: "user-1");
            var contact = context.Source.Contact;
            contact.FirstName = "Jane";
            contact.LastName = "Doe";
            contact.FullName = "Jane Doe";
            contact.Name = "Jane Doe";
            contact.MiddleName = "Q";
            contact.BirthDate = new DateTime(1990, 1, 2);
            contact.About = "about";
            contact.PhotoUrl = "https://example.com/photo.png";
            contact.Phones = ["+100"];
            contact.Emails = ["private@example.com"];
            contact.Addresses = [new Address { Line1 = "Main street 1", City = "Town", IsDefault = true, AddressType = VirtoCommerce.CoreModule.Core.Common.AddressType.Billing }];
            contact.Organizations = [OrgId, OtherOrgId];
            contact.SecurityAccounts.First().Email = "jane@example.com";
            contact.SecurityAccounts.First().UserName = "jane";
            contact.SecurityAccounts.First().MemberId = "contact-1";
            context.Source.MembershipOrganizationId = organizationId;

            return context;
        }

        private static bool IsEmpty(object value)
        {
            return value switch
            {
                null => true,
                string text => text.Length == 0,
                bool flag => !flag,
                int number => number == 0,
                System.Collections.IEnumerable items => !items.Cast<object>().Any(),
                _ => false,
            };
        }

        private Task<object> ResolveAsObjectAsync(string fieldName, ResolveFieldContext<ContactAggregate> context)
        {
            var field = _contactType.Fields.First(f => f.Name == fieldName);

            return field.Resolver.ResolveAsync(context).AsTask();
        }

        private async Task<IReadOnlyCollection<string>> InvokeResolveMyOrganizationIdsByStatusAsync(
            ResolveFieldContext<ContactAggregate> context, IList<string> organizationIds, IList<string> statuses)
        {
            var method = typeof(ContactType).GetMethod(
                "ResolveMyOrganizationIdsByStatusAsync", BindingFlags.NonPublic | BindingFlags.Static);

            var task = (Task<IReadOnlyCollection<string>>)method!.Invoke(
                null, [context, _membershipSearchServiceMock.Object, organizationIds, statuses]);

            return await task;
        }

        private async Task<List<object>> ResolveForContactsAsync(string fieldName, int count)
        {
            var field = _contactType.Fields.First(f => f.Name == fieldName);

            // Resolve all contacts first — the loader accumulates keys across the page
            var pendingResults = new List<object>();
            for (var i = 1; i <= count; i++)
            {
                var context = BuildContext(contactId: $"contact-{i}", userId: $"user-{i}");
                pendingResults.Add(await field.Resolver.ResolveAsync(context));
            }

            // Awaiting dispatches a single batched fetch for all accumulated keys
            var results = new List<object>();
            foreach (var pendingResult in pendingResults)
            {
                results.Add(await UnwrapAsync(pendingResult));
            }

            return results;
        }

        private async Task<object> ResolveFieldAsync(string fieldName, ResolveFieldContext<ContactAggregate> context)
        {
            var field = _contactType.Fields.First(f => f.Name == fieldName);
            var pendingResult = await field.Resolver.ResolveAsync(context);

            return await UnwrapAsync(pendingResult);
        }

        private static async Task<object> UnwrapAsync(object pendingResult)
        {
            var dataLoaderResult = Assert.IsType<IDataLoaderResult>(pendingResult, exactMatch: false);

            return await dataLoaderResult.GetResultAsync();
        }

        private static ResolveFieldContext<ContactAggregate> BuildContext(
            string contactId,
            string userId,
            string callerOrganizationId = OrgId) =>
            new()
            {
                Source = new ContactAggregate
                {
                    Member = new Contact
                    {
                        Id = contactId,
                        SecurityAccounts = [new ApplicationUser { Id = userId }],
                    },
                },
                UserContext = new GraphQLUserContext(BuildPrincipal(callerOrganizationId)),
            };

        private static ClaimsPrincipal BuildPrincipal(string organizationId)
        {
            var claims = string.IsNullOrEmpty(organizationId)
                ? []
                : new[] { new Claim(ModuleConstants.Security.Claims.OrganizationId, organizationId) };

            return new ClaimsPrincipal(new ClaimsIdentity(claims));
        }
    }
}
