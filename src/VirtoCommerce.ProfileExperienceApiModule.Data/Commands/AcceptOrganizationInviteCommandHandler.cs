using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Identity;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class AcceptOrganizationInviteCommandHandler : IRequestHandler<AcceptOrganizationInviteCommand, ContactAggregate>
    {
        private readonly IContactAggregateRepository _contactAggregateRepository;
        private readonly IOrganizationMembershipService _organizationMembershipService;
        private readonly IOrganizationMembershipSearchService _organizationMembershipSearchService;
        private readonly Func<UserManager<ApplicationUser>> _userManagerFactory;

        public AcceptOrganizationInviteCommandHandler(
            IContactAggregateRepository contactAggregateRepository,
            IOrganizationMembershipService organizationMembershipService,
            IOrganizationMembershipSearchService organizationMembershipSearchService,
            Func<UserManager<ApplicationUser>> userManagerFactory)
        {
            _contactAggregateRepository = contactAggregateRepository;
            _organizationMembershipService = organizationMembershipService;
            _organizationMembershipSearchService = organizationMembershipSearchService;
            _userManagerFactory = userManagerFactory;
        }

        public virtual async Task<ContactAggregate> Handle(AcceptOrganizationInviteCommand request, CancellationToken cancellationToken)
        {
            var membership = await OrganizationInviteHelper.GetPendingInviteAsync(
                _organizationMembershipSearchService, request.UserId, request.OrganizationId);

            // Invites are addressed by email, so only the proven owner of the address accepts them
            await EnsureEmailConfirmedAsync(request.UserId);

            await _organizationMembershipService.SetStatusAsync(
                membership.Id, CustomerModuleConstants.MembershipStatuses.Approved);

            return await OrganizationInviteHelper.GetContactAggregateAsync(_contactAggregateRepository, _userManagerFactory, request.UserId);
        }

        protected virtual async Task EnsureEmailConfirmedAsync(string userId)
        {
            using var userManager = _userManagerFactory();
            var user = await userManager.FindByIdAsync(userId);

            if (user?.EmailConfirmed != true)
            {
                throw new ValidationException([
                    new ValidationFailure("Email", "Confirm your email address before accepting the invitation.")
                    {
                        ErrorCode = ModuleConstants.ValidationErrorCodes.EmailNotConfirmed,
                    },
                ]);
            }
        }
    }
}
