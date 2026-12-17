using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Options;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Validators
{
    public class OrganizationValidator : AbstractValidator<Organization>
    {
        public OrganizationValidator(IOptions<InputValidationOptions> validationOptions)
            : this(validationOptions, new AddressValidator(validationOptions))
        {
        }

        public OrganizationValidator(IOptions<InputValidationOptions> validationOptions, AddressValidator addressValidator)
        {
            var options = validationOptions.Value;
            var hasOrgNamePattern = !string.IsNullOrWhiteSpace(options.OrganizationNameValidationPattern);

            RuleFor(x => x.Name).NotNull().NotEmpty().MaximumLength(256);
            RuleFor(x => x.Description).MaximumLength(1024);

            RuleForEach(x => x.Phones).MaximumLength(FieldLengths.Phone);
            RuleForEach(x => x.Emails)
                .MaximumLength(FieldLengths.Email)
                .Must(x => string.IsNullOrEmpty(x) || x.IsValidEmail())
                .WithMessage("Invalid email format")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.InvalidEmail);

            RuleForEach(x => x.Addresses).SetValidator(addressValidator);

            When(_ => options.EnableNoHtmlTagsValidation, () =>
            {
                RuleForEach(x => x.Phones).NoHtmlTags();
            });

            When(_ => hasOrgNamePattern, () =>
            {
                RuleFor(x => x.Name).MatchesNamePattern(options.OrganizationNameValidationPattern);
            });

            // the name pattern can be turned off; markup stays refused
            When(_ => options.EnableNoHtmlTagsValidation && !hasOrgNamePattern, () =>
            {
                RuleFor(x => x.Name).NoHtmlTags();
            });

            When(_ => options.EnableScriptInjectionValidation, () =>
            {
                RuleFor(x => x.Description).NoScriptInjection();
            });
        }

        public override Task<ValidationResult> ValidateAsync(ValidationContext<Organization> context, CancellationToken cancellation = new CancellationToken())
        {
            if (context.InstanceToValidate == null)
            {
                var result = new ValidationResult();
                return Task.FromResult(result);
            }

            return base.ValidateAsync(context, cancellation);
        }
    }
}
