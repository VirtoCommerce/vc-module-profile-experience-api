using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class UpdatePersonalDataCommandHandler : UserCommandHandlerBase, IRequestHandler<UpdatePersonalDataCommand, IdentityResult>
    {
        private readonly IContactAggregateRepository _contactAggregateRepository;
        private readonly PersonalDataValidator _personalDataValidator;

        public UpdatePersonalDataCommandHandler(
            Func<UserManager<ApplicationUser>> userManager,
            IOptions<AuthorizationOptions> securityOptions,
            IContactAggregateRepository contactAggregateRepository,
            PersonalDataValidator personalDataValidator)
            : base(userManager, securityOptions)
        {
            _contactAggregateRepository = contactAggregateRepository;
            _personalDataValidator = personalDataValidator;
        }

        public virtual async Task<IdentityResult> Handle(UpdatePersonalDataCommand request, CancellationToken cancellationToken)
        {
            // Validated as part of the command, so failures are named by their input path (PersonalData.FirstName)
            var validator = new InlineValidator<UpdatePersonalDataCommand>();
            validator.RuleFor(x => x.PersonalData).SetValidator(_personalDataValidator);

            await validator.ValidateAndThrowAsync(request, cancellationToken);

            var result = IdentityResult.Success;
            using (var userManager = _userManagerFactory())
            {
                var user = await userManager.FindByIdAsync(request.UserId);
                if (user == null)
                {
                    return IdentityResult.Failed();
                }
                if (!IsUserEditable(user.UserName))
                {
                    return IdentityResult.Failed(new IdentityError { Description = "It is forbidden to edit this user." });
                }
                var email = request.PersonalData?.Email;
                if (email != null && user.Email != email)
                {
                    // Personal data never moves the account to another address: a session alone must not be able to
                    // redirect the account's mail (password reset). Only the letter case of the same address may change.
                    if (!email.EqualsIgnoreCase(user.Email))
                    {
                        return IdentityResult.Failed(new IdentityError
                        {
                            Code = ModuleConstants.ValidationErrorCodes.EmailChangeNotAllowed,
                            Description = "The email address cannot be changed here.",
                        });
                    }

                    var storedEmail = user.Email;
                    user.Email = email;
                    result = await SaveUserAsync(userManager, user, storedEmail);
                }

                var contactAggregate = await _contactAggregateRepository.GetMemberAggregateRootByIdAsync<ContactAggregate>(user.MemberId);
                if (contactAggregate != null)
                {
                    contactAggregate.UpdatePersonalDetails(request.PersonalData);

                    await _contactAggregateRepository.SaveAsync(contactAggregate);
                }
            }
            return result;
        }
    }
}
