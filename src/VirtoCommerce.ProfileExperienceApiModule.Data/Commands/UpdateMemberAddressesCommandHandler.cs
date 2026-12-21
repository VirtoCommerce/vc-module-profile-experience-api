using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class UpdateMemberAddressesCommandHandler : IRequestHandler<UpdateMemberAddressesCommand, MemberAggregateRootBase>
    {
        private readonly IMemberAggregateRootRepository _memberAggregateRepository;
        private readonly AddressValidator _addressValidator;
        private readonly InputValidationOptions _validationOptions;

        public UpdateMemberAddressesCommandHandler(
            IMemberAggregateRootRepository memberAggregateRepository,
            AddressValidator addressValidator)
            : this(memberAggregateRepository, addressValidator, Options.Create(new InputValidationOptions()))
        {
        }

        public UpdateMemberAddressesCommandHandler(
            IMemberAggregateRootRepository memberAggregateRepository,
            AddressValidator addressValidator,
            IOptions<InputValidationOptions> validationOptions)
        {
            _memberAggregateRepository = memberAggregateRepository;
            _addressValidator = addressValidator;
            _validationOptions = validationOptions.Value;
        }

        /// <summary>
        /// Each address is compared with the member's whole address book, so the size of one command is bounded.
        /// </summary>
        protected virtual int MaxAddressesPerCommand => _validationOptions.MaxAddressesPerRequest;

        /// <summary>
        /// The size the member's address book cannot grow beyond. A larger book is kept and can still be edited.
        /// </summary>
        protected virtual int MaxAddressesPerMember => _validationOptions.MaxAddressesPerMember;

        public virtual async Task<MemberAggregateRootBase> Handle(UpdateMemberAddressesCommand request, CancellationToken cancellationToken)
        {
            // One collection, so every invalid address is reported and named by its index (Addresses[1].FirstName)
            var validator = new InlineValidator<UpdateMemberAddressesCommand>();
            validator.RuleFor(x => x.Addresses)
                .Must(x => x == null || !AddressCountLimits.IsExceeded(x.Count, MaxAddressesPerCommand))
                .WithMessage(AddressCountLimits.GetRequestLimitMessage(MaxAddressesPerCommand))
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.TooManyAddresses);
            validator.RuleForEach(x => x.Addresses).SetValidator(_addressValidator);

            await validator.ValidateAndThrowAsync(request, cancellationToken);

            var memberAggregate = await _memberAggregateRepository.GetMemberAggregateRootByIdAsync<MemberAggregateRootBase>(request.MemberId);

            var countBefore = memberAggregate.Member.Addresses?.Count ?? 0;
            memberAggregate.UpdateAddresses(request.Addresses);
            var countAfter = memberAggregate.Member.Addresses?.Count ?? 0;

            AddressCountLimits.EnsureValid(AddressCountLimits.ValidateMember(countBefore, countAfter, MaxAddressesPerMember));

            await _memberAggregateRepository.SaveAsync(memberAggregate);

            return await _memberAggregateRepository.GetMemberAggregateRootByIdAsync<MemberAggregateRootBase>(request.MemberId);
        }
    }
}
