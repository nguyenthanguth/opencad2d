# Plotting to PDF

How a space of the presenter is plotted, as AutoCAD 2021 plots it: the page setup a layout keeps, the named page setups
of a drawing, the sheet the plot is laid on, the plot style tables, the PDF the presenter writes, printing on a printer of
Windows, and the commands PLOT (Ctrl+P), -PLOT, PREVIEW and PAGESETUP. The page setup and the sheet are worked out by
[`CadPlotSettings`](xref:OpenCAD2D.CadPlotSettings) and
[`CadPlotPage`](xref:OpenCAD2D.CadPlotPage) with no window; the PDF is written by `CadPdfWriter` in
`OpenCAD2D.Rendering.dll` (type-forwarded from `OpenCAD2D.Wpf`), through SkiaSharp. Every example below was run on a plan of model space: a frame from (120, 60) to
(7 620, 5 360), 7 500 by 5 300, with ROOM 1 inside it in Arial.

## The page setup

A drawing keeps how each space is plotted in the plot settings of its LAYOUT, model space's in the layout Model: the part
AcDbPlotSettings that AutoCAD writes. [`CadPlotSettings.Read`](xref:OpenCAD2D.CadPlotSettings) takes them
from there, and [`ApplyTo`](xref:OpenCAD2D.CadPlotSettings) writes them back as one undo step named PLOT,
as Apply to Layout does:

```csharp
CadPlotSettings settings = CadPlotSettings.Read(document, document.ModelSpace);
settings.Area = CadPlotArea.Window;
settings.Window = new DisplayBox(120, 60, 7620, 5360);
settings.FitToPaper = false;
settings.PaperUnits = 1;
settings.DrawingUnits = 20;                                     // 1:20
settings.StyleTable = CadPlotStyleTable.Monochrome;
CadEditResult result = settings.ApplyTo(document, document.ModelSpace);
// the layout Model: 74 of 4 (a window), 48 49 140 141 the window, 142 143 of 1 and 20, 75 of 23 (1:20), 7 monochrome.ctb
```

| Setting | Groups of AcDbPlotSettings |
|---|---|
| the plotter, `OpenCAD2D PDF` | 2 |
| the sheet, `ISO_A3_(420.00_x_297.00_MM)`, its size and margins in millimetres | 4, 44, 45, 40 to 43, 72 of 1 |
| the turn: landscape or portrait as AutoCAD reckons it from the sheet as named, plus 180 upside down | 73 |
| the offset from the printable area's corner | 46, 47 |
| what is plotted: Display, Extents, Limits, View, Window or Layout; for a view its name | 74 (3 for a view), 6; the window 48, 49, 140, 141 |
| the scale: paper millimetres to drawing units; 75 with 147 and flag 16 where it is one of AutoCAD's standard scales, 75 of 0 for Fit | 142, 143, 75, 147 |
| the plot style table by the name of its file (`CadPlotSettings.StyleSheet`), as `monochrome.ctb`; empty for none | 7 |
| centred (4), plot with plot styles (32), scale lineweights (64), plot lineweights (128) | 70 |

