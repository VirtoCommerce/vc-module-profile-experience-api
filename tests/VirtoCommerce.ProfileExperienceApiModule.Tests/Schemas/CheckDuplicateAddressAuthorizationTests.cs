using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Execution;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models;
using VirtoCommerce.ProfileExperienceApiModule.Data.Queries;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;
using VirtoCommerce.Xapi.Core.Infrastructure;
using Xunit;
using XapiModuleConstants = VirtoCommerce.Xapi.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Schemas
{
    /// <summary>
    /// VCST-7358: checkDuplicateAddress answers only a caller who is allowed to read the member.
    /// </summary>
    public class CheckDuplicateAddressAuthorizationTests
    {
        private const string ForeignMemberId = "foreign-member";

        private static readonly string _currentUserId = XapiModuleConstants.AnonymousUser.UserName;

        private readonly Mock<IAuthorizationService> _authorizationServiceMock = new(MockBehavior.Strict);
        private readonly Mock<IMemberAggregateFactory> _memberAggregateFactoryMock = new(MockBehavior.Strict);
        private readonly Mock<IMediator> _mediatorMock = new(MockBehavior.Strict);
        private readonly Mock<SignInManager<ApplicationUser>> _signInManagerMock;

        public CheckDuplicateAddressAuthorizationTests()
        {
            var userManagerMock = new Mock<UserManager<ApplicationUser>>(
                new Mock<IUserStore<ApplicationUser>>().Object, null, null, null, null, null, null, null, null);
            var user = new ApplicationUser { Id = _currentUserId };
            userManagerMock.Setup(x => x.FindByIdAsync(_currentUserId)).ReturnsAsync(user);

            _signInManagerMock = new Mock<SignInManager<ApplicationUser>>(
                userManagerMock.Object,
                new Mock<IHttpContextAccessor>().Object,
                new Mock<IUserClaimsPrincipalFactory<ApplicationUser>>().Object,
                new Mock<IOptions<IdentityOptions>>().Object,
                NullLogger<SignInManager<ApplicationUser>>.Instance,
                new Mock<IAuthenticationSchemeProvider>().Object,
                new Mock<IUserConfirmation<ApplicationUser>>().Object);
            _signInManagerMock
                .Setup(x => x.CreateUserPrincipalAsync(user))
                .ReturnsAsync(new ClaimsPrincipal(new ClaimsIdentity()));
        }

        [Fact]
        public async Task CheckDuplicateAddress_CallerNotAuthorized_ThrowsForbiddenWithoutQuerying()
        {
            // Arrange
            SetupAuthorization(AuthorizationResult.Failed());
            var field = GetField();
            var context = BuildContext(field);

            // Act
            var error = await Assert.ThrowsAnyAsync<ExecutionError>(async () => await field.Resolver!.ResolveAsync(context));

            // Assert
            Assert.Equal("Forbidden", error.Code);
        }

        [Fact]
        public async Task CheckDuplicateAddress_CallerAuthorized_ReturnsResult()
        {
            // Arrange
            SetupAuthorization(AuthorizationResult.Success());
            var expected = new CheckDuplicateAddressResult { IsDuplicated = true };
            _mediatorMock
                .Setup(x => x.Send(It.Is<CheckDuplicateAddressQuery>(q => q.MemberId == ForeignMemberId), It.IsAny<CancellationToken>()))
                .ReturnsAsync(expected);
            var field = GetField();
            var context = BuildContext(field);

            // Act
            var result = await field.Resolver!.ResolveAsync(context);

            // Assert
            Assert.Same(expected, result);
        }

        private void SetupAuthorization(AuthorizationResult result)
        {
            _authorizationServiceMock
                .Setup(x => x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.Is<object>(r => r is CheckDuplicateAddressQuery && ((CheckDuplicateAddressQuery)r).MemberId == ForeignMemberId),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
                .ReturnsAsync(result);
        }

        private FieldType GetField()
        {
            var schema = new Schema { Query = new ObjectGraphType(), Mutation = new ObjectGraphType() };
            var profileSchema = new ProfileSchema(
                _authorizationServiceMock.Object,
                () => _signInManagerMock.Object,
                _memberAggregateFactoryMock.Object,
                NullLogger<ProfileSchema>.Instance);

            profileSchema.Build(schema);

            return schema.Query!.Fields.Single(x => x.Name == "checkDuplicateAddress");
        }

        private ResolveFieldContext BuildContext(FieldType field)
        {
            var address = new MemberAddress { Line1 = "line1", City = "city", CountryCode = "US", PostalCode = "12345" };

            return new ResolveFieldContext
            {
                FieldDefinition = field,
                Arguments = new Dictionary<string, ArgumentValue>
                {
                    ["memberId"] = new(ForeignMemberId, ArgumentSource.Literal),
                    ["address"] = new(address, ArgumentSource.Literal),
                },
                UserContext = new GraphQLUserContext(new ClaimsPrincipal(new ClaimsIdentity())),
                RequestServices = new ServiceCollection().AddSingleton(_mediatorMock.Object).BuildServiceProvider(),
            };
        }
    }
}
