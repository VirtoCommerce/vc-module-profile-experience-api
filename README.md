# Virto Commerce Profile Experience API (xProfile) Module

The xProfile module provides high performance search queries for customer and organization data.

## Key features

Through xProfile, you can perform  Create, Read, Update, and Delete (CRUD) operations with **users**, **organizations**, and **contacts**.

## How It Works
Just like other xAPI modules, xProfile module resides on a website's or application's back end and is managed with queries. It enables efficiently creating, updating, and deleting various entity profiles. 

## Documentation

* [xProfile module documentation](https://docs.virtocommerce.org/platform/developer-guide/GraphQL-Storefront-API-Reference-xAPI/Profile/overview/)
* [View on GitHub](https://github.com/VirtoCommerce/vc-module-profile-experience-api)
* [Experience API Documentation](https://docs.virtocommerce.org/platform/developer-guide/GraphQL-Storefront-API-Reference-xAPI/)
* [Getting started](https://docs.virtocommerce.org/platform/developer-guide/GraphQL-Storefront-API-Reference-xAPI/getting-started/)
* [How to use GraphiQL](https://docs.virtocommerce.org/platform/developer-guide/GraphQL-Storefront-API-Reference-xAPI/graphiql/)
* [How to use Postman](https://docs.virtocommerce.org/platform/developer-guide/GraphQL-Storefront-API-Reference-xAPI/postman/)
* [How to extend](https://docs.virtocommerce.org/platform/developer-guide/GraphQL-Storefront-API-Reference-xAPI/x-api-extensions/)
* [Virto Commerce Frontend architecture](https://docs.virtocommerce.org/storefront/developer-guide/architecture/)

## Configuration

### Input Validation

The module includes server-side input validation to prevent stored XSS attacks. Validation is configurable via `appsettings.json` under `FrontendSecurity:InputValidation`:

```json
{
  "FrontendSecurity": {
    "InputValidation": {
      "NameValidationPattern": "^[\\p{L}\\p{M}\\s'\\-\\.]+$",
      "OrganizationNameValidationPattern": "^[\\p{L}\\p{M}\\p{N}\\s'\\-\\.&#/,()]+$",
      "EnableNoHtmlTagsValidation": true,
      "EnableScriptInjectionValidation": true,
      "MaxAddressesPerRequest": 100,
      "MaxAddressesPerMember": 1000
    }
  }
}
```

| Setting | Default | Description |
|---------|---------|-------------|
| `NameValidationPattern` | `^[\p{L}\p{M}\s'\-\.]+$` | Allow-list regex for person name fields (firstName, lastName, fullName). Permits Unicode letters, diacritics, spaces, apostrophes, hyphens, and dots. Set to empty string to disable. |
| `OrganizationNameValidationPattern` | `^[\p{L}\p{M}\p{N}\s'\-\.&#/,()]+$` | Allow-list regex for organization name fields. Additionally permits numbers, `&`, `#`, `/`, `,`, `(`, `)` for names like "3M", "AT&T", "H&M". Set to empty string to disable. |
| `EnableNoHtmlTagsValidation` | `true` | Rejects HTML tags (`<...>`) in free-text fields: username, phones, salutation, and the address name, address lines, city, region, country, postal code, zip and phone. When a name pattern is set to an empty string, the names it covers are checked for HTML tags instead. Set to `false` to disable. |
| `EnableScriptInjectionValidation` | `true` | Rejects script injection patterns (`<script>`, `javascript:`, `vbscript:`, `data:text/html`) in free-text fields (description). Set to `false` to disable. |
| `MaxAddressesPerRequest` | `100` | The most addresses one `updateMemberAddresses`, `updateContact`, `updateOrganization` or `requestRegistration` request can send. A larger request is rejected with the `TooManyAddresses` error code. Set to `0` to disable. |
| `MaxAddressesPerMember` | `1000` | The most addresses `updateMemberAddresses` can add up to in one contact's or organization's address book. An address book that is already larger is kept and its addresses can still be changed or deleted; new ones are rejected with the `TooManyAddresses` error code. Set to `0` to disable. |

> Validation runs on the saved member with the changes applied, so a contact or organization whose stored address already breaks a rule gets the validation error on its next update until that address is corrected.

> MaxLength constraints are always enforced regardless of configuration. Address limits: names 128, region and country names 128, postal code and zip 32, country code 64, region id, key and outer id 128.

#### Validation errors

`createContact`, `updateContact`, `updateMemberAddresses`, `createOrganization`, `updateOrganization` and `updatePersonalData` report rejected input as GraphQL errors, one per failed rule. The mutation returns `null`, and each error keeps the `VALIDATION` code and names the input field and the rule:

```json
{
  "errors": [
    {
      "message": "'Last Name' contains invalid characters.",
      "locations": [{ "line": 2, "column": 3 }],
      "path": ["updateContact"],
      "extensions": {
        "code": "VALIDATION",
        "codes": ["VALIDATION"],
        "field": "lastName",
        "errorCode": "InvalidCharacters"
      }
    }
  ],
  "data": { "updateContact": null }
}
```

* `field` is the path of the input field inside `command`, for example `lastName`, `phones[0]`, `addresses[1].firstName` or `personalData.firstName`. `updateContact` and `updateOrganization` validate the saved member with the changes applied, so their errors can also name a saved field the request didn't send, such as a phone.
* `errorCode` is the rule: `InvalidCharacters` (name patterns), `HtmlTagsNotAllowed`, `UnsafeContent`, `InvalidEmail` (email format), or a FluentValidation code such as `NotEmptyValidator` or `MaximumLengthValidator`.
* `message` is in English. A client that shows the error to users should translate it by `errorCode`.

## User accounts

`updatePersonalData` (the current user) and `updateUser` (the user's own account, or any account for an administrator) change the email with `UserManager.SetEmailAsync`: the new email is not confirmed, and the security stamp changes. A change of letter case only is saved as is and keeps the confirmation and the stamp. The Backoffice also resets the confirmation and ignores the letter case, but it keeps the old security stamp.

A new security stamp:

* ends the Backoffice sessions of the user at their next validation (`Authorization:SecurityStampValidationInterval`) and the sign-ins waiting for a second factor;
* invalidates the password reset and email confirmation links sent before the change;
* doesn't end storefront sessions: access tokens don't carry the stamp, and the refresh token grant doesn't check it, so a refresh token keeps the session going.

## Organization members

`organization { contacts }` lists the members of the organization and the people invited to it, so the organization can resend or revoke an invitation. In this list, `statusInOrganization`, `isLockedInOrganization` and `rolesInOrganization` are those in the listed organization.

A contact whose status in the organization (`statusInOrganization`) is invited, rejected or removed is listed with its invitation data only:

* `id`, `memberType`, `status`, `statusInOrganization`, `isLockedInOrganization` and `rolesInOrganization`;
* `emails`: the e-mail addresses of the contact's accounts, which the invitation was sent to.

Every other field of the contact, including names, phones, addresses, birth date and `securityAccounts`, is empty until the contact accepts the invitation: an empty string, list, `false` or `0` for non-null fields of those types, `null` otherwise. This also applies to fields that a derived `ContactType` adds. A locked member is still an active member: it is listed in full. The `searchPhrase` of this list finds such a contact only by what it shows: free text matches its e-mail addresses, and filter terms on its status, roles or e-mails still apply; a filter term on a hidden field does not find it.

The status comes from the same batch as `statusInOrganization`: the memberships of a page of contacts are read in one request.

## References

* [Deployment](https://docs.virtocommerce.org/platform/developer-guide/Tutorials-and-How-tos/Tutorials/deploy-module-from-source-code/)
* [Installation](https://docs.virtocommerce.org/platform/user-guide/modules-installation/)
* [Home](https://virtocommerce.com)
* [Community](https://www.virtocommerce.org)
* [Download latest release](https://github.com/VirtoCommerce/vc-module-profile-experience-api/releases/latest)

## License
Copyright (c) Virto Solutions LTD.  All rights reserved.

This software is licensed under the Virto Commerce Open Software License (the "License"); you
may not use this file except in compliance with the License. You may
obtain a copy of the License at http://virtocommerce.com/opensourcelicense.

Unless required by the applicable law or agreed to in written form, the software
distributed under the License is provided on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
implied.
