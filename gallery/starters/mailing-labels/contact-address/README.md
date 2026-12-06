# Contact address labels

Mailing labels for the selected contacts, one per cell of an Avery 5160 sheet (US Letter, 3 × 10). Select contacts in a view, or pass a view or FetchXML to `brc_Render`, and print the PDF at 100% scale. `StartAt` skips labels already used on a partly used sheet.

**Fields:** `fullname` and the `address1_` postal address columns of the contact.

**Adapting it:** The template opens in the editor’s Visual mode; `body.typ` is generated from `layout.json`.
- **Other stocks:** pick another label stock on the template version, for example `avery-l7160` (A4, 3 × 7). The body draws one label and doesn't need to change.
- **Smaller text:** for small labels, add a code block first with `#set text(size: 8pt)`.
- **More address lines:** add `address1_line2` to the query; `brc.address` shows it when it has a value.
- **Long names:** they wrap. To shrink them to one line instead, put the name in a code block: `#strong(brc.fit(data.fullname))`.

The generated body wraps the label in `brc.label-cell(theme: theme)` so dates and numbers on the label follow the template's locale. Don't use `brc.document` in a label body: it would start a new page.
