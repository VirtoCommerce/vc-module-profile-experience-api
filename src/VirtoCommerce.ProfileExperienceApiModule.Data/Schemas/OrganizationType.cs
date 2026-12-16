using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Builders;
using GraphQL.DataLoader;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using VirtoCommerce.CoreModule.Core.Common;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Organization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Authorization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models;
using VirtoCommerce.ProfileExperienceApiModule.Data.Queries;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Extensions;
using VirtoCommerce.Xapi.Core.Helpers;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Services;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;

public class OrganizationType : MemberBaseType<OrganizationAggregate>
{
    private readonly IDataLoaderContextAccessor _dataLoader;

    public OrganizationType(
        IStoreService storeService,
        IDynamicPropertyResolverService dynamicPropertyResolverService,
        IMemberAddressService memberAddressService,
        IMemberAggregateFactory factory,
        IMemberService memberService,
        IOrganizationMembershipSearchService organizationMembershipService,
        Func<UserManager<ApplicationUser>> userManagerFactory,
        IDataLoaderContextAccessor dataLoader)
        : base(storeService, dynamicPropertyResolverService, memberAddressService)
    {
        _dataLoader = dataLoader;

        Name = "Organization";
        Description = "Organization info";

        Field(x => x.Organization.Description, true).Description("Description");
        Field(x => x.Organization.BusinessCategory, true).Description("Business category");
        Field(x => x.Organization.OwnerId, true).Description("Owner id");
        Field(x => x.Organization.ParentId, true).Description("Parent id");

        Field<StringGraphType>("myStatusInOrganization")
            .Description("Current user's effective status in this organization: the organization-specific override if set, otherwise the contact's global status.")
            .Resolve(context => ResolveMyStatusInOrganization(context, organizationMembershipService, memberService, userManagerFactory, dataLoader));

        Field<BooleanGraphType>("isLockedForCurrentUser")
            .Description("Whether the current user's membership in this organization is currently locked (VCST-5317). " +
                          "Locked organizations are still returned by the parent connection; this flag lets the caller " +
                          "decide how to present them (e.g. disable selection) instead of the server silently excluding them.")
            .Resolve(context => ResolveIsLockedForCurrentUser(context, organizationMembershipService, dataLoader));

        Field<ListGraphType<RoleType>>("contactRoles")
            .Description("Distinct roles currently assigned to at least one member of this organization - " +
                          "membership roles and members' global (account-level) roles alike. Useful for " +
                          "building a members-list role filter that only offers roles with results.")
            .Argument<StringGraphType>("storeId", "Store ID")
            .Argument<StringGraphType>("cultureName", "Culture name for localized responses")
            .ResolveAsync(async context => await context.GetMediator().Send(
                new GetOrganizationContactRolesQuery
                {
                    OrganizationId = context.Source.Organization.Id,
                    StoreId = context.GetArgument<string>("storeId"),
                    CultureName = context.GetArgument<string>("cultureName"),
                }));

        Field<ListGraphType<RoleType>>("assignableRoles")
            .Description("Real platform roles a company member can be assigned in this store - the intersection " +
                          "of the store's role whitelist and the roles that actually exist, unlike contactRoles " +
                          "this includes roles nobody has yet and excludes whitelist entries that don't resolve " +
                          "to a real role.")
            .Argument<StringGraphType>("storeId", "Store ID")
            .Argument<StringGraphType>("cultureName", "Culture name for localized responses")
            .ResolveAsync(async context => await context.GetMediator().Send(
                new GetAssignableCompanyRolesQuery
                {
                    StoreId = context.GetArgument<string>("storeId"),
                    CultureName = context.GetArgument<string>("cultureName"),
                }));

        var connectionBuilder = GraphTypeExtensionHelper.CreateConnection<ContactType, OrganizationAggregate>("contacts")
            .Argument<StringGraphType>("searchPhrase", "Free text search")
            .Argument<StringGraphType>("sort", "Sort expression")
            .Argument<ListGraphType<StringGraphType>>("roleIds", "Filter contacts by role IDs (org-level, membership, or global)")
            .Argument<ListGraphType<StringGraphType>>("statuses", "Filter contacts by effective status/lock state for this organization (e.g. Approved, Invited, Locked)")
            .Argument<StringGraphType>("storeId", "Store ID")
            .Argument<StringGraphType>("cultureName", "Culture name for localized responses")
            .PageSize(20);

        connectionBuilder.ResolveAsync(async context =>
            await CanReadOrganizationDetailsAsync(context)
                ? await ResolveContactsConnectionAsync(context, factory)
                : new PagedConnection<ContactAggregate>([], 0, context.First ?? MemberExtensions.DefaultPageSize, 0));
        AddField(connectionBuilder.FieldType);
    }

