using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using Xunit;
using CustomerModuleConstants = VirtoCommerce.CustomerModule.Core.ModuleConstants;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Helpers;

public class OrganizationMembershipStatusesTests
{
    private const string OrganizationId = "org-1";

    private readonly Mock<IOrganizationMembershipSearchService> _membershipSearchServiceMock = new();
    private readonly List<OrganizationMembership> _memberships = [];

    public OrganizationMembershipStatusesTests()
    {
        _membershipSearchServiceMock
            .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
            .ReturnsAsync((OrganizationMembershipSearchCriteria criteria, bool _) => new OrganizationMembershipSearchResult
            {
                Results = _memberships.Where(x => x.OrganizationId == criteria.OrganizationId && criteria.UserIds.Contains(x.UserId)).ToList(),
            });
    }

    [Theory]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Invited, false)]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Rejected, false)]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Deleted, false)]
    [InlineData(CustomerModuleConstants.MembershipStatuses.Approved, true)]
    [InlineData("Locked", true)]
    public async Task Resolve_ExistingCustomer_TakesTheMembershipStatus(string membershipStatus, bool active)
    {
        AddMembership("user-1", membershipStatus);

        var result = await Resolve(CreateContact("contact-1", "Approved", "user-1"));

        Assert.Equal(membershipStatus, result["contact-1"]);
        Assert.Equal(active, OrganizationMembershipStatuses.IsActive(result["contact-1"]));
    }

    [Fact]
    public async Task Resolve_WithoutMembership_TakesTheContactStatus()
    {
        var result = await Resolve(CreateContact("contact-invited", "Invited", "user-1"), CreateContact("contact-member", "Approved", "user-2"));

        Assert.False(OrganizationMembershipStatuses.IsActive(result["contact-invited"]));
        Assert.True(OrganizationMembershipStatuses.IsActive(result["contact-member"]));
    }

    [Fact]
    public async Task Resolve_OneOfSeveralAccountsIsAnActiveMember_IsActive()
    {
        AddMembership("user-1", CustomerModuleConstants.MembershipStatuses.Invited);
        AddMembership("user-2", CustomerModuleConstants.MembershipStatuses.Approved);

        var result = await Resolve(CreateContact("contact-1", "Approved", "user-1", "user-2"));

        Assert.True(OrganizationMembershipStatuses.IsActive(result["contact-1"]));
    }

    [Fact]
    public async Task Resolve_PageOfContacts_ReadsMembershipsOnce()
    {
        var contacts = Enumerable.Range(1, 20).Select(i => CreateContact($"contact-{i}", "Approved", $"user-{i}")).ToArray();

        await Resolve(contacts);

        _membershipSearchServiceMock.Verify(x => x.SearchAsync(
            It.Is<OrganizationMembershipSearchCriteria>(c => c.OrganizationId == OrganizationId && c.UserIds.Count == 20 && c.Take == 20),
            It.IsAny<bool>()), Times.Once);
    }

    private Task<IDictionary<string, string>> Resolve(params Contact[] contacts)
    {
        return OrganizationMembershipStatuses.ResolveAsync(contacts, OrganizationId, _membershipSearchServiceMock.Object);
    }

    private void AddMembership(string userId, string status)
    {
        _memberships.Add(new OrganizationMembership { UserId = userId, OrganizationId = OrganizationId, Status = status });
    }

    private static Contact CreateContact(string id, string status, params string[] userIds)
    {
        return new Contact
        {
            Id = id,
            Status = status,
            Organizations = [OrganizationId],
            SecurityAccounts = userIds.Select(x => new ApplicationUser { Id = x }).ToList(),
        };
    }
}
