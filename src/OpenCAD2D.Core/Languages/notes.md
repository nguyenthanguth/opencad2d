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
