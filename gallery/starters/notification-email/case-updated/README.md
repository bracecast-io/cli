# Case status update

An email that tells a customer where their support case stands: a greeting with the case title, then its status
reason, priority, last update date and who has it. The subject is “Update on case CAS-01042-Z8M3”, and the preview
text gives the status. Text is in English, with French for recipients whose locale is French.

**Data:** the case (number, title, description, priority, status reason, created on, modified on), its customer
(account or contact name) and its owner (user or team name). The same query as the other Case email starters.

**Send it:** in a flow triggered when a case’s status reason changes, call `brc_CreateEmail` with this template’s key
and the case, then send the draft. Filter the trigger to the status reasons your customers should hear about.

**Adapt it:** edit it in Visual mode. Add a sentence per status reason with a Liquid block (`{% case data.statuscode %}`), or a Button linking to your
customer portal. Customer-facing notes aren’t included: case notes are usually internal, so add them only from a
list you filter to what customers may see. Set the locale source to the customer’s language to send each customer
their own language.
