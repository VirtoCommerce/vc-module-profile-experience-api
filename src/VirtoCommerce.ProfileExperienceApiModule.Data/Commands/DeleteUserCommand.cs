using System;
using Microsoft.AspNetCore.Identity;
using VirtoCommerce.Xapi.Core.Infrastructure;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    [Obsolete("The deleteUsers GraphQL mutation is not supported. Use the platform security REST API (DELETE /api/platform/security/users).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class DeleteUserCommand : ICommand<IdentityResult>
    {
        public string[] UserNames { get; set; }
        public DeleteUserCommand(string[] userNames)
        {
            UserNames = userNames;
        }
    }
}
