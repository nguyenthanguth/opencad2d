# Notes for translators

`en.json` is the source. A key's area says where its text stands (`ui.workspace` the main window and the ribbon,
`ui.global-settings` Options, `ui.main` what the window writes and its menus, `.tip` a tooltip, `.title` a heading,
`.reader` what a screen reader says). The texts below do not say by themselves what they mean, or have little room.

Rules for all of them: command names, aliases, variables and keywords in capitals or brackets stay English; `{0}` and
`\n` stay; the filter of a file dialog keeps its `|*.ext` parts; `Language` in brackets stays behind `options.language`;
a space at the start or end of a text is kept.

| Key | What it is | Room |
|---|---|---|
| `options.language` | heading of the first group of Options, tab OpenCAD2D: the translated word, then ` (Language)` | one line |
| `ui.workspace.title.draw`, `.modify`, `.annotation`, `.layers`, `.block`, `.properties`, `.groups`, `.utilities`, `.clipboard`, `.view` | titles of the panels of the Home tab (nouns, but Draw, Modify and View read as verbs in AutoCAD) | a collapsed panel is about 60 px: one or two short words |
| `ui.main.output` | the tab Output: plotting and export | one short word |
| `ui.main.view`, `ui.workspace.view` | the tab View: what is seen, not the verb | one short word |
| `ui.main.manage`, `ui.main.insert`, `ui.main.annotate`, `ui.main.parametric` | tabs of the ribbon | one or two short words |
| `ui.workspace.fit` | verb or adjective: make fit (MTEXT, a text between two points) | short |
| `ui.global-settings.set-current` | button: make the chosen one the current one | short |
| `ui.main.open-3`, `ui.workspace.reader.open` | verb: open a file | short |
| `ui.global-settings.mode` | the label "Color theme" of Options, Display | |
| `ui.global-settings.none` | "no choice" in a list, and "no thousands separator" | short |
| `ui.global-settings.point`, `.comma`, `.separator-space` | the decimal or thousands separator: the mark, not a point of the drawing | 130 px |
| `ui.global-settings.drafting` and `ui.workspace.title.drafting` | AutoCAD's Drafting tab and panel: the aids of drawing | one short word |
| `ui.workspace.title.cleanup` | Purge and Audit: tidying the drawing | short |
| `ui.main.plot-2`, `ui.workspace.plot` | verb: send to a printer or a file | short |
| `ui.pdf-ribbon.*` | underlay: a PDF or image shown behind, not part of the drawing | short |
| `ui.status.tip.*` | name of a drafting aid; the variable and key follow in brackets | |
| `ui.snap.*`, `ui.global-settings.snap.*` | names of object snaps, as a draughtsman says them | menu, no limit |
| `ui.attribute-manager.red` and its kin, `ui.block.*`, `ui.tool-properties.*`, `ui.mline-dialogs.*` colours | colours by AutoCAD's names, in a list | short |
| `ui.block.left` to `.bottom-right` | justifications of a text, as AutoCAD's list | a list, short |
| `ui.block.scale`, `.uniform-scale` | kinds of scale of the Blocks palette: a box each, or one box | short |
| `ui.tool-properties.pattern`, `.solid`, `.gradient`, `.user-defined` | types of hatch | short |
| `ui.xref.millimeter` to `.mile`, `.unitless` | units in the singular, in a list | short |
| `ui.xref.current`, `.nested`, `.opened` | the type or state of a referenced drawing in a table | a column, short |
| `ui.package.state`, `ui.pdf.on`, `.off` | heading of a column, and its two values: on or off | short |
| `ui.app-load.kind-*`, `ui.app-load.loaded`, `.not-loaded`, `.left-out` | kind and state of a row of Load/Unload Applications | a column, short |
| `ui.app-load.all-2`, `.lisp`, `.python`, `.plugins`, `.c-source` | chips that filter the list, with their counts; Lisp, Python and C# stay | short |
| `ui.block-table.last-value` | a default that keeps the value a column had | short |
| `ui.data-extraction.greater-than` and its kin | conditions of a filter; the sign stays at the end | a list, short |
| `ui.system-variables.drawing`, `.app`, `.not-saved`, `.read-only`, `.all` | where a variable is kept: chips and a column | short |
| `ui.share-download.*` | AutoCAD has no such dialog: "Share" is the website's page of tools and stays | |
| `ui.*.reader.*` | said by screen readers, not seen | no limit |
| `ui.missing-shx.*` | SHX, FONTALT and TrueType stay | |
