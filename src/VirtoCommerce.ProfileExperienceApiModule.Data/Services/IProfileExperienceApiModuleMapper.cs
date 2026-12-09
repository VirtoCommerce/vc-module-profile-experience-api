using System;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models.RegisterOrganization;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Services;

public interface IProfileExperienceApiModuleMapper
{
    TaxModule.Core.Model.Customer ToCustomer(Contact source);

    TaxModule.Core.Model.Address ToTaxAddress(Address source);

    [Obsolete("The createOrganization GraphQL mutation is not supported. Use the platform customer REST API (POST /api/organizations); companies register with requestRegistration.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    Organization ToOrganization(CreateOrganizationCommand source);

    Organization ToOrganization(RegisteredOrganization source);

    [Obsolete("The createContact GraphQL mutation is not supported. Use the platform customer REST API (POST /api/contacts); customers register with requestRegistration.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    Contact ToContact(CreateContactCommand source);

    Contact ToContact(RegisteredContact source);

    void MapTo(UpdateContactCommand source, Contact target);

    void MapTo(UpdateOrganizationCommand source, Organization target);
}
