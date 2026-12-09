using System;
using GraphQL.Types;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The deleteUsers GraphQL mutation is not supported. Use the platform security REST API (DELETE /api/platform/security/users).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputDeleteUserType : ExtendableInputObjectGraphType
    {
        public InputDeleteUserType()
        {
            Field<NonNullGraphType<ListGraphType<StringGraphType>>>("userNames");
        }
    }
}
