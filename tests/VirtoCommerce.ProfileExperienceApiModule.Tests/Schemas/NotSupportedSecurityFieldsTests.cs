using System;
using System.Linq;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Types;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Schemas
{
    /// <summary>
    /// VCST-7252: the fields that copied the platform security REST API are deprecated and run nothing.
    /// </summary>
    public class NotSupportedSecurityFieldsTests
    {
        private readonly Mock<IAuthorizationService> _authorizationServiceMock = new(MockBehavior.Strict);
        private readonly Mock<IMemberAggregateFactory> _memberAggregateFactoryMock = new(MockBehavior.Strict);

        public static TheoryData<string, bool> SecurityFields => new()
        {
            { "user", false },
            { "role", false },
            { "updateUser", true },
            { "deleteUsers", true },
            { "updateRole", true },
        };

        [Theory]
        [MemberData(nameof(SecurityFields))]
        public void SecurityField_IsDeprecated(string fieldName, bool isMutation)
        {
            // Arrange
            var field = GetField(BuildSchema(), fieldName, isMutation);

            // Assert
            Assert.False(string.IsNullOrEmpty(field.DeprecationReason));
            Assert.Contains("/api/platform/security", field.DeprecationReason);
        }

        [Theory]
        [MemberData(nameof(SecurityFields))]
        public async Task SecurityField_ReturnsNotSupported_WithoutAuthorizingOrLoading(string fieldName, bool isMutation)
        {
            // Arrange: strict mocks fail the test if the resolver authorizes or loads anything
            var field = GetField(BuildSchema(), fieldName, isMutation);
            var context = new ResolveFieldContext { FieldDefinition = field };

            // Act
            var error = await Assert.ThrowsAsync<ExecutionError>(async () => await field.Resolver!.ResolveAsync(context));

            // Assert
            Assert.Equal(ProfileSchema.NotSupportedErrorCode, error.Code);
            Assert.Contains(fieldName, error.Message);
        }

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

        private static FieldType GetField(Schema schema, string fieldName, bool isMutation)
        {
            var root = isMutation ? schema.Mutation : schema.Query;
            return root!.Fields.Single(x => x.Name == fieldName);
        }
    }
}
