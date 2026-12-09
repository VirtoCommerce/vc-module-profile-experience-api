using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    [Obsolete("The deleteContact GraphQL mutation is not supported. Use the platform customer REST API (DELETE /api/members), or removeMemberFromOrganization for an organization member.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class DeleteContactCommandHandler : IRequestHandler<DeleteContactCommand, bool>
    {
        private readonly IContactAggregateRepository _contactAggregateRepository;
        public DeleteContactCommandHandler(IContactAggregateRepository contactAggregateRepository)
        {
            _contactAggregateRepository = contactAggregateRepository;
        }
        public virtual async Task<bool> Handle(DeleteContactCommand request, CancellationToken cancellationToken)
        {
            await _contactAggregateRepository.DeleteAsync(request.ContactId);

            return true;
        }
    }
}
