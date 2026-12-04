namespace VirtoCommerce.ProfileExperienceApiModule.Data
{
    public static class ModuleConstants
    {
        public static class Security
        {
            public static class Permissions
            {
                public const string MyOrganizationEdit = "xapi:my_organization:edit";
                public const string MyOrganizationUserInvite = "xapi:my_organization:user:invite";
                public const string MyOrganizationOrderView = "xapi:my_organization:order:view";

                /// <summary>
                /// Change and delete addresses of the current organization's address book. Any member may add new addresses.
                /// </summary>
                public const string MyOrganizationAddressEdit = "xapi:my_organization:address:edit";

                public static string[] AllPermissions { get; } = { MyOrganizationEdit, MyOrganizationUserInvite, MyOrganizationOrderView, MyOrganizationAddressEdit };
            }
        }

        public static class ContactStatuses
        {
            public const string Locked = "Locked";
            public const string Invited = "Invited";
            public const string Approved = "Approved";
        }

        public static class RegistrationFlows
        {
            public const string NoEmailVerification = "NoEmailVerification";
            public const string EmailVerificationOptional = "EmailVerificationOptional";
            public const string EmailVerificationRequired = "EmailVerificationRequired";
        }

        public static class ValidationErrorCodes
        {
            public const string InvalidCharacters = "InvalidCharacters";
            public const string HtmlTagsNotAllowed = "HtmlTagsNotAllowed";
            public const string UnsafeContent = "UnsafeContent";
            public const string InvalidEmail = "InvalidEmail";
            public const string EmailNotConfirmed = "EmailNotConfirmed";
            public const string EmailChangeNotAllowed = "EmailChangeNotAllowed";
            public const string TooManyAddresses = "TooManyAddresses";
        }
    }
}
