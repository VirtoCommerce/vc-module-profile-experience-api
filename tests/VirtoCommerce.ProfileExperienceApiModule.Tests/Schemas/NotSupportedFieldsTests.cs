using System;
using System.Linq;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Schemas
{
    /// <summary>
    /// VCST-7252: the fields that no customer scenario uses are deprecated and run nothing.
    /// </summary>
    public class NotSupportedFieldsTests
    {
        private const string SecurityRestApi = "/api/platform/security";
        private const string CustomerRestApi = "/api/members";

        private readonly Mock<IMediator> _mediatorMock = new(MockBehavior.Strict);
        private readonly Mock<IAuthorizationService> _authorizationServiceMock = new(MockBehavior.Strict);
        private readonly Mock<IMemberAggregateFactory> _memberAggregateFactoryMock = new(MockBehavior.Strict);

        public static TheoryData<string, bool, string> NotSupportedFields => new()
        {
            { "user", false, SecurityRestApi },
            { "role", false, SecurityRestApi },
            { "checkUsernameUniqueness", false, SecurityRestApi },
            { "organizations", false, CustomerRestApi },
            { "contacts", false, CustomerRestApi },
            { "createUser", true, SecurityRestApi },
            { "updateUser", true, SecurityRestApi },
            { "deleteUsers", true, SecurityRestApi },
            { "updateRole", true, SecurityRestApi },
            { "createContact", true, CustomerRestApi },
            { "createOrganization", true, CustomerRestApi },
            { "deleteContact", true, CustomerRestApi },
        };

        [Theory]
        [MemberData(nameof(NotSupportedFields))]
        public void Field_IsDeprecated(string fieldName, bool isMutation, string restApi)
        {
            var field = GetField(BuildSchema(), fieldName, isMutation);

            Assert.False(string.IsNullOrEmpty(field.DeprecationReason));
            Assert.Contains(restApi, field.DeprecationReason);
        }

        [Theory]
        [MemberData(nameof(NotSupportedFields))]
        public async Task Field_ReturnsNotSupported_WithoutAuthorizingOrLoading(string fieldName, bool isMutation, string restApi)
        {
            // Arrange: strict mocks fail the test if the resolver authorizes or loads anything
            var field = GetField(BuildSchema(), fieldName, isMutation);
            var context = new ResolveFieldContext { FieldDefinition = field };

            // Act
            var error = await Assert.ThrowsAsync<ExecutionError>(async () => await field.Resolver!.ResolveAsync(context));

            // Assert
            Assert.Equal(ProfileSchema.NotSupportedErrorCode, error.Code);
            Assert.Contains(fieldName, error.Message);
            Assert.Contains(restApi, error.Message);
        }

        [Theory]
        [InlineData("me", false)]
        [InlineData("contact", false)]
        [InlineData("organization", false)]
        [InlineData("requestRegistration", true)]
        [InlineData("registerByInvitation", true)]
        [InlineData("updateContact", true)]
        [InlineData("updateMemberDynamicProperties", true)]
        public void CustomerScenarioField_IsNotDeprecated(string fieldName, bool isMutation)
        {
            var field = GetField(BuildSchema(), fieldName, isMutation);

            Assert.Null(field.DeprecationReason);
        }

        private Schema BuildSchema()
        {
            var schema = new Schema { Query = new ObjectGraphType(), Mutation = new ObjectGraphType() };
            var profileSchema = new ProfileSchema(
                _mediatorMock.Object,
                _authorizationServiceMock.Object,
                () => throw new InvalidOperationException("The sign-in manager must not be used."),
                _memberAggregateFactoryMock.Object,
                NullLogger<ProfileSchema>.Instance);

            profileSchema.Build(schema);

            return schema;
        }

        private static FieldType GetField(Schema schema, string fieldName, bool isMutation)
        {
            var root = isMutation ? schema.Mutation : schema.Query;
            return root!.Fields.Single(x => x.Name == fieldName);
        }
    }
}
