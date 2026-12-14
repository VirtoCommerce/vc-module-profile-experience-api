using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.DataLoader;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using VirtoCommerce.CustomerModule.Core.Extensions;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Model.Search;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Organization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models;
using VirtoCommerce.ProfileExperienceApiModule.Data.Queries;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Extensions;
using VirtoCommerce.Xapi.Core.Helpers;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Pipelines;
using VirtoCommerce.Xapi.Core.Services;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;

public class ContactType : MemberBaseType<ContactAggregate>
{
    private readonly Func<UserManager<ApplicationUser>> _userManagerFactory;
    private readonly ICustomerPreferenceService _customerPreferenceService;
    private readonly IDataLoaderContextAccessor _dataLoader;
    private readonly IOrganizationMembershipSearchService _organizationMembershipSearchService;

    public ContactType(
        IStoreService storeService,
        IDynamicPropertyResolverService dynamicPropertyResolverService,
        IMemberAddressService memberAddressService,
        Func<UserManager<ApplicationUser>> userManagerFactory,
        Func<RoleManager<Role>> roleManagerFactory,
        ICustomerPreferenceService customerPreferenceService,
        IMemberAggregateFactory memberAggregateFactory,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IDataLoaderContextAccessor dataLoader)
        : base(storeService, dynamicPropertyResolverService, memberAddressService)
    {
        _userManagerFactory = userManagerFactory;
        _customerPreferenceService = customerPreferenceService;
        _dataLoader = dataLoader;
        _organizationMembershipSearchService = organizationMembershipSearchService;

        Field<BooleanGraphType>("isLockedInOrganization")
            .Resolve(context => ResolveIsLockedInOrganization(context, organizationMembershipSearchService, dataLoader));

        Field<ListGraphType<RoleType>>("rolesInOrganization")
            .Resolve(context => ResolveRolesInOrganization(
                context, organizationMembershipSearchService, dataLoader, roleManagerFactory, userManagerFactory));

        Field<StringGraphType>("statusInOrganization")
            .Description("Effective status for the current organization: the organization-specific override if set, otherwise the contact's global status.")
            .Resolve(context => ResolveStatusInOrganization(context, organizationMembershipSearchService, dataLoader));

        Field(x => x.Contact.FirstName);
        Field(x => x.Contact.LastName);
        Field(x => x.Contact.MiddleName, true);
        Field(x => x.Contact.FullName);

        Field(x => x.Contact.About);

        Field(x => x.Contact.DefaultLanguage, nullable: true)
            .ResolveAsync(async context =>
                context.Source.Contact.DefaultLanguage ?? (await GetStore(context, storeService))?.DefaultLanguage);
        Field(x => x.Contact.CurrencyCode, nullable: true)
            .ResolveAsync(async context =>
                context.Source.Contact.CurrencyCode ?? (await GetStore(context, storeService))?.DefaultCurrency);

        Field<DateGraphType>("birthDate")
            .Resolve(context => context.Source.Contact.BirthDate?.Date);

        Field<ListGraphType<UserType>>("securityAccounts").Resolve(context => context.Source.Contact.SecurityAccounts);

        Field<StringGraphType>("organizationId")
            .ResolveAsync(async context => await GetCurrentOrganizationId(context));

        ExtendableFieldAsync<OrganizationType>("organization", resolve: async context =>
        {
            var organizationId = await GetCurrentOrganizationId(context);
            if (organizationId.IsNullOrEmpty())
            {
                return null;
            }
            var query = new GetOrganizationByIdQuery()
            {
                Id = organizationId,
            };
            return await context.GetMediator().Send(query);
        });

        Field<StringGraphType>("selectedAddressId")
            .Description("Selected shipping address id.")
            .ResolveAsync(async context => await GetSelectedAddressId(context));

        #region Organizations

        // A contact's organization list is personal: only the contact itself (or an administrator) sees it
        Field<ListGraphType<StringGraphType>>("organizationsIds")
            .ResolveAsync(async context =>
                await CanReadOrganizationList(context)
                    ? await GetContactOrganizationIdsAsync(context, organizationMembershipSearchService, statuses: null)
                    : []);

        var organizationsConnectionBuilder = GraphTypeExtensionHelper
            .CreateConnection<OrganizationType, ContactAggregate>("organizations")
            .Argument<StringGraphType>("searchPhrase", "Free text search")
            .Argument<StringGraphType>("sort", "Sort expression")
            .Argument<ListGraphType<StringGraphType>>("statuses", "Filter by this contact's effective status/lock state in each organization (e.g. Invited, Approved, Locked). When omitted, organizations the contact is blocked from (Invited/Rejected/Deleted) are hidden by default.")
            .PageSize(20);

        organizationsConnectionBuilder.ResolveAsync(async context =>
        {
            var response = AbstractTypeFactory<MemberSearchResult>.TryCreateInstance();
            var query = context.GetSearchMembersQuery<SearchOrganizationsQuery>();
            var statuses = context.GetArgument<IList<string>>("statuses");
            var organizationIds = await CanReadOrganizationList(context)
                ? await GetContactOrganizationIdsAsync(context, organizationMembershipSearchService, statuses)
                : [];

            // If user have no organizations, member search service would return all organizations
            // it means we don't need the search request when user's organization list is empty
            if (!organizationIds.IsNullOrEmpty())
            {
                query.DeepSearch = true;
                query.ObjectIds = organizationIds;
                response = await context.GetMediator().Send(query);
            }

            return new PagedConnection<OrganizationAggregate>(
                response.Results.Select(memberAggregateFactory.Create<OrganizationAggregate>), query.Skip,
                query.Take, response.TotalCount);
        });
        AddField(organizationsConnectionBuilder.FieldType);

        #endregion

        ApplyInvitationView();
    }

