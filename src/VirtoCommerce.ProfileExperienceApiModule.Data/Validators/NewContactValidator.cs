using FluentValidation;
using Microsoft.Extensions.Options;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Validators
{
    /// <summary>
    /// Validates a contact as a whole (names, free-text fields, emails, phones and addresses),
    /// so every mutation that saves a contact gets the same checks.
    /// </summary>
    public class NewContactValidator : AbstractValidator<Contact>
    {
        public NewContactValidator(IOptions<InputValidationOptions> validationOptions)
        {
            var options = validationOptions.Value;
            var hasNamePattern = !string.IsNullOrWhiteSpace(options.NameValidationPattern);

            RuleFor(x => x.FirstName).NotNull().NotEmpty().MaximumLength(128);
            RuleFor(x => x.LastName).NotNull().NotEmpty().MaximumLength(128);
            RuleFor(x => x.MiddleName).MaximumLength(128);
            RuleFor(x => x.FullName).MaximumLength(512);
            RuleFor(x => x.Name).MaximumLength(512);
            RuleFor(x => x.Salutation).MaximumLength(256);
            RuleFor(x => x.About).MaximumLength(1024);
            RuleFor(x => x.PhotoUrl)
                .MaximumLength(2083)
                .Must(x => string.IsNullOrEmpty(x) || x.IsHttpOrRelativeUrl())
                .WithMessage("'{PropertyName}' must be an http(s) or relative URL.")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.UnsafeContent);
            RuleFor(x => x.TimeZone).MaximumLength(32);
            RuleFor(x => x.DefaultLanguage).MaximumLength(32);
            RuleFor(x => x.CurrencyCode).MaximumLength(32);

            RuleForEach(x => x.Phones).MaximumLength(64);
            RuleForEach(x => x.Emails)
                .MaximumLength(254)
                .Must(x => string.IsNullOrEmpty(x) || x.IsValidEmail())
                .WithMessage("Invalid email format")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.InvalidEmail);

            RuleForEach(x => x.Addresses).SetValidator(new AddressValidator(validationOptions));

            When(_ => hasNamePattern, () =>
            {
                RuleFor(x => x.FirstName).MatchesNamePattern(options.NameValidationPattern);
                RuleFor(x => x.LastName).MatchesNamePattern(options.NameValidationPattern);
                RuleFor(x => x.MiddleName).MatchesNamePattern(options.NameValidationPattern);
                // shown as the contact's title in the back office
                RuleFor(x => x.FullName).MatchesNamePattern(options.NameValidationPattern);
                RuleFor(x => x.Name).MatchesNamePattern(options.NameValidationPattern);
            });

            When(_ => options.EnableNoHtmlTagsValidation, () =>
            {
                RuleForEach(x => x.Phones).NoHtmlTags();
                RuleFor(x => x.Salutation).NoHtmlTags();
            });

            When(_ => options.EnableScriptInjectionValidation, () =>
            {
                RuleFor(x => x.About).NoScriptInjection();
                RuleFor(x => x.PhotoUrl).NoScriptInjection();
            });

            RuleSet("strict", () =>
            {
                RuleFor(x => x).Custom((member, context) =>
                {
                    if (member.Addresses.IsNullOrEmpty())
                    {
                        context.AddFailure(ErrorDescriber.AddressesMissingError(member));
                    }
                });
            });
        }
    }
}
