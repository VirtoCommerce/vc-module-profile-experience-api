using System;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Resolvers;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;

/// <summary>
/// Resolves a contact field as usual, or with its invitation value when the contact is listed by an organization
/// it is not an active member of (<see cref="ContactAggregate.IsInvitationView"/>).
/// </summary>
public sealed class InvitationViewFieldResolver : IFieldResolver
{
    private readonly IFieldResolver _resolver;
    private readonly Func<IResolveFieldContext, object> _invitationValue;

    public InvitationViewFieldResolver(IFieldResolver resolver, Func<IResolveFieldContext, object> invitationValue)
    {
        _resolver = resolver ?? NameFieldResolver.Instance;
        _invitationValue = invitationValue ?? throw new ArgumentNullException(nameof(invitationValue));
    }

    public ValueTask<object> ResolveAsync(IResolveFieldContext context)
    {
        return context.Source is ContactAggregate { IsInvitationView: true }
            ? new ValueTask<object>(_invitationValue(context))
            : _resolver.ResolveAsync(context);
    }
}
