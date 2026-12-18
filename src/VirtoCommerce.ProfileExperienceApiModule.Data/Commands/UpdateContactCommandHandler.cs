using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using VirtoCommerce.CustomerModule.Core.Extensions;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using VirtoCommerce.Xapi.Core.Services;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class UpdateContactCommandHandler : IRequestHandler<UpdateContactCommand, ContactAggregate>
    {
        private readonly IContactAggregateRepository _contactAggregateRepository;
        private readonly IDynamicPropertyUpdaterService _dynamicPropertyUpdater;
        private readonly ICustomerPreferenceService _customerPreferenceService;
        private readonly NewContactValidator _contactValidator;
        private readonly IProfileExperienceApiModuleMapper _mapper;
        private readonly InputValidationOptions _validationOptions;

        public UpdateContactCommandHandler(
            IContactAggregateRepository contactAggregateRepository,
            IDynamicPropertyUpdaterService dynamicPropertyUpdater,
            ICustomerPreferenceService customerPreferenceService,
            NewContactValidator contactValidator,
            IProfileExperienceApiModuleMapper mapper)
            : this(contactAggregateRepository, dynamicPropertyUpdater, customerPreferenceService, contactValidator, mapper, Options.Create(new InputValidationOptions()))
        {
        }

        public UpdateContactCommandHandler(
            IContactAggregateRepository contactAggregateRepository,
            IDynamicPropertyUpdaterService dynamicPropertyUpdater,
            ICustomerPreferenceService customerPreferenceService,
            NewContactValidator contactValidator,
            IProfileExperienceApiModuleMapper mapper,
            IOptions<InputValidationOptions> validationOptions)
        {
            _contactAggregateRepository = contactAggregateRepository;
            _dynamicPropertyUpdater = dynamicPropertyUpdater;
            _customerPreferenceService = customerPreferenceService;
            _contactValidator = contactValidator;
            _mapper = mapper;
            _validationOptions = validationOptions.Value;
        }

        /// <summary>
        /// The addresses sent replace the contact's address book, so the size of one request is bounded.
        /// </summary>
        protected virtual int MaxAddressesPerRequest => _validationOptions.MaxAddressesPerRequest;

        public virtual async Task<ContactAggregate> Handle(UpdateContactCommand request, CancellationToken cancellationToken)
        {
            AddressCountLimits.EnsureValid(AddressCountLimits.ValidateRequest(request.Addresses, MaxAddressesPerRequest));

            request.Organizations = null;
            request.Groups = null;

            var contactAggregate = await _contactAggregateRepository.GetMemberAggregateRootByIdAsync<ContactAggregate>(request.Id);

            await UpdateContactAsync(contactAggregate.Contact, request);

            await _contactValidator.ValidateAndThrowAsync(contactAggregate.Contact, cancellationToken);

            await _contactAggregateRepository.SaveAsync(contactAggregate);

            return contactAggregate;
        }

        protected virtual async Task UpdateContactAsync(Contact contact, UpdateContactCommand request)
        {
            _mapper.MapTo(request, contact);

            if (request.DynamicProperties != null)
            {
                await _dynamicPropertyUpdater.UpdateDynamicPropertyValues(contact, request.DynamicProperties);
            }

            if (request.SelectedAddressId != null)
            {
                await _customerPreferenceService.SaveSelectedAddressId(request.UserId, request.OrganizationId, request.SelectedAddressId);
            }
        }
    }
}
