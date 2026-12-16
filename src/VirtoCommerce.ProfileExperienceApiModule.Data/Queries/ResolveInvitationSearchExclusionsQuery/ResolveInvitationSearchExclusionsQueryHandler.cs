using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Model.Search;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.SearchModule.Core.Model;
using VirtoCommerce.SearchModule.Core.Services;
using VirtoCommerce.Xapi.Core.Infrastructure;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Queries;

public class ResolveInvitationSearchExclusionsQueryHandler : IQueryHandler<ResolveInvitationSearchExclusionsQuery, ContactIdFilterResult>
{
    // Filter terms of the search phrase ('status':'Invited') on values the invitation view shows
    private static readonly HashSet<string> _invitationViewFilterFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "memberType", "status", "roleId", "roles", "email", "emails",
    };

    private readonly IMemberSearchService _memberSearchService;
    private readonly IOrganizationMembershipSearchService _organizationMembershipService;
    private readonly ISearchPhraseParser _searchPhraseParser;

    public ResolveInvitationSearchExclusionsQueryHandler(
        IMemberSearchService memberSearchService,
        IOrganizationMembershipSearchService organizationMembershipService,
        ISearchPhraseParser searchPhraseParser = null)
    {
        _memberSearchService = memberSearchService;
        _organizationMembershipService = organizationMembershipService;
        _searchPhraseParser = searchPhraseParser;
    }

    public virtual async Task<ContactIdFilterResult> Handle(ResolveInvitationSearchExclusionsQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Keyword))
        {
            return new ContactIdFilterResult { FilterRequired = false, Ids = [] };
        }

        var (freeText, filtersHiddenFields) = ParseKeyword(request.Keyword);
        if (freeText.IsNullOrEmpty() && !filtersHiddenFields)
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

        // a filter on a hidden field never matches such a contact; free text matches only its e-mails
        var excludedIds = contactsTask.Result
            .OfType<Contact>()
            .Where(contact => IsInvitationView(contact, membershipByUserId) && (filtersHiddenFields || !EmailsContain(contact, freeText)))
            .Select(contact => contact.Id)
            .ToList();

        return new ContactIdFilterResult { FilterRequired = excludedIds.Count > 0, Ids = excludedIds };
    }

    /// <summary>
    /// The free text of the search phrase and whether it filters by a field the invitation view hides,
    /// read the way the indexed member search reads it. Without a phrase parser the whole phrase is free text.
    /// </summary>
    protected virtual (string FreeText, bool FiltersHiddenFields) ParseKeyword(string keyword)
    {
        if (_searchPhraseParser == null)
        {
            return (keyword.Trim(), false);
        }

        var parseResult = _searchPhraseParser.Parse(keyword);
        var filtersHiddenFields = parseResult.Filters?.Any(x => !_invitationViewFilterFields.Contains(GetFieldName(x) ?? string.Empty)) == true;

        return (parseResult.Keyword?.Trim(), filtersHiddenFields);
    }

    private static string GetFieldName(IFilter filter)
    {
        return filter switch
        {
            TermFilter termFilter => termFilter.FieldName,
            RangeFilter rangeFilter => rangeFilter.FieldName,
            WildCardTermFilter wildCardTermFilter => wildCardTermFilter.FieldName,
            _ => null,
        };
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
