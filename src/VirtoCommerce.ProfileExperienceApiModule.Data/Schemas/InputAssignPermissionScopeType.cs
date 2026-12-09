using System;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("Used only by the createUser, updateUser and updateRole GraphQL mutations, which are not supported. It is removed together with them.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputAssignPermissionScopeType : ExtendableInputObjectGraphType<PermissionScope>
    {
        public InputAssignPermissionScopeType()
        {
            Field(x => x.Scope);
            Field(x => x.Type);
        }
    }
}
