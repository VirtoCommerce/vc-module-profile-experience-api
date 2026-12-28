using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.CustomerModule.Core;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.NotificationsModule.Core.Services;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models.RegisterOrganization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Services;
using VirtoCommerce.Xapi.Tests.Helpers;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Handlers;

public class RegisterRequestCommandHandlerTests : MoqHelper
{
    private readonly Mock<IProfileExperienceApiModuleMapper> _mapperMock = new();
    private readonly Mock<IDynamicPropertyUpdaterService> _dynamicPropertyUpdaterMock = new();
    private readonly Mock<IMemberService> _memberServiceMock = new();
    private readonly Mock<IStoreService> _storeServiceMock = new();
    private readonly Mock<INotificationSearchService> _notificationSearchServiceMock = new();
    private readonly Mock<INotificationSender> _notificationSenderMock = new();
    private readonly Mock<IAccountService> _accountServiceMock = new();
    private readonly Mock<IOrganizationMembershipService> _membershipServiceMock = new();
    private readonly Mock<ILogger<RegisterRequestCommandHandler>> _loggerMock = new();

    [Fact]
    public async Task CreateOrganizationMembershipAsync_SavesMembershipWithCorrectData()
    {
        // Arrange
        var handler = BuildExposedHandler();
        var account = new ApplicationUser { Id = "user-1" };
        var role = new Role { Id = "role-1", Name = "org-maintainer" };

        // Act
        await handler.InvokeCreateOrganizationMembershipAsync(account, "org-1", role);

        // Assert — the user just created and owns this organization, so the membership must be immediately
        // Approved regardless of Customer.ContactDefaultStatus, not inherited from the (possibly pending) contact.
        _membershipServiceMock.Verify(
            x => x.SaveChangesAsync(It.Is<IList<OrganizationMembership>>(list =>
                list.Count == 1 &&
                list[0].UserId == "user-1" &&
                list[0].OrganizationId == "org-1" &&
                list[0].Status == ModuleConstants.MembershipStatuses.Approved &&
                list[0].Roles.Count == 1 &&
                list[0].Roles[0].RoleId == "role-1" &&
                list[0].Roles[0].RoleName == "org-maintainer")),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithOrganization_CreatesMembershipAndDoesNotAssignGlobalRoleToAccount()
    {
        // Arrange
        SetupCommonMocks();
        var handler = BuildCapturingHandler();
        var command = BuildCommand(withOrganization: true);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert — membership is created for the org, and the account itself has no global roles
        Assert.True(result.AccountCreationResult?.Succeeded);
        Assert.True(handler.CreateMembershipCalled);
        Assert.Equal("org-1", handler.CapturedOrganizationId);
        Assert.Equal("r-maintainer", handler.CapturedRole?.Id);
        Assert.True(
            handler.CapturedAccount?.Roles == null || handler.CapturedAccount.Roles.Count == 0,
            "MaintainerRole must not be assigned globally to the account");
    }

    [Fact]
    public async Task Handle_WithoutOrganization_DoesNotCreateMembership()
    {
        // Arrange
        SetupCommonMocks();
        var handler = BuildCapturingHandler();
        var command = BuildCommand(withOrganization: false);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result.AccountCreationResult?.Succeeded);
        Assert.False(handler.CreateMembershipCalled);
    }

    [Fact]
    public async Task Handle_StoreWithoutEmailVerification_DoesNotMarkEmailConfirmed()
    {
        // Arrange (VCST-7207): registering an address is no proof of owning it
        SetupCommonMocks();
        ApplicationUser createdAccount = null;
        _accountServiceMock
            .Setup(x => x.CreateAccountAsync(It.IsAny<ApplicationUser>()))
            .Callback<ApplicationUser>(u => { u.Id = "user-1"; createdAccount = u; })
            .ReturnsAsync(IdentityResult.Success);
        var handler = BuildCapturingHandler();
        handler.Flow = ProfileExperienceApiModule.Data.ModuleConstants.RegistrationFlows.NoEmailVerification;

        // Act
        var result = await handler.Handle(BuildCommand(withOrganization: false), CancellationToken.None);

        // Assert — the account can sign in (not locked), but its email is not confirmed
        Assert.True(result.AccountCreationResult?.Succeeded);
        Assert.False(createdAccount.EmailConfirmed);
        Assert.Null(createdAccount.LockoutEnd);
    }

    [Fact]
    public async Task Handle_OrganizationWithMoreAddressesThanAllowed_ReportsErrorAndCreatesNoAccount()
    {
        // Registration is anonymous: the number of organization addresses is bounded like any other request
        SetupCommonMocks();
        _mapperMock
            .Setup(m => m.ToOrganization(It.IsAny<RegisteredOrganization>()))
            .Returns(new Organization
            {
                Id = "org-1",
                Name = "Test Org",
                Addresses = Enumerable.Range(0, 101).Select(i => new Address { Line1 = $"Street {i}" }).ToList(),
            });
        var handler = BuildCapturingHandler();

        var result = await handler.Handle(BuildCommand(withOrganization: true), CancellationToken.None);

        Assert.False(result.AccountCreationResult?.Succeeded);
        Assert.Contains(result.AccountCreationResult.Errors, x => x.Code == ProfileExperienceApiModule.Data.ModuleConstants.ValidationErrorCodes.TooManyAddresses);
        _accountServiceMock.Verify(x => x.CreateAccountAsync(It.IsAny<ApplicationUser>()), Times.Never);
    }

    [Theory]
    [InlineData(nameof(Organization), false)]
    [InlineData(nameof(Organization), true)]
    [InlineData(nameof(Contact), false)]
    [InlineData(nameof(Contact), true)]
    public async Task Handle_MemberSaveThrows_LeavesNoMembersBehind(string failingMemberType, bool failsAfterCommit)
    {
        // Arrange: IMemberService publishes MemberChangedEvent after the commit, so a failed save can still leave the member stored
        SetupCommonMocks();
        // The organization has no id until the commit assigns it
        _mapperMock
            .Setup(m => m.ToOrganization(It.IsAny<RegisteredOrganization>()))
            .Returns(new Organization { Name = "Test Org" });
        var storedMembers = new Dictionary<string, Member>();
        _memberServiceMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<Member[]>()))
            .Returns<Member[]>(members =>
            {
                var member = members.Single();
                var fails = member.MemberType == failingMemberType;
                if (!fails || failsAfterCommit)
                {
                    member.Id ??= "org-1";
                    storedMembers.Add(member.Id, member);
                }

                return fails ? Task.FromException(new InvalidOperationException("save failed")) : Task.CompletedTask;
            });
        _memberServiceMock
            .Setup(x => x.DeleteAsync(It.IsAny<string[]>(), It.IsAny<string[]>()))
            .Callback<string[], string[]>((ids, _) =>
            {
                foreach (var id in ids)
                {
                    storedMembers.Remove(id);
                }
            })
            .Returns(Task.CompletedTask);
        var handler = BuildCapturingHandler();

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(BuildCommand(withOrganization: true), CancellationToken.None));

        // Assert
        Assert.Equal("save failed", exception.Message);
        Assert.Empty(storedMembers);
    }

    [Fact]
    public async Task Handle_AccountCreationThrowsAfterStoringTheAccount_DeletesTheAccount()
    {
        // Arrange
        SetupCommonMocks();
        ApplicationUser storedAccount = null;
        _accountServiceMock
            .Setup(x => x.CreateAccountAsync(It.IsAny<ApplicationUser>()))
            .Callback<ApplicationUser>(account => storedAccount = account)
            .ThrowsAsync(new InvalidOperationException("account creation failed"));
        _accountServiceMock
            .Setup(x => x.GetAccountByIdAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => storedAccount?.Id == id ? storedAccount : null);
        _accountServiceMock
            .Setup(x => x.DeleteAccountAsync(It.IsAny<ApplicationUser>()))
            .Callback<ApplicationUser>(_ => storedAccount = null)
            .ReturnsAsync(IdentityResult.Success);
        var handler = BuildCapturingHandler();

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(BuildCommand(withOrganization: true), CancellationToken.None));

        // Assert
        Assert.Null(storedAccount);
        VerifyOrganizationAndContactDeleted();
    }

    [Fact]
    public async Task Handle_MembershipCreationThrows_DeletesAccountAndMembers()
    {
        // Arrange
        SetupCommonMocks();
        SetupStoredAccount(IdentityResult.Success);
        var handler = BuildCapturingHandler();
        handler.MembershipException = new InvalidOperationException("membership failed");

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(BuildCommand(withOrganization: true), CancellationToken.None));

        // Assert
        Assert.Equal("membership failed", exception.Message);
        VerifyOrganizationAndContactDeleted();
        _accountServiceMock.Verify(x => x.DeleteAccountAsync(It.Is<ApplicationUser>(u => u.Id == "user-1")), Times.Once);
    }

    [Fact]
    public async Task Handle_MemberDeletionThrowsDuringRollback_DeletesTheAccountAndRethrowsTheOriginalException()
    {
        // Arrange
        SetupCommonMocks();
        SetupStoredAccount(IdentityResult.Success);
        var rollbackException = new InvalidOperationException("member deletion failed");
        _memberServiceMock
            .Setup(x => x.DeleteAsync(It.IsAny<string[]>(), It.IsAny<string[]>()))
            .ThrowsAsync(rollbackException);
        var handler = BuildCapturingHandler();
        handler.MembershipException = new InvalidOperationException("membership failed");

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(BuildCommand(withOrganization: true), CancellationToken.None));

        // Assert
        Assert.Equal("membership failed", exception.Message);
        _accountServiceMock.Verify(x => x.DeleteAccountAsync(It.Is<ApplicationUser>(u => u.Id == "user-1")), Times.Once);
        VerifyErrorLogged(rollbackException);
    }

    [Fact]
    public async Task Handle_AccountDeletionFailsDuringRollback_LogsTheError()
    {
        // Arrange
        SetupCommonMocks();
        SetupStoredAccount(IdentityResult.Failed(new IdentityError { Code = "ConcurrencyFailure" }));
        var handler = BuildCapturingHandler();
        handler.MembershipException = new InvalidOperationException("membership failed");

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(BuildCommand(withOrganization: true), CancellationToken.None));

        // Assert
        VerifyErrorLogged(exception: null);
    }

    private void SetupStoredAccount(IdentityResult deletionResult)
    {
        _accountServiceMock
            .Setup(x => x.GetAccountByIdAsync("user-1"))
            .ReturnsAsync(new ApplicationUser { Id = "user-1" });
        _accountServiceMock
            .Setup(x => x.DeleteAccountAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(deletionResult);
    }

    private void VerifyOrganizationAndContactDeleted()
    {
        _memberServiceMock.Verify(
            x => x.DeleteAsync(It.Is<string[]>(ids => ids.Length == 2 && ids[0] == "org-1"), It.IsAny<string[]>()),
            Times.Once);
    }

    private void VerifyErrorLogged(Exception exception)
    {
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                exception,
                It.IsAny<Func<It.IsAnyType, Exception, string>>()),
            Times.Once);
    }

    private void SetupCommonMocks()
    {
        _mapperMock
            .Setup(m => m.ToOrganization(It.IsAny<RegisteredOrganization>()))
            .Returns(new Organization { Id = "org-1", Name = "Test Org" });

        _mapperMock
            .Setup(m => m.ToContact(It.IsAny<RegisteredContact>()))
            .Returns(new Contact { FirstName = "John", LastName = "Doe" });

        _memberServiceMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<Member[]>()))
            .Returns(Task.CompletedTask);

        _accountServiceMock
            .Setup(x => x.CreateAccountAsync(It.IsAny<ApplicationUser>()))
            .Callback<ApplicationUser>(u => u.Id = "user-1")
            .ReturnsAsync(IdentityResult.Success);
    }

    private static RegisterRequestCommand BuildCommand(bool withOrganization) => new()
    {
        StoreId = "store-1",
        LanguageCode = "en-US",
        Account = new Account { UserName = "john.doe", Email = "john@example.com", Password = "Test1234!" },
        Contact = new RegisteredContact { FirstName = "John", LastName = "Doe" },
        Organization = withOrganization ? new RegisteredOrganization { Name = "Test Org" } : null,
    };

    private static IOptions<InputValidationOptions> DisabledValidationOptions() =>
        Options.Create(new InputValidationOptions
        {
            NameValidationPattern = null,
            EnableNoHtmlTagsValidation = false,
            EnableScriptInjectionValidation = false,
        });

    private ExposedHandler BuildExposedHandler()
    {
        var opts = DisabledValidationOptions();
        return new ExposedHandler(
            _mapperMock.Object, _dynamicPropertyUpdaterMock.Object,
            _memberServiceMock.Object, _storeServiceMock.Object,
            _notificationSearchServiceMock.Object, _notificationSenderMock.Object,
            _accountServiceMock.Object,
            new NewContactValidator(opts), new AccountValidator(opts),
            new AddressValidator(opts), new OrganizationValidator(opts),
            Options.Create(new FrontendSecurityOptions { OrganizationMaintainerRole = "org-maintainer" }),
            _mediatorMock.Object, _membershipServiceMock.Object);
    }

    private CapturingHandler BuildCapturingHandler()
    {
        var opts = DisabledValidationOptions();
        return new CapturingHandler(
            _mapperMock.Object, _dynamicPropertyUpdaterMock.Object,
            _memberServiceMock.Object, _storeServiceMock.Object,
            _notificationSearchServiceMock.Object, _notificationSenderMock.Object,
            _accountServiceMock.Object,
            new NewContactValidator(opts), new AccountValidator(opts),
            new AddressValidator(opts), new OrganizationValidator(opts),
            Options.Create(new FrontendSecurityOptions { OrganizationMaintainerRole = "org-maintainer" }),
            _mediatorMock.Object, _membershipServiceMock.Object, _loggerMock.Object);
    }

    private sealed class ExposedHandler(
        IProfileExperienceApiModuleMapper mapper, IDynamicPropertyUpdaterService dynamicPropertyUpdater,
        IMemberService memberService, IStoreService storeService,
        INotificationSearchService notificationSearchService, INotificationSender notificationSender,
        IAccountService accountService,
        NewContactValidator contactValidator, AccountValidator accountValidator,
        AddressValidator addressValidator, OrganizationValidator organizationValidator,
        IOptions<FrontendSecurityOptions> securityOptions, IMediator mediator,
        IOrganizationMembershipService organizationMembershipService)
        : RegisterRequestCommandHandler(mapper, dynamicPropertyUpdater, memberService, storeService,
            notificationSearchService, notificationSender, accountService,
            contactValidator, accountValidator, addressValidator, organizationValidator,
            securityOptions, mediator, organizationMembershipService)
    {
        public Task InvokeCreateOrganizationMembershipAsync(ApplicationUser account, string organizationId, Role role)
            => CreateOrganizationMembershipAsync(account, organizationId, role);
    }

    private sealed class CapturingHandler(
        IProfileExperienceApiModuleMapper mapper, IDynamicPropertyUpdaterService dynamicPropertyUpdater,
        IMemberService memberService, IStoreService storeService,
        INotificationSearchService notificationSearchService, INotificationSender notificationSender,
        IAccountService accountService,
        NewContactValidator contactValidator, AccountValidator accountValidator,
        AddressValidator addressValidator, OrganizationValidator organizationValidator,
        IOptions<FrontendSecurityOptions> securityOptions, IMediator mediator,
        IOrganizationMembershipService organizationMembershipService,
        ILogger<RegisterRequestCommandHandler> logger)
        : RegisterRequestCommandHandler(mapper, dynamicPropertyUpdater, memberService, storeService,
            notificationSearchService, notificationSender, accountService,
            contactValidator, accountValidator, addressValidator, organizationValidator,
            securityOptions, mediator, organizationMembershipService,
            Options.Create(new InputValidationOptions()), logger)
    {
        public string Flow { get; set; } = "";

        public Exception MembershipException { get; set; }

        public bool CreateMembershipCalled { get; private set; }
        public ApplicationUser CapturedAccount { get; private set; }
        public string CapturedOrganizationId { get; private set; }
        public Role CapturedRole { get; private set; }

        protected override Task BeforeProcessRequestAsync(
            RegisterRequestCommand request,
            RegisterOrganizationResult result,
            CancellationTokenSource tokenSource)
        {
            // Bypass store/role lookup. Protected properties with private setters require reflection.
            SetProtected("CurrentStore", new Store { Id = "store-1", DefaultCurrency = "USD", DefaultLanguage = "en-US" });
            SetProtected("EmailVerificationFlow", Flow);
            SetProtected("DefaultContactStatus", "Active");
            SetProtected("DefaultOrganizationStatus", "Active");
            SetProtected("MaintainerRole", new Role { Id = "r-maintainer", Name = "org-maintainer" });
            return Task.CompletedTask;
        }

        protected override Task CreateOrganizationMembershipAsync(ApplicationUser account, string organizationId, Role role)
        {
            CreateMembershipCalled = true;
            CapturedAccount = account;
            CapturedOrganizationId = organizationId;
            CapturedRole = role;
            return MembershipException is null ? Task.CompletedTask : Task.FromException(MembershipException);
        }

        private void SetProtected(string name, object value) =>
            typeof(RegisterRequestCommandHandler)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
                .SetValue(this, value);
    }
}
