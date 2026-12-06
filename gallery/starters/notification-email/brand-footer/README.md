# Brand footer

A snippet for the foot of your emails: your company name in bold and its address below, as small grey centred text.
The Brand layout places it in its footer; any email can place it with a Snippet block, or `{% render 'brand-footer' %}`
in Code mode.

**Data:** `company.name` and `company.address`, read from the email it’s in. It takes no values of its own.

**Adapt it:** edit it in Visual mode. Add your phone number, a link to your privacy policy, or replace the fields with
text when your emails don’t carry the company. Publishing a new version changes every email that uses it.
