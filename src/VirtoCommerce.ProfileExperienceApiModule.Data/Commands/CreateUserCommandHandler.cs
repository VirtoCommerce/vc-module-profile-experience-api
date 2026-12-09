using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Identity;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.StoreModule.Core.Services;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    [Obsolete("The createUser GraphQL mutation is not supported. Use the platform security REST API (POST /api/platform/security/users/create); customers register with requestRegistration or registerByInvitation.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class CreateUserCommandHandler : IRequestHandler<CreateUserCommand, IdentityResult>
    {
        private readonly IAccountService _accountService;
        private readonly IMediator _mediator;
        private readonly IStoreService _storeService;

        public CreateUserCommandHandler(IAccountService accountService, IMediator mediator, IStoreService storeService)
        {
            _accountService = accountService;
            _mediator = mediator;
            _storeService = storeService;
        }

        public virtual async Task<IdentityResult> Handle(CreateUserCommand request, CancellationToken cancellationToken)
        {
            request.ApplicationUser = GetUserWithProfileFieldsOnly(request.ApplicationUser);

            // The account is bound to the store, so it follows that store's registration flow
            var store = await _storeService.GetByIdAsync(request.ApplicationUser.StoreId);
            if (store == null)
            {
                return IdentityResult.Failed(new IdentityError { Code = "StoreNotFound", Description = $"Store {request.ApplicationUser.StoreId} has not been found" });
            }

            var emailVerificationFlow = store.GetEmailVerificationFlow();
            if (emailVerificationFlow == ModuleConstants.RegistrationFlows.EmailVerificationRequired)
            {
                // Same as requestRegistration: the account stays locked until the email is confirmed
                request.ApplicationUser.LockoutEnd = DateTimeOffset.MaxValue;
            }

            var result = await _accountService.CreateAccountAsync(request.ApplicationUser);

            if (result.Succeeded && emailVerificationFlow != ModuleConstants.RegistrationFlows.NoEmailVerification)
            {
                // Send Email Verification
                await _mediator.Send(new SendVerifyEmailCommand(request.ApplicationUser.StoreId, string.Empty, request.ApplicationUser.Email, request.ApplicationUser.Id), cancellationToken);
            }

            return result;
        }

        /// <summary>
        /// Builds a new customer from the profile fields of the requested user.
        /// Everything else (id, roles, logins, member, user type, confirmation, lockout and 2FA flags) gets its default value.
        /// </summary>
        protected virtual ApplicationUser GetUserWithProfileFieldsOnly(ApplicationUser requestedUser)
        {
            var result = AbstractTypeFactory<ApplicationUser>.TryCreateInstance();

            // A caller-chosen id could match an existing contact id, so always generate a new one
            result.Id = Guid.NewGuid().ToString();
            result.UserName = requestedUser.UserName;
            result.Email = requestedUser.Email;
            result.Password = requestedUser.Password;
            result.PhoneNumber = requestedUser.PhoneNumber;
            result.PhotoUrl = requestedUser.PhotoUrl;
            result.StoreId = requestedUser.StoreId;
            result.UserType = nameof(UserType.Customer);

            return result;
        }
    }
}
