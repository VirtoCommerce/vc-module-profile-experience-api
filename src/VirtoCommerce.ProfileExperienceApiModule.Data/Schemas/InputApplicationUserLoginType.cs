using System;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("Used only by the createUser GraphQL mutation, which is not supported. It is removed together with them.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputApplicationUserLoginType : ExtendableInputObjectGraphType<ApplicationUserLogin>
    {
        public InputApplicationUserLoginType()
        {
            Field(x => x.LoginProvider);
            Field(x => x.ProviderKey);
        }
    }
}
