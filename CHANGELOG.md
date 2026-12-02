# Changelog

Older versions, from 2.2.0 back, are in [CHANGELOG-ARCHIVE.md](CHANGELOG-ARCHIVE.md).

## Unreleased

- **FIXED.** `NEW`, `QNEW`, `RIBBON` and `RIBBONCLOSE` typed with AutoCAD's leading `_` (international) and `.` (built-in) prefixes (such as `_NEW`, `.QNEW`, `_.NEW`, `._NEW`, `_RIBBON` and `_RIBBONCLOSE`) now run with no drawing open instead of printing `No drawing is open: Ctrl+O opens a DXF.`, matching the other zero-document commands and AutoCAD 2021 while keeping the typed prefix in the echoed `Command:` line.

- **FIXED.** AutoLISP: `entmod` of a `LAYER` record named or renamed `Defpoints` (any case) whose plot flag `290` would be on now returns
  `nil` and changes nothing, as AutoCAD 2021; it set the flag, giving a drawing AutoCAD refuses.

- **FIXED.** Layer `Defpoints` (any case) is never plotted (GeometryHelper at e4895598): `add_layer "Defpoints"`, the Layer Properties
  Manager, `-LAYER Plot`, and a DXF or DWG saved from a drawing whose `Defpoints` had plotting on now produce a file AutoCAD 2021 opens
  (it discarded such a DXF with `"Invalid AcDbLayerTableRecord plot flag for DEFPOINTS layer"`).

- **NEW.** Remote: undo, redo and groups of undo steps without typing. `drawing.Undo(count)`, `Redo()`, `BeginUndoGroup()` and
  `EndUndoGroup()` (the requests `undo`, `redo` and `undoGroup`, announced as the features of those names) use the app's undo list as
  U, REDO and `UNDO BEgin` and `End` do and write nothing on its command line or in its history; `Undo` and `Redo` answer a
  `CadRemoteUndoResult` (`Done`, and the `Name` of the steps) from the drawing's own answer, so a redo with nothing taken back says
  `Done` is false. While the user has a command running they are refused, naming it (`The app is busy with a command of the user: LINE. ...`),
  and nothing is cancelled or typed; `EndUndoGroup` is never refused, so a group is always closed. `drawing.Offset(curve, through,
  eraseSource)` is OFFSET with its Through and Erase options (the `offset` operation of `commit` takes `through` and `eraseSource`,
  announced as `offsetThrough`; an app without the word is refused with a sentence that says to update it, before anything is sent),
  made without typing: the user's remembered OFFSET settings are not touched. In the core, `CadEdits.OffsetBy(CadCommandSession,
  DxfCurve, double?, GeoPoint2, bool)` plans it (no distance is through the point). An `Undo` that found no step to take tells the
  end of the list as U does, so a U the user types next says `Nothing to undo`.

- **FIXED.** MCP, attached to an app: `undo`, `redo`, `run_plan` (and every tool that groups its steps, as `create_layout` does) and
  `offset` no longer type `U`, `REDO`, `UNDO BEgin`, `UNDO End` and `OFFSET` on the user's command line. They filled the history
  (14 to 20 lines for one `offset`, 6 for a three-step plan, 2 for each undo, 3 for each redo), and their words could land in a
  command of the user's. On a 58 MB drawing with a million entities (headless app, 12 GB heap) the first `offset` took 12.2 s and now
  takes 0.95 s, the second 1.6 s and now 1.8 s, with 0 lines written; undo and redo take 1.3 to 2.5 s as before. Where the user has a
  command running, these tools and every tool that still types are refused in one sentence that names the command.
  Against an app of an older version they type as before.

- **FIXED.** MCP, attached: `redo` could say `The step was done again.` when nothing was done (and `undo` that a step was taken back
  when U said `Nothing to undo`). The tool read the command line's words for the answer, and an app short of memory writes `*Error*
  Exception of type 'System.OutOfMemoryException' was thrown.` there, which counted as a step done: on the 58 MB drawing under an
  8 GB heap cap the app's undo and redo of a three-circle plan left the circles as they were and said they were done. An app of this
  version is asked by its own operation, whose answer is whether the step was done, and an out-of-memory failure is the tool's error;
  for an older app the error line is told as the error, and `Nothing to undo` is no step.

- **FIXED.** MCP: `trim` and `extend` work with `TRIMEXTENDMODE` 0 (Standard), where the command asks its edges first and the tool's first
  pick point was taken as an edge: they answer that prompt with the edges given, or with Enter (every object), as AutoCAD 2021 does.

- **FIXED.** Moving, recolouring or otherwise editing an INSERT of a large drawing no longer re-reads the whole BLOCKS section: after the
  first INSERT edit of a session the save for undo takes under a second where it took 3 to 7 s on a drawing of 50 000 blocks
  (GeometryHelper at 04b967a2). The first INSERT edit after opening, undo or redo, and an edit of a layer, still read the blocks once.

- **FIXED.** MCP, attached to an app: `add_hatch` given `handles` no longer asks the app for every entity of the layout with every
  block they insert (a minute, then an out-of-memory answer or a message over the pipe's 512 MiB, on a drawing of 10 699 model
  entities and 50 951 blocks). The app makes the hatch itself from those objects alone, through the new `make` kind
  `hatchFromHandles` (announced as the feature `hatchFromHandles`; arguments `handles`, `layout`, `pattern`, `scale`, `angle`,
  `layer`, `color`, `linetype`), in one undo step, and answers the handle of the hatch. The reading of the outlines (closed
  polylines, circles and ellipses, and lines, arcs, open polylines and elliptic arcs joined end to end) moved from the MCP
  server into the core, so the hatch is the one the server makes from a file. A hatch that also has corners or a circle reads only the
  objects of the handles and asks the app which are in the layout, a page of 500 at a time; an app of an older version is worked as
  before.

- **CHANGED.** MCP: `list_layers` and `list_blocks` answer a page, not a bare list: `{total, page, pageSize, pages, layers: [...]}` and
  `{..., blocks: [...]}`, 500 rows a page unless `page_size` (1 to 500) says fewer, and take `page`, `filter` (an AutoCAD wild-card
  pattern on the name, either case: `1F*`) and `sort` (`name`, or `entities` for blocks: the most first, equal counts by name). An
  agent that read the list itself reads `layers` or `blocks`, and a plan that named `$ll[0].name` names `$ll.layers[0].name`. On a
  drawing of 40 670 blocks `list_blocks` was a 3.5 MB reply; a page of 50 is about 4 KB, with `total` giving the 40 670.

- **FIXED.** `RECOVER`, `DRAWINGRECOVERY`, `NEWSHEETSET` and `OPENSHEETSET` now work with no drawing open, both typed on the command line and from the application menu (Drawing Utilities › Recover and Open the Drawing Recovery Manager, New › Sheet Set, Open › Sheet Set, and Manage › Cleanup › Recover), matching AutoCAD 2021: `RECOVER` opens Select File and opens the recovered drawing as the first document, `DRAWINGRECOVERY` shows the Drawing Recovery Manager palette, `NEWSHEETSET` runs the Create Sheet Set wizard, and `OPENSHEETSET` opens the chosen `.dst` in the Sheet Set Manager. With a drawing open, a drawing `RECOVER` opens is now handed to plugins (`CadWorkspaceExtension.DocumentOpened`) and noted at the top of Recent Documents, as one opened with OPEN is.

- **NEW.** Remote: entities are found, counted, grouped and paged in the app. `drawing.Find(request)` (the request `find`, announced as
  the feature `find`) takes a `CadRemoteFindRequest`: the filters of the MCP query tools (`Kinds`, `Layers`, `Colors`, `Linetypes`, a `Box`,
  `Handles`, `Like` with `Match`), `Rows` as `entities`, `texts` or `dimensions` (with `Styles`, `Contains`, `Types`), `GroupBy` kind,
  layer, block or color, `Measure` length or area, and a page (`Skip`, `Take` up to 500) with the page's objects (the blocks of an
  INSERT left out) and boxes if asked; it answers a `CadRemoteFindResult` with the number of rows that passed, the groups in order of key,
  the page and the extents of the layout. The answer is as long for a drawing of 4 000 blocks as for one of 2 000. The rules are in the
  new `CadEntityQuery`, which the MCP server's file backend runs too. `drawing.GetBounds(layout, skip, take)` reads one page of the
  boxes of a layout, with `CadRemoteBounds.Total`; an older app that sends every row has the page cut by the call.

- **FIXED.** MCP, attached to an app: `info`, `count_entities`, `aggregate`, `query_entities`, `get_texts`, `get_dimensions`, `select`,
  `select_similar`, the counts of `snapshot`, `reset` and `timings` and the `bounds` page no longer ask the app for every entity of the
  layout with every block they insert. On a drawing with about 10 000 entities in model space and nearly a million in its blocks they
  failed after a minute with an out-of-memory answer (`bounds` page 5 took 15 seconds); they now answer in 10 to 190 milliseconds with
  a reply of 834 to 3 258 bytes for a page of 5, once the app has drawn the layout (the first call that needs the boxes builds the
  display list: 12 seconds on a headless app, done already by the app's window), and the app's window is not held while they do.
  Against an app of an older version they work as before, by the same rules.

- **FIXED.** Text Style (`STYLE`, Home › Annotation slide-out and Annotate › Text launcher), Dimension Style (`DIMSTYLE`, Home › Annotation slide-out and Annotate › Dimensions launcher), Point Style (`PTYPE`, Home › Utilities slide-out), Set Base Point (`BASE`, Home › Block and Insert › Block Definition slide-outs) and Match Properties (`MATCHPROP`, Home › Properties) now run transparently while a command waits at a non-text prompt (resuming the running command with its prompt and gathered selection intact), and start their command normally when idle, matching AutoCAD 2021's macros.

- **FIXED.** `'UNITS` typed during a running command and Application menu › Drawing Utilities › Units now open the Drawing Units dialog over the running command when a window is attached and resume the command afterwards, while scripts, AutoLISP, program calls (Remote, MCP, tools) and hosts with no Units dialog keep `-UNITS`'s typed prompts.

- **FIXED.** If Windows ends the session (logoff, shutdown or restart) — or the app or a drawing being published is closed programmatically — while a sheet set publish to PDF is running, OpenCAD2D now asks (after any "Save changes?" prompt) whether to wait for the publish to finish, cancel it, or keep open, instead of closing mid-publish. New public members: `CadPublishExitChoice`, `CadPublishInProgress`, `MainViewModel.AskPublishInProgress`, `CadQuestionWindow.AskPublishInProgress` and `CadQuestionWindow.ForPublishInProgress`.

