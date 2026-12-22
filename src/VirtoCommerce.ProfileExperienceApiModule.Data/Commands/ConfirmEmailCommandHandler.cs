using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Queries;
using VirtoCommerce.StoreModule.Core.Services;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class ConfirmEmailCommandHandler : UserCommandHandlerBase, IRequestHandler<ConfirmEmailCommand, IdentityResultResponse>
    {
        private readonly IStoreService _storeService;
        private readonly IMemberService _memberService;
        private readonly IMediator _mediator;

        public ConfirmEmailCommandHandler(IStoreService storeService,
            IMemberService memberService,
            IMediator mediator,
            Func<UserManager<ApplicationUser>> userManager,
            IOptions<AuthorizationOptions> securityOptions)
            : base(userManager, securityOptions)
        {
            _storeService = storeService;
            _memberService = memberService;
            _mediator = mediator;
        }

        public async Task<IdentityResultResponse> Handle(ConfirmEmailCommand request, CancellationToken cancellationToken)
        {
            var result = new IdentityResultResponse();
            IdentityResult identityResult;

            using var userManager = _userManagerFactory();

            var user = await userManager.FindByIdAsync(request.UserId);

            if (user is null)
            {
                identityResult = IdentityResult.Failed(new IdentityError { Code = "UserNotFound", Description = "User not found" });
            }
            else if (!IsUserEditable(user.UserName))
            {
                identityResult = IdentityResult.Failed(new IdentityError { Code = "UserNotEditable", Description = "It is forbidden to edit this user." });
            }
            else if (user.EmailConfirmed)
            {
                identityResult = IdentityResult.Success;
            }
            else
            {
                identityResult = await userManager.ConfirmEmailAsync(user, Uri.UnescapeDataString(request.Token));

                if (identityResult.Succeeded)
                {
                    var contact = await _memberService.GetByIdAsync(user.MemberId) as Contact;

                    // Confirming the email lifts only the lock that registration set while the email was unverified,
                    // never a lock set by an operator
                    if (await IsLockedPendingEmailVerificationAsync(user, contact))
                    {
                        await userManager.SetLockoutEndDateAsync(user, null);
                    }

                    await ApproveContactAsync(contact);
                    await SendRegistrationNotification(user, contact, cancellationToken);
                }
            }

            result.Errors = identityResult?.Errors.Select(x => x.MapToIdentityErrorInfo()).ToList();
            result.Succeeded = identityResult?.Succeeded ?? false;

            return result;
        }

        /// <summary>
        /// Registration in a store that requires email verification locks the account (and sets the contact status to Locked).
        /// </summary>
        protected virtual async Task<bool> IsLockedPendingEmailVerificationAsync(ApplicationUser user, Contact contact)
        {
            if (contact != null)
            {
                return contact.Status == ModuleConstants.ContactStatuses.Locked;
            }

            // An account without a contact (createUser) was locked by the store's required verification flow
            var store = await _storeService.GetByIdAsync(user.StoreId);

            return store?.GetEmailVerificationFlow() == ModuleConstants.RegistrationFlows.EmailVerificationRequired;
        }

        protected virtual async Task ApproveContactAsync(Contact contact)
        {
            if (contact != null && contact.Status == ModuleConstants.ContactStatuses.Locked)
            {
                contact.Status = ModuleConstants.ContactStatuses.Approved;
                await _memberService.SaveChangesAsync([contact]);
            }
        }

        protected virtual async Task SendRegistrationNotification(ApplicationUser user, Contact contact, CancellationToken cancellationToken)
        {
            if (contact == null)
            {
                return;
            }

            var store = await _storeService.GetByIdAsync(user.StoreId);
            if (store == null)
            {
                return;
            }

            var emailVerificationFlow = store.GetEmailVerificationFlow();
            if (emailVerificationFlow != ModuleConstants.RegistrationFlows.EmailVerificationRequired)
            {
                return;
            }

            // try to find organization
            var organization = await GetOrganization(contact);
            var registrationNotificationRequest = new SendRegistrationNotificationCommand
            {
                Store = store,
                LanguageCode = contact.DefaultLanguage ?? store.DefaultLanguage,
                Contact = contact,
                Organization = organization,
            };

            await _mediator.Send(registrationNotificationRequest, cancellationToken);
        }

        protected virtual async Task<Organization> GetOrganization(Contact contact)
        {
            var organization = default(Organization);

            var organizationId = contact.Organizations?.FirstOrDefault();
            if (organizationId != null)
            {
                organization = await _memberService.GetByIdAsync(organizationId) as Organization;
            }

            return organization;
        }
    }
}