Read back after the drawing is saved and opened again, every one of them is as it was written. A DXF of AC1027 and one of
AC1032 saved after a page setup applied to Model and to a layout pass AutoCAD 2021's AUDIT with 0 errors. Plot transparency
is kept with the layout or page setup as AutoCAD 2021 keeps it, in no group of `AcDbPlotSettings` but in extended data
`PLOTTRANSPARENCY` (1071 holding 1, or 0 once switched off again), in DXF and DWG, so that PUBLISH plots a sheet as it was
applied; it controls whether entity and layer transparency plots blended or solid, governed by `PLOTTRANSPARENCYOVERRIDE` (0 never plot transparency, 1 obey the plot
setting — AutoCAD 2021's default, 2 always plot transparency). A raster image on a half transparent layer plots half transparent over what is under it, as a hatch there does (it was always solid), and a bitonal image takes the colour's transparency too.

A sheet the layout names is the standard one of its name and margins, else one made of the layout's size and margins,
so a layout of `LAYOUT New`, A3 with margins of 7.5 at the sides and 20 above and below, plots on the sheet its tab shows.
In the Plot dialog and Page Setup Override, a layout's sheet whose name and size match a listed sheet of the plotter (such as
AutoCAD's `DWG To PDF.pc3` `ISO A3 (420.00 x 297.00 MM)` with 5 and 17 mm margins, or a metric layout's 7.5 and 20 mm margins)
replaces that entry in place rather than adding a duplicate label beside it, keeping the layout's margins.
The page setups of the drawing's ACAD_PLOTSETTINGS are listed by
[`PageSetupNames`](xref:OpenCAD2D.CadPlotSettings) and read by
[`ReadPageSetup`](xref:OpenCAD2D.CadPlotSettings); keeping them is under
[Named page setups](#named-page-setups).

## The sheet

[`CadPaper.Standard`](xref:OpenCAD2D.CadPaper) lists the 94 sheets of OpenCAD2D PDF: first the 5 landscape ISO sheets
(ISO A0 with 17 mm side and 5 mm top/bottom margins — matching AutoCAD 2021's portrait ISO A0 turned 90° — and ISO A1 to A4
with AutoCAD 2021 `DWG To PDF.pc3` margins of 5 mm at the sides and 17 mm above and below, keeping `ISO A3` as
`CadPaper.Default`; drawings saved earlier keep the margins they were saved with, while new drawings and the shipped `.dwt`
templates use the new margins), followed by the remaining 89 media of AutoCAD 2021's `DWG To PDF.pc3` in AutoCAD's order — ISO,
ARCH and ANSI full bleed with 0 mm margins (such as `ISO full bleed B5 (250.00 x 176.00 MM)` and `ARCH full bleed D (36.00 x 24.00 Inches)`),
ISO, ARCH and ANSI expand with 5 mm side and 10 mm top/bottom margins, and portrait ISO plus ARCH and ANSI standard sheets
(including landscape and portrait ANSI A to E in inches) with 5 mm side and 17 mm top/bottom margins (all writing AutoCAD's
exact canonical name to DXF group 4 and reading back the matching sheet). [`CadPlotPage.Compute`](xref:OpenCAD2D.CadPlotPage)
lays a plot on its sheet:

```csharp
CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, view.VisibleBox);
// page.SheetWidth 420, SheetHeight 297; Printable (5, 17) to (415, 280)
// page.Scale 0.05; OffsetX 17.5, OffsetY -1: the plot 375 by 265, centred
// page.DrawingToSheet: (120, 60) at (22.5, 16), (7 620, 5 360) at (397.5, 281)
// page.SheetWidthPoints 1 190.55, SheetHeightPoints 841.89
```

| Case | What it gives |
|---|---|
| Fit to paper | the larger scale that keeps the area in the printable area: 1 mm to 20.1521 units for the window above, 372.17 by 263, moved (18.92, 0) |
| Portrait | the sheet upright, 297 by 420, its margins turning with it; in PDF, a sheet rotated from its physical media keeps its physical `/MediaBox` and writes `/Rotate 270` (or `/Rotate 90` when also upside down) |
| Upside down | the plot turned half round about the middle of the printable area after it is laid, the printable area staying where the sheet has it (with even margins the middle of the sheet): (120, 60) at (397.5, 281), and on a sheet with a bottom margin of 4.4 and no top margin a point laid at (10, 24.4) lands at (295, 467), as AutoCAD 2021 plots it; in PDF, `/Rotate 180` is written on the page so viewers show it upright as AutoCAD 2021 does |
| Not centred | the area's lower left corner at the printable corner plus the offset: (3, 4) puts (120, 60) at (8, 21) |
| Layout | a layout's sheet, its origin at the printable corner plus the offset, at 1:1 unless given another scale. Fit to paper is 1:1 too, on paper and in pixels, as AutoCAD 2021's is, for the Layout area is the printable area itself: the paper (-7.5, -20) to (412.5, 277) of an A3 layout lies on the whole sheet. A page setup's paper image origin (148, 149) moves it too, turned with the plot, as AutoCAD 2021 does: (10, 15) on A4 puts (10, 20) at (20, 35); no other plot area moves by it, and choosing another plotter or sheet sets it to 0 |
| Window | the window given; an empty one or one narrower or lower than AutoCAD 2021's `1e-6` limit gives an empty page, which plots nothing, as AutoCAD's -PLOT answers it with `Invalid Window` |
| Extents | the extents of what is drawn in the space, its texts taken by their letters ([below](#the-extents-of-texts)); objects on a layer that is off count too, though they are not printed, as EXTMIN and EXTMAX hold them, and those of a frozen layer do not; when the space has nothing drawn, a blank page of the chosen sheet is laid out (using Model's drawing limits, a layout's paper bounds, or the sheet's printable size), matching AutoCAD 2021 |
| Limits | LIMMIN to LIMMAX in model space, `$PLIMMIN` to `$PLIMMAX` on the current paper-space layout (`*Paper_Space`) and the layout's own limits on other layouts |
| Display | what the view shows, the extents where no view is given, or a blank page of the chosen sheet where those are empty too (using Model's drawing limits, a layout's paper bounds, or the sheet's printable size, matching AutoCAD 2021); PLOT, -PLOT, -EXPORT, EXPORTPDF, PUBLISH, -PUBLISH, multi-layout tab-menu Publish, and attached-app `CadLiveOutput` (`plotPdf` / `publishPdf` through the app host) share one lookup that takes the open drawing's live view first (the canvas's view of the current space, else the window's kept view of another space — Model from Layout1 plots Model's live view, Layout1 from Model or Layout2 plots Layout1's live view), else for a layout its paper-space viewport 1's saved view (centre via `CadViewports.FromView`, height and aspect) where the window has not shown it, in a windowless session, or for a closed drawing read from disk, else its extents; headless `CadOutputJobs.PlotPdf` (`CadPlot.WritePdf`), `CadOutputJobs.PublishPdf`, and `CadRender.WritePdf` reuse the same lookup with no session, so they use paper-space viewport 1's saved view (or extents) |
| View | the window of a named view of the space's kind (`CadPlotSettings.ViewName`): a view 2 000 wide and 1 000 high about (3 000, 2 000) plots (2 000, 1 500) to (4 000, 2 500), at 0.205 on A3 fitted; a view the drawing lacks plots the extents; a twist is not applied |

### The extents of texts

Extents, ZOOM Extents, EXTMIN and EXTMAX, and the page of WMFOUT, SVGOUT and PSOUT take a text as AutoCAD 2021 does, so
that a drawing whose outermost objects are texts is neither cut nor set in an empty margin:

- A text of an SHX font is the box of its strokes. The space after its last letter, and the depth under its baseline that
  none of its letters reaches, are left out.
- A text of a TrueType font goes along its baseline from its start (or from the ink of its first letter, where that
  reaches further left) to the end of its letters' advances (or the ink, where that reaches further), and up and down the
  font's own cell, the descenders' room included, whatever the letters. "AgWMWq jyf_|" of arial.ttf 10 high at (100, 100)
  is (99.98, 97.04) to (192.11, 112.65), and "illil." is (100, 97.04) to (119.40, 112.65).
- The box leans, turns and mirrors with the text. An MTEXT is its words, not its defined width; dimensions, leaders and
  tables are the words they draw.

STATUS, and PNGOUT, JPGOUT and the like with no window, take the same box. A text on a layer that is off, which EXTMIN
and EXTMAX still count, enters them by its insertion point only. A diameter sign (`%%c`) in a TrueType font that has no
U+2205 is drawn as the font's own U+00D8, as AutoCAD 2021 draws and measures it: Ø in most fonts, but another letter in
the TCVN and VNI fonts, where `%%c40` reads "ỉ40" (`.VnTime`) or "Ĩ40" (VNArchitechH) in AutoCAD and here. Picking, windows
and ZOOM Object are not changed by this.

[`CadPlotScale.ListFor`](xref:OpenCAD2D.CadPlotScale) gives the Scale list: 1:1, 1:2, 1:5, 1:10, 1:20,
1:50, 1:100, 1:200, 1:500 and 1:1000, then the scales of the drawing's own list that are none of those.

## Plot style tables

A plot style table is a `.ctb` file (colour-dependent: 255 styles, one for each colour of AutoCAD's index) or a `.stb`
file (named: Normal and the styles a drawing's objects and layers are given by name), as AutoCAD keeps them.
[`CadPlotStyleSheet`](xref:OpenCAD2D.CadPlotStyleSheet) reads and writes both:

```csharp
CadPlotStyleSheet sheet = CadPlotStyleSheet.Load(@"D:\Plot Styles\site.ctb");
CadPlotStyle red = sheet.StyleForColorIndex(1);   // colour 1, red
red.Rgb = 0x0000FF;                               // plots blue
red.Screening = 50;                               // half way to white: #8080FF
red.LineWeightIndex = sheet.LineWeightIndexOf(0.35);
red.Linetype = 1;                                 // Dashed
red.LineEnd = CadPlotLineEnd.Round;
sheet.Save(@"D:\Plot Styles\site.ctb");
```

The file is the text of nested blocks (`plot_style{ 0{ name="Color_1 … } }`, the list `custom_lineweight_table{ … }`) packed as
AutoCAD packs its PIA files: the head `PIAFILEVERSION_2.0,CTBVER1,compress` (`STBVER1` for a named table), a line break and
`pmzlibcodec`, three whole numbers of four bytes (the Adler-32 of the packed stream, the length of the text, the length of
the stream) and the text as a zlib stream. A table read and written again is the same text, byte for byte
(`ToText()`), and the same file where the same runtime deflates it (`ToBytes()`); AutoCAD's own files inflate to the text
the reader takes, a note after a number and a screening of 255 included. Each style keeps the properties of the editor:
colour, dithering, grayscale, the pen numbers, screening, linetype, adaptive adjustment, lineweight, line end, line join,
fill and its description.

**What a plot does with a style.** The colour (the object's own, or the style's), grayscale, screening, lineweight, linetype
and the end and join of the line are applied in a PDF, an image and a printout alike:

| Property | Effect |
|---|---|
| Color | the style's colour, else the object's; only ACI colour 7 turns black on white paper while true-colour white `RGB(255, 255, 255)` stays white, and a colour the style sets plots as set |
| Convert to grayscale | the grey of the colour's brightness, 0.299 red + 0.587 green + 0.114 blue |
| Screening | 0 to 100 per cent: each channel part way to white as `255 - ((255 - channel) * percent) / 100` (red `#FF0000` is `#FFC0C0` at 25%, `#FF8080` at 50% and `#FF4040` at 75%, matching AutoCAD 2021) |
| Lineweight | the table's lineweight list (27 entries from 0 to 2.11 mm), counted from 1 as AutoCAD's files count it: `lineweight=0` is the object's own, `1` the first entry (0 mm, the thinnest line), `9` the ninth (0.25 mm), `27` the last (2.11 mm); a number beyond the list is the object's own. Measured in AutoCAD 2021 on a CTB and on an STB (its Normal style at 9 plots 0.254 mm). A table made by an earlier version of OpenCAD2D counted from 0: its pens plot one entry thinner, and a pen set in the style table editor is picked again |
| Linetype | one of AutoCAD's 31 names (Solid, Dashed, … ISO Dash Triple Dot) as dashes of our own, a unit of which is a quarter of the style's pattern size (3.175 mm at 0.5 inch); the pattern is not adapted to the line's length |
| Line end, line join | butt, square, round, diamond (drawn round) and the object's own (plotted round, matching AutoCAD 2021); miter, bevel, round, diamond (drawn mitred) and the object's own (plotted round). A point, and a dot of a hatch pattern, is a filled disc as wide as the pen under every end, as AutoCAD 2021 plots it |
| Dithering, pens, adaptive adjustment, fill style | kept and shown in the editor, not used: a PDF or an image has no pens to dither or number, and a filled area is plotted solid |

A colour-dependent table (`.ctb`) applies only to AutoCAD Color Index (ACI 1 to 255) objects: a true-colour (24-bit RGB)
object bypasses the `.ctb` completely, keeping its own RGB colour, lineweight, linetype and Object end/join styles as
AutoCAD 2021 does, and a PDF underlay likewise keeps its own colours under `.ctb` tables while still obeying its own
monochrome, fade and contrast settings. A named table (`.stb`) gives an object the style its entity names (group 380 of 3 and 390, the entry of
the drawing's ACAD_PLOTSTYLENAME), else its layer's (group 390 of the layer), else Normal, matching a style's internal name
first and then its localized name (so AutoCAD's `"Style 1"` and `"30% Screen"` match `Style_1` and `30%_Screen`); ByBlock
outside a block is Normal. The objects of a block are each found by their own, as AutoCAD 2021 plots them: an object
with a style plots in it whatever its reference has, ByBlock takes the style of the reference it is in, ByLayer that of
the layer it is drawn on. A reference that is ByLayer has its own layer's style, layer 0's on layer 0: a line ByBlock in
a reference on layer 0 plots Normal though that reference stands in one on a layer of another style.
[`CadPlotStyleResolver`](xref:OpenCAD2D.CadPlotStyleResolver) does it for the items of a plot and
is open to a caller that plots by itself:

```csharp
CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(document, settings);   // settings.StyleSheet, "site.ctb"
CadPlotPen pen = resolver.PenFor(item);                  // Rgb, LineWeight, Dashes, LineEnd, LineJoin
string name = resolver.StyleNameOf("Walls", handle);    // Heavy, in a drawing of named plot styles
```

**The folder.** The tables are files of a folder, set in Options › Files › Printer Support File Path › Plot Style Table Search Path; where
that is empty, the folder `PlotStyles` beside the settings file (`%AppData%\OpenCAD2D\PlotStyles`). The
presenter makes it as it starts and writes the tables it makes itself there where they are missing, never replacing one
the user edited: `acad.ctb` (changes nothing), `monochrome.ctb` (every ACI colour black), `grayscale.ctb`, `Screening 25%.ctb`,
50 and 75, and `acad.stb`, `monochrome.stb` (`Normal` keeps the object's colour, `Style 1` plots black), `grayscale.stb`. None is a file of AutoCAD's.
[`CadDocument.PlotStyleFolder`](xref:OpenCAD2D.CadDocument) is the folder a document plots from; left empty
no disk is read and the built-in tables stand in, as does a built-in table missing from the folder.
A table a drawing names that is not found, and is none of those, plots as None. A drawing PUBLISH opens itself, and the copy it plots a
maximized layout from, read the same folder as the drawing that publishes (`CadPublishList.PlotStyleFolder`, which is that
drawing's until it is set), so that a sheet of one plots with the `company.ctb` its page setup names; and PUBLISH says
`site-Model: Incompatible or missing plot style (old.ctb).` on the command line, the words AutoCAD 2021 says when a page setup names a table it cannot find, when a sheet names one that is not there; the sheet is plotted all the same.

**The plot style table settings.** [`CadPlotSettings.StyleSheet`](xref:OpenCAD2D.CadPlotSettings) is the
table's file name (group 7 of the plot settings), kept as the drawing spells it, or its full path, which the plot reads as
given; `StyleTable` is the way in for the three
tables first made in code (`monochrome.ctb`, `grayscale.ctb`, none).

**In the dialogs.** The Plot style table list of the Plot and Page Setup dialogs shows None and the files of the folder of
the kind the drawing plots by (`.ctb` where `$PSTYLEMODE` is 1, `.stb` where it is 0), with **Edit…** (the Plot Style Table
Editor on the table chosen) and **New…** (Add Plot Style Table: a name and what to start from, nothing changed or a copy
of a table of the folder; the table is made, chosen and opened in the editor). -PLOT's `Enter plot style table name` takes a
name of the folder with or without its extension, and `?` lists those of the drawing's kind. A name with its `.ctb` or
`.stb` may be of either kind, as AutoCAD 2021 takes it. A full path is taken too, with either slash and with or without
the extension, and the layout keeps it as typed: the plot reads the file at that path, or, where there is none, the table
of the folder that has the file's name. A table beside the drawing's file is taken as one of the folder is, by its name or
by a path to nowhere with its name; a table of the folder of the same name comes first. `?` and the Plot dialog list it
after the folder's, as AutoCAD 2021's `?` does. A path to a file that is not there,
with a name neither has, says `not found.`, and so does a path in quotes or a relative one.

The **Plot Style Table Editor** has three tabs. General: the file, its kind, the number of styles, its location, the
description, Apply global scale factor to non-ISO linetypes and the scale factor. Table View: a row for each style and a
column for each property. Form View: the list of styles on the left and the properties of the one chosen on the right, with
Add Style and Delete Style for a named table (Normal can be neither deleted nor renamed). Save &amp; Close writes the file,
Save As… writes another; a value typed that a property cannot take is dropped and the box shows what it had.

**STYLESMANAGER** shows the Plot Styles folder: every `.ctb` and `.stb` file with its kind, description and the time it
was written, Edit… (or a double-click), New…, Delete and Open Folder. With no window it names the tables on the command line.
**CONVERTCTB** converts a colour-dependent plot style table (`.ctb`) into a named table (`.stb`), grouping ACI colours 1 to
255 that share identical plot properties into `Style 1`, `Style 2`, ... beside `Normal` and writing the `aci_table` colour-mapping
table (`aci_table_available=TRUE`) needed to migrate drawings. **CONVERTPSTYLES** converts the current drawing (R2000 or later,
requiring an `ACAD_PLOTSTYLENAME` dictionary)
between colour-dependent (`$PSTYLEMODE = 1`) and named (`$PSTYLEMODE = 0`) plot style modes as one undo step: CTB to STB
requires a colour-mapped `.stb` file (refusing tables without a colour-mapping table), registers its styles in
`ACAD_PLOTSTYLENAME`, maps each layer and explicit-ACI entity to its mapped style (true-colour objects to `Normal`, `ByBlock`
to `ByBlock`), and attaches the `.stb` to layouts and named page setups; STB to CTB converts directly without prompting,
resets layers, entities and viewport plot-style overrides, clears `.stb` attachments, and removes non-`Normal` placeholders
that are no longer referenced by xref-dependent layers or entities in xref/overlay blocks.
Not done: Edit Lineweights, the Add-A-Plot-Style-Table wizard's other sources (PCP and PC2 files), and the fill style of a filled area.

**The colours of the three first tables.** [`CadPlotStyles.Map`](xref:OpenCAD2D.CadPlotStyles) gives the
colour an object plots in with each of the three tables first made in code, which a table not found falls back to, and
which `monochrome.ctb`, `grayscale.ctb` and `acad.ctb` of the folder give in the same colours:

| Table | Red | Green | Blue | White (colour 7) |
|---|---|---|---|---|
| Monochrome | black | black | black | black |
| Grayscale, 0.299 red + 0.587 green + 0.114 blue | #4C4C4C | #969696 | #1D1D1D | black |
| None | red | green | blue | black |

With Plot with plot styles off, the colours plot as with None.

### The plot style of new objects

In a drawing of named plot styles (`$PSTYLEMODE = 0`) new objects take the plot style **CPLOTSTYLE** names: `ByLayer` until it
is set, then `ByBlock`, `Normal` or a style of the plot style table the current layout names (a layout naming
`Autodesk-Color.stb` offers `10% Screen`, `20% Screen`, ... `Solid`). A drawing plotted by colour reads `ByColor` and cannot
change it: typing `CPLOTSTYLE` says `CPLOTSTYLE = "ByColor" (read only)` and `Cannot change CPLOTSTYLE while in color-dependent
mode.`. `SETVAR CPLOTSTYLE` takes a name with letters of either case (`10% screen` is kept as `10% Screen`), and refuses one
the table has not as AutoCAD does: `"Bogus" is not defined in active plot style table <"Autodesk-Color.stb">.`, then
`Cannot set CPLOTSTYLE to that value.` A layout that names no table offers only `ByLayer`, `ByBlock` and `Normal` (`<"None">`).

The drawing holds it as AutoCAD does: `$CEPSNTYPE` 0 for ByLayer and 1 for ByBlock, and 3 with `$CEPSNID`, the handle of the
style's entry in `ACAD_PLOTSTYLENAME`, for Normal and every named style (a style of the table the dictionary does not hold yet
is added to it as an empty placeholder). A new object is given group 380 of 1 for ByBlock or group 390 with that handle for
a style, whatever command draws it; ByLayer, and a drawing plotted by colour, leave it as it is. A change is one undo step. In a drawing plotted by colour OpenCAD2D stamps nothing, where AutoCAD 2021 gives the object drawn after a LISP `setvar` of CPLOTSTYLE a group 390 (measured); the colour decides the plot style there, so the drawing plots the same.

**-PLOTSTYLE** says `Current plot style is "ByLayer"` and asks `Enter an option [?/Current]:`. `?` lists `ByLayer`, `ByBlock`,
`Normal` and the table's styles; `Current` asks `Set current plot style:` until a name is taken (`Unknown plot style.` asks
again) or Enter is pressed; Enter at the option ends the command. In a drawing plotted by colour PLOTSTYLE and -PLOTSTYLE only
say that the plot style is the colour: `Plot styles are mapped to an object's color property when in color-dependent plot style
mode.` and on.

**PLOTSTYLE** opens AutoCAD's dialog: **Current Plot Style** with nothing selected ("Current plot style:"), which sets
CPLOTSTYLE, and **Select Plot Style** with objects selected ("Original:", `*VARIES*` where they differ), which sets theirs
(objects on a locked layer are left out). The list holds ByLayer, ByBlock, Normal and the styles of the **Active plot style
table**, the .stb files the Plot dialog lists (and None); choosing another changes the current layout's table ("Attached to:"
names Model or the layout). **Editor...** opens the Plot Style Table Editor on it; what the editor saves stays saved. A double
click on a style is OK. All the changes of one OK are one undo step, and Cancel changes nothing in the drawing. With FILEDIA or
CMDDIA 0, run by AutoLISP, a script or a program, or with no window, PLOTSTYLE asks what -PLOTSTYLE asks.

The **Plot Style** box of Home > Properties and the Plot style row of the Properties palette show and set it with nothing
selected, and the selected objects' plot style when some are (blank where they differ); in a drawing plotted by colour they stay
greyed and read `ByColor`. The last item of the box, **Select Plot Style...**, runs PLOTSTYLE.

## The PDF

`CadPdfWriter.Write(path, document, space, settings, display)` writes one page through SkiaSharp's `SKDocument.CreatePdf`,
in vectors, from the display list the canvas draws, as a plotter draws rather than as the screen does: every item whatever
its size, every text however small, every line of a hatch, arcs flattened to a twentieth of a point, colours through the
table, and each line at its lineweight on the sheet, 0.5 mm as 1.417 points (scaled with the plot where Scale lineweights
is ticked: by the scale as it is written, so 0.5 mm is 0.25 at 1:2 and 1 at 2:1, and stays 0.5 at 1 inch = 1 unit, not 12.7),
the thinnest line the reader draws where Plot object lineweights is off. A linetype is drawn at its plotted size: a dash or
a gap is kept down to a 600th of an inch (0.042 mm, 0.12 point) and a pattern is solid only where it adds up to less than
twice that, so dashes of 0.4 mm with gaps of 0.4 mm (a period of 2.3 points) are dashes, not one stroke; a dot of a hatch
pattern and a POINT of PDMODE 0 are dots as wide as the pen (0.7 point for 0.25 mm). A pattern whose widest gap is narrower
than the pen is drawn solid where the pen's ends are round or square (they reach half a width into the gap from each side):
dashes and gaps of 0.4 mm under a pen of 1 mm are one stroke, as they look, while dots 0.5 mm apart under a pen of 0.35 mm, or
dashes of 0.1 with gaps of 1.0 under 0.6, keep their gaps; with butt ends they stay dashes. The pictures the plot makes itself, an OLE object such as an Excel table, are made at 288 dots an inch (four times the 72
of a point): a frame 100 mm across is played at 2 048 pixels across (the next power of two over the 1 134 it covers), where 72
dots an inch gave 512 (over 283), whatever the metafile's own size (on the screen it is held to 150 dots an inch of that size: an
Excel table 40 mm across gets 236 pixels, in a plot 512 across a 40 mm frame); a side of 2 048 pixels is the most, a frame of
180 mm at 288 dots an inch. SkiaSharp's own raster dpi stays at 72, as a higher one made it expand every dash of a dashed
line at that resolution. The plot is clipped to the printable
area and to the area plotted. Solids and hatches are filled. A layer whose Plot is off draws nothing, as AutoCAD 2021's plot leaves it (probed with -PLOT to a PDF): an INSERT on one plots
nothing of its block, whatever layers the block's entities are on, and an entity on one in a block inserted on a plottable
layer is left out; Defpoints never plots whatever its flag says (AutoCAD refuses a drawing that gives it a Plot of on); a layer of
an external reference is read from the reference's own drawing where the drawing showing it has no record of it. The frame of a
viewport on such a layer is left out, though the viewport still shows its model space: a sheet whose viewports sit on Defpoints
has no frame round them in the PDF. On a plottable layer, a rectangular unclipped viewport's border plots at 0.0 mm hairline
in the viewport entity's own colour and plot style (while a clipped viewport keeps its clip boundary's lineweight, and screen
display keeps the viewport's lineweight). The display list carries it, one flag on each item (`DisplayItem2.IsNotPlotted`,
`DisplayViewport2.IsFrameNotPlotted`). `CadPlot.WritePdf(path, document, layout, paper, scale, fit, window, plotStyle)` plots with a
plot style table for that plot alone (`monochrome.ctb`, empty for none, null for the page setup's own).

The page is the sheet's exact size: ISO A3 on its side is 1 190.5512 by 841.8898 points, where SkiaSharp alone writes 1 191
by 842. The text of a TrueType font is written as text with its font embedded and a map from its glyphs to its letters, so
a reader finds and copies ROOM 1; the text of an SHX font is its strokes, as the canvas draws it, and is not found. Only
the glyphs the pages show are embedded, as AutoCAD's PDFs and every PDF writer's do, and the font carries the tag of a
subset in its name (`MYREES+ArialMT`, six capitals made from the glyphs kept): a plot of 100 lines and one text in Arial
is 10 KB, where SkiaSharp alone embeds Arial whole and it was 543 KB. The glyphs keep their numbers, so the map to letters,
and with it the search and copy of Vietnamese (Đường Nguyễn Huệ), Korean and Chinese text, is as before; a font of a
collection (MS Gothic, SimSun, Microsoft YaHei, which SkiaSharp embeds as the whole .ttc, 10 to 20 MB) is cut from the face
the PDF names and embedded as a font of its own, so a plot with Chinese text in Microsoft YaHei is 16 KB. A font whose OS/2
table forbids subsetting (fsType bit 8), one of CFF outlines (an .otf), one sharing an embedded font stream or descriptor with another font, or one the cut cannot read stays whole.

PDF pages are drawn one at a time: SkiaSharp's PDF writer shares the typefaces its font manager caches, and two pages written
at once lost the map of their text in 3 to 6 of 64. The per-page progress callback runs outside that lock so a background
publish reporting progress onto the UI thread cannot deadlock against another plot.

| Plot of the extents on ISO A3, best of 5 | .NET Framework 4.8 | .NET 8 | File |
|---|---|---|---|
| 100 lines and 1 text | 24.0 ms | 22.3 ms | 10 KB |
| 10 000 lines and 100 texts | 42.1 ms | 41.3 ms | 226 KB |
| 100 000 lines and 1 000 texts | 200.1 ms | 180.7 ms | 1 959 KB |

The timings are those of before the fonts were cut. The cut reads the pages' content once more, and adds about 6 ms to the
two large plots (on .NET 8, 54.0 to 59.9 ms and 237.9 to 244.6 ms); the file written is smaller, and a publish of 18
pages of a small plan is 30.0 ms where it was 35.3 ms (the less it writes, the less it costs).

## The commands

| Command | What it does |
|---|---|
| PLOT, Ctrl+P | the Plot dialog, expanded, on the space's page setup; OK asks for the file and writes the PDF, or the PNG or JPEG of a raster device; with no window, -PLOT's prompts |
| PAGESETUP | the Page Setup Manager, [below](#named-page-setups); where a host shows none, the same dialog titled Page Setup, whose OK writes the page setup to the layout |
| STYLESMANAGER | the Plot Styles folder: the plot style tables to edit, make and delete, [below](#plot-style-tables) |
| CONVERTCTB | converts a `.ctb` plot style table into a colour-mapped `.stb` table |
| CONVERTPSTYLES | converts the current drawing between colour-dependent (CTB) and named (STB) plot style modes |
| PLOTSTYLE, -PLOTSTYLE | the plot style of new or selected objects and the layout's table, [below](#the-plot-style-of-new-objects) |
| PREVIEW | the plot preview of the space's page setup over the whole window; its Plot asks for the file and writes the PDF |
| -PLOT | AutoCAD's plot on the command line |

The dialog follows AutoCAD's: the page setup's name, with Add… to keep the dialog's settings under a name; the plotter,
OpenCAD2D PDF, PNG or JPG or a printer of Windows (None is listed greyed); the paper size and its small picture, and
for a printer the number of copies; what to plot, and for a window the
Window&lt; button, which hides the dialog while "Specify first corner:" and "Specify opposite corner:" are answered on the
drawing and shows it again with the window set, and for a view the View list of the drawing's named views (View, between Limits
or Layout and Window, is greyed with the tip "The drawing has no named view: save one with VIEW first." where there is none; choosing it takes the first view, and a page setup whose view the drawing lacks takes the first view, or the display where there is none); the offset, or Center the plot; Fit to paper, or the scale and its two
units; the plot style table; the plot options; and the orientation. Apply to Layout writes the page setup at once, Save
changes to layout writes it when OK plots. Preview… shows the preview, whose Plot plots.

The preview shows the sheet on grey with its printable area dashed. A drag pans, zooms in real time (100 pixels up zoom
twice in) or frames a window, as the toolbar or the right button's menu chooses; the wheel zooms about the cursor; Zoom
Original shows the whole sheet; ESC or ENTER leaves it. While you pan or zoom, the last picture of the plot follows the cursor, and the plot is drawn again when you let go of the button, or once the wheel has been still for 80 ms, so a pan of a plan of 288 000 items no longer waits half a second at every step.

-PLOT asks AutoCAD 2021's prompts:

```text
Detailed plot configuration? [Yes/No] <No>: Y
Enter a layout name or [?] <Model>:
Enter an output device name or [?] <OpenCAD2D PDF>:
Enter paper size or [?] <ISO A3 (420.00 x 297.00 MM)>:
Enter paper units [Inches/Millimeters] <Millimeters>:
Enter drawing orientation [Portrait/Landscape] <Landscape>:
Plot upside down? [Yes/No] <No>:
Enter plot area [Display/Extents/Limits/View/Window] <Display>: W
Enter lower left corner of window <0.000000,0.000000>: 120,60
Enter upper right corner of window <0.000000,0.000000>: 7620,5360
Enter plot scale (Plotted Millimeters=Drawing Units) or [Fit] <Fit>: 1=20
Enter plot offset (x,y) or [Center] <Center>:
Plot with plot styles? [Yes/No] <Yes>:
Enter plot style table name or [?] (enter . for none) <monochrome.ctb>:
Plot with lineweights? [Yes/No] <Yes>:
Enter shade plot setting [As displayed/legacy Wireframe/legacy Hidden/Visual styles/Rendered] <As displayed>:
Enter file name <C:\Plans\plan-level2-Model.pdf>:
Save changes to page setup [Yes/No]? <N> Y
Proceed with plot [Yes/No] <Y>:
Effective plotting area:  375.00 wide by 265.00 high
```

With a viewport worked in (after MSPACE) the questions, the page setup and the output are those of the layout shown, not of model space: -PLOT offers the layout, and EXPORTPDF, -EXPORT Pdf, PSOUT and PNGOUT, JPGOUT and BMPOUT write the layout. A window corner picked there through the viewport is a model point; it is taken to where the plot shows it on the paper (the viewport as it was before VPMAX, if it is maximized), and a second corner typed relative to a picked first one (`@300,100`) is that many paper units from where the first stands on the paper, whatever the viewport's scale (at 1:20 a first corner at the model point (100, 200) and `@300,100` give a window 300 by 100 on the paper, not 15 by 5), along the UCS's axes as the viewport shows them (turned with the viewport's twist). That rule is the app's own choice: AutoCAD's console cannot be shown a picked corner. -PLOT's Window and PSOUT's Window take their corners the same way. A corner typed is a paper point, as AutoCAD 2021 stores it (checked in its console), and a point typed relative to a typed corner (`100,100` then `@300,0`) is the typed one whatever the viewport's twist. A corner built by FROM, M2P or a point filter of typed points, and one of the two fields of the dynamic input typed both, is a paper point too: `FROM` 5,5 `@10,20` is the corner (15, 25) of the sheet, as AutoCAD 2021 takes it, and a second corner typed in the fields relative to the first stands that far from it on the paper. -PLOT of another space than the one worked in (Layout1 worked in, the layout answered Model) takes its window corners as the picks of that space, not through Layout1's viewport. PNGOUT, JPGOUT and BMPOUT with objects picked through the viewport draw them in model space through the canvas's view of the viewport.

Without the detailed configuration it asks the layout, a page setup's name (`Enter a page setup name <>:`; Enter takes none), the device and the file. Saving changes (`Save changes to page setup [Yes/No]? <N>`) records the chosen named page setup in the layout's `PlotSettingsName` (group 1), while pressing Enter at `Enter a page setup name`, saving from detailed `-PLOT`, or running `-PAGESETUP` clears group 1. Where nothing is
chosen yet, as AutoCAD 2021 writes it, the brackets are empty: so are those of `Enter plot style table name or [?] (enter . for none) <>:`
while the layout has no plot style table, and of `Enter view name <>:` (both also in -PAGESETUP, which asks no page setup name, and the
first in -EXPORT's detailed Pdf). Entering `.` at `Enter plot style table name` clears both `CurrentStyleSheet` (group 7) and `PlotPlotStyles` (group 70 bit 32). When no plotter is configured (`none_device`), both `-PAGESETUP` and `-PLOT` offer `<None>` as the device default; only `None` (never `none_device`) is accepted, `-PAGESETUP` uses AutoCAD 2021's 46 `none_device` media sizes (`Letter (8.50 x 11.00 Inches)` default, 6.35 mm margins for Letter/Legal, 6.35/19.05 mm for ANSI/ARCH, 7.5/20.0 mm for ISO/700mm, and 6 pixel sizes that skip `Enter paper units`), while `-PLOT` refuses `None` (typed or by Enter) with `Can not use None device for plotting.`. Paper units (`Enter paper units [Inches/Millimeters] <...>`) default from `$MEASUREMENT` (`Inches` when 0, `Millimeters` when 1), persist `PlotPaperUnits` (group 72), and keep the plot scale ratio unchanged when switching between millimetres and inches (only offsets convert by 25.4); orientation defaults from the previous `PlotRotation` against the chosen sheet's natural aspect. `Enter plot scale` accepts ratios (`1=20`, `1:20`), single numbers (`2`, `0.5`), fractions (`1/2`, `1/2=1`) and architectural feet-and-inches (`1/8"=1'`, `1/8"=1'-0"`), maps both metric and all 14 imperial standard scales to `StdScaleType` (group 75) and `StdScale` (group 147), and formats standard defaults with `:` or architectural notation (`<1:2>`, `<1/8"=1'>`) while custom scales use `=` (`<1=3>`). Saving with `Fit` or `Center` writes the computed fit scale (`142`/`143`/`147`, or `1/1` for `Layout` + `Fit`) and centred offset (`46`/`47`) to `AcDbPlotSettings`. On Model, selecting `Visual styles` asks `Enter an option [Wireframe/Hidden/Realistic/Conceptual/Shaded/shade with Edges/shades of Grey/SKetchy/X-ray/Other] <...>:`, and in `-PLOT` both `Visual styles` and `Rendered` offer `Save changes to page setup? Or set shade plot quality? [Yes/No/Quality] <N>:` (writing `ShadePlotResLevel` group 77, `ShadePlotCustomDpi` group 78 in 100..300, and group 333 referencing the matching `VISUALSTYLE` in `ACAD_VISUALSTYLE`, creating the dictionary when absent and adding a missing style with AutoCAD 2021's values for that style; a style the drawing already holds is kept). In a layout the
area offers Layout in place of Limits, and the last prompts are Scale lineweights, Plot paper space first and Hide
paperspace objects; all three (as well as Model's shade plot setting) are saved to `AcDbPlotSettings` (group 70 flags 512 and 8, and group 76) and offered as defaults on the next run, though in a 2D plot the visual output is unchanged. View is always offered, as AutoCAD's
console offers it, and asks `Enter view name <>:` (the view the page setup names stands in the brackets): a name the drawing has not, or none, says `<x> not found.` or `No view specified.  You must enter a view name.` and asks again; letters of either case find a view. A layout, output device, paper size, plot style table or page setup that is not there says `<x> not found.`, a scale that is not valid `<x> not a valid scale.` and an offset that is not a pair `<x> not a valid offset.`, each with the question again; `Save changes to page setup` and `Proceed with plot` refuse invalid answers with `Yes or No, please.`; `?` at the layout, device, paper size and plot style table questions lists them under `Layout(s) in drawing:` (sorted alphabetically), `Available plot devices.`, `Available media sizes.` and `Available plot style tables.`; the last lists the named tables (`.stb`) and then the colour-dependent ones (`.ctb`) of the plot style folder, whichever the drawing plots by, then those beside the drawing, as AutoCAD 2021 does. The plot area Layout offers no Center for the offset (`Enter plot offset (x,y) <0.00,0.00>:`, and Center typed is `<Center> not a valid offset.`). `Enter file name` in `-PLOT` and `PLOT` (`FILEDIA=0`) accepts paths with spaces in scripts and resolves relative paths against the drawing's folder. The file is written by the window, which holds the PDF writer.

-PAGESETUP, which AutoCAD 2021 has as well, asks the same questions from the output device to the last of the page's (the shade plot setting in Model, Hide paperspace objects in a layout), in detail, for the current layout (the Model tab or the layout shown, even with a viewport worked through), and keeps the answers in it, as one undo step, as the Page Setup Manager would: no layout, file, saving or proceeding is asked, and nothing is plotted. Both -PAGESETUP and detailed -PLOT keep `<Window>` as the default when a space is saved as Window with an empty `(0, 0)` to `(0, 0)` window and cancel without saving or plotting if `(0, 0)` and `(0, 0)` are given; -PLOT refuses to plot any empty or zero-area window (including from a saved layout or named page setup in Model or a layout) with `Invalid Window` and plots nothing, matching AutoCAD 2021.

## Printing on a printer of Windows

The printers of Windows are listed in the Printer/plotter list after the three built-in plotters, by name, a printer on the
network (`\\print\HP LaserJet M507`) marked Windows · network, one on a USB port Windows · USB. Choosing one asks the printer for its sheets: the Paper size
list is then the printer's own, each sheet as the driver names it (`A4`, `A3`, `Letter`) at its size upright, with the
margins of the imageable area the driver gives for it. The sheet the plot was on stays where the printer has one of its size
in either turn: a plot on ISO A3 (420 by 297) moves to the printer's A3 (297 by 420), still on its side, and a printer with
no such sheet starts on the first it lists. A printer that lists no sheet at all offers the sheets of OpenCAD2D PDF. The sheets of a Windows printer are asked of its driver once while OpenCAD2D runs and again when the printer is picked in the Plot or Page Setup dialog, so a form added in Windows shows after you choose the printer again; a printer taken out of Windows, or moved to another port, is asked again too.
Where says what the printer prints to: the port of a local printer (`USB001`), the share of one on the network
(`\\office-srv\Office printer`), or just Printer where the queue does not say. Plot to file, plain, is offered for a printer,
unticked, as AutoCAD leaves it; ticked, OK writes "Plot to file is not supported for this printer" in the footer and prints
nothing, a plot not being written through a printer's driver to a file. Number of copies takes 1 to 999; its box can be cleared and a number typed again, and the copies stay as they were until it holds one. The Drawing units and Paper units boxes of a custom scale are typed key by key too, so `25.4` can be typed through `25.`.

OK on a printer draws the plot as the PDF writer does, through the same page [`CadPlotPage`](xref:OpenCAD2D.CadPlotPage)
lays out, with the same scale, offset, centring, turn, plot style table and lineweights, then hands it to the printer; no
file is asked. "Plot sent to Office printer." is written on the command line, or "The plot was not printed:" and the
printer's reason where it does not take the job. Save changes to layout writes the printer's name as the layout's plotter (group 2),
so that the next PLOT opens on that printer where the computer has it, and chooses OpenCAD2D PDF where it has not.
PREVIEW and the preview's Plot print too when the page setup names an installed printer.

-PLOT takes a printer of Windows by name at "Enter an output device name or [?]", letters of either case the same, and `?`
lists the printers after OpenCAD2D PDF, PNG and JPG (a name with spaces, `Microsoft Print to PDF`, is typed as it is). The
prompt offers the printer the page setup names where the computer has it. A printer's sheets are its own: `Enter paper size or
[?]` lists them by the names the driver gives (`A4`, `A3`, `Letter`), takes one by name, and starts on the sheet of the size
the plot was on (ISO A3 on its side, 420 by 297, becomes the printer's A3 upright, still on its side). `Write the plot to a file [Yes/No] <N>:` refuses invalid answers with `Yes or No, please.`; answering `Yes` writes `"Plot to file is not supported for this printer."` and asks again without writing a file, while `No` (or Enter) sends one copy to the printer after Proceed, writing the effective plotting area and `"Plot sent to Office printer."` or `"The plot was not printed:"` and the printer's reason.

Checked on this computer's "Microsoft Print to PDF" up to the print queue, not to the PDF it makes: that printer's port
opens a Save Print Output As dialog, which WPF's print queue gives no way to answer beforehand, so no test of the repository
prints to it unless a person sets the environment variable `OPENCAD2D_PRINT_TO_PDF_TEST` to 1 (the test then answers the
dialog of its own process by UI Automation and reads the MediaBox back). A paper printer has not been tried.

The page goes to the printer as pixels, not vectors: SkiaSharp's XPS writer stops the process ("Must set a PNG encoder"), so
the plot is drawn at up to 300 dots to the inch in bands of at most 4 million pixels and set into a WPF visual that WPF
prints, with a print ticket of the paper, the turn and the copies that the driver validates: the paper goes by the name the driver gives its sheet of that size (`ISOA3`), since a ticket with a size and no name is turned by some drivers (Microsoft Print to PDF, OneNote) into the default Letter. A sheet of A3 is 4 961 by 3 508
pixels; a sheet that would take more than 40 million (A0 would take 139 million) is drawn at the resolution that keeps it
under, 160 dots to the inch for A0 (and a positive fractional resolution below 1 dot per inch for custom sheets whose area
exceeds 40 million square inches). A printer is reached through
`IPlotPrinter`, so that a host or a test gives a queue of its own:
`WindowsPlotPrinter.Installed()` lists the real ones, and `MainViewModel.WindowsPrinters` is where the window gives them.

## Named page setups

A drawing keeps named page setups as PLOTSETTINGS in its dictionary ACAD_PLOTSETTINGS, in a DXF and in a DWG, as AutoCAD does.
A name is any of up to 255 letters but `< > / \ " : ; ? * | , = ` and a back quote
([`CheckPageSetupName`](xref:OpenCAD2D.CadPlotSettings)). Each of these is one undo step named PAGESETUP:

| Member | What it does |
|---|---|
| `settings.SaveAsPageSetup(document, "A2 plan")` | writes the settings as the page setup of the name, added or, where the name has one (letters of either case the same), replaced; the layout is not touched |
| `CadPlotSettings.SetCurrentPageSetup(document, space, "A2 plan")` | copies the page setup into the space's layout with its name, as AutoCAD's `CopyFrom` does |
| `CadPlotSettings.CurrentPageSetupName(document, space)` | the name the layout keeps, as the drawing spells it; empty for none |
| `CadPlotSettings.RenamePageSetup(document, "A2 plan", "Roof plan")` | gives the page setup another name (a change of letters alone is one); a layout set to it follows it. Refused for a name AutoCAD refuses or another page setup's |
| `CadPlotSettings.DeletePageSetup(document, "Roof plan")` | takes the page setup out; a layout set to it keeps its settings and is set to none |
| `CadPlotSettings.ImportPageSetups(document, source, names)` | copies page setups of another drawing, adding ` (2)`, ` (3)` where the name is taken |
| `CadPlotSettings.ReadPageSetup(source, "A2 plan", isModel)` and `PageSetupIsModel(source, "A2 plan")` | read a page setup of a drawing opened with no document, and say whether it was made for model space (flag 1024), which Import Page Setups lists as Model or Layout |

```csharp
CadPlotSettings settings = CadPlotSettings.Read(document, document.ModelSpace);
settings.Paper = CadPaper.Standard[2];                                  // ISO A2
settings.SaveAsPageSetup(document, "A2 plan");                          // PLOTSETTINGS "A2 plan", ISO_A2_(594.00_x_420.00_MM)
CadPlotSettings.SetCurrentPageSetup(document, document.ModelSpace, "a2 plan");
// CurrentPageSetupName: "A2 plan"; the layout Model is on ISO A2, and one undo takes it back
```

PAGESETUP opens the Page Setup Manager, drawn as the Design artifact's board PageSetup draws it. At the top is "Current layout:
Model" with a layout icon; the Page setups group holds "Current page setup: A2 plan" and the list, whose first row is the
layout's own setup, `*Model*` (`*Layout1 (A2 plan)*` in a layout whose page setup is A2 plan), chosen when the manager opens,
and under it the drawing's page setups by name. "Selected page setup details" is a group of its own: Device name, Plotter
(`OpenCAD2D PDF · vector, built in`), Plot size with its orientation (`594.00 x 420.00 mm (Landscape)`, `1920 x 1080 pixels
(Landscape)`), Where (`File`, or the port or share of a printer; `—` for a printer this computer lacks) and Description. A box
"Display when creating a new layout" at the foot keeps the system variable SHOWPAGESETUPFORNEWLAYOUTS (0, or 1 once ticked;
kept for the session without opening Page Setup Manager automatically when a layout is added). Close is orange-red and Help opens this page.

Set Current sets the layout to the page setup chosen (it is greyed on the layout's own row and on the current one). New… asks a
name and what to start with, in a list box: `<None>` and `<Default output device>` (the defaults of a sheet in the space),
`<Previous plot>` (the settings of the last plot or print of the session, the defaults before one), the layout's own setup
(`*Model*`), then the page setups; it then shows the Page Setup dialog on it, and adds the page setup when OK is pressed there;
nothing is added when either is cancelled. Modify… (or a double click) shows the Page Setup dialog on the one chosen and writes
it back on OK; on the layout's own row it edits the layout, written as Apply to Layout writes it (one undo step named PLOT).
Import… asks a drawing, a DWG, DXF or DWT, lists its page setups in Import Page Setups, under "Source drawing name:" and the
drawing's full path, with a tick, the Name and the Location (Model or Layout) of each and the details of the one chosen, and
copies those left ticked. In the Page Setup dialog OK stays enabled even on an empty drawing, Preview… is kept, and the
plot-only controls (Apply to Layout, Plot to file, Number of copies, Plot in background, Plot stamp on and Save changes
to layout) are hidden; opened from the manager, Window&lt; and Add… are greyed, and Window is omitted from What to plot
when no window is saved: a page setup saved as Window with no valid window shows Extents in Model and Layout in a layout, which Modify and OK then save.

Right-click on a page setup gives Set Current, Rename and Delete. Rename turns its name into a box to type in (Enter or a click
away takes it, Escape leaves it) and Delete takes the page setup out; each is one undo step named PAGESETUP. The layout's own
row has Set Current alone, being current already, and there is no page setup of the drawing to rename or delete in it. A layout
set to a page setup that is renamed follows the new name; one set to a page setup that is deleted keeps its settings and is set
to none. New Page Setup, Add Page Setup, Import Page Setups and the Plot dialog put OK before Cancel and have a Help button.

A page setup belongs to the kind of space it was made in, as in AutoCAD: one made in Model carries flag 1024 of group 70
(`DxfPlotSettings.ModelType`, set by `CadPlotSettings.SaveAsPageSetup(document, name, true)`), one made in a layout does not.
The Page Setup Manager, its New… Start with list and the Plot dialog's Page setup list show only the page setups of the kind
of the space they are opened from (`CadPlotSettings.PageSetupNames(document, space)`), and Import… keeps the kind each page
setup had in its drawing. Set Current is refused with `Cannot use paper space setup in model space.` or `Cannot use model tab
setup in paper space.`, and so is a name typed at `Enter a page setup name <>:` of -PLOT, which then asks again.
Publish keeps to it too: a sheet's Page Setup list and Import Page Setups for Publishing list the page setups of the sheet's kind, and `CadPublishList.SetPageSetup` refuses the other kind in the same words. A page setup an
older version made in Model carries no flag 1024, so it is offered in the layouts and not in Model, as AutoCAD would read it.

Add… of the Plot dialog asks Add Page Setup and keeps the dialog's settings under the name, which is then the one chosen in the
Page setup list; a name the drawing has, or one AutoCAD refuses, is shown in red with its reason, the name box is framed in red
and OK is greyed. Import… at the left of its footer asks a drawing as the manager's does and copies its page setups in, after
which their names are taken.

A page setup that names a printer of Windows (group 2) is chosen in the Plot dialog when the computer has the printer; AutoCAD's
`DWG To PDF.pc3` and a printer this computer lacks are read as OpenCAD2D PDF.

## PSETUPIN and -PSETUPIN

`PSETUPIN` and `-PSETUPIN` import user-defined named page setups (`ACAD_PLOTSETTINGS`) from another DWG, DWT or DXF drawing,
reusing `CadPlotSettings.ImportPageSetups`. With `FILEDIA` 0 or with no window handler, `PSETUPIN` runs `-PSETUPIN` on the
command line: `Enter file name:` (spaces allowed; blank repeats with `Filename cannot be blank`; missing file defaults to
`.dwg`, prints `"<name>": Can't find file.` and exits), then `Enter user defined page setup(s) to import or [?]:` (`?` prints
`User defined page setup(s) in drawing:` and lists every setup; comma-separated wildcards such as `*` or `ISO A4*` match
case-insensitively; unmatched names print `The specified page setup(s) were not found in <file>.` and re-prompt). For each
matching setup whose name already exists in the drawing, `-PSETUPIN` asks
`Page setup "<name>" already exists. Redefine it? [Yes/No] <N>:` (bad keywords print `Yes or No, please.`): `Yes` replaces the
existing setup in place as one undo step and `No` (or Enter) keeps it.

## Plotting to an image

PLOT and -PLOT offer two raster devices beside OpenCAD2D PDF: OpenCAD2D PNG, which writes a PNG, lossless, and
OpenCAD2D JPG, which writes a JPEG at a quality of 90. Their Paper size list holds sizes in pixels rather than
sheets: 1280 x 720 (HD), 1600 x 1200 (UXGA), 1920 x 1080 (Full HD), 2560 x 1440 (QHD) and 3840 x 2160 (4K UHD), then the
sizes of your own, then Custom…, which asks a width and a height of 16 to 8 000 pixels each in Custom Image Size and adds
the size to the list as `2480 x 1754 Pixels (Custom)`. The ten newest sizes of your own are kept in the settings file
from one session to the next.

Choosing a raster device starts on 1920 x 1080, fitted to the image and centred (a layout's Layout area is not: fitted, it is
one pixel a drawing unit), with no plot style table: the image is
drawn on white, as the paper, every colour as displayed except colour 7, which plots black. The whole image is printable,
the offset and the scale read in pixels (Fit to paper off, the scale is pixels per drawing unit), and each line is as wide
as its lineweight at 96 dots an inch, 0.5 mm being 1.9 pixels. The DPI box is grey, the size being set in pixels. The
plot is always to a file: OK asks for it through Browse for Plot File, offered as `plan-level2-Model.png`, or with FILEDIA
0 on the command line, `Enter file name <C:\Plans\plan-level2-Model.png>:`. Model space fitted to 1920 x 1080 is a PNG of
exactly 1920 by 1080 pixels. Going back to OpenCAD2D PDF gives back the sheet chosen before.

-PLOT takes the device by its name, and then the size as listed or as `2480 x 1754` (with an optional case-insensitive `Pixels` suffix such as `2480 x 1754 PIXELS`); its units are pixels alone:

```text
Enter an output device name or [?] <OpenCAD2D PDF>: OpenCAD2D PNG
Enter paper size or [?] <1920 x 1080 Pixels (Full HD)>: 2480 x 1754
Enter paper units [Pixels] <Pixels>:
...
Enter plot scale (Plotted Pixels=Drawing Units) or [Fit] <Fit>:
...
Enter file name <C:\Plans\plan-level2-Model.png>:
```

A page setup saved with a raster device keeps the device's name and the size, its units written as pixels (group 72 = 2),
and is read back as that image. `CadRasterWriter.WritePlot(path, document, space, settings, display)` writes the image
where there is no window.

## Images of the drawing area

PNGOUT, JPGOUT and BMPOUT write the drawing area as it is shown, as AutoCAD 2021's do. The window asks for the file in
its Create Raster File dialog; with no window the command asks on the command line, offering the drawing's name beside
it. A name typed without the extension has it added, and so does one with another: `plan.jpeg` given to JPGOUT is
written as `plan.jpeg.jpg`, as AutoCAD writes it. A name with no folder goes beside the drawing.

```text
Command: PNGOUT
Enter file name <C:\Plans\plan-level2.png>: C:\Plans\level2
Select objects or <all objects and viewports>:
```

Enter writes the current view of model space or the layout at the drawing area's size in pixels (a canvas 1 600 by 900
at 150 per cent is an image of 2 400 by 1 350), on its background colour, with the grid where it is shown, and without
the cursor, the grips, the UCS icon or the highlight of a selection. Objects selected are written alone in the same view,
without the grid. A PNG is 8-bit red, green and blue; a JPEG is written at a quality of 90; a bitmap is 24 bits a pixel,
as BMPOUT's. The same view gives the same bytes. Nothing is printed when the file is written, and the drawing is not
changed, so its undo step holds no edit. With no window, `CadRasterWriter` in `OpenCAD2D.Rendering.dll` (type-forwarded from `OpenCAD2D.Wpf`)
writes the [`CadImageJob`](xref:OpenCAD2D.CadImageJob) the command hands over, at the session's view, or
at 1 920 by 1 080 showing the extents where there is none. A view of 1 920 by 1 080 of a drawing of 100 000 entities is
written as a PNG of 1.2 MB in 0.25 s (.NET Framework 4.8; 0.20 s on .NET 10).

## Drawing with no window

`CadRender` (in `OpenCAD2D.Rendering.dll`, namespace `OpenCAD2D`) draws a drawing of a file to pixels, a PNG, an SVG or a
PDF with no window, through the renderer the canvas draws with. It uses the app's default settings, never the user's file,
so the same drawing gives the same picture on every machine that has the same fonts.

```csharp
CadDocument document = CadDocument.Open("plan.dxf");
CadRender.WritePng("plan.png", document, new CadRenderOptions { Width = 1600 });
CadRender.WriteSvg("plan.svg", document, new CadRenderOptions { Layout = "Layout1" });
CadRender.WritePdf("plan.pdf", document, "Layout1");
CadRenderImage pixels = CadRender.Draw(document, null);   // Rgb: 3 bytes a pixel, rows from the top
```

The size of a picture, where `Width` and `Height` do not give it: one of the two given, the other follows the aspect of the
part drawn, rounded (800 wide of a part 400 by 300 is 600 high); neither, a layout is its sheet in millimetres times `Dpi` over
25.4 (A3 is 1 587 by 1 123 pixels at 96 and 4 961 by 3 508 at 300) and model space is 1 600 pixels along the longer side (a
drawing 400 by 300 is 1 600 by 1 200). `Box` empty fits the extents with the 5 per cent margin of ZOOM Extents, a layout's
sheet among them; a `Box` is fitted with no margin. A picture over 16 384 pixels a side or 100 000 000 pixels is refused with an
`ArgumentException`. Lines keep the canvas's widths in pixels whatever the `Dpi`.

The pixels are the app's canvas: ten drawings built in code (every kind of entity, TrueType and SHX text, dimensions, blocks,
hatches, an image, a layout with two viewports) differ by 0 bytes from `OpenCAD2D.exe --screenshot ... --canvas`, which writes
the canvas's own bitmap, with the grid and the UCS icon off. `CadRender.Prepare` gives a drawing what the app gives it on
opening (the canvas's measure of TrueType letters, the fonts and the default lineweight) and lays out again what was laid out
before; every other member calls it.

An SVG is the PNG in vectors at the picture's size, so it keeps the screen's level of detail: an item under half a pixel is one
dot, a text under 5 pixels high is a solid bar of its colour, a hatch whose lines or dots are closer than 2 pixels is a tint matching what its strokes cover (DOTS at 1.9 pixels apart fills at about 83 per cent). A PDF is the plot of EXPORTPDF and PUBLISH, following the layout's page setup (a Display layout uses its paper-space viewport 1 saved view when present, falling back to extents, and a space with no sheet recorded is fitted to ISO A3), at full detail. One picture is drawn at a time in a process.

Measured on .NET Framework 4.8, a picture of 1 600 by 960 pixels of the ten test drawings: PNG 25 ms, SVG 0.5 to 1.4 ms, PDF
0.6 to 1.5 ms (26 ms for the page with TrueType text, whose font is subset), each the median of five; the first PNG of a process takes 0.36 s while the native
library loads.

## EXPORT and -EXPORT

EXPORT asks for the file in the window's Export Data dialog, which lists the types AutoCAD 2021's help gives for it: 3D
DWF, 3D DWFx, ACIS, Bitmap, Block, DXX Extract, Encapsulated PS, IGES, Lithography, Metafile, V7 DGN and V8 DGN
([`CadExportJob.ExportFileTypes`](xref:OpenCAD2D.CadExportJob)). Bitmap goes on as BMPOUT does, with
`Select objects or <all objects and viewports>:`. Metafile, Encapsulated PS, Block, DXX Extract and Lithography go on as
the commands that write them, after the file the dialog chose ([below](#wmfout-psout-stlout-and-svgout)); the types
the presenter has no writer for (3D DWF, 3D DWFx, ACIS, IGES, V7 DGN and V8 DGN) are refused and nothing is written:
`IGES (*.iges;*.igs) has no writer in the presenter: nothing was exported.`, with a pointer to the commands that write.
AutoCAD's EXPORT lists no DXF, PNG, JPG or PDF, and neither does this one. Bitmap is offered first (both in the
dialog and with FILEDIA 0, because 3D DWF has no writer here; AutoCAD 2021 offers `.dwf` first); after that, the type
last chosen is offered for the rest of the session. With FILEDIA 0, or with no window, EXPORT asks `Enter file name
(extension defines export type) <C:\Plans\plan-level2.bmp>:`. A name ending in the extension of a listed type takes
that type, as `plan.dgn` takes V7 DGN; any other name has the extension of the type last chosen added.

-EXPORT asks AutoCAD 2021's prompts, as its console writes them:

```text
Command: -EXPORT
Enter file format [Dwf/dwfX/Pdf] <dwfX>P
Enter plot area [Display/Extents/Window] <Display>: E
Detailed plot configuration? [Yes/No] <No>:
```

On a layout the area is asked as `Enter plot area [Current layout/All layouts] <Current Layout>:`. Both plot-area
defaults are kept in the drawing's `AcDbVariableDictionary` as `DICTIONARYVAR` entries independently of the layout's
saved `PlotType` and `PlotWindowArea` (as AutoCAD keeps `EXPORTMODELSPACE` — `0` Display, `1` Extents, `2` Window — for Model and `EXPORTPAPERSPACE` — `0` current layout, `1` all layouts — for layouts, surviving save and reopen in DXF and DWG, recorded in the `-EXPORT` undo step and marking the drawing modified when changed; both variables are also exposed through `SETVAR`, direct command typing, AutoLISP `getvar`/`setvar`, and CAL/DIESEL `getvar` with AutoCAD 2021's range validation `Requires an integer between 0 and 2.` / `Requires 0 or 1 only.`, marking the drawing modified and recording one undo step when changed; pressing Enter on `<Window>` re-asks both corners). For Current layout,
answering No to detailed configuration keeps the layout's saved page setup plot area (so a layout saved with a valid Window
exports that window rather than the whole layout, and one saved with an empty or sub-`1e-6` Window prints
`Invalid Window Area` and writes nothing, matching AutoCAD 2021); answering Yes overrides the area to Layout. All layouts
skips `Detailed plot configuration?` and goes straight to the file, as AutoCAD 2021 does. Window on Model asks
`Specify first corner:` and `Specify opposite corner:`. With no earlier valid window, `(0,0)` to `(0,0)` ends
`-EXPORT` straight after the second corner with no message and no file, whereas any other invalid window (zero-width
such as `20,20` to `20,60`, zero-height, non-origin coinciding corners such as `20,20` to `20,20`, or any window narrower
or lower than AutoCAD 2021's `1e-6` limit) asks detailed configuration and the file name, then prints `Invalid
Window Area` and writes no file, matching AutoCAD 2021. Once a valid window exists (from an earlier `-EXPORT` `Window`
in the session — kept in session memory without altering Model's saved `PlotWindowArea` — or from Model's saved
`PlotWindowArea`), any invalid window (width or height below `1e-6`) prints `Invalid window
specification.` right after the second corner, continues through detailed configuration and the file name, and plots the
earlier valid window, matching AutoCAD 2021. A window whose width and height are at least `1e-6` (such as `0.0005` or
`1e-6` on Model or a layout) is valid and plots, matching AutoCAD 2021's measured limit (`0.999999e-6` is refused, `1e-6`
plots). An empty Model (or empty layout) plotted or exported by `Extents` or `Display` (with or without a live view)
writes a one-page blank PDF of the chosen sheet (for example ISO A3 at 420 by 297 mm, 1 190.5512 by 841.8898 points),
matching AutoCAD 2021's measured `-EXPORT` and `-PLOT` behaviour. Yes at the detailed configuration asks
the paper size, its units, the orientation, the scale, the plot styles, the style table and the lineweights, in -PLOT's
words. The file is then asked in the window's Save As PDF dialog, or with FILEDIA 0 as `Enter file name
<C:\Plans\plan-level2-Model.pdf>:` (asking `A drawing with this name already exists.` / `Do you want to replace it?
<N>` before overwriting an existing file). -PLOT's PDF writer writes it from the page setup of the space, with the
area and the answers given. The format answered becomes the default of the next -EXPORT, exposed through the
`EXPORTEPLOTFORMAT` system variable (`0` PDF, `1` DWF, `2` DWFx, `3` current; undone by `U`). Dwf and dwfX have no
writer; -EXPORT refuses both and writes nothing. All layouts writes one PDF of a page for each layout, in the order
of the tabs, each the size of its own
sheet and plotted by its own page setup (keeping a valid saved Window, printing `Invalid Window Area` and writing nothing
for an empty or zero-width/zero-height saved Window, and plotting a non-current Display layout by its own saved view from
the window or paper-space viewport 1's centre and height); the file offered is
the drawing's name and the current layout's, `C:\Plans\plan-level2-Layout1.pdf` (matching AutoCAD 2021). A drawing of Layout1 on ISO A3 and Layout2 on ISO A1 is a PDF of two pages,
1 190.5512 by 841.8898 and 2 383.937 by 1 683.7795 points, by
`CadPdfWriter.WritePages` from the request -PLOT whose payload is a
[`CadPlotBook`](xref:OpenCAD2D.CadPlotBook).

## WMFOUT, PSOUT, STLOUT and SVGOUT

These write the drawing as vectors, and are also the types of EXPORT that go on as they do. All four draw from the display
list of the space worked in (`CadVectorPicture`): lines, arcs taken in short chords, fills (a hatch, a solid, a wipeout
in white) and the words of text, each in its own colour, line weight and dashes. Colours are those of a white sheet: white,
and what is within 2 per cent of it, is black. A viewport of a layout is its frame (a hairline, left out where its layer is not plotted, and where VPCLIP gave it an outline, which is an object of its own) and the model space it shows, as the canvas and the PDF show it: put on the sheet through the viewport's scale and twist, cut to the frame or to the outline, with the layers frozen in the viewport left out and the dashes and the words of a linetype laid out at the length the pattern has there (with PSLTSCALE 1 the dashes of DASHED are 12.7 on and 6.35 off on the sheet whatever the scale, with 0 they are so in model units: 0.254 and 0.127 at 1:50). SVG cuts with a `clipPath` (a `rect` for a frame, a path of the even-odd rule for an outline) round a group, PostScript with `gsave`, `eoclip` and `grestore`, and the metafile with SaveDC, IntersectClipRect and RestoreDC; as a metafile has no clip of an outline that a player takes in the units of the window, what lies outside an outline is cut by the writer, a line where it crosses the outline and a fill or a text left out where its point is outside. A metafile's dashes are the pen's dash or dot, so the length a viewport gives them is not in it. Left out: images, the grey
ground of a field and the tints of a hatch's loops; the part of a block outside its XCLIP is left out by its vertices. The files
are written by the command itself, with no window, so the same drawing gives the same bytes. The window asks the file in a
Save dialog of one type (Create WMF File, Create PostScript File, Create SVG File); with FILEDIA 0, or with no window,
the command asks `Enter file name <C:\Plans\plan-level2.wmf>:` (`Enter PostScript file name` for PSOUT).

**WMFOUT** asks the file, then `Select objects:`, and writes the objects selected as a placeable Windows Metafile.
Nothing selected writes nothing. The box of the objects is put into whole numbers, its longer side 20 000 logical units
long and y down, and the header gives 1 440 units to the inch, so a drawing 5 000 by 2 000 is a window of 20 000 by 8 000
that is 13.9 inches wide. A line is a Polyline with a pen of its colour and of its line weight (0.25 millimetres is 14
units); a dashed line has a pen of no width and the style dash or dot, as GDI draws no dash with a wide pen; a fill is a
PolyPolygon of a solid brush, filled by the even-odd rule, with no pen; a text of a TrueType font is a TextOut of a font of
its face, its height and angle, aligned to the left, centre or right of its point (the words of an SHX font come as their
strokes, Polylines).
A text's width factor and slant are not written. WMFIN reads the file back: the two lines of a drawing, one red along y = 20
and one green along y = 80, from x = 10 to 190, are the two shapes of colours 0xFF0000 and 0x00FF00 of a picture 20 000 by
6 667. Nothing is printed, the drawing is not changed, and the undo step holds no edit.

**PSOUT** asks the file, then the questions of AutoCAD 2021's (read from its resource strings): `What to plot -- Display,
Extents, Limits, View, or Window <D>:` (View asks `Enter view name:`, Window `Specify window for export` and its two corners;
a view the drawing does not have, or a window of no size, is `Invalid view - output canceled.` or `Invalid window - output
canceled.`), `Enter screen preview image type [None/EPSI/TIFF] <None>:` (for EPSI and TIFF it asks the size of the
preview, `[128/256/512] <128>`, and says the file holds none), `Enter size units [Inches/Millimeters] <Inches>:`, `Enter
plotted Inches to drawing units (as P=D) or [Fit/? (help)] <F>:` (a scale as `1=48`, `1:48`, or Fit; `?` gives the help)
and `Enter the Size or Width,Height (in Inches) <USER>:` (a label of the table AutoCAD lists, A to K, A4 to A0 and USER, or
two numbers; Fit, and `?`, print `Standard values for output size`, the table, as AutoCAD 2021's console does: A is 8.00 by
10.50, B 10.00 by 16.00, A4 7.80 by 11.20, USER 7.50 by 10.50). The answers to the area and the units are the next
defaults. Fit scales the area to the size given, or, with USER, to the USER size of 7.5 by 10.5 inches, the output being
the size the area then has (a drawing 200 by 100 shown in a window of the shape 942 by 534 is 7.50 wide by 4.25 high, as
AutoCAD's console wrote it); a scale with USER makes the output the size of the area; a scale and a size put the area in
the middle of the size, cut by it. `Effective plotting area:  18.00 wide by 6.00 high` ends it. The file is
Encapsulated PostScript level 2 (`%!PS-Adobe-3.0 EPSF-3.0`) with its `%%BoundingBox` the
output box rounded outwards: the lines 180 by 60 at `1=10` in millimetres are 51.024 by 17.008 points, `0 0 52 18`. Lines
are `moveto`, `lineto` and `stroke` with their colour, line weight in points and dashes, fills are `eofill`, and a text is
one of the base fonts (Helvetica, Times or Courier, in the look of its bold and italic) at its height, angle, width
factor and slant, aligned by `stringwidth`; everything is clipped to the box. When a text contains Latin-1 characters (codes
128 to 255), the prolog re-encodes that base font with `ISOLatin1Encoding` (`/<Font>-Latin1`) and writes each character outside printable ASCII in octal so
Latin-1 glyphs print as written (`café` writes `(caf\351)` in `/Helvetica-Latin1`); a diameter sign is written as the slashed O. A
text with a letter above code 255, or one beyond ASCII in a TCVN (`.Vn...`) or VNI font, is written as the outlines of its
own font, filled (AutoCAD 2021 writes every text as geometry); only where that font cannot be read is it set in the base
font, a letter above code 255 then `?` (`\077`).

**STLOUT** writes 3D solids and watertight meshes as triangles, with AutoCAD 2021's prompts (probed in its console):
`Select solids or watertight meshes:`, asked again while no 3DSOLID and no watertight MESH is taken, anything else being
`1 was filtered out` (`2 were filtered out`), a surface, a region and an open MESH too; then `Create a binary STL file? [Yes/No] <Y>:` and the file (`Enter STL file name <plan.stl>:`, or
the window's dialog). A MESH is written as its faces, turned outwards, as AutoCAD writes one at SMOOTHMESHCONVERT 2 or 3
(a cube of side 10 is 12 triangles; AutoCAD's default, 0, rounds it). A mesh is watertight here where each edge of its faces,
taken by where its ends are, is shared by two; AutoCAD also leaves out one whose parts touch at a corner, one whose faces
each have corners of their own and one with a face that names a corner twice, all of which are written here. A smoothed MESH is not written yet: `A smoothed mesh
is not written: lower its smoothness to none.` A chord of a curved edge stands off it by no more than the diagonal of the
box round all the solids over 2 000 times FACETRES (0.01 to 10, 0.5 where the drawing gives none; kept in a DWG, a DXF holds
none, as AutoCAD's): a cylinder of radius 5 and height 30 has 28 segments round at 0.5, 55 at 2 and 122 at 10, as AutoCAD
cuts it. Inside a face the triangles are not AutoCAD's: at 0.5 that cylinder is its 108 triangles, but at 2 it is cut along
its height too, into 9 136 where AutoCAD writes 216. Where the solids reach to nought or below along an axis they are moved
along it to 0.000001, as AutoCAD moves them. A solid that cannot be cut into triangles is named with the reason, and no file
is written. Esc stops it in the window. EXPORT of Lithography does the same after its file.

**SVGOUT** is the presenter's own: AutoCAD 2021 writes no SVG. It asks the file, then `Select objects or <all objects and
viewports>:`, and writes an SVG 1.1 file in UTF-8 whose viewBox is the box of the objects in drawing units with y turned
down, and whose width and height are in pixels, the longer side 1 333.33 of them (13.9 inches at 96 to the inch) and any zero-length axis of 1D geometry padded by at least half the stroke width (and at least 1 pixel) so the stroke sits inside the viewBox without clipping. Lines
are polylines of their colour and a stroke as wide as their line weight would be on that page (0.25 millimetres is 0.94
pixel, keeping positive significant digits for sizes and stroke widths below 0.00005 drawing units so they never round to zero; coordinates are written to four decimals, and to more where a drawing is so small that four would be over a hundredth of a pixel: a line 0.05 by 0.0123456 in metres keeps its 0.0123456), fills are paths of the even-odd rule, and a text is a `text` element with its font family, size, weight, style,
anchor, angle, width factor and slant (the slant is the text's own whatever its width factor: oblique 30 degrees with width factor 0.5 is `skewX(-30) scale(0.5 1)`, so the letters lean 30 degrees).

**EXPORT** goes on as these do after its file: Metafile as WMFOUT (`Select objects:`), Encapsulated PS as PSOUT (from `What
to plot`), Lithography as STLOUT, Block as -WBLOCK (`Enter name of existing block or [= (block=output file)/* (whole
drawing)] <define new drawing>:`, then a base point and the objects), and DXX Extract as ATTEXT's DXF extract (`Select
objects:`, then the blocks selected that have attributes, `3 objects in extract file.`). A name whose extension is not the
type's has the type's added.

## EXPORTPDF, EXPORTDWF and EXPORTDWFX

EXPORTPDF (`EPDF`) shows the window's Save As PDF dialog, as AutoCAD 2021's: the file, offered as
`plan-level2-Model.pdf` in model space, with Browse… for the Save dialog of PDF (*.pdf), and beside it the Output Controls.

- **Open in viewer when done** opens the PDF in the program Windows gives PDF files once it is written. It is on to start
  with, as AutoCAD's, and what it was left at is kept for the next EXPORTPDF until the app closes.
- **Include plot stamp** stamps the PDF; Plot Stamp… shows the Plot Stamp dialog over the stamp. The stamp and whether it is
  on become the session's when the PDF is exported, as PLOT's Plot stamp on does.
- **Export** lists Current layout and All layouts in a layout, Display, Extents and Window in model space. With **Page setup**
  set to Current (no override), both Current layout and All layouts follow each layout's own saved page setup plot area
  (plotting a Display layout by its window view or paper-space viewport 1's saved view, keeping a valid saved Window, and
  printing `Invalid Window Area` without writing a file for an empty saved Window), while Override forces Layout; All layouts
  writes one PDF of a page for each layout in the order of the tabs. Window < closes the dialog; `Specify first corner:` and
  `Specify opposite corner:` are then asked and the window is written.
- **Page setup** Current writes each space by its own page setup. Override writes it by the one Page Setup Override… sets:
  the paper size (the 94 sheets of the PDF plotter — landscape ISO A0 to A4 followed by AutoCAD 2021's remaining 89 `DWG To PDF.pc3` media including ANSI A to E in inches — keeping any non-standard sheet already set),
  the plot style table (None and the tables of the drawing's plot style folder of its kind, keeping any table already set
  such as `company.ctb`), portrait or landscape, Fit to paper or a scale of millimetres to drawing units, and Scale
  lineweights. A scale not above nought is refused with `Enter a scale above nought.`; Override and its settings are kept
  for the next EXPORTPDF until the app closes. All layouts on ISO A1 portrait is a PDF whose pages are each 594 by 841 mm.
- **Options…** shows Export to PDF Options. Include hyperlinks, on to start with, makes the first hyperlink of each object
  plotted a link of the page over the visible box of the object (clipped to both the plot area, such as a Window plot, and
  any `XCLIP` block boundary, with no link for block geometry clipped completely away), a fully qualified file path written
  as a file URI while other addresses (including drive-relative paths or addresses with punctuation) are kept as they are. An object of model space seen
  through a layout's viewport has a link in each viewport that shows it, over the box of what the viewport draws of it on
  the paper (a view twisted 30 degrees gives a line from (1 800, 1 200) to (2 200, 1 800) a box 2.3 wide, not the 32.3 wide
  box of its turned box) cut to the frame of the viewport (to the box of the outline where the viewport is clipped, and
  none where the object lies in the box of the outline but outside the outline: in the notch of an L-shaped clip); an
  object on a layer frozen in the viewport, or inside a block reference or an external reference on one, has none.
  A line from (1 800, 1 200) to (2 200, 1 800) in a viewport 200 by 150 at 1:20 about (2 000, 1 500) is a link over
  (140, 85) to (160, 115) of the sheet, the box of the same line drawn there; one running past the frame is cut at it. The other rows are greyed, as the writer always or never does them: lines are exact vectors, raster
  images keep their own resolution, TrueType fonts are embedded, and layers, bookmarks and text turned to geometry are not
  written.

Save writes the PDF by the writer of -PLOT; Cancel writes nothing. A window that shows no Save As PDF (a host that has not
set `MainViewModel.ShowSaveAsPdf`) shows the Save dialog alone and writes the current layout, or the display of model
space, by its page setup, as before. The command hangs the dialog's choices on its file request as
[`CadExportJob.PdfOptions`](xref:OpenCAD2D.CadExportJob), and asks the window to open the PDF by the request
OPENINVIEWER, the file its payload. With FILEDIA 0, or with no window, EXPORTPDF asks -EXPORT's questions on the command
line, which are the way to choose the area (`Enter plot area [Display/Extents/Window] <Display>:`, or `[Current layout/All
layouts]` on a layout) and, for Model and Current layout, to override the page setup (`Detailed plot configuration? [Yes/No] <No>:`; skipped for All layouts), then `Enter file
name <file>:`. AutoCAD 2021's console asks nothing of EXPORTPDF, which is a dialog there, so the typed form is -EXPORT's
with its first question answered Pdf.

EXPORTDWF (`EDWF`) and EXPORTDWFX (`EDWFX`) are in the registry for the aliases of acad.pgp. The presenter has no DWF
writer, so `EXPORTDWF` says `DWF files have no writer in the presenter: nothing was exported. EXPORTPDF writes a PDF.` and
`EXPORTDWFX` says `DWFx files have no writer in the presenter: nothing was exported. EXPORTPDF writes a PDF.`, and neither writes
anything.

## PUBLISH and -PUBLISH

PUBLISH plots several sheets at once, as AutoCAD 2021's Publish does: the Model and the layouts of the drawing open, and of
other drawing files, to one PDF or to the printers their page setups name. The Output tab's Batch Plot and the application
menu's Print, Batch Plot start it. The window's Publish dialog is over a list of sheets, each a row of **Sheet Name**,
**Page Setup** and **Status**. A drawing called `plan-level2.dxf` with a Model and two layouts opens it on
`plan-level2-Model`, `plan-level2-Layout1` and `plan-level2-Layout2`, in the order of the tabs. The name is edited in the
row; one with `< > / \ " : ? * |` in it, or that another sheet has (letters of either case the same), is told and not taken,
and a sheet added twice from files of one name is numbered (`plan-level2-Model (2)`).

With `PUBLISHALLSHEETS` 1, as AutoCAD starts, the list holds the sheets of every open drawing, those of the drawing PUBLISH
was typed in first, the others after them by file name; 0 lists that drawing's alone. A sheet of another open drawing with changes not saved is asked about
before anything is published, as AutoCAD 2021 asks ("Save changes to annex.dxf?"): saved, its sheets are of the saved file;
not saved, the command line says `You must save changes before continuing with publish.` and nothing is published. A script,
or a host with no question to show, publishes the file as last saved and says so. A drawing that no save can write is not
asked about: one opened read-only (`annex.dxf is read-only and cannot be saved: its sheets are published as last saved.`), or
one opened from a DXF of R12, which a save does not write over; the publish goes on with the file as last saved.

- **Add Sheets…** asks drawing files (DWG or DXF, several at once), reads each with the presenter's own readers and lists its
  Model and layouts. The drawing that is open is used as it stands, with its edits not saved; a file that is not there, or
  cannot be read, says so under the list (`Drawing not found`, `Drawing failed to load: …`) and the others are added.
  **Include when adding sheets** Model and Layouts decide which spaces are listed.
- A publish holds the drawings it reads from files while the memory allows: up to a quarter of what is free (with 16 GB
  free some forty drawings of 200,000 lines, about 100 MB each), the first of the list first, and a list that fits takes
  no longer for it. A longer one reads the others again as their pages come, so that it does not run out of memory:
  twelve such drawings in a process held to 4 GB peak at 1.7 to 1.9 GB where they took 2 GB, in 1.1 to 1.2 times as long,
  and sixty are published where they ran out of 4 GB. One PDF of all the sheets is made in memory and needs its own: those
  sixty peak at 3.8 GB as one PDF and 2.2 GB as a PDF each. A drawing written over between Add Sheets and Publish is published as its file holds it
  then, and one deleted as `Drawing not found`.
- **Remove**, **Remove All**, **Move Up** and **Move Down** change the list; sheets are published in its order. Several
  sheets are chosen with Ctrl and Shift; Remove takes them all, and Move Up and Move Down move them as blocks.
- **Copy Selected Sheets** (also on the list's right-click menu) copies each sheet chosen, just below it, under the name
  AutoCAD 2021 gives: `plan-Layout1-Copy(1)`, then `-Copy(2)`. The copies are then the ones chosen, the first one's name
  ready to type over. A copy starts with its original's page setup and takes its own from then on, so that one layout can be
  published twice, as with two plot styles; a sheet list file (`.dsd`) keeps both.
- **Page Setup** of a row is its own list: `<Default: None>` (the page setup its layout is set to, `<Default: A4 sheet>` where it
  has been set to one), the page setups of that sheet's drawing by name, and **Import…**, which asks another drawing and, where
  it holds several page setups, which one (Import Page Setups for Publishing); the row then reads `Imported: Big`. A sheet
  plots by that page setup: its plotter, sheet, area, scale and offset (a Display sheet of the open drawing plots its live
  view first — the canvas's view for the active space or the window's kept view for another space, matching AutoCAD 2021's
  -PUBLISH, -EXPORT All layouts and -PLOT — falling back to paper-space viewport 1's saved view for a never-shown layout
  or a closed drawing read from disk, or its extents where there is none). **Status** is `Loaded` for a sheet that can be
  published, else why not (`Drawing not found`, `Drawing failed to load`, `Layout not found`, `Page setup not found`).
- **Publish to** is the plotter named in the page setup, or PDF. For PDF, **Multi-sheet file** writes one file of a page for
  each sheet, each page the size of its own sheet; **Single-sheet files** writes a file for each sheet, named by the sheet
  (`plan-level2-Layout1.pdf`) in the **Output folder**, which is the first drawing's folder where it is empty. The multi-sheet
  **File name** is the first drawing's name where it is empty (`plan-level2.pdf`), and its tooltip updates live with the full
  output path as either **Output folder** or **File name** is typed; both boxes keep spaces as typed (such as `D:\My Drawings`
  and `Floor Plan`) and trim leading or trailing spaces when used. With the plotter named in the page
  setup, a sheet whose page setup names a printer this computer has (`SavedPlotter`, as the Plot dialog reads it) is printed
  there on the sheet of the printer's list nearest the size asked, **Number of copies** (1 to 99; its tooltip still shows when
  disabled for PDF) times; a sheet whose plotter
  is not a printer here (AutoCAD's `DWG To PDF.pc3`, or none) is written as a PDF of its own. DWF and DWFx have no writer: a
  list of AutoCAD's that asks them is published as PDF, and says so.
- **Publish in background** is a box that does nothing here: a publish runs at once. **Open in viewer when done** opens each PDF
  written. The options a Publish was pressed with are the next dialog's.
- The session's plot stamp (when on) and PDFSHX go on every sheet, as on a plot.

The drawing open with a Model, Layout1 on ISO A3 and Layout2 on ISO A1, and a file added with Layout1 on ISO A4, published to
one PDF (Include Model off) is three pages of 1 190.5512 by 841.8898, 2 383.937 by 1 683.7795 and 841.8898 by 595.2756
points, by `CadPdfWriter.WritePages` of several drawings, the command line saying `Published 3 sheets to C:\Plans\set.pdf.`
and `Publish complete: 3 sheets published.` A sheet that cannot be published, or whose plot area is empty, is told
(`ghost-Model: Drawing not found. Not published.`) and the others are still written.

**Load List…** and **Save List…** read and write a sheet list file, AutoCAD's `.dsd` (Drawing Set Description), which holds the
sheets and where they go. A list loaded asks whether it replaces the sheets listed or is added after them. The file is
text of the INI kind, written with CRLF lines as AutoCAD 2021 writes it: in the system's ANSI code page, a letter it lacks as
`\U+XXXX` (`Mặt bằng` is `M\U+1EB7t b\U+1EB1ng` on a Western system), and `[` and `]` in a sheet's name as `(` and `)`,
because AutoCAD reads a header only to its first bracket. No password is written. A file is read as UTF-16 or UTF-8 by its
byte order mark (a list an earlier version saved), else as UTF-8 where that is valid, else in the ANSI code page:

```ini
[DWF6Version]
Ver=1
[DWF6MinorVersion]
MinorVer=1
[DWF6Sheet:plan-level2-Layout1]
DWG=C:\Plans\plan-level2.dxf
Layout=Layout1
Setup=A4 sheet
OriginalSheetPath=C:\Plans\plan-level2.dxf
Has Plot Port=0
Has3DDWF=0
[Target]
Type=6
DWF=C:\Plans\plan-level2.pdf
OUT=C:\Plans\
PWD=
[SheetSet Properties]
NoOfCopies=1
ViewFile=FALSE
```

`Setup` is empty for the sheet's own page setup, the page setup's name, or `name|C:\Other\other.dxf` for one imported from
that drawing. `Type` is AutoCAD's `SheetType`: 0 single-sheet DWF, 1 multi-sheet DWF, 2 the plotter named in the page setup,
3 single-sheet DWFx, 4 multi-sheet DWFx, 5 single-sheet PDF, 6 multi-sheet PDF (the values read from
AutoCAD 2021's own `Autodesk.AutoCAD.PlottingServices.SheetType`). `DWF` is the multi-sheet file, `OUT` the output folder,
`NoOfCopies` the copies, `ViewFile` Open in viewer when done, and `PlotStampOn` (`TRUE`/`FALSE`) whether sheets carry the
plot stamp (`CadPublishList.Load` turns the list's `PlotStamp` on from the session's stamp when `TRUE` and clears it to null
when `FALSE`). A relative `DWG`, `DWF` or `OUT` path is taken from the list's folder; a quoted path
is unquoted; a sheet of a drawing that is not there stays in the list with its status. The other sections of a list AutoCAD wrote
(`[PdfOptions]`, `[AutoCAD Block Data]`, `[MRU Local]` …) are kept and written back as they were. A sheet list that is no INI
file (it has no `[DWF6Version]`) is told `Error reading list file.`

`-PUBLISH` asks `Enter name of sheet list <>:` (accepting paths with spaces, defaulting to `.dsd`, and remembering the last
located sheet list in the session as `<path>`). An empty answer on `<>` or a missing file writes `Could not locate sheet list
file.` and repeats the prompt; once found, it loads the file and publishes it at once, with no dialog (`Error reading list
file.`, and `There were no plottable sheets in the current operation.` where no sheet can be published, the words of
AutoCAD 2021's own string table). With no window, or CMDDIA 0, PUBLISH asks the same question. The classes are
[`CadPublishList`](xref:OpenCAD2D.CadPublishList) (the sheets, the options, `Load`, `Save`, `Plan`),
[`CadPublishOptions`](xref:OpenCAD2D.CadPublishOptions) and
[`CadDsdFile`](xref:OpenCAD2D.CadDsdFile); the window's `CadPublisher` carries the plan out.

## ETRANSMIT and -ETRANSMIT

ETRANSMIT (the **eTransmit** button of Output's Plot panel) packages the open drawing and the files it needs into one zip
or folder, as AutoCAD 2021's Create Transmittal does. A drawing with changes, or one never saved, is asked to be saved
first; No or Cancel ends the command. It is refused while a reference is being edited (REFEDIT). Apart from that save,
the drawing and the files it needs are only read: everything a setup does is done to copies, and a package that would be
written over one of them, the drawing included, is refused.

**What goes in.** The drawing; its external references and theirs, each file once; images; PDF underlays; data-link
files; the plot style tables the drawing's layouts name; and the .shx, big font and .ttf files the text styles name, but
not those of Windows' own Fonts folder. They are found by the program's own search rules. An overlay of a reference is
left out, as AutoCAD leaves it out, unless the drawing needs that file itself. Plot style tables that are built into
OpenCAD2D (`monochrome.ctb` and so on) are not sent. A file that is not found is listed unticked and named in the report;
it does not stop the package, but a drawing that is not found does. A shape font AutoCAD supplies (`txt.shx`,
`romans.shx` and so on) is sent where it is found, and where it is not the report says `Not sent, supplied with AutoCAD`.

**Create Transmittal.** Files Tree groups the files by kind; Files Table gives each one's folder, version, size and date.
Clear a box to leave a file out, or a group's box for the whole group. **Add File...** adds any other file. Choose a setup
in the list, type notes for the report, and **View Report** shows the report with **Save As...**. OK asks for the zip's
name, or the folder the files go into, where the setup says so. Esc stops a long run with nothing left behind.

**Setups.** **Transmittal Setups...** lists them: New, Rename, Modify, Delete. `Standard` is always there and cannot be
renamed or deleted. The setups are kept with your settings. A setup has:

| Setting | Choices |
|---|---|
| Package type | Zip (*.zip), or a folder (set of files) |
| File format | Keep existing drawing file formats (each drawing in the version of its file), or a version SAVEAS offers; a DXF stays a DXF and a DWG a DWG |
| Folder | where the package goes; the drawing's folder where none is given |
| File name | Prompt for a filename, Overwrite if necessary, or Increment file name if necessary (`Ground floor - Standard1.zip`) |
| Path options | Use organized folder structure (from a root folder you give), Place all files in one folder (the start), Keep files and folders as is (the drive letter becomes the top folder) |
| Actions | Set default plotter to 'None' (ticked at first), Bind external references (Bind or Insert), Purge drawings |
| Include options | Include fonts (ticked at first), Include unloaded file references |

The paths of references, images and underlays in the copies are written to fit the structure, so that the package opens
from another folder; the paths of data links are not rewritten. A picture or underlay of a bound reference that is left out
of the package keeps the path it had, as the drawing's own do. Where that path would find another file of the package, it is
written as its folder and name (`Model\logo.png`), and where the name alone would still find one, as
`Model\logo (not sent).png`. What was done to the copies is listed on the command line
and under `Changes made in the copies` in the report. A drawing that cannot be saved in the version of the setup is saved
in its own, and one that cannot be changed at all is sent as it is; both are listed there. A drawing with fields that FIELDEVAL evaluates on opening, saving or
eTransmit has them updated in the copy.

**Files that are there already.** A folder package asks before it replaces a file: the window once, with the names, and
the command line file by file, `Overwrite file ... with file ...? [Yes/No/yes to All/Cancel]`. **Overwrite if
necessary** does not ask, except for a read-only file. A package is made under a temporary name and then put in its
place; where a folder cannot be written, the files that were there are put back, and if one of them cannot be, all that
were set aside are kept in a folder the message names.

One run at a time writes into a folder: another is refused with `Another transmittal is being written into <folder>.`
Where the folder picker is given the drawing's own folder, the files go into a folder of the package's name inside it.

**-ETRANSMIT** asks the same on the command line, and so do scripts, AutoLISP (`(command "-ETRANSMIT" ...)`), programs
and ETRANSMIT with FILEDIA 0; a run started by one of those, or with FILEDIA 0, is not stopped by Esc:

```
Command: -ETRANSMIT
Current transmittal setup: Standard
Enter an option [Create transmittal package/Report only/CUrrent setup/CHoose setup] <Report only>: C
Transmittal name and location: <D:\Projects\Tower\Ground floor - Standard.zip>:
Transmittal created: D:\Projects\Tower\Ground floor - Standard.zip.
```

**CHoose setup** asks `Choose Transmittal Setup or [?]`; `?` lists the setups, and the one chosen is kept at once.
AutoCAD's Sheet set option is not offered (see [eTransmit](sheet-sets.md#etransmit) of the Sheet Set Manager). AutoCAD's
e-mail, visual fidelity, textures and photometric web settings are left out.

## PLOTSTAMP and -PLOTSTAMP

A plot stamp is a few lines of text in a corner of the sheet, and the same words added to a log file.
[`CadPlotStamp`](xref:OpenCAD2D.CadPlotStamp) holds its settings, kept for the window (every drawing open
shares one, as AutoCAD stamps every plot of a session) and off until it is switched on. PLOTSTAMP (`DDPLOTSTAMP`) and
-PLOTSTAMP ask AutoCAD 2021's question, in its words as its console writes them, and come back to it after each option
until Enter:

```text
Command: -PLOTSTAMP
Enter an option [On/OFF/Fields/User Fields/Log file/LOCation/Text Properties/UNits] : Fields
Stamp drawing name? [Yes/No] <Yes>:
Stamp layout name? [Yes/No] <No>:
Stamp date and time? [Yes/No] <Yes>:
Stamp login name? [Yes/No] <No>:
Stamp plot device name? [Yes/No] <Yes>:
Stamp paper size? [Yes/No] <No>:
Stamp plot scale? [Yes/No] <No>:
```

User Fields always asks `Enter user field 1 <>:` and `Enter user field 2 <>:` even after values are set; pressing Enter
takes the empty default and clears the field, while `.` or `<>` is stored literally (matching AutoCAD 2021). Log file
asks `Write plot stamp to log file? [Yes/No] <Yes>:` and `Enter log file path <my plot log.log>:`. LOCation asks `Enter
location [TL/TR/BL/BR] <BL>:`, `Enter stamp orientation [Horizontal/Vertical] <Horizontal>:`, `Stamp upside-down?
[Yes/No] <No>:`, `Specify plot stamp offset <0.1000,0.1000>:` and `Specify offset relative to [paper Border/printable
Area] <printable Area>:`. Text Properties asks the font (`Times New Roman`), the height (`0.2000`; `0` or negative
prints `Value must be positive and nonzero.` and re-prompts) and `Place plot stamp on single line? [Yes/No] <No>:`.
UNits asks `Enter measurement units [Inches/Millimeters/Pixels] <Inches>:`; the offset and the height are in those
units, a pixel being 1/96 inch. Typing an invalid keyword at any option or Yes/No prompt, or a non-pair offset at
`Specify plot stamp offset`, exits `-PLOTSTAMP` silently as AutoCAD 2021 does.

While the stamp is on, PLOT, -PLOT, EXPORTPDF and -EXPORT give the PDF they write a copy of it
([`CadPlotSettings.PlotStamp`](xref:OpenCAD2D.CadPlotSettings)), and OpenCAD2D PDF draws it as text using font fallback for
characters outside the stamp's chosen font (such as Chinese, Japanese or Korean drawing paths under `Segoe UI`), so
that a reader finds and displays it. The fields come in AutoCAD's order: the drawing (with its folder), the layout, the date and time
(`2026-06-09 14:05:09`), the login name, the plotter, the sheet, the scale (`1:20`), then the two user fields that are not
empty; each is a line, or all in one line set apart by two spaces with Single line. With AutoCAD's start-up values a plot of
Plan.dxf on A3 is stamped with three lines of letters 0.2 inch (5.08 mm) high, their lower left corner 2.54 mm in from both
edges of the printable area. A vertical stamp reads up the sheet; upside down turns it half round. The corner is that of
the image as plotted, as AutoCAD's help says: a plot upside down turns the stamp half round with it, so that a stamp at the
lower left stands at the upper right of the sheet, reading upside down. OpenCAD2D PNG and JPG draw the stamp too,
at 96 pixels to the inch: 0.2 inch letters are 19.2 pixels high, 0.1 inch in from the corner of a 1920 by 1080 image is
9.6 pixels. The log file is appended with a line a plot (a line a page for a PDF of all layouts), beside the plot where its
path has no folder; a log that cannot be written is logged and the plot is not failed.

In the window PLOTSTAMP shows the Plot Stamp dialog over a copy of the stamp: the seven fields, two user fields each picked
from the list of the user's fields (`CadPlotStamp.UserFields`) or `< none >`, Add / Edit… showing User Defined Fields (Add
puts "New field" at the end, Edit and the Field text box change the one picked, Delete takes it out and a Field 1 or 2 that
showed it goes back to `< none >`), the plot stamp parameter file with Load… and Save As…, a preview of the corner the stamp
goes in, and Advanced Options (Location, Orientation, Upside-down, X and Y
offset from the printable area or the paper border, Font, Height above nought, Single line, Units, Create a log file and its
file). OK gives the session's stamp what was set; Cancel leaves it. The PLOT dialog's Plot stamp on box switches the stamp
for this plot and, on OK, for the session, and its … button opens the Plot Stamp dialog. With no window PLOTSTAMP asks
-PLOTSTAMP's questions. A .pss is AutoCAD's PIA file: the head `PIAFILEVERSION_2.0,plotstampcompress` and `pmzlibcodec`, the Adler-32 of a
zlib stream, the lengths of the text and of the stream, and the stream of a text of blocks (`pstamp{ fields{ drawing_name=1 …`
as AutoCAD 2021's mm.pss holds), encoded as UTF-8 with fallback to Latin-1 on read, preserving trailing quotation marks in string fields and stripping embedded line breaks and NUL characters on write; `CadPlotStamp.SaveParameterFile` and `LoadParameterFile` write and read it, a file of another
kind refused, `"other.pss" is not a plot stamp parameter file (.pss).`. The codes of location (0 lower left, then lower right,
upper left, upper right), orientation and the user-field list (one `str` line a field) follow mm.pss for its defaults.
Orientation is the place in AutoCAD 2021's own list of the Advanced Options, Vertical then Horizontal, so 0 vertical and 1
horizontal, as mm.pss and Inches.pss both hold 1 for their horizontal stamp. Location 0 is the lower left of both files;
AutoCAD's strings list the corners Top left, Top right, Bottom left, Bottom right, which cannot be the order of the codes
since 0 is the lower left, and no file of another corner has been read, so codes 1 to 3 are not confirmed. A file AutoCAD
wrote with several user fields has not been read either. With no confirmation from AutoCAD's own output, a stamp of several
fields is one line a field.

## LAYOUTWIZARD

**LAYOUTWIZARD** is AutoCAD's Create Layout wizard: **Begin** (the name, offered as LAYOUT New offers it), **Printer**,
**Paper Size** (with the units of the layout, millimetres or inches; pixels for PNG and JPG), **Orientation**, **Title Block**,
**Define Viewports**, **Pick Location** and **Finish**. Nothing is written before Finish, which makes the layout, shows it and
is one UNDO. The layout plots its own sheet at 1:1. In an imperial drawing (MEASUREMENT 0) the sheet is offered in
inches, as AutoCAD 2021 makes a new layout there.

- **Title Block** offers None and the `.dwg` and `.dxf` files of a folder: the template folder where it holds any, else the
  `TitleBlocks` folder beside the program, with OpenCAD2D's own **A3 title block** and **A1 title block** (no title block of
  Autodesk's is shipped). One larger than the sheet is marked `too large` and may still be chosen. It is inserted as a
  **Block** or attached as an **Xref** at the lower left corner of the printable area, scaled from its units to the
  drawing's as INSERT scales it (ours, in millimetres, by 1/25.4 in a drawing of inches). A file whose name no block can
  have (`A3=v2.dwg`) is refused, and so is the drawing itself as an Xref.
- **Define Viewports**: **None**; **Single**; **Std. 3D Engineering Views** (top at the upper left, south-east isometric at
  the upper right, front at the lower left, right at the lower right); or an **Array** of rows and columns. The spacing is in
  the layout's units, 5 mm or 0.2 in by default. The scale is **Scaled to Fit** (the model drawn fills each viewport) or a standard one.
- **Pick Location**: **Select location** shows the new sheet and asks two corners for the viewports; without a pick they fill
  the printable area, 410 by 263 on ISO A3.

From code, `CadLayoutWizard.Create(document, new CadLayoutSetup { Name = "Plan", Viewports = CadWizardViewports.Array,
Scale = "1:50" })` makes the same; a program attached over Remote and the MCP server reach it as `layout_wizard`.

## PDFSHX

PDFSHX is 0 or 1, kept for the session and set by `PDFSHX` or its alias `EPDFSHX`. A text drawn in an SHX font is its
strokes in the PDF, which no reader's search finds. With PDFSHX 1 the writer writes its words again over the strokes,
in the canvas's own font and a letter opaque by 1 part in 255, which a PDF reader's search and copy find and no eye sees on a
sheet (a plot of ROOM 1 in opencad2d differs from one without by no more than one level in a pixel). AutoCAD writes the
text as comments of the PDF; the presenter writes it as the page's text. AutoCAD's initial value is 0, as here; its console
here had 1, a profile that had set it. Only the PDF writer reads PDFSHX, and a drawing keeps it nowhere.
[`CadPlotSettings.PdfShx`](xref:OpenCAD2D.CadPlotSettings) carries it.

## IMPORT

IMPORT (`IMP`) asks for the file in the window's Import File dialog (an Open dialog) or, with FILEDIA 0, `Enter import file
name:`, as AutoCAD 2021's console does. A name that is not a file is answered `Can't find file.`. The presenter brings in a
DWG or a DXF drawing, as a block of the file's name placed as INSERT places one (`Specify insertion point or
[Basepoint/Scale/X/Y/Z/Rotate]:`, then the scale and the rotation). Any other type, the WMF, ACIS, 3DS, IGES and the rest of
AutoCAD's list, has no reader here: `.WMF files cannot be imported by the presenter, which reads a DWG or a DXF drawing:
nothing was imported.` AutoCAD's Import File lists none of DWG and DXF (they are for INSERT and OPEN), so this dialog's one
type, `Drawing (*.dwg;*.dxf)`, is the presenter's own.

## Layouts, viewports and a PDF from code

In an imperial drawing (MEASUREMENT 0) `-LAYOUT New`, and `Layouts.Add` of AutoLISP, give the new layout a Letter sheet
(ANSI A, 11 by 8.5 inches) with its scale in inches, as AutoCAD 2021 does.

A program makes a sheet without the commands. [`CadLayouts`](xref:OpenCAD2D.CadLayouts) does the work of LAYOUT New, the page setup and MVIEW with a
scale given, each call one undo step and none of them typed at a command prompt (so a name that starts with `(`, `!` or `'` is only a name):

| Call | What it does |
|---|---|
| `CadLayouts.List(document)` | how each space is set up, model space first: sheet, size in millimetres, turn, unit, what is plotted, scale as `1:50`, plot style, viewports |
| `CadLayouts.Add(document, "Plate A3", "ISO_A3", true)` | adds a layout on a sheet of `CadPaper.Standard` (`ISO_A3`, `ISO A3` and `A3` are one), plotted at 1:1 (with null for the paper: ISO A3, and in an imperial drawing ANSI A, 11 by 8.5 inches, 1 unit to 1 inch); refuses a name the drawing has, `Model` and AutoCAD's forbidden characters |
| `CadLayouts.SetPageSetup(document, "Layout1", "A2", null, "extents", "1:50", "acad.ctb")` | changes only what is given: sheet, `landscape` or `portrait`, `layout`/`extents`/`display`/`limits`, a scale as `1:50`, `2:1`, `0.02` or `fit`, the plot style table |
| `CadLayouts.AddViewport(document, "Layout1", new[] {20, 120, 220, 280}, "1:10", new[] {600.0, 400.0}, new[] {"Notes"})` | a viewport whose frame is the rectangle on the sheet, showing 10 times its size of model space about the centre, with the layers frozen in it alone; gives its handle |

A frame 200 by 100 at 1:10 shows 2 000 by 1 000 units; a centre left out is the middle of what model space draws. `CadPlot.WritePdf(path,
document, "Layout1", paper, scale, fit)` (in `OpenCAD2D.Rendering.dll`, beside `CadRender`) plots a layout as the PDF plotter does with the
layout's page setup, or with a sheet, a scale or fit given for that plot alone (a sheet or fit given here takes the layout's whole
paper onto the sheet, so that an A3 layout asked onto A4 is scaled down; a page setup's own Fit is 1:1), and, with the overload that takes a `window` (a
`DisplayBox`, null for the layout's own plot area) as a last argument, only that window of the space, as PLOT's Window plot area does; it writes the text of an SHX font also as invisible text so that
the words of a plot can be found; it gives the `CadPlotPage` as it was laid on the sheet. From outside the app the same calls are
`CadRemoteDocument.GetLayoutSetups`, `AddLayout`, `SetPageSetup` and `AddViewport` (the request `sheets`). Python's `drawing.layouts` is the
[guide](../python.md#sheets-from-code-layouts-viewports-a-title-block-and-a-pdf).

## Plotting from a tool

A tool written for AutoCAD plots unchanged, its namespaces changed (`OpenCAD2D.Mgd`, `OpenCAD2D.PlottingServices`): the
page setup set with `PlotSettingsValidator`, a `PlotInfo` validated with `PlotInfoValidator` while its layout is the
current one, then `PlotEngine`'s `BeginPlot`, `BeginDocument`, a `BeginPage`, `BeginGenerateGraphics`,
`EndGenerateGraphics` and `EndPage` for each page, `EndDocument` and `EndPlot`. The pages are drawn as PLOT draws them,
each as the drawing is at its `EndGenerateGraphics`: what a transaction still open has written is on the page, as in
AutoCAD 2021.

The devices are None, the printers of Windows, and the app's writers under AutoCAD's names: `DWG To PDF.pc3` (the other
`AutoCAD PDF (...).pc3` names give it too), `PublishToWeb PNG.pc3` and `PublishToWeb JPG.pc3`. A PDF holds any number of
pages of one sheet size, a PNG or JPG one. Plotting is in the foreground, whatever `BACKGROUNDPLOT` says, and needs the
app's window: with none, `BeginDocument` is refused in words. `PlotReactorManager` hears the plots of tools and those of
PLOT and PUBLISH, a sheet PUBLISH sends to a printer among them.

## Publishing from a tool

`Application.Publisher` publishes as AutoCAD's (`OpenCAD2D.Publishing`). A tool lists its sheets in a `DsdData`, a
`DsdEntry` for each layout, and calls `PublishExecute`; `PublishDsd` publishes a .dsd file. `WriteDsd` and `ReadDsd` keep
such a file in AutoCAD 2021's form. The sheets are published as PUBLISH publishes them: `SheetType.SinglePdf` writes a PDF
of each sheet, named as its `Title`, into `ProjectPath`; `MultiPdf` one PDF, `DestinationName`, a page each at its own
sheet size; `OriginalDevice` sends a sheet whose page setup names a printer there. DWF and DWFx are refused. A sheet
that cannot be plotted is passed over and told on the command line, and the others are published. Sheets whose
titles make one file name (`a:b` and `a_b`) are a file each, the later one `a_b (2).pdf`. What a transaction still open
has written is on the pages.

As in AutoCAD, `PromptForDwfName` is true in a new `DsdData`, and the name of a `MultiPdf` is asked for unless a tool
sets it to false. Three sheets of two drawings (ISO A4, ISO A3, ISO A4 landscape) make a PDF of three pages of those
sizes, in the order of the list.

The publisher tells a tool of every publish, its own and PUBLISH's: `AboutToBeginPublishing`, then for each sheet
`BeginPublishingSheet`, the plot's `BeginPage`, `BeginSheet`, `EndSheet` and `EndPage`, and at the end
`AboutToEndPublishing` and `EndPublish`, or `CancelledOrFailedPublishing`.

## See also

- [Editing as AutoCAD does](editing.md): the command line and the undo steps.
- [The sheet of a layout](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/drawing.md#the-sheet-of-a-layout): the LAYOUT the page setup is kept in, and its sheet.
