namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    public class SearchContactsQuery : SearchMembersQueryBase
    {
        /// <summary>
        /// With <see cref="SearchMembersQueryBase.MemberId"/> set to an organization: also resolve each contact's effective
        /// membership status in it, returned in <see cref="OrganizationContactSearchResult.MembershipStatuses"/>.
        /// </summary>
        public bool IncludeMembershipStatus { get; set; }
    }
}
