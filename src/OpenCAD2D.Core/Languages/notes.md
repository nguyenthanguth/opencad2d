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
| `cmd.properties.*`, `prop.*` | rows, groups, values and kinds of the Properties palette, as AutoCAD's palette says them; also the choices of its lists | a narrow column: a label is about 130 px, a value too |
| `cmd.properties.yes`, `.no`, `.none` | values of a row of Properties | short |
| `cmd.properties.on`, `.off`, `.left`, `.right`, `.top`, `.bottom`, `.center`, `.middle`, `.fit`, `.normal`, `.mark`, `.line`, `.block`, `.text` | values of a row, each named by its row: `.fit` is the justification that fits text between two points, `.mark` a centre mark, `.block` the content of a multileader | short |
| `prop.properties.varies` | `*VARIES*`, what a row says where the objects chosen differ; AutoCAD keeps the asterisks | short |
| `ui.dim-style-edit.dim-line-1`, `.dim-line-2`, `.ext-line-1`, `.ext-line-2` | words after a box to tick, under the caption "Suppress" | 100 px |
| `ui.dim-style-edit.scientific-2` and its kin, `ui.mleader-style.*` in small letters | the same words as the list, inside a sentence | |
| `ui.dim-style-edit.describe-*`, `ui.mleader-style.describe-*`, `ui.dim-style-manager.describe-*` | the sentence under a preview; `·` parts it | two lines |
| `ui.quick-select.matches`, `.objects`, `ui.layer-manager.layers`, `.overrides` | counted words put into `ui.quick-select.summary` and `ui.layer-manager.viewport-summary` | |
| `ui.layer-filter-edit.*`, `ui.layer-states.on-off`, `.frozen-thawed`, `.locked-unlocked` | states of a layer: On, Off, Freeze, Thaw, Lock, Unlock as the verbs and the states AutoCAD's Layer manager names | a column of a table, short |
| `ui.gdt-material.material-condition` | title of a window 226 px wide | 18 characters |
| `ui.layer-filter-properties.*`, `ui.edit-layer-state.*`, `ui.layer-translator.*`, `ui.layer-manager.*` column headings | headings of narrow columns, which do not widen | as short as AutoCAD's: Frz, Lock |
| `ui.rename.*`, `ui.mline-style.*`, `ui.mline-style-edit.*` | refusals and titles of Rename and Multiline Style; STANDARD and the names stay | |
| `ui.mline-style-edit.red` to `.white`, `.none`, `.select-color` | colours of a list, as AutoCAD names them | 140 px |
| `ui.lineweight-settings.title.lineweight`, `.current-lineweight` | the title where the window only picks a width; the line under the settings | |
| `ui.plot.*`, `ui.page-setup-*`, `ui.publish.*`, `cmd.plot.*`, `cmd.paper.*` | plotting: a page setup is a saved set of plot settings; the names of paper sizes, plotters, plot style tables and page setups stay as they are | narrow dialogs, short |
| `cmd.plot-style.*dash*`, `.sparse-dot`, `.use-object-linetype`, `cmd.plot-style.iso-*` | the line types of the Plot Style Table Editor, as AutoCAD lists them | one line of a list |
| `ui.viewport-configuration.*` | AutoCAD's standard viewport arrangements: how many windows, and where the big one is | a list 150 px wide |
| `ui.layout-wizard.summary-*`, `ui.layout-wizard.spacing*`, `ui.layout-wizard.viewports-*` | rows of the wizard's Finish page; `{0} {1} apart` is a distance and its unit | |
| `ui.sheet-set-manager.*`, `ui.sheet-set-properties.*`, `ui.sheet-set-sheet-properties.*`, `ui.sheet-set-subset-properties.*` | a sheet set: a list of drawing sheets kept in a .dst file; a subset is a folder of it; labels of property grids | a label column 170 px |
| `ui.sheet-set-new-sheet.*`, `ui.new-sheet-set.*` | `(first layout)`, `none` are values of the preview's lines | |
| `ui.etransmit.*`, `ui.transmittal.*` | eTransmit: a package (zip) of a drawing or a sheet set with the files it needs | |
| `ui.common.yes`, `.no`, `.none` | values of a list of a property grid or of the Finish page | short |
| `ui.view-manager.*` | rows of the View Manager's properties, as AutoCAD names them; `.off` is the state Off | a label column, short |
| `ui.view-utility.display`, `.current-viewport` | choices of "Apply to:" in Viewports | short |
| `ui.plot-dialog.what-the-view-shows`, `.every-object`, `.the-sheet`, `.two-points`, `.limmin-to-limmax` | the words beside a choice of what to plot | short |
| `ui.ucs-manager.once` | beside a tick box: the setting is applied this once, and no variable keeps it | short |
| `cmd.vector-out.size-width-height` | headings of a table of sizes; the spaces line the words up with the columns | |
| `ui.ucs-manager.details-button` | the button Details of the UCS dialog; `_` stands before the letter Alt reaches it by | 90 px |
| `ui.layout-wizard.step-*`, `.next`, `ui.new-sheet-set.page-*` | the steps of a wizard, listed at its left, and its button | short |
| `ui.page-setup-manager.size-*`, `ui.common.no-page-setup`, `ui.new-view.none-choice` | `<None>` keeps its angle brackets | short |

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
| `cmd.common.kind-dimension`, and `{0}` of "This {0} belongs to the model ..." and "This {0} cannot be ..." | the kind of the object picked, put into the sentence | phrase so that its gender and case do not matter, as "This object ({0}) ..." |
| `cmd.layer-options.layer-name-state-color-linetype-lineweight`, `cmd.*.name-description` | the heading over columns that are not translated; `{0}` is the indentation | each word starts where the English one starts, shortened if need be |
| `cmd.groups.defined-groups-selectable` | the heading of two columns of `-GROUP ?` | keep the spaces about as wide |
| `ui.hidden-messages.*` | the tree and the preview of Hidden Message Settings; `.hidden` and `.always` take the answer kept | `{0}` is another text of these |
| `ui.constraint-settings.coincident` to `.equal`, `.autoconstrain` | the kinds of geometric constraint as AutoCAD names them | |
| `ui.system-variables.type-*` | what a system variable holds: a column of the list, short | |
| `ui.drafting-settings.quadrant-*` | where a palette opens beside the cursor | 140 px |
| `ui.tool-palettes.heading` | the heading of the Tool Palettes window, in capitals as the other palettes | |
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

