using FluentValidation.TestHelper;
using Microsoft.Extensions.Options;
using VirtoCommerce.ProfileExperienceApiModule.Data;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Validators
{
    public class PersonalDataValidatorTests
    {
        // Clients translate the rule by its code; without one, FluentValidation reports the generic "PredicateValidator"
        [Fact]
        public void PersonalData_WithInvalidEmail_ReportsInvalidEmailCode()
        {
            var validator = new PersonalDataValidator(Options.Create(new InputValidationOptions()));
            var personalData = new PersonalData { Email = "john@example" };

            var result = validator.TestValidate(personalData);

            result.ShouldHaveValidationErrorFor(x => x.Email).WithErrorCode(ModuleConstants.ValidationErrorCodes.InvalidEmail);
        }

        // The back office shows the full name as the contact's title (VCST-7048)
        [Theory]
        [InlineData("{{constructor.constructor('alert(1)')()}}")]
        [InlineData("John <b>Doe</b>")]
        public void PersonalData_WithMarkupInFullName_ReportsInvalidCharacters(string fullName)
        {
            var validator = new PersonalDataValidator(Options.Create(new InputValidationOptions()));
            var personalData = new PersonalData { FirstName = "John", LastName = "Doe", FullName = fullName };

            var result = validator.TestValidate(personalData);

            result.ShouldHaveValidationErrorFor(x => x.FullName).WithErrorCode(ModuleConstants.ValidationErrorCodes.InvalidCharacters);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("José O'Brien-Müller")]
        public void PersonalData_WithPlainFullName_Passes(string fullName)
        {
            var validator = new PersonalDataValidator(Options.Create(new InputValidationOptions()));
            var personalData = new PersonalData { FirstName = "John", LastName = "Doe", FullName = fullName };

            var result = validator.TestValidate(personalData);

            result.ShouldNotHaveAnyValidationErrors();
        }
    }
}
