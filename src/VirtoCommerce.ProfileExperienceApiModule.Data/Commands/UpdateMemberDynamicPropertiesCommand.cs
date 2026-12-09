using System;
using System.Collections.Generic;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Models;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Commands
{
    [Obsolete("The updateMemberDynamicProperties GraphQL mutation is not supported. Use the platform customer REST API (PUT /api/members).", DiagnosticId = "VC0016", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
    public class UpdateMemberDynamicPropertiesCommand : ICommand<IMemberAggregateRoot>
    {
        public string MemberId { get; set; }
        public IList<DynamicPropertyValue> DynamicProperties { get; set; }
    }
}
