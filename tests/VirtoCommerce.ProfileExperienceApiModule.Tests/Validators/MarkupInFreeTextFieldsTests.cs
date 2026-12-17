using FluentValidation.TestHelper;
using Microsoft.Extensions.Options;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Validators
{
    /// <summary>
    /// Free-text fields of addresses, contacts and organizations reject markup, also when the name patterns are turned off.
    /// </summary>
    public class MarkupInFreeTextFieldsTests
    {
        private const string Markup = "<img src=x onerror=alert(1)>";

        [Theory]
        [InlineData(nameof(Address.Name))]
        [InlineData(nameof(Address.MiddleName))]
        [InlineData(nameof(Address.CountryName))]
        [InlineData(nameof(Address.RegionName))]
        [InlineData(nameof(Address.PostalCode))]
        [InlineData(nameof(Address.Zip))]
        public void Address_MarkupInField_Fails(string field)
        {
            var address = CreateAddress();
            typeof(Address).GetProperty(field)!.SetValue(address, Markup);

            var result = new AddressValidator(Options.Create(new InputValidationOptions())).TestValidate(address);

            result.ShouldHaveValidationErrorFor(field);
        }

        [Theory]
        [InlineData(nameof(Address.FirstName))]
        [InlineData(nameof(Address.LastName))]
        [InlineData(nameof(Address.Organization))]
        public void Address_MarkupInNameField_WithNamePatternsOff_Fails(string field)
        {
            var address = CreateAddress();
            typeof(Address).GetProperty(field)!.SetValue(address, Markup);

            var result = new AddressValidator(Options.Create(PatternsOff())).TestValidate(address);

            result.ShouldHaveValidationErrorFor(field);
        }

        [Theory]
        [InlineData(nameof(Address.MiddleName), 129)]
        [InlineData(nameof(Address.CountryName), 129)]
        [InlineData(nameof(Address.RegionName), 129)]
        [InlineData(nameof(Address.PostalCode), 33)]
        [InlineData(nameof(Address.Zip), 33)]
        [InlineData(nameof(Address.CountryCode), 65)]
        [InlineData(nameof(Address.RegionId), 129)]
        [InlineData(nameof(Address.Key), 129)]
        [InlineData(nameof(Address.OuterId), 129)]
        public void Address_FieldLongerThanItsLimit_Fails(string field, int length)
        {
            var address = CreateAddress();
            typeof(Address).GetProperty(field)!.SetValue(address, new string('a', length));

            var result = new AddressValidator(Options.Create(new InputValidationOptions())).TestValidate(address);

            result.ShouldHaveValidationErrorFor(field);
        }

        [Fact]
        public void Address_InternationalValues_Pass()
        {
            var address = CreateAddress();
            address.Name = "Head office, 2nd floor (rear) & co.";
            address.MiddleName = "Anne-Marie";
            address.CountryName = "Côte d'Ivoire";
            address.RegionName = "Île-de-France";
            address.PostalCode = "SW1A 1AA";
            address.Zip = "75001-1234";

            var result = new AddressValidator(Options.Create(new InputValidationOptions())).TestValidate(address);

            result.ShouldNotHaveAnyValidationErrors();
        }

        [Fact]
        public void Address_Markup_WithTheMarkupCheckOff_Passes()
        {
            var address = CreateAddress();
            address.RegionName = Markup;
            var options = new InputValidationOptions { EnableNoHtmlTagsValidation = false };

            var result = new AddressValidator(Options.Create(options)).TestValidate(address);

            result.ShouldNotHaveValidationErrorFor(x => x.RegionName);
        }

        [Fact]
        public void Contact_MarkupInNames_WithNamePatternOff_Fails()
        {
            var contact = AbstractTypeFactory<Contact>.TryCreateInstance();
            contact.FirstName = Markup;
            contact.LastName = Markup;
            contact.MiddleName = Markup;
            contact.FullName = Markup;
            contact.Name = Markup;

            var result = new NewContactValidator(Options.Create(PatternsOff())).TestValidate(contact);

            result.ShouldHaveValidationErrorFor(x => x.FirstName);
            result.ShouldHaveValidationErrorFor(x => x.LastName);
            result.ShouldHaveValidationErrorFor(x => x.MiddleName);
            result.ShouldHaveValidationErrorFor(x => x.FullName);
            result.ShouldHaveValidationErrorFor(x => x.Name);
        }

        [Fact]
        public void Organization_MarkupInName_WithNamePatternOff_Fails()
        {
            var organization = AbstractTypeFactory<Organization>.TryCreateInstance();
            organization.Name = Markup;

            var result = new OrganizationValidator(Options.Create(PatternsOff())).TestValidate(organization);

            result.ShouldHaveValidationErrorFor(x => x.Name);
        }

        [Fact]
        public void PersonalData_MarkupInNames_WithNamePatternOff_Fails()
        {
            var personalData = new PersonalData { FirstName = Markup, LastName = Markup, MiddleName = Markup, FullName = Markup };

            var result = new PersonalDataValidator(Options.Create(PatternsOff())).TestValidate(personalData);

            result.ShouldHaveValidationErrorFor(x => x.FirstName);
            result.ShouldHaveValidationErrorFor(x => x.LastName);
            result.ShouldHaveValidationErrorFor(x => x.MiddleName);
            result.ShouldHaveValidationErrorFor(x => x.FullName);
        }

        private static InputValidationOptions PatternsOff()
        {
            return new InputValidationOptions { NameValidationPattern = string.Empty, OrganizationNameValidationPattern = string.Empty };
        }

        private static Address CreateAddress()
        {
            return new Address { Line1 = "Main street 1", City = "Town", CountryCode = "USA", PostalCode = "12345", FirstName = "John", LastName = "Doe" };
        }
    }
}
