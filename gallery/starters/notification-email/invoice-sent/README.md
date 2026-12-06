# Invoice sent

An email that tells a customer their invoice is ready: a greeting, the invoice lines with the total, and the due date
when there is one. The subject is “Invoice INV-1001”, and the preview text gives the total and the due date. Text is
in English, with French for recipients whose locale is French.

**Data:** the invoice (number, dates, totals), its customer (account or contact name) and its lines (description,
quantity, extended amount), the same as the Standard invoice starter. Line amounts already net their line discounts,
so the Discount row is only the invoice-level discount: `totallineitemamount` less `totalamountlessfreight`.

**Attach the PDF:** in the side pane, tick the invoice’s PDF template under Attach before Create email draft. In a
flow, call `brc_CreateEmail` with `AttachTemplateKeys` set to the PDF template’s key.

**Adapt it:** edit it in Visual mode. Change the greeting and footer, add a Button with a payment link, or add your
logo as a template image in a header. Set the locale source to the customer’s language to send each customer their
own language.
