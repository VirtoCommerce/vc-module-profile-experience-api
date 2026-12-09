using System;
namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    [Obsolete("The createContact GraphQL mutation is not supported. Use the platform customer REST API (POST /api/contacts); customers register with requestRegistration.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class InputCreateContactType : InputContactBaseType
    {
    }
}
