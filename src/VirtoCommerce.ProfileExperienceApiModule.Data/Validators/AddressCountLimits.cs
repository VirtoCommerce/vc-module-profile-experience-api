using System.Collections.Generic;
using FluentValidation;
using FluentValidation.Results;
using VirtoCommerce.CustomerModule.Core.Model;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Validators
{
    /// <summary>
    /// Bounds how many addresses one request sends and how large a member's address book can grow.
    /// </summary>
    public static class AddressCountLimits
    {
        public static bool IsExceeded(int count, int maxCount)
        {
            return maxCount > 0 && count > maxCount;
        }

        public static string GetRequestLimitMessage(int maxCount)
        {
            return $"No more than {maxCount} addresses can be saved at once.";
        }

        public static ValidationFailure ValidateRequest(IList<Address> addresses, int maxCount, string propertyName = nameof(Member.Addresses))
        {
            if (addresses == null || !IsExceeded(addresses.Count, maxCount))
            {
                return null;
            }

            return new ValidationFailure(propertyName, GetRequestLimitMessage(maxCount))
            {
                ErrorCode = ModuleConstants.ValidationErrorCodes.TooManyAddresses,
            };
        }

        public static ValidationFailure ValidateMember(int countBefore, int countAfter, int maxCount, string propertyName = nameof(Member.Addresses))
        {
            // An address book that is already larger can still be edited and cleaned up; it only cannot grow
            if (countAfter <= countBefore || !IsExceeded(countAfter, maxCount))
            {
                return null;
            }

            return new ValidationFailure(propertyName, $"An address book can hold no more than {maxCount} addresses.")
            {
                ErrorCode = ModuleConstants.ValidationErrorCodes.TooManyAddresses,
            };
        }

        public static void EnsureValid(ValidationFailure failure)
        {
            if (failure != null)
            {
                throw new ValidationException([failure]);
            }
        }
    }
}
