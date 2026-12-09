using System;
using GraphQL.Types;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The deleteContact GraphQL mutation is not supported. Use the platform customer REST API (DELETE /api/members), or removeMemberFromOrganization for an organization member.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputDeleteContactType : ExtendableInputObjectGraphType
    {
        public InputDeleteContactType()
        {
            Field<NonNullGraphType<StringGraphType>>("contactId");
        }
    }
}
