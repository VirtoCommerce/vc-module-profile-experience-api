using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.ProfileExperienceApiModule.Data;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Handlers
{
    public class UpdateMemberAddressesCommandHandlerTests
    {
        private const string MemberId = "member-1";

        private readonly Mock<IMemberAggregateRootRepository> _repositoryMock = new();

        [Fact]
        public async Task Handle_InvalidAddresses_ReportsEveryFailureByAddressIndex()
        {
            // The storefront can send every saved address along with the edited one. The failures name the address by
            // its index in the command, and every invalid address is reported, not only the first one. Nothing is saved.
            var command = new UpdateMemberAddressesCommand(MemberId, [CreateAddress("Jane"), CreateAddress("Jane2"), CreateAddress("Ann_3")]);

            var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateHandler().Handle(command, CancellationToken.None));

            exception.Errors.Select(x => x.PropertyName).Should().Equal("Addresses[1].FirstName", "Addresses[2].FirstName");
            exception.Errors.Should().OnlyContain(x => x.ErrorCode == ModuleConstants.ValidationErrorCodes.InvalidCharacters);
            // The message still names the property only, as when each address was validated on its own
            exception.Errors.First().ErrorMessage.Should().Be("'First Name' contains invalid characters.");
            _repositoryMock.Verify(x => x.SaveAsync(It.IsAny<IMemberAggregateRoot>()), Times.Never);
        }

        [Fact]
        public async Task Handle_ValidAddresses_SavesThem()
        {
            // Validating the command instead of each address must not reject valid input
            var aggregate = new ContactAggregate { Member = new Contact { Addresses = [] } };
            _repositoryMock
                .Setup(x => x.GetMemberAggregateRootByIdAsync<MemberAggregateRootBase>(MemberId))
                .ReturnsAsync(aggregate);
            var command = new UpdateMemberAddressesCommand(MemberId, [CreateAddress("O'Connor")]);

            await CreateHandler().Handle(command, CancellationToken.None);

            aggregate.Member.Addresses.Select(x => x.FirstName).Should().Equal("O'Connor");
            _repositoryMock.Verify(x => x.SaveAsync(aggregate), Times.Once);
        }

        [Fact]
        public async Task Handle_MoreAddressesThanAllowedPerRequest_RejectsBeforeLoadingTheMember()
        {
            var command = new UpdateMemberAddressesCommand(MemberId, CreateAddresses(101));

            var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateHandler().Handle(command, CancellationToken.None));

            exception.Errors.Should().ContainSingle(x => x.ErrorCode == ModuleConstants.ValidationErrorCodes.TooManyAddresses);
            _repositoryMock.Verify(x => x.GetMemberAggregateRootByIdAsync<MemberAggregateRootBase>(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task Handle_RequestLimitFromConfiguration_IsApplied()
        {
            var options = new InputValidationOptions { MaxAddressesPerRequest = 2 };
            var command = new UpdateMemberAddressesCommand(MemberId, CreateAddresses(3));

            var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateHandler(options).Handle(command, CancellationToken.None));

            exception.Errors.Single().ErrorMessage.Should().Be("No more than 2 addresses can be saved at once.");
        }

        [Fact]
        public async Task Handle_LimitsTurnedOff_SavesEveryAddress()
        {
            var aggregate = SetupMember(CreateAddresses(5, "Old"));
            var options = new InputValidationOptions { MaxAddressesPerRequest = 0, MaxAddressesPerMember = 0 };

            await CreateHandler(options).Handle(new UpdateMemberAddressesCommand(MemberId, CreateAddresses(150)), CancellationToken.None);

            aggregate.Member.Addresses.Should().HaveCount(155);
            _repositoryMock.Verify(x => x.SaveAsync(aggregate), Times.Once);
        }

        [Fact]
        public async Task Handle_AddressBookWouldGrowPastTheLimit_RejectsAndSavesNothing()
        {
            SetupMember(CreateAddresses(999, "Old"));
            var options = new InputValidationOptions { MaxAddressesPerMember = 1000 };

            var exception = await Assert.ThrowsAsync<ValidationException>(() =>
                CreateHandler(options).Handle(new UpdateMemberAddressesCommand(MemberId, CreateAddresses(2)), CancellationToken.None));

            exception.Errors.Single().ErrorCode.Should().Be(ModuleConstants.ValidationErrorCodes.TooManyAddresses);
            exception.Errors.Single().ErrorMessage.Should().Be("An address book can hold no more than 1000 addresses.");
            _repositoryMock.Verify(x => x.SaveAsync(It.IsAny<IMemberAggregateRoot>()), Times.Never);
        }

        [Fact]
        public async Task Handle_AddressBookReachesTheLimit_Saves()
        {
            var aggregate = SetupMember(CreateAddresses(999, "Old"));

            await CreateHandler().Handle(new UpdateMemberAddressesCommand(MemberId, CreateAddresses(1)), CancellationToken.None);

            aggregate.Member.Addresses.Should().HaveCount(1000);
            _repositoryMock.Verify(x => x.SaveAsync(aggregate), Times.Once);
        }

        [Fact]
        public async Task Handle_AddressBookAlreadyLargerThanTheLimit_CanStillBeEdited()
        {
            // Address books saved before the limit existed keep working: an address can be changed, only not added
            var existing = CreateAddresses(1200, "Old");
            var aggregate = SetupMember(existing);
            var edited = CreateAddress("Edited");
            edited.Key = existing[10].Key;

            await CreateHandler().Handle(new UpdateMemberAddressesCommand(MemberId, [edited]), CancellationToken.None);

            aggregate.Member.Addresses.Should().HaveCount(1200);
            aggregate.Member.Addresses[10].FirstName.Should().Be("Edited");
            _repositoryMock.Verify(x => x.SaveAsync(aggregate), Times.Once);
        }

        [Fact]
        public async Task Handle_HandlerBuiltWithoutOptions_UsesDefaultLimits()
        {
            // The constructor without options is kept for derived handlers and applies the default limits
            var handler = new UpdateMemberAddressesCommandHandler(
                _repositoryMock.Object,
                new AddressValidator(Options.Create(new InputValidationOptions())));

            var exception = await Assert.ThrowsAsync<ValidationException>(() =>
                handler.Handle(new UpdateMemberAddressesCommand(MemberId, CreateAddresses(101)), CancellationToken.None));

            exception.Errors.Single().ErrorCode.Should().Be(ModuleConstants.ValidationErrorCodes.TooManyAddresses);
        }

        [Fact]
        public async Task Handle_SeveralNewAddressesWithoutKeys_SavesEveryOne()
        {
            var aggregate = SetupMember(CreateAddresses(1, "Old"));
            var newAddresses = CreateAddresses(3, "New");
            newAddresses.ForEach(x => x.Key = null);

            await CreateHandler().Handle(new UpdateMemberAddressesCommand(MemberId, newAddresses), CancellationToken.None);

            aggregate.Member.Addresses.Select(x => x.Line1).Should().Equal("Old street 0", "New street 0", "New street 1", "New street 2");
        }

        private ContactAggregate SetupMember(List<Address> addresses)
        {
            var aggregate = new ContactAggregate { Member = new Contact { Addresses = addresses } };
            _repositoryMock
                .Setup(x => x.GetMemberAggregateRootByIdAsync<MemberAggregateRootBase>(MemberId))
                .ReturnsAsync(aggregate);
            return aggregate;
        }

        private UpdateMemberAddressesCommandHandler CreateHandler(InputValidationOptions options = null)
        {
            options ??= new InputValidationOptions();
            return new UpdateMemberAddressesCommandHandler(
                _repositoryMock.Object,
                new AddressValidator(Options.Create(options)),
                Options.Create(options));
        }

        private static List<Address> CreateAddresses(int count, string city = "City")
        {
            // Distinct addresses, so none of them is dropped as a duplicate
            return Enumerable.Range(0, count)
                .Select(i =>
                {
                    var address = CreateAddress("Jane");
                    address.Line1 = $"{city} street {i}";
                    address.Key = $"{city}-{i}";
                    return address;
                })
                .ToList();
        }

        private static Address CreateAddress(string firstName)
        {
            return new Address
            {
                FirstName = firstName,
                LastName = "Doe",
                Line1 = "456 Oak Avenue",
                City = "New York",
                PostalCode = "10001",
                CountryCode = "USA",
            };
        }
    }
}
