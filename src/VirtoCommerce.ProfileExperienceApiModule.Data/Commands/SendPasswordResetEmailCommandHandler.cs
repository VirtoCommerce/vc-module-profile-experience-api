using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Identity;
using VirtoCommerce.NotificationsModule.Core.Extensions;
using VirtoCommerce.NotificationsModule.Core.Services;
using VirtoCommerce.NotificationsModule.Core.Types;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands;

public class SendPasswordResetEmailCommandHandler : IRequestHandler<SendPasswordResetEmailCommand, bool>
{
    private readonly Func<UserManager<ApplicationUser>> _userManagerFactory;
    private readonly INotificationSearchService _notificationSearchService;
    private readonly INotificationSender _notificationSender;
    private readonly IStoreService _storeService;

    public SendPasswordResetEmailCommandHandler(
        Func<UserManager<ApplicationUser>> userManagerFactory,
        INotificationSearchService notificationSearchService,
        INotificationSender notificationSender,
        IStoreService storeService)
    {
        _userManagerFactory = userManagerFactory;
        _notificationSearchService = notificationSearchService;
        _notificationSender = notificationSender;
        _storeService = storeService;
    }

    public virtual async Task<bool> Handle(SendPasswordResetEmailCommand request, CancellationToken cancellationToken)
    {
        // Checked before the user lookup, so the answer does not depend on whether the user exists
        EnsureSafeUrlSuffix(request);

        using var userManager = _userManagerFactory();

        var user = await FindUserAsync(request, userManager);

        if (user == null ||
            user.Email.IsNullOrEmpty() ||
            (user.LockoutEnd != null && DateTime.UtcNow < user.LockoutEnd))
        {
            return true;
        }

        var storeId = request.StoreId ?? user.StoreId;

        if (storeId.IsNullOrEmpty())
        {
            return true;
        }

        var store = await _storeService.GetByIdAsync(storeId);

        if (store == null ||
            store.Url.IsNullOrEmpty() ||
            store.Email.IsNullOrEmpty())
        {
            return true;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);

        await ScheduleSendNotificationAsync(request, user, storeId, store, token);

        return true;
    }

    /// <summary>
    /// The suffix goes into a mailed link that carries a live reset token, so only a plain relative path is accepted.
    /// </summary>
    protected virtual void EnsureSafeUrlSuffix(SendPasswordResetEmailCommand request)
    {
        if (!request.UrlSuffix.IsSafeUrlSuffix())
        {
            throw new ValidationException([
                new ValidationFailure(nameof(request.UrlSuffix), "'Url Suffix' must be a relative path of letters, digits, '-', '_', '.', '~' and '/'.")
                {
                    ErrorCode = ModuleConstants.ValidationErrorCodes.InvalidCharacters,
                },
            ]);
        }
    }

    protected virtual async Task<ApplicationUser> FindUserAsync(SendPasswordResetEmailCommand request, UserManager<ApplicationUser> userManager)
    {
        return await userManager.FindByNameAsync(request.LoginOrEmail)
            ?? await userManager.FindByEmailAsync(request.LoginOrEmail);
    }

    protected virtual async Task ScheduleSendNotificationAsync(SendPasswordResetEmailCommand request, ApplicationUser user, string storeId, Store store, string token)
    {
        var notification = await _notificationSearchService.GetNotificationAsync<ResetPasswordEmailNotification>(new TenantIdentity(storeId, nameof(Store)));

        notification.Url = $"{store.Url.TrimLastSlash()}{request.UrlSuffix.NormalizeUrlSuffix()}?userId={user.Id}&token={Uri.EscapeDataString(token)}";
        notification.To = user.Email;
        notification.From = store.Email;
        notification.LanguageCode = request.CultureName ?? store.DefaultLanguage;

        await _notificationSender.ScheduleSendNotificationAsync(notification);
    }
}
