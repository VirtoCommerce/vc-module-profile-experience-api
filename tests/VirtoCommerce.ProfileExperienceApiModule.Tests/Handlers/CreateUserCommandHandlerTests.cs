using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Moq;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using Xunit;
using StoreSettings = VirtoCommerce.StoreModule.Core.ModuleConstants.Settings.General;

#pragma warning disable VC0016 // The create-member commands are obsolete (VCST-7252); they are still tested until they are removed

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Handlers;

public class CreateUserCommandHandlerTests
{
    private readonly Mock<IAccountService> _accountServiceMock = new();
    private readonly Mock<IMediator> _mediatorMock = new();
    private readonly Mock<IStoreService> _storeServiceMock = new();
    private ApplicationUser _createdUser;

    public CreateUserCommandHandlerTests()
    {
        _accountServiceMock
            .Setup(x => x.CreateAccountAsync(It.IsAny<ApplicationUser>()))
            .Callback<ApplicationUser>(user => _createdUser = user)
            .ReturnsAsync(IdentityResult.Success);

        SetupStore(emailVerificationEnabled: false, emailVerificationRequired: false);
    }

    [Fact]
    public async Task Handle_StoreRequiresEmailVerification_CreatesLockedAccount()
    {
        // Arrange: same rule as requestRegistration, the account is unusable until the email is confirmed
        SetupStore(emailVerificationEnabled: true, emailVerificationRequired: true);
        var command = new CreateUserCommand { ApplicationUser = new ApplicationUser { UserName = "customer", Email = "c@example.com", StoreId = "store-1", UserType = "Customer" } };

        // Act
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        // Assert
        result.Succeeded.Should().BeTrue();
        _createdUser.LockoutEnd.Should().Be(DateTimeOffset.MaxValue);
        _createdUser.EmailConfirmed.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task Handle_StoreWithoutRequiredVerification_CreatesUnlockedAccount(bool emailVerificationEnabled, bool emailVerificationRequired)
    {
        // Arrange
        SetupStore(emailVerificationEnabled, emailVerificationRequired);
        var command = new CreateUserCommand { ApplicationUser = new ApplicationUser { UserName = "customer", Email = "c@example.com", StoreId = "store-1", UserType = "Customer" } };

        // Act
        await CreateHandler().Handle(command, CancellationToken.None);

        // Assert
        _createdUser.LockoutEnd.Should().BeNull();
    }

    [Fact]
    public async Task Handle_StoreWithoutVerification_SendsNoVerificationEmail()
    {
        // Arrange
        SetupStore(emailVerificationEnabled: false, emailVerificationRequired: false);
        var command = new CreateUserCommand { ApplicationUser = new ApplicationUser { UserName = "customer", Email = "c@example.com", StoreId = "store-1", UserType = "Customer" } };

        // Act
        await CreateHandler().Handle(command, CancellationToken.None);

        // Assert
        _mediatorMock.Verify(x => x.Send(It.IsAny<SendVerifyEmailCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UnknownStore_Fails()
    {
        // Arrange
        _storeServiceMock.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync([]);
        var command = new CreateUserCommand { ApplicationUser = new ApplicationUser { UserName = "customer", Email = "c@example.com", StoreId = "no-such-store", UserType = "Customer" } };

        // Act
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        // Assert
        result.Succeeded.Should().BeFalse();
        _accountServiceMock.Verify(x => x.CreateAccountAsync(It.IsAny<ApplicationUser>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithoutSecurityPermission_CreatesCustomerWithProfileFieldsOnly()
    {
        // Arrange: an anonymous caller tries to create a user with security data (VCST-6974)
        var command = new CreateUserCommand
        {
            ApplicationUser = new ApplicationUser
            {
                Id = "victim-contact",
                UserName = "attacker",
                Email = "attacker@example.com",
                Password = "Passw0rd!",
                PhoneNumber = "+31 000 000",
                PhotoUrl = "https://example.com/photo.png",
                StoreId = "store-1",
                UserType = "Customer",
                IsAdministrator = true,
                Roles = new List<Role> { new() { Name = "Store manager" } },
                Logins = [new ApplicationUserLogin { LoginProvider = "Provider", ProviderKey = "key" }],
                MemberId = "victim-contact",
                EmailConfirmed = true,
                PhoneNumberConfirmed = true,
                TwoFactorEnabled = true,
                PasswordHash = "attacker-hash",
                SecurityStamp = "attacker-stamp",
            },
        };

        // Act
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        // Assert
        result.Succeeded.Should().BeTrue();
        _createdUser.Should().NotBeNull();

        _createdUser.UserName.Should().Be("attacker");
        _createdUser.Email.Should().Be("attacker@example.com");
        _createdUser.Password.Should().Be("Passw0rd!");
        _createdUser.PhoneNumber.Should().Be("+31 000 000");
        _createdUser.PhotoUrl.Should().Be("https://example.com/photo.png");
        _createdUser.StoreId.Should().Be("store-1");

        _createdUser.Id.Should().NotBe("victim-contact");
        Guid.TryParse(_createdUser.Id, out _).Should().BeTrue();
        _createdUser.UserType.Should().Be("Customer");
        _createdUser.IsAdministrator.Should().BeFalse();
        _createdUser.Roles.Should().BeNullOrEmpty();
        _createdUser.Logins.Should().BeNullOrEmpty();
        _createdUser.MemberId.Should().BeNull();
        _createdUser.EmailConfirmed.Should().BeFalse();
        _createdUser.PhoneNumberConfirmed.Should().BeFalse();
        _createdUser.TwoFactorEnabled.Should().BeFalse();
        _createdUser.PasswordHash.Should().BeNull();
        _createdUser.SecurityStamp.Should().NotBe("attacker-stamp");
    }

    [Fact]
    public async Task Handle_WithoutSecurityPermission_SendsVerificationEmailForCreatedUser()
    {
        // Arrange: the store verifies emails, so the new account gets a verification mail
        SetupStore(emailVerificationEnabled: true, emailVerificationRequired: false);
        var command = new CreateUserCommand
        {
            ApplicationUser = new ApplicationUser { Id = "chosen-id", UserName = "customer", Email = "customer@example.com", StoreId = "store-1", UserType = "Customer" },
        };

        // Act
        await CreateHandler().Handle(command, CancellationToken.None);

        // Assert
        command.ApplicationUser.Should().BeSameAs(_createdUser);
        _mediatorMock.Verify(x => x.Send(It.IsAny<SendVerifyEmailCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }


    [Fact]
    public async Task Handle_CreateFailed_DoesNotSendVerificationEmail()
    {
        // Arrange
        _accountServiceMock
            .Setup(x => x.CreateAccountAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Duplicate user name." }));
        var command = new CreateUserCommand { ApplicationUser = new ApplicationUser { UserName = "customer", UserType = "Customer" } };

        // Act
        var result = await CreateHandler().Handle(command, CancellationToken.None);

        // Assert
        result.Succeeded.Should().BeFalse();
        _mediatorMock.Verify(x => x.Send(It.IsAny<SendVerifyEmailCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private CreateUserCommandHandler CreateHandler()
    {
        return new CreateUserCommandHandler(_accountServiceMock.Object, _mediatorMock.Object, _storeServiceMock.Object);
    }

    private void SetupStore(bool emailVerificationEnabled, bool emailVerificationRequired)
    {
        var store = new Store
        {
            Id = "store-1",
            Settings =
            [
                new ObjectSettingEntry(StoreSettings.EmailVerificationEnabled) { Value = emailVerificationEnabled },
                new ObjectSettingEntry(StoreSettings.EmailVerificationRequired) { Value = emailVerificationRequired },
            ],
        };

        _storeServiceMock
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync([store]);
    }
}
