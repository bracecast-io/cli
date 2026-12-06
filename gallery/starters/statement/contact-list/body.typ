#let __v(r, path) = { let l = brc.field(r, path + "_label"); let v = if l != none { l } else { brc.field(r, path) }; if type(v) in (str, int, float, content) { v } }
#let __t(s, m) = m.at(theme.lang, default: s)
#show: brc.document.with(theme: theme)
#brc.header(title: [#__t([Contact list], ("fr": [Liste de contacts]));])

// How many contacts the list holds: a layout can only show fields, so the count is code.
#brc.kv((("Contacts", brc.num(brc.default(brc.field(data, "records"), ()).len())),))

#{ let rows = brc.default(brc.field(data, "records"), ()); table(..brc.table-style(theme), columns: (1fr, auto, auto, auto, auto), align: (left + horizon, left + horizon, left + horizon, left + horizon, left + horizon),
  table.header([#strong[#__t([Name], ("fr": [Nom]))];], [#strong[#__t([Job title], ("fr": [Fonction]))];], [#strong[#__t([Email], ("fr": [Courriel]))];], [#strong[#__t([Phone], ("fr": [Téléphone]))];], [#strong[#__t([City], ("fr": [Ville]))];]),
  ..rows.map(item => ([#{brc.text-of(__v(item, "fullname"))};], [#{brc.text-of(__v(item, "jobtitle"))};], [#{brc.text-of(__v(item, "emailaddress1"))};], [#{brc.text-of(__v(item, "telephone1"))};], [#{brc.text-of(__v(item, "address1_city"))};])).flatten(),
) }
