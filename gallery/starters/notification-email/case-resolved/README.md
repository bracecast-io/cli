# Case resolved

An email that tells a customer their support case is resolved: a greeting with the case number and title, then how
it was resolved (the status reason), when it was opened and resolved, and who handled it, with an invitation to
reply if the problem comes back. The subject is “Case CAS-01042-Z8M3 resolved”, and the preview text is the case
title. Text is in English, with French for recipients whose locale is French.

**Data:** the case (number, title, description, priority, status reason, created on, modified on), its customer
(account or contact name) and its owner (user or team name). The same query as the other Case email starters.
“Resolved” shows the case’s Modified On, which is the resolution date when the email goes out as the case is
resolved.

**Send it:** in a flow triggered when a case is resolved (status Resolved), call `brc_CreateEmail` with this
template’s key and the case, then send the draft.

**Adapt it:** edit it in Visual mode. Add a Button linking to a satisfaction survey, or the resolution text from the
case’s Case Resolution as a list. Set the locale source to the customer’s language to send each customer their own
language.
