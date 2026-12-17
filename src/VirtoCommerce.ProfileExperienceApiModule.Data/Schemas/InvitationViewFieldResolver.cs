using System;
using System.Threading;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.DataLoader;
using GraphQL.Resolvers;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;

/// <summary>
/// Resolves a field of a contact listed by an organization (<see cref="ContactAggregate.MembershipOrganizationId"/>):
/// as usual for an active member, with its invitation value when the contact's status in the organization is invited,
/// rejected or removed. Other contacts resolve as usual.
/// </summary>
public sealed class InvitationViewFieldResolver : IFieldResolver
{
    private readonly IFieldResolver _resolver;
    private readonly Func<IResolveFieldContext, IDataLoaderResult<string>> _loadStatus;
    private readonly Func<IResolveFieldContext, object> _invitationValue;

    public InvitationViewFieldResolver(
        IFieldResolver resolver,
        Func<IResolveFieldContext, IDataLoaderResult<string>> loadStatus,
        Func<IResolveFieldContext, object> invitationValue)
    {
        _resolver = resolver ?? NameFieldResolver.Instance;
        _loadStatus = loadStatus ?? throw new ArgumentNullException(nameof(loadStatus));
        _invitationValue = invitationValue ?? throw new ArgumentNullException(nameof(invitationValue));
    }

    public ValueTask<object> ResolveAsync(IResolveFieldContext context)
    {
        if (context.Source is not ContactAggregate { MembershipOrganizationId.Length: > 0 })
        {
            return _resolver.ResolveAsync(context);
        }

        return new ValueTask<object>(_loadStatus(context).Then((status, cancellationToken) => ResolveByStatusAsync(context, status, cancellationToken)));
    }

    private async Task<object> ResolveByStatusAsync(IResolveFieldContext context, string status, CancellationToken cancellationToken)
    {
        if (CustomerModuleConstants.MembershipStatuses.IsBlocking(status))
        {
            return _invitationValue(context);
        }

        var result = await _resolver.ResolveAsync(context);

        return result is IDataLoaderResult dataLoaderResult ? await dataLoaderResult.GetResultAsync(cancellationToken) : result;
    }
}
