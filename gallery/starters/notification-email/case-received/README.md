# Case received

An email that acknowledges a new support case: a greeting, the case’s title, priority, opening date and who has it,
then what the customer told you. The subject is “We’ve received your request: case CAS-01042-Z8M3”, and the preview
text is the case title. Text is in English, with French for recipients whose locale is French.

**Data:** the case (number, title, description, priority, status reason, created on, modified on), its customer
(account or contact name) and its owner (user or team name). The same query as the other Case email starters.

**Send it:** in a flow triggered when a case is created, call `brc_CreateEmail` with this template’s key and the
case, then send the draft. The case’s customer is the natural recipient; for an account, address the case’s
contact.

**Adapt it:** edit it in Visual mode. Change the greeting and footer, add your response-time promise, or add your
logo as a template image in a header. Set the locale source to the customer’s language to send each customer their
own language.
