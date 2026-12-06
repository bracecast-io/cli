#let __f(path) = { let l = brc.field(data, path + "_label"); let v = if l != none { l } else { brc.field(data, path) }; if type(v) in (str, int, float) { v } }
#let __v(r, path) = { let l = brc.field(r, path + "_label"); let v = if l != none { l } else { brc.field(r, path) }; if type(v) in (str, int, float, content) { v } }
#let __t(s, m) = m.at(theme.lang, default: s)
#show: brc.document.with(theme: theme)
#brc.header(title: [#__t([Quote], ("fr": [Devis]));], meta: ((__t("Quote number", ("fr": "N° de devis")), __f("quotenumber")), ("Date", brc.date(brc.field(data, "createdon"))), (__t("Valid until", ("fr": "Valable jusqu’au")), __f("effectiveto"))))

#brc.parties((__t("Prepared for", ("fr": "Client")), brc.address(brc.field(data, "customer"))))

// Catalog products show their name; write-in lines their description. Amount is the line after
// every discount (manual and volume) and before tax: Dataverse's extendedamount less the line's tax,
// which the totals show separately. Discount is what the line's discounts took off its base amount.
// The lines replace data.lines, so the table below shows item, off and net like any other column.
#let money0(v) = brc.default(v, 0)
#let data = data + (lines: brc.default(brc.field(data, "lines"), ()).map(r => {
  let net = money0(r.extendedamount) - money0(r.tax)
  r + (
    item: brc.default(brc.field(r, "product.name"), r.productdescription),
    net: brc.money(net, currency: r.extendedamount_currency),
    off: brc.money(money0(r.baseamount) - net, currency: r.extendedamount_currency),
  )
}))

#{ let rows = brc.default(brc.field(data, "lines"), ()); table(..brc.table-style(theme), columns: (1fr, auto, auto, auto, auto), align: (left + horizon, right + horizon, right + horizon, right + horizon, right + horizon),
  table.header([#strong[#__t([Product], ("fr": [Produit]))];], [#strong[#__t([Qty], ("fr": [Qté]))];], [#strong[#__t([Unit price], ("fr": [Prix unitaire]))];], [#strong[#__t([Discount], ("fr": [Remise]))];], [#strong[#__t([Amount], ("fr": [Montant]))];]),
  ..rows.map(item => ([#{brc.text-of(__v(item, "item"))};], [#{brc.text-of(__v(item, "quantity"))};], [#{brc.text-of(__v(item, "priceperunit"))};], [#{brc.text-of(__v(item, "off"))};], [#{brc.text-of(__v(item, "net"))};])).flatten(),
) }

// The subtotal already nets line discounts, so Discounts is only the quote-level one: the subtotal less
// Dataverse's pre-freight amount. It and freight show only when they aren't zero.
#let off = brc.default(data.totallineitemamount, 0) - brc.default(data.totalamountlessfreight, brc.default(data.totallineitemamount, 0))
#let t = if theme.lang == "fr" {
  (discounts: "Remises", taxes: "Taxes", freight: "Transport")
} else {
  (discounts: "Discounts", taxes: "Taxes", freight: "Freight")
}
#v(8pt)
#brc.totals(
  (
    (auto, data.totallineitemamount_label),
    (t.discounts, if off != 0 { brc.money(off, currency: data.totalamount_currency) }),
    (t.taxes, data.totaltax_label),
    (t.freight, if data.freightamount != none and data.freightamount != 0 { data.freightamount_label }),
  ),
  total: (auto, data.totalamount_label),
)

#brc.notes(__f("description"), title: [#__t([Terms], ("fr": [Conditions]));])

#brc.signature(__f("customer.name"))
