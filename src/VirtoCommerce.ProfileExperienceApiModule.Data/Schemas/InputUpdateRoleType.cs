using System;
using GraphQL.Types;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The updateRole GraphQL mutation is not supported. Use the platform security REST API (PUT /api/platform/security/roles).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputUpdateRoleType : ExtendableInputObjectGraphType
    {
        public InputUpdateRoleType()
        {
            Field<NonNullGraphType<InputUpdateRoleInnerType>>("role").Description("Role to update");
        }
    }
}