    [Obsolete("Use the constructor without IMediator. The mediator is resolved from context.RequestServices per request.", DiagnosticId = "VC0015", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public OrganizationType(
        IStoreService storeService,
        IDynamicPropertyResolverService dynamicPropertyResolverService,
        IMemberAddressService memberAddressService,
        IMediator mediator,
        IMemberAggregateFactory factory,
        IMemberService memberService,
        IOrganizationMembershipSearchService organizationMembershipService,
        Func<UserManager<ApplicationUser>> userManagerFactory,
        IDataLoaderContextAccessor dataLoader)
        : this(storeService, dynamicPropertyResolverService, memberAddressService, factory, memberService, organizationMembershipService, userManagerFactory, dataLoader)
    {
    }

    protected override async Task<object> ResolveAddressesConnectionAsync(IResolveConnectionContext<OrganizationAggregate> context)
    {
        if (!await CanReadOrganizationDetailsAsync(context))
        {
            return new MemberAddressConnection<MemberAddress>([], 0, context.First ?? MemberExtensions.DefaultPageSize, 0);
        }

        return await base.ResolveAddressesConnectionAsync(context);
    }

    protected override async Task<object> ResolveDefaultAddressAsync(IResolveFieldContext<OrganizationAggregate> context, AddressType addressType)
    {
        if (!await CanReadOrganizationDetailsAsync(context))
        {
            return null;
        }

        return await base.ResolveDefaultAddressAsync(context, addressType);
    }

    /// <summary>
    /// An organization can be reached through nested fields (contact.organizations), not only through the authorized organization(id) query.
    /// Its member list and address book are shown only to an active member of that organization (or to an administrator).
    /// </summary>
    protected virtual async Task<bool> CanReadOrganizationDetailsAsync(IResolveFieldContext<OrganizationAggregate> context)
    {
        var principal = context.GetCurrentPrincipal();
        if (principal is null || context.Source?.Organization is null)
        {
            return false;
        }

        // One check per organization and request: contacts, addresses and default addresses ask the same question
        var organizationAggregate = context.Source;
        var authorizationService = context.RequestServices.GetRequiredService<IAuthorizationService>();
        var loader = _dataLoader.Context.GetOrAddLoader(
            $"CanReadOrganizationDetails:{organizationAggregate.Organization.Id}",
            async () => (await authorizationService.AuthorizeAsync(principal, organizationAggregate, new ProfileAuthorizationRequirement())).Succeeded);

        return await loader.LoadAsync().GetResultAsync();
    }

    private static async Task<object> ResolveContactsConnectionAsync(
        IResolveConnectionContext<OrganizationAggregate> context,
        IMemberAggregateFactory factory)
    {
        var query = context.GetSearchMembersQuery<SearchContactsQuery>();
        var orgId = context.Source.Organization.Id;
        query.MemberId = orgId;
        query.DeepSearch = false;

        var mediator = context.GetMediator();

        if (!TryApplyIdFilter(query, await GetRoleFilterAsync(context, mediator, orgId)) ||
            !TryApplyIdFilter(query, await GetStatusFilterAsync(context, mediator, orgId)))
        {
            return new PagedConnection<ContactAggregate>([], query.Skip, query.Take, 0);
        }

        query.ExcludedObjectIds = await GetInvitationSearchExclusionsAsync(mediator, orgId, query.Keyword);

        var response = await mediator.Send(query);

        return new PagedConnection<ContactAggregate>(
            response.Results.Select(x => CreateMemberAggregate(factory, x, orgId)), query.Skip, query.Take, response.TotalCount);
    }

    private static async Task<ContactIdFilterResult> GetRoleFilterAsync(IResolveConnectionContext<OrganizationAggregate> context, IMediator mediator, string organizationId)
    {
        var roleIds = context.GetArgument<IList<string>>("roleIds");
        if (roleIds is not { Count: > 0 })
        {
            return null;
        }

        return await mediator.Send(new ResolveOrganizationRoleFilterQuery
        {
            OrganizationId = organizationId,
            RoleIds = roleIds,
            StoreId = context.GetArgument<string>("storeId"),
            CultureName = context.GetArgument<string>("cultureName"),
        });
    }

    private static async Task<ContactIdFilterResult> GetStatusFilterAsync(IResolveConnectionContext<OrganizationAggregate> context, IMediator mediator, string organizationId)
    {
        var statuses = context.GetArgument<IList<string>>("statuses");
        if (statuses is not { Count: > 0 })
        {
            return null;
        }

        return await mediator.Send(new ResolveOrganizationStatusFilterQuery
        {
            OrganizationId = organizationId,
            Statuses = statuses,
            StoreId = context.GetArgument<string>("storeId"),
            CultureName = context.GetArgument<string>("cultureName"),
        });
    }

    // Narrows the query to the filter's contacts; false when the filter leaves none
    private static bool TryApplyIdFilter(SearchContactsQuery query, ContactIdFilterResult filter)
    {
        if (filter is not { FilterRequired: true })
        {
            return true;
        }

        if (filter.Ids.Count == 0)
        {
            return false;
        }

        query.ObjectIds = IntersectObjectIds(query.ObjectIds, filter.Ids);

        return true;
    }

    // Invited, rejected and removed members show only their invitation view, so the search phrase
    // must not find them by the profile values the list hides
    private static async Task<IList<string>> GetInvitationSearchExclusionsAsync(IMediator mediator, string organizationId, string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return null;
        }

        var exclusions = await mediator.Send(new ResolveInvitationSearchExclusionsQuery
        {
            OrganizationId = organizationId,
            Keyword = keyword,
        });

        return exclusions.FilterRequired ? exclusions.Ids : null;
    }

    // A contact of the organization's member list: invited, rejected or removed people are shown by their invitation data
    private static ContactAggregate CreateMemberAggregate(IMemberAggregateFactory factory, Member member, string organizationId)
    {
        var aggregate = factory.Create<ContactAggregate>(member);
        if (aggregate != null)
        {
            aggregate.MembershipOrganizationId = organizationId;
        }

        return aggregate;
    }

    private static IDataLoaderResult<string> ResolveMyStatusInOrganization(
        IResolveFieldContext<OrganizationAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IMemberService memberService,
        Func<UserManager<ApplicationUser>> userManagerFactory,
        IDataLoaderContextAccessor dataLoader)
    {
        var loader = dataLoader.Context.GetOrAddBatchLoader<string, string>(
            "organization_myStatusInOrg",
            async organizationIds => await ResolveMyStatusesByOrganizationAsync(
                context, organizationMembershipSearchService, memberService, userManagerFactory, organizationIds));

        return loader.LoadAsync(context.Source.Organization.Id);
    }

    private static async Task<IDictionary<string, string>> ResolveMyStatusesByOrganizationAsync(
        IResolveFieldContext<OrganizationAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IMemberService memberService,
        Func<UserManager<ApplicationUser>> userManagerFactory,
        IEnumerable<string> organizationIds)
    {
        var userId = context.GetCurrentUserId();
        if (string.IsNullOrEmpty(userId))
        {
            return new Dictionary<string, string>();
        }

        using var userManager = userManagerFactory();
        var user = await userManager.FindByIdAsync(userId);
        if (string.IsNullOrEmpty(user?.MemberId))
        {
            return new Dictionary<string, string>();
        }

        var member = await memberService.GetByIdAsync(user.MemberId);
        var globalStatus = member?.Status;

        var idsList = organizationIds.ToList();
        var memberships = await organizationMembershipSearchService.SearchAllNoCloneAsync(new OrganizationMembershipSearchCriteria
        {
            UserId = userId,
            OrganizationIds = idsList,
        });

        var membershipByOrgId = memberships
            .Where(m => m.OrganizationId != null)
            .GroupBy(m => m.OrganizationId)
            .ToDictionary(g => g.Key, g => g.First());

        return idsList.ToDictionary(
            orgId => orgId,
            orgId =>
            {
                membershipByOrgId.TryGetValue(orgId, out var membership);
                return OrganizationMembership.ResolveEffectiveStatus(membership?.Status, globalStatus);
            });
    }

    private static IDataLoaderResult<bool> ResolveIsLockedForCurrentUser(
        IResolveFieldContext<OrganizationAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IDataLoaderContextAccessor dataLoader)
    {
        var loader = dataLoader.Context.GetOrAddBatchLoader<string, bool>(
            "organization_isLockedForCurrentUser",
            async organizationIds => await ResolveLockedFlagsByOrganizationAsync(context, organizationMembershipSearchService, organizationIds));

        return loader.LoadAsync(context.Source.Organization.Id);
    }

    private static async Task<IDictionary<string, bool>> ResolveLockedFlagsByOrganizationAsync(
        IResolveFieldContext<OrganizationAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IEnumerable<string> organizationIds)
    {
        var idsList = organizationIds.ToList();
        var userId = context.GetCurrentUserId();

        if (string.IsNullOrEmpty(userId) || userId == Xapi.Core.ModuleConstants.AnonymousUser.UserName)
        {
            return idsList.ToDictionary(orgId => orgId, _ => false);
        }

        var memberships = await organizationMembershipSearchService.SearchAllNoCloneAsync(new OrganizationMembershipSearchCriteria
        {
            UserId = userId,
            OrganizationIds = idsList,
        });

        var lockedOrgIds = memberships
            .Where(m => m.OrganizationId != null && m.IsCurrentlyLocked)
            .Select(m => m.OrganizationId)
            .ToHashSet();

        return idsList.ToDictionary(orgId => orgId, lockedOrgIds.Contains);
    }

    private static List<string> IntersectObjectIds(IList<string> existing, IList<string> additional)
    {
        return existing == null ? additional.ToList() : existing.Intersect(additional).ToList();
    }
}
