# Standard quote

A quote for a customer: address, product lines with discounts, totals with tax, terms and a signature
line. Bound to **quote** (Dynamics 365 Sales), using standard columns only.

**Not yet run against a Sales-enabled environment.** The query and schema are generated from Sales
metadata as documented, and the layout is tested with `sample-data.json`. Check it in a Sales sandbox
before relying on it.

## Fields it uses

| Part | Columns |
|---|---|
| Header | `quotenumber`, `createdon`, `effectiveto` |
| Customer | `customerid` → account `name` or contact `fullname`, and their `address1_*` columns |
| Lines | quote products (`quotedetail`, up to 500, by `sequencenumber`): product `name` (catalog products) or `productdescription` (write-ins), `quantity`, `priceperunit`, `baseamount`, `manualdiscountamount`, `tax`, `extendedamount` |
| Totals | `totallineitemamount`, `totalamountlessfreight`, `totaltax`, `freightamount`, `totalamount` |
| Terms | `description` |

Amounts are formatted in each record's own currency for the template's locale. A line's Amount is `extendedamount` less its `tax`, so it nets manual and volume discounts; its Discount is `baseamount` less that amount. The subtotal (`totallineitemamount`) already nets those line discounts, so the Discounts total is only the quote-level discount: the subtotal less `totalamountlessfreight`. Check this against your Sales configuration before relying on it.

## Locale and time zone

Ships with `fixed:en-US` and `fixed:America/Toronto`. For per-customer formatting, add a language
column to the account and set the locale source to `field:customer.<column>` (add the column to the
customer lookups in `query.json`). Headings switch to French for French locales.

## Adapting it

The template opens in the editor’s Visual mode; `body.typ` is generated from `layout.json`. The line values (item, discount, amount) and the totals are code blocks, because they compute values Visual mode can't.

- Lines show the product's name, or the write-in description when there is no product.
- Remove the signature block to leave out the signature line.
