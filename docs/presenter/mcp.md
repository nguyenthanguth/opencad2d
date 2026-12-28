# Letting an AI agent drive OpenCAD2D (MCP)

`OpenCAD2D.Mcp.exe` is an [MCP](https://modelcontextprotocol.io) server: a program an AI agent (Claude Desktop, Claude
Code, Cursor, or any client of the Model Context Protocol) starts and talks to over its standard input and output, to open
a drawing, read what is in it, draw and change things, look at the result as a picture and check it. It is installed beside
`OpenCAD2D.exe` (by default `%LocalAppData%\Programs\OpenCAD2D\OpenCAD2D.Mcp.exe`) and needs nothing else: no Python, no
.NET installed, no window, no network port. Windows, 64-bit, as the app.

The server is a console program of its own, `src/OpenCAD2D.Mcp`, on .NET 8. The packages of the MCP SDK it uses are not in
`OpenCAD2D.Core`, in its NuGet package or in the Python wheel. It draws a picture with the same renderer as the app's
canvas, and answers "where is it drawn" with the same spatial query as [`CadSpatial`](xref:OpenCAD2D.CadSpatial), so an agent
checks a drawing against what the app shows.

## Registering it

Give the client the path of the exe and, in the arguments, how it gets its drawing.

**Claude Desktop** — `claude_desktop_config.json` (Settings › Developer › Edit Config), then restart Claude Desktop:

```json
{
  "mcpServers": {
    "opencad2d": {
      "command": "C:\\Users\\you\\AppData\\Local\\Programs\\OpenCAD2D\\OpenCAD2D.Mcp.exe",
      "args": ["--file", "C:\\plans\\plate.dxf"]
    }
  }
}
```

**Claude Code** — one command, or a `.mcp.json` in the project folder:

```
claude mcp add opencad2d -- "C:\Users\you\AppData\Local\Programs\OpenCAD2D\OpenCAD2D.Mcp.exe" --file C:\plans\plate.dxf
```

```json
{
  "mcpServers": {
    "opencad2d": {
      "command": "C:\\Users\\you\\AppData\\Local\\Programs\\OpenCAD2D\\OpenCAD2D.Mcp.exe",
      "args": ["--attach", "--read-only"]
    }
  }
}
```

**Cursor** — `.cursor/mcp.json` in the project, or `~/.cursor/mcp.json`, with the same `mcpServers` block.

**Copy MCP Config** — in the app, the Manage tab, Applications panel, the **Copy MCP Config** button (or the command `MCPCONFIG`, which
needs no drawing open) puts on the clipboard the block an AI client needs to drive the running app: the full path of the
`OpenCAD2D.Mcp.exe` in the folder of the running `OpenCAD2D.exe`, with `"args": ["--attach"]`, in the `mcpServers` form above.
The command line then says `MCP config copied: paste it into your MCP client's settings (mcpServers).` Paste it into the
client's settings (Claude Desktop, Cursor, VS Code, Antigravity). Where `OpenCAD2D.Mcp.exe` is not beside the app, it says so and
copies nothing.

The five arguments:

