using System;
using GraphQL.Types;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The updateRole GraphQL mutation is not supported. Use the platform security REST API (PUT /api/platform/security/roles).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputUpdateRoleInnerType : ExtendableInputObjectGraphType
    {
        public InputUpdateRoleInnerType()
        {
            Field<StringGraphType>("concurrencyStamp").Description("Concurrency Stamp");
            Field<NonNullGraphType<StringGraphType>>("id").Description("Role ID");
            Field<NonNullGraphType<StringGraphType>>("name").Description("Role name");
            Field<StringGraphType>("description").Description("Role description");
            Field<NonNullGraphType<ListGraphType<InputAssignPermissionType>>>(nameof(Role.Permissions)).Description("List of Role permissions");
        }
    }
}
