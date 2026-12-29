# Driving the app from another program

Another program can read and edit the drawings of a running OpenCAD2D, run commands on its command line, ask
the user to pick a point or objects on the canvas and save, in the way a Tekla Open API program drives a running Tekla
Structures. The client is the project `OpenCAD2D.Remote` (netstandard2.0, referencing only GeometryHelper, so a
Tekla 2020 plugin on .NET Framework 4.8 can use it as well as a console program or a tool on .NET 8). Nothing is
installed on the app's side: the app opens the channel when it starts, and Options (OpenCAD2D tab, Other programs) can close it
([the setting](#the-setting)).

Entities travel as DXF text, so the program works with the library's own types, `DxfLine`, `DxfPolyline`, `DxfMText`,
`DxfDimension`, `DxfBlockReference` and the rest, and nothing new has to be learnt: what a program reads it can edit, and
what it makes in code it can put in the drawing.

## Beside Tekla's Open API

| In Tekla Structures | Here | What differs |
|---|---|---|
| `new Model()` | [`new CadApplication()`](xref:OpenCAD2D.Remote.CadApplication) | connects to the app the user activated last; `CadApplication.GetRunning()` lists the apps |
| `model.GetConnectionStatus()` | the constructor throws [`CadRemoteException`](xref:OpenCAD2D.Remote.CadRemoteException) when no app takes it | |
| the model open | `app.ActiveDocument`, `app.Documents`, `app.Open(path)`, `app.New()` | an app holds several drawings; each is a [`CadRemoteDocument`](xref:OpenCAD2D.Remote.CadRemoteDocument) |
| `beam.Insert()` | `drawing.Insert(entity)` | queued; returns a ticket such as `~1` until the commit |
| `beam.Modify()` | `drawing.Modify(entity)` or `Modify(handle, entity)` | queued, on an object read from the drawing or by handle |
| `beam.Delete()` | `drawing.Delete(handle)` or `Delete(entity)` | queued |
| `model.CommitChanges()` | `drawing.CommitChanges()` | applies everything queued as one undo step, `REMOTE` |
| `ModelObjectSelector` | `drawing.GetObjects(filter)`, `GetObject(handle)`, `GetSelectedObjects()` | copies, not live objects |
| `Picker.PickPoint(prompt)` | `drawing.PickPoint(prompt)` | waits for the user; Esc throws with `IsCancelled` |
| `Picker.PickObjects(...)` | `drawing.PickObjects(prompt)`, `PickObject(prompt)` | |
| `Operation.RunMacro` | `drawing.SendCommand("ZOOM E ")` | types on the command line |

## Which app and which drawing

`new CadApplication()` connects to the app whose window the user activated last. When two apps are open,
`CadApplication.GetRunning()` lists them, the one activated last first, each with its process id, its window's title and the
drawings it has open, and `new CadApplication(running)` connects to the one chosen; `CadApplication.ForDocument(path)`
finds the app that has a file open.

Every open drawing has an id that holds as long as the app runs. A `CadRemoteDocument` always means its own drawing, however
the user switches tabs meanwhile: a drawing the user has closed makes the next call throw
`The drawing A-101.dwg is no longer open.`, and no call ever falls through to another drawing. `app.Documents` lists the
drawings (`Id`, `Name`, `Path`, `IsActive`), `app.Documents.Get("A-101.dwg")` finds one by its path or name, `app.Open(path)`
returns the drawing at once where the app has the file open, and `drawing.Activate()` shows it as clicking its tab does.
A damaged DWG is refused (`plan.dwg is damaged and was not opened: ...`) unless it is asked for with
`app.Open(path, true)`, whose drawing has no file and says in `Recovery` what was found and fixed; `SaveAs` onto the
damaged file is refused.
A request to a drawing that is not shown does not show it, `Save` and `SaveAs` among them, except the ones that work on what
the user sees: a command, a pick and the switch of a layout. A command the user had under way in the drawing left waits
there and goes on when it is shown again ([commands and drawings](app.md#a-command-and-the-other-drawings)). Such a command
is not typed into: `SendCommand` for a drawing that is not shown and has a command waiting is refused (`The app is busy with a
command of the user: LINE. ... Nothing was typed.`) and the drawing is not shown. The command a program's own `SendCommand`
left waiting is answered by its next one, until something is typed or picked there; Esc (`"\u001b\n"`) ends either.

## Reading and writing

Reads are live and give copies. `GetObject(handle)`, `GetObjects(new CadObjectFilter { Kind = typeof(DxfLine), Layer = "Steel" })`
and `GetSelectedObjects()` ask the app now and return the library's entities made from the objects' DXF; changing one changes
nothing in the app. The `Handle` of a copy is its handle in the copy's own small drawing, so `drawing.HandleOf(entity)` gives
its handle in the app's drawing.

`CadObjectFilter.DxfType` narrows a read to one DXF name, either case: `GetObjects(new CadObjectFilter { DxfType = "CIRCLE" })` is the
20 circles of a drawing of 2 000 lines and 20 circles, 20 objects over the pipe and not 2 020 (measured: 1 to 3 ms, against 20 to 59 ms
to read every object and keep the circles). `Kind` takes a class and its subclasses, `DxfType` exactly the name, and the two together take
what both let through. An app announces `queryDxfType` when it takes `DxfType`; an app of an older version ignores it and answers every
object the other members let through, so a client that needs the name alone keeps the objects of that name. `GetObjectsWithBlocks(handles)`
reads many objects by their handles as `GetObject` reads one (an INSERT comes with its blocks), 500 to a request, in the order asked,
where a handle with no object is left out: 2 000 handles are four requests, not 2 000 (28 to 47 ms, against 617 to 1 507 ms measured).

A copy can be given any linetype, text style or dimension style the drawing has, whether or not the object uses it:
`line.Linetype = "DASHED"` on a line read from a drawing that holds DASHED, `text.TextStyleName = "NOTE"` on a text, and
`dimension.DimensionStyleName = "Plan"` on a dimension (letters of either case) are not refused, and `Modify` then
`CommitChanges` sets them in the app, which keeps its own record of the style. An answer that brings objects names no record
of those styles, so a read costs what it does in a drawing of none (one line in a drawing of 1 000 linetypes, 1 000 text styles
and 1 000 dimension styles is 5 196 bytes and 0.4 to 0.8 ms either way). The small drawing the copy is in asks the client for the
name when one is set that it has no record of: the client asks the app for the names of its linetypes, text styles and dimension
styles (the request `tableNames`), once and then from memory, adds a record of that name alone to the small drawing in the app's
own spelling (`text.TextStyleName = "note"` is the style `NOTE` of the app, and `Modify` writes `NOTE`), and the set goes through;
the first set takes 0.3 to 0.5 ms (with 50 styles of each kind) or 4 to 7 ms (with 1 000), the next 0.03 ms. A name that is not
among the app's, asked for again in case it was added since, is refused as the library refuses it. The names held can be older
than the app's drawing (a style purged by the user since), so `Modify` or `Insert` of an object that was given a name this way
asks the app again, once for each batch of changes, and throws `ArgumentException` (nothing queued) where the app no longer has
the name; a name purged in the app after that first check of the batch, or before the commit, is not caught. Setting a name
that has to be asked for is a request: with the connection gone it throws the connection's `CadRemoteException` (or
`ObjectDisposedException` once the client is disposed), not the library's `ArgumentException`. A record that belongs
to an external reference (`grid|DASHED`) is not given and cannot be set by name. An app that does not announce the feature
`tableNames` (an older one) gives the copy none.

Writes are queued. `Insert`, `Modify`, `Delete`, `AddLayer` and `ModifyLayer` keep what they were given as it is at the call,
and `CommitChanges()` sends the lot:

- the app makes the layers first, then applies the objects in the order they were queued, **as one undo step** named
  `REMOTE`, and draws the canvas again; one `U` takes the whole commit back, layers included;
- it applies all or nothing. If any change is refused, nothing is applied, the queue is emptied and `CommitChanges` throws with
  the reason: a layer that exists, an object that is gone, a command running in the drawing, or an
  [owner](owners.md) that does not take the change (a dimension of a model drawing, say) with its own words. Calling
  `DiscardPending()` clears the client's local queue and scratch state without talking to the app if an error occurs while
  queueing changes before `CommitChanges`;
- the handles come back in the order of the `Insert` calls. Until then `Insert` returns a ticket (`~1`, `~2`...) that stands
  for the object in `Delete`, `GetObject` and `Select` once the commit is done (a ticket whose commit made no single object,
  such as an MTEXT inserted into an R12 drawing, returns `null` from `HandleOfTicket` and is refused by `Delete`, `GetObject`,
  `Select` and the other handle calls); `HandleOfTicket(ticket)` gives its handle
  after a commit or an [edit call](#edits-in-one-call) with no request of its own (the client keeps the last 65 536 committed
  tickets; an older one fails as expired so long-running scripts should keep the handles returned by `CommitChanges`).

A layer the drawing lacks is made when an object on it is inserted, white and continuous; `AddLayer` makes it the way the
program wants. A dimension made in code is drawn by the app with the drawing's current dimension style, unless it names one.
A hatch, an MTEXT and a block reference with attributes travel by value and come back as they went.

## Blocks the program defines

An INSERT made from a block of the program's own, in a `DxfDatabase` it holds, brings the block's definition with it when the
drawing lacks the block:

```csharp
var mine = new DxfDatabase("AC1027");
var bolt = new DxfBlockTableRecord { Name = "BOLT" };
mine.BlockTable.Add(bolt);
bolt.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0));
bolt.AppendEntity(new DxfLine(new GeoPoint3(-5, 0, 0), new GeoPoint3(5, 0, 0)));

drawing.Insert(new DxfBlockReference(new GeoPoint3(100, 100, 0), bolt));
drawing.Insert(new DxfBlockReference(new GeoPoint3(200, 100, 0), bolt));   // the same block, made once
drawing.CommitChanges();                                                    // BOLT is now in the drawing's block table
```

Three rules. A block the drawing has is the drawing's own, whatever the program's block of that name holds, as AutoCAD binds
a block by its name. An INSERT read from another drawing of the same app brings its block the same way. And an INSERT of a
block that is neither in the drawing nor defined with at least one object is refused with the reason, nothing applied.

## Styles, linetypes and blocks in a commit

An object that names a text style or a linetype the drawing has (`new DxfDBText { TextStyleName = "NOTE" }`, a line with
`Linetype = "DASHED"`) is inserted with the drawing's own record, which the commit keeps: the client asks the app for the names once for
a commit, and an object that names one nobody has is refused by `Insert` as the library refuses it. `AddRecords(database)` queues the
text styles, linetypes, blocks (each with its objects) and dimension styles of a `DxfDatabase` of yours whose model space is empty:

```csharp
var mine = new DxfDatabase("AC1027");
mine.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE", FileName = "romans.shx", XScale = 0.8 });

drawing.AddRecords(mine);
drawing.Insert(new DxfDBText { TextString = "Plate", Height = 3.0, TextStyleName = "NOTE" });
drawing.CommitChanges();     // one undo step: the text style made, then the text in it
```

The records are written before the layers and the objects, so a layer can have a linetype of the same commit and an object the style
or block. A record of a name the drawing has is the drawing's own and the one given is left out, as `Insert` of a drawing merges it.
`drawing.Linetypes` lists the names of the linetypes in the order of the table, and `drawing.CurrentDimensionStyle` reads and sets the
dimension style new dimensions are drawn in (one undo step, `DIMSTYLE`, at once). Python's `drawing.text_styles.add`,
`dimension_styles.add`, `linetypes.load` and `blocks.add` ([the Drawing API](../python.md#styles-linetypes-dimensions-hatches-and-blocks))
are made of these calls from outside the app.

## Where things are drawn

`drawing.GetBounds(layout)` gives the box of every entity of model space (null) or a layout as the app draws it, as a
`CadRemoteBounds`: `Handles` and `Boxes`, four numbers a row. `drawing.GetBoundsOf(handles)` gives those of some handles, in the
order asked, each in the space that holds it. `drawing.GetOverlaps(layout, words, over, handles, tolerance)` gives the entities whose
words overlap what is drawn near them, as a `CadRemoteOverlaps` (`Words`, `Others`, `Boxes`); the kinds are DXF names (`TEXT`,
`MTEXT`, `DIMENSION`, `ARC_DIMENSION`, `LARGE_RADIAL_DIMENSION`, `MULTILEADER`, `LINE`) and null takes the six default word kinds (`TEXT`, `MTEXT`, `DIMENSION`, `ARC_DIMENSION`, `LARGE_RADIAL_DIMENSION`, `MULTILEADER`). They are the requests `bounds` and `overlaps` and the
answers of `CadSpatial` in the app, whose [guide](display.md#where-things-are-drawn) says what a box and an overlap are. The arrays
are the whole answer, which a program copies as it does: Python gives them as NumPy arrays (`drawing.bounds()`,
`drawing.overlaps()`, `entity.bounds`). A layout that is not there is a `CadRemoteException`.

## Checking a drawing against a standard

`drawing.CheckStandard(standard, modelScale, tolerance)` scores the drawing against a drawing standard as the app does, as a
`CadRemoteStandardResult`: `Total`, `Rules` (`CadRemoteRuleScore`: `Rule`, `Score`, `Subjects`, `Offenders`, `Weight`) and `Violations`
(`CadRemoteViolation`: `Rule`, `Handle`, `Other`, `Space`, `Through`, `Box`, `Measured`, `Allowed`, `Value`, `Limit`), with `Boxes`
as the one array of four numbers a violation. `standard` is the JSON text of the file (schema
`docs/schemas/opencad2d-standard-v1.schema.json`); `modelScale` is the paper millimetres of one model unit where model space is checked on
its own, 0 for none; `tolerance` the millimetres on paper within which a gap passes (0.001). It is the request `check` and the answer
of `CadStandards.Check` in the app, whose [guide](display.md#checking-a-drawing-against-a-standard) says what each rule measures; a
standard the app cannot read is a `CadRemoteException` that names the member. Python's `drawing.check()` gives it as a `CheckResult`.

## Keeping a drawing and putting it back

`drawing.TakeSnapshot()` asks the app to keep the drawing as it stands, with the changes not saved, and gives a `CadRemoteSnapshot`;
`drawing.Reset(snapshot)` puts the drawing back to it, and `drawing.Release(snapshot)` lets the app forget it (the app holds the
drawing, about 0.2 MB compressed for 10 000 entities, until then or until the drawing is closed; a second release is no error). They
are the requests `snapshot`, `reset` and `releaseSnapshot` and the `CadDocument.TakeSnapshot` and `Reset` of the app, whose
[guide](editing.md#snapshot-and-reset-of-a-drawing-in-memory) says what comes back and what it costs. The reset is not one more undo
step: the steps made since the snapshot are forgotten, so that a program that resets a thousand times does not fill the app's memory
with the steps of every episode, and what the user did before the snapshot stays undoable while the app's undo list holds the point of the snapshot (a reset to a snapshot whose point the list lost, as a reset to B after a reset to an earlier A, reads the drawing back from the snapshot's bytes and starts the undo list afresh). Both are refused with the command's name
while a command runs in the drawing (as a commit is), a snapshot of another drawing is an `ArgumentException`, and one released is a
`CadRemoteException`, "OpenCAD2D has no snapshot ...". Python's `drawing.snapshot()` and `drawing.reset()` give it.

## The palette, the entities in an area, and LIST

`drawing.GetProperties(handles)` asks the app what its Properties palette shows for some entities, as it would with them selected:
a `CadRemoteProperties` with a `Label` (`Line (1)`, `All (2)` for several kinds, `No selection`) and `Groups` (`CadRemotePropertyGroup`:
`Title`, `Rows` of `CadRemotePropertyRow`: `Label`, `Value` as the palette writes it, `IsReadOnly`). For a line from (0, 0) to
(300, 400) the group Geometry has `Length` `500.0000`; for two lines that differ the value is `*VARIES*`. The selection is not changed.

`drawing.GetHandlesIn(layout, how, points, tolerance)` gives the handles of the entities of model space (null) or a layout that lie in
an area, in the order the space draws them. `how` is `window` or `crossing` (two corners), `fence` (two points or more), `wpolygon` or
`cpolygon` (three or more) or `point` (one point; `tolerance` is how far an entity may pass from it, the one picked first leading).
Unlike `SelectWindow` and `SelectCrossingWindow` it is **not held to the view** of the app's window, so a drawing gives the same
handles with a window or without; and it leaves the user's selection alone. It is the answer of `CadSpatial.Select` in the app.
`drawing.ListObjects(handles)` gives the lines AutoCAD's `LIST` writes for some entities (`Length = 500.0000`, `Handle = 2f`), from a
command session the app makes for the purpose, so the app's command line, selection and undo list are as they were.

The requests are `properties`, `selectGeometry` and `list`: new words of protocol version 1, answered by an older app with
`OpenCAD2D does not know the request properties: it is of an older version.` An area that does not fit its selection (a window of
one point, a polygon of two) or a layout that is not there is a `CadRemoteException`. The MCP tools `get_entity`, `select`,
`id_point` and `list_properties` ([MCP](mcp.md)) are made of them.

## Layouts, page setups and viewports

`drawing.GetLayoutSetups()` gives how every layout is set up as JSON text (an array of objects: `name`, `model`, `paper`, `width` and
`height` in millimetres, `landscape`, `units`, `area`, `scale` as `1:50` or null where fitted, `plotStyle`, `viewports`);
`drawing.AddLayout(name, paper, landscape)` adds a layout on a sheet, `drawing.SetPageSetup(layout, paper, orientation, area, scale,
plotStyle)` changes only what is not null, and `drawing.AddViewport(layout, frame, scale, center, frozenLayers)` puts a viewport on a
layout at a scale and gives its handle. They are the request `sheets` (`action`: `list`, `add`, `setup`, `viewport`) and the calls of
[`CadLayouts`](xref:OpenCAD2D.CadLayouts), each write one undo step of the app, refused with the command's name while a command runs in
the drawing; a name, sheet, scale or layer the app refuses is a `CadRemoteException` with its words. Python's `drawing.layouts` gives them.

## The drawing as JSON and as a graph

A program that learns from drawings (a model that lays them out, a dataset of real projects) reads them better with the blocks opened
and the units one. `drawing.ExportJson(layout)` gives the drawing as one JSON text, `drawing.ExportGraph(layout, tolerance)` as a
graph; `layout` is the name of a layout (`"Model"`) or null for model space and every layout, `tolerance` the millimetres two ends may
be apart to touch (0.001 is the library's own):

```csharp
string json = drawing.ExportJson(null);               // schema opencad2d.drawing, version 1
string graph = drawing.ExportGraph(null, 0.001);      // schema opencad2d.graph, version 1
string first = drawing.ExportGraph(null, 0.001, 500); // the first 500 edges of the graph, or all of them if fewer
```

A drawing of thousands of lines that cross each other has an edge for each crossing. `ExportGraph(layout, tolerance, maxEdges)` keeps
the first `maxEdges` edges of the whole graph in its order (kind, source, target), stops looking once it has found more, and writes
`"truncated": true` and `"edgesFound"`, the edges found when it stopped (at least `maxEdges + 1`); a graph that was not cut says
`"truncated": false` and `"edgesFound"` its number of edges. The request member is `maxEdges`, a whole number above nought (`export`
without it has no cap, and one below 1 is refused in words). The same drawing and cap give the same text on every run.

The `box` of an entity in the JSON is the box it is drawn in, the one `CadSpatial.Bounds` gives (the letters of a word, the picture of
a dimension, the width of a polyline); a piece of a block, which the display list holds no box of, and an entity a space draws nothing
of keep the library's extents.

The app writes them with the core's own `CadFlatten.Walk` (block references, nested ones and arrays of them included, walked down to
the shapes they draw, in world coordinates, with the path of blocks and the transformation of each), `CadDrawingJson.Write` and
`CadDrawingGraph.Build`; a program that holds a `CadDocument` calls them directly. A walk places no more than 2 000 000 entities through block
references; each reference it refuses stays as one INSERT and is named in the report's `refused` list, as one nested more than 64 deep is. The request is `export`, and a layout the drawing
lacks, or a tolerance or a cap that is not above nought, is refused in words. The JSON is described by
[`docs/schemas/opencad2d-drawing-v1.schema.json`](https://github.com/nguyenthanguth/OpenCAD2D/blob/main/docs/schemas/opencad2d-drawing-v1.schema.json),
and Python's `drawing.flatten()`, `to_json()`, `to_dict()` and `to_graph()` ([the guide](../python.md#preparing-real-drawings-for-ai-flatten-json-and-graph))
read the same text on a file, in the app and from outside it.

## The drawing as the app has it

`drawing.GetDatabase()` gives a copy of the whole drawing as the app has it now, with the changes not saved: the header, the tables,
the blocks, the layouts with their viewports and every object, as a `DxfDatabase` read from the DXF text the app writes of its own
database (the request `database`). The file of the drawing is not written and the app's undo is not touched. A program that draws or
checks the drawing in its own process opens the copy with `CadDocument.From(database)` and works on it as on a file (the MCP server
uses `renderPng` in the app on current versions, and falls back to `GetDatabase()` only against older apps). The copy is a snapshot; a change made in the app afterwards is not in it. A drawing of 10 000
entities (1 070 KB of text) is asked in about 20 ms and read into a document in about 5 to 25 ms.

### Pictures, plots and copies the app makes

A program that wants a picture, a plot or a copy of the drawing does not have to take the drawing out of the app first. The app does
the work on its own drawing, as it stands with the changes not saved, and answers a picture or a few numbers, or writes the file
where the program says. Nothing in the drawing changes, nothing is added to its undo steps and the drawing's own file is never written.
Each needs its word in [`CadApplication.Features`](xref:OpenCAD2D.Remote.CadApplication.Features); an app of an older version
refuses the request in words.

| Method | Request, word | What it does |
|---|---|---|
| `RenderPng(CadRemoteRenderRequest)` | `renderPng` | a layout, or a part of it, as a PNG (8-bit red, green and blue), drawn from the display the app has, on white with colour 7 black or on the canvas's ground (`Background` is `white` or `dark`; `Text` is `canvas`, `full`, or a non-negative finite number of pixels such as `"2.5"`); with `PlotPreview` (feature `plotStyle`) what a plot draws instead, through the plot style table `PlotStyle` names in the app's own plot style folder, transparent only where the layout's page setup plots transparency |
| `ExportSvg(path, overwrite, request)` | `exportSvg` | the same picture as an SVG file the app writes |
| `PlotPdf(path, overwrite, CadRemotePlotRequest)` | `plotPdf` | a layout plotted to a PDF of one page, as PLOT to the PDF plotter does (a Display layout plots the live view shown on screen when open, falling back to viewport 1's saved view): its own page setup, or `Paper`, `Scale` or `Fit` for this plot alone, or the `Box` window, or `PlotStyle` (a table of the app's plot style folder, or `none`; feature `plotStyle`); the answer gives the file and the sheet, scale, area and `Warning` of the page (what the plot had to say, as that its plot style table is on a server that has not answered; null for nothing) |
| `PublishPdf(path, overwrite, sheets)` | `publishPdf` | 1 to 100 sheets to one PDF, a page each, as PUBLISH does (a Display sheet of the open drawing plots its live view); every sheet is checked before the file or its folder is made. The request also accepts an optional top-level `plotStyle` member, which the app validates so an unknown call-level plot style table name is refused even when every sheet sets its own `plotStyle` |
| `SaveCopy(path, format, version, overwrite)` | `saveCopy` | a copy of the drawing as a DXF or DWG (`AC1027` and so on) written by the app, the open drawing left as it is; the answer lists what a DWG could not hold; the drawing's save events hear of it, vlr-beginSave and vlr-saveComplete with the copy's path, as of AutoCAD's SAVE to another name |
| `Audit()` | `audit` | how many errors AUDIT finds, by kind, and the sentences of the first 20; nothing is fixed; the app shows how far it is, and Esc or the program going away stops it |
| `Timings("regen" or "render", layout, runs)` | `timings` | the time of each of 1 to 20 runs in the app, in milliseconds, the request and the pipe not in it |
| `ExportToFile(what, layout, tolerance, path, overwrite)` and `ExportToFile(what, layout, tolerance, maxEdges, path, overwrite)` | `exportPath` (`path` and optional `maxEdges` of `export`) | the JSON or graph of the drawing (optionally capped at `maxEdges` edges) written to a `.json` file by the app, as UTF-8; a text of any size never crosses the pipe |

The picture is the one `CadRender` draws from a file: the same renderer, fonts and colours, so that a picture of the app's drawing
and a picture of the same drawing read from its file are the same pixels. A drawing of 81 000 lines, circles and texts drawn
800 pixels wide comes back as a PNG of 788 KB in 0.1 s once the app has its display, where the whole drawing as DXF text is 6.3 MB. The
app draws on its window's thread, so its window does not answer for as long as the picture takes: a drawing of 10 699 entities that place blocks of 961 305
entities takes 9.9 s the first time, while the app builds the display of the layout, and 0.3 s after. A path is a full path with the extension of the kind (`.pdf`, `.svg`, `.dxf` or `.dwg`, `.json`) that is not the open drawing's
own file, and a file that is there is refused unless `overwrite` is true.
A picture is never over 64 MiB, and an `export` with no `path` is refused over 64 MiB of UTF-8 text, in words that name `path`: `ExportToFile` is the way for a text that large. `objectsShallow`, `block` and `find` share the same 64 MiB reply cap. `ExportToFile` against an app that does not announce `exportPath` throws before it sends anything. A request that writes a file refuses the drawing's own file (matched by Windows file identity at any path length when it exists on disk — covering paths over 260 characters, 8.3 short names, directory junctions, links, administrative shares and `\\?\` / `\\?\UNC\` / `\\.\` / `\\.\UNC\` paths — and by case-insensitive path when neither file exists), the file of another drawing open in the app, a target whose identity cannot be verified against an open drawing (for example a self-referencing junction, an access-denied file, or an unreadable open drawing that could alias the target, refused as `"Cannot tell whether ... is an open drawing's file"`), a file that is there unless `overwrite` is true, a full path that is not one (including shareless UNC paths such as `\\server\out.json` and `\\.\UNC\` paths whose `..` segments climb out of their share), invalid extended or device paths (such as `\\?\` with forward slashes, `.` or `..`, empty segments, names ending in a space or dot, non-drive/UNC roots or an unreachable `\\?\UNC\` share), and I/O or access errors while creating folders, writing the file or reading its size (such as a PDF locked by a viewer) in words; a request whose layout, sheet, scale, paper or file write fails leaves no file and no newly created empty folder. `SaveAs` applies the same path validation and cross-drawing file-identity check (while still allowing saving over the drawing's own file), and saves `.dwt` drawing templates with default template options (empty description and the drawing's `MEASUREMENT`) without opening a dialog.

The host brings the drawing code, as it brings the picture of its canvas: a host that implements `ICadRemoteOutput` (the app's own
window does) draws and plots; a host that leaves it out (a plugin's, a test's) refuses the picture, SVG and plot requests with "This
OpenCAD2D cannot draw from outside". The copy, the audit, the timing of a regen and the export are the engine's and need no host. A
program that gets either refusal reads the whole drawing with `GetDatabase()` above and draws it in its own process, as it did before
these requests were added.

`drawing.GetMultileaderStyles()` and `drawing.GetTableStyles()` list the styles of the Multileader Style Manager and the Table Style
dialog without that copy (the request `annotationStyles`, with `kind` set to `multileader`, `table`, or omitted to return both). A multileader style comes with
its name, text style, text height, arrowhead and its size, the landing's length and gap, the overall scale, whether it is annotative
and whether it is the current one; a table style (`CadRemoteTableStyle`) with its name, description, margins, title/header visibility,
whether it is the current one, and the `Title`, `Header` and `Data` cell styles (`CadRemoteTableCellStyle`, each carrying its own text
style and text height). Lengths are in millimetres as drawn, and the styles are sorted by name without regard to case, then
ordinally. A `kind` that is neither `multileader` nor `table` (when supplied) is refused in words. A multileader or table read with `GetObject` carries a copy of
its style (`MLeaderStyle`, `TableStyleName`) with its actual settings in the small drawing it travels in (`CadMLeaderStyleSettings.Of`
and `CadTableStyleSettings.Of`).

`drawing.GetLayouts()`, `drawing.GetLinetypes()` and `drawing.GetBlocks()` likewise answer without copying the drawing (the requests
`layoutDetails`, `linetypeDetails` and `blockSummaries`). `GetLayouts()` lists the spaces in tab order (`Model` first, then by tab order
and name) with the paper name, width and height, paper units (`millimetres`, `inches` or `pixels`), plot rotation in degrees, the number
of entities, whether the space is model space or current, and each paper-space viewport (`CadRemoteViewport`: handle, number, centre,
width and height on paper, view centre and height in model space, custom scale and `1:n` ratio, locked, on and the layers frozen in it).
`GetLinetypes()` lists every linetype, `ByBlock` and `ByLayer` included, sorted by name without regard to case, with the description,
pattern length and dash lengths. `GetBlocks()` lists the blocks the drawing itself can insert (leaving layout blocks, `*` and anonymous
blocks, external references and `xref|block` records out), sorted by name without regard to case, with the entity count of each, without
copying the objects of every block (`drawing.Blocks` still reads the `DxfBlockTableRecord` copies with their objects, loaded
external-reference blocks included).

### Objects and blocks without their blocks

`drawing.GetObject(handle)` and the answer of an edit bring, with each INSERT, the whole definition of its block and of every block
that one inserts, so reading one INSERT of a block of 2 000 lines is an answer of 254 467 bytes, and of 20 000 lines 2 540 635, and a
drawing whose INSERTs place blocks that nest can answer with most of the drawing. Two calls read without that:

- `drawing.GetObjectsByHandle(handles)` (the request `objectsShallow`) reads objects by their handles, 500 to a request and as many
  requests as the handles need, in the order asked; a handle with no object is left out. Each **named block** an INSERT places
  comes as a block of its name that holds only its attribute definitions (the lines of the 2 000 are not in it), so the same INSERT
  is an answer of 6 724 bytes whether its block holds 20 lines, 2 000 or 20 000. A **viewport** comes too, as any object
  (`GetObject` leaves a viewport out, and a program that wanted one had to copy the whole database with `GetDatabase`). Each is a
  copy with its handle in the app in `HandleOf`. An INSERT read this way and written back with `Modify` in the same drawing leaves
  the block of the drawing as it is: the drawing's own block of that name wins over the one in the commit, as it does for every
  INSERT. What a shallow read does **not** cut is listed below.
- `drawing.GetBlock(name, skip, take)` (the request `block`) reads a block a page at a time: the block (name, base point, units, flags)
  with all its attribute definitions and the `take` entities from `skip`, 500 at most, as a `CadRemoteBlockPage`, which also says
  `Total`, the entities the block holds that are not attribute definitions. A block of 100 000 lines is read in 200 pages, each of
  under a megabyte, and the 40 000 blocks of a large drawing are not copied to read one. `take` 0 gives the attribute definitions
  alone, which is all that inserting a block with attributes needs. An INSERT among the entities places a block of its name with its
  attribute definitions only; read that with `GetBlock` in turn. It is null where the drawing has no block of the name, and answers
  the blocks `drawing.Blocks` lists (so `grid|TAG` of a loaded reference, not a layout or `*D1`).
  `drawing.GetBlock(name, skip, take, dynamic: true)` also gives a dynamic block whole as `Dynamic`: all its entities, its parameters and
  its actions, in a small drawing of its own, whatever page was asked for, since what makes a block dynamic names entities a page does
  not hold (a door of four lines read with `take` 2 has two lines in `Block` and four in `Dynamic`). Ask for it once, with the first
  page: it comes whole with each request that asks, and the pages without it stay under a megabyte. The named plain blocks the
  definition inserts arrive as stubs, as the INSERTs of a shallow read do. `Dynamic` is null for a block that is not dynamic, when
  `dynamic` is not asked for, for a block of more than 100 000 objects or one that does not fit what is left of the answer's 64 MiB, and for
  an app of an older version.

What is shallow and what is not, exactly. Left to attribute definitions: every **named** block an INSERT among the objects places, and
every named block that one of the blocks below inserts. Still carried whole, because an INSERT of them cannot be cut: the
**anonymous block** an INSERT places (the `*U` of an associative array or of a dynamic block, a dimension's `*D` picture), and a
**dynamic block's definition** (what makes the INSERT of it dynamic), with the objects they hold themselves; the named blocks they
insert are stubbed in turn, so an array of an INSERT of a block of 2 000 lines is the array's INSERTs and the block's attribute
definitions, not 2 000 lines. Carried as always: what other objects bring, as the blocks of a multileader or a table and a
dimension's arrowheads. The objects in the blocks carried whole are counted before anything is built: more than 100 000, and the
request is refused in words that say so, where a read of one block at a time with `GetBlock` is the way to see it. A named dynamic block
is carried whole in the request that names an INSERT of it, so a dynamic INSERT written back is still dynamic.

A dynamic block given to `AddRecords` (or to `CadTableRecords.Add`, which a commit writes its blocks with) is written dynamic too: its
parameters and actions, and the INSERTs placed after it, take a value as the block they were made as; into a drawing older than R2000 it
is written as a static copy, as before.

An INSERT read this way **goes back only into a drawing that has its block**. The block in the answer is a stub: put into a drawing
that has no block of that name (another drawing, or the same one after the block was renamed or purged), it would be made there with
its attribute definitions and no objects. `Insert` or `Modify` of such an object, committed to such a drawing, is refused with the name
of the block and the advice to read the object with `GetObject` or `GetObjects`, which bring the whole block, or to make the block in
the drawing first; nothing is applied. A drawing that has the block takes it and keeps its own.

The two words `objectsShallow` and `block` are in `app.Features`. Both calls need them: an older app refuses the request ("does not
know the request"), and a program that has to work with one asks `Features` first and falls back to `GetObject` and `Blocks`. The
MCP server does so itself (see [MCP](mcp.md)). The edit calls (`Move`, `Copy`, `Rotate`, `Scale`, `Mirror`, `Offset`) still return
the objects with their blocks, as before; the MCP server asks the app, in its commit, to leave them out (the commit's `shallow`
member, taken by an app that announces `objectsShallow`).

## Finding entities in the app

`drawing.GetObjects(filter)` and the MCP server's query tools used to read every entity of a layout, and with them every block the
INSERTs place, to count or filter them in the caller; on a drawing whose model space holds about 10 000 entities that insert blocks
of a million, the answer was most of the drawing, over the channel's 512 MiB, and the app's window was frozen while it was built.
`drawing.Find(request)` (the request `find`) does the filtering, counting, grouping and paging in the app and sends only the numbers
and one page:

```csharp
CadRemoteFindResult found = drawing.Find(new CadRemoteFindRequest
{
    Layout = "Sheet1",            // null is model space
    Kinds = new[] { "LINE", "CIRCLE" },
    GroupBy = "layer",            // kind, layer, block or color; null for no groups
    Skip = 0,
    Take = 5,                     // 0 to 500; 0 gives the counts alone
    WithObjects = true,           // the page's objects, as GetObjectsByHandle reads them
    WithBoxes = true,             // the box each takes as drawn
});
// found.Total rows passed; found.Groups has the count of each layer; found.Rows is the page.
```

A request narrows by `Kinds` (DXF names), `Layers`, `Colors` (the colour each entity is drawn in: a by-layer entity has its layer's),
`Linetypes` and a `Box` (what is drawn inside or across it, the box each entity takes as drawn grown by a thousandth of a
millimetre), each left null to let everything through, and `Handles` to look at those entities only. `Rows` says what a row is:
`entities` (the default), `texts` (a row for each TEXT, MTEXT and multileader text, and for each attribute of an INSERT; `Styles` and
`Contains` keep some of them, and `CadRemoteFindRow.RowIndex` says which of its entity's rows it is) or `dimensions` (`Types` and
`Styles` keep some). `GroupBy` counts the rows by `kind`, `layer`, `block` (the name each INSERT places) or `color`, in order of key,
and `Measure` (`length` or `area`) adds up the groups' lengths or areas: each group gives its count, how many rows had no such
measure, and the sum, least and greatest. `Like` (the handle of an entity) with `Match` keeps the rows that are the same as it in
kind, layer, colour, linetype, text style or block, in the layout the entity is in; `Selectable` leaves out a layout's own viewport
as selecting everything does; `WithExtents` adds the box everything of the layout takes as drawn. The app answers at most 10 000 groups,
and a request for more is refused in words that say to narrow it.

The answer is as long for a drawing of 2 000 blocks as for one of 4 000, and no longer for one of 10 000 entities in model space and
nearly a million in blocks: the MCP tools asked for 5 rows of it (`info`, `count_entities`, `query_entities` of INSERTs, `get_texts`,
`get_dimensions`) answered in 10 to 190 milliseconds with 834 to 3 258 bytes. The rules (which entity passes, what a text row is, how a group is keyed and
ordered) are written once, in `CadEntityQuery`, which the MCP server's file backend runs as well, so a file and an app give the same
answer. The boxes are the display list's, which the app has built for a layout it has drawn; asked of a layout it has not drawn, the app
builds it first, which on a headless app and a drawing of 2.3 million display items is 12 seconds once (the index over it is half a second).

`drawing.GetBounds(layout, skip, take)` gives one page of the rows `GetBounds(layout)` gives, in the same order, with
`CadRemoteBounds.Total` the number of rows the layout has; the app cuts the page, so a page of five rows is a few hundred bytes whatever the layout holds.
An older app ignores `skip` and `take` and answers every row, with no `total`: the call sees that and cuts the page itself, so the result is the same.

The word is `find` in `app.Features`; an older app refuses the request, and the MCP server's tools then read the layout the way
they did and run the same rules on it, adding to a failure for the size of the answer that the app is older than the server.

## Measuring before placing

`drawing.Measure(entity)` asks the app what an object would take once added, without adding it, as a `CadRemoteMeasurement`: `Box`
(four numbers, none where nothing is drawn) and `Frames` (five numbers a word: its first corner, width, height and angle). The
object travels as a small drawing, as an insert does (including block references made in code, referenced by name or read shallowly from the app — pulling the drawing's block definition when needed and refusing a missing block), and is drawn
by the app's own code in the app's own styles and fonts without keeping a stale style cache; a
dimension names the style it is drawn in, and a style the app has not is a `CadRemoteException`. `drawing.MeasureLeader(style, arrowX,
arrowY, landingX, landingY, words, scale)` is the same for the multileader of words MLEADER would make. `drawing.GetFreeSpace(layout,
minX, minY, maxX, maxY, kinds, margin, minWidth, minHeight, tolerance)` gives the empty rectangles of a frame, the largest first, as
a `CadRemoteFreeSpace` (`Boxes`, four numbers a rectangle), and `drawing.Fits(layout, x, y, width, height, rotation, kinds, margin,
tolerance)` says whether one candidate place is free. They are the requests `measure`, `measureLeader`, `freeSpace` and `fits` and the
answers of [`CadMeasure` and `CadSpatial`](display.md#measuring-before-placing) in the app. Python has them as
`drawing.measure_text`, `measure_mtext`, `measure_dimension`, `measure_leader`, `free_space` and `fits`.

## Edits for the MCP server

The [MCP server](mcp.md) attached to the app uses two more requests, which the library keeps to itself. `make` asks the app to
make one edit of the core in one call, as `CadMake` does (the Properties palette's rows set on objects, the words of a text changed, the
cells of a table filled, a layout's sheet, a layer renamed or deleted, a viewport's scale and frozen layers, an attribute set, a
layer's or a style's being current, the handles of a layout, a hatch of the objects of some handles): one undo step, or part of the one `UNDO Begin` opened. The kind `hatchFromHandles` (announced as the feature `hatchFromHandles`) takes `handles` of closed polylines, circles, whole ellipses, or lines, arcs, open polylines and elliptic arcs that join end to end into a closed outline, and `layout`, `pattern`, `scale`, `angle` (degrees), `layer`, `color` and `linetype`; it reads those objects in the app and nothing else of the drawing, and answers the handle of the hatch, which the MCP server's `add_hatch` gives the same from a file. An app that does not announce it is not asked: the server reads the objects itself. `feedSelection`
answers the object prompt of the command running in the drawing with objects given by handle, as a pick does, so that a tool
never has to find them by a point. A line holding only the Esc character sent as part of a `command` request ends the command
running, and the commands it was nested in, as `^C^C` does (a single Esc in the window takes -LAYER back from a nested prompt to its option prompt, which a program that cancels does not want).

A command started by typing takes the objects the user has selected (PICKFIRST) as its own before it asks for any: `COPY` with a line
selected writes `1 found` and waits at the base point. A `command` request with `ignoreSelection: true` starts the command with no
selection implied, as with PICKFIRST 0, so that it asks `Select objects:` and a program answers it with `feedSelection`; the user's
selection and its grips are left as they were, also when the command ends. An app that announces the feature `ignoreSelection`
(see [What the app can do](#what-the-app-can-do)) takes the flag; an older app ignores it.

## Layers and layouts

`drawing.Layers` lists the layers in the order of the table, each a [`CadRemoteLayer`](xref:OpenCAD2D.Remote.CadRemoteLayer)
with `Name`, `IsOn`, `IsFrozen`, `IsLocked`, `IsPlottable`, `Color` (an AutoCAD index or a true colour), `Linetype`,
`LineWeight` and `Description`. They are copies, asked of the app each time.

```csharp
drawing.AddLayer(new CadRemoteLayer("Bolts") { Color = DxfColor.FromRgb(10, 200, 30), Description = "Bolt marks" });
drawing.Insert(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { Layer = "Bolts" });

CadRemoteLayer steel = drawing.Layers.Single(l => l.Name == "Steel");
steel.IsLocked = true;
drawing.ModifyLayer(steel);

drawing.CommitChanges();     // one undo step: the layer made, the line on it, Steel locked
```

The app refuses, with nothing applied: a name AutoCAD does not take for a layer (`A<B`, or a new layer with `|` such as
`Base|Steel`) or a layer of that name already (either case), a linetype the drawing does not list or `"ByLayer"` / `"ByBlock"`
(even though the linetype table lists them), a colour index outside 1 to 255, an invalid 24-bit true colour (or any true colour
on a drawing older than AutoCAD 2004 but a DWG of AutoCAD 2000), an invalid lineweight (including `ByLayer` or `ByBlock`, except when modifying a layer
without changing its existing non-standard lineweight), a layer to modify that is not
there, and the freezing of the current layer. `ModifyLayer` is allowed on an external-reference layer (`Base|Steel`) and marks
its overridden properties as XREF layer overrides; `AddLayer` and `CurrentLayer` still refuse it.

`drawing.CurrentLayer` reads and sets the layer new objects are drawn on, as the layer box does; setting a frozen layer is
refused. `drawing.Layouts` lists the tabs in the order they are shown (`Model`, `Layout1`...) and `drawing.CurrentLayout` reads
and sets the tab shown, as clicking it does: the switch is an undo step of its own (`LAYOUT`), the drawing is shown first, and
a command running in it refuses it. `GetObjects(new CadObjectFilter { Layout = "Layout1" })` reads a layout's objects, and
`Insert(entity, "Layout1")` puts one there.

`drawing.Blocks` reads copies of the blocks with their objects, sorted by name without regard to case; the blocks of the layouts
and those AutoCAD names itself (`*D1`) are left out. An external reference attached and loaded brings the blocks of its drawing,
as AutoCAD lists them in its block table: `grid|TAG` for the block TAG of the drawing `grid`, its `IsDependent` and `IsResolved`
true and its objects the drawing's own (a line of TAG on WALL is on WALL there, not on `grid|WALL`). They are held while the
reference is loaded: none for one unloaded or whose file is gone, and none in the app's own drawing or the file it saves, as
AutoCAD writes none. Python's `drawing.blocks` gives the same, from outside and from inside the app.

`drawing.Extents` reads the extents the header of the drawing holds (`EXTMIN` and `EXTMAX`) as a `CadRemoteExtents` with `Min`,
`Max` and `IsEmpty`: a drawing with nothing drawn has the empty box a header starts with, whose least corner is above its
greatest. It is the request `extents` of the channel, and what the `DrawingInfo` tool of the Pythons folder writes on its
`Extents:` line (`drawing.net.Extents` in Python).

## The view, selection and variables

A program can move the drawing's view, keep named views, take objects by an area and read and set system variables as the app's
own plugins do through [`CadEditor`](plugins.md#the-editor-the-view-selection-and-variables): each call is the command of its
name run in the app, and the app answers as the command would. The view calls work on the drawing the app shows (`Activate()`
it first), since only its session holds the canvas's view: asked of another drawing they are refused with
`The drawing B.dxf is not the drawing shown: activate it first.` The rest (`Regen`, `NamedViews`, `DeleteView`, the variables
and the selections by area) work on any open drawing.

```csharp
drawing.Activate();
drawing.ZoomExtents();                                           // ZOOM Extents
drawing.ZoomWindow(new GeoPoint2(0, 0), new GeoPoint2(10, 10));  // ZOOM Window, no margin
drawing.Pan(new GeoVector2(10, 0));                              // -PAN: the drawing moves 10 to the right
drawing.ZoomCenter(new GeoPoint2(50, 50), 20);                   // ZOOM Center, a height of 20
drawing.ZoomScaled(2);                                           // ZOOM 2X
bool back = drawing.ZoomPrevious();                              // false where none is saved
CadRemoteExtents shown = drawing.CurrentView;                    // the part of the space the canvas shows

drawing.SaveView("Plan");                                        // -VIEW Save
drawing.RestoreView("plan");                                     // -VIEW Restore, letters of either case alike
IReadOnlyList<string> views = drawing.NamedViews;                // -VIEW ?'s order

IReadOnlyList<DxfEntity> inside = drawing.SelectWindow(new GeoPoint2(-1, 5), new GeoPoint2(101, 35));
IReadOnlyList<DxfEntity> across = drawing.SelectCrossingWindow(new GeoPoint2(50, 15), new GeoPoint2(60, 25));
IReadOnlyList<DxfEntity> all = drawing.SelectAll();

drawing.SetVariable("LTSCALE", 2.5);                             // setvar
double scale = (double)drawing.GetVariable("LTSCALE");           // getvar: an int, a double, a string or a double[]
```

The points and vectors are 2D, in the world and the units of the drawing. In a drawing with a line from (0, 0) to (100, 0) and a
circle about (50, 50) of radius 25 that the app shows with no window (942 by 534 pixels, 10 units high about the origin: the
Remote test server and the tests of the app), `ZoomExtents()` makes `CurrentView` (-23.502, -4.167) to (123.502, 79.167) and
`ZoomWindow((0, 0), (10, 10))` (-3.820, 0) to (13.820, 10). `HasWindow` says whether the app shows the drawing in a window
(the `view` answer's `window`): false there, true in the app, where the canvas has its own shape and so a view of its own.

- **Variables kept by the app.** One the app keeps in its settings and not in the drawing (PICKBOX, AUTOSNAPSIZE) is
  written to the settings a second after the last change a program made, at once when a drawing closes or the app ends;
  a program that sets 1,000 in a row writes the file once or twice, not 1,000 times.
- **Undo.** Each view call is a step of the app named `ZOOM`, `PAN` or `VIEW`, a variable the drawing keeps `SETVAR`; inside a
  [run](#the-channel-of-the-tools-and-runs) they join the run's step, which U takes back whole.
- **Selection** gives copies as `GetObjects` does, with `HandleOf` and `Modify` working on them, in the order the space lists its
  objects, and leaves the objects the user selected selected: `Select(handles)` changes them. `SelectWindow` and
  `SelectCrossingWindow` are held to the view where the app has a window, as the Window and Crossing options are. On an app that
  announces `selectedHandles` in `Features`, `selected` also takes `handlesOnly: true` to return `handles` alone without packing
  entity DXF (leaving viewports out, as `selected` does).
- **Refusals** come in the words of the editor: `The window has no width or no height.`, `The system variable NOSUCH is not
  known.`, `The value 7 is refused for LUNITS.`, `The drawing has no view named Corner.`
- **The requests** are `zoom` (`how`: `extents`, `window`, `objects`, `center`, `scaled`, `previous`), `pan`, `regen`, `view` (reads;
  sets where `min` and `max` are given), `namedViews`, `saveView`, `restoreView`, `deleteView`, `variable` and `selectArea`
  (`how`: `all`, `window`, `crossing`). They are new words of protocol version 1: an older app answers `OpenCAD2D does not
  know the request zoom: it is of an older version.`

## Edits in one call

A program can move, copy, turn, scale, mirror and offset objects as the app's own commands do, with the calls of
[`CadEditor`](plugins.md#the-editor-edits) run in the app:

```csharp
DxfLine line = (DxfLine)drawing.GetObject("2F");
IReadOnlyList<DxfLine> moved = drawing.Move(new[] { line }, new GeoVector2(10, 5));        // MOVE: (10, 5) to (110, 5)
IReadOnlyList<DxfLine> copies = drawing.Copy(new[] { line }, new GeoVector2(0, 50));       // COPY: new objects, new handles
IReadOnlyList<DxfLine> rows = drawing.Copy(new[] { line }, new[] { new GeoVector2(0, 50), new GeoVector2(0, 100) }); // two copies, one step
drawing.Rotate(copies, new GeoPoint2(0, 0), Math.PI / 2.0);                                // ROTATE, radians
drawing.Scale(copies, new GeoPoint2(0, 0), 2.0);                                           // SCALE
IReadOnlyList<DxfLine> mirrored = drawing.Mirror(copies, new GeoPoint2(0, 0), new GeoPoint2(0, 10)); // MIRROR, sources kept
IReadOnlyList<DxfCurve> offsets = drawing.Offset(line, 5.0, new GeoPoint2(50, 10));        // OFFSET, one pick, distance typed
IReadOnlyList<DxfCurve> through = drawing.Offset(line, new GeoPoint2(50, 30), true);       // OFFSET Through, source erased
```

- **One commit.** What is queued (`Insert`, `Modify`, `Delete`, the layers) and the edit are one `commit` request, so one undo
  step of the app, `REMOTE`, and the new copies come back in its answer: a copy has no handle until it is applied, so an edit
  cannot be a queued entry. Inside a [run](#the-channel-of-the-tools-and-runs) the edits join the run's step, which U takes
  back whole. A refusal anywhere applies nothing, the queued changes included, and empties the queue, as `CommitChanges` does.
- **What it takes and gives.** The objects are copies this drawing gave (`HandleOf` finds their handles; one made in code, one
  of another drawing or one still queued by `Insert` is an `ArgumentException`), and the return is fresh copies as the app has
  them after the edit: the same handles for `Move`, `Rotate`, `Scale` and `Mirror(..., eraseSource: true)`, new handles for
  `Copy`, `Mirror` with the sources kept and `Offset`, each of its own type (`DxfLine`, not `DxfEntity`). An empty list is no
  request. `Copy` with a list of displacements makes the copies of the first displacement, in the order of the objects given, then
  those of the second, and so on: three lines and two displacements give six copies, in one commit and one undo step, with one
  `transform` operation of `how: "copy"` for each displacement. It writes nothing on the command line and does not touch what the
  user has selected, which a typed COPY would take (see `ignoreSelection` above). No displacements make no copy and send nothing.
- **The same meaning as in the app.** The numbers and the refusals are those of [`CadEditor`](plugins.md#the-editor-edits): an
  object erased since it was read, inside a block, on a locked layer (`The object 2F is on the locked layer Steel.`) or
  whose owner allows only moving (`This line belongs to the model and can only be moved.`) is refused with these words in
  a `CadRemoteException`; a scale factor or an offset distance that is not above nought, or a number that is not finite, is
  an `ArgumentOutOfRangeException` before anything is sent; a mirror line shorter than the app's tolerance is refused by the
  app. The angle is in radians, counter-clockwise, and a point is of the world.
- **The request.** Edits are two new operations of `commit`, still protocol version 1: `{op: "transform", how: "move" | "copy" |
  "rotate" | "scale" | "mirror", handles, dx, dy, x, y, angle, factor, x2, y2, eraseSource}` and `{op: "offset", handle,
  distance, x, y, through, eraseSource}`. The answer adds `edited`, one list of handles per edit operation in order (the objects it gives back), and
  `objects`, what `get` answers for all of them (`objects` is omitted when the `commit` sets `handlesOnly: true`, returning `edited`
  handles alone). A `delete` operation also accepts `refuseLocked: true` on an app that announces `refuseLockedDelete` in
  `Features`, refusing objects on locked layers in the app without a separate read; the lock looked at is the one the layer has once the whole commit is made, whatever the order of its operations (a `delete` written before a `modifyLayer` that locks the layer is refused, one before a `modifyLayer` that unlocks it goes through), as a commit makes its layer changes before its object changes. A ticket of an object not committed is refused as a handle the drawing has
  not, as `Delete` refuses it in the client.
- **Offset through a point, and with the source erased.** `Offset(curve, through, eraseSource)` is OFFSET with its Through and Erase
  options: a line from (0, 0) to (100, 0) offset through (50, 30) adds a line from (0, 30) to (100, 30) on the layer of the line, and
  with `eraseSource` the line is erased in the same undo step (an undo brings the first back and takes the second away). The request is
  the `offset` operation with `through: true` in place of `distance`, and `eraseSource: true` for the Erase. Nothing is typed in the
  app: OFFSET's remembered settings (its Erase option, the distance `OFFSETDIST`, its layer option) are not read or changed, and the
  copies are on the layer of the curve. An app that does not announce `offsetThrough` in `Features` does not read these two members:
  it would take the request for an offset by no distance and refuse it.
- **The handles of what was queued.** The answer to a `commit` carries the handles of the objects inserted in it, in the order
  of the `Insert` calls, with an edit as without one. After `Copy`, `Offset` or any edit, `drawing.HandleOfTicket(ticket)` gives
  the handle of an `Insert` sent with it, from that answer and with no request, where `GetObject(ticket)` and `HandleOf` ask
  the app once for each: a thousand inserts and a `Copy` are one request, and their thousand handles are read in under a
  millisecond (about 280 ms by `GetObject`).

## Undo, redo and groups without typing

`drawing.Undo()`, `drawing.Redo()`, `drawing.BeginUndoGroup()` and `drawing.EndUndoGroup()` use the app's undo list as U, REDO and
`UNDO BEgin` and `UNDO End` do, and write **nothing on the command line and nothing in its history**: a program that typed `U` or
`UNDO BE` left `Command: U  REMOTE` lines in the user's history, and its words could be taken as answers to a command the user had
started.

A command a program types through `SendCommand` leaves an undo step only if it changed the drawing; the same command typed in the window
always leaves one, a step of no edits where it changed nothing (AutoCAD 2021), so that a program's `Undo()` takes back the last change and
not an inquiry.

```csharp
drawing.BeginUndoGroup();                       // the commits until the end are one step
drawing.Insert(line1); drawing.CommitChanges();
drawing.Insert(line2); drawing.CommitChanges();
drawing.EndUndoGroup();

CadRemoteUndoResult back = drawing.Undo();      // takes both lines away: Done is true, Name is "GROUP REMOTE REMOTE"
CadRemoteUndoResult again = drawing.Redo();     // puts both back
CadRemoteUndoResult none = drawing.Redo();      // Done is false: there was nothing taken back
```

A redo puts back all that the undo before it took, as REDO after U does: after `Undo(3)` one `Redo()` puts the three steps
back, and so does a `REDO` the user types.

- **The answer.** `CadRemoteUndoResult.Done` is true where at least one step was taken, and false where the list had none to give
  (the first undo of a drawing just opened, a redo after nothing was undone): the app's own answer, not a reading of its command line.
  `Name` is the step's name as U writes it (`REMOTE` for a commit of a program, `LINE`, `GROUP LINE CIRCLE` for a group). `Undo(count)`
  takes up to 1 000 steps newest first, and a group closed by `EndUndoGroup` counts as one. A group still open is not left: the
  undo takes back its steps and then answers that nothing was done, as U does.
- **A command of the user is never answered for.** While the user has a command running (the LINE they are drawing), `Undo`,
  `Redo`, `BeginUndoGroup`, `CommitChanges`, `Make` (except the read-only `Make("handles", ...)`), `PickPoint`/`PickObject`/`PickObjects`, `TakeSnapshot`, `Reset`,
  `CurrentLayout`, `AddLayout`/`SetPageSetup`/`AddViewport`, `Close`, `Save`/`SaveAs` (which end the user's command as Esc does) and the setting of
  `CurrentLayer`, `CurrentDimensionStyle`, `SetVariable`, `SaveView` and `DeleteView` (which would join its undo step; the zoom and pan calls, `SetCurrentView` and `RestoreView` are transparent, as in AutoCAD, and are not refused) are all refused with a `CadRemoteException` in one shared sentence:
  `The app is busy with a command of the user: LINE. A command is running in the app: end it (answer it or press Esc) and try again. Nothing was undone.`
  (ending with `Nothing was redone.`, `Nothing was grouped.`, `Nothing was changed.`, `Nothing was picked.`, `No snapshot was taken.`,
  `Nothing was reset.`, `The layout was not switched.`, `The layout was not added.`, `The layout was not set up.`,
  `The viewport was not added.`, `Nothing was closed.`, `The drawing was not saved.`, `The current layer was not changed.`,
  `The current dimension style was not changed.`, `The variable NAME was not set.` or `The named view was not changed.`). A run of a tool saves and sets in its own drawing, where the command running is its own. Where the command is a program's own run it reads
  `The app is busy with a command: NAME.`, and where an edit group is open with no command current,
  `The app is busy: the drawing is in the middle of an edit group.`. Nothing is typed, cancelled or changed, and
  the user's command and selection go on as they were. `EndUndoGroup` is never refused, so that a group a program began is always closed. A group a program began is also closed when its connection goes away (the program is killed, or its pipe breaks), so the next edit of the drawing is a step of its own and not one more in the dead program's group; a group begun after it by another program is that program's, and is left open.
- **The requests.** `undo` (`count`, answers `done` and `name`), `redo` and `undoGroup` (`action` `begin`, `end` or `cancel`), announced as the
  features `undo`, `redo` and `undoGroup` (and `undoGroupCancel` for the `cancel` action), still protocol version 1. The MCP server's `undo`, `redo`, `run_plan` and the tools that
  group their steps use them when the app announces the words, and type as before for an app that does not.
- **A group that failed is cancelled.** The `cancel` action of `undoGroup` ends the group the connection began and takes back
  the steps it made, forgetting them, so that a program whose work failed in the middle leaves the user's undo list as it was:
  a group of two lines, cancelled, takes both lines away and leaves nothing to `Redo`, and one U then takes back the step before
  the group. A group that made no step takes back nothing of what came before it, and a connection that began no group cancels
  nothing. It is never refused for a command of the user, which then has no step taken back. The MCP server uses it when a tool
  that groups its edits (`create_layout`, `add_viewport`, `define_block`, `offset`) fails after its first edit; on an app that does not announce
  `undoGroupCancel` the group is only ended, and the steps made before the failure stay as one step of U.
- **Dry-run file-write guard.** The `dryRun` request (`action` `begin` or `end`, announced as the feature `dryRun`; the MCP
  server sends it for a dry-run plan on an app of this version, and an older app without the feature gets no runtime guard). While a dry run is active on a drawing, the app refuses every save, export, and plot
  to a file—whether via a Remote request (`save`, `saveAs`, `saveCopy`, `plotPdf`, `publishPdf`, `exportSvg`, `export` with a
  `path`), a typed command or script line, AutoLISP `(command ...)` / `(command-s ...)` / `(vl-cmdf ...)`, or AutoLISP `open`
  (`"w"`/`"a"`), `vl-file-copy`, `vl-file-rename`, and `vl-file-delete` targeting the drawing's own file—with
  `Saving, exporting, or plotting to a file is not allowed during a dry run.` Any dry-run guard held by a client is released
  automatically if the connection drops. A dry run a tool begins inside its run (its request carries the run's number) ends
  with the run, however the run ends: the tool ends it, the user presses Esc, or the tool dies, so that a drawing is never left
  refusing every save. Each owner ends only what it began: an `end` from a connection outside the run, or from inside it for a
  level a connection began, ends nothing, and no level is ended twice. When the window's own Ctrl+S meets a dry run, it says
  `Cannot save <path>: Saving, exporting, or plotting to a file is not allowed during a dry run.` on the command line. An older app that does not announce `dryRun` has no app-side runtime guard.

## Commands

`drawing.SendCommand("ZOOM E ")` types on the drawing's command line as the user does, words parted by spaces going in one by
one, and returns when the command ends or after 30 seconds, with what the command line wrote. The drawing is shown first,
since a command works on the drawing the user sees. A command that asks the user for a point stays running after the time,
the result says so, and the command goes on in the app; type the answer with another `SendCommand`, or let the user give it.
Where Esc stops a long work the text started, the words and lines of the text after it are dropped, not typed at the
`Command:` prompt.
A program that goes away while the app works for it, its process ended or its connection closed, stops a long work that can
be stopped, an AUDIT, a RECOVER, a plot or a picture among them: the app takes it back as at Esc, with no undo step, and
writes no file. An app that announces
`work` also lets a client ask, over a second connection, how far the work of a request has got and stop it while the client
stays; the MCP server attached to an app uses it for the progress and the cancel of `audit` and `open_drawing`, and for the
cancel of `plot_pdf`, `publish_pdf`, `export_svg` and `render_png`. A plot, a publish, an SVG or a picture a program asked for
and the user stopped by Esc fails with a `CadRemoteException` whose `IsCancelled` is true.
`drawing.Save()` and `drawing.SaveAs(path, version)` write the file (`SaveAs("A-101.dwg", "AC1024")` writes a DWG of
AutoCAD 2010); `SaveAs` makes the new path the drawing's name from then on. While the drawing remains open, the `command`
answer also includes its updated `document` entry so `Name`, `Path`, `IsActive` and `IsModified` reflect commands such as
`SAVEAS` right away. `IsModified` is told with the answer to every request about the drawing, so that after a
`SaveAs` and an `Undo` it is `true`; with the refusal of a request that failed, with the lines, commands and end of a
tool's run, and, for another drawing that a command changed, with that command's answer. An app of an older version says
nothing of these, and the value is the one it said last.
`drawing.IsReadOnly` says that the app has the drawing [open read-only](app.md#drawings-in-use-and-read-only-drawings),
and `drawing.ReadOnlyReason` why; `Save()` of such a drawing is refused, and `SaveAs` to another file makes it writable.
Where the server of a share did not answer while a request was done, so that a template, a linetype file, a hatch
pattern, a font or a reference on it was left out, `app.LastWarning` says so, `"The server \\plans\drawings has not
answered yet."`, until the next request; it is null where there is nothing to say.
`drawing.ReadLosses` lists what of the file the app could not read, a sentence each, as its command line says it: saving
over the file loses it. It is empty for a file read whole.

## Asking the user to pick

A pick starts a command of its own on the drawing's command line. The drawing is shown, the prompt appears, and the
user answers as they answer any command: a click on the canvas with the snaps on, a point typed, a window drag, Enter.

```csharp
GeoPoint3 corner = drawing.PickPoint("Pick the corner of the frame");
GeoPoint3 end = drawing.PickPoint("Pick the end", corner);        // a rubber band from the corner
IReadOnlyList<DxfEntity> bars = drawing.PickObjects("Select the bars to dimension");
DxfEntity plate = drawing.PickObject("Select the plate");
```

- `PickPoint` gives a point in world coordinates, its Z nought (the presenter draws in two dimensions).
- `PickObjects` asks "Select objects:" until Enter, with every way the user selects: click, window, crossing. Objects the user
  had selected before the call are taken at once, as the app's commands take them (and the selection is cleared when the
  pick ends). The objects come back in the order of their handles, as copies that `HandleOf` and `Modify` work on.
- `PickObject` ends on one click; if exactly one object was selected before, it is taken at once.
- **Esc** ends the pick and the call throws `CadRemoteException` with `IsCancelled` true (`"The user cancelled the pick."`).
  Enter at `PickPoint` or `PickObject` also throws with `IsCancelled` true, with `"The user pressed Enter with no pick."` so
  callers can tell Enter from Esc while older clients still see `IsCancelled`. Every other failure has `IsCancelled` false.
- An optional time (`PickPoint(prompt, null, TimeSpan.FromSeconds(30))`): when it is up the call throws
  `The user did not pick in time`, and the pick is ended in the app with Esc. The default is no limit.
- A command already running in the drawing is not interrupted: the pick throws `The app is busy with a command of the user: LINE. A command is running in the app: end it (answer it or press Esc) and try again. Nothing was picked.` End the command,
  or send it Esc with `SendCommand`.

While a pick waits, the app is free: its window answers, the user can pan, zoom and use the ribbon, and nothing is locked on
the UI thread. The server looks every 20 milliseconds whether the pick has ended, and each look is a short piece of work on
the UI thread of its own. **Another program that asks the app meanwhile is not made to wait:** it is told at once
`OpenCAD2D is busy: it is waiting for the user to pick in a drawing, for a program that asked it to`, and its
`CadApplication` is still good for the next request; `CadApplication.GetRunning()` lists such an app with no drawings. It is
also listed with no drawings when its window is busy with a long command (a regeneration, a big hatch) and does not answer within
2 seconds: `GetRunning()` waits that long for each app, not for as long as the command takes.

While a modal dialog is up (a DCL dialog in `start_dialog`, any other modal app dialog or window shown modally (PLOT, OPTIONS), or one of the questions of closing
a drawing or the app: "Save changes?", the one for several drawings, the Save As dialog it opens, the question about a sheet set publish still
running, and the save the close makes), a new request from another program is refused at once, as one is while
a pick waits: `OpenCAD2D is busy: a dialog is open in the app. Close it and try again.` The dialog is modal to the whole app, and
the work could open a window over it. A command already running when the dialog comes up keeps the time limit it was given and
answers that it is not done; a save or publish, unlike a dialog, is waited for, but a save the close of a drawing makes is refused, not
waited for, as the close is a question that is open. A request that was waiting for another when the dialog came up is
refused too. The feeds and steps of a tool that is already running, and the end of its run, are not refused: they cannot type
into the dialog's own drawing. Its `close`, `save`, `saveAs`, `open`, `new`, `activate` and `commit` are: they would run in the message loop of the question and could
close, replace or change the drawing it asks about.

## The setting

Options › OpenCAD2D › Other programs: **Allow other programs to connect**, on by default and kept in the settings
file as `"remote": { "allowRemoteConnections": true }`. It is applied when the settings are, with no restart:

- off: the app closes its pipe, deletes its instance file and drops the connections it has; no program finds it, and a program
  that tries gets `No OpenCAD2D is running. Start the app, or check that it allows other programs to connect.`;
- on: the app opens a new pipe and writes the file again.

The line under the switch says which: `Other programs can connect: OpenCAD2D.12840` or `Other programs cannot connect.`

## The channel of the tools, and runs

A program the app itself starts (a tool that runs in a process of its own) does not find the app through the instance folder.
The app gives it the name of a second pipe, `OpenCAD2D.<process id>.tools`, and a token. That pipe is never announced, stays open
when "Allow other programs to connect" is off, and takes a client only with a token: the first message is `hello` with the token
(32 random bytes written as 64 hex letters, a new one for each tool process), and a client without one, with a wrong or revoked
one, is refused and its connection closed.

```csharp
using (var app = new CadApplication(pipe, token))              // the pipe and token the app gave the tool
{
    CadRemoteRun run = app.JoinRun(7);                         // the run of the command the user just typed
    CadRemoteAnswer first = run.Ask(CadAskKind.Point, "Specify the first step");   // the user types 12,5: Point (12, 5, 0)
    CadRemoteAnswer steps = run.Ask(CadAskKind.Integer, "How many steps");         // the user types 18: Number 18
    CadRemoteDocument drawing = app.Documents.First(d => d.IsActive);
    drawing.Insert(new DxfLine(first.Point, new GeoPoint3(12, 5 + 18 * 175, 0)));
    drawing.CommitChanges();                                   // inside the command's undo step
    run.End();                                                 // the step stays, named after the command
}
```

The command is the run. When the user types `STAIRSPY` the drawing's command line waits at `STAIRSPY is working... (Esc to stop)`
and takes nothing else, so no other command starts in that drawing. Everything the tool does on the connection that joined the run
belongs to the command:

- `Ask` takes a `CadAskKind` (point, distance, angle, integer, real, string, keyword, entity, selection), a message, an optional base
  point, keywords and default, and gives a `CadRemoteAnswer` of the kind the user answered with: a point, a number (an angle in
  radians), a keyword or text, or objects with their handles. Enter takes the default where it is a keyword; otherwise the answer is
  `None` and the tool applies its own default. The question waits for the user without holding any lock of the server: a second
  program is served meanwhile, and a second question of the same run is refused until the first is answered.
- `CommitChanges` and the reads of the drawing work as outside a run; the commits are applied in the command's one undo step, and a
  commit into a drawing other than the one the command was typed in is refused.
- `Write(line)` writes on the command line. `End()` keeps the step. `Fail(line)` writes the line and takes the step back. Both
  leave the run even if the run was already cancelled by Esc, so later calls on the connection are not stuck on the ended run.
- `RunCommand("LINE", "0,0", new GeoPoint2(50, 0), "")` runs a command inside the run, as AutoLISP's `command` does: the answers go
  to its prompts in turn (text is typed, `""` is Enter, a finite number is typed — `NaN` and `Infinity` are refused with
  `ArgumentException` — a `GeoPoint2` is a point picked, a list of handles answers "Select
  objects:"), its changes join the run's one undo step, and nothing is written about the run resuming. `CadRemoteRun.Pause`
  (one backslash) leaves a prompt to the user and the call waits for them, holding no lock; Esc then ends the run. A name that is no
  command, a command of a tool, an answer the command refuses and a command still asking after the last answer are refused
  with the prompt in the words, the command ended and the run going on.
- **Esc** at the waiting prompt (or at a question) ends the run and takes back every change it committed: a drawing of 2 lines
  that had a third committed by a run is a drawing of 2 lines again, with no undo step of edits left (the cancelled tool command is a step of no edits). A question open is answered as
  cancelled (`IsCancelled` true), and every later request of the run is refused the same way.
- A request of a run that has ended is refused, `The run 7 of STAIRSPY has ended.`, and one of another tool's token
  `belongs to another tool`. `pick` and `command` are refused inside a run: the run asks with `Ask`.

- A tool reads and sets the settings its `plugin.json` declares (see [the manifest](plugins.md#the-manifest)) with
  `app.GetToolSetting("textHeight")` (a `double` for a number, an `int` for an integer, a `bool`, or a `string` for a text and
  for a choice) and `app.SetToolSetting("textHeight", 4.5)`, by name, in a run or out of one. The value is the one the user last
  gave in the settings window, else the default. A value the setting refuses is refused in its own words,
  `The setting Text height lies from 0.1 to 1000.`, and an unknown name with `The tool Circles declares no setting textHeight.`
  The two are answered at once, with no wait for the app's window, which may be busy or waiting for this very tool, and are
  refused on the app's own channel: `toolSetting works on the channel of the tools only.` (and `setToolSetting works on the channel of the tools only.` for `SetToolSetting`).

The app's host makes the channel with `CadRemoteServer.ForTools`, gives each tool process `IssueToken()` and takes it back with
`RevokeToken`, and registers `CreateRunCommand(name, usesSelection, token, started)` as the tool's command; `started` receives the
`CadRemoteToolRun` (its `Id` and `DocumentId` are what the tool is told), its `Ended` event fires when the run finishes and
`Outcome` holds how it ended (`Completed`, `Failed`,
`Cancelled`); `Cancel()` ends it as Esc does when the process is gone.

## Security

The pipe is `OpenCAD2D.<process id>`, owned by and open to the Windows user who runs the app and to nobody else, and to this computer
only: other users on the machine and other machines cannot connect, and on Windows the client checks the pipe's owner SID against the current user's SID (or `BUILTIN\Administrators` for older apps run as administrator) before sending the handshake or any tool token so another local user cannot spoof a pipe to intercept it. Any program that user runs can drive the app, as any
program can drive the user's Tekla; turn the setting off where that is not wanted. The app announces itself in
`%LocalAppData%\OpenCAD2D\Remote\<process id>.json` (protocol version, pipe name, process id, the time the process started, window title, time last activated) and deletes the file
when it stops; discovery files with invalid pipe names or out-of-range process ids are ignored; the title is written again each time the window's title changes (the drawing the command line gave opens a moment
after the app starts, so `OpenCAD2D  plan.dxf` is there at once, not only after the next click on the window), and the time last
activated only when the user activates the window; a file left by a process that died is ignored and removed by the next client that finds it, and so is one whose process id another
program has taken since (that program did not start when the file says its process did). A file whose process Windows does not let the
client look at (System, a service, another user's) is not the app: it is not listed, and not removed. No new package
is used, and nothing is installed on the machine.

## What the app is doing and what went wrong in it

Three requests read what a program that debugs the app needs; none changes a drawing, and none shows a window or a dialog. The
[MCP server](mcp.md#debugging-with-mcp) answers `app_screenshot`, `command_history` and `last_errors` with them. The server also
answers `opCounts`, an internal test hook that reports per-op request counts and has no public client method.

| Call | The request | What it gives |
|---|---|---|
| `app.GetScreenshot(maxSide)` | `screenshot` | a [`CadRemoteScreenshot`](xref:OpenCAD2D.Remote.CadRemoteScreenshot): the PNG of the drawing canvas as the window last drew it (8-bit red, green and blue, the pixels `--screenshot --canvas` writes, under the overlays the window adds), its `Width` and `Height`, the `View` it shows as `[minX, minY, maxX, maxY]` and the `Document` shown. A `maxSide` above nought makes a larger picture smaller, keeping its shape |
| `drawing.GetHistory(count)` | `history` | a [`CadRemoteHistory`](xref:OpenCAD2D.Remote.CadRemoteHistory): the last `count` lines (1 to 1000) of the drawing's command line, the oldest first, as the user sees them, `Total` lines in all, whether a command `IsRunning` and its `Prompt` |
| `app.GetErrors(count)` | `errors` | a [`CadRemoteErrors`](xref:OpenCAD2D.Remote.CadRemoteErrors): `CrashLog`, the newest `count` entries of `%AppData%\OpenCAD2D\crash.log` (then `crash.old.log`) as [`CadRemoteError`](xref:OpenCAD2D.Remote.CadRemoteError)s, each with its time, where it was caught, the command that ran, whether it was fatal and the head of the exception and its stack, and `Requests`, the requests the app could not answer for a fault of its own since it started (the last 50), newest first. A refusal in words (a handle it has not) is no fault and is not listed |

The canvas is the one the user sees: `GetScreenshot` reads the bitmap the window drew last and does not draw again, because drawing
commits a viewport's view, which a request to look must not do. It is refused in words where the app has no window (a test server), the
window shows no drawing, or `maxSide` is not from 0 to 16384. Drawing the same part of the drawing with the facade at the
picture's size (`CadRender.Draw` with `Box` the `View`, `Width` and `Height` of the screenshot) gives the picture's own pixels but for the grid
and what the window lays over them.

A host that is not the app's window tells the server what it has by implementing `ICadRemoteDiagnostics` (`CanvasPicture` and
`CrashLogPath`) beside `ICadRemoteHost`; the server asks only when the host does, so a plugin's or a test's host is not broken by it, and an
app of an older version answers the three requests "does not know the request". The protocol stays at version 1.

## The log of what happened

A program that wants to know what the app has done since it last looked (a command ran, an object was appended, a drawing was
saved) asks for the app's event log:
[`app.GetEvents(since, max, kinds)`](xref:OpenCAD2D.Remote.CadApplication.GetEvents(System.Int64,System.Int32,System.Collections.Generic.IReadOnlyCollection{System.String})),
the request `events`. It is the events a C# plugin or an AutoLISP reactor hears in the app ([events of plugins](plugins.md#events), [reactors of AutoLISP](lisp.md)),
told to a program outside it, which cannot be called back and so polls.

```csharp
using (var app = new CadApplication())
{
    long since = app.GetEvents().Next;                  // the first call starts the log: nothing of the past is kept

    app.ActiveDocument.SendCommand("LINE 0,0 100,0\n\n");

    CadRemoteEvents read = app.GetEvents(since);
    foreach (CadRemoteEvent e in read.Events)           // commandWillStart LINE, objectAppended 2A (a LINE), commandEnded LINE
    {
        Console.WriteLine(e.Sequence + " " + e.Kind + " " + (e.Command ?? e.Handle));
    }

    since = read.Next;                                  // ask from here next time
}
```

The app keeps the last 10 000 events in a ring, each with a number that rises by one (1 for the first event since the app
started). `GetEvents` gives the events after `since` (0 for all there are), the oldest first, at most `max` (1 to 1000, 1000 where
left out) and, where `kinds` is given, only those kinds; it returns a [`CadRemoteEvents`](xref:OpenCAD2D.Remote.CadRemoteEvents) with
the `Events`, `Next`, the number to give as `since` the next time (that of the last event given where `max` cut the answer, otherwise
the last the app has logged, so that events of kinds not asked for are not read twice), and `Dropped`, true where events after `since`
are gone because the ring went round while the program was away, or where `since` is past the last event (the app was started again);
the events given then begin at the oldest the app still has. A program that polls the same app for a long time can also keep the process id the `hello` answer gave (`app.Running.ProcessId`) and compare it when a call fails and it connects again: another process id is an app that was started again, whose numbers began at 1. A program that polls at least often enough to see fewer than 10 000
events between two calls loses none.

Each [`CadRemoteEvent`](xref:OpenCAD2D.Remote.CadRemoteEvent) has its `Sequence`, `Kind`, the `Document` (the drawing's title, as
`A-101.dwg`; empty for the one event that belongs to the app), its `Path` (the full path of its file as the `documents` request gives it, empty where it has none yet, so that two drawings of one name in different folders are told apart) and the `Time` (UTC), and the words of its kind; the others are null:

| Kind | Words | Raised as |
|---|---|---|
| `commandWillStart`, `commandEnded`, `commandCancelled`, `commandFailed`, `unknownCommand` | `Command`, in capitals | [`CadCommandSession`](xref:OpenCAD2D.CadCommandSession) `CommandWillStart` and the others |
| `lispWillStart`, `lispEnded`, `lispCancelled` | `Text`, the first line of the form for the first, cut at 200 characters | `LispWillStart`, `LispEnded`, `LispCancelled` |
| `systemVariableChanged` | `Variable` | `SystemVariableChanged`, after the value is written |
| `objectAppended`, `objectModified`, `objectErased` | `Handle`, `Cause` (`edit`, `undo`, `redo`, `rollback`), `Entity` (the DXF name, `LINE`; null where the entity is no longer there to read: an erase by U, an entity taken out of a block definition) or, for a record of a table, `Table` and `Name` (`LAYER`, `WALLS`), `Block` for an entity inside a block definition, and for `objectErased` `Erased` (true erased, false brought back by U) | [`CadDocument.ObjectAppended`](xref:OpenCAD2D.CadDocument.ObjectAppended) and the others, once for each object a step touched |
| `beginSave`, `saveComplete`, `abortSave` | `File`, the full path, for the first two (the `Path` of the drawing is its file once saved) | `CadDocument.BeginSave`, `SaveComplete`, `AbortSave` |
| `beginDeepClone`, `deepCloneEnded`, `deepCloneAborted` | none | [`CadDocument.BeginDeepClone`](xref:OpenCAD2D.CadDocument.BeginDeepClone), `DeepCloneEnded`, `DeepCloneAborted`, once for each copy a `COPY`, `-BLOCK`, `-WBLOCK`, `-INSERT` of a file or an external reference makes ([copy events](plugins.md#copy-events)); `BeginDeepCloneTranslation` is not logged, it comes with `deepCloneEnded` |
| `beginInsert`, `insertEnded`, `insertAborted` | `Name`, the block, and `File`, the drawing brought in (null for the Clipboard) | `CadDocument.BeginInsert`, `InsertEnded`, `InsertAborted` |
| `beginWblock`, `wblockEnded`, `wblockAborted` | `Text` `block`, `objects` or `drawing` (for `beginWblock`), `Name` the block, `File` the file written (null for `COPYCLIP`) | `CadDocument.BeginWblockBlock`, `BeginWblockSelectedObjects`, `BeginWblockEntireDatabase`, `WblockEnded`, `WblockAborted` |
| `xrefSubCommandStart`, `xrefSubCommandEnd`, `xrefSubCommandAborted` | `Text`, the operation in lower case (`attach`, `overlay`, `detach`, `reload`, `unload`, `bind`, `path`), `Name`, the references' block names parted by commas, `File`, the path of the first | `CadDocument.XrefSubCommandStart`, `XrefSubCommandEnd`, `XrefSubCommandAborted` (the references' own events, `XrefBeginAttached` and the others, are not logged) |
| `documentCreated`, `documentToBeActivated`, `documentActivated`, `documentToBeDeactivated`, `documentToBeDestroyed`, `documentDestroyed` | `Document`; `File` for the last | [`CadDocuments`](xref:OpenCAD2D.CadDocuments) events of the window |
| `beginQuit` | none; `Document` is empty | `CadDocuments.BeginQuit` (the log never vetoes it) |

The events come from whatever changes the drawing, whoever made it: a command the user typed, the Properties palette, a plugin, a
Remote request, an MCP tool. `Idle`, which the window raises each time it has nothing to do, is not logged. The object events
are told for what a step touched, as the plugins hear them ([object events](plugins.md#object-events)): a LINE gives `commandWillStart`, one
`objectAppended` for each segment, `commandEnded`.

The app pays nothing for events until a program asks: the log, and the listening to every drawing's command line and objects, start
at the first `events` request and stay on for as long as the app runs, and a drawing opened later is listened to from its first
command. While it listens, taking an event into the ring costs 0.1 to 0.14 microseconds, and a drawing keeps a copy of its tables to work out what a step touched, as it does while a
plugin hears the object events. Measured on .NET Framework 4.8, with no program listening and then with one: a command costs about 0.09 ms more (200 `LINE` commands typed one after the other took 26 to 31 ms and 44 to 48 ms, 0.14 ms a command
and 0.23 ms), one edit appending 3 000 lines 21 ms and 28 ms (about 2.7 microseconds an object event), 300 edits of one line each 40 to 46 ms and 43 to 48 ms (no difference beyond the noise), and a thousand requests
and answers 56 to 62 ms either way. `GetEvents` is answered without waiting for the app's other requests, a dialog or a pick, and
never changes a drawing. The channel of the tools (a Python tool's) reads the same ring as the app's own, so a tool sees
what the user did. An app of an older version answers "does not know the request" and lacks `events` in `Features`. A kind the app
does not log is refused with the list of kinds. The protocol stays at version 1.

## What the app can do

The protocol is at version 1 and stays there: an app and a client of another version refuse each other, so a new operation is
never announced by raising the number. The app's hello answer carries `features`, a list of words, one for each ability added
since the first words of the protocol, and [`CadApplication.Features`](xref:OpenCAD2D.Remote.CadApplication.Features) gives
the list as it was when the connection was made. A program that wants a newer operation looks for its word first, and falls
back to the older requests when it is not there, rather than sending the request and reading an error:

```csharp
using System.Linq;

using (var app = new CadApplication())
{
    if (app.Features.Contains("find"))
    {
        // the newer request
    }
    else
    {
        // what every version can do
    }
}
```

An app of an older version sends no `features`, and the list is empty: a client then reads it as "none of the newer abilities", and
every older operation works as it always did. A new app answers an old client's requests as before. The MCP server (`OpenCAD2D.Mcp.exe`)
keeps the list for the app it is attached to, so that a tool can use a newer request where the app has it and the earlier ones where
it has not; where the earlier request cannot do what a large drawing asks, the tool says that the app is older than the server and
that updating OpenCAD2D lets the tool work on that drawing. The words themselves are named here as each ability is documented;
the first app to announce one is the one that has the operation. The words so far (27 in all) are `objectsShallow` and `block`, which
[Objects and blocks without their blocks](#objects-and-blocks-without-their-blocks) describes, `find`, which [Finding entities in the app](#finding-entities-in-the-app) describes, `hatchFromHandles`, which creates a hatch directly in the app from entity handles, and, for
[pictures, plots and copies](#pictures-plots-and-copies-the-app-makes), `renderPng`, `plotPdf`, `publishPdf`, `exportSvg`,
`saveCopy`, `audit`, `timings`, `exportPath` and `plotStyle`, `ignoreSelection`, the flag of a `command` request described under
[Edits for the MCP server](#edits-for-the-mcp-server), `selectedHandles` for `selected` with `handlesOnly: true`, `refuseLockedDelete` for `delete` operations with `refuseLocked: true`, `dynamicBlocks` for the `set_dynamic_property` and `reset_block` edits of a `make` request (a dynamic block's property set, and put back to the block's own, as the Properties palette and RESETBLOCK do), `makeDynamic` for its `make_dynamic` edit (a plain block made dynamic from a spec of parameters and actions, in one undo step), and, for [undo, redo and groups without typing](#undo-redo-and-groups-without-typing),
`undo`, `redo`, `undoGroup` (with `undoGroupCancel` for its `cancel` action) and `dryRun`, `offsetThrough` for the `through` and `eraseSource` members of the `offset` edit, `events` for [the log of what happened](#the-log-of-what-happened), `tableNames` for the request that lists the names of the linetypes, text styles and dimension styles ([reading and writing](#reading-and-writing)), `queryDxfType` for the `DxfType` member of the filter of `GetObjects` ([reading and writing](#reading-and-writing)), and `work` for the progress and the cancel of a request asked over a second connection.

## Errors

Everything the app or the channel refuses is a `CadRemoteException` with the reason in the words the app's own command line
would use: no app running, the connection lost, a drawing closed, an owner's refusal, a block that is not there, a busy command,
a busy app, a cancelled pick. An argument that is wrong in the caller's own code (`null`, a negative time) is the usual
`ArgumentNullException` or `ArgumentOutOfRangeException`, thrown before anything is sent.

## Threads

A `CadApplication` is for one thread at a time: its requests go one after the other on one pipe, and a second thread that calls it
waits for the first, a pick included. Use one `CadApplication` for each thread that needs the app at once; the app then serves
them one at a time, and tells a client that asks during a pick that it is busy.

The app runs each request on its UI thread, between two events of the window; a long command (a big hatch, a regen) holds the
next request until it ends, as it holds the user.

## A full example

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Remote;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

using (var app = new CadApplication())                         // the app the user worked in last
{
    CadRemoteDocument drawing = app.ActiveDocument ?? app.New();

    // A layer, a framed title and a line on it, as one undo step.
    drawing.AddLayer(new CadRemoteLayer("SAMPLE") { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3) });

    var frame = new DxfPolyline { Layer = "SAMPLE" };                         // 200 by 60
    frame.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
    frame.AddVertexAt(1, new GeoPoint2(200, 0), 0, 0, 0);
    frame.AddVertexAt(2, new GeoPoint2(200, 60), 0, 0, 0);
    frame.AddVertexAt(3, new GeoPoint2(0, 60), 0, 0, 0);
    frame.Closed = true;
    drawing.Insert(frame);
    drawing.Insert(new DxfLine(new GeoPoint3(10, 35, 0), new GeoPoint3(190, 35, 0)) { Layer = "SAMPLE" });
    drawing.Insert(new DxfMText { Contents = "Title", Location = new GeoPoint3(10, 50, 0), TextHeight = 8, Layer = "SAMPLE" });
    IReadOnlyList<string> handles = drawing.CommitChanges();                  // 3 handles

    // The user picks where the circle goes.
    try
    {
        GeoPoint3 centre = drawing.PickPoint("Pick the centre of the circle");
        drawing.Insert(new DxfCircle(centre, new GeoVector3(0, 0, 1), 25) { Layer = "SAMPLE" });
        drawing.CommitChanges();
    }
    catch (CadRemoteException ex) when (ex.IsCancelled)
    {
        Console.WriteLine("Cancelled.");
    }

    drawing.SendCommand("ZOOM E ");
}
```

A runnable version of this sample is in the repository as `tests/OpenCAD2D.Remote.Sample` (its MText reads `"OpenCAD2D\\Pdriven from another program"` and it omits the final `ZOOM E `), and the remote tests run its code against a
headless app with the pick answered by the test. To try it by hand, open OpenCAD2D with a drawing, run
`dotnet run --project tests/OpenCAD2D.Remote.Sample`, and click a point in the drawing when the command line asks
`Pick the centre of the circle:`.

## From a Tekla plugin

A Tekla plugin or macro on .NET Framework 4.8 references `OpenCAD2D.Remote.dll` and `GeometryHelper.dll` (the client has
no other dependency) and draws what it finds in the model into the drawing the user has open. The code below is the shape of it,
for Tekla 2020, 2025 and 2026 alike, since the client does not touch Tekla's assemblies; it has not been run against Tekla.

```csharp
using System.Collections.Generic;
using OpenCAD2D.Remote;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Tekla.Structures.Model;

public static class BeamsToCad
{
    /// <summary>Draws the centre line of each selected beam in the plan of the drawing the user has open in OpenCAD2D.</summary>
    public static int Send()
    {
        var selected = new Tekla.Structures.Model.UI.ModelObjectSelector().GetSelectedObjects();
        using (var app = new CadApplication())
        {
            CadRemoteDocument drawing = app.ActiveDocument;
            drawing.AddLayer(new CadRemoteLayer("TEKLA-BEAMS"));

            while (selected.MoveNext())
            {
                if (selected.Current is Beam beam)
                {
                    drawing.Insert(new DxfLine(
                        new GeoPoint3(beam.StartPoint.X, beam.StartPoint.Y, 0),
                        new GeoPoint3(beam.EndPoint.X, beam.EndPoint.Y, 0)) { Layer = "TEKLA-BEAMS" });
                }
            }

            return drawing.CommitChanges().Count;      // one undo step in the CAD for all of them
        }
    }
}
```

## From Python

A Python script drives the app with `connect()` of `opencad2d.cad`, which wraps the same client,
[`CadApplication`](xref:OpenCAD2D.Remote.CadApplication), in the `Drawing` that a [Python tool](python.md#the-drawing) of the
app uses, which drives the app through the same client: a script written for one runs in the other with only `connect()`
or `active_drawing()` changed. It needs the `opencad2d` wheel ([Installing](../python.md#installing)), Windows, the Windows
user who runs the app (the pipe admits nobody else), and [the setting](#the-setting) on.

```python
from opencad2d.cad import connect

with connect() as app:                                  # the app activated last; the block's end disconnects
    drawing = app.new()                                 # a new drawing, shown
    drawing.layers.add("Steel", color=1)
    drawing.add_line((0, 0), (100, 0), layer="Steel")
    drawing.commit()                                    # one undo step
    plan = app.documents["Drawing1.dxf"]                # a drawing of the list of open drawings, active or not
    app.run_command(plan, "U\n")                        # typed on that drawing's command line: "\n" is Enter
```

`connect(pid=None, drawing=None)` connects to the app activated last (even when several are running), the one with process id `pid`, or the one that has the file `drawing` open.
`app.documents` lists the drawings in the app's order and takes a name or a path; `app.open(path)` and `app.new()` show a drawing;
`drawing.pick_point`, `pick_object` and `pick_objects` ask the user, as the `PickPoint`, `PickObject` and `PickObjects` above do (with `pick_point` and `pick_object` returning `None` when the user cancels or presses Enter with nothing picked).
`app.events(since=0, max_events=1000, kinds=None)` polls [the log of what happened](#the-log-of-what-happened) and returns the `CadRemoteEvents` (`Events`, `Next`, `Dropped`); a bad `since`, `max_events` or kind raises `ValueError`.
`drawing.close()` refuses a drawing with changes not saved (`CadRemoteException`), and `close(discard=True)` closes it without
saving; the app never shows a dialog for a remote close. Anything still queued when the block ends is dropped.

Below that, the client is run by pythonnet with its .NET names, the calls of the sections above, and `drawing.net` is the
`CadRemoteDocument` of a `Drawing`. Everything in the rest of this section works the same through `with CadApplication() as app:`.

```python
import opencad2d
from System import Array, String, TimeSpan
from OpenCAD2D.Remote import CadApplication, CadObjectFilter, CadRemoteException, CadRemoteLayer
from GeometryHelper.Dxf import DxfColor, DxfColorMethod, DxfLine, DxfMText
from GeometryHelper.Geometry import GeoPoint3

with CadApplication() as app:                              # the app the user worked in last; Dispose at the block's end
    drawing = app.ActiveDocument
    if drawing is None:
        drawing = app.New()

    layer = CadRemoteLayer("SAMPLE")
    layer.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3)
    drawing.AddLayer(layer)
    for x in range(0, 100, 10):                            # ten vertical lines, 50 long, 10 apart
        line = DxfLine(GeoPoint3(x, 0, 0), GeoPoint3(x, 50, 0))
        line.Layer = "SAMPLE"
        drawing.Insert(line)
    title = DxfMText()
    title.Contents = "Title"
    title.Location = GeoPoint3(0, 60, 0)
    title.TextHeight = 8
    title.Layer = "SAMPLE"
    drawing.Insert(title)
    handles = drawing.CommitChanges()                      # one undo step
    print(handles.Count)                                   # 11

    only_lines = CadObjectFilter()                         # no CadObjectFilter(Layer="SAMPLE"): set the properties after
    only_lines.Kind = DxfLine                              # a Python class stands for the .NET Type
    only_lines.Layer = "SAMPLE"
    print(drawing.GetObjects(only_lines).Count)            # 10

    drawing.Select(Array[String](list(handles)[:3]))       # an array of strings, not a Python list
    print(drawing.GetSelectedObjects().Count)              # 3

    result = drawing.SendCommand("ZOOM E\n")               # "\n" is Enter
    print(result.Completed)                                # True

    try:
        centre = drawing.PickPoint("Pick the centre", timeout=TimeSpan.FromSeconds(30))
        print(centre)
    except CadRemoteException as error:
        print("cancelled" if error.IsCancelled else error.Message)

    drawing.SaveAs("sample.dxf")
```

The script runs here against a headless app in a process of its own, with the pick answered by typing `120,80` on its command
line: it prints `11`, `10`, `3`, `True` and `(120, 80, 0)` in turn, on .NET 8 and on .NET Framework 4.8 alike, and
`sample.dxf` is a file of 6 046 bytes. In the app the `ZOOM E` shows the drawing's extents; the headless app has no window,
so the zoom moves a view of its own that nothing shows (the one `-VIEW Save` keeps), and answers `Completed`.

Where Python differs from the C# of the sections above, measured on .NET 8 and on .NET Framework 4.8 with the same result:

- **`with` closes the connection.** pythonnet makes every .NET type that is `IDisposable` a context manager, so
  `with CadApplication() as app:` calls `Dispose`, which closes the pipe, at the end of the block and also when the block
  raises: a `ValueError("boom")` raised inside came out of the block as it was. Without `with`, call `app.Dispose()`. A call
  made on the object, or on a drawing of it, after `Dispose` raises `System.ObjectDisposedException` (`The connection to
  OpenCAD2D (process 4120) was closed by Dispose, or by the end of the with block that held it: make a new CadApplication to
  work with the app again.`) and opens no pipe; a connection the app lost is still opened again at the next call. Make a new
  `CadApplication` (a new `with connect()`) to work on.
- **A collection argument is an array.** `drawing.Select(["1A", "1B"])` is a `TypeError: No method matches given arguments
  for Select: (<class 'list'>)`, since `Select` takes an `IEnumerable<string>` and pythonnet converts a Python list only to
  an array. Write `Select(Array[String](["1A", "1B"]))`, or a `List[String]()` filled by `Add` (`List[String](["1A"])` is
  refused as well); `Select(Array[String]([]))` selects nothing. The stubs say so: an editor marks `Select(["1A"])` before
  the script runs ([Lists: only for arrays](../python.md#lists-only-for-arrays)).
- **Set a filter's properties after making it.** `CadObjectFilter(Layer="SAMPLE")` is a `TypeError`, because pythonnet
  has no keyword initialiser for a property, only for a constructor's own arguments (`GeoPoint3(x=1, y=2, z=3)` works).
  Make the filter, then assign. `Kind` takes the Python class itself (`only_lines.Kind = DxfLine`) or
  `clr.GetClrType(DxfLine)`.
- **A command ends on Enter.** `SendCommand("LINE 0,0 100,0\n\n")` draws the line and ends, and its `Output` holds the
  prompts with the answers (`Command: LINE`, `Specify first point: 0,0`, `Specify next point or [Undo]: 100,0`). The same
  text ending in one space leaves LINE waiting for another point, and the call returns after its time (30 seconds when
  none is given) with `Completed` false. Give a shorter time to leave a command open on purpose:
  `SendCommand("LINE 0,0", TimeSpan.FromMilliseconds(200))` returns at once with `Completed` false, and the next
  `SendCommand("100,50\n\n")` finishes it.
- **Ctrl+C waits for the call.** Python takes the interrupt between two of its own instructions, and a call into .NET is one
  instruction. A pick with no time limit therefore goes on until the user answers in the app, and a
  `KeyboardInterrupt` raised at 1 second of a `PickPoint(..., timeout=TimeSpan.FromSeconds(4))` came at 4 seconds, when the
  call returned with its timeout exception. In a script, give every pick and every long command a `timeout`.

What it costs, on this machine with the app in another process, and a drawing of 10 000 lines:

| | .NET 8 | .NET Framework 4.8 |
|---|---|---|
| starting the runtime and the three assemblies, once per script | 211 to 224 ms | 282 to 288 ms |
| connecting and the hello that checks the version | 7.7 to 8.3 ms | 18.9 to 19.5 ms |
| one small request (the number of open drawings) | 26 to 43 us | 37 us |
| `GetObjects()` of the 10 000 lines, as `DxfLine` objects | 315 to 348 ms | 298 to 304 ms |
| 1 000 `Insert` of a line, queued, then their `CommitChanges` | 91 to 93 ms, then 38 to 50 ms | 107 to 144 ms, then 55 to 69 ms |
| `SendCommand("LINE 0,0 100,0\n\n")` | 16.9 ms | 17.5 to 19.4 ms |

Most of the 10 000-line read is the app's, which writes the drawing as DXF text: a client that took only that text, with no
Python or .NET types made from it, waited 260 to 281 ms for it.

**A plugin on the app's thread does not connect to that app.** A request from the UI thread to the same app would wait for that
thread, which is the plugin itself, for good. The app refuses such a connection before anything is sent, with a
`CadRemoteException`. A Python tool is not on that thread: it runs in a process of its own and `connect()` inside it connects to the
channel of the tools ([The channel of the tools and runs](#the-channel-of-the-tools-and-runs)), so it needs no setting.

Three scripts that drive the app, one that draws a grid and reads it back, one that waits for a pick and one that lists the
open drawings, are in [Python examples](../python-examples.md#driving-a-running-app).

## See also

- [The 2D presenter](index.md) for the projects and the command line the channel types on.
- [Owners](owners.md) for the refusals an owner makes of an edit.
- [Settings, autosave and the window](app.md) for Options.
