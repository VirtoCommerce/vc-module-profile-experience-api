using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentValidation;
using GraphQL;
using GraphQL.Builders;
using GraphQL.Resolvers;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using VirtoCommerce.CoreModule.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Security.Authorization;
using VirtoCommerce.Platform.Security.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Organization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Vendor;
using VirtoCommerce.ProfileExperienceApiModule.Data.Authorization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;
using VirtoCommerce.ProfileExperienceApiModule.Data.Extensions;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models;
using VirtoCommerce.ProfileExperienceApiModule.Data.Models.RegisterOrganization;
using VirtoCommerce.ProfileExperienceApiModule.Data.Queries;
using VirtoCommerce.ProfileExperienceApiModule.Data.Schemas.RegisterCompany;
using VirtoCommerce.ProfileExperienceApiModule.Data.Services;
using VirtoCommerce.Xapi.Core.Extensions;
using VirtoCommerce.Xapi.Core.Helpers;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Security.Authorization;
using ProfilePermissions = VirtoCommerce.ProfileExperienceApiModule.Data.ModuleConstants.Security.Permissions;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Schemas
{
    public class ProfileSchema : ISchemaBuilder, IProfileAuthorizationService
    {
        public const string _commandName = "command";

        /// <summary>
        /// GraphQL error code returned by the security fields that copied the platform security REST API.
        /// </summary>
        public const string NotSupportedErrorCode = "NOT_SUPPORTED";

        private const string SecurityRestApiHint = "Use the platform security REST API (/api/platform/security) instead.";
        private const string CustomerRestApiHint = "Use the platform customer REST API (/api/members, /api/contacts, /api/organizations) instead.";

        private readonly IAuthorizationService _authorizationService;
        private readonly Func<SignInManager<ApplicationUser>> _signInManagerFactory;
        private readonly ILogger<ProfileSchema> _logger;

        public ProfileSchema(
            IAuthorizationService authorizationService,
            Func<SignInManager<ApplicationUser>> signInManagerFactory,
            IMemberAggregateFactory factory,
            ILogger<ProfileSchema> logger)
        {
            _authorizationService = authorizationService;
            _signInManagerFactory = signInManagerFactory;
            _logger = logger;
        }

        [Obsolete("Use the constructor without IMediator. The mediator is resolved from context.RequestServices per request.", DiagnosticId = "VC0015", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
        public ProfileSchema(
            IMediator mediator,
            IAuthorizationService authorizationService,
            Func<SignInManager<ApplicationUser>> signInManagerFactory,
            IMemberAggregateFactory factory,
            ILogger<ProfileSchema> logger)
            : this(authorizationService, signInManagerFactory, factory, logger)
        {
        }

        public void Build(ISchema schema)
        {
            // Value converters
            ValueConverter.Register<int, AddressType>(x => (AddressType)x);

            //Queries

            schema.Query.AddField(new FieldType
            {
                Name = "me",
                Arguments = new QueryArguments(new QueryArgument<StringGraphType> { Name = "userId" }),
                Type = GraphTypeExtensionHelper.GetActualType<UserType>(),
                Resolver = new FuncFieldResolver<object>(async context =>
                {
                    var principal = context.GetCurrentPrincipal();
                    var userName = principal?.Identity?.Name;
                    if (!string.IsNullOrEmpty(userName))
                    {
                        var result = await context.GetMediator().Send(new GetUserQuery
                        {
                            UserName = userName
                        });
                        return result;
                    }

                    var anonymousUser = AnonymousUser.Instance;

                    var userId = principal?.FindFirstValue(ClaimTypes.NameIdentifier) ??
                                 context.GetArgument<string>("userId");

                    if (!string.IsNullOrEmpty(userId) && !await UserExistsAsync(userId))
                    {
                        anonymousUser.Id = userId;
                    }

                    return anonymousUser;
                })
            });

            schema.AddMemberQuery<OrganizationAggregate, OrganizationType, GetOrganizationByIdQuery>(
                "organization", (context, aggregate) => CheckAuthAsync(context, aggregate));

            schema.AddMemberQuery<ContactAggregate, ContactType, GetContactByIdQuery>(
                "contact", (context, aggregate) => CheckAuthAsync(context, aggregate));

            schema.AddMemberQuery<VendorAggregate, VendorType, GetVendorByIdQuery>(
                "vendor", (context, aggregate) => CheckAuthAsync(context, aggregate));

#pragma warning disable S125 // Sections of code should not be commented out
            /*                         
               query {
                     checkEmailUniqueness(email: "user@email")
               }                         
            */
#pragma warning restore S125 // Sections of code should not be commented out

            _ = schema.Query.AddField(new FieldType
            {
                Name = "checkEmailUniqueness",
                Arguments = new QueryArguments(new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "email" }),
                Type = GraphTypeExtensionHelper.GetActualType<BooleanGraphType>(),
                Resolver = new FuncFieldResolver<object>(async context =>
                {
                    var result = await context.GetMediator().Send(new CheckEmailUniquenessQuery
                    {
                        Email = context.GetArgument<string>("email"),
                    });

                    return result.IsUnique;
                })
            });

#pragma warning disable S125 // Sections of code should not be commented out
            /*
               query {
                     checkDuplicateAddress(memberId: "memberId", address: { city: "city", countryCode: "US", line1: "line1", postalCode: "12345" })
                     {
                         isDuplicated
                     }
               }
            */
#pragma warning restore S125 // Sections of code should not be commented out

            _ = schema.Query.AddField(new FieldType
            {
                Name = "checkDuplicateAddress",
                Arguments = new QueryArguments(
                    new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "memberId" },
                    new QueryArgument<NonNullGraphType<InputMemberAddressType>> { Name = "address" }),
                Type = GraphTypeExtensionHelper.GetActualType<AddressDuplicatedResultType>(),
                Resolver = new FuncFieldResolver<object>(async context =>
                {
                    var result = await context.GetMediator().Send(new CheckDuplicateAddressQuery
                    {
                        MemberId = context.GetArgument<string>("memberId"),
                        Address = context.GetArgument<MemberAddress>("address"),
                    });

                    return result;
                })
            });

#pragma warning disable S125 // Sections of code should not be commented out
            /*                         
               query {
                     validatePassword(password: "pswd")
               }                         
            */
#pragma warning restore S125 // Sections of code should not be commented out
            _ = schema.Query.AddField(new FieldType
            {
                Name = "validatePassword",
                Arguments = new QueryArguments(new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "password" }),
                Type = GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>(),
                Resolver = new FuncFieldResolver<object>(async context =>
                {
                    var result = await context.GetMediator().Send(new PasswordValidationQuery
                    {
                        Password = context.GetArgument<string>("password"),
                    });

                    return result;
                })
            });

            #region updateAddressMutation

            // sample code for updating addresses:
#pragma warning disable S125 // Sections of code should not be commented out
            /*
                        mutation updateMemberAddresses($command: UpdateMemberAddressesCommand!){
                          updateMemberAddresses(command: $command)
                          {
                            memberType
                            addresses { key city countryCode countryName email firstName  lastName line1 line2 middleName name phone postalCode regionId regionName zip }
                          }
                        }
                        query variables:
                        {
                            "command": {
                              "memberId": "any-member-id",
                              "addresses": [{"addressType": "Shipping", "name": "string", "countryCode": "string", "countryName": "string", "city": "string", "postalCode": "string", "line1": "string", "regionId": "string", "regionName": "string", "firstName": "string", "lastName": "string", "phone": "string", "email": "string", "regionId": "string"
                                }]
                            }
                        }
                         */
#pragma warning restore S125 // Sections of code should not be commented out

            #endregion
            _ = schema.Mutation.AddField(FieldBuilder<object, MemberAggregateRootBase>
                            .Create("updateMemberAddresses", GraphTypeExtensionHelper.GetActualType<MemberType>())
                            .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputUpdateMemberAddressType>>(), _commandName)
                            .ResolveAsync(async context =>
                            {
                                var type = GenericTypeHelper.GetActualType<UpdateMemberAddressesCommand>();
                                var command = (UpdateMemberAddressesCommand)context.GetArgument(type, _commandName);
                                await CheckAuthAsync(context, command);
                                return await SendCommandAsync(context, command);
                            })
                            .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, MemberAggregateRootBase>
                            .Create("deleteMemberAddresses", GraphTypeExtensionHelper.GetActualType<MemberType>())
                            .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputDeleteMemberAddressType>>(), _commandName)
                            .ResolveAsync(async context =>
                            {
                                var type = GenericTypeHelper.GetActualType<DeleteMemberAddressesCommand>();
                                var command = (DeleteMemberAddressesCommand)context.GetArgument(type, _commandName);
                                await CheckAuthAsync(context, command);
                                return await context.GetMediator().Send(command);
                            })
                            .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<OrganizationAggregate, OrganizationAggregate>
                            .Create("updateOrganization", GraphTypeExtensionHelper.GetActualType<OrganizationType>())
                            .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputUpdateOrganizationType>>(), _commandName)
                            .ResolveAsync(async context =>
                            {
                                var type = GenericTypeHelper.GetActualType<UpdateOrganizationCommand>();
                                var command = (UpdateOrganizationCommand)context.GetArgument(type, _commandName);
                                await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationEdit);
                                return await SendCommandAsync(context, command);
                            })
                            .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, MemberAggregateRootBase>
                            .Create("removeMemberFromOrganization", GraphTypeExtensionHelper.GetActualType<ContactType>())
                            .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputRemoveMemberFromOrganizationType>>(), _commandName)
                            .ResolveAsync(async context =>
                            {
                                var type = GenericTypeHelper.GetActualType<RemoveMemberFromOrganizationCommand>();
                                var command = (RemoveMemberFromOrganizationCommand)context.GetArgument(type, _commandName);
                                await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationEdit);
                                return await context.GetMediator().Send(command);
                            })
                            .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<RegisterOrganizationResult, RegisterOrganizationResult>
                            .Create("requestRegistration", GraphTypeExtensionHelper.GetActualType<RequestRegistrationType>())
                            .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputRequestRegistrationType>>(), _commandName)
                            .ResolveAsync(async context =>
                            {
                                var type = GenericTypeHelper.GetActualType<RegisterRequestCommand>();
                                var command = (RegisterRequestCommand)context.GetArgument(type, _commandName);
                                return await context.GetMediator().Send(command);
                            })
                            .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<ContactAggregate, ContactAggregate>
                            .Create("updateContact", GraphTypeExtensionHelper.GetActualType<ContactType>())
                            .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputUpdateContactType>>(), _commandName)
                            .ResolveAsync(async context =>
                            {
                                var type = GenericTypeHelper.GetActualType<UpdateContactCommand>();
                                var command = (UpdateContactCommand)context.GetArgument(type, _commandName);
                                command.UserId = context.GetCurrentUserId();
                                command.OrganizationId = context.GetCurrentOrganizationId();
                                await CheckAuthAsync(context, command);
                                return await SendCommandAsync(context, command);

                            })
                            .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, IdentityResult>
                          .Create("updatePersonalData", GraphTypeExtensionHelper.GetActualType<IdentityResultType>())
                          .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputUpdatePersonalDataType>>(), _commandName)
                          .ResolveAsync(async context =>
                          {
                              var type = GenericTypeHelper.GetActualType<UpdatePersonalDataCommand>();
                              var command = (UpdatePersonalDataCommand)context.GetArgument(type, _commandName);
                              await CheckAuthAsync(context, command);
                              return await SendCommandAsync(context, command);
                          })
                          .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, IMemberAggregateRoot>
                        .Create("updateMemberDynamicProperties", GraphTypeExtensionHelper.GetActualType<MemberType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputUpdateMemberDynamicPropertiesType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<UpdateMemberDynamicPropertiesCommand>();
                            var command = (UpdateMemberDynamicPropertiesCommand)context.GetArgument(type, _commandName);
                            // The caller's own member only; the back office changes other members through the platform REST API
                            await CheckAuthAsync(context, command);

                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, bool>
                        .Create("sendVerifyEmail", typeof(BooleanGraphType))
                        .Argument(GraphTypeExtensionHelper.GetActualType<InputSendVerifyEmailType>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<SendVerifyEmailCommand>();
                            var command = (SendVerifyEmailCommand)context.GetArgument(type, _commandName);

                            if (context.IsAuthenticated())
                            {
                                command.UserId = context.GetCurrentUserId();
                                command.Email = await GetUserEmailAsync(context.GetCurrentUserId());
                            }

                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<RegisterOrganizationResult, IdentityResultResponse>
                        .Create("confirmEmail", GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputConfirmEmailType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<ConfirmEmailCommand>();
                            var command = (ConfirmEmailCommand)context.GetArgument(type, _commandName);

                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, IdentityResultResponse>
                        .Create("resetPasswordByToken", GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<InputResetPasswordByTokenType>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<ResetPasswordByTokenCommand>();
                            var command = (ResetPasswordByTokenCommand)context.GetArgument(type, _commandName);

                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, IdentityResultResponse>
                        .Create("changePassword", GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<InputChangePasswordType>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<ChangePasswordCommand>();
                            var command = (ChangePasswordCommand)context.GetArgument(type, _commandName);
                            await CheckAuthAsync(context, command, checkPasswordExpired: false);

                            command.SessionGroupId = context.User.FindFirstValue(OpenIddictConstants.Claims.Private.AuthorizationId);

                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<ContactAggregate, ContactAggregate>
                        .Create("lockOrganizationContact", GraphTypeExtensionHelper.GetActualType<ContactType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputLockUnlockOrganizationContactType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<LockOrganizationContactCommand>();
                            var command = (LockOrganizationContactCommand)context.GetArgument(type, _commandName);
                            command.OrganizationId = context.GetCurrentOrganizationId();
                            await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationEdit);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<ContactAggregate, ContactAggregate>
                        .Create("unlockOrganizationContact", GraphTypeExtensionHelper.GetActualType<ContactType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputLockUnlockOrganizationContactType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<UnlockOrganizationContactCommand>();
                            var command = (UnlockOrganizationContactCommand)context.GetArgument(type, _commandName);
                            command.OrganizationId = context.GetCurrentOrganizationId();
                            await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationEdit);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            // Security API fields

            #region invite user

#pragma warning disable S125 // Sections of code should not be commented out
            /*
            mutation ($command: InputInviteUserType!){
                inviteUser(command: $command){ succeeded errors { code }}
            }
            Query variables:
            {
                "command": {
                    "storeId": "my-store",
                    "organizationId": "my-org",
                    "urlSuffix": "/invite",
                    "email": "example@example.org",
                    "message": "Message"
                }
            }
             */
#pragma warning restore S125 // Sections of code should not be commented out

            #endregion
            _ = schema.Mutation.AddField(
                        FieldBuilder<object, IdentityResultResponse>
                        .Create("inviteUser", GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputInviteUserType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<InviteUserCommand>();
                            var command = (InviteUserCommand)context.GetArgument(type, _commandName);
                            await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationUserInvite);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<ContactAggregate, ContactAggregate>
                        .Create("acceptOrganizationInvite", GraphTypeExtensionHelper.GetActualType<ContactType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputAcceptRejectOrganizationInviteType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<AcceptOrganizationInviteCommand>();
                            var command = (AcceptOrganizationInviteCommand)context.GetArgument(type, _commandName);
                            command.UserId = context.GetCurrentUserId();
                            await CheckAuthAsync(context, command);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<ContactAggregate, ContactAggregate>
                        .Create("rejectOrganizationInvite", GraphTypeExtensionHelper.GetActualType<ContactType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputAcceptRejectOrganizationInviteType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<RejectOrganizationInviteCommand>();
                            var command = (RejectOrganizationInviteCommand)context.GetArgument(type, _commandName);
                            command.UserId = context.GetCurrentUserId();
                            await CheckAuthAsync(context, command);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<ContactAggregate, ContactAggregate>
                        .Create("revokeOrganizationInvite", GraphTypeExtensionHelper.GetActualType<ContactType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputRevokeOrganizationInviteType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<RevokeOrganizationInviteCommand>();
                            var command = (RevokeOrganizationInviteCommand)context.GetArgument(type, _commandName);
                            command.OrganizationId = context.GetCurrentOrganizationId();
                            await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationEdit);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, IdentityResultResponse>
                        .Create("resendOrganizationInvite", GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputResendOrganizationInviteType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<ResendOrganizationInviteCommand>();
                            var command = (ResendOrganizationInviteCommand)context.GetArgument(type, _commandName);
                            command.OrganizationId = context.GetCurrentOrganizationId();
                            await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationEdit);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            #region register by invitation

#pragma warning disable S125 // Sections of code should not be commented out
            /*
            mutation ($command: InputRegisterByInvitationType!){
                registerByInvitation(command: $command){ succeeded errors { code }}
            }
            Query variables:
            {
                "command": {
                    "userId": "my-user",
                    "token": "large-unique-token",
                    "firstName": "John",
                    "lastName": "Smith",
                    "phone": "+12025550000",
                    "userName": "johnsmith",
                    "password": "password1!"
                }
            }
             */
#pragma warning restore S125 // Sections of code should not be commented out

            #endregion
            _ = schema.Mutation.AddField(FieldBuilder<object, IdentityResultResponse>
                        .Create("registerByInvitation", GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputRegisterByInvitationType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<RegisterByInvitationCommand>();
                            var command = (RegisterByInvitationCommand)context.GetArgument(type, _commandName);
                            return await context.GetMediator().Send(command);
                        })
                        .FieldType);

            _ = schema.Mutation.AddField(FieldBuilder<object, IdentityResultResponse>
                        .Create("changeOrganizationContactRole", GraphTypeExtensionHelper.GetActualType<CustomIdentityResultType>())
                        .Argument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<InputChangeOrganizationContactRoleType>>(), _commandName)
                        .ResolveAsync(async context =>
                        {
                            var type = GenericTypeHelper.GetActualType<ChangeOrganizationContactRoleCommand>();
                            var command = (ChangeOrganizationContactRoleCommand)context.GetArgument(type, _commandName);
                            command.OrganizationId = context.GetCurrentOrganizationId();
                            await CheckAuthAsync(context, command, ProfilePermissions.MyOrganizationEdit);
                            return await context.GetMediator().Send(command);
                        })
            .FieldType);

            AddNotSupportedFields(schema);
        }

        /// <summary>
        /// Adds the fields that no customer scenario uses. They keep their names, arguments and types so that existing
        /// clients still validate, are deprecated, and run no code: their resolver throws the
        /// <see cref="NotSupportedErrorCode"/> error before anything else. They will be removed in a future version.
        /// </summary>
        private static void AddNotSupportedFields(ISchema schema)
        {
            schema.Query.AddField(NotSupported(new FieldType
            {
                Name = "user",
                Type = GraphTypeExtensionHelper.GetActualType<UserType>(),
                Arguments = new QueryArguments(
                    new QueryArgument<StringGraphType> { Name = "id" },
                    new QueryArgument<StringGraphType> { Name = "userName" },
                    new QueryArgument<StringGraphType> { Name = "email" },
                    new QueryArgument<StringGraphType> { Name = "loginProvider" },
                    new QueryArgument<StringGraphType> { Name = "providerKey" }),
            }, SecurityRestApiHint));

            schema.Query.AddField(NotSupported(new FieldType
            {
                Name = "role",
                Type = GraphTypeExtensionHelper.GetActualType<RoleType>(),
                Arguments = new QueryArguments(new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "roleName" }),
            }, SecurityRestApiHint));

            schema.Query.AddField(NotSupported(new FieldType
            {
                Name = "checkUsernameUniqueness",
                Type = GraphTypeExtensionHelper.GetActualType<BooleanGraphType>(),
                Arguments = new QueryArguments(new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "username" }),
            }, SecurityRestApiHint));

            schema.Query.AddField(NotSupported(GraphTypeExtensionHelper
                .CreateConnection<OrganizationType, object>("organizations")
                .Argument<StringGraphType>("searchPhrase", "This parameter applies a filter to the query results")
                .Argument<StringGraphType>("sort", "The sort expression")
                .PageSize(20)
                .FieldType, CustomerRestApiHint));

            schema.Query.AddField(NotSupported(GraphTypeExtensionHelper
                .CreateConnection<ContactType, object>("contacts")
                .Argument<StringGraphType>("searchPhrase", "This parameter applies a filter to the query results")
                .Argument<StringGraphType>("sort", "The sort expression")
                .PageSize(20)
                .FieldType, CustomerRestApiHint));

#pragma warning disable VC0016 // The input types stay in the schema until the fields are removed
            schema.Mutation.AddField(NotSupportedMutation<InputCreateUserType>("createUser", GraphTypeExtensionHelper.GetActualType<IdentityResultType>(), SecurityRestApiHint));
            schema.Mutation.AddField(NotSupportedMutation<InputUpdateUserType>("updateUser", GraphTypeExtensionHelper.GetActualType<IdentityResultType>(), SecurityRestApiHint));
            schema.Mutation.AddField(NotSupportedMutation<InputDeleteUserType>("deleteUsers", GraphTypeExtensionHelper.GetActualType<IdentityResultType>(), SecurityRestApiHint));
            schema.Mutation.AddField(NotSupportedMutation<InputUpdateRoleType>("updateRole", GraphTypeExtensionHelper.GetActualType<IdentityResultType>(), SecurityRestApiHint));
            schema.Mutation.AddField(NotSupportedMutation<InputCreateContactType>("createContact", GraphTypeExtensionHelper.GetActualType<ContactType>(), CustomerRestApiHint));
            schema.Mutation.AddField(NotSupportedMutation<InputCreateOrganizationType>("createOrganization", GraphTypeExtensionHelper.GetActualType<OrganizationType>(), CustomerRestApiHint));
            schema.Mutation.AddField(NotSupportedMutation<InputDeleteContactType>("deleteContact", typeof(BooleanGraphType), CustomerRestApiHint));
#pragma warning restore VC0016
        }

        private static FieldType NotSupportedMutation<TInput>(string name, Type returnType, string restApiHint)
            where TInput : IGraphType
        {
            return NotSupported(new FieldType
            {
                Name = name,
                Type = returnType,
                Arguments = new QueryArguments(new QueryArgument(GraphTypeExtensionHelper.GetActualComplexType<NonNullGraphType<TInput>>()) { Name = _commandName }),
            }, restApiHint);
        }

        private static FieldType NotSupported(FieldType field, string restApiHint)
        {
            field.DeprecationReason = $"Not supported. {restApiHint} This field will be removed in a future version.";
            field.Resolver = new FuncFieldResolver<object>(context => throw NotSupportedFieldError(context, restApiHint));
            return field;
        }

        /// <summary>
        /// The error the fields that no customer scenario uses return: they run nothing, whoever calls them, and are
        /// left in the schema only so that existing clients still validate. <paramref name="restApiHint"/> names the
        /// platform REST API to use instead.
        /// </summary>
        protected static ExecutionError NotSupportedFieldError(IResolveFieldContext context, string restApiHint)
        {
            return new ExecutionError($"The '{context.FieldDefinition.Name}' field is not supported. {restApiHint}")
            {
                Code = NotSupportedErrorCode,
            };
        }

        // PT-1654: Fix Authentication
        public async Task CheckAuthAsync(IResolveFieldContext context, object resource, string permission = null, bool checkPasswordExpired = true)
        {
            var principal = context.GetCurrentPrincipal();
            var userId = principal.GetCurrentUserId();
#pragma warning disable VC0016 // Type or member is obsolete
            var isExternalSignIn = principal.IsExternalSignIn();
#pragma warning restore VC0016 // Type or member is obsolete
            var isImpersonated = principal.IsImpersonated();

            var signInManager = _signInManagerFactory();

            try
            {
                var user = await signInManager.UserManager.FindByIdAsync(userId) ?? new ApplicationUser
                {
                    Id = userId,
                    UserName = Xapi.Core.ModuleConstants.AnonymousUser.UserName,
                };

                if (checkPasswordExpired && user.PasswordExpired && !isExternalSignIn && !isImpersonated)
                {
                    throw AuthorizationError.PasswordExpired();
                }

                var userPrincipal = await signInManager.CreateUserPrincipalAsync(user);

                // The current organization and org-scoped permissions live only in the JWT, not in the
                // DB-reconstructed principal; copy them so resource-based authorization can read them.
                CopyOrganizationAndPermissionClaims(from: principal, to: userPrincipal);

                if (!string.IsNullOrEmpty(permission))
                {
                    if (user.Logins is null)
                    {
                        throw AuthorizationError.AnonymousAccessDenied();
                    }

                    // Use the principal from the HTTP context (JWT) rather than the DB-reconstructed principal,
                    // because org-scoped permissions are added to the JWT by OrganizationIdClaimProvider
                    // and are not present in roles loaded from the database.
                    var permissionAuthorizationResult = await _authorizationService.AuthorizeAsync(principal,
                        null, new PermissionAuthorizationRequirement(permission));
                    if (!permissionAuthorizationResult.Succeeded)
                    {
                        throw AuthorizationError.PermissionRequired(permission);
                    }
                }

                var authorizationResult = await _authorizationService.AuthorizeAsync(userPrincipal, resource,
                    new ProfileAuthorizationRequirement());

                if (!authorizationResult.Succeeded)
                {
                    throw AuthorizationError.Forbidden();
                }
            }
            catch (AuthorizationError ex)
            {
                _logger.Log(LogLevel.Error,
                    "message: {message}, userId: {userId}, resource: {resource}, permission: {permission}",
                    ex.Message, userId, resource, permission);
                throw;
            }
            finally
            {
                signInManager.UserManager.Dispose();
            }
        }

        private static void CopyOrganizationAndPermissionClaims(ClaimsPrincipal from, ClaimsPrincipal to)
        {
            if (from == null || to.Identity is not ClaimsIdentity identity)
            {
                return;
            }

            CopyMissingClaims(from, identity, CustomerModule.Core.ModuleConstants.Security.Claims.OrganizationId);
            CopyMissingClaims(from, identity, Platform.Core.PlatformConstants.Security.Claims.PermissionClaimType);
        }

        private static void CopyMissingClaims(ClaimsPrincipal from, ClaimsIdentity to, string claimType)
        {
            var existing = to.FindAll(claimType).Select(x => x.Value).ToHashSet(System.StringComparer.OrdinalIgnoreCase);
            var missing = from.FindAll(claimType)
                .Select(x => x.Value)
                .Where(value => !existing.Contains(value))
                .Distinct(System.StringComparer.OrdinalIgnoreCase);

            foreach (var value in missing)
            {
                to.AddClaim(new Claim(claimType, value));
            }
        }

        private async Task<string> GetUserEmailAsync(string userId)
        {
            var signInManager = _signInManagerFactory();

            var user = await signInManager.UserManager.FindByIdAsync(userId);

            return user?.Email;
        }

        private async Task<bool> UserExistsAsync(string userId)
        {
            var signInManager = _signInManagerFactory();
            var user = await signInManager.UserManager.FindByIdAsync(userId);

            return user != null;
        }

        // An exception without failures has nothing to name, so it keeps the default error
        private static async Task<TResult> SendCommandAsync<TResult>(IResolveFieldContext context, IRequest<TResult> command)
        {
            try
            {
                return await context.GetMediator().Send(command);
            }
            catch (ValidationException exception) when (exception.Errors.Any())
            {
                context.Errors.AddRange(exception.ToExecutionErrors(context));

                return default;
            }
        }
    }
}
