using System;
using GraphQL.Types;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The updateUser GraphQL mutation is not supported. Use the platform security REST API (PUT /api/platform/security/users).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputUpdateUserType : ExtendableInputObjectGraphType
    {
        public InputUpdateUserType()
        {
            Field<NonNullGraphType<InputUpdateApplicationUserType>>("applicationUser").Description("Application user to update");
        }
    }
}
