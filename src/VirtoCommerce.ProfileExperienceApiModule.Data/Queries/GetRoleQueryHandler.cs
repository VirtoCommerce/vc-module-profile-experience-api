using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Queries
{
    [Obsolete("The role GraphQL query is not supported. Use the platform security REST API (GET /api/platform/security/roles/{roleName}).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class GetRoleQueryHandler : IQueryHandler<GetRoleQuery, Role>
    {
        private readonly IServiceProvider _services;

        public GetRoleQueryHandler(IServiceProvider services)
        {
            _services = services;
        }

        public virtual async Task<Role> Handle(GetRoleQuery request, CancellationToken cancellationToken)
        {
            using var scope = _services.CreateScope();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<Role>>();
            return await roleManager.FindByNameAsync(request.RoleName);
        }
    }
}
