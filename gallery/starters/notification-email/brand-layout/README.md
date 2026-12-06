# Brand layout

A layout for your emails: your company name as a header in your brand colour, a line under it, each email’s own
content, and a footer that places the Brand footer snippet. Choose it as an email’s layout on the Body tab, and the
email keeps only its own content: the header and footer come from here, so changing them changes every email that
uses it.

**Data:** `company.name` from the email it lays out (the header is left out when it’s empty). The Brand footer
snippet reads `company.name` and `company.address`. Add a `company` lookup to an email’s query, or pass it in unbound
data, to fill them.

**Needs:** the Brand footer snippet (`brand-footer`). Install it first, then this layout.

**Adapt it:** edit it in Visual mode. Put your logo in the header as a template image, change the accent colour, or
write your company name as text if your emails don’t carry it. Keep the Email content block: it’s where each email’s
content goes, and a layout places it once.
