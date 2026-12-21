using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Services
{
    public class AccountsServiceTests
    {
        private readonly Mock<UserManager<ApplicationUser>> _userManagerMock = new(Mock.Of<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);
        private readonly Mock<IUserLockoutService> _lockoutServiceMock = new();
        private readonly Mock<IServiceScope> _scopeMock = new();

        private AccountsService CreateService()
        {
            return new AccountsService(
                () => _userManagerMock.Object,
                () => null,
                () => (_lockoutServiceMock.Object, _scopeMock.Object));
        }

        [Fact]
        public async Task LockAccountByIdAsync_UserExists_LocksThroughLockoutService()
        {
            // Arrange
            var user = new ApplicationUser { Id = "user-1" };
            _userManagerMock.Setup(x => x.FindByIdAsync(user.Id)).ReturnsAsync(user);
            _lockoutServiceMock.Setup(x => x.LockAsync(user)).ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await CreateService().LockAccountByIdAsync(user.Id);

            // Assert
            Assert.True(result.Succeeded);
            _lockoutServiceMock.Verify(x => x.LockAsync(user), Times.Once);
            _scopeMock.Verify(x => x.Dispose(), Times.Once);
        }

        [Fact]
        public async Task LockAccountByIdAsync_SessionsNotTerminated_ReturnsFailedResult()
        {
            // Arrange
            var user = new ApplicationUser { Id = "user-1" };
            var failed = IdentityResult.Failed(new IdentityError { Code = "sessions_not_terminated" });
            _userManagerMock.Setup(x => x.FindByIdAsync(user.Id)).ReturnsAsync(user);
            _lockoutServiceMock.Setup(x => x.LockAsync(user)).ReturnsAsync(failed);

            // Act
            var result = await CreateService().LockAccountByIdAsync(user.Id);

            // Assert
            Assert.Same(failed, result);
        }

        [Fact]
        public async Task LockAccountByIdAsync_UserNotFound_ReturnsNullAndDoesNotLock()
        {
            // Arrange
            _userManagerMock.Setup(x => x.FindByIdAsync("missing")).ReturnsAsync((ApplicationUser)null);

            // Act
            var result = await CreateService().LockAccountByIdAsync("missing");

            // Assert
            Assert.Null(result);
            _lockoutServiceMock.Verify(x => x.LockAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        [Fact]
        public async Task UnlockAccountByIdAsync_UserWithoutLockoutEnd_UnlocksThroughLockoutService()
        {
            // Arrange
            var user = new ApplicationUser { Id = "user-1", LockoutEnd = null };
            _userManagerMock.Setup(x => x.FindByIdAsync(user.Id)).ReturnsAsync(user);
            _lockoutServiceMock.Setup(x => x.UnlockAsync(user)).ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await CreateService().UnlockAccountByIdAsync(user.Id);

            // Assert
            Assert.True(result.Succeeded);
            _lockoutServiceMock.Verify(x => x.UnlockAsync(user), Times.Once);
            _scopeMock.Verify(x => x.Dispose(), Times.Once);
        }

        [Fact]
        public async Task UnlockAccountByIdAsync_UserNotFound_ReturnsNullAndDoesNotUnlock()
        {
            // Arrange
            _userManagerMock.Setup(x => x.FindByIdAsync("missing")).ReturnsAsync((ApplicationUser)null);

            // Act
            var result = await CreateService().UnlockAccountByIdAsync("missing");

            // Assert
            Assert.Null(result);
            _lockoutServiceMock.Verify(x => x.UnlockAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }
    }
}
