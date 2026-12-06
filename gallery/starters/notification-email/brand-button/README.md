# Brand button

A snippet for a call to action: a bold button in your brand colour. The email that places it gives the button’s text
and where it goes, so every email’s buttons look the same.

**Values:** `label` (required), the button’s text, such as “View your case”; `url`, a web address, which can come from
a field such as the record’s `url`. Place it with a Snippet block in Visual mode, or in Code mode:
`{% render 'brand-button', label: "View your case", url: data.url %}`.

**Adapt it:** edit it in Visual mode. Change its colour, alignment, or make it full width on phones. Publishing a new
version changes every email that uses it.
