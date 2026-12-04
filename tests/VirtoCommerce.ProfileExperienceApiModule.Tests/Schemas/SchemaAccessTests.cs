using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Builders;
using GraphQL.DataLoader;
using GraphQL.Execution;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Organization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Pipelines;
using VirtoCommerce.Xapi.Core.Services;
using Xunit;
using XapiModuleConstants = VirtoCommerce.Xapi.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Schemas
{
    /// <summary>
    /// VCST-7207: nested organization data is shown only to those who may read it, and member pages are bounded.
    /// </summary>
    public class SchemaAccessTests
    {
        private const string OrgId = "org-1";

        // No user-id claim types are configured in unit tests, so GetCurrentUserId() yields the anonymous user name
        private static readonly string _currentUserId = XapiModuleConstants.AnonymousUser.UserName;

        private readonly Mock<IOrganizationMembershipSearchService> _membershipSearchServiceMock = new();
        private readonly Mock<UserManager<ApplicationUser>> _userManagerMock;
        private readonly Mock<IMemberAddressService> _memberAddressServiceMock = new();
        private readonly Mock<IAuthorizationService> _authorizationServiceMock = new();

        public SchemaAccessTests()
        {
            _userManagerMock = new Mock<UserManager<ApplicationUser>>(
                new Mock<IUserStore<ApplicationUser>>().Object, null, null, null, null, null, null, null, null);
            _userManagerMock.Setup(x => x.FindByIdAsync(_currentUserId)).ReturnsAsync(new ApplicationUser { Id = _currentUserId, MemberId = "caller-contact" });

            _membershipSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult { Results = [] });
        }

        [Fact]
        public async Task ContactOrganizationsIds_OtherContact_ReturnsEmpty()
        {
            // Arrange — a contact's organization list is personal
            var context = BuildContactContext("other-contact", new ClaimsPrincipal(new ClaimsIdentity()));

            // Act
            var result = await ResolveAsync(CreateContactType(), "organizationsIds", context);

            // Assert
            Assert.Empty(Assert.IsAssignableFrom<IEnumerable<string>>(result));
        }

        [Fact]
        public async Task ContactOrganizationsIds_OwnContact_ReturnsOrganizations()
        {
            // Arrange
            var context = BuildContactContext("caller-contact", new ClaimsPrincipal(new ClaimsIdentity()));

            // Act
            var result = await ResolveAsync(CreateContactType(), "organizationsIds", context);

            // Assert
            Assert.Contains(OrgId, Assert.IsAssignableFrom<IEnumerable<string>>(result));
        }

        [Fact]
        public async Task ContactOrganizationsIds_Administrator_ReturnsOrganizations()
        {
            // Arrange
            var admin = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, PlatformConstants.Security.SystemRoles.Administrator)], "test"));
            var context = BuildContactContext("other-contact", admin);

            // Act
            var result = await ResolveAsync(CreateContactType(), "organizationsIds", context);

            // Assert
            Assert.Contains(OrgId, Assert.IsAssignableFrom<IEnumerable<string>>(result));
        }

        [Fact]
        public async Task OrganizationDefaultAddress_CallerCannotReadOrganization_ReturnsNull()
        {
            // Arrange
            SetupAuthorization(succeeded: false);

            // Act
            var result = await ResolveAsync(CreateOrganizationType(), "defaultBillingAddress", BuildOrganizationContext());

            // Assert
            Assert.Null(result);
            _memberAddressServiceMock.Verify(x => x.ToMemberAddressAsync(It.IsAny<Address>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task OrganizationDefaultAddress_CallerCanReadOrganization_ReturnsAddress()
        {
            // Arrange
            SetupAuthorization(succeeded: true);
            var expected = new MemberAddress { Key = "billing" };
            _memberAddressServiceMock.Setup(x => x.ToMemberAddressAsync(It.IsAny<Address>(), It.IsAny<string>())).ReturnsAsync(expected);

            // Act
            var result = await ResolveAsync(CreateOrganizationType(), "defaultBillingAddress", BuildOrganizationContext());

            // Assert
            Assert.Same(expected, result);
        }

        [Fact]
        public async Task OrganizationDetails_SeveralFields_AuthorizeOncePerRequest()
        {
            // Arrange
            SetupAuthorization(succeeded: false);
            var organizationType = CreateOrganizationType();
            var context = BuildOrganizationContext();

            // Act
            await ResolveAsync(organizationType, "defaultBillingAddress", context);
            await ResolveAsync(organizationType, "defaultShippingAddress", context);

            // Assert
            _authorizationServiceMock.Verify(
                x => x.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()),
                Times.Once);
        }

        [Theory]
        [InlineData(1000, MemberExtensions.MaxPageSize)]
        [InlineData(50, 50)]
        [InlineData(null, MemberExtensions.DefaultPageSize)]
        public void GetSearchMembersQuery_PageSize_IsBounded(int? first, int expectedTake)
        {
            // Arrange
            var arguments = new Dictionary<string, ArgumentValue>();
            if (first.HasValue)
            {
                arguments["first"] = new ArgumentValue(first.Value, ArgumentSource.Literal);
            }

            var context = new ResolveConnectionContext<object>(new ResolveFieldContext { Arguments = arguments }, isUnidirectional: false, defaultPageSize: null);

            // Act
            var query = context.GetSearchMembersQuery<SearchContactsQuery>();

            // Assert
            Assert.Equal(expectedTake, query.Take);
        }

        private void SetupAuthorization(bool succeeded)
        {
            _authorizationServiceMock
                .Setup(x => x.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
                .ReturnsAsync(succeeded ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        }

        private ContactType CreateContactType()
        {
            var roleManager = new Mock<RoleManager<Role>>(new Mock<IRoleStore<Role>>().Object, null, null, null, null);
            roleManager.Setup(x => x.Roles).Returns(Enumerable.Empty<Role>().AsQueryable());

            return new ContactType(
                new Mock<IStoreService>().Object,
                new Mock<IDynamicPropertyResolverService>().Object,
                _memberAddressServiceMock.Object,
                () => _userManagerMock.Object,
                () => roleManager.Object,
                new Mock<ICustomerPreferenceService>().Object,
                new Mock<IMemberAggregateFactory>().Object,
                _membershipSearchServiceMock.Object,
                new DataLoaderContextAccessor { Context = new DataLoaderContext() });
        }

        private OrganizationType CreateOrganizationType()
        {
            return new OrganizationType(
                new Mock<IStoreService>().Object,
                new Mock<IDynamicPropertyResolverService>().Object,
                _memberAddressServiceMock.Object,
                new Mock<IMemberAggregateFactory>().Object,
                new Mock<IMemberService>().Object,
                _membershipSearchServiceMock.Object,
                () => _userManagerMock.Object,
                new DataLoaderContextAccessor { Context = new DataLoaderContext() });
        }

        private static ResolveFieldContext<ContactAggregate> BuildContactContext(string contactId, ClaimsPrincipal principal) =>
            new()
            {
                Source = new ContactAggregate
                {
                    Member = new Contact
                    {
                        Id = contactId,
                        Organizations = [OrgId],
                        SecurityAccounts = [new ApplicationUser { Id = $"{contactId}-account" }],
                    },
                },
                UserContext = new GraphQLUserContext(principal),
                RequestServices = new ServiceCollection().AddSingleton(Mock.Of<IGenericPipelineLauncher>()).BuildServiceProvider(),
            };

        private ResolveFieldContext<OrganizationAggregate> BuildOrganizationContext()
        {
            var services = new ServiceCollection().AddSingleton(_authorizationServiceMock.Object).BuildServiceProvider();

            return new ResolveFieldContext<OrganizationAggregate>
            {
                Source = new OrganizationAggregate
                {
                    Member = new Organization
                    {
                        Id = OrgId,
                        Addresses =
                        [
                            new Address { Key = "billing", IsDefault = true, AddressType = CoreModule.Core.Common.AddressType.Billing },
                            new Address { Key = "shipping", IsDefault = true, AddressType = CoreModule.Core.Common.AddressType.Shipping },
                        ],
                    },
                },
                UserContext = new GraphQLUserContext(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "test"))),
                RequestServices = services,
            };
        }

        private static async Task<object> ResolveAsync<TSource>(GraphQL.Types.ComplexGraphType<TSource> graphType, string fieldName, IResolveFieldContext context)
        {
            var field = graphType.Fields.First(f => f.Name == fieldName);
            var result = await field.Resolver.ResolveAsync(context);

            return result is IDataLoaderResult dataLoaderResult
                ? await dataLoaderResult.GetResultAsync()
                : result;
        }
    }
}