## The rest of the engine (C96)

A `cmd.` key of a file that is no command may be shown in a window, a tooltip or a list as well as in the command line.

| Key | What it is | Room |
|---|---|---|
| `ui.variable.*` | one line on a system variable, in the System Variables window; numbers and their meanings, names in capitals stay | two lines of a window |
| `ui.dcl.*` | the buttons OK, Cancel, Help and Info of an AutoLISP dialog; `&` marks the access key | 8 characters: a button does not widen |
| `cmd.grip-menu.*` | the choices of the menu at a grip, at the cursor | short |
| `cmd.grip-dimensions.*`, `cmd.table-drag.*`, `cmd.quick-measure.*`, `cmd.hyperlinks.ctrl-click-to-follow-link` | words beside the cursor while dragging, measuring or hovering | very short |
| `cmd.filter-line.*`, `cmd.quick-select.*`, `cmd.attribute-manager-requests.*`, `cmd.dws-check.*`, `cmd.mline-requests.*`, `cmd.field-request.*`, `cmd.gdt-glyphs.*` | names in the lists and columns of a window, as AutoCAD's window says them | a list or a column: short |
| `cmd.common.kind-*` | the kind of an object, put into "This {0} belongs to the model ...", "The {0} is on a locked layer." and their like; `kind-dbtext` is a single-line text | phrase the sentence so that gender and case do not matter |
| `cmd.dws-types.kind-*` | the kind of a named style or layer, as AutoCAD calls it, put before its name in CHECKSTANDARDS | one word; phrase the sentence so that gender does not matter |
| `cmd.block-authoring.word-*` | the first word of a row of a block parameter in Properties ("Distance name", "Dist minimum"); Dist, Horz and Vert are short for Distance, Horizontal and Vertical | short |
| `cmd.customizations.*` counted keys, `cmd.customizations.and` | what a CUI file loaded holds, listed: "2 menus, 3 commands and 1 toolbar are not shown." | |
| `cmd.constraint-store.a-*`, `cmd.constraint-store.an*` | what is put into "The constraints of this space hold {0}, which ..." | a noun phrase that reads after "hold" |
| `cmd.plugin.an-earlier-*`, `cmd.plugin.the-plugin` | who has the ribbon tab or snap already, put into "... {2} has a tab of that id." | a noun phrase |
| `cmd.text-style-editor.a-*`, `.another-style`, `.the-dimtxsty-header-variable` | what uses a text style, put into "... is in use by {1}" | a noun phrase |
| `cmd.pdf-images.*`, `cmd.pdf-interpreter.*` short ones | kinds of content, listed after "Not imported:" | |
| `cmd.pdf.underlay-list-heading`, `cmd.xrefs.image-list-heading`, `cmd.xrefs.xref-list-heading` | headings over columns that are not translated | each word starts where the English one starts |
| `cmd.mass-properties.*`, `cmd.inquiry.*`-like lines with runs of spaces | MASSPROP's table: keep the values in one column | 24 places for the label |
| `cmd.dws-check.mark`, `.line`, `.none`, `.below`, `.after` | the value in square brackets of a dimension style's row | one word |
| `cmd.properties.fit`, `cmd.properties-justify.fit`, `cmd.properties-method.fit` | the title of a group of a dimension's rows; a justification of a text; a method of drawing a spline | short |
| `cmd.properties.line`, `cmd.properties-choice.line` | the kind of an object; a choice of the centre mark of a dimension | one word |
| `cmd.properties.space` | the decimal separator that is a space, not paper or model space | short |
| `cmd.filter-line.*` names | padded to a column of 21 letters in the filter list | 20 letters or less |
