using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Queries
{
    [Obsolete("The checkUsernameUniqueness GraphQL query is not supported. Use the platform security REST API (GET /api/platform/security/users/{userName}).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class CheckUsernameUniquenessQueryHandler : IQueryHandler<CheckUsernameUniquenessQuery, CheckUsernameUniquenessResponse>
    {
        private readonly Func<UserManager<ApplicationUser>> _userManagerFactory;

        public CheckUsernameUniquenessQueryHandler(Func<UserManager<ApplicationUser>> userManagerFactory)
        {
            _userManagerFactory = userManagerFactory;
        }

        public virtual async Task<CheckUsernameUniquenessResponse> Handle(CheckUsernameUniquenessQuery request, CancellationToken cancellationToken)
        {
            var result = new CheckUsernameUniquenessResponse();

            using var userManager = _userManagerFactory();

            var query = userManager.Users;

            result.IsUnique = !await query.AnyAsync(x => x.UserName == request.Username, cancellationToken);

            return result;
        }
    }
}
