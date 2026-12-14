using FluentValidation;
using Microsoft.Extensions.Options;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Validators
{
    public class PersonalDataValidator : AbstractValidator<PersonalData>
    {
        public PersonalDataValidator(IOptions<InputValidationOptions> validationOptions)
        {
            var options = validationOptions.Value;
            var hasNamePattern = !string.IsNullOrWhiteSpace(options.NameValidationPattern);

            RuleFor(x => x.FirstName).MaximumLength(128);
            RuleFor(x => x.LastName).MaximumLength(128);
            RuleFor(x => x.MiddleName).MaximumLength(128);
            RuleFor(x => x.FullName).MaximumLength(FieldLengths.FullName);
            RuleFor(x => x.Email)
                .MaximumLength(256)
                .Must(x => string.IsNullOrEmpty(x) || x.IsValidEmail())
                .WithMessage("Invalid email format")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.InvalidEmail);

            When(_ => hasNamePattern, () =>
            {
                RuleFor(x => x.FirstName).MatchesNamePattern(options.NameValidationPattern);
                RuleFor(x => x.LastName).MatchesNamePattern(options.NameValidationPattern);
                RuleFor(x => x.MiddleName).MatchesNamePattern(options.NameValidationPattern);
                // shown as the contact's title in the back office
                RuleFor(x => x.FullName).MatchesNamePattern(options.NameValidationPattern);
            });

            // the name pattern can be turned off; markup stays refused
            When(_ => options.EnableNoHtmlTagsValidation && !hasNamePattern, () =>
            {
                RuleFor(x => x.FirstName).NoHtmlTags();
                RuleFor(x => x.LastName).NoHtmlTags();
                RuleFor(x => x.MiddleName).NoHtmlTags();
                RuleFor(x => x.FullName).NoHtmlTags();
            });
        }
    }
}
