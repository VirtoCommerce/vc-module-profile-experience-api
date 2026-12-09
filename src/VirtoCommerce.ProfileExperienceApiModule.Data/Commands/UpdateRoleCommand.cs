using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Identity;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    [Obsolete("The updateRole GraphQL mutation is not supported. Use the platform security REST API (PUT /api/platform/security/roles), which checks the platform:security:roles:create and platform:security:roles:update permissions.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class UpdateRoleCommand : ICommand<IdentityResult>
    {
        public Role Role { get; set; } = new Role();
        public UpdateRoleCommand(string id = default, string description = null, string name = null, IList<Permission> permissions = null)
        {
            Role.Id = id;
            Role.Description = description;
            Role.Name = name;
            Role.Permissions = permissions;
        }
    }
}
