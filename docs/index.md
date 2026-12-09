# Overview

The X-Profile module provides high performance search queries for customer and company data.

## Key Features
Through X-Profile, you can perform create, read, update, and delete (CRUD) operations with **users**, **companies**, and **contacts**.
All such operations can be completed with various queries, which are listed and detailed in the sections below.

## How It Works
Just like other xAPI modules, X-Profile resides on a website's or application's back end and is managed with queries. It enables efficiently creating, updating, and deleting various entity profiles. The chart below shows how X-Profile works in case of creating a new user (customer):

![Creating new user process explained](./media/x-profile-creating-new-user-chart-sm.png)

## QueryRoot
List of available queries:

|#|Endpoint|Arguments|Return|
|-|-|-|-|
|1|[organization](#organization)|`id`|Organization|
|2|[contact](#contact)|`id`|Contact|
|3|[role](#role)|`roleName`|Role. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use [`GET /api/platform/security/roles/{roleName}`](#not-supported-fields)|
|4|[user](#user)|`id` `userName` `email` `loginProvider` `providerKey`|User. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use [`GET /api/platform/security/users/...`](#not-supported-fields); for the current user, use `me`|

### Organization
With this query, you can get the organization (company) by its ID:

```
{
  organization(id: "689a72757c754bef97cde51afc663430") {
    id
    name
    ownerId
    parentId
    businessCategory
    addresses {
      name
      addressType
      isDefault
    }
    defaultBillingAddress {
      name
    }
    defaultShippingAddress {
      name
    }
  }
}
```

### Contact
With this query, you can get the contact by its ID:

```
{
  contact(id: "5f807280-bb1a-42b2-9a96-ed107269ea06") {
    id
    fullName
    memberType
    name
    organizationId
    emails
    organizations {
      name
    }
    addresses {
      name
      addressType
      isDefault
    }
    defaultBillingAddress {
      name
    }
    defaultShippingAddress {
      name
    }
  }
}
```

### Role
Not supported. The query is deprecated and returns the `NOT_SUPPORTED` error. Use the platform REST API `GET /api/platform/security/roles/{roleName}`.

### User
Not supported. The query is deprecated and returns the `NOT_SUPPORTED` error. Use the `me` query for the current user, or the platform REST API `/api/platform/security/users` for other users.

## Not supported fields
These fields are not used by any customer (Virto Commerce Frontend) scenario. They are deprecated, kept in the schema so that existing clients still validate, and return the `NOT_SUPPORTED` error for every caller, administrators included. They will be removed in a future version. Use the platform REST API instead:

|Field|Platform REST API|
|-|-|
|`user` query|`GET /api/platform/security/users/{userName}`, `GET /api/platform/security/users/id/{id}`|
|`role` query|`GET /api/platform/security/roles/{roleName}`|
|`checkUsernameUniqueness` query|`GET /api/platform/security/users/{userName}`|
|`organizations` query|`POST /api/organizations/search`|
|`contacts` query|`POST /api/contacts/search`|
|`createUser` mutation|`POST /api/platform/security/users/create`|
|`updateUser` mutation|`PUT /api/platform/security/users`|
|`deleteUsers` mutation|`DELETE /api/platform/security/users`|
|`updateRole` mutation|`PUT /api/platform/security/roles`|
|`createContact` mutation|`POST /api/contacts`|
|`createOrganization` mutation|`POST /api/organizations`|
|`deleteContact` mutation|`DELETE /api/members`|

`updateMemberDynamicProperties` stays supported for the caller's own member: a signed-in customer changes dynamic properties of their own contact with it, without the `customer:update` permission. Any other `memberId` is refused with the `Forbidden` error; the back office changes other members through `PUT /api/members`.

The error looks like this:

```json
{
  "errors": [
    {
      "message": "The 'createContact' field is not supported. Use the platform customer REST API (/api/members, /api/contacts, /api/organizations) instead.",
      "extensions": { "code": "NOT_SUPPORTED" }
    }
  ]
}
```

The fields run no code: the commands, queries and handlers that only they used are removed. `GetUserQuery`, `SearchOrganizationsQuery` and `SearchContactsQuery` stay, because `me`, `pageContext` and the nested `Contact.organizations` and `Organization.contacts` use them. The GraphQL input types of the fields remain so that the schema does not change; they, and the input types nested only in them, are marked `[Obsolete]` with the `VC0016` diagnostic ID and will be removed with the fields.

## Queryable Objects
This **Profile type schema** represents queryable objects for X-Profile:

![Profile schema type](./media/x-profile-type-schema.jpg)

## Mutations
List of mutations:

|#|Endpoint|Arguments|Description|
|-|-|-|-|
|1|[createContact](#createcontact)|`id` `name!` `memberType` `addresses` `phones` `emails` `groups` `fullName` `firstName!` `lastName!` `middleName` `salutation` `photoUrl` `timeZone` `defaultLanguage` `organizations`|Creates a contact. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use the platform customer REST API, see [Not supported fields](#not-supported-fields); customers register with [requestRegistration](#registrationRequest)|
|2|[updateContact](#updatecontact)|`id!` `name` `memberType` `addresses` `phones` `emails` `groups` `fullName` `firstName!` `lastName!` `middleName` `salutation` `photoUrl` `timeZone` `defaultLanguage` `organizations`|Updates a contact|
|3|[deleteContact](#deletecontact)|`contactId!`|Deletes a contact. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use the platform customer REST API, see [Not supported fields](#not-supported-fields); use `removeMemberFromOrganization` for an organization member|
|4|[lockOrganizationContact](#lockOrganizationContact)|`userId!`|Set _Locked_ status to a specified contact|
|5|[unlockOrganizationContact](#unlockOrganizationContact)|`userId!`|Set _Approved_ status to a specified contact|
|6|[createUser](#createuser)|`id` `email` `createdBy` `createdDate` `isAdministrator` `lockoutEnabled` `lockoutEnd` `logins` `memberId` `password` `phoneNumber` `phoneContactConfirmed` `photoUrl` `roles` `storeId` `twoFactorEnabled` `userName` `userType`|Creates a user. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use the platform security REST API, see [Not supported fields](#not-supported-fields); customers register with [requestRegistration](#registrationRequest) or `registerByInvitation`|
|7|[updateUser](#updateuser)|`accessFailedCount` `email!` `id!` `isAdministrator` `lockoutEnabled` `lockoutEnd` `memberId` `phoneNumber` `phoneNumberConfirmed` `photoUrl` `roles` `storeId` `twoFactorEnabled` `userName!` `userType!` `passwordHash` `securityStamp!`|Updates a user. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use [`PUT /api/platform/security/users`](#not-supported-fields); for the current user, use `updateContact` and `updatePersonalData`|
|8|[changeOrganizationContactRole](#changeOrganizationContactRole)|`userId! roleIds!`|Assign roles to a specified user|
|9|[deleteUsers](#deleteusers)|`userNames!`|Delete users. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use [`DELETE /api/platform/security/users`](#not-supported-fields)|
|10|[updateAddresses](#updateaddresses)|`contactId!` `addresses!`|Update an addresses|
|11|[createOrganization](#createorganization)|`id` `name` `memberType` `addresses` `phones` `emails` `groups`|Creates an organization. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use the platform customer REST API, see [Not supported fields](#not-supported-fields); companies register with [requestRegistration](#registrationRequest)|
|12|[updateOrganization](#updateorganization)|`id!` `name` `memberType` `addresses` `phones` `emails` `groups`|Updates an organization|
|13|[updateRole](#updaterole)|`concurrencyStamp` `id!` `name!` `description` `permissions!`|Updates a role. **Not supported** (deprecated): returns the `NOT_SUPPORTED` error, use [`PUT /api/platform/security/roles`](#not-supported-fields)|
|14|[registrationRequest](#registrationRequest)|`storeId!` `company!` `contact` `account`|Registers customer or company|
|15|[sendVerifyEmail](#sendVerifyEmail)|`storeId!` `languageCode!` `userId` `email`|Send email verification email by either userid or email|

### CreateContact
Not supported. The mutation is deprecated and returns the `NOT_SUPPORTED` error. Customers register with `requestRegistration`; administration uses the platform REST API `POST /api/contacts`.

#### Query:

```
mutation($command: InputCreateContactType!) {
  createContact(command: $command) {
    id
    name
    firstName
    lastName
  }
}
```

#### Variables:

```
{
  "command": {
  "firstName": "testGraphQlFirstName",
  "lastName": "testGraphQlLastName",
  "name": "testGraphQlName",
  "dynamicProperties": [
      {
          "name": "Default shipping address",
          "value": "test value"
      }
    ]
  }
}
```

### UpdateContact
#### Query:

```
mutation($command: InputUpdateContactType!){
  updateContact(command: $command) {
    id
    name
  }
}
```

#### Variables:

```
{
  "command": {
    "id": "550e9b14-ddde-46fe-bc28-0afec83ade96",
    "firstName": "testGraphQlFirstName2",
    "lastName": "testGraphQlLastName2",
    "dynamicProperties": [
      {
          "name": "Default shipping address",
          "value": "test value"
      }
    ]
	}
}
```

### DeleteContact
Not supported. The mutation is deprecated and returns the `NOT_SUPPORTED` error. Use `removeMemberFromOrganization` for an organization member, or the platform REST API `DELETE /api/members`.

#### Query:

```
mutation($command: InputDeleteContactType!){
  deleteContact(command: $command)
}
```
#### Variables:
```
{
  "command": {
    "contactId": "550e9b14-ddde-46fe-bc28-0afec83ade96"
  }
}
```

### LockOrganizationContact
#### Query:

```
mutation lockContact($command: InputLockUnlockOrganizationContactType!){
  lockOrganizationContact(command: $command){
  }
}
```
#### Variables:
```
{
  "command": {
    "userId":"5f807280-bb1a-42b2-9a96-ed107269ea06"
  }
}
```

### UnlockOrganizationContact
#### Query:

```
mutation unlockContact($command: InputLockUnlockOrganizationContactType!){
  unlockOrganizationContact(command: $command){
  }
}
```
#### Variables:
```
{
  "command": {
    "userId":"5f807280-bb1a-42b2-9a96-ed107269ea06"
  }
}
```

### CreateUser
Not supported. The mutation is deprecated and returns the `NOT_SUPPORTED` error. Customers register with `requestRegistration` or `registerByInvitation`; administration uses the platform REST API `POST /api/platform/security/users/create`.

#### Query:

```
mutation($command: InputCreateUserType!) {
  createUser(command: $command) {
    succeeded
  }
}
```

#### Variables:

```
{
  "command": {
    "email": "graphql@test.local",
    "userName": "graphqlTestUserName",
    "userType": "Customer"
  }
}
```

### UpdateUser
Not supported. The mutation is deprecated and returns the `NOT_SUPPORTED` error. Use the `updateContact` and `updatePersonalData` mutations for the current user, or the platform REST API `PUT /api/platform/security/users`.

#### Query:

```
mutation($command: InputUpdateUserType!) {
  updateUser(command: $command) {
    succeeded
    errors{
      code
      description
    }
  }
}
```

#### Variables:

```
{
  "command": {
    "id": "ae6f1cd7-957d-4b30-864c-8f40232a4df3",
    "userName": "graphqlTestUserName2",
    "userType": "Manager",
    "securityStamp": "",
    "email": "graphql2@test.local"
  }
}
```

> SecurityStamp is a random value that must change whenever user credentials, i.e. login or password, change.

### ChangeOrganizationContactRole
#### Query:
```
mutation changeOrganizationContactRole($command:  InputChangeOrganizationContactRoleType!){
  changeOrganizationContactRole(command:$command){
    succeeded
    errors
    {
      code
      description
    }
  }
}
```

#### Variables:
```
{
  "command":
  {
    "userId": "237a4784-d25f-419e-b4d7-cf151393d1cc",
    "roleIds": ["org-maintainer","purchasing-agent"]
	}
}
```

### DeleteUsers
Not supported. The mutation is deprecated and returns the `NOT_SUPPORTED` error. Use the platform REST API `DELETE /api/platform/security/users`.

#### Query:

```
mutation($command: InputDeleteUserType!) {
  deleteUsers(command: $command) {
    succeeded
    errors{
      code
      description
    }
  }
}
```

#### Variables:

```
{
  "command": {
    "userNames": ["graphqlTestUserName2"]
  }
}
```

### UpdateAddresses
#### Query:

```
mutation($command: InputUpdateContactAddressType!) {
  updateAddresses(command: $command) {
    addresses {
      addressType
    }
  }
}
```

#### Variables:

```
{
  "command": {
    "contactId": "820c58c5-b518-454b-aefd-2fc4616bd25e",
    "addresses": [
      {
        "countryCode": "testCountryCode",
        "countryName": "testCountryName",
        "line1": "testLine1",
        "postalCode": "testPostalCode",
        "city": "testCity",
        "addressType": 3
      }
    ]
  }
}
```

> Address type: **1** stands for Billing, **2**, for Shipping, and **3**, for BillingAndShipping

### CreateOrganization
Not supported. The mutation is deprecated and returns the `NOT_SUPPORTED` error. Companies register with `requestRegistration`; administration uses the platform REST API `POST /api/organizations`.

#### Query:

```
mutation($command: InputCreateOrganizationType!) {
  createOrganization(command: $command) {
    id
    name
    memberType
  }
}
```

#### Variables:

```
{
  "command": {
    "name": "testOrganizationName",
    "emails": ["testOrg.graphql.local"],
    "dynamicProperties": [
      {
          "name": "Sector,
          "value": "test value"
      }
    ]
  }
}
```

### UpdateOrganization
#### Query:

```
mutation($command: InputUpdateOrganizationType!) {
  updateOrganization(command: $command) {
    id
    name
    memberType
  }
}
```

#### Variables:

```
{
  "command": {
    "id": "5385b5b7-1772-4c08-8596-27503b8fdddd",
    "name": "EditedTestOrganization",
    "emails": ["test@graphql.local2"],
    "dynamicProperties": [
      {
          "name": "Sector,
          "value": "test value"
      }
    ]
  }
}
```

### UpdateRole
Not supported. The mutation is deprecated and returns the `NOT_SUPPORTED` error. Use the platform REST API `PUT /api/platform/security/roles`, which requires the `platform:security:roles:create` or `platform:security:roles:update` permission.

#### Query:

```
mutation($command: InputUpdateRoleType!) {
  updateRole(command: $command) {
    succeeded
    errors {
      code
      description
    }
  }
}
```

#### Variables:

```
{
  "command": {
    "id": "e75700bb597948cca7962e0bbcfdb97c",
    "name": "Use api",
    "permissions": [
      {
      	"name": "platform:setting:read"
      },
      {
        "name": "catalog:create"
      }
    ],
    "concurrencyStamp": ""
  }
}
```

> ConcurrencyStamp is a random value that must get changed whenever a role is assigned to the store.

### RequestRegistration
#### Query:

```
mutation requestRegistration (command: InputRequestRegistrationType!) {
    registrationRequest(command: $command) {
        organization {
            id
            name
            status
            createdBy
            ownerId
        }
        contact {
            id
            name
            status
            createdBy
        }
        account {
            id
            username
            email
            status
        }
        result {
            succeede
            errors
        }
    }
}
    
```

#### Variables:

```
{
  "command": {
    "storeId": "store_id",
    "contact": {
      "firstName": "first_name",
      "lastName": "last_name",
      "phoneNumber": "phone_number"
    },
    "organization": {
      "name": "company_name"
      "description": "description"
      "address": {
        "city": "City"
        "countryCode":"USA"
        "countryName":"United States"
        "email":"e@mail.test"
        "firstName":"First_name"
        "lastName:"Last_name"
        "line1":"line1"
        "postalCode":"123654"
      }
    }
    "account": {
      "username": "user_name",
      "password": "password",
      "email": "e@mail.test" 
    }
  }
}
```

> The mutation registers a company when all argumets have been provided, and registers a customer only when the company value is null. If a company is created, the customer becomes its member and owner. In this case customer gets the **Organization maintainer** role whose name or ID must be provided in **appsettings.json**.
>
> The user that creates a company and/or customer is always displayed as *frontend*.
>
> The company status is determined by the *Company default status* store setting, while contact and account statuses come from the *Contact default status* setting. Both settings must be provided in advance.
>
> Example of the role name settings provided below.

```
{
...
    "FrontendSecurity": {
            "OrganizationMaintainerRole": "Organization maintainer"
        },
...
}
```

### SendVerifyEmail
Send email verification email. If userId is specified, the email property will be ignored. If a user is authorized then userId and email will be taken from the current profile.

#### Query:
```
mutation($command: InputSendVerifyEmailType!) {
  sendVerifyEmail(command: $command) 
}
```
#### Variables:
```
{
  "command": {
     "storeId": "B2B-store", 
     "languageCode": "EN-US",
     "userId": "4162ff51-c880-4e42-bc4b-4bfd120a0bdf"
  }
}
```