    [Obsolete("Use the constructor without IMediator. The mediator is resolved from context.RequestServices per request.", DiagnosticId = "VC0015", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public ContactType(
        IStoreService storeService,
        IDynamicPropertyResolverService dynamicPropertyResolverService,
        IMemberAddressService memberAddressService,
        Func<UserManager<ApplicationUser>> userManagerFactory,
        Func<RoleManager<Role>> roleManagerFactory,
        ICustomerPreferenceService customerPreferenceService,
        IMediator mediator,
        IMemberAggregateFactory memberAggregateFactory,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IDataLoaderContextAccessor dataLoader)
        : this(storeService, dynamicPropertyResolverService, memberAddressService, userManagerFactory, roleManagerFactory, customerPreferenceService, memberAggregateFactory, organizationMembershipSearchService, dataLoader)
    {
    }

    private static IDataLoaderResult<bool> ResolveIsLockedInOrganization(
        IResolveFieldContext<ContactAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IDataLoaderContextAccessor dataLoader)
    {
        var organizationId = GetListedOrCurrentOrganizationId(context);
        if (string.IsNullOrEmpty(organizationId))
        {
            return new DataLoaderResult<bool>(false);
        }

        var userIds = GetSecurityAccountIds(context);
        if (userIds.Count == 0)
        {
            return new DataLoaderResult<bool>(false);
        }

        // User ids without a locked membership are missing from the dictionary and resolve to the default (false)
        var loader = dataLoader.Context.GetOrAddBatchLoader<string, bool>(
            $"contact_lockedInOrg_{organizationId}",
            async ids =>
            {
                var idsList = ids.ToList();
                var lockedMemberships = await organizationMembershipSearchService.SearchAllNoCloneAsync(
                    new OrganizationMembershipSearchCriteria
                    {
                        OrganizationId = organizationId,
                        UserIds = idsList,
                        OnlyLocked = true,
                        Take = idsList.Count,
                    });

                return (IDictionary<string, bool>)lockedMemberships
                    .GroupBy(m => m.UserId)
                    .ToDictionary(g => g.Key, _ => true);
            });

        return loader.LoadAsync(userIds).Then(lockedFlags => lockedFlags.Any(locked => locked));
    }

    private static IDataLoaderResult<string> ResolveStatusInOrganization(
        IResolveFieldContext<ContactAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IDataLoaderContextAccessor dataLoader)
    {
        return LoadStatusInOrganization(context, GetListedOrCurrentOrganizationId(context), organizationMembershipSearchService, dataLoader);
    }

    /// <summary>
    /// The contact's effective status in the organization: its membership status there if set, otherwise its own status.
    /// The memberships of a page of contacts are read in one batch per organization.
    /// </summary>
    private static IDataLoaderResult<string> LoadStatusInOrganization(
        IResolveFieldContext<ContactAggregate> context,
        string organizationId,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IDataLoaderContextAccessor dataLoader)
    {
        var globalStatus = context.Source.Contact.Status;

        if (string.IsNullOrEmpty(organizationId))
        {
            return new DataLoaderResult<string>(globalStatus);
        }

        var userIds = GetSecurityAccountIds(context);
        if (userIds.Count == 0)
        {
            return new DataLoaderResult<string>(globalStatus);
        }

        var loader = dataLoader.Context.GetOrAddBatchLoader<string, string>(
            $"contact_statusInOrg_{organizationId}",
            async ids =>
            {
                var idsList = ids.ToList();
                var memberships = await organizationMembershipSearchService.SearchAllNoCloneAsync(
                    new OrganizationMembershipSearchCriteria
                    {
                        OrganizationId = organizationId,
                        UserIds = idsList,
                        Take = idsList.Count,
                    });

                return (IDictionary<string, string>)memberships
                    .Where(m => !string.IsNullOrEmpty(m.Status))
                    .GroupBy(m => m.UserId)
                    .ToDictionary(g => g.Key, g => g.First().Status);
            });

        return loader.LoadAsync(userIds).Then(statuses =>
        {
            var overrideStatus = statuses.FirstOrDefault(status => !string.IsNullOrEmpty(status));
            return OrganizationMembership.ResolveEffectiveStatus(overrideStatus, globalStatus);
        });
    }

    private const string LockedFilterValue = "Locked";

    private static async Task<IList<string>> GetContactOrganizationIdsAsync(
        IResolveFieldContext<ContactAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IList<string> statuses)
    {
        var organizationIds = context.Source.Contact.Organizations ?? [];
        if (!organizationIds.IsNullOrEmpty())
        {
            organizationIds = (await ResolveMyOrganizationIdsByStatusAsync(
                context, organizationMembershipSearchService, organizationIds, statuses)).ToList();
        }

        // Let other modules narrow the list
        var organizationsContext = AbstractTypeFactory<ContactOrganizationsContext>.TryCreateInstance();
        organizationsContext.Contact = context.Source;
        organizationsContext.Principal = context.GetCurrentPrincipal();
        organizationsContext.CurrentOrganizationId = context.GetCurrentOrganizationId();
        organizationsContext.Statuses = statuses;
        organizationsContext.SourceOrganizationIds = organizationIds.AsReadOnly();
        organizationsContext.DestinationOrganizationIds = [.. organizationIds];

        var pipeline = context.RequestServices.GetRequiredService<IGenericPipelineLauncher>();
        await pipeline.Execute(organizationsContext);

        return organizationsContext.DestinationOrganizationIds;
    }

    private static async Task<IReadOnlyCollection<string>> ResolveMyOrganizationIdsByStatusAsync(
        IResolveFieldContext<ContactAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IList<string> organizationIds,
        IList<string> statuses)
    {
        var userIds = GetSecurityAccountIds(context);
        var globalStatus = context.Source.Contact.Status;

        if (userIds.Count == 0)
        {
            return [];
        }

        var hasExplicitFilter = statuses is { Count: > 0 };
        var wantsLocked = hasExplicitFilter && statuses.Contains(LockedFilterValue);
        var lifecycleStatuses = hasExplicitFilter ? statuses.Where(s => s != LockedFilterValue).ToHashSet() : null;

        var memberships = await organizationMembershipSearchService.SearchAllNoCloneAsync(
            new OrganizationMembershipSearchCriteria
            {
                UserIds = userIds,
                OrganizationIds = organizationIds,
            });

        var membershipsByOrgId = memberships
            .Where(m => m.OrganizationId != null)
            .GroupBy(m => m.OrganizationId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var qualifyingOrgIds = new HashSet<string>();

        foreach (var orgId in organizationIds)
        {
            membershipsByOrgId.TryGetValue(orgId, out var orgMemberships);

            var isLocked = orgMemberships?.Any(m => m.IsCurrentlyLocked) == true;
            var overrideStatus = orgMemberships?.Select(m => m.Status).FirstOrDefault(s => !string.IsNullOrEmpty(s));
            var effectiveStatus = OrganizationMembership.ResolveEffectiveStatus(overrideStatus, globalStatus);

            if (!hasExplicitFilter)
            {
                if (!CustomerModuleConstants.MembershipStatuses.IsBlocking(effectiveStatus))
                {
                    qualifyingOrgIds.Add(orgId);
                }

                continue;
            }

            if (wantsLocked && isLocked)
            {
                qualifyingOrgIds.Add(orgId);
                continue;
            }

            if (lifecycleStatuses.Count == 0)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(effectiveStatus) && lifecycleStatuses.Contains(effectiveStatus))
            {
                qualifyingOrgIds.Add(orgId);
            }
        }

        return qualifyingOrgIds;
    }

    private static IDataLoaderResult<List<Role>> ResolveRolesInOrganization(
        IResolveFieldContext<ContactAggregate> context,
        IOrganizationMembershipSearchService organizationMembershipSearchService,
        IDataLoaderContextAccessor dataLoader,
        Func<RoleManager<Role>> roleManagerFactory,
        Func<UserManager<ApplicationUser>> userManagerFactory)
    {
        var organizationId = GetListedOrCurrentOrganizationId(context);
        if (string.IsNullOrEmpty(organizationId))
        {
            return new DataLoaderResult<List<Role>>((List<Role>)null);
        }

        var userIds = GetSecurityAccountIds(context);
        if (userIds.Count == 0)
        {
            return new DataLoaderResult<List<Role>>((List<Role>)null);
        }

        // The loader is keyed by user id (finer than the contact), so the per-contact union happens in Then
        var loader = dataLoader.Context.GetOrAddBatchLoader<string, IReadOnlyCollection<Role>>(
            $"contact_rolesInOrg_{organizationId}",
            async ids =>
            {
                var idsList = ids.ToList();

                var membershipRolesTask = organizationMembershipSearchService.GetRolesForUsersInOrgAsync(idsList, organizationId);
                var globalRolesTask = GlobalRolesResolver.GetGlobalRolesByUserAsync(idsList, roleManagerFactory, userManagerFactory);

                await Task.WhenAll(membershipRolesTask, globalRolesTask);

                var membershipRoles = membershipRolesTask.Result;
                var globalRoles = globalRolesTask.Result;

                return (IDictionary<string, IReadOnlyCollection<Role>>)idsList.ToDictionary(
                    id => id,
                    id =>
                    {
                        var orgRoles = membershipRoles.TryGetValue(id, out var roles)
                            ? roles.Select(r => new Role { Id = r.RoleId, Name = r.RoleName, NormalizedName = r.RoleName?.ToUpperInvariant() })
                            : [];
                        var userGlobalRoles = globalRoles.TryGetValue(id, out var gRoles) ? gRoles : [];

                        return (IReadOnlyCollection<Role>)orgRoles
                            .Concat(userGlobalRoles)
                            .DistinctBy(r => r.Id)
                            .ToList();
                    });
            });

        return loader.LoadAsync(userIds).Then(rolesPerAccount =>
        {
            var roles = rolesPerAccount
                .Where(accountRoles => accountRoles != null)
                .SelectMany(accountRoles => accountRoles)
                .DistinctBy(r => r.Id)
                .ToList();

            return roles.Count > 0 ? roles : null;
        });
    }

    private static List<string> GetSecurityAccountIds(IResolveFieldContext<ContactAggregate> context) =>
        context.Source.Contact.SecurityAccounts?
            .Select(sa => sa.Id)
            .Where(id => !string.IsNullOrEmpty(id))
            .ToList() ?? [];

    private static async Task<Store> GetStore(IResolveFieldContext<ContactAggregate> context, IStoreService storeService)
    {
        return await storeService.GetByIdAsync(context.Source.StoreId);
    }

    private async Task<string> GetCurrentOrganizationId(IResolveFieldContext<ContactAggregate> context)
    {
        if (!await IsCurrentUser(context))
        {
            return null;
        }

        return context.GetCurrentOrganizationId();
    }

    private async Task<string> GetSelectedAddressId(IResolveFieldContext<ContactAggregate> context)
    {
        if (!await IsCurrentUser(context))
        {
            return null;
        }

        return await _customerPreferenceService.GetSelectedAddressId(context.GetCurrentUserId(), context.GetCurrentOrganizationId());
    }

    private async Task<bool> CanReadOrganizationList(IResolveFieldContext<ContactAggregate> context)
    {
        return context.GetCurrentPrincipal()?.IsInRole(PlatformConstants.Security.SystemRoles.Administrator) == true
            || await IsCurrentUser(context);
    }

    private async Task<bool> IsCurrentUser(IResolveFieldContext<ContactAggregate> context)
    {
        return context.Source.Contact.Id.EqualsIgnoreCase(await GetCurrentMemberId(context));
    }

    private async Task<string> GetCurrentMemberId(IResolveFieldContext<ContactAggregate> context)
    {
        var userId = context.GetCurrentUserId();
        if (userId.IsNullOrEmpty())
        {
            return null;
        }

        // Fields are resolved in parallel and UserContext is not thread-safe, so the per-request lookup
        // is shared through the data loader context instead of being cached in UserContext.
        var loader = _dataLoader.Context.GetOrAddLoader($"CurrentUserMemberId:{userId}", () => FindMemberIdAsync(userId));

        return await loader.LoadAsync().GetResultAsync();
    }

    private async Task<string> FindMemberIdAsync(string userId)
    {
        using var userManager = _userManagerFactory();
        var user = await userManager.FindByIdAsync(userId);

        return user?.MemberId;
    }

    #region Invitation view

    /// <summary>
    /// The fields an organization's member list shows for a contact that is not an active member of the organization
    /// (its status there is invited, rejected or removed): its identity, its status and roles in the organization,
    /// and the e-mail addresses of its accounts. Every other field resolves to an empty value for such a contact.
    /// </summary>
    public static IReadOnlyCollection<string> InvitationViewFields { get; } =
        ["id", "memberType", "status", "statusInOrganization", "isLockedInOrganization", "rolesInOrganization", "emails"];

    public override void Initialize(ISchema schema)
    {
        // Fields added after the constructor, by a derived type, get the invitation view too
        ApplyInvitationView();
        base.Initialize(schema);
    }

    private void ApplyInvitationView()
    {
        foreach (var field in Fields.Where(x => x.Resolver is not InvitationViewFieldResolver && !IsInvitationViewField(x.Name)))
        {
            var fieldType = field;
            field.Resolver = new InvitationViewFieldResolver(field.Resolver, LoadStatusInListedOrganization, _ => GetEmptyValue(fieldType));
        }

        var emails = Fields.FirstOrDefault(x => x.Name.EqualsIgnoreCase("emails"));
        if (emails != null && emails.Resolver is not InvitationViewFieldResolver)
        {
            emails.Resolver = new InvitationViewFieldResolver(emails.Resolver, LoadStatusInListedOrganization, GetInvitationEmails);
        }
    }

    private static bool IsInvitationViewField(string name)
    {
        return InvitationViewFields.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    // In an organization's member list the status, lock and roles are those in that organization; elsewhere, in the current one
    private static string GetListedOrCurrentOrganizationId(IResolveFieldContext<ContactAggregate> context)
    {
        return string.IsNullOrEmpty(context.Source.MembershipOrganizationId)
            ? context.GetCurrentOrganizationId()
            : context.Source.MembershipOrganizationId;
    }

    // The status the member list of the organization shows, the same as statusInOrganization for that organization
    private IDataLoaderResult<string> LoadStatusInListedOrganization(IResolveFieldContext context)
    {
        var contactContext = context.As<ContactAggregate>();

        return LoadStatusInOrganization(contactContext, contactContext.Source.MembershipOrganizationId, _organizationMembershipSearchService, _dataLoader);
    }

    // The invitation was sent to the e-mail addresses of the contact's accounts
    private static List<string> GetInvitationEmails(IResolveFieldContext context)
    {
        var contact = (context.Source as ContactAggregate)?.Contact;

        return (contact?.SecurityAccounts ?? [])
            .Select(x => x?.Email)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static readonly Dictionary<Type, Func<object>> _emptyValues = new()
    {
        [typeof(StringGraphType)] = () => string.Empty,
        [typeof(IdGraphType)] = () => string.Empty,
        [typeof(BooleanGraphType)] = () => false,
        [typeof(IntGraphType)] = () => 0,
    };

    // An empty value that fits the field: an empty list or string for a non-null list or string, false, 0, otherwise null
    private static object GetEmptyValue(FieldType field)
    {
        var innerType = GetNonNullInnerType(field);
        if (innerType == null)
        {
            return null;
        }

        if (typeof(ListGraphType).IsAssignableFrom(innerType))
        {
            return Array.Empty<object>();
        }

        return _emptyValues.TryGetValue(innerType, out var emptyValue) ? emptyValue() : null;
    }

    private static Type GetNonNullInnerType(FieldType field)
    {
        if (field.ResolvedType is NonNullGraphType nonNull)
        {
            return nonNull.ResolvedType?.GetType() ?? nonNull.Type;
        }

        return field.ResolvedType == null && field.Type is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(NonNullGraphType<>)
            ? type.GetGenericArguments()[0]
            : null;
    }

    #endregion
}
