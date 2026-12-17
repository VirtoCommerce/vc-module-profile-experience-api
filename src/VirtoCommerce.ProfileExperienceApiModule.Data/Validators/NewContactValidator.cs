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
            : this(validationOptions, new AddressValidator(validationOptions))
        {
        }

        public NewContactValidator(IOptions<InputValidationOptions> validationOptions, AddressValidator addressValidator)
        {
            var options = validationOptions.Value;
            var hasNamePattern = !string.IsNullOrWhiteSpace(options.NameValidationPattern);

            RuleFor(x => x.FirstName).NotNull().NotEmpty().MaximumLength(FieldLengths.PersonName);
            RuleFor(x => x.LastName).NotNull().NotEmpty().MaximumLength(FieldLengths.PersonName);
            RuleFor(x => x.MiddleName).MaximumLength(FieldLengths.PersonName);
            RuleFor(x => x.FullName).MaximumLength(FieldLengths.FullName);
            RuleFor(x => x.Name).MaximumLength(FieldLengths.FullName);
            RuleFor(x => x.Salutation).MaximumLength(FieldLengths.Salutation);
            RuleFor(x => x.About).MaximumLength(FieldLengths.Description);
            RuleFor(x => x.PhotoUrl)
                .MaximumLength(FieldLengths.Url)
                .Must(x => string.IsNullOrEmpty(x) || x.IsHttpOrRelativeUrl())
                .WithMessage("'{PropertyName}' must be an http(s) or relative URL.")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.UnsafeContent);
            RuleFor(x => x.TimeZone).MaximumLength(FieldLengths.Code);
            RuleFor(x => x.DefaultLanguage).MaximumLength(FieldLengths.Code);
            RuleFor(x => x.CurrencyCode).MaximumLength(FieldLengths.Code);

            RuleForEach(x => x.Phones).MaximumLength(FieldLengths.Phone);
            RuleForEach(x => x.Emails)
                .MaximumLength(FieldLengths.Email)
                .Must(x => string.IsNullOrEmpty(x) || x.IsValidEmail())
                .WithMessage("Invalid email format")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.InvalidEmail);

            RuleForEach(x => x.Addresses).SetValidator(addressValidator);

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

            // the name pattern can be turned off; markup stays refused
            When(_ => options.EnableNoHtmlTagsValidation && !hasNamePattern, () =>
            {
                RuleFor(x => x.FirstName).NoHtmlTags();
                RuleFor(x => x.LastName).NoHtmlTags();
                RuleFor(x => x.MiddleName).NoHtmlTags();
                RuleFor(x => x.FullName).NoHtmlTags();
                RuleFor(x => x.Name).NoHtmlTags();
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
