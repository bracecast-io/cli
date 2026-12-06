#brc.label-cell(theme: theme)[
// The name shrinks to fit one line, so a long name never pushes the address off the label.
#text(weight: "bold", brc.fit(brc.default(brc.field(data, "fullname"), "")))

#brc.address(data, name: none)

]
