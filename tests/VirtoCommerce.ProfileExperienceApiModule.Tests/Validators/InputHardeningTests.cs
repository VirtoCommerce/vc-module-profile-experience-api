using System.Diagnostics;
using FluentValidation;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Options;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.ProfileExperienceApiModule.Data;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Validators
{
    /// <summary>
    /// VCST-7207: input validation applies to every free-text field and address, and runs in linear time.
    /// </summary>
    public class InputHardeningTests
    {
        private const string Markup = "<img src=x onerror=alert(1)>";

        [Theory]
        [InlineData("<img src=x onerror=alert(1) x=")] // unclosed tag
        [InlineData("<svg/onload=alert(1)")]
        [InlineData("</div")]
        [InlineData("<!--")]
        public void ContainsHtmlTag_UnclosedTag_Detected(string value)
        {
            Assert.True(FluentValidationExtensions.ContainsHtmlTag(value));
        }

        [Theory]
        [InlineData("3 < 5")]
        [InlineData("a<1")]
        [InlineData("<<<")]
        [InlineData("price > 5")]
        public void ContainsHtmlTag_TextWithAngleBrackets_NotATag(string value)
        {
            Assert.False(FluentValidationExtensions.ContainsHtmlTag(value));
        }

        [Fact]
        public void ContainsHtmlTag_MegabyteOfOpeningBrackets_RunsInLinearTime()
        {
            // The former <[^>]*> regex took ~20 s on a million '<' characters
            var value = new string('<', 1_000_000);

            var stopwatch = Stopwatch.StartNew();
            var result = FluentValidationExtensions.ContainsHtmlTag(value);
            stopwatch.Stop();

            Assert.False(result);
            Assert.True(stopwatch.ElapsedMilliseconds < 2_000, $"took {stopwatch.ElapsedMilliseconds} ms");
        }

        [Theory]
        [InlineData("java\tscript:alert(1)")]
        [InlineData("java script:alert(1)")]
        [InlineData("JaVaScRiPt:alert(1)")]
        public void NoScriptInjection_SchemeSplitByWhitespace_Fails(string value)
        {
            var validator = new InlineValidator<Organization>();
            validator.RuleFor(x => x.Description).NoScriptInjection();

            var result = validator.TestValidate(new Organization { Description = value });

            result.ShouldHaveValidationErrorFor(x => x.Description).WithErrorCode(ModuleConstants.ValidationErrorCodes.UnsafeContent);
        }

        [Fact]
        public void MatchesNamePattern_CatastrophicPattern_TimesOutAsInvalid()
        {
            var validator = new InlineValidator<Contact>();
            validator.RuleFor(x => x.FirstName).MatchesNamePattern("^(a+)+$");

            var result = validator.TestValidate(new Contact { FirstName = new string('a', 5000) + "!" });

            result.ShouldHaveValidationErrorFor(x => x.FirstName);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("/account/reset-password")]
        [InlineData("reset-password")]
        [InlineData("/en-US/account/reset_password.html")]
        public void IsSafeUrlSuffix_RelativePath_Valid(string value)
        {
            Assert.True(value.IsSafeUrlSuffix());
        }

        [Theory]
        [InlineData("/account/login?returnUrl=https://evil.example/")]
        [InlineData("/reset#")]
        [InlineData("//evil.example")]
        [InlineData("/../admin")]
        [InlineData("https://evil.example")]
        [InlineData("/reset\"><script>")]
        [InlineData("/reset path")]
        [InlineData("/reset%0d%0a")]
        public void IsSafeUrlSuffix_QuerySchemeOrSpecialCharacters_Invalid(string value)
        {
            Assert.False(value.IsSafeUrlSuffix());
        }

        [Fact]
        public void IsSafeUrlSuffix_TooLong_Invalid()
        {
            Assert.False(("/" + new string('a', UrlExtensions.MaxUrlSuffixLength)).IsSafeUrlSuffix());
        }

        [Theory]
        [InlineData("javascript:alert(1)")]
        [InlineData("data:text/html,x")]
        [InlineData("ftp://example.com/photo.png")]
        public void Contact_PhotoUrlWithUnsafeScheme_Fails(string photoUrl)
        {
            var contact = CreateValidContact();
            contact.PhotoUrl = photoUrl;

            var result = CreateContactValidator().TestValidate(contact);

            result.ShouldHaveValidationErrorFor(x => x.PhotoUrl);
        }

        [Theory]
        [InlineData("https://example.com/photo.png")]
        [InlineData("/assets/photo.png")]
        [InlineData("photo.png")]
        public void Contact_HttpOrRelativePhotoUrl_Passes(string photoUrl)
        {
            var contact = CreateValidContact();
            contact.PhotoUrl = photoUrl;

            var result = CreateContactValidator().TestValidate(contact);

            result.ShouldNotHaveValidationErrorFor(x => x.PhotoUrl);
        }

        [Fact]
        public void Contact_AboutWithMarkup_Fails()
        {
            var contact = CreateValidContact();
            contact.About = Markup;

            var result = CreateContactValidator().TestValidate(contact);

            result.ShouldHaveValidationErrorFor(x => x.About);
        }

        [Fact]
        public void Contact_SalutationWithMarkup_Fails()
        {
            var contact = CreateValidContact();
            contact.Salutation = Markup;

            var result = CreateContactValidator().TestValidate(contact);

            result.ShouldHaveValidationErrorFor(x => x.Salutation);
        }

        [Fact]
        public void Contact_AddressWithMarkup_Fails()
        {
            var contact = CreateValidContact();
            contact.Addresses = [new Address { Line1 = Markup, City = "Springfield", CountryCode = "USA", PostalCode = "12345" }];

            var result = CreateContactValidator().TestValidate(contact);

            result.ShouldHaveValidationErrorFor("Addresses[0].Line1");
        }

        [Fact]
        public void Contact_InvalidEmail_Fails()
        {
            var contact = CreateValidContact();
            contact.Emails = ["not-an-email"];

            var result = CreateContactValidator().TestValidate(contact);

            result.ShouldHaveValidationErrorFor("Emails[0]");
        }

        [Fact]
        public void Contact_FullNameTooLong_Fails()
        {
            var contact = CreateValidContact();
            contact.FullName = new string('A', 513);

            var result = CreateContactValidator().TestValidate(contact);

            result.ShouldHaveValidationErrorFor(x => x.FullName);
        }

        [Fact]
        public void Contact_AllFieldsValid_Passes()
        {
            var result = CreateContactValidator().TestValidate(CreateValidContact());

            result.ShouldNotHaveAnyValidationErrors();
        }

        [Fact]
        public void Organization_AddressWithMarkup_Fails()
        {
            var organization = new Organization
            {
                Name = "Acme",
                Addresses = [new Address { Line1 = Markup, City = "Springfield", CountryCode = "USA", PostalCode = "12345" }],
            };

            var result = new OrganizationValidator(Options.Create(new InputValidationOptions())).TestValidate(organization);

            result.ShouldHaveValidationErrorFor("Addresses[0].Line1");
        }

        [Fact]
        public void Organization_PhoneWithMarkup_Fails()
        {
            var organization = new Organization { Name = "Acme", Phones = [Markup] };

            var result = new OrganizationValidator(Options.Create(new InputValidationOptions())).TestValidate(organization);

            result.ShouldHaveValidationErrorFor("Phones[0]");
        }

        [Fact]
        public void PersonalData_FullNameTooLong_Fails()
        {
            var personalData = new PersonalData { FirstName = "John", LastName = "Doe", FullName = new string('A', 513) };

            var result = new PersonalDataValidator(Options.Create(new InputValidationOptions())).TestValidate(personalData);

            result.ShouldHaveValidationErrorFor(x => x.FullName);
        }

        private static NewContactValidator CreateContactValidator() =>
            new(Options.Create(new InputValidationOptions()));

        private static Contact CreateValidContact() => new()
        {
            FirstName = "John",
            LastName = "Doe",
            FullName = "John Doe",
            Name = "John Doe",
            About = "Buyer at Acme",
            Salutation = "Mr.",
            Emails = ["john@example.com"],
            Phones = ["+1 555 0100"],
            Addresses = [new Address { Line1 = "1 Main St", City = "Springfield", CountryCode = "USA", PostalCode = "12345" }],
        };
    }
}
