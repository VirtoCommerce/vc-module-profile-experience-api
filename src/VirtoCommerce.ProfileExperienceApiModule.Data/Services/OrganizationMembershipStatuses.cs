using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Services;

/// <summary>
/// Effective membership statuses of contacts in an organization: the membership status of their accounts when there is one,
/// otherwise the contact's own status.
/// </summary>
public static class OrganizationMembershipStatuses
{
    /// <summary>
    /// The effective status of each contact in the organization, by contact id. The memberships of all their accounts are read
    /// in one request; with several accounts, a non-blocking membership of any of them wins.
    /// </summary>
    public static async Task<IDictionary<string, string>> ResolveAsync(
        IEnumerable<Contact> contacts,
        string organizationId,
        IOrganizationMembershipSearchService organizationMembershipSearchService)
    {
        var contactList = (contacts ?? []).Where(x => !string.IsNullOrEmpty(x?.Id)).ToList();
        var userIds = contactList
            .SelectMany(x => x.SecurityAccounts ?? [])
            .Select(x => x?.Id)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var statusesByUser = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (userIds.Count > 0)
        {
            var searchResult = await organizationMembershipSearchService.SearchAsync(new OrganizationMembershipSearchCriteria
            {
                OrganizationId = organizationId,
                UserIds = userIds,
                Take = userIds.Count,
            });

            foreach (var membership in (searchResult?.Results ?? []).Where(x => !string.IsNullOrEmpty(x.UserId) && !string.IsNullOrEmpty(x.Status)))
            {
                if (!statusesByUser.TryGetValue(membership.UserId, out var statuses))
                {
                    statusesByUser[membership.UserId] = statuses = [];
                }
                statuses.Add(membership.Status);
            }
        }

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var contact in contactList)
        {
            var statuses = (contact.SecurityAccounts ?? [])
                .Where(x => !string.IsNullOrEmpty(x?.Id) && statusesByUser.ContainsKey(x.Id))
                .SelectMany(x => statusesByUser[x.Id])
                .ToList();

            var membershipStatus = statuses.FirstOrDefault(x => !CustomerModuleConstants.MembershipStatuses.IsBlocking(x)) ?? statuses.FirstOrDefault();
            result[contact.Id] = OrganizationMembership.ResolveEffectiveStatus(membershipStatus, contact.Status);
        }

        return result;
    }

    /// <summary>
    /// Whether the status makes the contact an active member: invited, rejected and removed contacts are not; a locked member is.
    /// </summary>
    public static bool IsActive(string effectiveStatus)
    {
        return !CustomerModuleConstants.MembershipStatuses.IsBlocking(effectiveStatus);
    }
}
