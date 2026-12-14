using System;
using System.Collections.Generic;
using VirtoCommerce.CustomerModule.Core.Model.Search;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    /// <summary>
    /// Contacts of a search, with their effective membership status in the searched organization when it was asked for.
    /// </summary>
    public class OrganizationContactSearchResult : MemberSearchResult
    {
        /// <summary>
        /// The effective membership status in the searched organization, by contact id.
        /// </summary>
        public IDictionary<string, string> MembershipStatuses { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }
}
