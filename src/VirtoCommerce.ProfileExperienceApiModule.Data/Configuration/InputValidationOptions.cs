namespace VirtoCommerce.ProfileExperienceApiModule.Data.Configuration
{
    public class InputValidationOptions
    {
        public string NameValidationPattern { get; set; } = @"^[\p{L}\p{M}\s'\-\.]+$";

        public string OrganizationNameValidationPattern { get; set; } = @"^[\p{L}\p{M}\p{N}\s'\-\.&#/,()]+$";

        public bool EnableNoHtmlTagsValidation { get; set; } = true;

        public bool EnableScriptInjectionValidation { get; set; } = true;

        /// <summary>
        /// The most addresses one updateMemberAddresses, updateContact, updateOrganization or requestRegistration request can send.
        /// Zero or less turns the limit off.
        /// </summary>
        public int MaxAddressesPerRequest { get; set; } = 100;

        /// <summary>
        /// The most addresses updateMemberAddresses can add up to in one contact's or organization's address book.
        /// A larger address book is kept and can still be edited; it cannot grow. Zero or less turns the limit off.
        /// </summary>
        public int MaxAddressesPerMember { get; set; } = 1000;
    }
}
