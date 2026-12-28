using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Execution;
using GraphQL.Types;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Platform.Core.Security.Captcha;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models.RegisterOrganization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Infrastructure.Captcha;
using Xunit;

namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Schemas;

/// <summary>
/// The anonymous mutations that send e-mails ask the captcha guard first, for the right store and the address that gets the e-mail.
/// </summary>
public class CaptchaProtectionTests
{
    private const string Store = "B2B-store";

    private CaptchaRequest _request;

    [Fact]
    public async Task RequestRegistration_OfAPerson_CountsTheAccountEmail()
    {
        await CheckAsync("requestRegistration", new RegisterRequestCommand { StoreId = Store, Account = new Account { Email = "buyer@example.com" } });

        AssertRequest("requestRegistration", "buyer@example.com");
    }

    [Theory]
    [InlineData("listed@example.com", "single@example.com", "listed@example.com")]
    [InlineData(null, "single@example.com", "single@example.com")]
    [InlineData("", null, "buyer@example.com")]
    [InlineData(null, null, "buyer@example.com")]
    public async Task RequestRegistration_OfAnOrganization_CountsTheAddressThatGetsTheEmail(string listed, string single, string expected)
    {
        await CheckAsync("requestRegistration", new RegisterRequestCommand
        {
            StoreId = Store,
            Account = new Account { Email = "buyer@example.com" },
            Organization = new RegisteredOrganization
            {
                Addresses = listed == null ? null : [new Address { Email = listed }],
                Address = single == null ? null : new Address { Email = single },
            },
        });

        AssertRequest("requestRegistration", expected);
    }

    [Theory]
    [InlineData("user-1", "other@example.com", "user-1")]
    [InlineData("", "buyer@example.com", "buyer@example.com")]
    [InlineData(null, "buyer@example.com", "buyer@example.com")]
    public async Task SendVerifyEmail_CountsTheAccountTheHandlerFinds(string userId, string email, string expected)
    {
        await CheckAsync("sendVerifyEmail", new SendVerifyEmailCommand(Store, "en-US", email, userId));

        AssertRequest("sendVerifyEmail", expected);
    }

    [Fact]
    public async Task SendPasswordResetEmail_CountsTheTypedLogin()
    {
        await CheckAsync("sendPasswordResetEmail", new SendPasswordResetEmailCommand { StoreId = Store, LoginOrEmail = "buyer" });

        AssertRequest("sendPasswordResetEmail", "buyer");
    }

    private void AssertRequest(string operation, string subject)
    {
        Assert.Equal(operation, _request.Operation);
        Assert.Equal("Store", _request.ScopeType);
        Assert.Equal(Store, _request.ScopeId);
        Assert.Equal(subject, _request.Subject);
    }

    private async Task CheckAsync(string fieldName, object command)
    {
        var guard = new Mock<ICaptchaGuard>();
        guard.Setup(x => x.CheckAsync(It.IsAny<CaptchaRequest>(), It.IsAny<CancellationToken>()))
            .Callback((CaptchaRequest request, CancellationToken _) => _request = request)
            .ReturnsAsync(new CaptchaCheckResult { Status = CaptchaCheckStatus.Required });

        var context = new ResolveFieldContext
        {
            Arguments = new Dictionary<string, ArgumentValue> { ["command"] = new(command, ArgumentSource.Variable) },
            RequestServices = new ServiceCollection().AddSingleton(guard.Object).BuildServiceProvider(),
            UserContext = new GraphQLUserContext(new ClaimsPrincipal(new ClaimsIdentity())),
        };

        // The refusal comes before the resolver, which has no mediator here
        var field = BuildSchema().Mutation!.Fields.Single(x => x.Name == fieldName);
        await Assert.ThrowsAsync<CaptchaExecutionError>(async () => await field.Resolver!.ResolveAsync(context));
    }

    private static Schema BuildSchema()
    {
        var schema = new Schema { Query = new ObjectGraphType(), Mutation = new ObjectGraphType() };
        new ProfileSchema(Mock.Of<IAuthorizationService>(), () => null, Mock.Of<IMemberAggregateFactory>(), NullLogger<ProfileSchema>.Instance).Build(schema);
        new SendPasswordResetEmailCommandBuilder(Mock.Of<IAuthorizationService>()).Build(schema);
        return schema;
    }
}
