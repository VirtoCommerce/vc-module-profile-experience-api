using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using VirtoCommerce.CustomerModule.Core;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.CustomerModule.Core.Model.Search;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Queries;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Handlers;

/// <summary>
/// The members-list search must not find invited, rejected or removed members by the profile values the list hides.
/// </summary>
public class ResolveInvitationSearchExclusionsQueryHandlerTests
{
    private const string OrgId = "org-1";

    private readonly Mock<IMemberSearchService> _memberSearchServiceMock = new();
    private readonly Mock<IOrganizationMembershipSearchService> _membershipSearchServiceMock = new();

    [Theory]
    [InlineData(ModuleConstants.MembershipStatuses.Invited)]
    [InlineData(ModuleConstants.MembershipStatuses.Rejected)]
    [InlineData(ModuleConstants.MembershipStatuses.Deleted)]
    public async Task Handle_InvitationViewMember_NotMatchingByEmail_IsExcluded(string status)
    {
        SetupSearches([Contact("invitee", "user-1", "invitee@example.com")], [Membership("user-1", status)]);

        var result = await Handle("Springfield");

        Assert.True(result.FilterRequired);
        Assert.Equal(["invitee"], result.Ids);
    }

    [Fact]
    public async Task Handle_InvitationViewMember_MatchingByEmail_IsKept()
    {
        SetupSearches([Contact("invitee", "user-1", "Invitee@Example.com")], [Membership("user-1", ModuleConstants.MembershipStatuses.Invited)]);

        var result = await Handle("invitee@example");

        Assert.False(result.FilterRequired);
        Assert.Empty(result.Ids);
    }

    [Fact]
    public async Task Handle_ActiveMember_IsKept()
    {
        SetupSearches([Contact("active", "user-1", "active@example.com")], [Membership("user-1", ModuleConstants.MembershipStatuses.Approved)]);

        var result = await Handle("Springfield");

        Assert.False(result.FilterRequired);
        Assert.Empty(result.Ids);
    }

    [Fact]
    public async Task Handle_NoMembership_UsesContactStatus()
    {
        var contact = Contact("invitee", "user-1", "invitee@example.com");
        contact.Status = ModuleConstants.MembershipStatuses.Invited;
        SetupSearches([contact], []);

        var result = await Handle("Springfield");

        Assert.Equal(["invitee"], result.Ids);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Handle_NoKeyword_ExcludesNothing(string keyword)
    {
        SetupSearches([Contact("invitee", "user-1", "invitee@example.com")], [Membership("user-1", ModuleConstants.MembershipStatuses.Invited)]);

        var result = await Handle(keyword);

        Assert.False(result.FilterRequired);
        _memberSearchServiceMock.Verify(x => x.SearchAllAsync(It.IsAny<MembersSearchCriteria>()), Times.Never);
    }

    [Fact]
    public async Task SearchContacts_PassesExcludedIdsToTheMemberSearch()
    {
        MembersSearchCriteria criteria = null;
        _memberSearchServiceMock
            .Setup(x => x.SearchMembersAsync(It.IsAny<MembersSearchCriteria>()))
            .Callback<MembersSearchCriteria>(x => criteria = x)
            .ReturnsAsync(new MemberSearchResult());
        var handler = new SearchMembersQueryHandler(_memberSearchServiceMock.Object, _membershipSearchServiceMock.Object);

        await handler.Handle(new SearchContactsQuery { MemberId = OrgId, Keyword = "x", ExcludedObjectIds = ["invitee"] }, CancellationToken.None);

        Assert.Equal(["invitee"], criteria.ExcludedObjectIds);
    }

    private Task<ContactIdFilterResult> Handle(string keyword)
    {
        var handler = new ResolveInvitationSearchExclusionsQueryHandler(_memberSearchServiceMock.Object, _membershipSearchServiceMock.Object);

        return handler.Handle(new ResolveInvitationSearchExclusionsQuery { OrganizationId = OrgId, Keyword = keyword }, CancellationToken.None);
    }

    private void SetupSearches(IList<Contact> contacts, IList<OrganizationMembership> memberships)
    {
        _memberSearchServiceMock
            .Setup(x => x.SearchAllAsync(It.IsAny<MembersSearchCriteria>()))
            .ReturnsAsync(contacts.Cast<Member>().ToList());

        _membershipSearchServiceMock
            .Setup(x => x.SearchAsync(It.IsAny<OrganizationMembershipSearchCriteria>(), It.IsAny<bool>()))
            .ReturnsAsync(new OrganizationMembershipSearchResult { Results = memberships, TotalCount = memberships.Count });
    }

    private static Contact Contact(string id, string userId, string email) => new()
    {
        Id = id,
        FullName = "Homer Simpson",
        SecurityAccounts = [new ApplicationUser { Id = userId, Email = email }],
    };

    private static OrganizationMembership Membership(string userId, string status) => new()
    {
        UserId = userId,
        OrganizationId = OrgId,
        Status = status,
    };
}
