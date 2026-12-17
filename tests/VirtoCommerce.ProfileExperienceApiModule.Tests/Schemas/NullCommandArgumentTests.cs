using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Types;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.Xapi.Core.Helpers;
using VirtoCommerce.Xapi.Core.Infrastructure;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Schemas
{
    /// <summary>
    /// VCST-7351: a null command reaches the resolvers, because a nullable variable with a default value is accepted in a non-null position.
    /// </summary>
    public class NullCommandArgumentTests
    {
        private readonly Mock<IAuthorizationService> _authorizationServiceMock = new(MockBehavior.Strict);
        private readonly Mock<IMemberAggregateFactory> _memberAggregateFactoryMock = new(MockBehavior.Strict);
        private readonly Mock<IProfileAuthorizationService> _profileAuthorizationServiceMock = new(MockBehavior.Strict);

        [Theory]
        [InlineData("updateMemberAddresses")]
        [InlineData("deleteMemberAddresses")]
        [InlineData("updateOrganization")]
        [InlineData("removeMemberFromOrganization")]
        [InlineData("requestRegistration")]
        [InlineData("updateContact")]
        [InlineData("updatePersonalData")]
        [InlineData("updateMemberDynamicProperties")]
        [InlineData("sendVerifyEmail")]
        [InlineData("confirmEmail")]
        [InlineData("resetPasswordByToken")]
        [InlineData("changePassword")]
        [InlineData("lockOrganizationContact")]
        [InlineData("unlockOrganizationContact")]
        [InlineData("inviteUser")]
        [InlineData("acceptOrganizationInvite")]
        [InlineData("rejectOrganizationInvite")]
        [InlineData("revokeOrganizationInvite")]
        [InlineData("resendOrganizationInvite")]
        [InlineData("registerByInvitation")]
        [InlineData("changeOrganizationContactRole")]
        public async Task Resolve_NullCommand_ThrowsValidationError(string fieldName)
        {
            // Arrange: strict mocks and the throwing sign-in manager fail the test if anything runs before the guard
            var schema = BuildSchema();
            var field = schema.Mutation!.Fields.Single(x => x.Name == fieldName);
            var context = new ResolveFieldContext
            {
                FieldDefinition = field,
                UserContext = new GraphQLUserContext(new ClaimsPrincipal(new ClaimsIdentity())),
            };

            // Act
            var error = await Assert.ThrowsAsync<ExecutionError>(async () => await field.Resolver!.ResolveAsync(context));

            // Assert
            Assert.Equal(Constants.ValidationErrorCode, error.Code);
        }

        [Fact]
        public async Task AddAddressToFavorites_NullCommand_ThrowsValidationError()
        {
            var builder = new TestAddAddressToFavoritesCommandBuilder(_authorizationServiceMock.Object, _profileAuthorizationServiceMock.Object);

            var error = await Assert.ThrowsAsync<ExecutionError>(() => builder.InvokeResolve(BuildBuilderContext()));

            Assert.Equal(Constants.ValidationErrorCode, error.Code);
        }

        [Fact]
        public async Task RemoveAddressFromFavorites_NullCommand_ThrowsValidationError()
        {
            var builder = new TestRemoveAddressFromFavoritesCommandBuilder(_authorizationServiceMock.Object, _profileAuthorizationServiceMock.Object);

            var error = await Assert.ThrowsAsync<ExecutionError>(() => builder.InvokeResolve(BuildBuilderContext()));

            Assert.Equal(Constants.ValidationErrorCode, error.Code);
        }

        [Fact]
        public async Task SendPasswordResetEmail_NullCommand_ThrowsValidationError()
        {
            var builder = new TestSendPasswordResetEmailCommandBuilder(_authorizationServiceMock.Object);

            var error = await Assert.ThrowsAsync<ExecutionError>(() => builder.InvokeResolve(BuildBuilderContext()));

            Assert.Equal(Constants.ValidationErrorCode, error.Code);
        }

        private static ResolveFieldContext<object> BuildBuilderContext() =>
            new()
            {
                UserContext = new GraphQLUserContext(new ClaimsPrincipal(new ClaimsIdentity())),
            };

        private Schema BuildSchema()
        {
            var schema = new Schema { Query = new ObjectGraphType(), Mutation = new ObjectGraphType() };
            var profileSchema = new ProfileSchema(
                _authorizationServiceMock.Object,
                () => throw new InvalidOperationException("The sign-in manager must not be used."),
                _memberAggregateFactoryMock.Object,
                NullLogger<ProfileSchema>.Instance);

            profileSchema.Build(schema);

            return schema;
        }

        private sealed class TestAddAddressToFavoritesCommandBuilder(IAuthorizationService authorizationService, IProfileAuthorizationService profileAuthorizationService)
            : AddAddressToFavoritesCommandBuilder(authorizationService, profileAuthorizationService)
        {
            public Task InvokeResolve(IResolveFieldContext<object> context) => Resolve(context);
        }

        private sealed class TestRemoveAddressFromFavoritesCommandBuilder(IAuthorizationService authorizationService, IProfileAuthorizationService profileAuthorizationService)
            : RemoveAddressFromFavoritesCommandBuilder(authorizationService, profileAuthorizationService)
        {
            public Task InvokeResolve(IResolveFieldContext<object> context) => Resolve(context);
        }

        private sealed class TestSendPasswordResetEmailCommandBuilder(IAuthorizationService authorizationService)
            : SendPasswordResetEmailCommandBuilder(authorizationService)
        {
            public Task InvokeResolve(IResolveFieldContext<object> context) => Resolve(context);
        }
    }
}