| Argument | What it does |
|---|---|
| `--file <path>` | opens that DXF or DWG file in the server's own process; no app is needed |
| `--attach` | works on the drawing open in the running OpenCAD2D app instead, so what the agent draws appears in its window |
| `--pid <n>` | with `--attach`, the positive process id (`> 0`) of the app to work with (by default the one activated last) |
| `--read-only` | refuses every tool that writes ([Safety](#safety)) |
| `--allow-scripts` | allows `run_command`, which types free command, AutoLISP or script text ([Safety](#safety)) |

With neither `--file` nor `--attach` the server starts with no drawing open, and says so in `server_status` (`mode: "file"`,
`problem: "No drawing is open ... start the server with --attach"`). To work on the drawing that is open in the app, give
`--attach`, as in this `mcpServers` entry (the app must allow other programs to connect, [the setting](remote.md#the-setting)):

```json
{
  "mcpServers": {
    "opencad2d": {
      "command": "C:\\Users\\you\\AppData\\Local\\Programs\\OpenCAD2D\\OpenCAD2D.Mcp.exe",
      "args": ["--attach"]
    }
  }
}
```

A command line that is not understood stops the exe with a reason on standard error (exit code 2); a file that cannot be
opened stops it with exit code 1. `OpenCAD2D.Mcp.exe --help` lists the options and `--version` the version.

**The guide inside the server.** This page is built into `OpenCAD2D.Mcp.exe` when it is built, so an agent reads the guide of
the version installed, with no network. The tool `help` gives it a topic at a time: `help` with no topic lists the topics, one
for each `##` heading of this page in order (its id is the heading in lower case with the words joined by `-`, as the anchor
of the heading on the web page: `Registering it` is `registering-it`, `Plans: many steps in one call` is
`plans-many-steps-in-one-call`), with `overview` for the text before the first heading; `help(topic="safety")` gives that
section and no other. The same text is offered as MCP resources: `opencad2d://guide` for the whole guide and
`opencad2d://guide/<id>` for each topic, all `text/markdown`, listed by `resources/list` and read by `resources/read`. The
server's instructions end with a sentence that points at both. Beside the exe the setup also puts `OpenCAD2D.Mcp.Readme.md`, a page of
under 80 lines for people: what the server is, the five arguments, two `mcpServers` blocks and where this guide is.

## Two ways to get a drawing

| | `--file <path>` or none | `--attach` |
|---|---|---|
| What it works on | a DXF or DWG file, opened in the server's own process by the engine itself (the way the Python `open_file` does) | the drawing of a running OpenCAD2D, through its [Remote](remote.md) channel (the way a program outside the app does) |
| The app | not needed; nothing is shown | must be running with "Allow other programs to connect" on ([the setting](remote.md#the-setting)); the changes appear in its window |
| Undo | the file's own undo steps, one for each call | the app's: `undo` takes back the last step of the app's undo list, which may be what the user drew last. An app of this version is asked by its own operation (`undo`, `redo`, `undoGroup` of [Remote](remote.md#undo-redo-and-groups-without-typing)): nothing is typed, so the user's command line and history stay as they were; an app of an older version is typed `U` and `REDO` as before. A tool that groups several edits and fails after the first leaves no step in either mode: the file takes the edits back, and an app that announces `undoGroupCancel` cancels the group, so one `undo` takes back what was done before the call (an app of an older version keeps the half as one step) |
| `render_png` | draws the drawing as it is now, changes not saved included | draws the drawing as the app has it now, **unsaved changes included**: the app draws its own drawing from the display it has and sends the picture back (the request `renderPng` of [Remote](remote.md#pictures-plots-and-copies-the-app-makes)), so the drawing never crosses the pipe; the app's file is never written. An app of an older version is asked for a copy of its whole drawing (the request `database`) and the picture is drawn in the server's process, which fails on a drawing too large for the pipe, saying that the app is older than the server |
| The drawing's own file | written by `save` and nothing else; `save_as`, `plot_pdf`, `publish_pdf`, `export_svg`, `export_to_file` and `dump_drawing` write other files | the same; the app's own autosave still runs |

With neither, no drawing is open: the agent calls `open_drawing` with a path, or `new_drawing`. With `--attach` the drawing
is the one the user has active (or the one `open_drawing` or `new_drawing` opened in the app); `--pid <n>` picks one of
several running apps, otherwise the one activated last is used. The app is looked for when the first tool is called, so the
server may be started before the app is. A drawing chosen by `open_drawing` or `new_drawing` and then closed in the app is
not replaced without a word: the next tool call is refused, naming the drawing that was closed and the one shown, and does
nothing; the call after it works on the drawing shown. `server_status` says the same in its `problem` and leaves the
refusal for that call. When the app is closed and started again (a new process, a new pipe), the next tool
call finds that the process it worked with is gone and looks for the app once more. It does not go on with the new app
unannounced, as the drawing it chose is not there and the new app's active drawing is another one: that call is refused with
"OpenCAD2D was restarted ... open it again with open_drawing", and the next call works with the new app. An app that refuses a
request as busy (waiting for a pick) is still the same app: the drawing chosen is kept. A new process that took the old one's id is not taken for it: the check compares the time the process started with the time the app announced. A server started with `--pid` is for
that process alone and says so when it is gone.

## Safety

| Flag | Effect |
|---|---|
| `--read-only` | every tool that writes is refused with a message that names the flag: `add_layer`, the `add_*` tools, `move`, `rotate`, `scale`, `erase`, `set_properties`, `set_variable`, `reset`, `undo`, `redo`, `save`, `save_as`, `plot_pdf`, `publish_pdf`, `export_svg`, `export_to_file`, `edit_viewport`, `define_dynamic_block`, `edit_dynamic_block`, `open_block_editor`, `close_block_editor`, `edit_block`, `switch_drawing`, `close_drawing`, `save_block_as`, `set_dynamic_property`, `reset_block`, `purge`, `audit` with `fix`, `run_command` and every tool of the groups below that creates, modifies, or sets up layers and layouts; `run_plan` when a step of the plan writes; attached, also the three `zoom_*` tools, which move the view the user has on screen. Rendering, the reading, measuring and checking tools, the check of `audit`, `test_block`, `dump_drawing` and the debug tools, selecting and taking or releasing a snapshot still work. A plan of such tools works too: `audit` without `fix`, `release_snapshot`, `dump_drawing` and (on a file) the `zoom_*` tools pass the plan's check of a read-only server, while `audit` with `fix` (or with a `$step` expression for `fix`) marks that step as a writer and refuses the whole plan before any step runs (`run_plan is refused: this server was started with --read-only and the plan has steps that write (s2 audit). Nothing was run.`); attached, a `zoom_*` step passes the plan check and is refused in its own step with the same words, and nothing is typed. `snapshot` and `reset` are refused in any plan, read-only or not (see below). `open_drawing` and `new_drawing` still work on a drawing file (a read-only server starts with no drawing, and opening one changes nothing the user has open) and are **refused when attached**, where they would replace the drawing the user has on screen: open it in the app first (File, Open) and attach to it |
| `--allow-scripts` | allows `run_command`, which types free command, AutoLISP or script text on the command line. Without the flag it is refused, whatever the text is |

- A drawing the server has open for editing is held as the app and AutoCAD hold one, with `.dwl` and `.dwl2` beside it
  ([Drawings in use](app.md#drawings-in-use-and-read-only-drawings)), until `open_drawing` opens another one,
  `new_drawing` is called or the server ends; the user can read the file meanwhile but not save over it.
  A file that another program holds, or whose read-only attribute is set, is opened read-only: it can be read, edited
  and saved to another path, and `save` without a path is refused with `Drawing file is write protected.` and who holds
  it. `open_drawing` and `info` then say why in `drawingReadOnly`. A server started with `--read-only` holds nothing.
  Attached to an app, the app holds the drawings.
- Files are written by `save` (the drawing's own file, which is in the folder it was opened from, or the path the agent gives
  it), by `save_as`, `plot_pdf`, `publish_pdf`, `export_svg` and `export_to_file` (the path the agent gives; a file that
  is there is refused unless `overwrite` is true), and by `dump_drawing`, which writes only inside the debug folder.
  `save` with a path is guarded as the others are: only `.dxf`, `.dwg` and `.dwt` (a template, written as a DWG; `.dxf` is added where there is no extension; a
  `.pdf`, a `.txt` or any other is refused), and a file that is there (the plot of the sheet, another drawing) is refused
  unless `overwrite` is true. The drawing's own file needs no `overwrite`: that is what `save` is for.
- A path the agent gives is a full path (`C:\plans\A-101.dxf`). A relative one is refused, with a sentence that asks for a
  full path, as it would be read from the folder the client started the server in, which neither the agent nor the user chooses.
  (The exceptions are the debug tools. `dump_drawing` reads a relative path from the debug folder, so `sub\x.dxf` is
  written in its `sub` folder, and refuses a path that ends outside it, as `..\x.dxf`; `compare_drawings` takes a
  bare file name in the debug folder, with no folder in it, and refuses `..\x.dxf` and `sub\x.dxf` as it refuses
  any relative path.)
  `render_png` makes its picture wholly in memory (no temporary file is written). Every
  other tool, the measuring, scoring and export tools included, writes nothing. Two read files by the path the agent gives:
  `check_standard` (a standard given as the path of a `.json` file) and `compare_drawings` (a DXF or DWG file, or a
  `dump_drawing` file in the debug folder); neither changes them. A path that names the open drawing's own file by another
  name (a short 8.3 name, a hard link, a junction) is the drawing's own file all the same: the file tools tell it by the
  file's identity, and refuse it.
- No text of the agent's reaches a command line (without `--allow-scripts`): a word of a command may not start with `(`, `!` or `'`, which the command line would run as AutoLISP or as a
  transparent command, and blocks, multileaders and tables are made directly by the engine (`CadMake`) rather than by typing commands, so no AutoLISP runs without
  `--allow-scripts`. Attached, every writing, pick, snapshot, layout-switching, undo/redo, save and setting request (`save`, `save_as`, the current layer and dimension style, `set_variable`, and saving or deleting a named view; a zoom, a pan and restoring a view are transparent and are not refused) is refused while a command is running in the app, so that it never answers, ends or joins the
  user's command. The refusal is one
  sentence for all of them, naming the command and what was not done: `The app is busy with a command of the user: LINE. A command is
  running in the app: end it (answer it or press Esc) and try again. Nothing was undone.` (`Nothing was typed.`, `Nothing was typed or changed: the plan was not run.`, `Nothing was redone.`,
  `Nothing was changed.`, `No snapshot was taken.`, `Nothing was reset.`, `The layout was not switched.`, `Nothing was picked.`, `The drawing was not saved.`, `The current layer was not changed.`, `The variable NAME was not set.`). Where the command is a program's own run it reads `The app is busy with a command: NAME.`, and where a group of edits is open with no command current, `The app is busy: the drawing is in the middle of an edit group.`; the rest is the same. Nothing cancels the user's command, and their selection is left alone.
- In file mode, `open_drawing` and `new_drawing` refuse to replace a drawing that has changes not saved, unless the call says
  `discard: true` (attached to an app, `open_drawing` opens the file in the app — in a new tab, or the tab that already
  has it — and `new_drawing` opens a new tab, so nothing is thrown away and `discard` is not used).
- The server listens on no port. It speaks only on its standard input and output, and writes nothing else on standard output.
- A text or INSERT that names a text style, linetype or block the drawing has not is refused with the names it has; a layer
  the drawing has not is made with the default look, as DXF does it, so make it first with `add_layer` for a look of your own.

`--allow-scripts` hands the agent everything the command line can do, a file written anywhere the app can write included.
Give it only to an agent you would give the keyboard to.

## The tools

Units are **millimetres**, angles are **degrees**, counter-clockwise from the +x direction, a point is `[x, y]`, a handle
is the drawing's own (`2F`). A lineweight is in millimetres as AutoCAD shows it (`0.5`; the hundredths of a millimetre the first
versions took, `50`, are read too: no weight is both, so a number is read the one way it fits); an answer (`list_layers`, `get_entity`, the layer a tool gives back) gives it in hundredths of a millimetre only, `0.5` answered as `50` and a negative number a code (`-1` BYLAYER, `-2` BYBLOCK, `-3` default). Every call that draws or changes
the drawing is one undo step (a `run_plan` is one in all, `run_command` the steps of its commands). Every answer is small: a long
list comes in pages of 100 (50 for `export_json` and `export_graph`, `page_size` up to 500). A call with a missing, unknown or wrongly typed argument is refused before it
runs, with the name of the argument and what the tool takes (`add_line was not run: The argument end is required and is missing.`).
A `null` for an argument that has a default leaves it out, in a call and in a plan alike (`"scale": null`); for one that has none it is a wrong type, said in words. A negative lineweight is read only as one of the codes (`-1`, `-2`, `-3`); `-0.5` is refused, and `add_viewport` refuses a scale below `0.000000000000001` (`set_viewport_scale` and `edit_viewport` require only a finite scale above `0`).

**Which space a tool works in.** Every tool that takes a `layout` works in **model space where it is left out**,
whatever layout is shown — the `add_*` tools, the reading, measuring and placing tools, `render_png`, `export_svg`, `plot_pdf`
and (on a drawing file) the `zoom_*` tools — with four exceptions: `export_json`, `export_graph` and `export_to_file` cover
model space and every layout together; `select_similar` searches the layout of its target entity; `edit_viewport` accepts a
viewport on any layout (checking `layout` only when given); and attached to an app, the `zoom_*` tools zoom the layout the app
shows. The
tools that type a command on the objects (`mirror`, `fillet`, `chamfer`, `trim`, `extend`, `stretch`, the arrays,
`explode`, `join`, `break_at`, `lengthen`, `set_draw_order`) and `run_command` work in the layout **shown**, which
`set_current_layout` changes (in an app, what the user sees); `copy`, `move`, `rotate`, `scale`, `erase`, `set_properties`,
`match_properties` and the `edit_*`
tools act on handles wherever they are, and so does `offset` on an app of this version (on a file, and on an app of an older version, it types OFFSET and works in the layout shown).

**The objects the user has selected in the app.** A command typed on the app's command line that works on objects (MIRROR, ERASE,
EXPLODE, JOIN, STRETCH, -ARRAY, DRAWORDER, and TRIM and EXTEND in Standard mode) takes the objects the user has selected (PICKFIRST) as its
own before it asks for any, so a tool that types such a command and then answers "Select objects:" with handles would have been given the
user's selection instead of its handles (STRETCH would move it whole and never ask its window). Attached to an app that announces the feature
`ignoreSelection` (this version's), every command a tool types starts with no selection implied: it asks for what the tool gives it, and the
user's selection, and the grips on it, are left as they were. Attached to an older app the tool cannot ask that, so for a command that takes
the selection it refuses while something is selected in the app (`Deselect the objects selected in the app (Esc), or update the app.
Nothing was typed.`) and types as before when nothing is; OFFSET, FILLET, CHAMFER, BREAK and LENGTHEN never took it and are typed whatever is
selected. Reading the selection is the one way an older app tells whether something is selected, and it sends the selected objects with the
blocks they insert, so on an older app and a large selection of block references the refusal check itself is slow; an app of this version is
not asked.

| Tool | What it does |
|---|---|
| `open_drawing(path, discard=, recover=)` | opens a DXF or DWG file as the drawing the tools work on; a damaged DWG is refused unless `recover` is true, and the recovered drawing has no file (`recovery` gives what was found and fixed, `save_as` saves it under another name); `notRead` lists what of the file could not be read, a sentence each, which saving over the file loses, and is left out where it was read whole; a recovery tells its progress, and a cancelled request stops it, the drawing open before left as it was (attached, an app of this version does the same) |
| `new_drawing(discard=)` | makes a blank drawing (AutoCAD 2013 format, layer 0 only), the app's new metric drawing: MEASUREMENT 1, the text, dimension, multileader and table styles of a new drawing |
| `list_drawings()` | the open drawings, each with `name`, `path`, `modified` and `current`, true for the one the other tools work on. Attached, the app's drawings in the order it lists them; a server that works on a file holds one at most |
| `switch_drawing(drawing)` | makes the open drawing of that name or full path the one the tools work on, and shows it in the app. A server that works on a file holds one drawing, so only that one can be named: `open_drawing` opens another |
| `close_drawing(save=, discard=)` | closes the drawing the tools work on. One with changes not saved is refused unless `save` is `true` (saved to its own file first; a drawing with no file needs `save` with a path instead) or `discard` is `true`, not both. A server that works on a file then has no drawing open; an attached one works on the drawing the app shows |
| `save(path=, overwrite=)` | saves to the drawing's file, or to the full path `path` (a name ending in `.dwg` is written as a DWG, `.dwt` as a DWG drawing template, `.dxf` or no extension as a DXF; any other extension is refused), which it is known by from then on. Where the drawing lacked what AutoCAD needs to open it, the file is written with it put in and the answer says so in `leftOut`; for a drawing of an attached app, the app says it at its command line instead. A file that is there is refused unless `overwrite` is `true`; the file replaced is kept as the `.bak` beside it, as AutoCAD keeps it, unless `run_command` has set ISAVEBAK to 0, which the server keeps for every drawing it works on. The only tool that writes the drawing's own file. Attached to an app while the Block Editor is open, `save` (with or without `path`) is refused with `Not allowed in the Block Editor.`, matching the app's own save paths, while `save_as` (a copy via `saveCopy`) still writes |
| `info(layout=)` | name, file, units, layouts, the box everything of the layout is drawn in, the entity count of each kind |
| `list_text_styles`, `list_dimension_styles` | the names the drawing has, with their key settings |
| `list_layers(page=, page_size=, filter=, sort=)`, `list_blocks(page=, page_size=, filter=, sort=)` | the layers, or the blocks an INSERT can place (no layouts, anonymous blocks, external references or `xref\|block` records, each with its number of entities), as a page: `{total, page, pageSize, pages, layers: [...]}` or `{..., blocks: [...]}`. `total` is the number of rows that match the `filter`, whatever the page. A page is 500 rows unless `page_size` (1 to 500) says fewer; `filter` is an AutoCAD wild-card pattern on the name, either case (`1F*` the blocks whose name begins 1F, `WALL-0?`, `A*,B*` either); `sort` is `name` (without regard to case, then by ordinal order) or, for blocks only, `entities` (the most entities first, equal counts by name). A drawing of 40 670 blocks is listed 50 at a time in a reply of about 4 KB, where the whole list was 3.5 MB |
| `query_entities(kinds=, layers=, box=, layout=, page=, page_size=)` | handle, kind, layer, key geometry and drawn box of each entity, in the order the drawing draws them. The `geometry` of an MTEXT gives its plain words in `text` (the formatting codes are gone, as `get_entity` gives them), and that of an ellipse, a spline, a multileader, a table, a point, an infinite line, a ray or a leader the values `get_entity` gives it (an ellipse's radii and angles, a table's rows, columns and cells, a spline's length ...), with a table cut at its first 24 cells (reading order, `cellCount` says how many it has) and a leader at its first 24 points (`pointCount`), as a polyline is cut at 24 vertices (`vertexCount`); `get_entity` gives up to 500. The same description is what `get_block` gives for the entities of a block and `id_point` for those at a point. A kind `get_entity` gives nothing for has an empty `geometry` |
| `bounds(handles=, layout=)` | the box each entity takes as it is drawn: the letters of a text and not its insertion point, a dimension's picture, a block however deep |
| `overlaps(kinds=, over=, of=, layout=, tolerance=)` | the words (TEXT, MTEXT, dimension text including arc-length and jogged radial dimensions, multileader text, and the attributes and text of block references, of the kind `INSERT`) that overlap a line, an arc, a polyline, a hatch edge, a filled area or another word, with the box of each meeting |
| `get_entity(handle)` | one entity in full: layer, colour, linetype, lineweight, its drawn box, the values of its kind (text and height, polyline vertices with bulges, a dimension's measurement and text, an INSERT's block and attributes, a hatch's pattern, an MTEXT's width and columns) and the Properties palette rows |
| `count_entities(group_by=, kinds=, layers=, colors=, linetypes=, box=, layout=)` | counts by `kind`, `layer`, `block` (the block references, by block name) or `color` (the colour each is drawn in); filters narrow what is counted |
| `aggregate(measure, group_by=, ...)` | the sum, smallest, largest and average of the `length` (mm) or `area` (mm²) of the entities in each group, and how many had no such measure; the filters of `count_entities` |
| `list_layouts`, `list_linetypes`, `list_multileader_styles`, `list_table_styles` | the layouts in tab order with the sheet's paper size and units and each viewport's place, view centre and scale (`1:10`); the linetypes with their dashes; the multileader and table styles with their key settings. Attached, all four (and `list_blocks`, which cuts the page itself from the summaries) ask the app for the summaries and settings alone, without copying the drawing (the requests `layoutDetails`, `linetypeDetails`, `blockSummaries` and `annotationStyles` of [Remote](remote.md#the-drawing-as-the-app-has-it)) |
| `get_variables(names=)`, `set_variable(name, value)` | system variables as `getvar` and `setvar` give and take them (an angle in degrees). `get_variables` reads any variable the engine knows, or the 38 documented ones where no names are given (each comes with a line on what it means, the same line the System Variables window of the app shows); `set_variable` sets only the settable documented ones the drawing keeps (units, scales, the current layer and text style, point look — `DIMSTYLE` is read-only here: `get_variables` lists which are settable), as one undo step |
| `get_texts(contains=, styles=, layers=, box=, layout=)`, `get_dimensions(types=, styles=, layers=, box=, layout=)` | the words of a layout (TEXT, MTEXT, multileader text and the values of block attributes) with place, height, rotation (normalised to `[0, 360)`), style and drawn box; `layers` keeps a word by its own layer, and an attribute on layer 0 is on the layer of its block reference, as its objects are drawn (a reference on `A-TTLB` whose attribute is on `Notes` is found by `Notes`, one whose attribute is on layer 0 by `A-TTLB`); the dimensions (including `ArcDimension` and `RadialDimensionLarge`) with type, style, measured value, the words drawn, the text typed over it and the defining points |
| `get_block(name, page=, page_size=)`, `get_attributes(handle)` | a block's definition (base point, attribute definitions, its entities, paged 500 at most to a page; its description and whether it is exploded and scaled uniformly only; of each attribute definition its prompt, default, modes and text properties; for a dynamic block also a `dynamic` section, below, whose polar stretch lists under `turnOnly` the entities it turns and does not stretch); the attributes of a block reference with the tags the block defines that it has no value for |
| `measure_distance(a, b)`, `measure_area(points= or handle=)`, `measure_length(handle)` | DIST (distance, angle in the XY plane, changes in x and y), AREA (area and perimeter of points or of a closed shape) and the length of a curve |
| `list_properties(handles)`, `id_point(point, aperture=)` | the lines AutoCAD's LIST writes; ID, with the entities that pass within the aperture of the point, the one on top first |
| `select(mode, points=, kinds=, layers=, colors=, linetypes=, layout=)`, `select_similar(handle, match=)` | handles by `window`, `crossing`, `fence`, `polygon`, `crossing_polygon`, `all` or `previous` (what is selected in the drawing now: the user's selection in the app; filtered to `layout` when given, or across any layout when omitted; `all` and `previous` refuse `points`), not held to the app's view and never changing the user's selection; the entities like one by kind, layer, colour, linetype, text style or block |
| `snapshot`, `reset(snapshot)`, `release_snapshot(snapshot)` | keeps the drawing as it stands under an id (`s1`), puts it back to that (the steps since are forgotten, not made one more undo step; a writer, refused when read-only) and lets go of it; the drawing's snapshots go when it is closed or replaced |
| `server_status`, `describe_kinds` | how the server stands (mode, flags in force, version, the drawing, the snapshots held; works with no drawing open) and the kinds of entity it reads and writes, with the fields and the tool that makes each |
| `help(topic=)` | the guide you are reading, from inside the server: with no `topic`, the list of topics (one line each, `id — heading`); with a topic id (`registering-it`, `safety`, `the-tools`), that section as Markdown. Needs no drawing, and a `--read-only` server runs it. An unknown topic is refused, with the ids |
| `render_png(box=, layout=, width=, height=, dpi=, background=, text=, plot_preview=, plot_style=)` | the layout, or a part of it, as a picture the agent sees (an MCP image). `background` is `white` (the default: colour 7 drawn black, as on paper) or `dark` (the app canvas's own black ground, colour 7 drawn white, as the canvas shows it), so that colours 2 (yellow) and 9 (light grey) read; `text` is `canvas` (the default, 5-pixel bar threshold), `full` (0, every text in its letters), or a non-negative finite number of pixels (below which text is drawn as small text and at or above which in full; see below); negative, NaN, infinite or other values are refused in words. `plot_preview` (`true`; `false` is the picture above, unchanged) draws what a plot draws: no layer whose plot is off (`Defpoints`, a layer with `plottable` false) and no viewport frame on one, though the viewport still shows its model space as a plot does, every colour through the plot style table of the page setup (or `plot_style`, as `plot_pdf` takes it: `monochrome.ctb`, `grayscale.ctb`, another table, `none`; refused without `plot_preview`), on white paper (refused with `background` `dark`). A layout whose viewport frames are on `Defpoints` is drawn with the frames by default and without them with `plot_preview`; `plot_style` `monochrome.ctb` has no coloured pixel. The size, the part and the lineweights are the canvas's either way |
| `measure_text(text, at, height, rotation=, text_style=, justify=)`, `measure_mtext(text, at, height, width=, rotation=, text_style=, justify=)` | the box a text would take and the frame of its words, found by the code that draws it in the drawing's own text style and fonts, **before it is added**: nothing is added, no undo step is made |
| `measure_dimension(kind, points, dim_style=, text=, angle=)`, `measure_leader(arrow, landing, text, style=, scale=)` | the same for a dimension (`linear`, `aligned`, `radial`, `diameter`, `angular`) and for the multileader MLEADER would make |
| `free_space(frame, kinds=, margin=, min_width=, min_height=, layout=, tolerance=)` | the empty rectangles of a frame, the largest first: no line or word of the `kinds` runs through them or comes within `margin`. Give the size of the thing to place as `min_width` and `min_height` to get only the places it could stand in. Paged |
| `fits(candidate, kinds=, margin=, layout=, tolerance=)` | whether one place is free, tested on the real lines, arcs, fills and word frames and not on their boxes. `candidate` is a box `[minX, minY, maxX, maxY]`, a frame `[x, y, width, height, rotation]` or the frame object `{x, y, width, height, rotation}` as the `measure_*` tools give it (`"$m.frames[0]"` in a plan). `free_space` takes a `frame` of the same forms (a turned one is read as the upright box round it) |
| `cad_standards(action=, files=, problem=, replacement=)` | the drawing's CAD standards files (`.dws`), as STANDARDS and CHECKSTANDARDS: `report` (changes nothing), `associate`, `fix`, `fix_all`, `ignore`, `unignore`; answers with the report afterwards |
| `check_standard(standard, model_scale=, tolerance=)` | scores the drawing against a company standard: a score from 0 to 1 for each rule, the total `score` and the violations (rule, handle, place, found, allowed), a page at a time. `standard` is a JSON object of the schema `docs/schemas/opencad2d-standard-v1.schema.json` or the path of a file of one |
| `export_json(layout=, page=, page_size=)`, `export_graph(layout=, tolerance=, part=, page=, page_size=)` | what [`to_json` and `to_graph`](../python.md#batch-and-ai-pipelines) write: a summary (the members that are not lists, how many rows each list has, how many entities or edges of each kind) and a page of the entities, or of the edges or nodes of the graph (`part`), 50 rows a page by default (up to 500) |
| `export_to_file(what, path, layout=, tolerance=, overwrite=)` | writes the whole JSON (`json`) or graph (`graph`) to the `.json` file `path` (`.json` is added where there is no extension, another extension is refused), for a program that reads the file and not the agent. A file that is there is refused unless `overwrite` is `true`, the folder is made where it is not there, and the drawing's own file is never written; refused by `--read-only` |
| `add_layer(name, color=, linetype=, lineweight=, on=, frozen=, locked=, plot=)` | a layer with the look given (a colour index, a linetype of the drawing, a lineweight in millimetres such as 0.25, `plot` false to keep it off the plot); refused for a name the drawing has (either case), a name AutoCAD refuses, or a look it does not take |
| `add_line`, `add_polyline`, `add_circle`, `add_arc` | geometry; `layer`, `color` (a colour index) and `linetype` for each. `add_polyline(points, closed=, bulges=, widths=)` takes the bulge of the side that starts at each corner (`bulges` `[1, 0, 0]`: the tangent of a quarter of the arc's angle, 0 straight, 1 a half circle, 0.4142 a quarter, positive counter-clockwise, as AutoCAD keeps it) and the width that side has at its start and its end (`widths` `[[2, 1], [1, 1], [0, 0]]`, in millimetres, 0 or more), one entry for each corner (the last counts only on a closed polyline): three corners `[0, 0]`, `[100, 0]`, `[100, 50]` with `bulges` `[1, 0, 0]` give a half circle from the first corner to the second, then a straight side. A list of another length, a width below 0 or a pair that is not `[start, end]` is refused and nothing is drawn |
| `add_text`, `add_mtext` | words, with a `text_style` of the drawing; `add_text` takes a `justify` (`left`, `center`, `right`, `middle` or a code `TL` ... `BR`) as `measure_text` does, so the box measured is the box of the text added; `add_mtext` takes a `rotation` in degrees counter-clockwise from the +x direction (whatever `ANGBASE` and `ANGDIR` say, as `add_text` does) and a `justify` of the attachment codes `TL` (the default) to `BR`, either case, as `measure_mtext` does, so the box measured is the box of the MTEXT added: a 5 mm MTEXT `TURNED` at `[100, 50]` with `rotation` 30 and `justify` `MC` is centred on that point and turned 30 degrees |
| `add_linear_dim`, `add_aligned_dim`, `add_radial_dim`, `add_diameter_dim`, `add_angular_dim` | dimensions made as DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER and DIMANGULAR make them, in a `dim_style` of the drawing (the current one by default); the picture is drawn by the engine |
| `add_hatch(boundary=, bulges=, circle_center=, circle_radius=, handles=, pattern=, scale=, angle=)`, `add_insert` | a hatch of closed outlines with a pattern of the built-in set: corners (`boundary`, with a `bulges` entry for each corner where a side is an arc), a circle, or objects already in the drawing by handle, several together (the first is the outer outline): a closed polyline, a circle or a whole ellipse is an outline by itself, and lines, arcs, open polylines and elliptic arcs that join end to end (within 0.001 mm, in any order and direction) into a closed loop are one outline together, as AutoCAD takes the objects selected for a boundary (four lines 100 by 60 give a hatch of area 6000; two lines and two half circles of radius 10 give a slot); an outline made of pieces takes its place in the list at its first handle, and a part of an ellipse is kept as the exact spline of it; or a block of the drawing placed (`add_insert`, by the same path as `insert_block_with_attributes` with no `values`: each attribute of the block is made with its default, as AutoCAD's `INSERT` does, so `get_attributes` and `set_attribute` work on it; `at` is `[x, y]` or `[x, y, z]` to keep the height of the insertion point; as `INSERT` makes an object, a `color`, `linetype`, linetype scale, lineweight or transparency left out is the drawing's current one (`CECOLOR`, `CELTYPE`, `CELTSCALE`, `CELWEIGHT`, `CETRANSPARENCY`), not `BYLAYER` unless that is what is current; unit conversion uses the block's and drawing's explicit `INSUNITS` only, `INSUNITSDEFSOURCE` and `INSUNITSDEFTARGET` not applied, as with AutoCAD's API; `scale_x`, `scale_y` and `scale_z` give an axis a scale of its own (here and in `insert_block_with_attributes`), and a negative one mirrors the block across that axis, so a door mirrored about its own y axis is `scale_x` `-1` with the rest left out, in one call; none may be 0; `scale` stands for x and y where they are left out, and z left out takes the size of x, as AutoCAD's `-INSERT` gives it (measured in accoreconsole: x -2, y 3 gives z 2), so `scale` 2 with `scale_x` `-1` is -1, 2, 1). An outline is taken where it is in the world: a polyline that faces down (normal -Z) is hatched where it is drawn, its arcs turning the right way. Objects at a height are flattened onto the drawing's plane as circles and polylines are (an ellipse at z 5 hatches as at z 0); a line whose ends differ in height, and any object in a plane that is not the plane of the drawing, are refused; a piece shorter than 0.001 mm (a line of no length, an arc that comes back to its start) is left out and a hatch of nothing else is refused. Also refused: pieces that do not close (the words name the handles and where the chain stops), a handle given twice, a handle of another layout than the hatch's, and two corners whose arcs go there and back (no area). Attached to an app that announces `hatchFromHandles`, handles given alone are made into the hatch by the app from those objects and nothing else of the drawing: the answers that cross the pipe are a few hundred bytes on a drawing of a million block entities, and the hatch is the one the server makes from a file by the same code; the handles of a hatch that also has corners or a circle are read as objects, and the app is asked which are in the layout a page of 500 at a time; against an app of an older version the layout is read as before, which can fail on a large drawing with the sentence that says to update the app |
| `move`, `rotate`, `scale`, `erase`, `set_properties` | change entities by handle (refused on a locked layer); `set_properties` sets `layer`, `color`, `linetype`, `linetype_scale`, `lineweight` (millimetres, as for a layer) and `transparency` (per cent) |
| `undo`, `redo` | take back the last step, or do again what was taken back (attached, all the steps of a `U 3` the user typed). Attached to an app of this version, nothing is typed on its command line (no `U  REMOTE` or `REDO  REMOTE` in the user's history), and `redo` with nothing taken back answers `redone: false` (`There was nothing to do again.`), as the app's own redo says it. `undo` stops at the start of a group `UNDO BEgin` left open, as U does. The Undo list of the app still names each step (`REMOTE` for a call of a tool, `GROUP ...` for a plan). Refused, naming the command, while the user has one running |
| `run_plan(steps, dry_run=, stop_on_error=)` | runs a list of calls of the tools above in one call, as one undo step, each step able to take a value from an earlier step's answer; see [Plans](#plans-many-steps-in-one-call) |
| `run_command(text)` | types on the command line, a line at a time, following AutoCAD 2021's typed-line rule on a drawing file and attached to an app alike: each word of a line is one answer, except that a String prompt for text (`TEXT`, `-TEXT`, `-MTEXT`, a description, an attribute value, `(getstring T)`), a String prompt for a name (`-LAYER`, `-RENAME`, `SETVAR CLAYER`, `-VIEW`, `LAYOUT`), or a block-name prompt (`-INSERT`, `-BLOCK`, `-BEDIT`, `MINSERT`, `LEADER` `Block`) takes the rest of the line whole — both on one line (`TEXT 0,0 2.5 0 Room 101`, `-INSERT My Block`) and on a line of its own (`TEXT 0,0 2.5 0`, a new line, `Room 101`); raw prompts that end at a space such as `(getstring)` without `T` split at spaces (while double-quoted tokens such as `"ab cd"`, `"My Layer"` or `"My Block"` keep their spaces with surrounding quotes stripped); an empty line is Enter; only with `--allow-scripts` |

A frame is `{x, y, width, height, rotation}`: the first corner of a word, its length along the baseline, its height across it,
and the angle the length runs at, **in degrees** here (the Python library gives radians). A `justify` of `measure_text` is
`left`, `center`, `right`, `middle` or a code `TL`, `TC`, `TR`, `ML`, `MC`, `MR`, `BL`, `BC`, `BR`; of `measure_mtext` a code alone.

### Create

| Tool | What it does |
|---|---|
| `add_rectangle(corner1, corner2, fillet=, chamfer=)` | one closed polyline, as RECTANG; `fillet` rounds the corners with arcs, `chamfer` cuts them |
| `add_polygon(center, radius, sides, inscribed=, rotation=)` | a regular polygon as one closed polyline, as POLYGON (inscribed: the radius is to the corners) |
| `add_ellipse(center, major_axis_end, ratio, start_angle=, end_angle=)` | an ellipse or an elliptical arc (`start_angle` and `end_angle` are geometric degrees from the major axis, matching AutoCAD 2021) |
| `add_spline(fit_points= or control_points=, degree=, closed=)` | a spline through fit points (closed as SPLINE Close makes it: one clamped cubic through the points and the first again), or shaped by a control polygon (open, or closed as AutoCAD's clamped periodic spline) |
| `add_point`, `add_donut(center, inner_diameter, outer_diameter)`, `add_xline(through, angle)`, `add_ray(start, angle)`, `add_leader(points)` | the objects of POINT, DONUT, XLINE, RAY and LEADER (no annotation) |
| `add_mleader(arrow, landing, text, style=, scale=)` | a multileader note, as MLEADER, made directly by the engine (`CadMake`, one undo step, nothing typed on the command line) in `style` (the current style where left out; `CMLEADERSTYLE`, `MLEADERSCALE` and the active layout keep their values, though an unset `CMLEADERSTYLE` can leave an empty variable dictionary in the drawing, as AutoCAD drawings carry); `scale` multiplies the style's text height and arrow (10 for a sheet plotted at 1:10), and where left out a given `style` gives its own scale |
| `add_table(at, columns, rows, cells=, column_width=, row_lines=, style=)` | a table, as TABLE, made directly by the engine (`CadMake`, one undo step, nothing typed on the command line, `CTABLESTYLE` and the active layout left as they were): a title row, a header row and `rows` data rows, each column `column_width` mm wide (63.5 where left out) and each row `row_lines` lines of its text high (1 where left out); `cells` are the words by row from the top left cell |
| `add_text_style(name, font=, width_factor=, height=)`, `add_dimension_style(name, text_style=, scale=, text_height=, arrow_size=, variables=)`, `load_linetype(name)`, `set_current_dimension_style(name)` | a text style, a dimension style (from ISO-25, any other variable by its library name such as `Dimdec`) and a linetype of the built-in set; `add_text_style` and `add_dimension_style` refuse a name the drawing already has, whereas `load_linetype` returns the existing linetype name when already loaded. `set_current_dimension_style(name)` makes a dimension style the current one, as Set Current in the Dimension Style Manager does (`DIMSTYLE`, which `set_variable` leaves read only, with the header's dimension variables the style's), so the `add_*_dim` tools draw in it when no `dim_style` is given; the name is read in either case and answered as the drawing has it, a style the drawing has not is refused, one undo step; an app of an older version refuses it in words, `The kind of style is mleader or table.` |
| `add_multileader_style(name, from=, text_style=, text_height=, arrow=, arrow_size=, landing_gap=, landing_length=, landing=, scale= or annotative=)`, `set_multileader_style(name, ...)`, `set_current_multileader_style(name)` | a multileader style, as the Multileader Style Manager's New and Modify make one (a copy of `from`, the current multileader style where left out, else the Standard of the drawing's units, with the settings given; a `from` the drawing lacks is refused, `Standard` excepted, which starts from the Standard of the drawing's units), the same settings changed in a style the drawing has (only those given; the notes drawn in it follow), and a style made the current one (CMLEADERSTYLE, with MLEADERSCALE the style's scale). Every length is in millimetres as drawn, so a note on a sheet plotted at 1:10 wants `scale=10` with `text_height=2.5` (25 in model space), or `annotative=true`, not both (`annotative=false` makes the style a fixed one again, at `scale` where given, else the scale it holds); `measure_leader` refuses an annotative style. `add_mleader(style=)` then draws in that style without changing `CMLEADERSTYLE` or `MLEADERSCALE` (a style the drawing lacks is refused, `The drawing has no multileader style "X".`, except `Standard`, which is made as MLEADER makes it) and `measure_leader(style=)` measures in it at its scale. Refused for a name the drawing has, a text style or an arrowhead it has not, blank style/arrowhead/`from` names, a `set_multileader_style` call with no settings, a height not above 0, and a style the drawing lacks. One undo step each |
| `add_table_style(name, from=, text_style=, title_height=, header_height=, data_height=, horizontal_margin=, vertical_margin=, description=)`, `set_table_style(name, ...)`, `set_current_table_style(name)` | a table style, as the Table Style dialog's New and Modify make one (a copy of `from`, AutoCAD's Standard settings in the drawing's units where left out; a `from` the drawing lacks is refused, `Standard` excepted), the same settings changed in a style the drawing has (the tables in it are drawn again), and a style made the current one (CTABLESTYLE). `text_style` is for the title, the header and the data; heights and margins are in millimetres as drawn (a table on a sheet at 1:10 wants 25 for words 2.5 on paper). `add_table(style=)` then draws in it. Same refusals and one undo step each |
| `get_dynamic_properties(handle)`, `set_dynamic_property(handles, name, value)`, `reset_block(handles)` | a dynamic block in use, as AutoCAD 2021's Properties palette and RESETBLOCK drive it. `get_dynamic_properties` lists the properties of an INSERT of a dynamic block as the palette's Custom group does: each with its `name` (`Width`, `Angle1`, `Visibility1`), `value` (a number in millimetres, in degrees for an angle, or the text of a visibility state, a lookup label or a flip state), `units` (`Distance`, `Angular`, `NoUnits`), `readOnly`, `allowed` (the texts a visibility state, a lookup label or a flip may take) and, for a number the block restricts, `valueSet` (a `values` list, or `minimum`, `maximum` and `increment`); `handle` is the INSERT's handle in the drawing, attached too, so `$p.handle` can name it in a later edit; `block` is the dynamic block's name, not the anonymous `*U` block its current values live in. `set_dynamic_property` types a value into one property on block references (a distance as a number, an angle in degrees, a state or label by name, a flip by its state's name or `0`/`1`) and the block is worked out again: a door whose Width takes 600 to 1 200 in steps of 100, given `1130`, becomes 1 100 wide (the value is taken to the set, as AutoCAD takes it) and its stretch moves the edges; a sign's visibility state hides the other states' geometry; a needle's `Angle1` of `90` turns its line from (50, 25)-(80, 25) to (50, 25)-(50, 55); a panel's lookup `Size` of `Large` sets its Width to 200 and Height to 80. `reset_block` puts every property back to the block's own values, keeping place, scale, rotation and the words of the attributes (an attribute whose definition has Lock position goes back to its place in the block). A handle the drawing has not, an object that is not an INSERT, an INSERT of a block that is not dynamic, a property no block reference has (`No dynamic block selected has the property NoSuch.`), a read-only property (of a column of a block properties table to match: `The property Width is read only, as AutoCAD keeps it: the block properties table holds it. Set Block Table1 to a row.`), a number the property cannot read (`The value of Width must be a number.`), a state the visibility parameter lacks (`The visibility parameter Visibility1 has no state named Nope.`) and a block reference on a locked layer are refused, and a refused call changes nothing. One undo step each; the two writers are refused by `--read-only`. `get_block` of a dynamic block adds a `dynamic` section: its `parameters` (`kind`, `name`, the property `labels`, `basePoint` and `endPoint`, `valueSets`, a visibility parameter's `visibilityStates`, a parameter's number of `grips` (2 for a linear one, 4 for an XY one; left out for a kind that has none), a visibility state's `indexes`, a lookup's `lookupColumns`, the labels of the properties its table reads (`Width`, `Height`; `Q X` and `Q Y` of a point parameter `Q`), those of them that are lookups in `lookedUpColumns`, and `lookupRows`, each a `label` and its `cells` in that order) and its `actions` (`kind`, `name`, the `parameter` it follows, how many `entities` it works on, their `indexes` among the block's entities and, of a stretch, its `frame`), in the order the block keeps them, with `cyclingOrder`, the names of the grips Ctrl goes through while INSERT drags the block, and `construction`, the indexes of its construction geometry, and `table`, its block properties table (BTABLE) as `define_dynamic_block` and `edit_dynamic_block` take it, numbers to 8 decimals; a block that is not dynamic has none. A lookup's `cells` are given as its rows take them (angles in degrees, a list as `1200, 1300`, a flip as `Flipped` or `Not flipped`, a number AutoCAD wrote `89.00000000000000` as `89`), with `reverseLookup: false` for a read-only lookup and `unmatched` where it is not `Custom`. Attached, reading and changing the INSERTs works as on a file, and so does the `dynamic` section of `get_block`, with its first page (the app sends a dynamic block whole once, not with every page); an app of an older version gives no `dynamic` section and refuses the two writers |
| `define_dynamic_block(block, parameters=, actions=, table=, replace=, constraints=, constraintParameters=, userParameters=)` | makes a block of the drawing dynamic from nothing, as AutoCAD 2021's Block Editor does by hand (BPARAMETER, BACTION, BVSTATE) but in one call: the plain block defined with `define_block` gets its parameters and the actions that follow them, every block reference of it already placed becomes dynamic (so does each one placed later), and `get_dynamic_properties` and `set_dynamic_property` then work on them. `parameters` is a list of objects `{kind, label, ...}` (`label` is the name of the property a block reference shows): `linear` (`from`, `to`, `valueSet`), `polar` (`from`, `to`, `angleLabel`, `valueSet`, `angleValueSet`), `xy` (`from`, `to`, `yLabel`, `valueSet`, `yValueSet`), `point` (`at`; its properties are the label with ` X` and ` Y` after it), `rotation` (`at`, `radius`, `angle`, `valueSet`), `flip` (`from`, `to`), `alignment` (`at`, `to`) and `basePoint` (`at`), which give no property, `visibility` (`at`, `states`: each `{name, entities}`) and `lookup` (`at`, `inputs`: the labels of the properties its table reads, `rows`: each `{label, values}`, a value for each input; its lookup action comes with it). `actions` is a list of objects `{kind, parameter, entities, ...}`, `parameter` being the label of the parameter the action follows: `move`, `scale`, `stretch` and `polarStretch` (with a `frame`: a rectangle `[x1, y1, x2, y2]` or a crossing polygon `[[x, y], ...]`), `array` (with `spacing`, and `rowSpacing` for an xy parameter), `rotate` and `flip`. A `move` and a `stretch` also take `parameterPoint`, the point of the parameter they follow (`end`, the default, or `start`; of an xy parameter also `xCorner`, x of the end point and y of the start point, and `yCorner`), `multiplier` and `angleOffset` (degrees). A labelled parameter also takes `description` (`yDescription` of an xy and `angleDescription` of a polar parameter), `showProperties` (`false` keeps the property out of Properties) and `labelAt` `[x, y]`, and a linear, polar, xy, point or rotation parameter `chainActions`; the `dynamic` section gives them back where they are not the default. Every parameter with grips takes `grips`, their number as BGRIPSET offers it (0, 1 or 2 of a linear or polar parameter, 0, 1, 2 or 4 of an xy one, 0 or 1 of the others). A `lookup` also takes `reverseLookup` (`false` makes its property read only) and `unmatched` (what it shows where no row fits, `Custom`), and a value of a row may be a list, `[1200, 1300]`, each of which the row holds for. An input may be a flip (its values `Flipped` or `Not flipped`, one for a row) or a visibility parameter (a state's name). `construction` (indexes as in the actions) makes entities construction geometry, as BCONSTRUCTION's Convert: the Block Editor draws them, no block reference does. `cycling` names, in order, the grips Ctrl goes through while INSERT drags the block, as BCYCLEORDER (a parameter's label, or `Width start`, `Width end`, `Box corner 1` where it has several grips); the others do not cycle, and left out, those of linear, polar, xy and point parameters do. The order attributes are asked in is `edit_block`'s `attribute_order`. A flip stands beside other parameters and actions: a flip action mirrors everything another action works on, or a part of it where the order of the two does not tell (a move or a stretch along the reflection line, a scale about a point on it), so a door whose Width stretches the frame and scales the leaf about the hinge takes a flip of the leaf alone about the wall line, and a door of a Width and two flips at a right angle is flipped either way and set to any width. Points are `[x, y]` in the block's own coordinates in millimetres, angles are in degrees, a value set is `{"values": [600, 700, 800]}` or `{"minimum": 600, "maximum": 1200, "increment": 100}`, and `entities` are indexes into the block's entities from 0 in the order `get_block` lists them (attribute definitions are not counted), or `"all"`. A door 900 by 50 whose Width takes 600 to 1 200 in steps of 100: `block` `DOOR`, `parameters` `[{"kind": "linear", "label": "Width", "from": [0, 0], "to": [900, 0], "valueSet": {"minimum": 600, "maximum": 1200, "increment": 100}}]`, `actions` `[{"kind": "stretch", "parameter": "Width", "entities": [0, 1, 2], "frame": [850, -10, 950, 60]}]`. The answer gives the `properties` the block references show, in order, and the block's `dynamic` section as `get_block` gives it, on a drawing in the app as on a file (an app of a version before this reads no definition, and `dynamic` is left out). The parameters are written in the order given, but for the lookups, which follow the actions. Refused, with nothing changed (also inside a plan): a block the drawing has not, a layout, an anonymous block, an external reference or a block of one, a drawing older than AutoCAD 2010 (R2010, `AC1024`), the Block Editor or REFEDIT open in the app, a block that is dynamic already (unless `replace` is true: its parameters and actions are then taken out and these put in their place, and the anonymous blocks of its block references are worked out again), a missing `kind` or `label`, a key an object does not take (keys are case-sensitive: a misspelt `valueSet` is refused, not dropped) or a member that is the wrong kind of value, a label used twice (a point parameter also gives its label with ` X` and ` Y`), an action that follows a parameter the spec has not or one it cannot follow (a `rotate` of a linear parameter), an entity index the block has not, a stretch frame of neither shape, a lookup that reads a property no parameter gives, or a lookup's, and what the library cannot write or work out as AutoCAD 2021 does, each as a sentence that names the parameter or action: a stretch frame that holds no point of an entity it stretches, a value set that leaves out the block's own value, a flip that mirrors a part of what another action or parameter works on where the order of the two tells (a move across the reflection line), two flips of one entity whose lines are neither the same nor at a right angle, an arc a stretch holds by one end and a flip mirrors, an attribute definition a flip would turn over or one a flip mirrors and another action works on, `chainActions` on a parameter a flip holds, a rotate or scale of an entity a stretch or a move holds. The Block Editor is not opened, so the tool works inside a plan; one undo step (`BEDIT`). Refused by `--read-only`; an app of an older version refuses it in words. `table` gives the block a properties table (BTABLE) in the form `get_block` gives it: `columns` (property names: `Width`, an attribute's tag), `rows` (a value for each, a number in the block's units, an angle in degrees, a text, or null for an empty cell; a row of empty cells alone is not left out but audited as the rest), and optionally `mustMatch`, `unmatched` (`{column: value}`; a second column of one name is `Width (2)`), `location` and `name`. A fault names the row and the column, as `Row 2, Width: a cell value is blank or invalid.` A block reference is set to a row by `set_dynamic_property` of `Block Table1`, the row's place from 0. `constraints`, `constraintParameters` and `userParameters` make a constrained block, and with any of them `parameters` may be left out. A reference names an entity by its index and a part of it: `{"entity": 0}` (a line, a circle), `{"entity": 0, "at": "start"}` (`end`, `centre`, `middle` of a line or an arc), `{"entity": 0, "vertex": 1}` or `{"entity": 0, "segment": 0}` of a polyline. A constraint is `{type, on}` (coincident, horizontal, vertical, parallel, perpendicular, collinear, equal, tangent, concentric, fix; horizontal and vertical of a line, a segment or two points). A constraint parameter is `{type, name, on, expression?, offset?, grips?, valueSet?, description?, showProperties?}`, its `type` horizontal, vertical, aligned (two points in `on`), angular (the vertex, from and to), radial or diameter (an arc or a circle); `expression` moves the block's geometry, in degrees for an angle; `offset` is 10 for an angle where left out. A user parameter is `{type, name, value, description?, showProperties?}` of type real, distance, area, volume, angle or string. Each is a property of the block references, set by its name with `set_dynamic_property`. A plate 100 by 50 whose width is `Width`: `constraints` `[{"type": "horizontal", "on": [{"entity": 0, "segment": 0}]}, ...]`, `constraintParameters` `[{"type": "horizontal", "name": "Width", "on": [{"entity": 0, "vertex": 0}, {"entity": 0, "vertex": 1}]}]`. `get_block` gives all three lists back as they are taken here, so that a block read, changed and handed back with `replace=true` is the same but for the change (a constraint parameter with its `value`, `basePoint` and `endPoint` beside; the Coincident constraints that join a polyline's sides are among the constraints, and are made by themselves). |
| `open_block_editor(block)`, `close_block_editor(save=)` | edits a block that is there, dynamic or not, without defining it again, as AutoCAD 2021's BEDIT and BCLOSE. Between the two, every tool that draws, reads or changes and is given no `layout` works in the block, in the block's own coordinates: `add_line` adds to it, `query_entities`, `get_block`, `bounds` and `render_png` show it, and `server_status` and `info` give its name as `blockEditor`. `close_block_editor` saves the block unless `save` is `false`: every block reference of it shows the block as saved, those of a dynamic block keeping their values, and the whole session is one undo step (`BEDIT`); with `save` `false` the drawing is as it was when the editor opened. Every answer given while a block is open has `blockEditor`, its name. An object of another space, a handle of model space say, is refused by every tool that changes or copies, in words that name the open block. While it is open `set_page_setup`, `save`, `save_as`, `plot_pdf`, `publish_pdf`, `edit_dynamic_block`, a `layout` to draw in, `set_current_layout`, the layout and viewport tools and a block reference of the block inside itself are refused, in words. A server of a drawing file that ends with the editor open leaves the file as it was last saved; an app keeps its editor open for the user. A plan run while a file's editor is open works in the block; neither tool is allowed inside a plan. Refused by `--read-only`. Attached to an app of an older version, both are refused |
| `edit_dynamic_block(block, changes)` | changes a block's parameters, actions and visibility states one at a time, without defining them all again; a plain block becomes dynamic. `changes` is a list of objects, each with its `op`, made in order as ONE undo step, all or none: one that is refused leaves the drawing as it was, and the message names it (`Change 2 (remove) is refused: ...`). Every block reference keeps the value of each property that is still there. `add` takes `parameter`, `action`, `constraint`, `constraintParameter` or `userParameter`, one object with the keys of `define_dynamic_block`. A constraint parameter is changed by its `name` (`expression`, `rename`, `description`, `grips`, `valueSet`, `showProperties`), a user parameter too (`value`, `rename`, `description`, `showProperties`); `remove` takes either's `name`, or `constraint`, the number from 0 of a geometric constraint in `get_block`'s list. `change` takes `name` (a parameter's label, or the name of a parameter or action) or `action` (its number from 0 in `get_block`'s list) and any of `label`, `description`, `valueSet` (`null` for any value; a set that leaves out the block's own value is refused), `yLabel`, `yDescription`, `yValueSet`, `angleLabel`, `angleDescription`, `angleValueSet`, `showProperties`, `chainActions`, `labelAt`, `rename`; of an action `entities`, `frame`, `multiplier`, `angleOffset`, `parameterPoint`, `spacing`, `rowSpacing` (an action given other entities or another frame keeps its place and everything it carries: the parameters and actions, the attribute definitions, its multipliers, offsets and base point; what cannot be changed so is refused in words). A label is not the name of a property the block already has. A parameter's points are not changed: remove it and add it again. `change` also takes `grips` (their number), `resetGrips` (`true` puts the grips back where they are made, as BGRIPSET's Reposition) and, of a lookup parameter, `inputs`, `rows`, `reverseLookup` and `unmatched`: `rows` replaces every row of the table and has one at least, `inputs` goes with `rows`, and an input may be a flip (its values `Flipped` or `Not flipped`, one for a row) or a visibility parameter (its values state names). What `get_block` gives as `lookupColumns` and as the cells of `lookupRows` is taken as it stands. A table with two lookup properties names the other one in `inputs` too, its text in each row. A table is refused where BLOOKUPTABLE's Audit finds a fault. `convert` and `revert` take `entities` and make them construction geometry and back; `cycleOrder` takes `grips`, names as in `cyclingOrder`, `[]` for none. `remove` takes `name` or `action`; a parameter's actions go with it, and with the last parameter gone the block references show the block itself again. `addState` takes `state`, `show` (`none`, the default, `all` or `same`) and `from`; `renameState` `state` and `to`; `deleteState` `state` (a block reference that showed a renamed or a deleted state shows the first state, as after AutoCAD's BEDIT); `moveState` `state` and `to`, its place from 0; `show` and `hide` take `entities` (indexes as in `get_block`, or `"all"`) and `state` (every state where left out). A door's Width given another list and a second state: `block` `DOOR`, `changes` `[{"op": "change", "name": "Width", "valueSet": {"values": [600, 900, 1200]}}, {"op": "addState", "state": "Ajar", "show": "all"}]`. The answer is as `define_dynamic_block`'s. Refused with the Block Editor open and by `--read-only`; an app of an older version refuses it in words. `add` and `change` with `table` put a block properties table in, in the form `get_block` gives it, and `remove {name: "Block Table1"}` takes it out; a row handed back keeps its values to the last digit, and the grip of a table is not moved. A name is taken as it is spelt, and where nothing is spelt so, for one that differs in case alone (`Width` and the tag `WIDTH` are two columns). |
| `edit_block(block, units=, description=, explodable=, scale_uniformly=, annotative=, base_point=, attributes=, attribute_order=, sync=)` | changes the block itself and its attribute definitions, as AutoCAD 2021's Properties of a block definition, BATTMAN and ATTSYNC, in ONE undo step; what is not given stays. `attributes` is a list of objects, each naming a definition by `tag` with what is new: `to` (another tag), `prompt`, `default`, `invisible`, `verify`, `preset`, `lockPosition`, `height`, `rotation` and `oblique` (degrees), `widthFactor` (0.01 to 100; `oblique` -85 to 85), `textStyle`, `justify` (the list of `add_text`), `layer`, `color`. `attribute_order` gives the tags first to last (as they are after the changes; those left out follow). `sync: true` brings every block reference in line, which also places its attributes anew; without it they keep the old ones, and a tag renamed without it in the same call does not keep its value at a later sync. `base_point` is set for a plain block only: its block references stay where they are and their drawing moves, as AutoCAD 2021's does for a new origin, their attribute values standing where they were until a `sync`; of a dynamic block it is refused, as its parameters and actions would not follow. A definition is added with `add_attribute_definition` in the Block Editor. All or nothing: one value that is refused leaves the drawing as it was. A door's number made the first attribute: `block` `DOOR`, `attribute_order` `["NUMBER"]`, `sync` `true`. The answer is `get_block`'s |
| `save_block_as(block, new_name, replace=)` | a copy of a block under another name, as AutoCAD 2021's BSAVEAS: a dynamic block is copied with its parameters and actions, and no block reference changes. A name the drawing has is refused unless `replace` is true (AutoCAD asks "Block X already exists, redefine it?"), the block references of that name then showing the new definition; `replace` is refused where either of the two blocks is dynamic |
| `test_block(block, values)` | tries a block at up to 12 sets of values and draws them side by side in one picture, as AutoCAD 2021's BTESTBLOCK: each set is an object of property names and values (`{"Width": 600}`, `{}` for the block as inserted). The block is placed at scale 1 whatever the drawing's units, annotation scale and current layout are. With the picture come, per set, the values the block took (a value set takes one of its own; a read-only lookup's label is among them), the `box` about the insertion point and the number of `entities` shown. The drawing and its undo list are not touched, so it works with `--read-only` |
| `add_attribute_definition(tag, at, height, justify=, rotation=, ...)`, `define_block(name, base_point, handles, source=)`, `insert_block_with_attributes(name, at, values=, scale=, rotation=, layer=, color=, layout=, scale_x=, scale_y=, scale_z=)`, `set_attribute(handle, tag, value)` | a block with attributes: define the ATTDEF and the shapes as a block (`source`: `keep`, `convert` to one insert, or `delete`; the new block takes the drawing's `INSUNITS`), insert it with `values` by tag (optionally with `scale`, `rotation`, `layer`, `color`, `layout`; placing onto a locked layer is allowed as in AutoCAD, `""` clears a non-preset attribute's default value, and `Preset` attributes keep their default even when given a value, matching AutoCAD `-INSERT` and Python `add_insert`, with `presetKeptDefault` in the result listing any preset tags that kept their default; unit conversion applies only when both the block and drawing carry explicit `INSUNITS` — `INSUNITSDEFSOURCE` and `INSUNITSDEFTARGET` are not applied, as with AutoCAD's API), change an attribute later. `add_attribute_definition` takes `justify` (the list of `add_text`) and `rotation` (degrees, counter-clockwise) as ATTDEF does: with `justify`, `at` is the point the words stand about, so `justify: "MC"` at the centre of a circle holds `1`, `10` and `A1'` all centred on it, whatever their length, and each insert keeps the justification of its attribute |

### Modify

Most of these (`mirror`, `array_*`, `explode`, `join`, `break_at`, `trim`, `extend`, `fillet`, `chamfer`, `stretch`,
`lengthen`, `set_draw_order`, and `offset` on a file or older app) type the command on the drawing's own command line with
checked numbers, handles and keywords, picking objects by handle in the current layout (`set_current_layout`). They answer
`created` (handles made), `erased`, `changed` (given objects whose box moved) and the last lines the command line wrote; all of
them except `set_draw_order` refuse when nothing changed, returning those lines. By contrast, `copy`, `offset` (attached to an
app of this version), `edit_text`, `edit_dimension` and `match_properties` act directly through the engine on handles in any
layout without typing on the command line: `copy` and direct `offset` return `{created, erased, changed, output}` with empty
`output`, while `edit_text`, `edit_dimension` and `match_properties` return `{changed, handles}`.

| Tool | What it does |
|---|---|
| `copy(handles, displacements)` | copies the objects once for each displacement `[dx, dy]` and gives the handles of the copies, those of the first displacement first, in the order of `handles`: three lines and two displacements give six handles. It is made by the drawing's own edit (the call [`Copy` of Remote](remote.md#edits-in-one-call)), not by typing COPY: **`COPYMODE` does not apply** (the copies are made at every displacement whatever it says), nothing is written on the command line, the objects the user has selected in the app stay selected, and the objects may be in any layout, a viewport included. One undo step |
| `mirror(handles, line_start, line_end, keep_source=)`, `offset(handle, side, distance=, erase_source=)` | MIRROR and OFFSET (by a distance, or through the point `side`). Attached to an app of this version `offset` is made by the app's own edit (the request `commit` with its `offset` operation, with `through` and `eraseSource`, as the call [`Offset` of Remote](remote.md#edits-in-one-call) sends it), not by typing OFFSET: nothing is written on the command line, the user's remembered OFFSET settings (the Erase option, the distance `OFFSETDIST`, the layer option) and selection are not touched, and the copies are on the layer of the curve. It gives the handles of the new curves in `created` and the source in `erased` where `erase_source` is set. On a file, and on an app of an older version, OFFSET is typed: it remembers its Erase option, which the tool types, and puts back the setting the user had, so that the user's next OFFSET offers what it did before (read from what OFFSET says on the command line, `Current settings: Erase source=...`; a call that fails part way may leave its own) |
| `array_rectangular(handles, rows, columns, row_distance, column_distance)`, `array_polar(handles, center, count, angle=, rotate_items=)` | -ARRAY Rectangular and Polar; the `angle` of a polar array is degrees counter-clockwise (negative clockwise) in every drawing, whatever `AUNITS`, `ANGBASE` and `ANGDIR` are set to |
| `explode(handles)`, `join(handles)`, `break_at(handle, point, second_point=)` | EXPLODE, JOIN and BREAK |
| `trim(pick_points, edges=)`, `extend(pick_points, boundaries=)` | TRIM and EXTEND: each pick point is on the object, with the cutting edges or boundaries given (every object where left out; every handle in `edges` or `boundaries` must exist in the current layout). They work in both modes of `TRIMEXTENDMODE`: in Quick mode (1, the default) the edges are chosen with the command's option, in Standard mode (0) the command asks for the edges first and the tool answers that prompt with the edges given, or with Enter, which takes every object, as AutoCAD 2021 does. The tool reads in full only the objects near the picks (within 3 mm of a pick point, the pick box of a file) and keeps the box of every other object, a cheap read; where the near ones do not change, an object whose box moved is what the command changed (an app picks farther at a low zoom, and takes the one drawn on top), and where no object is that near every object is read in full, as it always was. What it reports as `changed` compares every vertex, bulge and width of a polyline, so an edit of the 28th vertex that moves no corner of the box is a change |
| `fillet(first, radius, second=, first_point=, second_point=)`, `chamfer(first, second, distance1, distance2=, first_point=, second_point=)`, `stretch(window, displacement)`, `lengthen(handle, mode, value, end_point)` | FILLET (every corner of one polyline with no `second`, always trimming both without changing the session's trim mode or `FILLETRAD`), CHAMFER (always trimming both and restoring `CHAMFERA`, `CHAMFERB` and `CHAMMODE`), STRETCH with a crossing polygon of the window's corners (so objects outside the part the app shows are taken too; a window with no width or no height is typed as a crossing window, which takes only what the view shows), LENGTHEN by `delta`, `total` or `percent`; `fillet`, `chamfer` and `lengthen` refuse any given pick point whose nearest object is a different one (pick away from a crossing) and roll back cleanly on refusal |
| `set_draw_order(handles, where, reference=)` | DRAWORDER: `front`, `back`, `above` or `under` a reference |
| `edit_text(handle, contents=, height=, rotation=, style=, justify=)`, `edit_dimension(handle, text=, style=, overrides=)` | change a text, an MTEXT or a dimension as the Properties palette does (`overrides` by the palette's row names such as `Text height`); a new `style` gives a TEXT the style's width factor, obliquing angle, backwards, upside down and fixed height too (a `height` given in the same call wins), and `justify` of a TEXT keeps the words where they are, as JUSTIFYTEXT does; a `style` given to `edit_dimension`, the one the dimension has too, takes its overrides away, and `overrides` are set in the palette's order whatever order they are given in; `rotation` of a text is degrees counter-clockwise from east in every drawing, whatever `ANGBASE` and `ANGDIR` are set to, and `contents` keeps the spaces at its ends (`"  Note  "` is stored as typed, as AutoCAD's TEXT and MTEXT keep them; words of spaces alone are refused) |
| `edit_table(handle, cells)` | writes the words of a table's cells (a TABLE of `add_table`) from the top left cell, a row of texts at a time (`[["NEW TITLE"], ["", "AMOUNT"]]` sets the title and the second header cell; the first is the title row, the second the header row): an empty text leaves its cell as it is and cells not given are not touched, so no call clears a cell. Where no cell would show other words than it shows (the same text again) nothing is changed and the answer is `changed` 0. Refused for an object that is not a table (`The object 2F is not a table.`), a row that is null (`The argument cells[1] is null but the tool takes array.`, before anything runs), more rows or columns than the table has, a locked cell, a locked layer and `--read-only`. One undo step |
| `match_properties(source, targets, which=)` | the `layer`, `color`, `linetype`, `linetype_scale` and `lineweight` of one object set on others |

### Layers and layouts

| Tool | What it does |
|---|---|
| `set_current_layer(name)`, `set_layer(name, on=, frozen=, locked=, color=, linetype=, lineweight=, plot=)` | the current layer, and the look of a layer as the Layer manager sets it; `set_layer` answers the lineweight in hundredths of a millimetre (`0.5` as `50`) |
| `rename_layer(name, new_name)`, `delete_layer(name, move_to=)` | rename a layer (its objects follow; refused for layer `0` or an xref layer, allowed for `Defpoints` as in AutoCAD 2021); delete one, refused for `0`, `Defpoints`, the current layer or an xref layer, or while objects are on it unless `move_to` names the layer they go to |
| `create_layout(name, paper=, landscape=)`, `set_current_layout(name)` | a layout with a sheet of `ISO A0` to `ISO A4`, `ANSI A` to `ANSI E`, another name of the PDF plotter's list (such as `ISO full bleed A3`) or a size such as `420x297`, in millimetres, plotted at 1:1 (made by the engine, no command typed). A `paper` named is taken as it is; left out it is ISO A3, and in an imperial drawing (`MEASUREMENT` 0) ANSI A, 11 by 8.5 inches, 1 unit to 1 inch, for `layout_wizard` too; show a tab |
| `layout_wizard(name, paper=, landscape=, title_block=, xref=, viewports=, scale=, rows=, columns=, row_spacing=, column_spacing=)` | a layout as the app's Create Layout wizard makes it ([LAYOUTWIZARD](plot.md#layoutwizard)), shown: the sheet (in inches in an imperial drawing), a title block (by its full path) inserted or attached at the corner of the printable area, and `none`, `single`, `engineering` (top, isometric, front, right) or an `array` of viewports filling it, `scale` `fit` or as `1:50`. One undo step; refused by `--read-only` |
| `set_page_setup(layout, paper, landscape=)` | gives a layout (not `Model`) another sheet, `paper` as `create_layout` takes it, and turns it (`landscape` false for the sheet turned), as the Page Setup Manager does: the plot area is the layout, at 1:1 and not fitted; the viewports and what is drawn on the sheet stay where they are. A layout the drawing has not, `Model` and a paper it does not know are refused. One undo step; refused by `--read-only` |
| `rename_layout(name, new_name)`, `delete_layout(name)` | rename a layout, or delete it with what is drawn in it (one undo step each). Refused for `Model`, for a name the drawing has or AutoCAD refuses, and (delete) for the layout shown; the last sheet deleted is replaced by an empty layout on the next tab, named as AutoCAD names it (`Layout2` after `Layout1`), as AutoCAD leaves a drawing one |
| `add_viewport(layout, frame, scale, center=, freeze_layers=, layer=)`, `set_viewport_scale(handle, scale, center=)`, `lock_viewport(handle, locked=)` | a viewport on a sheet at `1:scale` (its annotation scale the one of that scale where the drawing lists it, `1:50` for `1:50`, so annotative text of 1:50 shows in it whatever CANNOSCALE is; `frame` in millimetres of the sheet, `center` a point of model space, the middle of what model space draws where left out; made by the engine, no command typed), with layers frozen in it alone and on the `layer` given (a layer that is not plotted keeps the frame off the paper); its scale changed; its display locked |
| `edit_viewport(handle, frame=, center=, scale=, freeze_layers=, thaw_layers=, locked=, layout=)` | changes a viewport in place, in ONE undo step, as the Properties palette and the grips do, where erasing it and calling `add_viewport` again was the only way. `frame` (`[minX, minY, maxX, maxY]` in millimetres of the sheet, the corners in either order) moves and resizes it as the app's grips and AutoCAD's STRETCH do: the scale kept and the model standing still on the sheet, so that the centre of its view moves by the step of the frame's centre over the scale. A viewport 200 wide at 1:10 showing model x 500 at sheet x 110, its right edge trimmed from 210 to 190, still has model x 500 at sheet x 110 (its view centre moves from 500 to 400) and the neighbour it let in no longer shows. `center` and `scale` given in the same call win over this. `center` (`[x, y]` of model space) and `scale` (the n of 1:n) set the view, and a `frame` given with them is of the new view. A new `scale`, here or by `set_viewport_scale`, gives the viewport the annotation scale of the drawing's list that matches, as `add_viewport` does (`1:20` for `1:20`), so annotative objects show at the new size. `freeze_layers` and `thaw_layers` freeze and thaw layers in this viewport alone. `locked` sets the display lock. A viewport whose display is locked keeps its view: `center` and `scale` are refused unless `locked` is `false` in the same call (which unlocks it first); its `frame` and layers may change, as AutoCAD lets a locked viewport be stretched, and its scale stays (probed in AutoCAD 2021, a locked viewport stretched with STRETCH; the app's own grips refuse a locked viewport, this tool does not: a locked viewport stretched from 190 by 140 to 210 by 160 kept its scale). `locked: true` with a view change locks it after the change. A handle that is not a viewport of a layout (the sheet's own viewport included), a `frame` or `locked` on a viewport whose layer is locked (the rest is not), the frame of a clipped viewport, a layer the drawing has not and a layer both frozen and thawed are refused, and a refused call changes nothing; `layout` is the layout the viewport must be on. Refused with `--read-only` |

A drawing from nothing to a sheet: `new_drawing`, `add_layer`, `add_text_style` and `add_dimension_style` (sized for the sheet,
words 2.5 on paper at 1:10), the shapes and the modify tools, `define_block` and `insert_block_with_attributes` for a title
block, `add_mleader` (with `scale: 10.0`) and `add_table`, `create_layout` with `add_viewport` at 1:10 and 1:5, then
`render_png` of the layout and `save` as DWG. The test `McpPlateSessionTests` runs that sequence in a drawing file and in
a drawing app, in 47 calls; `OPENCAD2D_MCP_PICTURES=<folder>` keeps the picture of the sheet it renders.

`kinds` are DXF names, either case: `LINE`, `CIRCLE`, `ARC`, `LWPOLYLINE`, `TEXT`, `MTEXT`, `DIMENSION`, `INSERT`, `HATCH`.

A refusal comes back as a tool error with the reason in plain words and the next step where there is one, such as
`The drawing has no text style NOTE: list_text_styles shows the ones it has.` An unexpected failure is written to standard
error as well.

### Output, files and housekeeping

| Tool | What it does |
|---|---|
| `plot_pdf(path, layout=, paper=, scale=, fit=, box=, overwrite=, plot_style=)` | plots a layout (`Model` where left out, as in the other tools) to a PDF of one page, as PLOT to the PDF plotter does: the layout's own sheet and scale, lines at their lineweights, text as text. `paper` (`A3`, `ISO A3`, `ANSI B`), `scale` (`1:10`, `2:1`) and `fit` change the setup for this one plot and are not written into the drawing; a space that was never set up is fitted to an A3 sheet (a layout with no sheet in an imperial drawing to ANSI A). `box` (`[minX, minY, maxX, maxY]`, in the units of the space: millimetres of the sheet in a layout; the corners may be given in either order, as `export_svg` takes them, and a window not wider and higher than 0.001 is refused) plots that window alone, as PLOT's Window plot area does, centred on the sheet where the setup centres the plot (a space never set up does), so one drawing of a model space that holds several is plotted on its own: two frames 30 000 wide, 20 000 apart, each plotted with its own box at `scale` `1:100` on `paper` `A3`, are two PDFs that hold only their own words. `fit` with a `box` fits the box to the sheet. `plot_style` plots with a plot style table for this one plot, as PLOT's plot style table does: `monochrome.ctb` (every stroke black), `grayscale.ctb` (every stroke the grey of its colour's brightness: red is `#4C4C4C`, green `#969696`), another table of the drawing's plot style folder, or `none` (the colours of the objects); lineweights are kept, the page setups and the drawing are not changed (there is nothing to undo), and an object of a direct colour is plotted by the table as one on a layer is, so a black and white set needs no `set_layer` round trip. A name the drawing has not is refused with the names there are; left out, the page setup's own table is used, as before. The server reads no folder of the user's, so the tables there are the ones the presenter makes (`acad`, `monochrome` and `grayscale` as `.ctb` and `.stb`, and the three screenings as `.ctb` only). The text of an SHX font is also written as invisible text over its strokes, so the PDF reader's search, and a program that reads the plot back, find the words. An empty space plotted by `Extents` or `Display` writes a one-page blank PDF of the chosen sheet, matching AutoCAD 2021. Answers the file, the sheet in millimetres, the scale, `warning` where the plot had something to say of the page (its plot style table on a server that has not answered) and `area`, the part of the drawing on the page (`null` for a blank page of an empty space with no view shown, never a made-up limits box; an attached app showing that space plots its view, and `area` is the view) |
| `publish_pdf(path, sheets, overwrite=, plot_style=)` | plots 1 to 100 sheets to ONE PDF of a page each, in the order given, as PUBLISH to a multi-sheet PDF does (the sheet list and the PDF writer of the PUBLISH command). Each sheet is `{layout, box, paper, scale, fit, plot_style}`, each as `plot_pdf` takes it (`plot_style` of the call is the table of every sheet that gives none of its own: `plot_style` `monochrome.ctb` prints a whole set in black and white), and is plotted as `plot_pdf` plots it, on a page the size of its own sheet; several sheets may be of one space, which is how the frames of one model space are printed one to a page. Every sheet and the command-level `plot_style` are checked before any file or folder is made: a sheet that is wrong (a layout the drawing has not, a `box` that is no window, `scale` with `fit`, a sheet the plotter does not list, an invalid saved `Window`, a zero-size `Limits` area or a named `View` missing on an empty space) refuses the whole call in words that name it, `Sheet 3: ...`; an empty space plotted by `Extents` or `Display` (or a `box` over nothing) plots a blank page of its chosen sheet, as `plot_pdf` does. Answers the file and, for each page, its `layout`, `sheet` in millimetres, `scale`, `warning` (as `plot_pdf` gives it) and `area`, the part of the drawing on it (`null` for a blank page of an empty space with no view shown, never a made-up limits box; an attached app showing that space plots its view, and `area` is the view). Attached, an app of this version plots its drawing directly in the app's own process (`publishPdf`), falling back to copying the drawing to the server's process only on an older app. Written last in a plan, refused with `--read-only`, `overwrite` as `plot_pdf` |
| `export_svg(path, box=, layout=, width=, height=, dpi=, overwrite=, background=, text=, plot_preview=, plot_style=)` | the layout, or a part of it, as an SVG, drawn as `render_png` draws it (vectors, text as text), `background`, `text`, `plot_preview` and `plot_style` as `render_png` takes them. On a drawing file, without a `box` it draws the view `zoom_window` or `zoom_object` set |
| `save_as(path, format=, version=, overwrite=)` | writes a **copy** of the drawing as a `dxf` or `dwg` (`format` is taken from the extension where left out) of a version: `2000`, `2004`, `2007`, `2010`, `2013`, `2018` or its code (`AC1027`), and `12` for a DXF. The open drawing keeps its own file, its name and its unsaved changes, so it is **still marked modified** afterwards (a copy was written, nothing was saved); `save` with a path is the tool that moves it. Answers what the version could not hold |
| `purge(kinds)` | purges what nothing uses, as -PURGE does, repeating until nothing more goes: `blocks`, `layers`, `linetypes`, `text_styles`, `dimension_styles`, `groups`, `multileader_styles`, `table_styles`, `plot_styles`, `shapes`, or `all` of them; `zero_length` erases the lines, arcs and polylines of no length and `empty_text` the texts of no content. It types fixed -PURGE input into the command session, never free text. Answers how many of each |
| `audit(fix=)` | the errors AUDIT finds, counted by kind with its first sentences; with `fix` it also fixes what it can as one undo step and audits again (`found`, `remaining`). The check alone writes nothing; it tells its progress (MCP's progress notifications), and a cancelled request stops it, the drawing and its undo left as they were (attached, the app's own percent and its own work, in an app of this version). A cancelled `plot_pdf`, `publish_pdf`, `export_svg` or `render_png` stops the work, on a drawing file and attached to an app of this version alike: nothing is written, and a file of the name stays as it was |
| `zoom_extents`, `zoom_window(box)`, `zoom_object(handles)` | attached: ZOOM Extents, Window and Object on the app's window, moving what the user sees. On a file: the view `render_png` and `export_svg` draw when they are given no `box`, kept for the layout in this server (a `box` given still wins); `zoom_object` grows the box of the objects by 1/178 of its longer side each way, as ZOOM Object leaves 1/180 of the view on each side (objects 1 780 mm long are shown as 1 800 mm long), 1 mm round an object of no size. An unknown `layout` is refused in both modes. They answer the part of the drawing now shown, `[minX, minY, maxX, maxY]` |

- A file that is there is refused unless `overwrite` is `true`; the drawing's own file is refused whatever `overwrite` says (only `save`
  writes it) and is named in the refusal. The folder is made
  where it is not there. An extension other than the tool's is refused (`plot_pdf` and `publish_pdf` write `.pdf`, `export_svg` `.svg`).
- A drawing of seven sheets KT-01 to KT-07 side by side in one model space, each 30 000 by 15 000 and 50 000 apart, is one PDF
  of seven pages at 1:100 on A3 with one call, each page holding the lines and words of its own frame only:

  ```
  publish_pdf path "C:\plans\KT.pdf" sheets [
    {"box": [-500, -500, 30500, 15500],    "scale": "1:100", "paper": "A3"},
    {"box": [49500, -500, 80500, 15500],   "scale": "1:100", "paper": "A3"},
    {"box": [99500, -500, 130500, 15500],  "scale": "1:100", "paper": "A3"},
    ... four more, each 50 000 on ...
  ]   -> { "path": "C:\plans\KT.pdf", "pages": [ { "page": 1, "layout": "Model", "sheet": [420, 297], "scale": "1:100", "area": [-500, -500, 30500, 15500] }, ... ] }
  ```

  A sheet may name a layout instead (`{"layout": "Sheet1"}`: its own sheet and scale), so a PDF of the layouts of a drawing is one
  sheet for each.
- Attached, `plot_pdf`, `publish_pdf`, `export_svg`, `save_as`, `export_to_file`, `dump_drawing` and `audit` work on the app's drawing as it
  stands, [unsaved changes included](remote.md#pictures-plots-and-copies-the-app-makes), and the app does the work and writes the file:
  the requests `plotPdf`, `publishPdf`, `exportSvg`, `saveCopy`, `export` with a `path` and `audit`, none of which sends the drawing over
  the pipe (the app is busy, and its window does not answer, for as long as the drawing takes to draw). The app's drawing, its file and its
  name are never touched. `plot_style` and `plot_preview` are carried to the app too (the feature `plotStyle`), which looks a table up in its own plot style folder and refuses a name it has not, listing the names it has. `compare_drawings` with `current` has the app write a DXF of the drawing to a file of the server's own, reads it and
  deletes it. An app of an older version, or a host with no drawing code of its own, is asked for a copy of the whole drawing (the request
  `database`) as before, and where that fails for a drawing too large for the pipe the answer ends "This app is older than the MCP
  server: update OpenCAD2D to use this tool on a large drawing." `purge` and `audit` with `fix` type on the app's command line, and are refused while a command is
  running there (answer it or press Esc first).
- `purge` and `audit` with `fix` are the undo steps of the command (a `purge` of two kinds is two commands); `undo` takes each back.
- **The look of a picture.** `render_png` and `export_svg` draw on white by default, colour 7 black, as a drawing is on paper.
  `background` `dark` draws on the app canvas's own black ground with colour 7 white, as the canvas shows the drawing, so that the
  colours made for a dark ground read: colour 2 (yellow, 255 255 0) and colour 9 (light grey, 192 192 192) are faint on white. Of
  a line 1 000 mm long in each colour, the pixels of the picture are yellow, grey and white on black with `dark`, and yellow, grey
  and black on white by default. Any other word is refused.
- **Small text.** The canvas draws a text under 5 pixels high as a solid bar of its colour, as AutoCAD does of a sheet zoomed
  out, so a note 150 mm high on a drawing 64 m across drawn 1 800 pixels wide (4.2 pixels a line) is a bar, 30 pixels by 4, not
  the words. `text` accepts `canvas` (the default, keeping the 5-pixel bar threshold), `full` (equivalent to `0`, drawing every
  text in its letters however small), or any non-negative finite number of pixels (for example `3` or `2.5`, passed as a JSON
  number or string): text below that height on the picture is drawn as the canvas draws small text and text at or above it in
  full — on the 64 m sheet at 1 800 pixels, `text` `3` draws a 150 mm note (4.2 px) in its letters while keeping a 60 mm note
  (1.7 px) as a bar, and `export_svg` honours the same threshold. Negative, NaN, infinite or other values are refused in words.
  The default, `canvas`, costs nothing; smaller thresholds or `full` make a drawing of very many small texts slower to draw. The
  app's own canvas is not changed.

Where the server of a share did not answer while a tool ran, so that a template, a font or a reference on it was left
out, the tool's answer says so as `warning`: `"The server \\plans\drawings has not answered yet."`; an answer that is
no JSON object takes it as a second text, `Warning: ...`.

## Debugging with MCP

The server also helps find what is wrong in a drawing you are working in. Start it attached and read-only, so that nothing it
does can change the drawing, and register it as in [Registering it](#registering-it):

```
OpenCAD2D.Mcp.exe --attach --read-only
```

The app must allow other programs to connect ([the setting](remote.md#the-setting)). Everything below works under `--read-only`;
only the `zoom_*` tools are refused there, because they move the view the user has on screen.

| Tool | What it tells |
|---|---|
| `app_screenshot(max_side=)` | the **picture of the app's canvas** as the window last drew it (what the user sees under the cursor, grips and command line), as an image, with its size in pixels and the part of the drawing it shows. `render_png` with that `box` and size draws the same part from the drawing, to compare what the user sees with what the drawing holds. The app shows nothing and draws nothing again for it. Attached only: a file has no canvas, and an app with no window (a test's) says so |
| `command_history(count=)` | the last lines of the drawing's command line, the oldest first: each command, each prompt with its answer, each message, whoever typed them, and whether a command is running and at what prompt. On a file it is this server's own session: what went through the command line (`run_command`, `purge`, `audit` with `fix`), not the edits the typed tools make |
| `last_errors(count=)` | what went wrong lately. `app`: the entries of the app's crash log (`%AppData%\OpenCAD2D\crash.log`, then `crash.old.log`: the exception nobody caught, where it was caught, the command running then, the head of its stack) and the requests the app could not answer since it started. `server`: the tool calls this server could not do, newest first, each with its message and, for a fault that is no plain refusal, the head of the stack. When `--attach` cannot reach the app (closed or crashed), `server` is still returned with a note |
| `get_events(since=, max=, kinds=)` | **what happened in the app**, as a log you poll: each event has a number (`seq`), a `kind`, the `document` (its title, and the full `path` of its file where it has one) and the `time`, with the words of its kind (the `command` of `commandWillStart` and `commandEnded`, the `variable` of `systemVariableChanged`, the `handle`, `entity` or `table` and `name`, `cause` and `erased` of `objectAppended`, `objectModified` and `objectErased`, the `file` of the saves, the copies (`beginDeepClone`, `deepCloneEnded`, `beginInsert`, `insertEnded`, `beginWblock`, `wblockEnded`, `xrefSubCommandStart`, `xrefSubCommandEnd` and their `Aborted`, with `name`, `file` and `text`), and the events of the drawings coming and going), whoever made the change: the user, a command, a plugin, another tool. The app keeps the last 10 000 and starts keeping them at the first call, so the first call (with `since` 0) returns no past: call it once to start the log, then again with `since` set to the `next` of the last answer. `dropped` is true where the log went round and events after `since` were lost. `max` is 1 to 1000 (100 where left out), `kinds` keeps only those kinds. Attached only: a file has no app to log events, and an app of an older version says so. The [Remote guide](remote.md#the-log-of-what-happened) lists the kinds |
| `dump_drawing(path=)` | saves the drawing **as it is now**, unsaved changes included, as a DXF in the debug folder `%TEMP%\OpenCAD2D\mcp-debug` (a name, with `.dxf` added where it has no extension, or a path inside that folder; the drawing's name and the time where left out), and answers the path. It writes nowhere else and never the drawing's own file, so it is allowed with `--read-only` |
| `compare_drawings(a, b=, max_rows=)` | the objects **added**, **removed** and **changed** between two states, by handle: for a changed one the names of what differs (`layer`, `end`, `box`, `text` ...), the box before and after and how far it moved. `a` and `b` are `current` (the drawing as it is now) or a DXF or DWG file, a dump of the debug folder by its name or its path: the name given to `dump_drawing` (`before`) finds the file it wrote (`before.dxf`), a name with no extension being read as the `.dxf` that `dump_drawing` adds. The lists are cut at `max_rows` (100, up to 500) and the counts are of everything |
| `audit` | the errors AUDIT finds in the app's drawing as it stands (the check never writes) |
| `timings(what, runs=, layout=)` | milliseconds of `regen` (REGEN of the current space), `render` (a full-layout `render_png`, unaffected by `zoom_window`/`zoom_object` in file mode) or `open` (reading the drawing's file into a new document), each run and the median. The first run often includes warming up: ask for 3. Attached, `regen` and `render` are timed by the app itself (the request and the picture sent back are not in the time) |

Files and the debug folder: `dump_drawing` makes `%TEMP%\OpenCAD2D\mcp-debug` on its first call and leaves its files there;
delete them when you are done. The comparison reads the drawings as the AI export does ([the JSON](remote.md#the-drawing-as-json-and-as-a-graph)),
every entity walked down to its shapes in millimetres, so a block's pieces are told apart by their place in the block.
It is meant for two states of one drawing; two drawings drawn separately share no handles, and everything of one is added and removed.

### A session that finds a misplaced text

The user has the plate open in the app and has typed a text over the line across it. The agent, attached read-only:

```
info                         -> { "mode": "app", "readOnly": true, "name": "plate.dxf", "modified": true, "entityCount": 6 }
overlaps                     -> { "total": 3, "rows": [
                                   { "word": "107", "other": "104", "box": [80.001, 50, 94.749, 50] }, ... ] }
query_entities kinds ["TEXT"]-> 107: TEXT "OVER" at (80, 48), 5 high
dump_drawing path "before.dxf" -> { "path": "C:\\Users\\...\\Temp\\OpenCAD2D\\mcp-debug\\before.dxf", "bytes": 6188, "mode": "app" }
command_history count 12     -> ... "Command: TEXT", "Specify start point of text or [Justify/Style]: 80,48",
                                    "Specify height <2.5000>: 5", "Enter text: OVER", "Command: LINE" ...
app_screenshot               -> an image of the canvas: "PNG W by H pixels ... It shows [minX, minY, maxX, maxY] of the drawing"
render_png box [minX, minY, maxX, maxY] width W height H   -> the same part drawn from the drawing
```

The picture the user sees and the picture of the drawing are the same part at the same size, so a difference between them (a
layer frozen in one view only, an object that is not drawn) is the fault. The user moves the text; the agent asks `compare_drawings
a "before.dxf"` and reads `changed: [{ "handle": "107", "properties": ["box", ...], "movedBy": [0, 12] }]`, or
`overlaps` again, which is `0`.

## A session

An agent asked to "draw a plate 200 by 100 with a hole, dimension it and check that nothing overlaps", started with no arguments (the answers are shortened):

```
new_drawing                          -> { "mode": "file", "name": "Drawing", "modified": false }
info                                 -> millimetres, layouts Model and Layout1, current dimension style ISO-25
add_polyline points [[0,0],[200,0],[200,100],[0,100]] closed true layer "Plate"   -> { "handle": "101", "kind": "LWPOLYLINE" }
add_circle center [100,50] radius 20 layer "Holes"                                -> { "handle": "103", "kind": "CIRCLE" }
add_text text "PLATE 10 THK" at [10,105] height 5                                 -> { "handle": "104", "kind": "TEXT" }
add_linear_dim first [0,0] second [200,0] location [100,-20]                     -> { "handle": "108", "kind": "DIMENSION" }
add_radial_dim center [100,50] radius 20 location [130,70]                        -> { "handle": "116", "kind": "DIMENSION" }
overlaps                             -> { "total": 0, "rows": [] }
render_png width 800                 -> an image, PNG 800 by 525 pixels
save path "C:\plans\plate.dxf"          -> { "name": "plate.dxf", "modified": false }
```

## Placing annotation: measure, find room, score, refine

An agent that lays words out has the loop the [Python guide](../python.md#batch-and-ai-pipelines) describes, with the same
engine behind each call: measure a word before adding it, ask where there is room, put it there, check the result and score it,
and look at the picture. The tools are the ones in the table; `overlaps` finds the words that sit on something, `check_standard`
gives the number to push up, and `render_png` is the look.

A model asked to "put the two tags TAG-1 and TAG-2 on the plate where nothing touches them, and score the sheet against our
standard", over the plate of the session above (a line across it at y 50 and a circle of radius 20 at its middle), with
`--file plate.dxf` (the numbers are from a run; the answers are shortened):

```
add_text text "TAG-1" at [80,48] height 3.5           -> { "handle": "107", "kind": "TEXT" }
add_text text "TAG-2" at [20,48.5] height 3.5          -> { "handle": "108", "kind": "TEXT" }
overlaps of ["107","108"]                              -> { "total": 3 }              the tags sit on the line, TAG-1 on the circle too
check_standard standard {...}                          -> { "score": 0.778, "violations": [ gap-word-line 107, gap-word-line 108 ... ] }
measure_text text "TAG-1" at [80,48] height 3.5        -> { "box": [...], "frames": [ { "width": 12.25, "height": 4.6, "rotation": 0 } ] }
free_space frame [0,0,200,100] kinds ["LINE","CIRCLE","LWPOLYLINE","TEXT"] margin 2 min_width 12.25 min_height 4.6
                                                       -> { "total": 90, "boxes": [ [2,71.95,198,98], ... ] }   the largest first
bounds handles ["107"]                                 -> { "rows": [ { "handle": "107", "box": [ ... ] } ] }     where the tag stands now
move handles ["107"] delta [13.9, 35.8]                -> centre of the largest place
fits candidate <the box bounds gave after the move> kinds ["LINE","CIRCLE","LWPOLYLINE"] margin 1   -> { "fits": true }
... the same for TAG-2 ...
overlaps of ["107","108"]                              -> { "total": 0 }
check_standard standard {...}                          -> { "score": 1.0, "violations": [] }
render_png width 400                                   -> an image
```

Measuring a word before it is added is exact: the box `measure_text` gives equals, to a thousandth of a millimetre, what `bounds`
gives for the text once added in the same server. Measure and score through the one connection (a file, or `--attach`), and do
not mix the numbers of a file with those of an app.

## Plans: many steps in one call

An agent that draws a plate calls a tool, reads the answer, calls the next one: the loop above takes 19 calls. `run_plan` takes
the calls as a list and runs them in order in one call, and gives every step's answer back. It is generic: a step may name any
tool the server has, `add_*`, `move`, `measure_*`, `free_space`, `check_standard`, `render_png`, and a tool added later works in a
plan with no change to `run_plan`.

```
run_plan steps [
  { "tool": "add_line",   "id": "l", "arguments": { "start": [0,0], "end": [50,0] } },
  { "tool": "add_circle", "id": "c", "arguments": { "center": [25,25], "radius": 5 } },
  { "tool": "move",       "arguments": { "handles": ["$l.handle", "$c.handle"], "delta": [10,10] } } ]

-> { "ok": true, "changed": true, "message": "Ran 3 steps; what they wrote is one undo step.",
     "totals": { "steps": 3, "ok": 3, "failed": 0, "skipped": 0, "writers": 3 },
     "steps": [ { "id": "l",  "tool": "add_line",   "ok": true, "result": { "handle": "107", "kind": "LINE" } },
                { "id": "c",  "tool": "add_circle", "ok": true, "result": { "handle": "108", "kind": "CIRCLE" } },
                { "id": "s3", "tool": "move",       "ok": true, "result": { "changed": 2, "handles": ["107", "108"] } } ] }
```

The steps are `{tool, arguments, id}`. `arguments` are the ones the tool takes alone; `id` is optional and is `s1`, `s2` ... (the
step's number) where left out.

### Taking a value from an earlier step

A string argument that is **exactly** `$id` or `$id.path` is replaced by that value of the answer of the earlier step with that id,
wherever it stands in the arguments, **inside a list too**:

| Written | Gives |
|---|---|
| `"$l.handle"` | the member `handle` of the answer of step `l`: `"107"` |
| `"$free.boxes[0]"` or `"$free.boxes.0"` | the first of the list `boxes`: `[12, 30, 88, 41]` |
| `"$m.frames[0].width"` | a number, as a number: the value is put in with its own type, a text, a number, a list or an object |
| `"$m"` | the whole answer of step `m` |
| `"$$5 each"` | the text `$5 each`: a string that starts with `$$` is the text without the first `$` |

A list takes references item by item, so a circle and an attribute drawn in a plan can be made a block and inserted in the same plan,
one undo step for all of it:

```json
[{"tool": "add_circle", "id": "c", "arguments": {"center": [0, 0], "radius": 100}},
 {"tool": "add_attribute_definition", "id": "a", "arguments": {"tag": "NAME", "at": [0, 0], "height": 80, "justify": "MC"}},
 {"tool": "define_block", "arguments": {"name": "BUBBLE", "base_point": [0, 0], "handles": ["$c.handle", "$a.handle"], "source": "delete"}},
 {"tool": "insert_block_with_attributes", "arguments": {"name": "BUBBLE", "at": [1000, 500], "values": {"NAME": "A1"}}}]
```

One line drawn and arrayed is `add_line` with the id `l`, then `array_rectangular` with `"handles": ["$l.handle"]` (1 row, 12 columns, 120 mm apart): twelve lines
with no `add_line` written twelve times.

A tool that answers a list gives it under a name (`list_layers` has `layers`, `list_blocks` has `blocks`, with `total` beside them), so the first layer's name is `"$ll.layers[0].name"`. A value put
in is checked against the tool's schema again before the step runs, and it is only ever a value of its argument: a layer named
`(setq x 1)` or `'ZOOM` that `add_text` takes from `list_layers` is the text drawn, nothing is evaluated.

A name is found as written, else ignoring case; `[n]` and `.n` count from 0. A string such as `$5` or `$ 5` that does not start like a
reference is a text. Only a step before the one that uses it can be named. A reference that is written wrongly (`$a..handle`), names
no step, or names a later step is found **before anything runs**; a path the answer does not have (`$a.handel`) fails its step when it is
read, with what the answer has: `has no member handel (it has handle, kind)`.

### One undo step, and the way back

- **Commands run by the server.** A command the MCP server runs leaves an undo step only if it changed the drawing; the same command typed in the
  app's window always leaves one, a step of no edits where it changed nothing (AutoCAD 2021). So `undo` takes back the last change, not an inquiry.
- **Checked first.** Every step is checked before any runs: the tool exists, its arguments against its schema (type, required
  names, names it does not take, allowed values, limits), the references. A plan with any wrong step runs nothing and answers with
  every problem at once.
- **One undo step.** All the steps that write are one undo step: one `undo` takes them all back. On a file the steps are one group of
  edits of the engine. Attached to an app of this version, the server asks the app to begin an undo group before the first step and to
  end it after the last (the requests `undoGroup` `begin` and `end` of [Remote](remote.md#undo-redo-and-groups-without-typing)): nothing is typed, so
  the plan leaves no line in the user's command history, and `undo` then takes the whole group back. An app of an older version is typed
  the two lines of AutoCAD's own UNDO group instead, `UNDO BEgin` and `UNDO End` (fixed text, nothing the agent writes; they show in the
  app's command history). The app does not nest undo groups (a second begin closes the first, as AutoCAD does), so the tools that group their own steps when called alone (`define_block`,
  `insert_block_with_attributes`, `create_layout`, `add_viewport`, `fillet`, `chamfer`, `offset`, `set_properties` of a lineweight, and the
  rest) add no group of their own inside a plan: the plan's is the one step. The server first asks the app for a snapshot of the
  drawing (see [Keeping a drawing and putting it back](remote.md#keeping-a-drawing-and-putting-it-back)), which is refused while a command is running in the app: the plan then says the app is busy
  (the one sentence above) and runs nothing. A group begun while the user has a command running would take that command's step into it, so
  the app refuses the begin too; the end of a group is never refused, so a plan always leaves its group closed. For an app of an older
  version, whose two lines are typed, the server reads `CMDACTIVE` before each and types nothing while it is not 0, so a line is never
  an answer to a command the user is in the middle of (text typed at a prompt that is not a text prompt would be read as AutoLISP or a
  transparent command), and the two lines are typed strictly: the app looks again for a running command in the request that types the first
  of them, and refuses it, typing nothing, where one has started since the look.
- **A failure stops the plan and takes it back** (`stop_on_error`, true by default). The step that failed has the reason in `error`,
  the steps after it are `skipped`, and the drawing is put back as it was before the plan (`rolledBack: true`): on a file the group is
  cancelled, attached the group is ended and the snapshot is reset, which forgets the steps the plan made, so what the user did before
  stays undoable one step at a time. The answers of the steps that ran before the failure are still reported; their handles are of
  objects that no longer exist. With `stop_on_error` false the plan goes on, the steps that worked are kept as one undo step and each
  failure is in its step.
- **A tool step that fails takes back its own edits.** On a drawing file a tool step that fails (a `set_properties` on a locked layer, a linetype the drawing has not) puts the
  drawing back to where it stood before that step and no further: with `stop_on_error` false the plan goes on, and keeps what the steps before and after it did. For that each such step takes a savepoint of the drawing first, saved as the undo list saves a step (the blocks of the drawing as it was read are packed once and shared, only the records edited since are packed again): a plan of 100 `set_properties` steps on a drawing of 50 000 lines takes about 55 ms with `stop_on_error` false and 11 ms with it true, where a failure takes the whole plan back and no savepoint is taken. A `run_command` that fails keeps what its earlier lines made
  (`CIRCLE 0,0 5` then a refused `QSAVE` leaves the circle; a stopping plan takes it back with the rest), and where the engine itself closes the plan's group of edits (a command that fails inside it) the whole plan is taken back, which the answer says (`took the whole plan back with it`).
- **Dry run.** `dry_run: true` runs the plan, then puts everything back: the answers are what a real run gives, handles included (the
  drawing's handle counter is put back too, so the real run that follows gives the same handles). A plan with steps that only read is
  simply run. A dry run on an app draws the plan in the user's window for a moment (about 30 ms for a drawing of 10 000 entities) and
  puts it back; a drawing file in memory is not seen by anyone. While a dry run is active (in file mode and, on an app of this
  version, in attached mode; an older app without the `dryRun` feature has no app-side runtime guard), the session refuses every
  save, export, and plot to a file at runtime—whatever reached it: a typed command or script line (`QSAVE`, `SAVE`, `SAVEAS`,
  `DXFOUT`, `WBLOCK`, `EXPORT`, `EXPORTPDF`, `PLOT`, `PUBLISH`, `SVGOUT`, `WMFOUT`, `PSOUT`, `PNGOUT`, `JPGOUT`, `BMPOUT`,
  `ATTEXT`, `TABLEEXPORT`, `LAYOUT Saveas`, `MASSPROP` file write, `-LAYER stAte EXport`, `DATALINKUPDATE` Write data link,
  `LAYTRANS` standards save / transaction log write), an AutoLISP `(command ...)` / `(command-s ...)` / `(vl-cmdf ...)` call,
  AutoLISP `open` (`"w"`/`"a"`), `vl-file-copy`, `vl-file-rename`, and `vl-file-delete` when targeting the drawing's own file
  (other arbitrary AutoLISP file I/O that does not target the drawing's own file is not covered), a Remote request (`save`,
  `saveAs`, `saveCopy`, `plotPdf`, `publishPdf`, `exportSvg`, `export` with a `path`), or an MCP file-writing tool (`save`,
  `save_as`, `plot_pdf`, `publish_pdf`, `export_svg`, `export_to_file`, `dump_drawing`)—with the message
  `Saving, exporting, or plotting to a file is not allowed during a dry run.`, failing the step, rolling back the plan, and
  leaving the drawing file byte-identical. Trailing file-writing steps at the end of a dry-run plan are still skipped with
  `written: false` (`A dry run writes no file.`).
- **Refused by name in a plan:** `run_plan` (no plan holds a plan), `open_drawing`, `new_drawing`, `undo`, `redo`, `save`,
  `open_block_editor`, `close_block_editor`, `snapshot` and `reset` (the first two because a plan that stops could not take back a closed editor, nor open one while it holds its group of edits open; the rest replace the drawing, step through its history, write its file, or keep and put back the drawing
  while the plan holds its own group of edits open, which a plan that stops could not take back). `release_snapshot` is allowed (its release is staged until the plan succeeds, so a dry run or rolled-back plan keeps the snapshot), and `zoom_extents`/`zoom_window`/`zoom_object` roll back their view changes on a dry run or rollback (and on an app, the plan pins the drawing it opened on so switching tabs mid-plan never redirects a step to another drawing).
- **Files at the end.** A tool that writes a file and no part of the drawing (`plot_pdf`, `publish_pdf`, `export_svg`, `save_as`, `export_to_file`
  and `dump_drawing`; the tool says so itself, not a list of names) is allowed in a plan only as its **last step**, or among the last
  steps that write files. They are run after the plan's edits are kept, so a plan that was stopped or taken back writes none of
  them, and a dry run writes none (their answers say `written: false`). One that stands earlier in the plan is refused before
  anything runs, in a dry run too, with the answer "allowed in a plan only as its last step": a file cannot be taken back, and a
  later step could not read the drawing as the file was written. Put it at the end. A file step at the end that fails stops the
  files after it, and the answer says that the plan's edits were kept as one undo step. `run_command` is
  refused unless the server has `--allow-scripts`, as it is alone, and is never allowed in a plan on an app (a command it starts may
  wait for the user's answer, and the plan could not end its group while it does). On a file its text is typed **as written**: no
  reference is read in it, so no earlier answer can reach the command line. Before running, the plan tokenizes the text the way the command line reads it and refuses
  `U`, `UNDO`, `REDO`, `MREDO`, `QSAVE`, `SAVE`, `SAVEAS`, `OPEN`, `NEW`, `CLOSE`, `QUIT` or `EXIT` (and their aliases such as
  `DXFIN`, in either case, with or without surrounding spaces or leading `'`, `_`, `.` or `-`) whenever it starts a command
  (at the start of a script, after an unknown word or leading `;`, after an AutoLISP form on the same line, or after a
  zero-prompt command or alias such as `REGEN`/`RE`, `REGENALL`/`REA`, `REDRAW`/`R`, `REDRAWALL`/`RA`), inside `(...)` or
  `!(...)` AutoLISP `(command ...)` / `(command-s ...)` / `(vl-cmdf ...)` calls (at command start, after `nil`, after a
  whitespace-only string at command start, or after a zero-prompt command or alias), or as a `(c:...)` call, and refuses a
  non-literal first command argument in `(command ...)`. Blank lines and `""` inside a running command's prompts
  still accept prompt defaults, so prompt answers, keywords (such as `-LAYER` `New`,
  `-VIEW` `Save` or `TEXT` after a default-taking blank) and text lines are left alone. The parse is made before the run; on a drawing file the engine also refuses these commands at the moment one starts, whatever line of the text it stands on (`CIRCLE 0,0 5` and then `QSAVE` on the next line, or after
  a blank line that ended a command), where `U` typed as the Undo option of `LINE` is not the command and is let through; a command an AutoLISP form runs is refused only by the check before the run. Those commands step through the plan's own history or write
  or replace the drawing's file, which the plan's one undo step cannot hold. A plan with **any** step that writes is refused by `--read-only` before
  anything runs, naming those steps; a plan of reading tools runs on a read-only server.
- At most 200 steps. A picture a step makes (`render_png`) is reported by its type and size, not its data (the step answers metadata
  only): call `render_png` alone to see it.

### The placement loop in 4 calls

The loop above, as plans: what needs the agent's own arithmetic (where the middle of a free place is) stays between calls, the rest goes
in one.

| Call | Steps |
|---|---|
| 1 | `add_text` TAG-1, `add_text` TAG-2, `overlaps` of both (`"of": ["$t1.handle", "$t2.handle"]`), `check_standard` |
| 2 | `measure_text` TAG-1, `free_space` with `"min_width": "$m1.frames[0].width"` and the height likewise, `bounds` of TAG-1, `measure_text` TAG-2 |
| 3 | `move` TAG-1, `bounds`, `fits` with `"candidate": "$now1.rows[0].box"`, `free_space` for TAG-2, `bounds` of TAG-2 |
| 4 | `move` TAG-2, `bounds`, `fits`, `overlaps`, `check_standard`, `render_png` |

Four calls where the single-call loop makes 19, with the same result (0 overlaps, the score of the standard higher), over a file and over
an app. Each call is one of the model's turns, which is where the time goes: the 3 writing steps of the first example take 5 ms in a
plan and 5.6 ms as three calls on a file, 9.5 ms and 8.7 ms attached, so a plan does not cost time of its own; it saves the turns.

## Trying a layout and rolling it back

```
snapshot                                  -> { "snapshot": "s1", "entities": 7 }
add_text text "NOTE A" at [80,48] height 5   -> { "handle": "114" }
add_text text "NOTE B" at [82,49] height 5   -> { "handle": "115" }
overlaps                                  -> { "total": 1, ... }      the two notes lie over each other
reset snapshot "s1"                       -> { "done": "reset", "entities": 7 }
query_entities kinds ["TEXT"]             -> only the text that was there
add_text text "NOTE A" at [80,48] height 5   -> { "handle": "114" }   the handle comes back too
release_snapshot snapshot "s1"
```

## Limits

- One drawing at a time: the tools work on the one `open_drawing`, `new_drawing`, `--file` or the app's active drawing names.
- `query_entities` gives a handful of numbers a kind, not every property: read one entity in full with `get_entity`, or with the Python or C#
  API ([Driving the app from another program](remote.md), [Python](../python.md)).
- Attached, the command-line modify tools (`mirror`, `array_*`, `explode`, `join`, `break_at`, `trim`, `extend`, `fillet`,
  `chamfer`, `stretch`, `lengthen`, `set_draw_order`, and `offset` on an older app) send their command, with the objects picked
  by handle, to the app and end it with Esc where it is still asking (`copy`, `edit_text`, `edit_dimension`, `match_properties`,
  and direct `offset` edit through the engine without typing). A tool of several steps (a viewport and its scale) is one undo step, made with an undo group (typed as
  `UNDO Begin` and `UNDO End` only for an app of an older version); a failure between the steps leaves the steps made (undo takes them back), where in a drawing file the whole call is
  taken back.
- Note words (`add_mleader`), attribute values (`insert_block_with_attributes`), table cells (`add_table`), layout names, and
  block, layer and style names are written directly by the engine, so spaces in them work in both file and app mode (only
  characters AutoCAD refuses in symbol names are disallowed); an attribute `tag` in `add_attribute_definition` still has no
  space. `add_mleader` and `add_table` draw in the drawing's current styles,
  whose sizes are those of a drawing plotted at 1:1: give a note a `scale`.
- Not covered by the tools: the plot style of an object (`set_properties` has no `plot_style`), an
  array along a path, a revision cloud and a wipeout (use `run_command` with `--allow-scripts`).
- Attached, `query_entities` and `get_entity` read a viewport by its handle from an app of this version (the request `objectsShallow` of
  [Remote](remote.md#objects-and-blocks-without-their-blocks), no copy of the app's database); from an app of an older version, which
  announces no such word, they read it from a copy of the database as before. Another object the app cannot copy into a small
  drawing is still not read.
- Attached, an INSERT is read (`get_entity`, `get_attributes`, `list_properties`, `move`, `rotate`, `scale`, `set_properties`) with each
  named block it places held to its attribute definitions, and what an edit of it answers is the same: the answer is 6 724 bytes
  whether its block holds 20 lines or 20 000, where it was the size of the block and of every block that one inserts. Not cut: an
  anonymous block (the `*U` of an associative array or of a dynamic block) and a dynamic block's definition come whole, so that a
  dynamic INSERT stays dynamic when it is changed, with the named blocks they insert held to attribute definitions in turn; a request
  whose objects carry more than 100 000 objects that way is refused in words. `get_block`,
  `get_attributes`, `insert_block_with_attributes` and `define_block` ask the app for the one block they name (the request `block`), and
  `get_block` takes a page of 500 of its entities from the app, so a block of 100 000 entities is read in 200 pages and a drawing with
  40 000 blocks sends none of the others. Against an app of an older version the tools read the blocks as they did, and a read that fails
  there for the size of the answer ends with "This app is older than the MCP server: update OpenCAD2D to use this tool on a large drawing."
- Attached, `info`, `count_entities`, `aggregate`, `query_entities`, `get_texts`, `get_dimensions`, `select`, `select_similar` and the
  entity counts of `snapshot`, `reset` and `timings` ask the app to filter, count, group and page (the request `find` of
  [Remote](remote.md#finding-entities-in-the-app)), so what crosses the pipe is the counts and one page of at most 500 rows, whatever the
  drawing holds, and no block of an INSERT comes with it; before, the app packed every entity of the layout with every block they
  insert, which on a drawing with about 10 000 entities in model space and nearly a million in its blocks was an answer over the
  channel's 512 MiB and a minute of the app's window frozen. `bounds` asks the app for the page alone. A file runs the same rules
  (`CadEntityQuery`), so the same tool gives the same answer on a file and on its drawing in an app. The boxes (`query_entities`,
  `get_texts`, `get_dimensions`, the box filter and the extents of `info`) are the display list's: on an app that has not drawn the layout
  yet, the first call builds it (12 seconds for 2.3 million display items on a headless app, which the app's window has done already).
  Against an app of an older version the tools read the layout as they did and run the same rules on it, and a read that fails there for
  the size of the answer ends with "This app is older than the MCP server: update OpenCAD2D to use this tool on a large drawing." An
  object the app cannot copy into a small drawing is counted but not listed.
- Attached, a `run_command` that is still asking something after 10 seconds is left waiting in the app; the next
  `run_command` answers it, or Esc in the app ends it.
- `export_json` and `export_graph` page the document: the whole of it is megabytes for a drawing of thousands of entities (3 MB
  for 10 000), which no model reads. `export_to_file` writes it all to a path for a program that does.
- The labelled renders of Python (`render_masks`, `to_coco`, PW7.4) are not tools: a mask is an array of a million numbers and a
  COCO file is for a training pipeline, which uses the Python library.
- Attached, `render_png` asks an app of this version to draw directly from its own display (`renderPng`) and return the PNG
  bytes without copying the drawing over the pipe; only against an older app does it copy the drawing (`database`) and render
  in the server's process. What the app shows beyond the drawing (its grid, grips, selection) is not in the picture, as on a file.
- Attached, `list_layouts`, `list_linetypes`, `list_blocks`, `list_multileader_styles` and `list_table_styles` ask the app for
  their summaries (the requests `layoutDetails`, `linetypeDetails`, `blockSummaries` and `annotationStyles` of
  [Remote](remote.md#the-drawing-as-the-app-has-it)), and `get_entity`, `select`, `id_point` and `list_properties` ask the app for the
  Properties palette, the entities in an area and LIST (the requests `properties`, `selectGeometry` and `list` of
  [Remote](remote.md#the-palette-the-entities-in-an-area-and-list)), and leave the app's command line and selection as they were.
- `select` is not held to what the app's window shows: a `window` takes every entity wholly inside the box, on screen or not.
- The attributes of a block reference and the parts of a block's definition have no handle of their own in the answers (the
  attributes are listed under the block reference's handle): an app answers from copies, whose numbers for them are not the app's.
- A `snapshot` is tied to the drawing it was taken of. In a server on a file it is let go when another drawing is opened or made;
  attached, the server also drops snapshots when their drawing is closed or the app is restarted, so a restarted app never reuses a dead snapshot id. A `reset` is not an undo step: `undo` after it
  takes back what was done before the snapshot, not the reset.
