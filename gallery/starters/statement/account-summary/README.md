# Account summary

A one- or two-page summary of an account for a meeting, a handover or a renewal review: profile,
address, primary contact, owner, contacts and open tasks. Bound to **account**, using standard columns
only, so it works in any Dataverse environment, with or without Dynamics 365 Sales.

## Fields it uses

| Part | Columns |
|---|---|
| Header | `name`, `accountnumber`, `createdon`; the account image (`entityimage`, thumbnail) as the logo when it has one |
| Address | `address1_line1`, `address1_city`, `address1_stateorprovince`, `address1_postalcode`, `address1_country` |
| Profile | `industrycode`, `accountcategorycode`, `numberofemployees`, `creditlimit`, `creditonhold`, `revenue` |
| Primary contact | `primarycontactid` → contact `fullname` (the query also reads `jobtitle`, `emailaddress1` and `telephone1`, for a fields block) |
| Owner | `ownerid` → user `fullname` or team `name` |
| Contacts | contacts whose `parentcustomerid` is the account (up to 500): `fullname`, `jobtitle`, `emailaddress1`, `birthdate`, `preferredcontactmethodcode` |
| Open tasks | tasks regarding the account with `statecode` Open (up to 50), sorted by due date: `subject`, `scheduledend`, `prioritycode`, owner |
| Notes | `description` |

Money, dates and numbers are formatted by the renderer for the template's locale and time zone; choice
and yes/no labels come from Dataverse in that language.

## Locale and time zone

The starter ships with `fixed:en-US` and `fixed:America/Toronto`. To format for each account's own
language, add a text column holding a language tag such as `fr-CA`, then set the locale source to
`field:<column>`; Bracecast reads that column automatically. Headings switch to French when the locale
is French; other languages show English headings with localised values.

## Adapting it

The template opens in the editor’s Visual mode; `body.typ` is generated from `layout.json`.

- Add or remove profile rows in the Profile fields block; add the column to `query.json` first.
- Change the list limits (`top`) in `query.json` to keep long accounts short.
- Add another list, such as appointments, by copying the `openTasks` list in `query.json` and the
  Open tasks section.