- **FIXED.** When `settings.json` could not be opened at startup (for example held by another program) and `GlobalSettings.Save` leaves the file alone so defaults do not overwrite it, the app now tells the user once per session on the command line that the settings were not saved instead of skipping silently. New public members: `GlobalSettings.UnreadPath`, `GlobalSettings.LastSaveSkipped` and `GlobalSettings.SaveSkipped`.

- **FIXED.** A layer added draws nothing again: the Layer manager's New, the MCP `add_layer` and a `commit` that adds a layer keep
  every display list, the display builder and the handle index, where each dropped them and the next redraw read model space
  whole. On a 58 MB drawing of 10 699 model entities and 50 951 blocks the redraw after `add_layer` took 7.8 to 10.2 s and
  5.7 GB of allocation, and takes 0.02 s. An entity put on the new layer in the same commit is drawn as the layer says
  (colour, off); where a list was drawn from an entity that already named a layer of that name, which the table had no record
  of, every space is drawn again as before. A layer's colour, on/off, freeze and plot changes still draw what they change.

- **FIXED.** An edit keeps the drawing for undo into a buffer made as long as the last one was and a thirty-second more, where
  it grew by doubling and copied the 800 MB text of the drawing above at each doubling: `add_line` on that drawing takes 0.10
  to 0.14 s on the UI thread where it took 0.17 to 0.32 s, `add_rectangle` 0.21 s where it took 0.31 to 0.41 s. The bytes kept
  are the same.

- **FIXED.** The work an edit leaves behind on a large drawing (more than 256 MB as DXF text; the 58 MB DWG of 10 699 model entities
  and 50 951 blocks is 801 MB) is bounded: the state kept for undo is packed one at a time in the whole process, on a quarter
  of the processors at below-normal priority, and the drawing read ahead for the next undo is read at below-normal priority; no
  redo is read ahead; and each state is saved into the buffer an earlier state was packed from (let go of 30 s after the last
  state was packed, and not used for a drawing that shrank to less than half of it). Ten `add_line` in a row on that drawing,
  on the same build with and without the one-at-a-time rule, ran 86 threads (66 above idle), 33.7 CPU-seconds and settled
  after 18 s, and run 28 threads (5 above idle), 13.1 CPU-seconds and settle after 9 s. A plain `add_line` allocated 1.9 to 3.7
  GB in the runs before this change and allocates 2.9 GB in the runs after it; the buffer reused is 0.8 GB of that, measured in
  a run with no undo read-ahead, where an edit allocated 1.0 GB with a new buffer and 0.22 GB with the one reused. The undo after an edit still
  takes 0.01 s once its drawing is read; a redo reads its drawing when asked, 1.2 to 4 s on that drawing (it was 0.00 s once the
  readings were done, and 1 to 3.6 s straight after an undo). A drawing of 1 000 000 entities (77 MB as text) is below the size
  and is as before.

- **CHANGED.** The undo list holds at most 1 GB of drawings, each counted as an eighth of its text (what packing makes of the 801 MB
  text above: about 100 MB), so that where the list is cut does not depend on which states are packed yet: past it the oldest steps are
  let go of, about ten edits of that drawing, about eight hundred of one of 10 MB as text, the step just made and a group of
  steps never cut in two. `U` then says "Everything has been undone" at the beginning of what is left, and "Nothing to undo"
  after it, as UNDO Control One does; UNDO Mark and Back marks below the cut are forgotten. A long session no longer keeps every
  step: before, 100 edits of that drawing held 10 GB of undo states.

- **FIXED.** The boxes of the entities of a space (MCP `bounds`, `CadSpatial.Bounds`) are made from the display list without
  the leaves and the R-tree, which only the overlap and free-space queries read and which are made when one asks: the
  `bounds` after an edit of the drawing above takes 0.10 to 0.17 s where it took 0.30 to 0.67 s (the R-tree was 60 percent
  of the index). The answers are the same, byte for byte.

- **FIXED.** The picture of an OLE frame is read out of the frame once, where it was read again for every INSERT of a block that
  holds the frame and by every display builder: the first display of the drawing above takes 9.1 to 10.1 s where it took 11.3
  to 13.1 s, and a whole redraw after a layer's colour changed no longer reads them again.

- **NEW.** MCP `render_png` and `export_svg` take `plot_preview` (default false, the picture as before) and `plot_style`: the picture
  of what a plot draws, with no layer whose plot is off and no viewport frame on one, the plot style table of the page setup (or
  `plot_style`: `monochrome.ctb`, `grayscale.ctb`, another table, `none`) and white paper. A sheet whose viewport frames are on
  Defpoints shows the frames by default and not with `plot_preview`, and a preview with `monochrome.ctb` has no coloured pixel.
  New public members: `CadRenderOptions.PlotPreview` and `CadRenderOptions.PlotStyle`.

- **FIXED.** A plot leaves out what a layer's Plot flag leaves out, as AutoCAD 2021's does (probed with accoreconsole and -PLOT to a
  PDF): PLOT, EXPORTPDF, PUBLISH and the MCP `plot_pdf` drew the line of a layer set to plot nothing, and a grey frame round every
  viewport placed on such a layer. An INSERT on a layer whose Plot is off plots nothing of its block, the entities of the block on
  a plottable layer too (a block of three lines on layers 0, PL and NP inserted on NP: none plotted; inserted on PL: those on 0 and
  PL, not the one on NP); Defpoints never plots, whatever its flag (AutoCAD refuses a drawing that gives it one of on); a layer of
  an external reference is read from the reference's own drawing where the drawing showing it has no record of it. A viewport on
  such a layer still shows its model space, only its frame is left out (new public member `DisplayViewport2.IsFrameNotPlotted`).

