# The 2D presenter

A DXF drawing opened, shown and edited the way AutoCAD does it, by a library that has no window of its own: the document,
what is drawn, picking, the command line, grips, Properties, layers, undo and redo, the owner contract and the command
plugins all run in a test with nothing on the screen. The window is a set of controls over it. Its namespace is
`OpenCAD2D`.

It is on nuget.org as `OpenCAD2D.Core`, which brings `OpenCAD2D.Remote` and `GeometryHelper` with it; the controls and the
app are not packed. To show a drawing in a window of your own, to look at only, there is
[`OpenCAD2D.Viewer`](viewer.md). Its default fonts, hatch patterns, linetypes and template are copied beside the program that uses it:

```bash
dotnet add package OpenCAD2D.Core
```

It opens and edits through [`DxfDatabase`](xref:GeometryHelper.Dxf.DxfDatabase) and nothing else, so what a drawing holds
that the presenter does not draw or edit is kept as the file had it: a drawing opened and saved with no edit is written
back byte for byte. It works in two dimensions only: there is no orbit, no 3D view and no model. A model drawing made by another program is shown in it as any other DXF, and its
own entities answer to their [owner](owners.md).

## The projects

| Project | What it holds | Runs on |
|---|---|---|
| `OpenCAD2D.Core` (namespace `OpenCAD2D`) | the document, display lists, picking, the command line and its commands, snaps, grips, Properties, layers, owners, plugins and global settings; no window | netstandard2.0 |
| `OpenCAD2D.Wpf` | the controls: the canvas drawn through SkiaSharp 4.155.0, the file list, Properties, the layer box, the command line and the status bar | net48 and net8.0-windows |
| `OpenCAD2D.Viewer` | a control that shows a drawing, to look at only, with no SkiaSharp (see [viewer](viewer.md)) | net48 and net8.0-windows |
| `OpenCAD2D.App` | OpenCAD2D, the presenter's own app, `OpenCAD2D.exe plan.dxf` (see [The apps](app.md#the-apps)) | net8.0-windows |

The core is the part to build on: it is what a test drives, and what the controls call. The controls and the window are
not in the API reference; the pages here say what they do where it matters.

## A first look

A [`CadDocument`](xref:OpenCAD2D.CadDocument) opened, drawn into a display list, picked in and edited through its
[`CadCommandSession`](xref:OpenCAD2D.CadCommandSession):

```csharp
using OpenCAD2D;

CadDocument document = CadDocument.Open("plate.dxf");              // a plate 100 by 60 with a hole of 20 and a TEXT
DisplayList2 display = document.GetDisplay(document.ModelSpace);   // 6 items: four lines, a circle, a text
PickIndex index = document.GetPickIndex(document.ModelSpace);

IReadOnlyList<string> hits = index.Pick(50, 40.5, 2);              // the circle: 0.5 off its rim, within 2
document.Selection.Set(hits);

var session = new CadCommandSession(document);                     // the command line of this drawing
session.Feed("L");                                                 // Command: L, which starts LINE
session.Feed("0,100");
session.Feed("@50<0");
session.Feed("@0,20");
session.Enter();                                                   // two segments, one undo step

// document.EntityCount is 8 now; session.Feed("U") makes it 6 again, and the file is as it was.
```

What each line does is on the page that follows.

## The pages

| Page | What it covers |
|---|---|
| [Opening, drawing and picking](display.md) | the document and its spaces, what each entity is drawn as, the view and its zoom, [`PickIndex`](xref:OpenCAD2D.PickIndex), the selection |
| [Editing as AutoCAD does](editing.md) | one edit, one undo step; the command line, its aliases and its commands; object snaps; grips; Properties; layers; saving |
| [Plotting to PDF](plot.md) | the page setup a layout keeps, named page setups and the Page Setup Manager, the sheet a plot is laid on, the plot style tables, the PDF, printing on a printer of Windows, PLOT, -PLOT, PREVIEW and PAGESETUP |
| [Owners](owners.md) | the entities a model drawing wrote, and how the presenter asks their owner before it changes one |
| [Command plugins](plugins.md) | a command written in C#, as a .dll or as a folder of source with a `.csproj` (and NuGet packages), loaded and unloaded while the app runs; the three sample plugins |
| [Coming from AutoCAD](from-autocad.md) | for who has a C# tool of AutoCAD: what runs, the way to its first run, one source for both, debugging, tests and `.bundle` |
| [Converting an AutoCAD tool](converter.md) | the command line that makes a copy of a C# tool of AutoCAD that builds for OpenCAD2D, and says what is missing |
| [AutoLISP](lisp.md) | the interpreter of each drawing, typing AutoLISP at the command line, `(load)`, APPLOAD, `acad.lsp`, `acaddoc.lsp` and the Startup Suite, and the stages still to come |
| [Python commands and tools](python.md) | the Pythons folder, tools as folders with a `plugin.json`, APPLOAD, PYLOAD and PYRUN, the venv of each tool, `@command`, the prompts and `cmd`, the `Drawing` API, one undo step for a run, finding Python, Esc and errors |
| [Settings, autosave and the window](app.md) | global settings as JSON, autosave copies, closing a drawing, the keys, the mouse and the app's command line |
| [Driving the app from another program](remote.md) | a console program or a Tekla plugin reads and edits the open drawings, types commands, asks the user to pick and lists the layers and layouts, through a named pipe |
| [Letting an AI agent drive it (MCP)](mcp.md) | `OpenCAD2D.Mcp.exe`, an MCP server over stdio: an agent opens a drawing file or attaches to the running app, reads, draws, edits, renders and checks it; `--read-only` and `--allow-scripts` |

