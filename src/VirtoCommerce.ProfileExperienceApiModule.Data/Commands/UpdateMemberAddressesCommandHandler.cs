using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class UpdateMemberAddressesCommandHandler : IRequestHandler<UpdateMemberAddressesCommand, MemberAggregateRootBase>
    {
        private readonly IMemberAggregateRootRepository _memberAggregateRepository;
        private readonly AddressValidator _addressValidator;

        public UpdateMemberAddressesCommandHandler(
            IMemberAggregateRootRepository memberAggregateRepository,
            AddressValidator addressValidator)
        {
            _memberAggregateRepository = memberAggregateRepository;
            _addressValidator = addressValidator;
        }

        /// <summary>
        /// Each address is compared with the member's whole address book, so the size of one command is bounded.
        /// </summary>
        protected virtual int MaxAddressesPerCommand => DefaultMaxAddressesPerCommand;

        private const int DefaultMaxAddressesPerCommand = 100;

        public virtual async Task<MemberAggregateRootBase> Handle(UpdateMemberAddressesCommand request, CancellationToken cancellationToken)
        {
            // One collection, so every invalid address is reported and named by its index (Addresses[1].FirstName)
            var validator = new InlineValidator<UpdateMemberAddressesCommand>();
            validator.RuleFor(x => x.Addresses)
                .Must(x => x == null || x.Count <= MaxAddressesPerCommand)
                .WithMessage($"No more than {MaxAddressesPerCommand} addresses can be saved at once.")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.TooManyAddresses);
            validator.RuleForEach(x => x.Addresses).SetValidator(_addressValidator);

            await validator.ValidateAndThrowAsync(request, cancellationToken);

            var memberAggregate = await _memberAggregateRepository.GetMemberAggregateRootByIdAsync<MemberAggregateRootBase>(request.MemberId);
            memberAggregate.UpdateAddresses(request.Addresses);
            await _memberAggregateRepository.SaveAsync(memberAggregate);

            return await _memberAggregateRepository.GetMemberAggregateRootByIdAsync<MemberAggregateRootBase>(request.MemberId);
        }
    }
}
