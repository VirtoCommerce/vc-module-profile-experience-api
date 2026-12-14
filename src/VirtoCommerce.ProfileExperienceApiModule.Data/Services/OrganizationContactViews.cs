using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Services;

/// <summary>
/// The contacts of an organization as its members see them. A contact whose membership in the organization is not active
/// (invited, rejected or removed) is shown with its invitation data only: an invited existing customer has not agreed to
/// share a profile with the organization yet.
/// </summary>
public static class OrganizationContactViews
{
    /// <summary>
    /// The ids of the contacts whose effective membership status in the organization is not active. A locked member is active:
    /// the organization manages it.
    /// </summary>
    public static async Task<ISet<string>> GetInactiveMemberIdsAsync(
        IEnumerable<Member> members,
        string organizationId,
        IOrganizationMembershipSearchService organizationMembershipSearchService)
    {
        var contacts = (members ?? []).OfType<Contact>().Where(x => !string.IsNullOrEmpty(x.Id)).ToList();
        var userIds = contacts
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

        return contacts
            .Where(x => !IsActive(x, statusesByUser))
            .Select(x => x.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The invitation view of a contact: its id, status, the e-mail addresses of its accounts and the organization.
    /// Names, phones, addresses, birth date, notes, dynamic properties and account details are left out.
    /// </summary>
    public static Contact ToInvitationView(Contact contact, string organizationId)
    {
        ArgumentNullException.ThrowIfNull(contact);

        var accounts = (contact.SecurityAccounts ?? [])
            .Where(x => x != null)
            .Select(x => new ApplicationUser { Id = x.Id, Email = x.Email, UserName = x.Email ?? string.Empty })
            .ToList();

        var result = AbstractTypeFactory<Contact>.TryCreateInstance();
        result.Id = contact.Id;
        result.MemberType = contact.MemberType;
        result.Status = contact.Status;
        result.FirstName = string.Empty;
        result.LastName = string.Empty;
        result.FullName = string.Empty;
        result.About = string.Empty;
        result.SecurityAccounts = accounts;
        result.Emails = accounts.Select(x => x.Email).Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        result.Phones = [];
        result.Addresses = [];
        result.Groups = [];
        result.Notes = [];
        result.DynamicProperties = [];
        result.SeoInfos = [];
        result.Organizations = string.IsNullOrEmpty(organizationId) ? [] : [organizationId];
        result.AssociatedOrganizations = [];

        return result;
    }

    private static bool IsActive(Contact contact, Dictionary<string, List<string>> statusesByUser)
    {
        var statuses = (contact.SecurityAccounts ?? [])
            .Where(x => !string.IsNullOrEmpty(x?.Id) && statusesByUser.ContainsKey(x.Id))
            .SelectMany(x => statusesByUser[x.Id])
            .ToList();

        // With several accounts, a non-blocking membership of any of them wins
        var membershipStatus = statuses.FirstOrDefault(x => !CustomerModuleConstants.MembershipStatuses.IsBlocking(x)) ?? statuses.FirstOrDefault();
        var effectiveStatus = OrganizationMembership.ResolveEffectiveStatus(membershipStatus, contact.Status);

        return !CustomerModuleConstants.MembershipStatuses.IsBlocking(effectiveStatus);
    }
}