## Measured

On a drawing of 99 856 lines in 10.6 MB, on .NET 8:

| Step | Time |
|---|---|
| `CadDocument.Open(path)` | 36 ms |
| the display list of model space, 99 856 items, the first time it is asked for | 437 ms |
| the `PickIndex` over it | 19 ms |
| one `Pick` at a point, averaged over 1 000 | 0.002 ms |
| `Window` over a box of 100 by 100, which takes 100 entities | 0.56 ms |
| `ItemsNear` for a box 100 by 100, which meets 121 items | 0.33 ms |

An XLINE or a RAY has no end, so it is kept out of the grid and tried only against the box asked about, grown by its own
size: one that passes further off is never handed to a pick or a snap. On a drawing of 100 000 lines, arcs and circles
with 200 xlines and rays among them, 20 000 snaps take 40 ms and 20 000 picks 20 ms on .NET 8, against 22 to 28 ms and
14 to 19 ms with no xline at all; when every xline was handed to every pick they took 119 to 136 ms and 73 to 98 ms.

The display list is made once and kept until an edit touches the space, so panning and zooming afterwards cost only the
drawing of what is on the screen. An edit, an undo or a redo then draws again only what it changed: the entities its
records name, those that read a layer it switched off, froze or recoloured, and those that share a dimension's picture
or a leader's words with them; every other entity keeps its items, and the list is the one a REGEN would make, item for
item. A change of a table, a block or LTSCALE draws every entity of the spaces it touched, as before. GROUP, UNGROUP, GROUPEDIT, the Group Manager and data link edits change a table (`TablesChanged` is true) but drop no list (`Spaces` is empty), since nothing drawn reads a group or a data link. DRAWORDER and TEXTTOFRONT change a table (`TablesChanged` is true) but keep the builder and the handle index, and touch only their own space (`Spaces` holds it; for model space, model space and every layout, as a viewport draws it): its list is kept and put in its new order by one walk of its runs, no entity drawn again. A block made under a name no block had changes a table and drops no list (`Spaces` is empty), unless an INSERT, a DIMENSION or a table already names the block, which then draws it and touches every space; the handle index is dropped, as for any change of a table. DIMSTYLE Modify (a dimension style written, also through `-DIMSTYLE` Save of a style the drawing has, and so from a LISP, MCP or Python command) changes a table (`TablesChanged` is true) but keeps the builder and the handle index, and touches only the spaces of what reads the style: the dimensions drawn in it or in one of its child styles (`ISO-25$0`), the leaders and tolerances that name it, and the INSERTs and dimensions that draw a block that holds such a dimension, through the blocks that hold an INSERT of that block or a dimension whose picture holds one, however deep, and in the Block Editor's block too. `Spaces` holds those spaces and `Handles` those entities; those entities are drawn again and every other keeps its items, so that a style no entity reads drops no list (`Spaces` is empty). An `entmod` of a dimension style's record, and a rename of a style (RENAME, the Dimension Style Manager's Rename, the ActiveX `Name`), do the same for the leaders and tolerances that name the style or a child style of it, and the INSERTs that draw a block that holds one (the Block Editor's block too): no dimension is drawn again, since AutoCAD leaves the picture of a dimension as it was after an `entmod`, a REGEN and a DIMREGEN. Where a table names a block that holds such a dimension, an item belongs to no file, or the style written makes an arrowhead block that an INSERT already names, every space is drawn again, as before. REFEDIT and REFCLOSE (ARRAYEDIT Source and ARRAYCLOSE too) of a block of this drawing change a table (`TablesChanged` is true) but keep the builder and the handle index, and touch only the spaces that hold an INSERT, a DIMENSION, a table, a leader or a multileader that draws the block (a leader draws the blocks of its arrowheads and content), directly or through the blocks that place it, and the space of the copies of the working set (`Spaces` holds them, and every layout where model space is among them): only those entities, the copies made or erased and the entities of the layouts' viewports are drawn again, not the other objects of the space; the external reference's edit still draws every space again. REFSET changes a table (`TablesChanged` is true) but drops no list (`Spaces` is empty), as nothing drawn reads the working set's pairs, for the edit of an external reference too. The draw order of a hatch sent to the back (HATCHTOBACK) or set in the hatch editor still drops every list.

