using System;
using VirtoCommerce.Xapi.Core.Infrastructure;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    [Obsolete("The deleteContact GraphQL mutation is not supported. Use the platform customer REST API (DELETE /api/members), or removeMemberFromOrganization for an organization member.", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class DeleteContactCommand : ICommand<bool>
    {
        public DeleteContactCommand(string contactId)
        {
            ContactId = contactId;
        }

        public string ContactId { get; set; }
    }
}
