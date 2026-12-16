using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Model.Search;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Xapi.Core.Infrastructure;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Queries;

public class ResolveInvitationSearchExclusionsQueryHandler : IQueryHandler<ResolveInvitationSearchExclusionsQuery, ContactIdFilterResult>
{
    private readonly IMemberSearchService _memberSearchService;
    private readonly IOrganizationMembershipSearchService _organizationMembershipService;

    public ResolveInvitationSearchExclusionsQueryHandler(
        IMemberSearchService memberSearchService,
        IOrganizationMembershipSearchService organizationMembershipService)
    {
        _memberSearchService = memberSearchService;
        _organizationMembershipService = organizationMembershipService;
    }

    public virtual async Task<ContactIdFilterResult> Handle(ResolveInvitationSearchExclusionsQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Keyword))
        {
            return new ContactIdFilterResult { FilterRequired = false, Ids = [] };
        }

        var membershipsTask = _organizationMembershipService.SearchAllNoCloneAsync(
            new OrganizationMembershipSearchCriteria { OrganizationId = request.OrganizationId });
        var contactsTask = _memberSearchService.SearchAllAsync(
            new MembersSearchCriteria { MemberId = request.OrganizationId, MemberType = nameof(Contact) });

        await Task.WhenAll(membershipsTask, contactsTask);

        var membershipByUserId = membershipsTask.Result
            .Where(x => !string.IsNullOrEmpty(x.UserId))
            .GroupBy(x => x.UserId)
            .ToDictionary(x => x.Key, x => x.First());

        var keyword = request.Keyword.Trim();
        var excludedIds = contactsTask.Result
            .OfType<Contact>()
            .Where(contact => IsInvitationView(contact, membershipByUserId) && !EmailsContain(contact, keyword))
            .Select(contact => contact.Id)
            .ToList();

        return new ContactIdFilterResult { FilterRequired = excludedIds.Count > 0, Ids = excludedIds };
    }

    // The same status the member list shows for the contact (see ContactType's invitation view)
    private static bool IsInvitationView(Contact contact, Dictionary<string, OrganizationMembership> membershipByUserId)
    {
        var membership = (contact.SecurityAccounts ?? [])
            .Where(x => !string.IsNullOrEmpty(x?.Id))
            .Select(x => membershipByUserId.GetValueOrDefault(x.Id))
            .FirstOrDefault(x => x != null);

        var effectiveStatus = OrganizationMembership.ResolveEffectiveStatus(membership?.Status, contact.Status);

        return CustomerModuleConstants.MembershipStatuses.IsBlocking(effectiveStatus);
    }

    private static bool EmailsContain(Contact contact, string keyword)
    {
        return (contact.SecurityAccounts ?? [])
            .Select(x => x?.Email)
            .Any(x => !x.IsNullOrEmpty() && x.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }
}
