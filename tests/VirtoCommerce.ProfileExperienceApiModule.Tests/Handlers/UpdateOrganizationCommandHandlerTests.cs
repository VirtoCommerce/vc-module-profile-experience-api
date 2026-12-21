using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using System.Threading;
using System.Threading.Tasks;
using AutoFixture;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Organization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Configuration;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.ProfileExperienceApiModule.Data.Validators;
using VirtoCommerce.Xapi.Core.Models;
using VirtoCommerce.Xapi.Core.Services;
using VirtoCommerce.Xapi.Tests.Helpers;
using Xunit;


namespace VirtoCommerce.ProfileExperienceApiModule.Tests.Handlers
{
    public class UpdateOrganizationCommandHandlerTests : MoqHelper
    {
        [Fact]
        public async Task Handle_RequestWithDynamicProperties_UpdateDynamicPropertyCalled()
        {
            // Arragne
            var aggregateRepositoryMock = new Mock<IOrganizationAggregateRepository>();
            var dynamicPropertyUpdaterServiceMock = new Mock<IDynamicPropertyUpdaterService>();

            var organization = _fixture.Create<Organization>();
            var organizatnoAggregate = new OrganizationAggregate { Member = organization };

            aggregateRepositoryMock
                .Setup(x => x.GetMemberAggregateRootByIdAsync<OrganizationAggregate>(It.IsAny<string>()))
                .ReturnsAsync(organizatnoAggregate);

            var disabledOptions = new InputValidationOptions { NameValidationPattern = null, EnableNoHtmlTagsValidation = false, EnableScriptInjectionValidation = false };
            var organizationValidator = new OrganizationValidator(Options.Create(disabledOptions));

            var handler = new UpdateOrganizationCommandHandler(
                new ProfileExperienceApiModuleMapper(),
                aggregateRepositoryMock.Object,
                dynamicPropertyUpdaterServiceMock.Object,
                organizationValidator);

            var command = _fixture.Create<UpdateOrganizationCommand>();

            // Act
            var aggregate = await handler.Handle(command, CancellationToken.None);

            // Assert
            dynamicPropertyUpdaterServiceMock.Verify(x => x.UpdateDynamicPropertyValues(It.Is<Organization>(x => x == organization),
                It.Is<IList<DynamicPropertyValue>>(x => x == command.DynamicProperties)), Times.Once);
        }


        [Fact]
        public async Task Handle_MoreAddressesThanAllowedPerRequest_RejectsBeforeLoadingTheOrganization()
        {
            // The addresses sent replace the organization's address book
            var aggregateRepositoryMock = new Mock<IOrganizationAggregateRepository>();
            var options = Options.Create(new InputValidationOptions { MaxAddressesPerRequest = 2 });
            var handler = new UpdateOrganizationCommandHandler(
                new ProfileExperienceApiModuleMapper(),
                aggregateRepositoryMock.Object,
                Mock.Of<IDynamicPropertyUpdaterService>(),
                new OrganizationValidator(options),
                options);

            var command = new UpdateOrganizationCommand
            {
                Id = "org-1",
                Addresses = Enumerable.Range(0, 3).Select(i => new Address { Line1 = $"Street {i}" }).ToList(),
            };

            var exception = await Assert.ThrowsAsync<ValidationException>(() => handler.Handle(command, CancellationToken.None));

            Assert.Equal(VirtoCommerce.ProfileExperienceApiModule.Data.ModuleConstants.ValidationErrorCodes.TooManyAddresses, exception.Errors.Single().ErrorCode);
            aggregateRepositoryMock.Verify(x => x.GetMemberAggregateRootByIdAsync<OrganizationAggregate>(It.IsAny<string>()), Times.Never);
        }
    }
}
