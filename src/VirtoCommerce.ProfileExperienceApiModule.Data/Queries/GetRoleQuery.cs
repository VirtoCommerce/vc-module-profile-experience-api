using System;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Queries
{
    [Obsolete("The role GraphQL query is not supported. Use the platform security REST API (GET /api/platform/security/roles/{roleName}).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class GetRoleQuery : IQuery<Role>
    {
        public string RoleName { get; set; }

        public GetRoleQuery(string roleName)
        {
            RoleName = roleName;
        }
        public string UserId { get; set; }
    }
}
