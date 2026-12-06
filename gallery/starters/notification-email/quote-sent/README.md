# Quote sent

An email that sends a customer their quote: a heading with the quote number, a greeting, a summary band with the total
and the date the quote is valid until, the quote lines with the discount, freight and total, and an **Accept this
quote** button that writes to the quote’s owner. The subject is “Quote QUO-1001”, and the preview text gives the total.
Text is in English, with French for recipients whose locale is French.

**How it looks:** the email’s own CSS (Visual mode’s **CSS** in the email settings) colours the summary band, the
table’s header row and the Total row, through the blocks’ CSS classes (`summary`, `summary-label`, `summary-value`,
`lines`, `contact`). The renderer copies the rules onto each element, so mail apps that ignore style blocks still show
them. The summary’s two columns stack on a phone, and the table drops Qty and Unit price there.

**Data:** the quote (number, name, dates, totals), its customer (account or contact name), its owner (a user’s full
name and primary email) and its lines (product or description, quantity, unit price, extended amount): the Standard
quote starter’s query with the owner added. Line amounts already net their line discounts, so the Discount row is only
the quote-level discount: `totallineitemamount` less `totalamountlessfreight`. Line amounts include their tax, as
Dataverse gives them, so there is no separate Tax row.

**The button** is a `mailto:` link to the owner’s email with the quote number as the subject, built by a Liquid
expression (`data.quotenumber | url_encode | prepend: "?subject=" | prepend: data.owner.internalemailaddress | prepend:
"mailto:"`). The button and the line under it show only when the owner has an email address, so a quote owned by a
team leaves them out.

**Attach the PDF:** in the side pane, tick the quote’s PDF template (the Standard quote starter, for example) under
Attach before Create email draft. In a flow, call `brc_CreateEmail` with `AttachTemplateKeys` set to the PDF template’s
key.

**Adapt it:** edit it in Visual mode. Change the colours in the email settings and its CSS, point the button at your
acceptance page instead of an email, or add your logo as a template image in the header. Set the locale source to the
customer’s language to send each customer their own language.