The selection grid indexes each drawn item by its visible extent when clipped, so clipped block references and XREFs
occupy only the cells of what is actually shown and window or crossing selections near them no longer inspect their
hidden parts. After small edits whose removed-plus-added operations stay within 20% of the drawing's items in one step
and 50% in total (such as moving, erasing or adding a few objects, undo/redo, or switching a small layer), the grid
updates in place with the same results as a fresh build; larger edits and `REGEN` rebuild it whole. Measured under .NET
Framework 4.8 (x64, 7 alternating interleaved runs on a loaded machine at ~65% CPU with ~45 concurrent dotnet
processes): on 100 000 lines with one line moved 50 times, the edit-to-pick wait drops from a median 13.87 ms a move
(693.5 ms total) to 4.07 ms a move (203.4 ms total); moving two adjacent lines plus one far-apart line drops the median
from 13.39 ms to 5.29 ms on 100 000 lines (12.67 ms to 5.18 ms on a saved DXF) and from 40.99 ms to 13.31 ms on 400 000
lines; meanwhile a fresh grid build (median 7.34 ms before, 7.37 ms after) and unedited queries (20 000 mixed pick,
view-culling and crossing queries: median 316.1 ms before, 278.4 ms after) stay unchanged within noise.

On a drawing of a million entities (lines, polylines, arcs, circles, TEXT and MTEXT in SHX and TrueType fonts, hatches,
dimensions, and 1 000 INSERTs of a block of 500 entities: 3.9 million items), on .NET 8:

| Step | Time |
|---|---|
| the display list of model space, the first time | 10.3 s |
| the `PickIndex` over it | 0.26 s |
| a frame of the whole drawing, 1 600 by 1 000 pixels | 0.76 s |
| a frame zoomed in 30 times | 6.6 ms |
| a line moved: the edit, kept for undo | 23 ms |
| the same, drawn again with its `PickIndex` | 0.46 s |
| its undo: the drawing read back, then drawn again | 2.3 s, then 0.45 s |
| a layer of a third of the entities switched off, drawn again | 0.53 s |

A step of the undo list is saved at once and compressed on a worker thread, so an edit does not wait for the 140 MB of
such a drawing to be packed; an undo reads the whole drawing back, which is the 2.3 s above.

The canvas keeps a picture of the drawing and draws the selection over a copy of it. Where several thousand items are
selected, the canvas is cut into tiles and a thread draws each: an item that can only touch the pixels of one tile is
drawn by its thread, one that reaches into several is drawn by the last of their threads to get to it, the others
waiting, and a text, a hatch, a ray or a picture, whose pixels its box does not bound, is drawn with every other thread
waiting. Any two items that may share a pixel are so drawn in the order of the drawing, each as one thread would draw it
on the whole canvas, and the picture is the same pixel for pixel. All 100 000 entities of a drawing selected at its
extents are highlighted in about 150 ms rather than 300 on 24 processors under .NET Framework 4.8; where the selection
lies in a patch of a few hundred pixels, as the first 100 000 entities of a million at the extents, every item waits on
its neighbours and the threads gain nothing.

The picture of the drawing itself is drawn in the same way when a frame shows 2 500 items or more after view culling (counted through the pick index up to the band cap, so a stray far-off entity does not turn banding off): the canvas is cut
into up to 8 horizontal bands (one for every 600 items shown, none under 48 rows tall, and never more than there are
processors), and a thread draws each band onto the one picture with the canvas clipped to its rows, looking only at the
items that can reach them (found by the pick index) and at the texts whose letters can (the descenders, the slant and wide glyphs lie outside a
text's box), and drawing them in the order of the drawing. At 1920 by 1080 a drawing of 450 000 items seen whole is
redrawn in 329 ms rather than 611 on .NET Framework 4.8 (158 rather than 568 on .NET 8), and the gain in the cases
measured is 1.7 to 3.75 times for a busy frame and 1.0 to 1.7 times for a close view that shows few items (a drawing of 400 000 point labels takes 79 ms rather than 175 seen whole, and 2.3 rather than 3.3 close). Pictures in view (OLE sheets, images) weigh in too: each counts for 8 items and one more for every 80 pixels of the canvas it covers, so a close view of a few large OLE sheets is drawn in bands (a pan at a close view of a drawing of 22 868 items, 1 012 of them OLE pictures, takes 4.8 ms rather than 23.7); in a layout only the paper space's own pictures count, not those a viewport shows. The items too small to draw, one pixel each, are written into the picture directly, and the picture is the same as before for a given number of bands. A frame below that weight is drawn by one thread as before, and a few small frames
come out no faster or a little slower. The band count depends on the frame and the processors only, so the picture is the
same on every run of a machine; it differs from the one a single thread draws only along the items a band's edge cuts
(0.0 to 0.8 per cent of the pixels in the cases measured, none by more than half the range of a colour), and a machine
with another number of processors cuts the picture elsewhere. A band that fails leaves the frame drawn again by one
thread. The picture a screenshot (`--screenshot`, `--canvas`) writes, a plot, a
PDF and `CadRender` are drawn by one thread, so they are as they were, byte for byte; so is the one Remote and MCP send of the canvas once the view has settled (asked while a pan or a zoom is still being redrawn, it is the picture last drawn, in bands).

## See also

- [DXF files](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/index.md): the model the presenter opens and edits.
- [Editing rules and what the model does not do](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/rules.md): what each entity accepts.
