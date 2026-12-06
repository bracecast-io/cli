# Account card

A card shown beside an account: its name (linked to the record), account number, industry, primary contact, owner,
credit limit and credit hold, then its open tasks (when there are any) and its contacts, each linked to its record.

**Where it shows:** add the **Bracecast card** control to a section of the account form and set its template key to
`account-card`, or add the side-pane command from the template's Settings tab. Cards render one saved record, refresh
on demand and count as one tenth of a render.

**Fields:** `name`, `accountnumber`, `industrycode`, `primarycontactid` (full name), `ownerid` (name), `creditlimit`,
`creditonhold`; the open tasks' subject and due date; the contacts' full name and job title. The query is the account
summary statement's, so the same sample data drives both.

**Adapting it:** it is a Visual-mode layout, edited like an email in the template editor. Keep it narrow: a side pane
is about 400 px wide. Links open in a new tab; scripts never run in a card.
