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

## The command line

Prompts end with their keywords, default and colon, which the code adds. Keywords in brackets, and keyword words given as a
value (`Yes`, `No`, `On`, `Off`, `Smooth`, `Diameter`, a justification, a snap's name such as `Endpoint`), stay English.
Two spaces after a full stop are AutoCAD's and may stay.

| Key | What it is | Room |
|---|---|---|
| `cmd.common.command` | the words before a command typed: `Command: LINE` | one short word and the colon |
| `cmd.common.cancel` | written after a prompt when Esc ends it | |
| `cmd.common.or` | the "or" of `Specify next point or [Close/Undo]:` | one word |
| `cmd.common.found`, `.total`, `.removed`, `.selected`, `.groups`, `.duplicate`, `.unable-to-remove`, `.filtered-out` | parts of the line after a selection, put together with commas: `2 found (1 duplicate), 5 total` | short |
| `cmd.common.locked`, `cmd.common.not-in-current-space` | how many of the objects picked were left out, and why | |
| `cmd.command-context.*` | an area or volume in imperial units: `144.00 square in. (1.0000 square ft.)` | |
| `cmd.typed-snap.and` | asked after INT over one object: the second object | one word |
| `cmd.draw-arc.hold-ctrl` | stands at the end of an arc prompt, where `{0}` is | short |
| `cmd.array.by-the-maxarray-setting`, `.this-would-create-approximately-objects`, `.exceeding-the-limit-of-objects-imposed`, `cmd.change-space.appearance`, `.objects-were-scaled-by-a-factor` | lines that carry one sentence on from one to the next | translate them together |
| `cmd.draw-circle.to`, `cmd.point-modifiers.of`, `cmd.typed-snap.and` | one word asking for the next point: "tangent to", "midpoint of", INT's "and" | one word |
| `cmd.inquiry.*` with `{0}` first | a line of LIST: `{0}` is the indentation (spaces) that sets the label at AutoCAD's column; keep it first | the numbers stand under one another where the labels are about as long |
| `cmd.inquiry.image-*` | label, colon and spaces up to the 25th place, then the value: keep the values in one column | 24 places for the label |
| `cmd.inquiry.mode` | AREA's mode before a prompt: `(ADD mode) Select objects` | |
| `cmd.grip-menu.header`, `.header-multiple` | the title of a grip action between stars, `{0}` its name (`cmd.grip-menu.add-vertex` and its like, or STRETCH) | one line |
| `cmd.layer-copy.objects-changed.one`, `.objects-changed-to-current.one` | "One object": a language whose "one" form also serves 21 writes `{0}` instead | |
| `cmd.edit.exploded*` | after EXPLODE with options; the form is "one object" or "several" | |
| `cmd.groups.defined-groups-selectable` | the heading of two columns of `-GROUP ?` | keep the spaces about as wide |
| `cmd.time.*`, `cmd.status.*` labels | a label before a value in a column: the code pads it to AutoCAD's column by the length of the text | 24 places for TIME, 21 or 22 for STATUS |
| `cmd.xlist.*` | a label of XLIST; tabs and the value follow it | short |
| `cmd.utilities.format-*`, `cmd.utilities.report-formats-examples`, `.systems-of-angle-measure-examples` | a row of UNITS' table of formats and an example of each | keep the examples in one column |
| `cmd.scale-list.scale-name-paper-units-drawing-units` | the headings of `-SCALELISTEDIT ?`, over columns of dashes | keep each heading over its column |
| `cmd.system-variables.read-only` | a row of `SETVAR ?`, `{0}` the name and the value | |
| `cmd.status.over` | after a corner of the drawing that lies outside the limits | short |
| `cmd.sketch.sketch-prompt` | SKETCH's prompt; `{0}` is its keywords, which have no brackets | |
| `cmd.recover.pass-1-objects-audited`, `.pass-2-objects-audited`, `.blocks-audited` | `{1}` is the number already padded with spaces; keep it against the next word | |
| `cmd.super-hatch.this-would-create-approximately-copies`, `.exceeding-the-limit-of-objects-imposed`, `.by-the-maxarray-setting` | lines that carry one sentence on from one to the next; `{1}` of the first is the number | translate them together |
| `cmd.ref-edit.added-to-working-set`, `.removed-from-working-set` | how many objects the command moved into or out of the set being edited | |
| `ui.purge.*-named` | a kind and a name, which stands as `{0}` in the reasons that follow (`{0} holds objects.`) | |
| `ui.purge.*`, `ui.rename.*` | the kinds listed in the Purge and Rename dialogs | short, one or two words |
| `ui.variable.*` | one line on what a system variable is for, in the System Variables window | 240 characters at most |
