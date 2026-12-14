using System.Linq;
using VirtoCommerce.CustomerModule.Core.Model;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Helpers
{
    /// <summary>
    /// AutoFixture fills strings with GUIDs, which the contact and organization validators reject
    /// (codes longer than their limits, emails without '@'). Replaces those values with valid ones.
    /// </summary>
    public static class ValidMemberData
    {
        public static T MakeValid<T>(this T member)
            where T : Member
        {
            member.Emails = member.Emails?.Select((_, i) => $"member{i}@example.com").ToList();

            foreach (var address in member.Addresses ?? [])
            {
                address.MakeValid();
            }

            if (member is Contact contact)
            {
                contact.TimeZone = "UTC";
                contact.DefaultLanguage = "en-US";
                contact.CurrencyCode = "USD";
                contact.PhotoUrl = "https://example.com/photo.png";
            }

            return member;
        }

        public static Address MakeValid(this Address address)
        {
            address.Email = "address@example.com";
            address.PostalCode = "12345";
            address.Zip = "12345";
            address.CountryCode = "USA";

            return address;
        }
    }
}
