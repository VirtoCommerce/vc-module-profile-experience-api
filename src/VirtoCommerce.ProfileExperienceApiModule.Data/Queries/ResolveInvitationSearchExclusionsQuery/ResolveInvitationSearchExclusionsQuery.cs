using VirtoCommerce.Xapi.Core.Infrastructure;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Queries;

/// <summary>
/// Resolves the contacts that a members-list search phrase must not find: contacts whose status in the organization
/// is invited, rejected or removed show only their invitation view (account e-mails), so the phrase may match
/// them only by those e-mails. <see cref="ContactIdFilterResult.Ids"/> lists the contacts to exclude.
/// </summary>
public class ResolveInvitationSearchExclusionsQuery : IQuery<ContactIdFilterResult>
{
    public string OrganizationId { get; set; }

    public string Keyword { get; set; }
}
