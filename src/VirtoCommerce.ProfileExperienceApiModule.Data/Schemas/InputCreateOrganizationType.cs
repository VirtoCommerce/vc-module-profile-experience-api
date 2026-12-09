using System;
using GraphQL.Types;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The createOrganization GraphQL mutation is not supported. Use the platform customer REST API (POST /api/organizations); companies register with requestRegistration.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputCreateOrganizationType : ExtendableInputObjectGraphType
    {
        public InputCreateOrganizationType()
        {
            Field<StringGraphType>(nameof(Organization.Name));
            Field<ListGraphType<InputMemberAddressType>>(nameof(Organization.Addresses));
            Field<ListGraphType<InputDynamicPropertyValueType>>(nameof(Organization.DynamicProperties));
        }
    }
}
