#let __f(path) = { let l = brc.field(data, path + "_label"); let v = if l != none { l } else { brc.field(data, path) }; if type(v) in (str, int, float) { v } }
#let __v(r, path) = { let l = brc.field(r, path + "_label"); let v = if l != none { l } else { brc.field(r, path) }; if type(v) in (str, int, float, content) { v } }
#let __has(v) = v != none and v != "" and v != () and v != (:) and v != false and v != 0
#let __t(s, m) = m.at(theme.lang, default: s)
#show: brc.document.with(theme: theme, footer: brc.footer(left: text(size: theme.size * 0.8, fill: theme.muted)[#{brc.text-of(__f("name"))};]))
#brc.header(title: [#__t([Account summary], ("fr": [Sommaire du compte]));], logo: { let p = brc.asset-path(brc.field(data, "logo")); if p != none { image(p) } }, meta: ((__t("Account", ("fr": "Compte")), __f("accountnumber")), (__t("Customer since", ("fr": "Client depuis")), brc.date(brc.field(data, "createdon")))))

== #{brc.text-of(__f("name"))};

#brc.parties((__t("Address", ("fr": "Adresse")), brc.address(data, name: none)), (__t("Primary contact", ("fr": "Contact principal")), brc.address(brc.field(data, "primaryContact"))), (__t("Account owner", ("fr": "Responsable")), brc.address(brc.field(data, "owner"))))

#if __has(brc.field(data, "primaryContact")) [
#brc.kv(((__t("Job title", ("fr": "Fonction")), __f("primaryContact.jobtitle")), (__t("Email", ("fr": "Courriel")), __f("primaryContact.emailaddress1")), (__t("Phone", ("fr": "Téléphone")), __f("primaryContact.telephone1"))), columns: 2)

]

#brc.section(title: [#__t([Profile], ("fr": [Profil]));])[
#brc.kv(((__t("Industry", ("fr": "Secteur")), __f("industrycode")), (__t("Category", ("fr": "Catégorie")), __f("accountcategorycode")), (__t("Employees", ("fr": "Employés")), __f("numberofemployees")), (__t("Credit limit", ("fr": "Limite de crédit")), __f("creditlimit")), (__t("Credit hold", ("fr": "Crédit suspendu")), __f("creditonhold")), (__t("Annual revenue", ("fr": "Chiffre d’affaires")), __f("revenue"))), columns: 2)

]

#brc.section(title: [Contacts])[
#{ let rows = brc.default(brc.field(data, "contacts"), ()); if rows.len() == 0 { text(__t("None", ("fr": "Aucune"))) } else { table(..brc.table-style(theme), columns: (1fr, auto, auto, auto, auto), align: (left + horizon, left + horizon, left + horizon, left + horizon, left + horizon),
  table.header([#strong[#__t([Name], ("fr": [Nom]))];], [#strong[#__t([Job title], ("fr": [Fonction]))];], [#strong[#__t([Email], ("fr": [Courriel]))];], [#strong[#__t([Birthday], ("fr": [Anniversaire]))];], [#strong[#__t([Preferred contact], ("fr": [Mode préféré]))];]),
  ..rows.map(item => ([#{brc.text-of(__v(item, "fullname"))};], [#{brc.text-of(__v(item, "jobtitle"))};], [#{brc.text-of(__v(item, "emailaddress1"))};], [#{brc.text-of(__v(item, "birthdate"))};], [#{brc.text-of(__v(item, "preferredcontactmethodcode"))};])).flatten(),
) } }

]

#brc.section(title: [#__t([Open tasks], ("fr": [Tâches ouvertes]));])[
#{ let rows = brc.default(brc.field(data, "openTasks"), ()); if rows.len() == 0 { text(__t("None", ("fr": "Aucune"))) } else { table(..brc.table-style(theme), columns: (1fr, auto, auto, auto), align: (left + horizon, left + horizon, left + horizon, left + horizon),
  table.header([#strong[#__t([Subject], ("fr": [Objet]))];], [#strong[#__t([Due], ("fr": [Échéance]))];], [#strong[#__t([Priority], ("fr": [Priorité]))];], [#strong[#__t([Account owner], ("fr": [Responsable]))];]),
  ..rows.map(item => ([#{brc.text-of(__v(item, "subject"))};], [#{brc.text-of(__v(item, "scheduledend"))};], [#{brc.text-of(__v(item, "prioritycode"))};], [#{brc.text-of(__v(item, "owner"))};])).flatten(),
) } }

]

#brc.notes(__f("description"), title: [Notes])
