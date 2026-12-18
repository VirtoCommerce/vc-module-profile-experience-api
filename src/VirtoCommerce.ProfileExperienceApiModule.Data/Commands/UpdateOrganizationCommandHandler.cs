using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Organization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using VirtoCommerce.Xapi.Core.Services;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class UpdateOrganizationCommandHandler : IRequestHandler<UpdateOrganizationCommand, OrganizationAggregate>
    {
        private readonly IProfileExperienceApiModuleMapper _mapper;
        private readonly IOrganizationAggregateRepository _organizationAggregateRepository;
        private readonly IDynamicPropertyUpdaterService _dynamicPropertyUpdater;
        private readonly OrganizationValidator _organizationValidator;
        private readonly InputValidationOptions _validationOptions;

        public UpdateOrganizationCommandHandler(
            IProfileExperienceApiModuleMapper mapper,
            IOrganizationAggregateRepository organizationAggregateRepository,
            IDynamicPropertyUpdaterService dynamicPropertyUpdater,
            OrganizationValidator organizationValidator)
            : this(mapper, organizationAggregateRepository, dynamicPropertyUpdater, organizationValidator, Options.Create(new InputValidationOptions()))
        {
        }

        public UpdateOrganizationCommandHandler(
            IProfileExperienceApiModuleMapper mapper,
            IOrganizationAggregateRepository organizationAggregateRepository,
            IDynamicPropertyUpdaterService dynamicPropertyUpdater,
            OrganizationValidator organizationValidator,
            IOptions<InputValidationOptions> validationOptions)
        {
            _mapper = mapper;
            _organizationAggregateRepository = organizationAggregateRepository;
            _dynamicPropertyUpdater = dynamicPropertyUpdater;
            _organizationValidator = organizationValidator;
            _validationOptions = validationOptions.Value;
        }

        /// <summary>
        /// The addresses sent replace the organization's address book, so the size of one request is bounded.
        /// </summary>
        protected virtual int MaxAddressesPerRequest => _validationOptions.MaxAddressesPerRequest;

        public virtual async Task<OrganizationAggregate> Handle(UpdateOrganizationCommand request, CancellationToken cancellationToken)
        {
            AddressCountLimits.EnsureValid(AddressCountLimits.ValidateRequest(request.Addresses, MaxAddressesPerRequest));

            // Customer groups and the member type are assigned by the store operator, not by the organization itself
            request.Groups = null;
            request.MemberType = null;

            var organizationAggregate = await _organizationAggregateRepository.GetMemberAggregateRootByIdAsync<OrganizationAggregate>(request.Id);
            _mapper.MapTo(request, organizationAggregate.Organization);

            await _organizationValidator.ValidateAndThrowAsync(organizationAggregate.Organization, cancellationToken);

            if (request.DynamicProperties != null)
            {
                await _dynamicPropertyUpdater.UpdateDynamicPropertyValues(organizationAggregate.Organization, request.DynamicProperties);
            }

            await _organizationAggregateRepository.SaveAsync(organizationAggregate);

            return organizationAggregate;
        }
    }
}
