using System;
using GraphQL.Types;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("Used only by the createUser and updateUser GraphQL mutations, which are not supported. It is removed together with them.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputAssignRoleType : ExtendableInputObjectGraphType<Role>
    {
        public InputAssignRoleType()
        {
            Field(x => x.ConcurrencyStamp, true);
            Field(x => x.Id);
            Field(x => x.Name);
            Field<NonNullGraphType<ListGraphType<InputAssignPermissionType>>>(nameof(Role.Permissions));
        }
    }
}
