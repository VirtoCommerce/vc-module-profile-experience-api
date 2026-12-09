using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using VirtoCommerce.Xapi.Core.Services;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    [Obsolete("The createContact GraphQL mutation is not supported. Use the platform customer REST API (POST /api/contacts); customers register with requestRegistration.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class CreateContactCommandHandler : IRequestHandler<CreateContactCommand, ContactAggregate>
    {
        private readonly IContactAggregateRepository _contactAggregateRepository;
        private readonly IMemberAggregateFactory _memberAggregateFactory;
        private readonly IDynamicPropertyUpdaterService _dynamicPropertyUpdater;
        private readonly IProfileExperienceApiModuleMapper _mapper;
        private readonly NewContactValidator _validator;

        public CreateContactCommandHandler(IContactAggregateRepository contactAggregateRepository,
            IMemberAggregateFactory factory,
            IDynamicPropertyUpdaterService dynamicPropertyUpdater,
            IProfileExperienceApiModuleMapper mapper,
            NewContactValidator validator)
        {
            _contactAggregateRepository = contactAggregateRepository;
            _memberAggregateFactory = factory;
            _dynamicPropertyUpdater = dynamicPropertyUpdater;
            _mapper = mapper;
            _validator = validator;
        }

        public virtual async Task<ContactAggregate> Handle(CreateContactCommand request, CancellationToken cancellationToken)
        {
            request.MemberType = nameof(Contact);

            request.Organizations = null;
            request.Groups = null;

            var contact = _mapper.ToContact(request);

            var contactAggregate = _memberAggregateFactory.Create<ContactAggregate>(contact);

            await _validator.ValidateAndThrowAsync(contactAggregate.Contact);

            if (request.DynamicProperties != null)
            {
                await _dynamicPropertyUpdater.UpdateDynamicPropertyValues(contactAggregate.Contact, request.DynamicProperties);
            }

            await _contactAggregateRepository.SaveAsync(contactAggregate);

            return contactAggregate;
        }
    }
}