- **NEW.** MCP `edit_viewport(handle, frame=, center=, scale=, freeze_layers=, thaw_layers=, locked=, layout=)` changes a viewport
  of a layout in place, in one undo step, where the only way was to erase the viewport and add it again. A `frame` stretches it as
  the grips and AutoCAD's STRETCH do: the scale kept and the model standing still on the sheet, so that trimming the right edge
  of a viewport 200 wide at 1:10 from 210 to 190 leaves model x 500 at sheet x 110 and stops the neighbour showing; `center` and
  `scale` given in the same call win. A locked viewport keeps its view (`center` and `scale` are refused unless `locked` is false
  in the same call) while its frame and layers may change, as AutoCAD 2021 lets a locked viewport be stretched with its scale kept
  (the app's own grips refuse a locked viewport). Refused with `--read-only`.

- **NEW.** MCP `plot_pdf` and `publish_pdf` take `plot_style`: `monochrome.ctb`, `grayscale.ctb`, another table of the drawing's
  plot style folder, or `none`, for that output only (the page setups and the drawing are not changed, nothing to undo,
  lineweights kept). A drawing with a red layer (colour 1) and a line of a direct colour 3 plotted with `monochrome.ctb` has
  every stroke black, with `grayscale.ctb` greys of 76 and 150 out of 255, where a black and white set took `set_layer` to
  every layer and still missed the direct colours. `publish_pdf` takes it for the whole call and for a sheet of its own; a
  name the drawing has not is refused with the names there are. New public member: the overload of `CadPlot.WritePdf` with
  `plotStyle`.

- **FIXED.** Ribbon buttons that AutoCAD 2021 runs transparently no longer cancel the running command: View › Navigate (Extents, Window, Previous, Pan, Zoom In, Zoom Out) now run transparently inside the active command (or answer ZOOM's own prompt; Window, Previous, Zoom In and Zoom Out still end a text prompt such as TEXT's "Enter text:"), Quick Calculator, Tool Palettes and Design Center run transparently (`'QUICKCALC`, `'TOOLPALETTES`, `'ADCENTER`) while a command waits (toggling directly at a text prompt and running their normal command when idle), and View › Palettes › External References toggles without cancelling outside the Block Editor (refused inside the Block Editor).

- **FIXED.** `IMAGEFRAME`, `XCLIPFRAME` and `WIPEOUTFRAME` now update live in the System Variables window when set with no prompt (through `Editor.SetVariable`, as Remote, MCP and plugins set them); the window kept the old value until another refresh, as their edits record a table change. Typed, by command and by undo they already updated.

- **FIXED.** Angle and point system variables (`ANGBASE`, `SNAPANG`, `INSBASE`, `LIMMIN`, `LIMMAX`, `SNAPBASE`, `SNAPUNIT`, `GRIDUNIT`, and others) now fill the System Variables value box with full round-trip precision while keeping SETVAR's rounded text in the list column, so editing one coordinate or angle part no longer rounds the untouched parts.

- **FIXED.** Ctrl+C, Ctrl+X and Ctrl+V in the MTEXT editor and Ctrl+C in the System Variables window now tell the user "The clipboard is in use by another program: try again." (on the command line and in the System Variables status line, respectively) when another program keeps the Windows clipboard, and a failed Ctrl+X in the MTEXT editor keeps the selected text instead of deleting it.

- **FIXED.** `MLINE` cancelled before making a multiline (Esc at the start or next-point prompt, or Enter after one point) in a drawing with no multiline style leaves the drawing unchanged and adds no undo step, and a finished `MLINE` adds `STANDARD` and the multiline in one undo step; it added `STANDARD` at the start of the command.

- **FIXED.** `MLSTYLE` cancelled or closed with no change (Cancel or unchanged OK in the Multiline Style dialog, or Esc or `<exit>` in typed `MLSTYLE`) in a drawing with no multiline style leaves the drawing unchanged and adds no undo step; it added `STANDARD` before showing the dialog or prompt.

- **FIXED.** AutoLISP `entmod` of a linear, aligned, radius, diameter or jogged radius `DIMENSION` to a zero measurement (`14` equal to `13`, or chord point `15` on the centre `10`) returns the list, writes `0.0` to group `42` and draws the dimension reading `0` (`R0`, `%%c0`), as AutoCAD 2021 does; it gave `nil` and restored the old groups. An associative radius or diameter dimension put on its centre is let go of its circle so that it keeps reading 0 (AutoCAD 2021 keeps it tied); a SCALE of such a dimension alone, or an `entmod` to another radius, leaves it tied and fitted back to its circle, as before.

- **FIXED.** AutoLISP `entmod` of a `DIMENSION` that shares its `*D` picture block with another dimension no longer leaves an empty orphan `*D` block in the block table when the edit is refused, and gives the edited dimension a populated `*D` block of its own without overwriting the shared picture when the edit succeeds.

- **FIXED.** MOVE, COPY, ROTATE, SCALE, MIRROR, ALIGN, ARRAY, the Move, Rotate, Scale and Mirror modes of a grip and
  the block INSERT drag texts as their words, as AutoCAD 2021 does: a TEXT or an attribute in a SHX font as its
  strokes, one in a TrueType font as its filled letters, an MTEXT with each run in its own colour, and the words of a
  dimension or a table the same. They dragged a text as the rectangle of its box. A text under 5 pixels high on the
  screen (a text 2.5 high in a block inserted at 100 is 250 high) is still dragged as its box, and so are the smaller
  texts of objects that hold more than 1 500 outlines of letters (about 90 texts of a dozen letters): the biggest get
  the letters first, so that the drag keeps up with the cursor. Texts laid over one another stay filled, and a block
  far from the origin is no longer collapsed, nor does a drag drift off the cursor when the view is panned. The copies
  are now made into geometry once and each move of the cursor draws that under the move, a line still one pixel wide
  however far it is scaled.

- **NEW.** HELP and F1, as AutoCAD 2021's: HELP opens the guide in the browser, at the index of
  `https://nguyenthanguth.github.io/opencad2d/guides/presenter/`, and F1 does the same. While a command runs, F1 and the
  transparent `'HELP` open the page that tells about that command, and the command goes on with its prompt as it was: with
  MATCHPROP running F1 opens `editing.html#matchprop`, with LINE waiting at `Specify next point or [Undo]:` it opens the
  table of the commands and the prompt is the same after. F1 works at a prompt for text too. A command the guides have no page
  for opens the index. The page of each command comes from the guides, not from a list kept by hand: the first heading of
  `editing.md`, `plot.md`, `sheet-sets.md` or `sheet-sets-dialogs.md` that names the command (40 of the 397 commands have a
  heading of their own, 326 open the table of the commands and 31, HELP among them, the index), and a test fails when a
  heading is renamed. HELP is the 397th command, and F1 the 26th default key; a settings file
  that lists the default keys it has seen gets F1 once, if no key of its own is bound to HELP.

- **NEW.** Remote: the app lists what it can do. The `hello` answer carries `features`, one word for each ability added since
  the first words of the protocol, and `CadApplication.Features` gives them as a read-only list of words, empty for an app of an
  older version that sends none. A program or the MCP server that wants a newer operation looks for its word and uses the older
  requests where it is not there; the protocol stays at version 1, so an old client and a new app, or a new client and an old app,
  go on working for what they share. The words so far are `objectsShallow` and `block` (below) and `ignoreSelection` (the flag of
  the `command` request below); the operations that follow add theirs. The MCP server keeps the list on its session.

- **NEW.** Remote: objects and blocks are read without the blocks they place. `drawing.GetObjectsByHandle(handles)` (the request
  `objectsShallow`, 500 handles to a request, the call asks as many as the handles need) reads objects by handle with each named
  block an INSERT places held to its attribute definitions, and reads a viewport as any other object; the answer for one INSERT is
  6 724 bytes whether its block holds 20 lines, 2 000 or 20 000, where `GetObject` answered 9 085, 254 467 and 2 540 635. Still
  carried whole: an anonymous block an INSERT places (the `*U` of an associative array or a dynamic block) and a dynamic block's
  definition, so that a dynamic INSERT written back stays dynamic, with the named blocks they insert held to their attribute
  definitions in turn (an array of an INSERT of a block of 2 000 lines is as long as one of 20), and more than 100 000 objects in them
  refuse the read; what other objects bring (a multileader's or a table's blocks, a dimension's arrowheads) comes as always. An INSERT read
  this way goes back only into a drawing that has its block: a commit that puts it into one that has not is refused in words, with
  nothing applied (read it with `GetObject`, which brings the whole block). `drawing.GetBlock(name, skip, take)` (the request
  `block`) reads a block a page of up to 500 entities at a time, with all its attribute definitions and the number of the others in
  `CadRemoteBlockPage.Total`. The edit request `commit` takes a `shallow` member that leaves the blocks out of the objects it
  answers with, which the MCP server sets, and `stubs`, the blocks the client read as attribute definitions alone. The app announces
  the words `objectsShallow` and `block` in `Features`.

- **FIXED.** MCP, attached to an app: `get_entity`, `list_properties`, `get_attributes`, `move`, `rotate`, `scale` and
  `set_properties` of an INSERT, and the answer of an edit, no longer carry the whole definition of its block and of the blocks it
  inserts, so a drawing whose INSERTs place large nested blocks no longer fails with an out-of-memory answer or one over the
  channel's 512 MiB; a viewport is read by its handle and no longer by a copy of the whole database; `get_block` reads one page of
  500 from the app, and `get_attributes`, `insert_block_with_attributes` and `define_block` read the one block they name, no longer
  every block of the drawing with its objects. Against an app of an older version the tools read as before, and where that fails
  for the size of the answer they say that the app is older than the server and to update OpenCAD2D.

- **NEW.** Remote: the app draws, plots and copies its own drawing for a program outside it, so the drawing no longer has to
  cross the pipe for it. `CadRemoteDocument` gains `RenderPng`, `ExportSvg`, `PlotPdf`, `PublishPdf`, `SaveCopy`, `Audit`,
  `Timings` and `ExportToFile`, announced as the features `renderPng`, `exportSvg`, `plotPdf`, `publishPdf`, `saveCopy`, `audit`,
  `timings` and `exportPath` (the requests of the same names, and `path` on `export`). `PlotStyle` on the plot requests and `PlotPreview` and `PlotStyle` on the picture request carry the MCP `plot_style` and `plot_preview` to the app (the feature `plotStyle`), which finds a table name in its own plot style folder and refuses one it has not. The drawing is read as it stands, the changes
  not saved included, and nothing in it changes: no undo step, not modified, the file never written. A host with a window (the app, the
  test server) draws through the new `ICadRemoteOutput`, and a host that leaves it out refuses a picture, an SVG or a plot with
  "This OpenCAD2D cannot draw from outside". The pictures are made by one new class, `CadOutputJobs`, which the MCP server uses
  for a drawing file too, so the app's picture of a 200 by 100 mm plate and the file's are the same pixels. `export` with a `path` writes the text to a
  `.json` file in the app, and the answer is the path and the bytes. A request that writes a file refuses the file of the drawing, in any
  spelling of its name (a short 8.3 name too), and the file of another drawing open in the app.

- **CHANGED.** Remote: an `export` with no `path` answers a text of 64 MiB or less, counted in UTF-8 bytes; over that it is refused in
  words that name `path` (and `export_to_file` for the MCP server), where it was sent whatever its size up to the 512 MiB of the pipe.
  A reply with a picture is held to 64 MiB too.

- **FIXED.** `audit` of a drawing no longer erases an entity: `DxfDatabase.Audit(false)` of GeometryHelper erased an entity with a
  coordinate that is not a number (`NaN`) from the drawing it audited, with no undo step, though it fixes nothing. It does so only with
  fix true now (GeometryHelper `0642bbec`), so the MCP `audit` and the Remote `Audit()`, which check the app's own drawing, leave it as it is.

- **NEW.** MCP: `render_png`, `plot_pdf`, `publish_pdf`, `export_svg`, `save_as`, `dump_drawing`, `compare_drawings`, `audit`,
  `export_to_file` and the `render` and `regen` of `timings` work on the app's own drawing and send no copy of it, where they asked the
  app for the whole drawing before (the `database` request, 765 to 892 MB on the 55 MB DWG of the large-drawing report, over what the
  pipe takes). On that drawing, attached to an app with no window, `render_png` at 800 pixels answers in 9.9 s the first time
  (the model's display is built then; the file backend takes 10.1 s) and in 0.3 s after, `export_svg` in 4.2 s, `audit` in 3.3 s,
  `dump_drawing` of an 801 MB DXF in 1.7 s; `render_png` failed with an out-of-memory error at an 8 GB cap before. An app of an older
  version, or a host that cannot draw, is asked for the copy as before, and a copy too large for the pipe now ends with "This app is
  older than the MCP server: update OpenCAD2D to use this tool on a large drawing." The app's window does not answer for as long as the
  app takes to draw. `timings` in an app times `regen` and `render` in the app, the request and the picture not in the time.

- **FIXED.** MCP: `copy` works on a drawing attached to the app, where it failed with `The command did not take the objects.
  The command line said: Command: COPY | 1 found | ...` whether it was given one handle or three. The typed COPY took the object the
  user had selected in the app (PICKFIRST) as its objects, waited at the base point and refused the handles; with `COPYMODE` 1 it
  also ended before its last Enter. `copy` no longer types COPY: it makes the copies with the drawing's own edit, one undo step for
  all the displacements, writes nothing on the command line, leaves the user's selection selected, and gives the handles of the
  copies (those of the first displacement first). `COPYMODE` does not apply to it; the tool says so. It is the same on a file.
  The tools whose command takes the objects selected before it (`mirror`, `explode`, `join`, `stretch`, `trim` and `extend` in
  Standard mode, the arrays, `set_draw_order`) had the same fault with something selected in the app: `stretch` moved the user's
  object whole and ended before its window, `trim` and `extend` took it as the cutting or boundary edges. Every command a tool types
  now starts with no selection implied and leaves the selection as it was. With an app of an older version, which cannot be asked
  that, those tools refuse while something is selected (`Deselect the objects selected in the app (Esc), or update the app.`);
  `offset`, `fillet`, `chamfer`, `break_at` and `lengthen` never took the selection and are typed as before. `copy` also works
  on a viewport and on an object of a layout that is not the one shown.

- **NEW.** Remote: `drawing.Copy(objects, displacements)` copies objects once for each displacement in one commit (one undo step,
  `REMOTE`) and gives the copies, those of the first displacement first. The `command` request takes `ignoreSelection: true`, which
  starts the command typed with none of the user's selection implied and leaves that selection as it was; the app announces it as
  the feature `ignoreSelection`.

- **FIXED.** A copy while another program holds the Windows clipboard says so, where it used to be given up without a word
  (CUTCLIP even erased the objects). Copy in the text window (F2), Copy and Copy History of the command line menu, Copy Full File Path and Copy Hyperlink of the shortcut menus, Copy
  MCP Config (MCPCONFIG) and Copy of the character map try again 5 times, 20 ms apart (under a quarter of a second), and where the
  clipboard stays in use write "The clipboard is in use by another program: try again." on the command line (the character map
  in its own message line) and copy nothing; MCPCONFIG no longer says "MCP config copied" then, and the character map no longer
  says "Copied". CUTCLIP and COPYCLIP, which went on to erase the objects after a copy the clipboard had refused, now stop with
  "The objects could not be copied to the Clipboard: The clipboard is in use by another program: try again." and keep them.

- **NEW.** MCP: an agent reads the guide through the server itself, with no network. The guide (`docs/presenter/mcp.md`) is
  built into `OpenCAD2D.Mcp.exe`, so it is the guide of the version installed. The tool `help` with no topic lists the topics
  (`overview` and one for each of the 10 `##` headings: 11 topics), `help(topic="registering-it")` gives that section and no other, and an
  unknown topic is refused with the list of ids. It needs no drawing and a `--read-only` server runs it. The same text is the
  resource `opencad2d://guide` and one `opencad2d://guide/<id>` for each topic, and the server's instructions point at both.

- **NEW.** `MCP_README.md` beside `OpenCAD2D.Mcp.exe`, in the setup and in the build output of the server: what the server is,
  its five arguments, two `mcpServers` blocks (`--attach` for the running app, `--file` for a drawing), the Copy MCP Config
  button, the `help` tool and the link to the guide on the web. `check-mcp-publish.py` fails a publish folder without it.

- **FIXED.** Explorer could show two `plan.bak` rows and no `plan.dwg` after a second save, until it was refreshed with F5; the
  files on the disk were right. A save still puts the new file in place in one step and keeps the old one as the .bak, and
  now tells the Windows shell that the folder changed, so an Explorer window beside the drawing shows `plan.dwg` and
  `plan.bak` at once. A machine where the shell cannot be told saves as before.

- **FIXED.** Esc during MLEADER in a drawing with no multileader style no longer adds Standard or leaves an undo step.

## 2.3.0 (2026-12-02)

- **FIXED.** View > Model Viewports > Restore runs `-VPORTS Toggle`, as AutoCAD 2021's `^C^C_-vports _T` does, and asks for no
  name: with Three: Right picked it goes to one viewport, and a second press brings the three back. It ran `-VPORTS Restore`,
  which waited for the name of a saved configuration and left the three tiles as they were.
- **FIXED.** On a layout tab the Viewport Configuration split, Named, Join and Restore of Model Viewports are off, as AutoCAD's
  model-space-only controls are, and on again in Model. They stayed on, and Two: Vertical on Layout1 ended at MVIEW's "Specify
  corner of viewport" and made one viewport of the sheet.
- **FIXED.** U gives the UCS icon back as AutoCAD 2021's does: each UCSICON ON, OFF, ORigin and Noorigin that changes the icon
  (and the UCS Icon toggle of View, which runs it, and the two icon boxes of UCSMAN's Settings tab at OK) is one undo step,
  and REDO puts it again, and the drawing is marked modified, as AutoCAD's. The icon state is still not kept in the file,
  as before. After the toggle U said "Everything has been undone" and the icon stayed off.
- **FIXED.** View > Named Views > New View shows the New View dialog alone, as AutoCAD's NEWVIEW does: the View Manager closes
  with it, after OK (the view is kept) or Cancel, and after the Define window too. The manager stayed open behind it and had to
  be closed by hand.
- **FIXED.** Run Script (Manage) and `'SCRIPT` run inside the command waiting at a prompt that takes no text, as AutoCAD's
  `'_script` does: LINE 0,500 then Run Script asks for the file, and the lines of the file answer LINE's next point. The button
  ended the LINE with `*Cancel*`. A SCRIPT called inside a script replaces it, as AutoCAD's does, and a chain of more than 100
  scripts, a script that calls itself among them, stops with "Script stopped: more than 100 scripts, one calling the next."
  Before, a script that called itself nested without end and closed the app with a stack overflow.
- **FIXED.** Close Selected Drawings and Close All Other Drawings of the DRAWINGS list, answered Save, no longer change the
  drawing shown. With a.dxf to d.dxf open, d.dxf shown and b.dxf and c.dxf changed, Close Selected on b and c saved them and
  showed a.dxf; each save shows its drawing and nothing brought d.dxf back. The drawing shown is shown again after the saves,
  whether they all succeeded or one failed (then none is closed, as before).
- **FIXED.** The application menu has Drawing Utilities, as AutoCAD 2021's: Drawing Properties (DWGPROPS), Units (UNITS), Audit
  (AUDIT), Status (STATUS), Purge (PURGE), Recover (RECOVER) and Open the Drawing Recovery Manager (DRAWINGRECOVERY); and New and
  Open list Sheet Set (NEWSHEETSET, OPENSHEETSET) after Drawing. They are grey with no drawing open.
- **FIXED.** New > Drawing, Open > Drawing (and the Open button of the quick access bar), Save As > Drawing Template and the keys
  Ctrl+O, Ctrl+Shift+N (and the start screen's New from template) and Ctrl+Shift+S end the command running first, as AutoCAD's
  `^C^C` macros do; with a LINE waiting at its next point, Select Template, the Open dialog and Save Drawing As each showed with the
  LINE still going.
- **FIXED.** The Redo button of the quick access bar is grey until a step has been undone, and Redo (the button or Ctrl+Y) with
  nothing to redo no longer ends a running command: a LINE at its next point was cancelled and then "Nothing to redo" said. That
  holds too after an undo once the LINE has drawn a segment: ending it would make a step that forgets the step undone, so Redo is
  grey and leaves the LINE alone.
- **FIXED.** Recent Documents lists files opened within one tick of the clock in the order they were opened, the last on top; they
  were listed by name (f11.dxf below f10.dxf after twelve files opened in a row).
- **FIXED.** The New buttons (the quick access bar's, the start screen's) say what they run: a drawing from the default template
  (QNEW), not "an empty drawing (NEW)"; the guide and the doc of Ctrl+N say that AutoCAD's own Ctrl+N is NEW, which here is
  Ctrl+Shift+N. The doc of the application menu now says that entries without a command here are left out, not shown grey.
- **FIXED.** Annotate > Annotation Scaling: the split reads and runs what was picked, as AutoCAD's does. After the second item was
  picked the button still read "Add Current Scale" while it ran AIOBJECTSCALEREMOVE, so a press meant to add took the scale off
  the objects. The item is now "Delete Current Scale", AutoCAD's word, and the button reads it and runs it until Add Current
  Scale is picked again.
- **FIXED.** Annotate > Text: after Single Line is picked from the Multiline Text split, the button reads "Single Line" and runs TEXT, as
  AutoCAD's Annotate tab does (it read "Multiline Text" and ran TEXT). Home's Text split keeps its label, as AutoCAD's does.
- **FIXED.** The text height is the drawing's `$TEXTSIZE`, for every host, as AutoCAD's is. TEXT and MTEXT offered a height the
  session kept apart from the drawing (one the Annotate > Text > Text Height box set, or Global settings gave), so the box did
  not set the drawing's TEXTSIZE, U did not take a height back, `(getvar "TEXTSIZE")` and the TEXT prompt could disagree with
  the drawing (TEXTSIZE 40 then U left both at 40 while the drawing held 2.5), and TEXTSIZE 2.5 typed in a drawing of 0.2 wrote
  nothing when 2.5 was the height TEXT had last offered. TEXT, MTEXT, ATTDEF and FIELD now offer the drawing's TEXTSIZE, a
  height typed in them sets it, and TEXTSIZE typed is compared with the drawing's own value.
- **CHANGED.** The Text Height box of Annotate > Text reads the drawing's TEXTSIZE (so it shows the drawing's height on open and
  follows TEXTSIZE typed, undone, redone and the drawing shown) and writes it as one undo step, saved with the drawing, only
  where the height differs: Enter on a box left as it was writes nothing, so 2.55555 is not rounded to the 2.5556 shown. It
  changes nothing while a command runs, as the edit would join the command's undo step. The text height of Global settings is
  now the TEXTSIZE of a new drawing made from the built-in metric template, not a height given to every drawing open.
- **FIXED.** The launchers of the Text, Dimensions, Leaders and Tables panels of Annotate and of Reference on Insert are off with no
  drawing open, as every other button of the tab is; they were on and did nothing.
- **FIXED.** DIMARC asked "Specify arc length dimension location, or or [Mtext/Text/Angle/Partial/Leader]:"; it asks "Specify arc length
  dimension location, or [Mtext/Text/Angle/Partial/Leader]:", as AutoCAD 2021 does.
- **CHANGED.** `CadDimStyleEditor.Override` with no dimension among the handles no longer refuses ("Select the dimensions to override
  first..."): it writes the variables into the drawing's dimension variables as overrides of the current style, which the dimensions
  drawn next take (the style itself is kept). With dimensions it writes into them as before.
- **FIXED.** Work sent from another program (Remote, MCP, a Python tool) while a style dialog, BATTMAN or FIND is open used to join the
  dialog's undo step. It is now refused as it is while a DCL dialog is up: "OpenCAD2D is busy: a dialog is open in the app. Close it and
  try again."
- **FIXED.** Override in the Dimension Style Manager with no dimension selected opens on the values in force, overrides included, so that
  a second Override shows DIMTXT 7 and typing the style's 2.5 back removes the override; only dimensions of the selection count (three
  lines selected is the overrides of the current style, not a refusal).
- **FIXED.** The style dialogs, BATTMAN and FIND were an undo step for each button pressed in them: the Text Style dialog's New, Apply, Set
  current and Apply were 4 steps of STYLE, the Multileader and Table Style managers 2 each, BATTMAN's Apply then OK 2, and every Replace of
  FIND a step. Each dialog is now one undo step, as AutoCAD's U takes back a dialog command whole; Apply followed by Cancel keeps what was
  applied, still as that one step. An edit refused inside a dialog is taken back alone.
- **FIXED.** New in the Multileader Style Manager and the Table Style dialog added the style before its Modify dialog was shown, and Cancel
  there kept it. The style is added when that dialog is closed with OK, with the settings made there, as one step; Cancel adds none.
- **FIXED.** Override in the Dimension Style Manager refused to work with no dimension selected. It now sets overrides of the current
  style, as AutoCAD's does: the dimension variables of the drawing take the changes (the style is kept), the dimensions drawn next take
  them, the Manager lists `<style overrides>` under the current style while the header differs from it, and making a style current says
  "Setting another style current will discard your style overrides." first. With dimensions selected, OK still writes the overrides into
  them.
- **FIXED.** Find and Replace: Replace All with nothing to replace no longer leaves an empty undo step; Replace changes one match at a time
  and goes on from after the words it put in, so that XX replaced by XXY is not replaced again in the same text.
- **FIXED.** A style name the drawing refuses (Text Style, New "a<b") no longer shows .NET's "Parameter name: value" under the message.
- **FIXED.** The Width factor of a text style takes 0.01 to 100 as AutoCAD does ("Invalid Width Factor, please enter a new value." beyond
  it; it took 0.005 and 1000). A text height of nought or less in the Enhanced Attribute Editor is refused in the dialog's foot, not on the
  command line, and in it and in the Block Attribute Manager's Edit Attribute with AutoCAD's words, "Text height must be set to a positive
  value."
- **FIXED.** An ellipse, an elliptical arc, a point, an xline, a ray, a 2D solid, a leader, a multileader and a wipeout have grips,
  as in AutoCAD 2021, and can be grip-edited in all five modes (Stretch, Move, Rotate, Scale, Mirror), each edit one undo
  step and Esc leaving the drawing as it was. An ellipse has its centre and the ends of its axes (an arc also its start and end):
  the grip at (200, 0) of the ellipse (0, 0) to (200, 0), the other axis 50, dragged to (250, 0) makes the major radius 150,
  the centre staying. A point has one grip; an xline has its base point and a grip each side of it that turns it; a ray its
  start and one that turns it; a solid a grip on each corner; a leader on each vertex; a wipeout on each corner of its
  polygon; a multileader on each leader line's vertices, its landing, the end of the landing and the words. Before, none of
  them had a grip, so a point or an xline could be changed only by MOVE and ROTATE and an ellipse's axes only by redrawing it.
  The hover menus of the multileader's landing (Lengthen Landing, Add Leader, Remove Leader) are not built.
- **FIXED.** The right-click Default menu's Convert PS to MS / Convert MS to PS is grey, "Not built yet.", as SteeringWheels is.
  It started CHSPACE and moved objects between the spaces; AutoCAD's item runs SPACETRANS, which converts a length between
  model and paper units and which is not built.
- **FIXED.** The annotation scale list of the Model tab held 1:1 alone in every new drawing (NEW, the shipped `OpenCAD2D-mm.dwt`, a
  DXF read with no ACAD_SCALELIST), and `CANNOSCALE 1:50` was refused. A drawing now always has a list, as in AutoCAD 2021: the 17
  metric scales 1:1 to 100:1 (1:1, 1:2, 1:4, 1:5, 1:8, 1:10, 1:16, 1:20, 1:30, 1:40, 1:50, 1:100, 2:1, 4:1, 8:1, 10:1, 100:1), or
  1:1 and the 16 imperial ones where the header says MEASUREMENT 0, or has none and no metric INSUNITS (AutoCAD's console lists the
  imperial ones for a DXF with no MEASUREMENT; a DXF that leaves MEASUREMENT out but says INSUNITS 4, millimetres, or any metric unit,
  gets the metric list and keeps MEASUREMENT 0), written into the file as ACAD_SCALELIST. A drawing of R2007 or later always has a
  list, whether it is a DXF or a DWG and whoever opens it (the window, the MCP server, CadRender, a plugin); a drawing of R2000 or
  R2004 cannot hold one and keeps its annotation scale 1:1. -SCALELISTEDIT Reset gives the same list. A drawing, a DXF or a
  template that has a list keeps it.
- **FIXED.** ORTHO and POLAR could both be on. F8, F10, the status bar buttons and the ORTHO command now turn the other off, as
  AutoCAD's Ctrl+O and Ctrl+U do (AUTOSNAP 63 to 55 with ORTHOMODE 1); a typed ORTHOMODE or AUTOSNAP leaves the other on, as AutoCAD.
  A typed SNAPMODE, like the other typed variables, writes no `<Snap on>` line.
- **FIXED.** F3, F7 to F12 and the status bar buttons write AutoCAD's line on the command line, `<Grid on>`, `<Snap off>`,
  `<Ortho on>`, `<Polar on>`, `<Osnap on>`, `<Object Snap Tracking on>`, `<Dynamic Input off>`, and the buttons GRID, SNAP, ORTHO,
  POLAR, OTRACK and OSNAP have tooltips naming the setting, its variable and its key ("Display grid (GRIDMODE, F7)").
- **FIXED.** A scale the drawing's list does not hold, typed for CANNOSCALE, wrote the library's exception text ("Parameter name:
  value"); it now writes `Cannot set CANNOSCALE to that value.` and `*Invalid*`, as AutoCAD does.
- **FIXED.** Properties shows and sets the rows of a point (Position X, Y and Z), a 2D solid (Current vertex, Vertex X, Y and Z), an
  xline and a ray (Basepoint, Second point, Direction vector), a leader (Dim style, Type, Arrow, Arrow size) and a table (Table
  style, Table width, Table height); a spline (Control points, Fit points, Degree, Length, Method, Closed), a wipeout (Vertices,
  Frame, Show clipped) and the Direction, Rows and Columns of a table are read only. Each was General alone before, a point's
  position the one thing the palette could not give. An attribute definition has its Tag, Prompt, Invisible and Constant, and a
  text its Style, Width factor and Obliquing, each one undo step through the palette's own commit path; a circle reads its Area, a
  line Delta X, Y and Z and an arc its Total angle and Area. A second point put on the base point, a direction of no length and a
  tag with a space are refused in words. The editing guide no longer says every kind has its rows.
- **FIXED.** With nothing selected, Properties' Annotation scale is a list of the drawing's scales that sets CANNOSCALE, and UCS icon
  On and UCS icon at origin are Yes/No lists that set the icon as UCSICON does; before, each looked editable and refused every
  value. UCS icon On and at origin now read the icon the canvas draws, in model space and in a layout alike (they read the sheet viewport's flags before, which the canvas does not use). Plot style table is read
  only.
- **FIXED.** The Layer manager acts on every chosen layer, as AutoCAD's Layer Properties Manager does: a click on the bulb, sun, lock
  or printer of a chosen row, and a change of its colour, linetype, lineweight, transparency or plot style, reach all chosen
  layers as one undo step, and Delete Layer deletes every chosen layer it can, saying why it kept the others. Before, only the row
  clicked changed and only the focused layer was deleted.
- **CHANGED.** An annotative object's scales row in Properties is "Annotative scale", as AutoCAD names it for an object ("Annotation
  scale" is the row of no selection and of a viewport), and for a text and an MTEXT it stands in the Text group beside Annotative.
  The editor's refusal of a value typed there carries the new label.

- **NEW.** The MCP tool `publish_pdf(path, sheets, overwrite)` writes several sheets to one PDF of a page each, in the order given,
  as PUBLISH to a multi-sheet PDF does. Each sheet takes what `plot_pdf` takes (`layout`, `box`, `paper`, `scale`, `fit`), and
  several sheets may be of one space: the seven frames KT-01 to KT-07 drawn side by side in one model space are one PDF of seven
  pages at 1:100 on A3, each page holding only its own frame's lines and words. It uses the sheet list and the PDF writer of the
  PUBLISH command, not a second plot path. Every sheet is checked before any file or folder is made; a sheet that is wrong
  refuses the whole call and names it (`Sheet 3: the drawing has no layout named ...`). It answers the file and, for each page,
  the layout, the sheet in millimetres, the scale and the part of the drawing on it. It is written last in a plan and refused
  with `--read-only`, as `plot_pdf` is, and an attached server plots the app's drawing as it stands in its own process.
- **NEW.** The MCP tools `render_png` and `export_svg` take `background`: `white`, the default and exactly as before (colour 7
  drawn black, as on paper), or `dark`, the app canvas's own black ground with colour 7 drawn white as the canvas shows it, so
  that colour 2 (yellow) and colour 9 (light grey) read. Any other word is refused in words. `CadRenderOptions.Background` was
  there already; the tools now reach it.
- **NEW.** The MCP tools `render_png` and `export_svg` take `text`: `canvas`, the default and as before, draws a text under 5 pixels
  high as a solid bar, as the app's canvas does; `full` draws every text in its letters however small (a note 150 mm high on a
  drawing 64 m across at 1 800 pixels, 4.2 pixels a line, is a bar by default and its letters with `full`). New
  `CadRenderOptions.EveryTextInLetters` and `CanvasOptions.EveryTextInLetters` (off by default; the app's canvas is not changed).
- **NEW.** A Copy MCP Config button in the Manage tab (Applications, after Run Script) and the command MCPCONFIG, OpenCAD2D's own: they put on
  the clipboard the `mcpServers` settings an AI client needs to drive the running app, the full path of the
  `OpenCAD2D.Mcp.exe` beside `OpenCAD2D.exe` with `--attach`, and say `MCP config copied: paste it into your MCP client's
  settings (mcpServers).` on the command line. It works with no drawing open, and says so and copies nothing where the server
  is not beside the app. Colour icon `GhIconMcpConfig` (sheet, clip, plug).
- **FIXED.** A new drawing's Model plots the display fitted to the sheet, as the Model of AutoCAD's acadiso.dwt does, not at 25.4 millimetres to the
  unit. The template gave Model the library's paper in inches and a scale of 1:1, so PLOT opened on Custom 25.4 mm = 1 unit and
  EXPORTPDF wrote a PDF with the same scale and no warning: a room 4000 by 3000 millimetres showed 16 by 11 units on the A3
  sheet. Model now has the same ISO A3 in millimetres and margins of 5 as Layout1, Display, Fit to paper, lineweights and plot styles (a scale of 287 / 3000 = 0.0957 for that
  view). It is the Model of NEW, QNEW, the sheet set template, WBLOCK and the MCP's new drawings; a drawing opened from a
  file is left as it is.
- **FIXED.** A page setup is kept to the kind of space it was made in, as AutoCAD keeps it. The Page Setup Manager, its New…
  Start with list and the Plot dialog's Page setup list showed the page setups of both kinds, and Set Current put a model
  space page setup on a layout (its plot area became Extents) or a paper space one on Model. They now list the kind of the
  space only, Set Current says `Cannot use paper space setup in model space.` or `Cannot use model tab setup in paper space.`,
  and -PLOT says the same for a name typed at `Enter a page setup name <>:` and asks again. A page setup an older version made
  in Model has no model flag and is offered in the layouts, as AutoCAD would read it. Publish's sheets are kept to it too: a sheet's
  Page Setup list and Import Page Setups for Publishing list the page setups of the sheet's kind and choosing the other kind is
  refused with the same words (`CadPublishList.ImportablePageSetups` takes the sheet).
- **FIXED.** A page setup made in Model is saved as one of model space (flag 1024 of group 70), and Import Page Setups keeps
  the kind of the page setup it copies; both were saved as paper space ones, which AutoCAD refuses in the Model tab.
  `CadPlotSettings.SaveAsPageSetup` has an overload that takes `isModel` (needs GeometryHelper's new `DxfPlotSettings.ModelType`
  setter), and `PageSetupNames(document, space)` lists the page setups of a space's kind.
- **FIXED.** Command history kept (Global settings › Canvas and cursor) refuses a number outside 50 to 100 000 with "The value
  has to be from 50 to 100000.", as the other number rows do; it showed what was typed (0, -1) and kept 50.
- **FIXED.** Autosave every (Global settings › Save and export) takes 0 to 600 minutes as SAVETIME does, not 0 to 240; SAVETIME 600
  was cut to 240.
- **CHANGED.** The Export DWF item of Output › Export is greyed with a tooltip saying there is no DWF writer yet, use Export PDF;
  it was enabled and only answered "DWF files have no writer in the presenter: nothing was exported." EXPORTDWF typed still
  answers so.
- **FIXED.** The installed `OpenCAD2D.Mcp.exe` died at its start (`initialize: EOF`, `FileNotFoundException` for
  `System.Text.Json, Version=10.0.0.0`, and in the same way for `System.Diagnostics.DiagnosticSource, Version=10.0.0.0`) when the
  setup's runtime pack held a later-built 8.0 copy of one of them: the app's self-contained publish put the 8.0 files in the
  folder, and the server's publish (which needs `System.Text.Json` and `System.Text.Encodings.Web` 10.0.13 and
  `System.Diagnostics.DiagnosticSource` 10.0.14) copies a file only if it is newer than the one there. `OpenCAD2D.App` now names
  the three packages at those versions, so its publish takes the packages' files and the one folder holds one version both
  programs run on. The publish itself now fails, with the name of the file, when a file in the folder is of a lower assembly version
  than the server's `deps.json` asks for (any library, not only these three); a test compares the packages the server needs with
  the ones the app names and the runtime holds; and a step of the build workflow publishes the app and starts the server from the
  folder, `initialize` and `tools/list`, with a time limit (`tools/installer/check-mcp-publish.py`).
- **CHANGED.** `server_status` of a server started with no arguments (file mode, no drawing open), and every tool that finds no
  drawing, now say how to work on the drawing open in the OpenCAD2D app: start the server with `--attach`. The guide lists the
  five arguments and shows the `--attach` entry for a client's config.
- **NEW.** The MCP tool `add_attribute_definition` takes `justify` (the list of `add_text`: `left`, `center`, `right`, `middle`,
  `TL` to `BR`) and `rotation` (degrees, counter-clockwise), as ATTDEF does. With `justify`, `at` is the point the words stand
  about: `MC` at the centre of a circle holds `1`, `10` and `A1'` of each insert centred on it, with no offset worked out by
  hand, and the ATTRIB of an insert keeps the justification and the turn (a DXF written and read gives them back).
- **NEW.** The MCP tool `plot_pdf` takes `box`, `[minX, minY, maxX, maxY]`, a Window plot as AutoCAD's PLOT: only that window of
  the layout is plotted, at the `scale`, `fit` and `paper` given, centred on the sheet where the setup centres the plot (a space
  never set up does). Two frames of one model space plotted with their own boxes at 1:100 on A3 are two PDFs that hold each its
  own words. The corners may be given in either order, as `export_svg` takes them; a box that is not four numbers, or not wider
  and higher than 0.001 mm, is refused in words. An overload of `CadPlot.WritePdf` takes the window; the call of 2.2.0 is as it was.
- **NEW.** `get_entity` and `query_entities` give the justification and the alignment point of a TEXT, an ATTDEF or an ATTRIB that
  is not left-justified, and the turn of an ATTDEF or ATTRIB, so what `add_text` and `add_attribute_definition` set can be read back.
- **CHANGED.** The description of `run_plan`'s step arguments and its guide say that a reference `"$id.path"` works anywhere in the
  arguments, inside a list too (`"handles": ["$c1.handle", "$att1.handle"]`, `"handles": ["$l.handle"]` of `array_rectangular`):
  a circle and an attribute drawn, made a block and inserted take one plan and one undo step.
- **NEW.** `CLIP` and `ADJUST`, which the Clip and Adjust buttons of the Insert tab's Reference panel run as AutoCAD 2021's do. CLIP
  asks `Select Object to clip:` and hands the one object to XCLIP (a block or an external reference), IMAGECLIP (an image), PDFCLIP
  (a PDF underlay) or VPCLIP (a viewport), `The object is ineligible for clipping.` for any other; before, the button ran IMAGECLIP and refused a block
  reference or an underlay with `Object selected is not an image.` ADJUST asks `Select image or underlay:` and hands the selection
  to IMAGEADJUST (its dialog) or PDFADJUST; before, the button ran PDFADJUST and refused an image.
- **FIXED.** The frames split of the Insert tab ran IMAGEFRAME only, so Hide Frames left the frames of PDF underlays and of
  clipped references shown and plotted. It runs `FRAME` as AutoCAD's does, which now sets IMAGEFRAME, PDFFRAME and XCLIPFRAME
  together (`FRAME 0` makes the three 0) and reads 3 where they differ, the button then reading "Frames vary*".
- **FIXED.** `PDFFRAME`, `PDFOSNAP` and `FRAME` are one undo step each, as AutoCAD's: U puts `PDFOSNAP 0` back to 1 (before, it
  stayed 0 and U undid the step before). PDFFRAME and PDFOSNAP keep no copy of the drawing in the step; FRAME, which writes
  the drawing's IMAGEFRAME and XCLIPFRAME, does. `FRAME`, like PDFFRAME, is not saved with the drawing (the System Variables
  window says so), and on a drawing of R12 it is refused as IMAGEFRAME is.
- **FIXED.** The Attribute Display control of Insert › Block (Block ▾) follows the drawing's ATTMODE, reading Retain Attribute
  Display, Display All Attributes or Hide All Attributes, and runs `ATTDISP` with that setting; the button used to read Retain
  Attribute Display whatever ATTMODE was and, before a choice, ran a bare ATTDISP that left its prompt waiting.
- **FIXED.** The Create Block split of Insert › Block Definition reads Write Block after Write Block is chosen (it kept reading
  Create Block while running WBLOCK).
- **FIXED.** The launcher of Insert › Reference closes the External References palette where it is open, as AutoCAD's macro does
  (it only brought it forward).
- **CHANGED.** The lower line of the block gallery (Insert's and Home's) reads "Blocks from Libraries…", the words of AutoCAD 2021's ribbon
  (AcWindows resources), for "Blocks from Other Drawings…".
- **NEW.** `CadCommandSession.CanRunTransparent` tells a host whether a transparent command typed now (`'PAN`, `'ZOOM`) would run
  inside the command waiting: true at a prompt that takes no text, false at the Command prompt, at the text of TEXT and where a
  value is being set for a window. The ribbon's Zoom Extents, Pan, ID Point and Quick Calculator use it.
- **FIXED.** Zoom Extents of Home typed `ZOOM E` into the command that was running: at the `Enter text:` of TEXT it made a text
  whose words were `ZOOM E`, at ARC's second point it took E as the End option, and at the `Select objects:` of ERASE it said
  `*Invalid selection*` twice, and the view never zoomed. It now runs `'ZOOM` `E` inside the command, as AutoCAD's `'_zoom _e`
  does: the view zooms and the prompt is asked again ("Resuming ARC command."); at a prompt that takes no `'ZOOM` (the text of
  TEXT) the view zooms and the prompt stays unanswered.
- **FIXED.** Pan, ID Point and Quick Calculator of Home ended the command that was running (LINE's `*Cancel*`, the line lost).
  They now run inside it, as AutoCAD's `'_pan`, `'_id` and QuickCalc palette do, and LINE asks its next point again; at a prompt
  for text they still end it, as nothing runs transparent there. Layer Properties still ends the command: its Layer manager is a
  dialog, where AutoCAD's is a palette.
- **FIXED.** Multiple Points of Draw placed one point and stopped (a second point typed was `Unknown command "20,500"`);
  it now places points until Esc, as AutoCAD's `*^C^C_point` does.
- **FIXED.** The Measure button of Utilities ran Distance on a fresh window; it runs Quick, the first of its list, as AutoCAD
  2021's does, until another item is picked.
- **FIXED.** The Plot Style box of Properties said in its tooltip that it is greyed while the drawing is colour-dependent; it is
  always greyed, as the presenter keeps no plot style for new objects, and the tooltip now says so.
- **FIXED.** An MLEADER ended with Esc at its first prompt, in a drawing with no multileader style, left an undo step that made
  the Standard style (a following U answered `MLEADER` and changed nothing seen). The style is made once the first point is
  given, in the step of the leader. The multileader style box takes Standard from the style editor, as the table style box does.
- **NEW.** Four: Right and Four: Left in the View tab's Viewport Configuration list, tiled as AutoCAD 2021's ribbon tiles them
  (probed in accoreconsole with its own macro): the large tile three quarters wide on the left (Right) or the right (Left), the
  other three a quarter wide and a third high, the middle one current. `-VPORTS 4Right` and `-VPORTS 4Left` make them in one undo
  step (AutoCAD's own `-VPORTS 4` still makes four equal tiles and asks nothing more).
  The list's items now begin with `-VPORTS SI`, as AutoCAD's ribbon macro does, so each makes its configuration of the whole
  display (Two: Vertical from Four: Equal gives two tiles, not a split of the current one), the two one undo step; typed
  `-VPORTS 2`, `3` and `4` still split the current viewport.
- **NEW.** Each item of the Viewport Configuration list shows a 24-pixel picture of its tiles before its name, as AutoCAD 2021's
  list does: vector geometry, tiles filled #4A5361 with a pixel edge #C9D1DB.
- **FIXED.** Clicking from tile to tile of model space (VPORTS) changed their zooms: the canvas kept the zoom of the tile it
  left while it was laid over the next one, which has another shape, so each click scaled the height of the tile it came to
  (a tile 120 units high showed 60 after the click), and the label of the current tile turned `[Model]`. Each tile now keeps
  its own centre and height whichever is current, and every tile is labelled `[-][Top][2D Wireframe]`.
- **FIXED.** What is selected in one tile of model space (VPORTS) is now drawn selected, with its grips, in every tile, as in
  AutoCAD; the other tiles showed it in the active tile only. The other tiles take it from the canvas as it draws, with the same
  wait after a slow pass: a selection of 5 000 lines in a drawing of 100 000 costs the two other tiles 16 ms against 10 ms with
  nothing selected.
- **FIXED.** `run_many` with `workers` above 1 (or a `timeout`) from a Python tool whose module reads `setting("...")` at the top
  failed every item: the worker imports the tool again, where `setting` raised "works inside OpenCAD2D only", so the pool
  broke (`BrokenProcessPool`) or no worker became ready (`WorkerStartError`) and the real cause was only in the app's log. A worker
  now reads and sets the tool's settings over the channel it inherits (`[2.5, 5.0]` for `item * setting("textHeight")` over
  `[1, 2]`), and a tool folder imported by its path (a name with a dot, or one like a loaded module) that fails to import in a worker is the `error` of each item, with its own message and outside the `timeout` (a folder imported by name still breaks the pool on an import error).
- **FIXED.** An item of `run_many` run in a pool whose value the caller could not rebuild reported `seconds == 0.0`; it keeps
  the time it ran, as it does with a `timeout`.
- **FIXED.** The Python guide named the namespaces `GeometryHelper.Cad` and `GeometryHelper.Cad.Remote` (now `OpenCAD2D` and
  `OpenCAD2D.Remote`) and the stubs' member count was 19 547 (now 19 552); the PyStubs tests check the guide's numbers against
  the generator's report. The DrawRandom sample's arc comment said 30 to 300 degrees where the sweep is 30 to 180.
- **FIXED.** MCP `run_command` on a drawing file split every line into words, so the text of a prompt that takes spaces came in
  pieces: `Room 101` typed on its own line at the text prompt of `TEXT` made two texts, `Room` and `101` (an attribute value,
  `ATTEDIT` and `getstring` with spaces the same). The line goes in as a script takes it: the words one at a time, a prompt for
  text taking the rest of the line whole. `TEXT 0,0 2.5 0 Room 101` on one line works on a drawing file only; attached, the app
  splits the line before the command starts, so put the text on a line of its own.
- **FIXED.** MCP `compare_drawings` looked for `..\x.dxf` or `sub\x.dxf` in the debug folder, as it does for a bare file name;
  only a file name with no folder is looked for there now, and another relative path is refused with "Give a full path".
- **FIXED.** An MCP server attached to the app kept working with a new process that took the old app's process id after a
  restart: it checked only that the process had not exited. It now compares the process's start time with the one the app
  announced (as discovery does), and treats another time, or a process it cannot look at, as the app gone.
- **CHANGED.** The setup writes the sample tools (`Plugins\HelloWorld`, `Plugins\DrawingInfo`, `Plugins\DrawRandom` and the three
  in `Pythons`) as they ship on every install, as it does every other file, where it kept a sample file that was already there:
  a fix to a sample (the DrawRandom Python tool's end on Enter at the opposite corner, in 2.1.1) now reaches an installation
  that is upgraded, and a sample you edited in place comes back as it ships. To change a sample, copy its folder to one of
  your own; setup never touches a file it does not ship.
- **FIXED.** A sheet set Publish to PDF no longer shares the drawings with what is sent from another program while it runs: its
  worker reads the drawings while the progress window's thread goes on, so an `ERASE` sent through Remote, MCP or Python during
  a 20-sheet publish could fail a sheet with "Collection was modified" or leave a page half changed. The Remote channel's work
  now waits for the publish to end (as it waits for a save), and autosave writes nothing until the publish is over.
- **FIXED.** The packages a Python tool's venv gets are the ones the question listed: pip installed the requirements file again
  after the Yes, so a newer release of a package a listed one needs, made while the question was open, was installed in place
  of the version shown. The list is now installed as `name==version` with `--no-deps`.
- **FIXED.** A closed Sheet Set Manager palette stayed subscribed to its model (SHEETSET and SHEETSETHIDE ten times kept ten
  windows, and each built tabs on a change of tab); it lets the model go when it closes.
- **FIXED.** The preview of the dimension and multileader style dialogs was drawn twice for each wheel notch and each
  resize (the zoom percent it reported drew it again); it is drawn once.
- **FIXED.** The in-place editor of MTEXT, TEXT and table cells keeps the keyboard when the window is activated again (Alt+Tab
  back to it, a drawing handed over from Explorer while it is open): the canvas took the keyboard from it for a moment, so the
  next letters went to the command line and started commands.
- **FIXED.** Closing one OpenCAD2D no longer writes its start-time copy of the settings over what a second running OpenCAD2D saved
  when no command use is waiting to be saved: the close reads the settings file again and changes only the window's place
  (`mainWindow`). A file that does not read, and a run whose last save failed, get the settings in use written, as before.
- **FIXED.** A screenshot run no longer removes the `ScreenshotSettings` and Python folders of a process that still runs once
  they are a day old (a host that stays up for days); only a folder not named by a process id goes by age.
- **FIXED.** AutoLISP `entmod` and `entdel` leave an object on a locked layer alone, as AutoCAD 2021 does (checked in its console):
  both give `nil`, and `entmod` no longer makes the layer it names (a routine over `(ssget "X")` used to edit or erase what the
  user had locked; `entmake` there still works). `entmod` of a DIMENSION whose picture cannot be drawn (`14` set equal to `13`, a
  length of 0) gave `nil` but kept the changed points as an undo step; it now leaves the dimension as it was.
- **FIXED.** `entmake` of an entity with extended data (group `-3`) between BLOCK and ENDBLK kept the data nowhere: the block's
  entity now has it when ENDBLK makes the definition, in the drawing and the saved file.
- **FIXED.** `ssget` with a comparison group before a string (`(-4 . "/=") (1 . "xyz")`, `"="`, `"*"`, `"<"`, also on group 0 and
  group 8) selects nothing, as in AutoCAD 2021; it took the objects the test held for. The prompt (group 3) of an ATTDEF keeps its
  case in a filter, `(3 . "room*")` no longer takes "Room Name".
- **FIXED.** `vl-cmdf` inside a reactor callback gives `nil` and lets the callback go on, as AutoCAD 2021 does; it raised
  `AutoCAD command rejected` and skipped the rest of the callback (`command` keeps its error). `vl-catch-all-apply` takes the
  function alone, `(vl-catch-all-apply '(lambda () 5))` is `5`.
- **FIXED.** SETVAR TRUSTEDPATHS asks `Enter new value for TRUSTEDPATHS, or . for none <"...">:` as AutoCAD 2021 does (checked in
  its console), and a period clears the trusted folders; it kept the period as a folder named `.`, and the list could not be
  emptied from the command line.
- **FIXED.** Turning "Allow other programs to connect" off and on again could fail with Windows error 5 (the pipe name still taken):
  stopping the Remote server returned before the threads serving its clients had let go of their pipes, so the next server could not
  make the first instance of the name, most often on a loaded machine. Stop now cancels each client's read or write and waits for
  the threads that are in one (all together at most 2 s); a thread waiting for the drawings' thread is not waited for, so closing
  the server with a pick or a command in flight does not hold the window, and a client the listener took while it was being woken
  is counted.
- **FIXED.** A settings file that could not be opened when the app started (held by another program, on a share or OneDrive file that
  was away; it is read again up to four times, 150 ms apart, before it is given up) is no longer replaced by the defaults at the
  next save: settings.json, the tool palettes and the plugin startup list and
  trusted folders now leave such a file as it is (a warning in the log) instead of writing the defaults over it, with no copy kept.
- **FIXED.** A settings, workbook or drawing file that is a symbolic link is saved with the plain path of its target in the log and
  in the "finished one is kept as" message, not the long `\\?\` form, where it fits a plain path (under 260 characters; a longer
  one keeps the long form), and a link whose target path is longer than 1 023 characters no longer makes the save throw.
- **FIXED.** The Standards dimension-chain rule joins a dimension whose angle is a hair below 180 degrees (drawn right to left, its
  second point 1e-9 mm higher) to the row of its neighbours at 0 degrees; it was grouped alone, and a chain off by 5 mm was not reported.
- **FIXED.** The documentation of `CadRemoteException.IsCancelled`: Enter with nothing picked cancels `PickPoint` and `PickObject`;
  `PickObjects` gives an empty list.
- **NEW.** The command history is capped as AutoCAD 2021's is (checked in its window: after 6 000 numbered lines were written,
  COPYHIST gave 400 lines, the first numbered 5602, the last two being what the loop and the command themselves wrote): past the last 400 lines the oldest go, from the one history the command line, the text window and Copy
  History share, where it grew without end (10 000 lines of a long run were all kept, and a text window opened on them took
  0.4 s). AutoCAD has no setting for the number; Global settings > Canvas and cursor > Input has one, Command history kept
  (50 to 100 000, 400 by default; a settings file saved before it reads as 400), and lowering it takes the extra lines off at
  once. The text window and the history above the command line take the lines off their top in place: the reader's selection and
  place stay on the same words (a selection that reaches into the lines taken off keeps what is left), and a window at its end
  stays at its end; a thousand lines off the top of a window on 10 000 take about 5 ms, and each line written at the cap about
  4 ms. Lines a command writes together (LIST of many objects) now come into the history as one event, one change of the
  windows' text, where each was one: a WPF text box reads its whole text twice for every change while any program in the
  session listens to UI Automation (a screen reader, Narrator, a UI test driver, remote-support software), which a probe
  measured at 15 s for 1 000 one-line appends at 10 000 lines against 18 ms with none listening, so the cap and the one event
  keep that from showing at the default 400 lines or in a long answer.
- **FIXED.** Words selected in the history above the command line stay readable: they are drawn over the blue selection in the
  light text colour, as Windows draws a selection, where they vanished under a solid blue, since WPF's classic way paints the
  selection over the text. The app turns on the way Windows draws it (the .NET switch
  `Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering` set to false, before any text box is made, by
  `CadAppHost.Run`) for every text box. The history, the text window, the boxes of the dialogs and the in-place text editor keep
  the accent selection at 0.4 with the words in the light text colour, so they read whichever way WPF draws a selection; the
  white boxes of the ribbon tabs (Array, Hatch, Image, PDF) and any box with no style of its own select as Windows does, in
  its blue with white words.
- **FIXED.** The Text Window (F2, TEXTSCR) is read-only text, as AutoCAD 2021's, where it was a list that chose whole rows with
  wide gaps between them. Any run of characters is selected with the mouse or Shift and the arrow keys, Ctrl+A takes all of it,
  and Copy or Ctrl+C copies exactly what is selected, or the whole history where nothing is (the Copy tooltip says so). The
  lines are as close together as in the command line's history, and a long line has a horizontal scroll bar. A history of
  10 000 lines opens in about 0.4 s (after the first window of a session, which loads the theme; the list took 0.01 s) and
  10 000 more lines appended while it is open take about 0.6 s all told (the list, 0.11 s).
- **FIXED.** F2 shows the end of the history, not the top: the text window scrolled to the end only if its list was laid out
  by then, which it often was not. It now scrolls to the end when it opens and each time F2 brings it forward, and a line
  written while you are at the end is followed; if you have scrolled up to read, the new line is added and you stay where you
  are, with your selection. A line made longer after it was shown (the answer to a LISP get-function, a prompt line a command
  went on writing) is swapped in place in the history and in the text window: your selection and place stay, and the end is
  followed only from the end, where each answer refilled the box, dropped the selection and jumped to the end (83 ms at 10 000
  lines, 842 ms at 100 000, now about 3 ms). The history above the command line also stands at its end after its lines were
  taken out, as the text window does.
- **FIXED.** A distance typed in feet and inches, or as a fraction, is read in the drawing's units where it was asked as a plain
  number only: OFFSET and XLINE Offset (`1'6"` at LUNITS 4 refused with `Requires numeric distance, two points, or option keyword.`,
  and so were the distances Recent Input offered there, `0'-7"`), the spacing of MINSERT and the reference length of SCALE (and
  of a grip's Scale). POLYGON with a radius typed as `1'6"` laid the polygon as if a point at (0, 0) had been picked, turned
  towards the origin; it now lays the bottom side level as it does for 18.
- **FIXED.** WIPEOUT Polyline with Erase polyline Yes no longer erases a polyline on a locked layer: it says `Unable to erase
  polyline.` and makes the wipeout, as AutoCAD 2021 does (checked in its console).
- **FIXED.** EXTEND runs an open old-style 2D polyline or a 3D polyline on to its boundary, as AutoCAD 2021 does (checked in its
  console); it said `Cannot extend this object.` and left the end where it was.
- **FIXED.** LENGTHEN Percent or Total with 0 or less says `Value must be positive and nonzero.` and asks the value again, as
  AutoCAD 2021 does; it went back to "Select an object to measure".
- **FIXED.** EXPORTPDF, -EXPORT Pdf, PSOUT and PNGOUT, JPGOUT and BMPOUT with a viewport worked in (after MSPACE) take the layout shown,
  as -PLOT and PAGESETUP do: they worked on model space and the box of the layout on the canvas. In Layout1 of an A3 sheet with a
  viewport on a plan at 10 000 to 30 000, EXPORTPDF and -EXPORT Pdf asked model space's `Enter plot area [Display/Extents/Window]`
  and plotted model space from about 0 to 430, an empty patch of the plan; they now ask `[Current layout/All layouts]`, the
  dialog has the layout's options, PSOUT's View finds the views of the layout, and the image is of the layout. PNGOUT, JPGOUT
  and BMPOUT with objects picked through the viewport drew them at their model coordinates on the sheet's view, a line from
  (-50, -20) to (50, 20) in the lower left corner instead of where the viewport shows it; they are now drawn in model space
  through the canvas's view of the viewport.
- **FIXED.** -PLOT of a space other than the one shown, with the area Display, plots that space's own last view, as AutoCAD 2021
  does (checked in its console: -PLOT of Model from Layout1 plots the Model tab's last view, and of Layout1 from Model the
  layout's); it plotted the box of the sheet shown, so a plan at 10 000 to 30 000 came out as an empty corner. A space the window
  has not shown is plotted by its extents (asking for the view makes none).
- **FIXED.** The Plot dialog's Window button with a viewport maximized (VPMAX) and then zoomed took the picks to the paper through
  the zoomed viewport, while the plot is laid with the viewport as it was before VPMAX; the window now holds what was picked.
  A second corner typed relative to a picked first one (`@300,100`) was read as a paper point from the model point; it is now 300
  and 100 paper units from where the first corner stands on the paper, whatever the viewport's scale (at 1:20 the model distance
  is 15 and 5), along the UCS's axes as the viewport shows them (a viewport twisted by 30 degrees turns them by 30 degrees). That
  rule is the app's own choice: AutoCAD's console cannot be shown a picked corner. -PLOT's detailed Window and PSOUT's Window
  corners picked in a layout with a viewport worked in are taken to the paper the same way (they were stored as the model points);
  typed corners are paper points, as before. -PLOT's Window of another space than the one worked in (Layout1 worked in, -PLOT of
  Model) takes the corners as the model points they are, not through Layout1's viewport (they gave the paper numbers, (210, 260)
  for the model point (100, 200), and an empty plot); a second corner typed after a typed first one (`100,100` then `@300,0`) is
  the point typed whatever the viewport's twist (it was turned with it: (359.8, 250) for a viewport twisted by 30 degrees).
- **NEW.** The System Variables window, SYSVDLG (also System Variables under Edit Aliases on the Manage tab, and found by "System
  Variables", "variables" and "SYSVDLG" in the app menu's search): every system variable of the drawing in one modeless window,
  900 by 560, with its value as SETVAR shows it, what it holds (Whole number, Real number, Text, Point, On/off), where it is kept
  (Drawing, App or Not saved: LTSCALE is kept in the drawing, PICKBOX by the app, CTAB for the session only) and a lock where it
  can only be read. A search over names and then descriptions, and chips by where a variable is kept with their counts, find
  one: `ltscale` lists the names that hold it, then the variables whose description does. The pane shows what the variable is for
  (every one has a line of its own, in OpenCAD2D's words, such as *Scales every linetype in the drawing. At 1 a dash is as long
  as the linetype says; at 50 it is fifty times longer*) and the rule it takes; a value typed and set with Enter goes through
  SETVAR's own prompt, so OSMODE 40000 is refused with `Requires an integer between 0 and 32767.` and the row stays as it was,
  LTSCALE 100 is one undo step named SETVAR that U takes back, and a variable of the app is set with no step, nothing written to
  the command line. The list follows the drawing: it reads the values again when the prompt changes or a setting of the drawing is set over
  Remote, MCP or by a tool (once when the app is idle, so a loop of 300 LINE commands takes 69 ms with the window open and 66 ms
  with it closed), after an undo, when the drawing or a status bar switch changes and when the window is activated, and lights
  a row that changed from outside for a second. The window opens where it was closed last (its place and size
  are kept in the settings file).
  The `get_variables` tool of the MCP server gives the same line on what a variable means (the 38 it documents were moved to
  the engine and are now whole sentences).
- **FIXED.** A data link that grew past the end of its table wrote its data over the rows below its block: a schedule of 6 rows
  with a link on rows 2 and 3 and a Total in row 6, updated from a source of 6 lines, lost its Total row (and the formula in
  it). It now puts the rows in after the block as it does for a smaller growth (10 rows, the Total in row 10, `=Sum(B3:B5)`
  become `=Sum(B3:B9)`); columns the same. Where the table cannot take rows in after the block (a table whose record holds no row
  heights), the update is refused with a message and the table is left as it is.
- **FIXED.** BLOCK and -BLOCK from the base point 0,0 in the world axes (the dialog's default) left the dimension in the new
  block drawn by the same picture as the original, so a MOVE of the original, or a DIMTEDIT of it, moved the block's picture
  too. Each dimension in a new block now has a picture of its own, base point or none, and the dimension commands see a
  picture shared with a dimension inside a block definition.
- **FIXED.** A TABLE blocked in a UCS turned from the world's (BLOCK, -BLOCK, Convert to block or Retain) was drawn turned twice: its
  copy shared the original's picture, which the turn back left alone, and the reference turned it again. A table 3 rows by 2
  columns at 100,50, blocked in UCS Z 30, stood 30 degrees round its corner. A table the block turns back is now drawn anew in a picture of its own (its rows as they are); one that is only moved keeps its picture as it was.
- **FIXED.** BLOCK and WBLOCK of an OLE object in a UCS turned from the world's failed ("An OLE frame stands along x and y ..." and no
  block, or "Cannot write" and no file). The frame is kept upright in the block, its centre where the turn puts it, as MOVE and
  ROTATE keep it.
- **FIXED.** UNGROUP and GROUPEDIT offer the groups of an object as AutoCAD does: the group made last first (a line c in GA made first
  and in GZ made second is offered GZ, whatever the names), where they were offered by name. UNGROUP of a selection made before
  the command goes through the objects newest first, so that four lines a, b in G1 and c, d in G2 all selected offer G2, the group of
  the newest line d (an app selection keeps no order of its own; AutoCAD's own `ssget "X"` gave d first).
- **FIXED.** `$(edtime,5373485,YYYY)`, a date at the very end of what a date can hold, threw an error (failing the FIELD
  command, or a TEXT with a field); it gives `$(EDTIME,??)` as any date out of range does.
- **FIXED.** A number written past a double (`1e400`) in a field formula (`\AcExpr (1/1e400)`) or a table formula
  (`=1/1e400`) gave 0 on .NET 8 (the app, and a program using `OpenCAD2D.Core` there) and `####` on .NET Framework; it gives `####` on both, as AutoCAD 2021 shows it.
- **FIXED.** The maximise button of the app's title bar shows Restore Down (two squares, tooltip "Restore Down") while the
  window is maximised, as Windows' own caption does; it showed the one square of Maximise in both states, and since 2.2.0
  puts the window back maximised as it was closed, a maximised window looked as if it could be maximised again.
- **FIXED.** What the Remote `command` operation types (the `command` calls of the Python package and the .NET client, and the MCP
  server's `run_command`) is no longer kept in Recent Input: the points and numbers it answered at a command's prompts, such
  as `10,10` and `60,10` for LINE, were listed as if the user had typed them, against what the Command menu's guide says; only
  what the tool run feeds was left out. What the user types after it is kept as before.
- **FIXED.** FILTER's Add Selected Object on a text whose words hold a wild-card character (`ROOM #1`, `A,B`, `[X]`, `E@1`) or a
  space at either end (`ROOM 1 `) built a Text Value line that did not pass that text: the words were read as a pattern only,
  and the spaces were trimmed. AutoCAD 2021's selection by filter (probed with `ssget "X"`) takes a text's words as written as
  well as a pattern, so the line passes the text itself and, as before, any text the pattern matches (`ROOM #1` takes
  `ROOM 51` too); the spaces are kept, in the list and in `filter.nfl`. The match keeps the case, as AutoCAD's does:
  `room*` takes `room 2` and not `ROOM 1` (FILTER ignored the case). AutoLISP's `ssget` with a group 1 filter does the same
  (`(ssget "X" '((1 . "ROOM #1")))` took only the text `ROOM 51`). A layer, linetype, block or style name stays a pattern
  only, its case ignored, as AutoCAD's: `FLOOR#2` takes the objects on FLOOR32, not those on FLOOR#2, in both.
- **FIXED.** With CMDECHO 0 the command line kept the echo lines the setting hides and lost the lines a routine wrote after
  them: the window copied the echo of `(command "_.LINE" ...)` while the command started, then the session took it back and
  the window never caught up (a routine that set CMDECHO 0, drew a line and a circle and printed "A" and "B" showed
  `Command: T2`, `_.LINE`, `A`, `_.CIRCLE` where the session had `Command: T2`, a blank line, `A`, `B`; a lone
  `(command "_.LINE" ...)` showed `_.LINE` in place of its `nil`). The window now takes back the lines the session takes
  back, so what it shows and what COPYHIST copies are the session's own lines. The text window and the history above the
  command line take them off the end of their text in place, keeping the reader's selection and place, and a routine that
  hides the echo of a thousand LINE commands, with the text window open on 400 lines, took 3.8 s where it took 5.0 s.
- **FIXED.** REVCLOUD's arc lengths no longer go back to an old value: a drawing opened before the lengths were changed in
  another kept its own and wrote them over the settings at its next prompt (open C at 10 and 20, set 30 and 40 in A, switch
  to C and run LINE: the settings were back at 10 and 20, and the next start lost the 30). One value is kept for every
  open drawing, as AutoCAD keeps it in the profile.
- **FIXED.** An entry of the Recent Input menu answers with the text it shows. It was chosen by its place in the list as it
  stood at the click, so a request run while the menu was open (Remote, Python, MCP) or a change of INPUTHISTORYMODE gave
  another entry's text; an entry of a menu made at another prompt is not answered at all.
