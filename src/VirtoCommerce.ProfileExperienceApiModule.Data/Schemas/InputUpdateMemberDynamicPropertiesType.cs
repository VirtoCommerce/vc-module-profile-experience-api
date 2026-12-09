using System;
using GraphQL.Types;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The updateMemberDynamicProperties GraphQL mutation is not supported. Use the platform customer REST API (PUT /api/members).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputUpdateMemberDynamicPropertiesType : ExtendableInputObjectGraphType
    {
        public InputUpdateMemberDynamicPropertiesType()
        {
            Field<NonNullGraphType<StringGraphType>>("memberId");
            Field<NonNullGraphType<ListGraphType<InputDynamicPropertyValueType>>>(nameof(Member.DynamicProperties));
        }
    }
}
