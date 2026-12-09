using System;
using GraphQL.Types;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The createUser GraphQL mutation is not supported. Use the platform security REST API (POST /api/platform/security/users/create); customers register with requestRegistration or registerByInvitation.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputCreateUserType : ExtendableInputObjectGraphType
    {
        public InputCreateUserType()
        {
            Field<NonNullGraphType<InputCreateApplicationUserType>>("applicationUser").Description("Application user to create");
        }
    }
}
