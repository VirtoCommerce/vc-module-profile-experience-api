using System;
namespace VirtoCommerce.ProfileExperienceApiModule.Data.Queries
{
    [Obsolete("The checkUsernameUniqueness GraphQL query is not supported. Use the platform security REST API (GET /api/platform/security/users/{userName}).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class CheckUsernameUniquenessResponse
    {
        public bool IsUnique { get; set; }
    }
}
