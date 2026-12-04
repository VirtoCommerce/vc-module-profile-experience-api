using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.NotificationsModule.Core.Services;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.NotificationsModule.Core.Types;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using Xunit;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;
using StoreSettings = VirtoCommerce.StoreModule.Core.ModuleConstants.Settings.General;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Handlers
{
    /// <summary>
    /// VCST-7207: invite acceptance, verification mails and address batches.
    /// </summary>
    public class HandlerHardeningTests
    {
        private const string UserId = "user-1";
        private const string OrgId = "org-1";

        [Fact]
        public async Task AcceptInvite_UnconfirmedEmail_IsRejected()
        {
            // Arrange — invites are addressed by email, so the account must own that address
            var membershipService = new Mock<IOrganizationMembershipService>();
            var handler = CreateAcceptHandler(new ApplicationUser { Id = UserId, EmailConfirmed = false }, membershipService);

            // Act
            var act = () => handler.Handle(new AcceptOrganizationInviteCommand { UserId = UserId, OrganizationId = OrgId }, CancellationToken.None);

            // Assert
            var exception = await Assert.ThrowsAsync<ValidationException>(act);
            Assert.Contains(exception.Errors, x => x.ErrorCode == "EmailNotConfirmed");
            membershipService.Verify(x => x.SetStatusAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task AcceptInvite_ConfirmedEmail_ApprovesMembership()
        {
            // Arrange
            var membershipService = new Mock<IOrganizationMembershipService>();
            var handler = CreateAcceptHandler(new ApplicationUser { Id = UserId, EmailConfirmed = true }, membershipService);

            // Act
            await handler.Handle(new AcceptOrganizationInviteCommand { UserId = UserId, OrganizationId = OrgId }, CancellationToken.None);

            // Assert
            membershipService.Verify(x => x.SetStatusAsync("membership-1", CustomerModuleConstants.MembershipStatuses.Approved), Times.Once);
        }

        [Fact]
        public async Task SendVerifyEmail_AlreadyConfirmed_SendsNothing()
        {
            // Arrange
            var user = new ApplicationUser { Id = UserId, StoreId = "store-1", Email = "anna@acme.com", EmailConfirmed = true };
            var userManager = CreateUserManager(user);
            var storeService = new Mock<IStoreService>();
            storeService
                .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([new Store { Id = "store-1", Url = "https://shop.example", Email = "shop@example.com", Settings = [new ObjectSettingEntry(StoreSettings.EmailVerificationEnabled) { Value = true }] }]);
            var notificationSender = new Mock<INotificationSender>();
            var handler = new SendVerifyEmailCommandHandler(() => userManager.Object, storeService.Object, Mock.Of<INotificationSearchService>(), notificationSender.Object);

            // Act
            var result = await handler.Handle(new SendVerifyEmailCommand("store-1", null, null, UserId), CancellationToken.None);

            // Assert
            Assert.True(result);
            notificationSender.Verify(x => x.ScheduleSendNotificationAsync(It.IsAny<NotificationsModule.Core.Model.Notification>()), Times.Never);
        }

        [Fact]
        public async Task SendVerifyEmail_UnconfirmedInStoreWithoutVerification_SendsMail()
        {
            // Arrange — accepting an organization invite needs a confirmed email, also in stores that skip verification at registration
            var user = new ApplicationUser { Id = UserId, StoreId = "store-1", Email = "anna@acme.com", EmailConfirmed = false };
            var userManager = CreateUserManager(user);
            userManager.Setup(x => x.GenerateEmailConfirmationTokenAsync(user)).ReturnsAsync("token");
            var storeService = new Mock<IStoreService>();
            storeService
                .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([new Store { Id = "store-1", Url = "https://shop.example", Email = "shop@example.com", Settings = [new ObjectSettingEntry(StoreSettings.EmailVerificationEnabled) { Value = false }] }]);
            var notificationSearch = new Mock<INotificationSearchService>();
            notificationSearch
                .Setup(x => x.SearchNotificationsAsync(It.IsAny<NotificationsModule.Core.Model.NotificationSearchCriteria>()))
                .ReturnsAsync(new NotificationsModule.Core.Model.NotificationSearchResult { Results = [new ConfirmationEmailNotification()], TotalCount = 1 });
            var notificationSender = new Mock<INotificationSender>();
            var handler = new SendVerifyEmailCommandHandler(() => userManager.Object, storeService.Object, notificationSearch.Object, notificationSender.Object);

            // Act
            await handler.Handle(new SendVerifyEmailCommand("store-1", null, null, UserId), CancellationToken.None);

            // Assert
            notificationSender.Verify(x => x.ScheduleSendNotificationAsync(It.IsAny<NotificationsModule.Core.Model.Notification>()), Times.Once);
        }

        [Fact]
        public async Task UpdateMemberAddresses_TooManyAddresses_IsRejected()
        {
            // Arrange
            var repository = new Mock<IMemberAggregateRootRepository>();
            var handler = new UpdateMemberAddressesCommandHandler(repository.Object, new AddressValidator(Options.Create(new InputValidationOptions())));
            var addresses = Enumerable.Range(0, 101).Select(i => new Address { Line1 = $"{i} Main St", City = "Springfield", CountryCode = "USA", PostalCode = "12345" }).ToList();

            // Act
            var act = () => handler.Handle(new UpdateMemberAddressesCommand("member-1", addresses), CancellationToken.None);

            // Assert
            await Assert.ThrowsAsync<ValidationException>(act);
            repository.Verify(x => x.SaveAsync(It.IsAny<IMemberAggregateRoot>()), Times.Never);
        }

        private static AcceptOrganizationInviteCommandHandler CreateAcceptHandler(ApplicationUser user, Mock<IOrganizationMembershipService> membershipService)
        {
            var searchService = new Mock<IOrganizationMembershipSearchService>();
            searchService
                .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(new OrganizationMembershipSearchResult
                {
                    Results = [new OrganizationMembership { Id = "membership-1", UserId = UserId, OrganizationId = OrgId, Status = CustomerModuleConstants.MembershipStatuses.Invited }],
                });

            var userManager = CreateUserManager(user);

            return new AcceptOrganizationInviteCommandHandler(
                Mock.Of<IContactAggregateRepository>(),
                membershipService.Object,
                searchService.Object,
                () => userManager.Object);
        }

        private static Mock<UserManager<ApplicationUser>> CreateUserManager(ApplicationUser user)
        {
            var userManager = new Mock<UserManager<ApplicationUser>>(Mock.Of<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);
            userManager.Setup(x => x.FindByIdAsync(user.Id)).ReturnsAsync(user);

            return userManager;
        }
    }
}
