# Contact list

Every selected contact in one table, for call sheets and directories. It's a **record-set** template: the whole selection renders once, and the body reads the contacts as `data.records`, in the query's order (last name, then first name). The page count runs through the document.

**Fields:** `fullname`, `jobtitle`, `emailaddress1`, `telephone1` and `address1_city`, sorted by `lastname` and `firstname`.

**Adapting it:** The template opens in the editor’s Visual mode; `body.typ` is generated from `layout.json`.
- **Columns:** add a column to the query, then to the table.
- **Grouping:** group by a field with Typst's array functions, for example one `brc.section` per city.
- **Language:** headings switch to French when the template's locale is French; set the locale source on the version.

Record-set templates appear on grids only: there's no single record to save the list to, so they download or go by email.
