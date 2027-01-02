# Changelog

Older versions, from 4.0.0 back, are in [CHANGELOG-ARCHIVE.md](CHANGELOG-ARCHIVE.md).

## Unreleased

## 8.0.0 (2027-01-02)

The app, its setup and its command line speak ten languages; drawings, commands and programs stay as they are.

**NEW.** The app speaks ten languages: English, 简体中文, Español, Português (Brasil), Français, Deutsch, 日本語, 한국어,
Русский and Tiếng Việt. Options, tab OpenCAD2D, starts with **Language**, the ten by their own names. Apply or OK changes the
window at once, with no restart, and neither the drawing nor the command running is touched. A first start takes the language
of Windows; a machine with settings from an earlier version stays English until its user chooses. The ribbon, the menus, the
tooltips, the palettes, the dialogs, the messages and what the command line explains are translated. Command names, aliases,
variables and option keywords (`[Close/Undo]`) stay English, and so does everything written into a drawing and everything
AutoLISP, scripts, Remote, MCP, Python and plugins read: 492 commands and 60 mixed sessions gave the same answers and the same
DXF in each language, but for the clocks. A text not translated is shown in English. The columns of LIST, STATUS, TIME,
-UNITS, MASSPROP and the other listings are straight in each language, measured by the font of the command line, and TIME
writes its dates as the language does.

**NEW.** The setup speaks the same ten languages, that of Windows by itself, and the setup of an update the app starts that of
the app.

**CHANGED.** The release is compiled ahead: the app started with a drawing of 40 000 objects is ready in 1.75 s for 2.01 s, the
first start after a setup in 2.3 s for 2.7 s, and a start with no drawing takes 1.3 s as before (medians of five in a Windows
Sandbox). The setup is 130 MB for 100 MB and the program folder 82 MB larger.

**BREAKING.** Some public constants of OpenCAD2D.Core and the app that hold a sentence (titles and messages) are `static readonly` now: code
that uses them in an attribute, a `case` or a `const` of its own has to be changed, and all other code compiled again.

**FIXED.** A contextual ribbon tab (Hatch, Table Cell, Image, PDF Underlay, Array, Block Editor) wider than the window
scrolls across, by the bar under it or the mouse wheel, so that every button can be reached.

**FIXED.** The words of the check boxes on the Hatch, Image, PDF Underlay and Array tabs are light on the dark ribbon; they
were black.

**FIXED.** In Purge, the names of what can be purged are light on the dark list; they were black.

**FIXED.** The Remove button of the tab stops in Paragraph can be seen: it went past the edge of its group, and now stands on
a second line.

**FIXED.** TRIM by a fence no longer stops at "Value cannot be null." where the fence cuts a piece it has just made.

**FIXED.** HATCH and BOUNDARY no longer run out of memory when a point is picked beside a MINSERT whose many cells overlap one
another: only the cells near the area are traced.

**FIXED.** The description of SECURELOAD says what its values do: 1 asks before it loads a file from outside the trusted
folders, 2 loads only from the trusted folders.

## 7.1.0 (2027-01-01)

U, REDO and layers switched are quick on very large drawings, and a layer that is off hides what lies on it alone, as in
AutoCAD 2021. Needs GeometryHelper 15.2.1.

**FIXED.** U and REDO right after a layer change (a colour, off, frozen, locked, LAYOFF, LAYFRZ, LAYON) no longer read the
whole drawing again: the layers' records are written back, and the drawing saves to the same bytes as before. In a DWG of
38 712 entities and 6 421 blocks U of a layer's colour takes 0.1 s for 0.4 s, and in one of 50 951 blocks 0.2 s for 1 s.

**FIXED.** U and REDO of any other change take about half the time on large drawings: in the same DWG the U of a MOVE pressed
right after it takes 0.4 s for 0.9 s, and reading a drawing back needs half the memory.

**NEW.** Download from Share takes the link of a tool's page in any language of opencad2d.com
(`https://opencad2d.com/vi/share/stairs`, `https://opencad2d.com/zh-cn/share/stairs`).

**CHANGED.** A layer that is off hides what lies on it, not the whole of a block reference on it, as AutoCAD 2021: an
INSERT on layer HOST switched off still shows, picks, snaps and plots what its block holds on other layers, and hides what
it holds on layer 0. A dimension and a table on a layer off are the same: what their blocks hold on other layers, as an
arrowhead block drawn on a layer of its own, stays. A frozen layer hides all of it, as before. Drawings with layers off
under block references show more than they did: freeze the layer to hide the whole references. FIND set to leave out
hidden objects finds the attribute values on other layers that such an INSERT still shows.

**FIXED.** Switching a layer that lies inside blocks draws what changes, not the references whole. On a drawing of
309 000 objects, LAYON of a layer off since the drawing opened took 2.3 s to the painted window and now 0.9 s, the
picture the same pixel for pixel, and switching such a layer off took 1.0 to 1.7 s in the frame after and now 0.05 to
0.2 s for most layers. On a drawing with one very large block, showing a few objects of a layer in it took 2 to 4 s and
now 0.3 to 0.7 s, and switching a layer of that block off took 2.5 to 5 s in the frame after and now under 0.2 s for
most layers.

**FIXED.** With a tool that overrules how objects are drawn (`DrawableOverrule`), LAYERP, LAYUNISO, U and LAYON ask it
again for no object shown as it was before the layers were hidden.

## 7.0.1 (2026-12-30)

Showing hidden layers again takes no time on large drawings. Needs GeometryHelper 15.2.0.

**FIXED.** Layers shown again are drawn at once. LAYERP after LAYISO, LAYUNISO, LAYON, LAYTHW, U and a layer switched
back on drew again every object of the layers shown: on a drawing of 38 712 objects and 1 100 000 lines and curves to
draw, LAYERP took 3.3 s to the painted window and now 0.15 s, the picture the same pixel for pixel. The display list of
before the layers were hidden is kept, up to three, while the drawing is in front and memory allows (1.5 GB free and
1 KB for each line or curve of the list beside that); it can take as much memory again as the drawing's list where many
blocks are on both hidden and shown layers.

**FIXED.** The first objects picked after U or REDO, in a drawing with groups, no longer wait while every block of the
drawing is read: ERASE after REDO takes 0.3 s for 0.8 s on the drawing above.

**FIXED.** LAYERP of many layers is as quick as LAYISO: 10 ms for 70 to 140 on a drawing of 367 layers.

**FIXED.** REGEN and opening a drawing with many clipped block references are quicker and make half the garbage: REGEN of
the drawing above takes 2.0 s for 2.5 s.

**FIXED.** After a layer was renamed and another given its old name, objects could be left out of the window until a
REGEN, where one of the two layers was off or frozen.

## 7.0.0 (2026-12-30)

A major version for the changes that break, marked **BREAKING.** below. Needs GeometryHelper 15.2.0.

**FIXED.** Each viewport of the Model tab keeps its own view direction, snap, grid, UCSICON, visual style, lens and, with
UCSVP 1, UCS and elevation, as AutoCAD 2021's does; a save gave every viewport those of the first. A click in another
viewport shows its own, -VPORTS 2, 3, SIngle, Join, Save and Restore carry them with their tiles, a view saved there takes
the viewport's view direction, twist, lens, visual style, UCS and elevation, and U takes a change of them back from the
viewport that got it, which becomes current again. A U or a REDO of anything else leaves every viewport its own, and a
saved viewport configuration is written with the settings of its viewports, where a save made them copies of the current
one. A drawing of one viewport is written as before, but that the current UCS goes into its record where that has one.

**FIXED.** A name typed with a space is taken whole at the layer state prompts, at the layer named by LAYDEL and LAYMRG and
at -VIEW sEttings' Layer snapshot. A multiline style's name ends at the space at MLINE STyle, as AutoCAD 2021 reads it.

**BREAKING.** SCRIPT, NETLOAD and CUILOAD look for a file named with no folder on the support path, as AutoCAD 2021 does: the
current folder and, for SCRIPT and NETLOAD, the drawing's folder are searched only with LEGACYCODESEARCH 1. SCRIPT ran a
script lying beside the drawing, and the three took a file of the current folder.

**FIXED.** With two copies of the app running, a tool palette, a tool, a trusted folder or a plugin loaded at start added or
taken away in one is no longer undone when the other saves after it. The lists of the settings file were merged already.

**FIXED.** XCLIP Invert clip, and the arrow of a clip's grip, write a clip turned inside out as AutoCAD 2021 does, so
that AutoCAD reads it as inverted (`290` 1) where it read an ordinary clip of 11 points: the boundary as picked is kept
under `ACAD_XREC_ROUNDTRIP` of the filter's extension dictionary, in DXF and DWG, and copies keep it.

**FIXED.** EXPLODE, XPLODE, BURST and REFEDIT keep the clips of the block references a block holds, where each clip was
lost. As AutoCAD 2021 does, an explode keeps them where the exploded reference's scales are alike in size (-1, 1, 1 and
2, 2, 2) and drops them where they are not (2, 3, 2).

**FIXED.** INSERT with explode (`*block`), an associative array of clipped references with its copy, EXPLODE and BURST,
and a tool's `ExplodeToOwnerSpace` keep the clips, as AutoCAD 2021 does, where each lost them.

**FIXED.** A command's option that sets a system variable tells it to tools, AutoLISP reactors, plugins and Remote, as
AutoCAD 2021 does: MLINE STyle (`CMLSTYLE`), -LWEIGHT, SKETCH, SPLINE Method and Knots, EXTEND mOde, ELEV, LIMITS, BASE,
FILL, QTEXT, UCSICON, ATTDISP, TRACE, WIPEOUT Frames, DIM LAyer and SPLINE Degree (`SPLDEGREE`). A switch of layout
tells none of the variables each space has a value of its own for.

**FIXED.** The Style option of -ATTDEF makes the style current (`TEXTSTYLE`), as AutoCAD 2021 does.

**FIXED.** A command that is refused or fails after a switch to a layout leaves the header in the order the switch wrote
it, so that REDO of U writes the same bytes.

**CHANGED.** A clip turned inside out on an external reference no longer walks the drawing referenced at every REGEN: of
a REGEN of 500,000 lines, 0.6 s of 0.9 s went to it.

**CHANGED.** The core library is GeometryHelper 15.2.0. A layer that only a layer group filter names is erased and purged, as
in AutoCAD 2021. Letters past U+FFFF, such as an emoji, stand in the names and texts of a DWG, where AutoCAD showed their
escapes. A new name of a layer, block or style refuses the invisible characters AutoCAD refuses (U+200B, U+200D and the
like), for AutoCAD throws a DXF with one away. A DXF of R12 says that its annotative texts and attributes are not
annotative, as AutoCAD writes it. After U a table style no longer holds the cell style map that only a save adds.

**NEW.** A guide for programmers who come from AutoCAD (docs/presenter/from-autocad.md), and three sample tools of
OpenCAD2D.Mgd in `Samples` beside the app, one source each for both programs: `BOLTROWS` (rows of bolts, with tests),
`PLATE` and `PLATEPALETTE` (a jig, a ribbon tab, a palette, settings) and `DRAWINGSCHEDULE` (the blocks of a folder of
drawings in a table).

**NEW.** `OpenCAD2D.exe --plugin Tool.dll plan.dwg` starts the app with a tool loaded, in a window of its own, as a
debugger needs; the samples' `launchSettings.json` use it for F5 in Visual Studio.

**NEW.** `OpenCAD2D.Hosting.HeadlessDrawing` runs a tool's commands with no window, for the tool's own tests.

**NEW.** The setup installs the converter, `OpenCAD2D.Converter.exe`, beside the app.

**NEW.** The NuGet package `OpenCAD2D.Mgd`, from 7.0.0: a tool written for AutoCAD builds against it with no app
installed (`dotnet add package OpenCAD2D.Mgd`; `ExcludeAssets="runtime;contentFiles"` for a tool the app loads).

**FIXED.** The app of the setup loads a plugin given as C# source (DrawingInfo, DrawRandom and HelloWorld among them):
the setup of 6.0.0 held version 8.0 of `System.Collections.Immutable.dll` and `System.Reflection.Metadata.dll` where the
compiler needs 9.0, and each such plugin was refused with "Could not load file or assembly".

**FIXED.** `HostApplicationServices.WorkingDatabase` of OpenCAD2D.Mgd holds what a tool sets only until its command ends
or another drawing is made current, as in AutoCAD 2021; it kept it for every drawing, so that a command in one drawing
could work in another.

**FIXED.** A vertical or horizontal cell margin of 1.5 set on a table of OpenCAD2D.Mgd before it is appended is kept;
the table style's took its place.

**FIXED.** PUBLISH of many large drawings no longer ran the app out of memory. Every drawing of the list was held until
the last sheet; now they are held while the memory allows (a quarter of what is free), the first of the list first, and
any other is read again as its page comes. A list that fits publishes as fast as before (twelve drawings of 200,000
lines, 0.9 times); in a process held to 4 GB the same twelve take 1.1 to 1.2 times as long and peak at 1.7 to 1.9 GB, and sixty
are published where they ran out of memory. The PDFs, events and messages are the same, but that a drawing written over
between Add Sheets and Publish is now published as its file holds it, and one deleted is `Drawing not found`.

**FIXED.** Faults of tools of OpenCAD2D.Mgd that show in the app's window only. A command of a tool named by AutoLISP's
`command` ran once the whole expression had ended, so `(command "LAYERSET") (tblsearch "LAYER" "HOLES")` gave nil;
`command` waits for it now, and it runs on the window's thread, so that the palettes and modeless windows it shows are the
app's and stay, from a line typed or a `c:` command. A command sent with `SendStringToExecute("PLATE ")`, as a ribbon
button of a tool sends it, ran on a thread of its own: its dialog belonged to no window while the app's window stood
still, and it runs on the window's thread now, as a typed one; one that sends itself is still stopped after 100 texts.
What `Editor.WriteMessage` wrote with no command running, or from a button of a tool's dialog, showed only at the next
prompt. A modeless WPF window shown by a command that runs on a thread of its own (a macro with words left, say) took the
app down now and then, or left it unable to close. And the app ended with "Unrecoverable system error" as it closed with a
tool's pane on the status bar.

**FIXED.** One Esc at the command line ends the window started by a click in empty space, its box and its "Specify
opposite corner" prompt together, as AutoCAD 2021; the first Esc dropped the box only.

**FIXED.** MVIEW NAmed and MVIEW NEw make their viewport with its display locked, as AutoCAD 2021 does, and so does the
Viewports dialog for a viewport of a named view.

**FIXED.** A view saved on the Model tab or on the paper takes the clipping of where it is saved from, as AutoCAD 2021's
does: a new view saved from a clipped tile is clipped, and one saved over another no longer keeps the clip it had. -VIEW
Restore on the Model tab gives the current tile the view's clipping, or takes it away, and each tile keeps its own clip
distances when the drawing is saved.

**FIXED.** A name typed with a space is taken whole at MVIEW NAmed and Restore, -VPORTS Save and Restore, -DIMSTYLE Save
and the Style option of TEXT and MTEXT, as AutoCAD 2021 takes it; the name ended at the space.

**FIXED.** A viewport given a named UCS that had not been written into the drawing yet names it: the UCS is written into
the UCS table with it.

**FIXED.** While a viewport is worked through, the named view box of the View tab lists the model views, shows a view
picked in the viewport and keeps its name until that view is moved; it listed the views of the layout.

**FIXED.** The words of the dimension style samples stand clear of one another where DIMTAD, DIMJUST, DIMTVP and the
variables of fit are random too: of 600 such styles, 57 ran together on the Lines page, 28 on Symbols and Arrows and 1 on
Fit. The other samples are drawn as before.

**NEW.** The app reads a tool's partial CUIX of AutoCAD: CUILOAD, CUIUNLOAD, MENULOAD and MENUUNLOAD, with the dialog
Load/Unload Customizations and, for a script and AutoLISP, prompts on the command line. Its ribbon tabs (panels, rows, sub
panels, split and toggle buttons, slide-outs, launchers) stand in the ribbon; its pull-down menus are drop-down buttons in a
panel Menus. Macros run as a plugin button's do, with DIESEL after `$M=`, and one that starts `*^C^C` repeats until Esc. A `.cuix` of a `.bundle` is loaded with the bundle;
OpenCAD2D.Mgd has `Application.LoadPartialMenu` and `UnloadPartialMenu`. Toolbars, shortcut menus, keys and workspaces are
counted and left out.

**CHANGED.** A large button's name in a tool's ribbon is cut with "..." after two lines; "~" in a macro, where no command
waits, is passed over.

**CHANGED.** What ERASE took is brought back where it stood in the draw order,
whatever was erased or saved since; a polygon mesh AutoCAD smoothed is drawn from its own grid; a TEXT, MTEXT or
attribute of a file that names no style is of the file's first text style, as in AutoCAD 2021, where it was of Standard,
and the file keeps no name in it where not edited. A dimension style that names no text style reads Standard.

**NEW.** A tool of OpenCAD2D.Mgd names a plot style by its object (`PlotStyleDescriptor`; `PlotStyleNameId` of the
drawing, an entity, a layer and a layer in a viewport; `PlotStyleName` of an entity in a drawing of named plot styles),
gives the drawing its preview picture (`Database.ThumbnailBitmap`), and shades the plot of a layout or a viewport by a
visual style or a render preset (`SetShadePlot`, `ShadePlotId`).

**FIXED.** The tables of OpenCAD2D.Mgd where AutoCAD 2021 does otherwise: `SetOverrides` takes a content number of -1 or
past 0; the inside lines of one cell are passed over; a line round a range that names nothing to set is not an error;
`Columns[i].Style` of cells that differ reads empty; `GetCustomData` of several cells is null; custom data takes a `short`.

**NEW.** A tool of OpenCAD2D.Mgd reads and writes the last names of AutoCAD's tables: the cell style of a cell
(`CellRange.Style`, `Table.GetCellStyle`, `SetCellStyle`), what a cell and a table set over their style
(`GetStyleOverrides`, `CellStyleOverrides`, `TableStyleOverrides`, `ClearTableStyleOverrides`, `GetOverrides`,
`SetOverrides`), `GetGridProperty` and `SetGridProperty`, `SetCellType`, `GetValue` with a format option, tooltips and
custom data of cells; also `Ole2Frame.Position3d`, `Database.IsEmr`, `IsBeingDestroyed` and
`OriginalFileSavedByMaintenanceVersion`. The converter's guide says what stands for each COM call.

**CHANGED.** OpenCAD2D.Mgd does as AutoCAD 2021 does where the library now can: an erased object opened with `openErased`
is written (U takes the erasure back as before, a write to an erased object is not kept for U and REDO); a multiline style
of no element goes into the drawing and may be emptied or reset there; a multiline keeps a vertex given twice. A multiline
is still drawn by no style of no element, and MLINE says so.

**CHANGED.** A copy of annotative objects from a drawing before R2007 is made in the drawing's own version, which keeps
their scales.

**FIXED.** `entmod` of a text style's font file (group 3) keeps the style's typeface, as AutoCAD 2021's does.

**FIXED.** `Database.SaveAs` of a tool raises `AbortSave` whatever stops a save that raised `BeginSave`.

**FIXED.** U back to the start gives the first drawing back to the byte where a first step switched to a layout: after
`(setvar "CTAB" "Layout1")` in a new drawing, U left `$TILEMODE` and the paper limits in the header. Such a switch now keeps
the drawing before it, which U reads.

**FIXED.** A clip turned inside out on an external reference (XCLIP Invert clip, the arrow of the clip's grip, a grip or
stretch of an inverted boundary) draws its box round what the referenced drawings hold, nested ones too, as AutoCAD 2021
does: a circle 1 m from the boundary was hidden, the box being taken from the reference's empty block.

**FIXED.** A system variable a dialog changes is told once at OK or Apply, and none at Cancel, to tools, AutoLISP reactors,
plugins and Remote: Options, Drafting Settings, Drawing Units (`INSUNITS`), Point Style (`PDMODE`, `PDSIZE`), the Dimension
Style Manager (`DIMTXT` and the rest, `DIMSTYLE`) and Properties with nothing selected (`CECOLOR`, `CELTSCALE`); so are
Set Current of the layer palette and of the text, multileader, table and multiline style dialogs, a dimension style picked
in Search Content, the Linetype Manager, Lineweight Settings, the text height box and the annotation switches of the status
bar. A handler that sets a variable of its own is told of it once, where it was told twice.

**FIXED.** A clip turned inside out on an external reference follows the drawing referenced when that is reloaded or
changes, as AutoCAD 2021's does: a circle added 2 m away stayed hidden until the clip was made again.

**FIXED.** A DXF with no handles and no entity (a header and an empty ENTITIES section) is given `$HANDSEED` on opening:
what was drawn in it had no handle, and a grip drag said the drawing has no such entity.

**FIXED.** A named view shown in a viewport (-VIEW Restore through it, MVIEW NAmed, the Viewports dialog) gives it what
AutoCAD 2021 gives: the view's UCS where it keeps one and the viewport keeps its own (UCSVP), its front and back clip, off
where the view has none, and its layer snapshot as layers frozen in that viewport, the layers it shows thawed and switched
on in the drawing. -VIEW Restore into a viewport restored the snapshot to the drawing's layers, colours and all; MVIEW
NAmed and the dialog gave none of the three. Set Current of the View Manager while a viewport is worked through puts the
view into it, and -VIEW Save through a clipped viewport keeps the clipping.

**CHANGED.** Restoring a named view's layer snapshot sets on, frozen and the current layer alone, as AutoCAD 2021 does:
colours, linetypes, lineweights, locks, transparency and plot settings are left as they are (they were restored), and a
layer made since the view was saved is frozen.

**FIXED.** The words of the sample on the Symbols and Arrows and Text pages of the dimension styles stand clear of one
another in 100 random styles, where 19 and 2 of them ran together.

**FIXED.** A tool's ribbon panel narrowed to one button shows its first item's picture where that is a vector picture
(`DrawingImage`), not the icon of the plugins; a picture given after the panel was drawn is shown too.

**FIXED.** Many transient graphics of a tool are drawn faster: those that do not meet are drawn together, the picture the
same.

**NEW.** The other overrules of AutoCAD's run in a tool of OpenCAD2D.Mgd. `ObjectOverrule`, `TransformOverrule` and
`PropertiesOverrule` are asked by MOVE, COPY, ROTATE, SCALE, MIRROR, ARRAY, ERASE, OOPS, EXPLODE, STRETCH, WBLOCK and LIST,
so that a tool may keep an object from being erased or keep the words of a block level as it is turned. `OsnapOverrule` and
`GripOverrule` with `GripData` and `MultiModesGripPE` give an entity snaps and grips of the tool's own, `GeometryOverrule`,
`HighlightOverrule` and `VisibilityOverrule` what AutoCAD asks them. `Editor.PointMonitor`, `PointFilter` and `Rollover`
follow the cursor: words beside it, temporary graphics, another point in place of the one picked or typed. With no such
overrule and no handler the commands run as before.

**NEW.** A tool of OpenCAD2D.Mgd publishes as one of AutoCAD: `Application.Publisher` with `PublishExecute` and `PublishDsd`,
`DsdData`, `DsdEntry` and `DsdEntryCollection`, read and written as AutoCAD 2021 writes a .dsd file, and the events of a
publish (`AboutToBeginPublishing`, `BeginPublishingSheet`, `BeginSheet`, `EndSheet`, `EndPublish`,
`CancelledOrFailedPublishing`), which the app's own PUBLISH raises too. The sheets go to PDF through the app's PUBLISH; DWF
is refused in words. 50 layouts of ten drawings publish as fast as with PUBLISH.

**FIXED.** A tool's handlers of the plot events are no longer run on the worker thread while a sheet set is published to
PDF: they run on the window's thread.

**FIXED.** A sheet list (.dsd) that AutoCAD wrote with names in other languages is read: its `\U+XXXX` letters were taken
as they stand, and letters of the system's code page as Latin-1.

**CHANGED.** Save List of the Publish dialog writes a .dsd file as AutoCAD 2021 does, so that AutoCAD reads our lists: in
the system's ANSI code page with `\U+XXXX` for other letters (it was UTF-16), square brackets in a sheet's name as round
ones, and no password. Lists saved by earlier versions are read as before.

**FIXED.** Two sheets published to a PDF each whose names make one file name (`a:b` and `a_b`) went into one file; each now
has its own. A cancel that came with the last page of a sheet set's PDF told the publish as canceled although the file was
written.

**FIXED.** AutoCAD 2021 keeps the constraints of a drawing it reads from our DXF, and audits our DWG without an error. It
drops a constraint of a DXF that is off by 3E-10 mm or more; a correction smaller than 1E-10 of a coordinate (5E-8 mm at
500) was not written back, so a line made level from (500, 500) to (600, 500.000000005) stayed off by 5E-9. Of 800 files of
200 random drawings 6 had one AUDIT error and 8 drawings lost a constraint in DXF; of 1200 files of 300 new drawings none
loses one or has an error. A horizontal or vertical constraint between two points that lie on each other is still dropped
from a DXF: AutoCAD's own DXF of such a drawing loses it too.

**FIXED.** An edit no longer moves constrained objects that are not tied to what was edited. Moving one of two parallel lines
moved two collinear lines elsewhere in the drawing by 8E-5 mm, and by 3E-4 mm after a few hundred edits.

**FIXED.** A line symmetric to another keeps its length when the other is rotated or stretched about a symmetry line that
stays: rotated by 30 degrees about (0, 0), a line 102 long left its partner, 100 long, only 87 long.

**CHANGED.** After a MOVE or another edit, more of what is tied follows as in AutoCAD 2021: an arc goes whole after the line
it touches (its angles kept), and of a symmetry of two points or two lines the first object and the axis stay where they are
where the edit can be met so, of two circles the axis. After a STRETCH, a line with one end joined to the stretched line,
put on it, or level or upright with it, turns about its other end instead of moving off the way it ran. Of 200 random
drawings 126 look as AutoCAD's after a MOVE of one object (112 before).

**NEW.** OpenCAD2D.Mgd raises the events of the objects of a document's drawing, as AutoCAD 2021:
`Database.ObjectOpenedForModify`, `ObjectAppended`, `ObjectModified`, `ObjectErased`, `ObjectUnappended`,
`ObjectReappended`, `BeginSave`, `SaveComplete`, `AbortSave` and `DatabaseToBeDestroyed`, and on one object
`OpenedForModify`, `Modified`, `Erased`, `ModifyUndone`, `Unappended`, `Reappended`, `Cancelled`, `ObjectClosed` and
`Goodbye`, with `IsUndoing` and `IsNotifying`. They are raised for what tools write and for what the app's commands,
AutoLISP, U and REDO write. A handler may read and may write another object, which one U takes back with the edit it
answers; the object that called it is refused (eWasOpenForRead, eWasNotifying), and during U and REDO every write is
(eWasOpenForUndo).

**NEW.** The other events of a tool's drawing: `ObjectModified` for a layer or another record changed in place, for an
object opened for write and left as it was and for the block something is appended to; the object events of a drawing
opened in the background; `UpgradeOpen` on the object a drawing's handler is given; `Copied`, `ModifiedXData` and
`SubObjectModified`; the deep clone, insert, wblock, external reference, DXF, variable, construction and disposal events
of `Database`; and the events of `LayoutManager` and `LayerStateManager`. An object
that was there before a tool added its handler is told of when U removes it, and no handler writes it during U or REDO.

**CHANGED.** A status bar switch or its key (ORTHO, GRID, SNAP, OSNAP, POLAR, OTRACK, DYN, LWT) tells its system variable
to tools, AutoLISP reactors and Remote, as typing the variable does.

**CHANGED.** A property filter of layers is tested as AutoCAD 2021 tests it: `!=` compares the text with no wild cards
(`NAME!="A*"` passes every layer, where it passed those not beginning with A), `NAME==""` passes none, a text with no
`==` or `!=` passes every layer, All Used Layers lists layer 0 and Defpoints only where something is on them or they are
current, and Unreconciled New Layers never lists the two. New Property Filter writes the plot style as
`PLOTSTYLENAME`, which AutoCAD reads.

**FIXED.** The layer filters of a drawing saved by AutoCAD 2004, kept only in `ACAD_LAYERFILTERS` with no extended data,
are listed by the Layer manager.

**NEW.** OpenCAD2D.Mgd has layer filters and clips. `Database.LayerFilters` is read and set as in AutoCAD 2021, with
`LayerFilter`, `LayerGroup`, nested filters and the current one: a tool that groups the layers `A-WALL`, `A-DOOR` and
`S-BEAM` under filters `NAME=="A-*"` and `NAME=="S-*"` gives the tree the Layer Properties palette shows at once, one step U
takes back. `SpatialFilter` under `ACAD_FILTER`, `SPATIAL` clips a block reference as XCLIP does, on the screen, in plots and
for picks and snaps; its bounds and intersection tests answer as AutoCAD's. Unlike AutoCAD, `Inverted` set on a filter just
added takes effect at once. [Layer filters and clips](docs/presenter/plugins.md#layer-filters-and-clips-of-a-tool-written-for-autocad).

**NEW.** A tool of OpenCAD2D.Mgd shows palettes as one of AutoCAD does: `PaletteSet` with Windows Forms controls (`Add`) and
WPF elements (`AddVisual`), `Palette`, `Visible`, `Size`, `MinimumSize`, `Location`, `Dock`, `DockEnabled`, `KeepFocus`,
`Activate` and its events. A set is one of the app's own palettes: it floats or docks left or right under its title, its
palettes are tabs along the edge from the second on, and Clean Screen and HIDEPALETTES hide it. With a Guid it opens where
it was left, workspaces keep it, what the tool writes in `Save` is given back in `Load`, and one made with a command is shown
by that command at the next start where it was left open and its tool is loaded. A Windows Forms control keeps its keys
(typing, Delete, Ctrl+Z, Esc) as a box of the app's palettes does; after a button of the palette has drawn or asked for a
point, the drawing has the keyboard. `Application.DoDragDrop` with a `DropTarget` drags a block or a row from a palette onto
the drawing. There is no auto-hide, roll-up, opacity, docking at top or bottom or HTML palette.

**NEW.** A tool of OpenCAD2D.Mgd plots as one of AutoCAD: `PlotFactory`, `PlotEngine`, `PlotInfo`,
`PlotInfoValidator`, `PlotProgressDialog`, `PlotConfigManager`, preview and the events of `PlotReactorManager`, which the
app's own PLOT and PUBLISH raise too. A page is drawn by the app's one plot path: a page a tool plots is, byte for byte, the
PDF -PLOT writes of the same page setup. `PlotSettingsValidator` lists the printers of Windows and the PNG and JPG writers;
`PlotSettings` has `PlotTransparency`, `SetShadePlot`, `PlotAsRaster`, `PlotWireframe` and `ShadePlotId`,
`BlockTableRecord.LayoutId` and `Database.ThumbnailBitmap` are read. A model space page setup a tool adds to the drawing
stays one of model space, and a page setup in no drawing takes a view of the working one.

**FIXED.** A table of many rows whose words make its rows higher is drawn anew in seconds, not in most of a minute: a table
of 2,000 rows by 8 columns took 44 s the first time and now takes 1.5 s. A table drawn before is drawn again faster too,
its words laid out once for all the cells that hold the same, and the next time only the changed ones: one cell changed in
2,000 rows takes 1.5 s in place of 2.2 s. The block drawn is the same.

**FIXED.** A script, a Remote client, a Python tool, MCP and a command nested in a tool's are shown no dialog by PURGE,
LAYER, INSERT, VPORTS and the other commands that have a way on the command line: they ask there, as AutoCAD 2021's scripts
do and as `(command ...)` did. A tool's nested command showed a file dialog at its first prompt (PNGOUT, SAVEAS).

**FIXED.** MVIEW NAmed gives its viewport the view's target and twist.

**NEW.** The launcher of Layout Viewports, in the Layout tab of the ribbon, opens the Viewports dialog (VPORTS).

**FIXED.** The words of the sample in the dimension style previews ran into one another with two tolerances one over the
other (Deviation, Limits) and with alternate units beside a tolerance.

**NEW.** A tool of OpenCAD2D.Mgd draws as one of AutoCAD draws with its graphics system. A `DrawableOverrule`, added with
`Overrule.AddOverrule` and filtered by ids, extended data, an entry of the extension dictionary or `IsApplicable`, draws
objects otherwise (a pipe along a polyline, hidden texts, a colour by extended data): on the screen, in layout viewports,
plots and pictures, at once when it is added or removed and again when an object of it changes. Picking, snaps and extents
stay the object's own, and with no overrule nothing is slower. `TransientManager` shows entities and drawables of a tool over
the drawing, never saved, picked or plotted; `WorldDraw` and `ViewportDraw` draw arcs, ellipses, polygons filled,
polylines with widths, rays, dots, text in a text style, pictures of plain pixels, under transformations and clip rings.
`Editor.DrawVector` and `DrawVectors`, `Entity.Highlight` and `Unhighlight`, `Group.SetHighlight` and
`DrawJig.ViewportDraw` are there too; vectors and highlights stay on the screen until REDRAW or REGEN. Unlike AutoCAD, a
tool cannot write to the drawing or regenerate it while it draws (eWasNotifying), and Esc stops one that draws without
end. [What a tool draws](docs/presenter/plugins.md#what-a-tool-written-for-autocad-draws).

**NEW.** OpenCAD2D.Mgd has multilines and associative arrays: `Mline`, `MlineStyle` and its elements, and `AssocArray` with
rectangular, polar and path parameters, `VertexRef`, `EdgeRef` and `ItemLocator`, over the app's own MLINE and arrays. A tool
makes a multiline of STANDARD at scale 20 or an array of 3 columns and 2 rows with the same code as in AutoCAD 2021; angles of
arrays are degrees, as there. The parameters of the constraints are read and changed with `AssocNetwork` and
`AssocVariable` (name, expression, value): `d1` set to `width*2` with `width` 25 makes its line 50 long at once.
Geometric constraints are added as the well known samples add them, with `Assoc2dConstraintGroup`,
`AssocPersSubentityIdPE` and `AddGeometricalConstraint` (horizontal, vertical, parallel, perpendicular, coincident,
collinear, tangent, concentric, equal, symmetric, fix), read back and deleted. As in AutoCAD 2021 nothing moves until the
network is evaluated: a line (0, 0) to (100, 10) made horizontal then starts at (-0.4988, 10). With one constraint or a
few in the group the object that moves is AutoCAD's: of two lines the one added to the group later, its end kept, whichever
the constraint names first; a line tied to a circle moves to it. A drawing saved before the evaluation is solved at the next
one. Dimensional constraints a drawing has are read; a tool does not make one yet, and a space has one constraint group.

**CHANGED.** A parameter of the constraints keeps its handle when the constraints are solved or changed, as AutoCAD 2021
keeps a variable; it was written anew under a new handle each time.

**NEW.** The rest of a tool's ribbon, as AutoCAD 2021 answers it: split buttons, menu buttons and menus, radio button
groups, combo boxes and galleries (in the panel, behind a box or behind a button), contextual tabs
(`ShowContextualTab`, `HideContextualTab`), drawn in the green of the app's own, and buttons of the quick access toolbar in
the title bar (`ComponentManager.QuickAccessToolBar`). A click on the upper part of a split button runs the current item's
command, a click on a gallery item makes it current and runs it. Spinners, sliders, flow and fold panels, forms, window
items, the application menu and InfoCenter are not there; `Differences/UI.md` of the library lists the rest.

**FIXED.** A panel of a tool's tab that was folded is measured again when the tool changes what it holds: a shorter text no
longer leaves it folded at the same window width.

**FIXED.** A plugin that was unloaded stayed in memory once a window had drawn: WPF keeps the name of every assembly loaded
when it looks a XAML address up, and the ribbon's binding kept rows it had drawn. Ten reloads of a tool with every kind of
list now give each of the eleven assemblies back.

**FIXED.** Dynamic input shows the length and the angle, not X and Y, at a point that a tool of OpenCAD2D.Mgd, a plugin, a
jig, AutoLISP's `getpoint` or a program's pick asks from a base point, as AutoCAD 2021 shows a second point; the other
corner of `getcorner` and `GetCorner` keeps X and Y. The kind of the question goes before its words ("Corner of the
wall" asked by `GetPoint` or `getpoint` is a point, with a line to the cursor and no rectangle), and a command that a tool
runs and pauses (`Editor.Command` with `PauseToken`) shows the fields it shows when typed.

**FIXED.** A jig's preview of a new entity in a drawing of named plot styles no longer leaves the current plot style
(CPLOTSTYLE) on the entity.

**NEW.** VPORTS in a layout shows the Viewports dialog, as AutoCAD 2021's: one page with Current name, the eleven standard
viewports, Viewport Spacing and Change view to, then `Specify first corner or [Fit] <Fit>:`. It asked the prompts of MVIEW,
which -VPORTS still does, and VPORTS with no window or run by a script, AutoLISP or a program. A named view picked keeps its
target and twist in its viewport.

**NEW.** The previews of the table style dialogs are moved and zoomed as those of the dimension style: drag, wheel, double
click, arrows, + and - and Home.

**CHANGED.** The previews of the table style dialogs write no chips on the table: the words of the field, as `Horizontal margin
= 1.5`, stand in a line under each frame.

**CHANGED.** A field of a grip's dynamic input that refuses what was typed is framed in red, 2 pixels, with the text selected,
until the cursor moves or the next character comes, as AutoCAD 2021's.

**FIXED.** The magnifier of the dimension and multileader style previews cut what it showed, as the "32" of the text height at
4 times: it now takes the largest of 2, 3, 4 and 8 at which that is wholly inside it, and 2 for words too long for that, as
"32 [1,260]" with alternate units.

**FIXED.** A plugin's menu on a file tab was told no selected path while the Drawings list was closed: it is told the tab's own.

**FIXED.** A layer command that changes nothing, as ON of a layer that is on, no longer marks the drawing as modified (DBMOD
already read 0, as AutoCAD 2021). Plot of a plotted layer now reads 1, as AutoCAD. A layer of an external reference told to
be as it is keeps no mark of an override, as AutoCAD 2021 keeps none.

**NEW.** OpenCAD2D.Mgd has tables as AutoCAD's: `Table`, its cells, rows, columns and borders, `TableStyle`, formulas and fields,
breaks, the way the rows run, and data links. A table not yet appended takes blocks in its cells. Formulas follow rows and
columns put in or taken out, and one over decimal numbers shows `21.0000`, as AutoCAD 2021. 2,000 rows by 8 columns are filled
and drawn in 2.6 s.

**CHANGED.** `Sum`, `Average` and `Count` in the formulas of tables pass over cells of words, as AutoCAD 2021; they gave
`#####`.

**NEW.** A tool of OpenCAD2D.Mgd shows the app's Select Color, Select Linetype, Lineweight and file dialogs and Windows' task
dialog, adds items to the right-click menu, and puts panes, tray icons and bubbles on the status bar; all of it goes when the
tool is unloaded.

**NEW.** A tool of OpenCAD2D.Mgd makes ribbon tabs, panels and buttons as one of AutoCAD makes them with `Autodesk.Windows`
(now `OpenCAD2D.UI`): `ComponentManager.Ribbon` and `ItemInitialized`, `RibbonServices.RibbonPaletteSet`, tabs, panels,
row panels and their breaks, separators, buttons, toggle buttons, check boxes, labels, text boxes, tooltips and the panel's
launcher and slide-out. A change of a property is drawn at once; a click gives the handler the item, on the window's thread,
and what it throws is written on the command line. A tool's tabs stand after the plugins' tabs, look as the app's own and go
when the tool is unloaded. The app's own tabs are listed too, under AutoCAD's ids (`ID_TabHome`, `ID_TabInsert` and the
rest): a tool may add a panel to one, which stands after the app's panels and folds first; what the app made is read only.

**NEW.** Jigs in `OpenCAD2D.Mgd.dll`: `Editor.Drag` with `EntityJig`, `DrawJig` or a selection and a `DragCallback`,
`JigPrompts` and its options, with the prompts, refusals and statuses of AutoCAD 2021 (points in world coordinates, a
distance with no base point measured from the last point, Enter refused unless `NullResponseAccepted`). In a window the
entity follows the cursor and is drawn as a preview: nothing is put into the drawing until the tool does it. With no
window (a script, a test) the sampler is called once for each answer. `WorldDraw` draws lines, polylines, arcs, circles,
texts and entities, under transformations.

**CHANGED.** A union of regions leaves a face that meets no other with its
own edges, as AutoCAD 2021: two boxes of eight lines united apart are two faces of eight lines, where they were of four.
500 regions united one by one by a tool take under 1 s where they took 21 s, and a table is no longer read whole at the
first read after a write. `IntersectWith` asked to extend, from AutoLISP and from tools,
carries a ray back past its base point and an open polyline on by its end segments; `ActualWidth` and `ActualHeight` of an
MTEXT in a TrueType font with `\H` or a stack are measured; a text that names no style follows a renamed Standard; a
drawing with a constrained spline, block, xline or ray saves as AutoCAD 2021 reads it; a DXF or DWG with a fit spline over
square roots or uniform parameters keeps its curve. A DWG keeps a table cell's own margins where the cell has an
alignment or a fill of its own, and a leader whose note is erased loses the size of the note and its hook line, as in
AutoCAD 2021.

**CHANGED.** In a drawing a tool reads beside the one shown, `TransformBy` of an object under 2D constraints takes the
points of its constraints along, as AutoCAD 2021; in the drawing shown they stay until the constraints are solved, as
before.

**FIXED.** An object under 2D constraints moved out of their plane, as by MOVE to z = 5, loses them as one erased does,
with the dimension of a dimensional one, as AutoCAD 2021; MOVE and `vla-move` kept them, unmet.

**FIXED.** The seam of a closed spline whose end knot spans differ, a point beside it moved by its grip, STRETCH or
SPLINEDIT, stands where AutoCAD 2021 puts it: with a last span twice the first, the second point moved to (3, 6) and the
last but one at (-6, 0), at (0, 4); it stood at (-3, 2).

**FIXED.** TRIM of a line with Edge Extend and a fitted or spline-fit polyline as the cutting edge cuts where AutoCAD 2021
does: every segment runs on, and so for TRIM of a dimension. A lightweight polyline whose end vertex is given twice
carries nothing on at that end.

**CHANGED.** COPYCLIP, CUTCLIP, WBLOCK and REFEDIT of objects under 2D constraints show their percent and hear Esc within
the copy, and -XREF Bind within each reference.

**CHANGED.** The **DRAWINGS** panel is closed until asked for, since the file tabs show what is open: the canvas starts at
the window's left edge. Every profile starts with it closed once after the update and then as it was left; a workspace saved
before keeps what it says. View › Interface › Drawings, QVDRAWING, the key given to DRAWINGS and a new × in its title show
and hide it. Closed, no folder is listed for it and `MainViewModel.FileRows` is empty. The settings key is
`window.drawingsPanel`; `window.drawings` is read only inside saved workspaces.
Shown, it makes only the rows in view: a drawing in a folder of 2 000 files opens with the list shown in 0.17 s (3.5 s
before) and the search box answers in 0.2 s (4 s before).

**CHANGED.** The ribbon's **Settings** tab follows Options: a button for each of its ten tabs, by name and order, and a panel
Tools with Units (UNITS), Text Style (STYLE), Shortcuts and Security; the buttons Appearance, Canvas, Text and fonts, Folders
and Save and export are gone (their names still open their tab). OPTIONS with no tab opens the tab shown last, kept in the
settings file as AutoCAD 2021 keeps its own (`options.lastTab`); it opened Files.

**CHANGED.** With Window selection method on Both (PICKDRAG 2), a press on empty space begins as click and click and becomes a
press and drag only after the button has been held, as in AutoCAD 2021: let go within half a second, the box waits for its
second click however far the pointer went; held for half a second it drags past 30 pixels, for a second past 5. It drew a lasso
as soon as the pointer moved 4 pixels, so a click by a hand still moving selected with a lasso.

**NEW.** The preview of the dimension and multileader style windows is moved with a drag of the left or the wheel button, and
with the focus by the arrows, + and - and Home; some of the sample always stays in sight. A change of a value now keeps the view
you moved or zoomed to, also when the sample grows by more than a fifth.

**CHANGED.** The preview of the dimension and multileader style windows writes nothing on the drawing: the field and its value,
as `Text height  DIMTXT = 2.5`, stand in one line under the frame. The magnifier covers no lit part (it stands under the line in
the Modify Multileader Style window) and goes once the preview is zoomed to twice Fit.

**NEW.** `.bundle` folders, as AutoCAD's autoloader reads them: the `.dll` and `.lsp` parts that `PackageContents.xml`
gives for Windows and AutoCAD R24.0 load at start from an `ApplicationPlugins` folder beside the app, in
`%ProgramData%\OpenCAD2D` or in `%AppData%\OpenCAD2D`, a `LoadOnCommandInvocation` part at the first start of its command.
CUIX, ARX and compiled LISP parts are named as left out. The trusted folders and SECURELOAD hold for them as for any
plugin, and Load/Unload Applications names each part's bundle and state.

**NEW.** A tool of OpenCAD2D.Mgd loaded as AutoCAD loads it: `Assembly.LoadFrom` and `Runtime.ExtensionLoader` give its
commands and LISP functions at once, and a C# source plugin whose `.csproj` names `OpenCAD2D.Mgd`, as the converter's
copy does, is compiled against it.

**FIXED.** A plugin's libraries under `runtimes\win*` are found, ahead of the stub of the same name beside it, and a
native file beside a `.dll` loaded by itself is found. A call of a tool's `[LispFunction]` with numbers and words costs 8
microseconds instead of 12.

**FIXED.** An object marked annotative whose context data holds no annotation scale is not shown, as AutoCAD 2021 shows
none: a HATCH, TEXT, MTEXT, leader, multileader, tolerance, attribute definition or dimension, in a space or in a block,
whatever ANNOALLVISIBLE and CANNOSCALE say. Such objects were drawn, plotted, picked and counted in the extents; they are
now left out of all four and stay in the drawing as they were. `-OBJECTSCALE` Add or Annotative No shows one again. By our
own choice, two that AutoCAD may not show are still drawn, so that nothing is lost from sight: a flagged object with no
context data manager at all (copies made by earlier versions are such), and a dimension whose list of scales is empty
(AutoCAD draws some of those and not others).

**FIXED.** A copy that could not take its annotation scales along (into a drawing of R2000 or R2004) was saved with the
annotative flag and no scale, and AutoCAD 2021 showed nothing of it: it is now saved as not annotative. COPYCLIP from a
drawing of R2000 or R2004 takes the scales along. A DXF of R12 is written with no annotative flag, as AutoCAD 2021's.

**NEW.** `USERS1` to `USERS5`, the texts a program keeps while a drawing is open, saved in no file, as AutoCAD 2021's. A
session with no window has `PICKBOX`, `APERTURE`, `AUTOSNAP`, `CURSORSIZE`, `POLARANG`, `POLARMODE` and `DYNMODE` too.

**NEW.** `DBMOD`, `DWGTITLED`, `SAVENAME`, `SAVEFILE`, `TEMPPREFIX` and `LOGINNAME`, read only, as AutoCAD 2021:
`(= (getvar "DBMOD") 0)` tells a routine that nothing is to be saved.

**FIXED.** `INSBASE` set by SETVAR or a program kept the old Z; it keeps the Z given. A real variable set by a program is
read back as it was set, as AutoCAD 2021: `HPANG` and `GFANG` 0.5 read 0.50000000000801, `ANGBASE` and `CHAMFERD` were
turned into one turn, `CENTEREXE` and `CENTERLTSCALE` 1/3 read 0.333333 at once, and `DIMJOGANG` 123456789 was taken.

**FIXED.** `SETVAR` or a variable's name typed with the value it has raises `SystemVariableChanging`,
`SystemVariableChanged` and the reactors of AutoLISP, as AutoCAD 2021.

**FIXED.** The definition points of dimensions, and every other point on the layer Defpoints, are drawn as dots whatever
PDMODE and PDSIZE are, as AutoCAD 2021 draws them; they showed the mark of the point style. Such a point is picked at the
dot alone and adds only its place to ZOOM Extents.

**FIXED.** A layer the drawing got with no LAYER command, as Defpoints under its first dimension, and then renamed: what
was on it was not drawn again, and kept its old layer name on the screen until the next change of a layer redrew it.

**CHANGED.** The dot of a POINT on the screen (PDMODE 0, a point on Defpoints, the middle of the marks of PDMODE 32, 64
and 96) is one pixel, as AutoCAD 2021's; it was a disc 3 pixels across. Selected or under the cursor it is still the disc,
now with the halo of rollover highlighting round it. The Viewer package and pictures of `CadRender` in pixels draw it as
one pixel too; SVG, plots and their previews are as before.

**CHANGED.** A dot of a hatch pattern (DOTS, AR-SAND, AR-CONC) on the screen is one pixel, as AutoCAD 2021's; it lit up to
3 by 3 faint pixels. Where the dots come closer than 2 pixels the fill is lighter to match: what their pixels would cover.
The Viewer package the same. SVG and plots keep their wider dots.

**FIXED.** Objects pasted (PASTECLIP, PASTEBLOCK, PASTEORIG) with layers new to the drawing were drawn as on layers it
had not until the next REGEN or change of a layer: a line of a red layer white, one of a frozen or switched-off layer
shown.

**CHANGED.** SPLINEDIT Edit vertex Add on a spline that is not periodic puts the picked point in as a control point, with a
knot at its place, as AutoCAD 2021 does; it put in a knot and kept the curve. Next and Previous stop at the ends.

**CHANGED.** BREAK of a closed POLYLINE drawn as one leaves two pieces, cut at its first vertex too, as AutoCAD 2021 does; it
left one.

**CHANGED.** JOIN asks "Convert to circle?" where the arcs come round to the start of the first one, as AutoCAD 2021 does:
an arc from 1 to 2 radians with one from 0 to 1 picked after it is a circle. Of objects picked at once it asks only where all
are arcs of one circle.

**FIXED.** JOIN, PEDIT Join and PEDIT Multiple Join keep and drop the ties of dimensions as AutoCAD 2021 does in most
cases; some of lines and arcs picked together, and of polylines left drawn as one (PLINETYPE 0), still differ.

**NEW.** The start and end of an elliptical arc take geometric constraints.

**FIXED.** FILLET and CHAMFER of two lines given by their entity names, as `(command "_.FILLET" e1 e2)`, keep the longer
parts as AutoCAD 2021 does; they took both at (0, 0) and said "radius is too large" or kept the short ends. BREAK of an
object given so asks its first break point. A line given so with a polyline keeps its longer part, two polylines a routine
gives by their names are left as they are, and FILLET, CHAMFER and BREAK take `_L` for the object made last.

**FIXED.** BREAK and TRIM of a lightweight polyline send the points of dimensions they cut away to the cut, TRIM of the
middle of a line ties its far end to the second piece, and PEDIT Join that takes lines at the start of a polyline keeps
its dimensions on their points. A dimension of the middle of a segment or of the centre of an arc segment stays on its
segment or is let go, where it moved to another segment, and an aligned dimension whose points are both cut away comes to
the cut.

**CHANGED.** PEDIT Join of a polyline with tied dimensions is quicker: 6 000 lines in 0.5 s, 4 to 7 s before.

**FIXED.** GCCOINCIDENT of a free line or arc to a point GCFIX holds moves it whole, as AutoCAD 2021; it stretched it.

**FIXED.** `DBMOD` reads 1 after a layer is added or changed and 3 after its colour is changed or it is turned on or off,
as AutoCAD 2021, and a layer told to be as it is already changes nothing of it.

**FIXED.** Level words of a radius or a diameter after STRETCH bend their leader where AutoCAD 2021 bends it.

**FIXED.** A radius of 0 typed at a circle's grip ends the command and leaves the circle, as in AutoCAD 2021; a click on
nothing after an object snap override is refused at a distance or an angle prompt as at a point prompt.

**NEW.** `OpenCAD2D.Converter`, a command line that makes a copy of a C# tool written for AutoCAD (a solution, a project,
a folder or a `.cs` file) that builds for OpenCAD2D: the namespaces, the references and the project files are changed in
the copy, old-style projects become SDK-style ones for net8.0-windows, the build steps of the tool are taken out, and the copy is
built. What is missing is listed by file and line, told apart from what is outside the plan, gone in .NET 8 or an error
of the source. The original is never written to: a project that would write outside the copy is not built, and what led
out is taken out of the copy, as are a tool's own build programs and tasks. A `using` of what `OpenCAD2D.Mgd` does not have, with nothing of it used, is taken out
with a note. A converted tool whose start or event handler throws says the class, the file and the line. It is built from
the repository; the installed app does not carry it yet. See [the page](docs/presenter/converter.md).

**FIXED.** JOIN and PEDIT Multiple Join of many objects grew with the square of their count: 20,000 lines in zigzags took
133 s to JOIN, now 1.1 s; PEDIT Multiple of 20,000 lines turned into polylines and joined 15 s, now 1.3 s. What they make
is as before.

**FIXED.** Esc is heard during CHPROP, CHANGE, MATCHPROP and the other property edits of many objects, FIND's Find and
Replace All, COPYCLIP, CUTCLIP and WBLOCK, which leave the drawing as it was and write nothing; of 100,000 objects they
ran up to 3.7 s without looking.

**NEW.** COPYCLIP, CUTCLIP, COPYBASE, WBLOCK, INSERT of a drawing file, -XREF Bind and REFEDIT of an external reference
show their progress and are stopped by Esc while the objects are checked, before anything is written. A copy of objects
under 2D constraints, and one reference's bind, are answered once they have ended.

**FIXED.** A closed spline with no corner at its seam got one, or came open, where a grip, STRETCH or SPLINEDIT moved the
seam or a point beside it: it stays smooth, as AutoCAD 2021. A periodic spline has the grips of one period and stays
periodic.

**CHANGED.** JOIN of objects picked at once fills the gaps between lines, arcs or elliptical arcs only where all of
them are of one line, circle or ellipse, as AutoCAD 2021; with anything else picked beside them, a line elsewhere, a
circle or a text, only what meets end to end is joined, into a polyline or a spline. It joined the collinear ones
before. An arc of no radius picked as the source takes the others of no radius about its centre.

**FIXED.** SPLINEDIT's Move vertex, Add, Delete and Weight of a periodic spline took its periodicity away: they work on
the points of one period, as AutoCAD 2021, and Add puts the point picked in as a control point; Remove Vertex takes the
knot AutoCAD's Delete takes. A closed spline with a corner at its seam stayed flagged closed with its ends apart, and
STRETCH of one end of a closed spline of fit points made it periodic: both are open, as AutoCAD 2021 has them.

**FIXED.** JOIN ended with `*Error*` where a line of no length or an arc of no radius was among the objects: it joins the
rest, and a line of no length picked as the source is refused with `Source line has zero length.`

**FIXED.** A step of undo in a drawing of 200,000 objects cost a walk of every record: twenty edits of one object each
take 6 ms, 27 before (.NET Framework 4.8; 7 and 33 on .NET 8).

**FIXED.** Python type checkers reported three unknown types in `opencad2d` with numpy 2.6.

**FIXED.** A layout tab being dragged is let go by Esc, as a drawing's tab is; a tab let go just off its own place, the
order unchanged, shows its layout as a click does.

**FIXED.** Fonts, and files typed at -INSERT, -IMAGE Attach, PDFIMPORT, RECOVER, PSETUPIN, LAYOUT Template and the like,
on a network share that does not answer held the window for Windows' own wait; they are asked about as other files are.
So are AutoLISP's `findfile`, `load`, `open` and `vl-file-` functions, which answer nil there and say why, and the files
of DIMEX, DIMIM, WMFIN, SCRIPT, -WBLOCK and Write Block, ATTEXT, OPENSHEETSET, data links, standards and layer states.

**FIXED.** CUTCLIP stopped by Esc while it erased said nothing and could leave an empty undo step.

**NEW.** `CadApplication.LastWarning`, `app.last_warning` of Python and `warning` of an MCP tool's answer say that a
template, a font, a linetype file, a hatch pattern or a reference was left out because its server has not answered.

**FIXED.** A constrained elliptical arc is saved with its start and end, as AutoCAD 2021 writes it, so that AutoCAD's AUDIT
finds no error in the DWG; so is a constrained `TEXT` or `MTEXT`, with its point and the line of its words. A spline, a
middle point and a fixed point are written as AutoCAD writes them too, and AutoCAD's own fix of a spline's end and its
coincidence with a text's point are read.

**FIXED.** As AutoCAD 2021, a justified `TEXT` under a constraint is held by its alignment point: a line made coincident
with a text justified right at (10, 10) goes to (10, 10), not to the start of the words at (-13.33, 10), and a text a
constraint moves or turns takes both its points, so AutoCAD finds it where it was put. A text tied by its point alone keeps
its angle where a constraint moves it; a level one taken from (10, 10) to (100, 80) came out turned by 271 degrees.

**CHANGED.** A rectangle of lines whose upright side is asked to be level, or level side upright, is refused with
`Constraints cannot be satisfied.` where it was drawn out of shape.

**FIXED.** As AutoCAD 2021: a circle tangent to a line made level or upright turns with it, its radius kept; with a fixed
object down the chain what stands before it is still carried along; SCALE about its start of a line a dimension holds keeps
the end where it was scaled to; STRETCH of the corner of two lines made equal or perpendicular keeps the other end of the
one named first.

**BREAKING.** AutoLISP's `apply`, `mapcar`, `vl-catch-all-apply`, `vl-sort`, `vl-some` and the other functions of lists
take no function value, as AutoCAD 2021: `(mapcar car x)` and `(mapcar (lambda (a) a) x)` are `bad function`. Give the
name (`'car`), quote the lambda or write `(function (lambda ...))`. A name given the value of `command` calls nothing.

**CHANGED.** A number `command` gives at a point prompt is a distance towards the cursor, as in AutoCAD; with no cursor it
is refused as before.

**FIXED.** A get function asked after a command has ended is written after the `Command:` prompt on its line.

**CHANGED.** The fields of a grip stretched follow AutoCAD 2021's: Tab goes through the length, the angle, the change in
angle and the change in length (a line starts at the change in length), a polyline vertex has no angle field of its own, a
circle's quadrant has "Radius change" beside "Radius", and DYNDIVIS 1 shows the field Tab has reached and the next one.

**CHANGED.** A change in length typed while that length is locked is added to it, as AutoCAD 2021 does (a line of 100 with
the change 5 locked takes 7 as 12), both fields of a locked dimension show the lock, and what a field refuses stays in it,
selected, until it is typed over, the cursor moves or a click takes the point.

**CHANGED.** With ORTHO on, an Extension gives the point where the extension crosses the ortho axis, and Parallel gives
nothing, as AutoCAD 2021 does: from (0, 0), resting on the end (40, 55) of a line from (10, 40) and moving along its
extension gives (0, 35).

**FIXED.** A click on nothing after an object snap override (END typed, or chosen from the Shift+right-click menu) took the
cursor's point; it is refused with "No Endpoint found for specified point." and the prompt asks again.

**CHANGED.** The Viewports dialog's Four: Right and Four: Left are AutoCAD 2021's (a tile three quarters wide, three beside
it on the side named), and its preview starts at the top left tile.

**FIXED.** -PLOT's "?" listed only the plot style tables of the drawing's kind; it lists the .stb and the .ctb ones.

**CHANGED.** `(ssget "X")` and `(ssget "A")` give the objects of paper space first, then those of model space, each newest
first, as AutoCAD 2021.

**NEW.** `OpenCAD2D.Mgd.dll`, begun: NETLOAD and the Plugins folder take a .NET 8 tool written for AutoCAD with its
namespaces changed. Its `[CommandMethod]` methods are commands, `Editor.GetPoint`, `GetString`, `GetInteger`, `GetDouble`
and `GetKeywords` wait for the answer inside the method with AutoCAD 2021's prompts and refusals, and `IExtensionApplication`
runs. `Database`, `Transaction`, `ObjectId`, `Line`, `Circle`, `DBText` and the layer and block tables draw, inside a
transaction that U takes back as one step, and drawings are opened in the background. `Runtime` has `Exception` with
AutoCAD's words (`eInvalidInput`), `RXObject` and `RXClass` with the class dictionary, `TypedValue`, `Interop`,
`Utilities`, `Registry`, the attributes `CommandClass`, `ExtensionApplication` and `LispFunction`, and `Converter`, which writes 15.5 in architectural
units as `1'-3 1/2"`. `Colors` has `Color`, `EntityColor`, `Transparency`, their lists and `ColorConverter`; entities,
layers and `Database.Cecolor` and `Cetransparency` take them as AutoCAD 2021 does, and a colour read from a drawing keeps
the name of its colour book (there are no colour books to choose from). `Application` shows a tool's forms and WPF
windows (where a program drives the app, or there is no window, it says so), reads and sets the system variables in the
types AutoCAD 2021 gives (`LUPREC` a `short`, `MATCHMODE` an `int`), and raises its events; `DocumentCollection` opens,
makes, shows and closes drawings, `Document` has the command, LISP and close events, and a tool keeps its settings in
`%AppData%\OpenCAD2D\ToolSettings.json`. In `SystemVariableChanging` the tool reads the value the variable had, and
`Application.Quit` waits until the command has ended. More is to come; the files of
`src/OpenCAD2D.Mgd/Differences` list what is not there.

**NEW.** A tool's `[LispFunction]` is called from AutoLISP, takes and returns values as in AutoCAD 2021 (a whole number
returned keeps 16 bits: 100000 is -31072), may ask the user, run commands with `Editor.Command` and call other
functions. `Application.Invoke` calls it, `c:` commands and what `vl-acad-defun` now offers (one that fails writes its
error and gives Void, and the tool goes on), and `Document.GetLispSymbol` and `SetLispSymbol` read and set symbols.
`CommandFlags` `Session`, `DocExclusiveLock`, `DocReadLock`, `NoTileMode`, `NoPaperSpace`, `NoBlockEditor`,
`NoUndoMarker`, `NoMultiple`, `NoHistory`, `Undefined`, `Redraw` and `Defun` work, `GROUP.NAME` is typed, of two tools'
commands of one name the later runs, and a tool's command of a name of the app runs as `GROUP.NAME` or after UNDEFINE.

**FIXED.** Arc length dimensions whose ends stand at different distances from the centre (after STRETCH or a grip) turn
their words with the bisector of the ends, and count the third and two thirds of their arc point by where the extension
lines meet the dimension's arc, as AutoCAD 2021.

**FIXED.** Jogged radius dimensions after grips, as AutoCAD 2021: the grip of the drawn centre (and STRETCH of it) brings
the words to the radius a tenth of the way to the jog's end; the grip of the chord point does so for words off the line
and default words too; words put clear of the line under DIMTAD 0 no longer break it; and DIMJOGGED under DIMTMOVE 1 or
2 leaves words where they are put.

**FIXED.** BREAK, TRIM and JOIN of a POLYLINE drawn as one (PLINETYPE 0), and PEDIT Join, dropped every dimension tie
to it; the ties of the segments left whole, and of an end of a cut segment that is left, are kept, as AutoCAD 2021. A
polyline joined on drops them all, as there.

**FIXED.** Angle and arc length dimensions under DIMTMOVE 1 or 2 whose words do not fit: level words (DIMTOH) stand over
the arc, with a leader and a landing under 1, as AutoCAD 2021, not beside the first extension line; turned words under 2
stand at least two arrowheads past the arc, and an arc length's leader reaches past the ends it measures.

**FIXED.** Angles too narrow for their arrowheads keep their arc under DIMTIX with DIMSD1 or DIMSD2 alone, as AutoCAD
2021.

## 6.0.0 (2026-12-29)

A major version for the changes that break, marked **BREAKING.** below. Needs GeometryHelper 15.1.0.

**FIXED.** GCHORIZONTAL, GCVERTICAL, GCPARALLEL, GCPERPENDICULAR and GCCOLLINEAR of a line at right angles to what is
asked were refused with `Constraints cannot be satisfied`; they turn it as AutoCAD 2021 does, the length kept: a line
from (200, 100) to (200, 180) made level ends at (280, 100). So do the axes of ellipses and texts.

**CHANGED.** GCHORIZONTAL and GCVERTICAL take what is joined to the end that moves with the line, turned with it where
that end is the line's end and bodily where it is its start, and
GCPARALLEL or GCPERPENDICULAR of two segments of one polyline moves one vertex of the second, as AutoCAD 2021. Two points
of two objects made level or upright move the second object bodily.

**CHANGED.** ROTATE, SCALE or MOVE of one of constrained objects leaves the others running as they ran, as AutoCAD 2021:
a level line 80 long joined to an upright one 50 long, rotated by 40 degrees, stays 80 long, where it came out 45.2.
A circle stays on the side of a tangent line it is on.

**FIXED.** An angle of 90 degrees made here between lines joined end to start was read back in the wrong sector: ang1 =
45 then turned the second line to the other side; so did one AutoCAD saved.

**FIXED.** COPY, MIRROR and ROTATE with Copy gave the copy a level or upright dimension it no longer measured; it gets
none, as AutoCAD 2021.
**FIXED.** A click on a layout tab shows the layout. Since 3.0.0 a click on any tab but Model did nothing: the tab's
handler let go of the mouse before the button had seen the release, so that the button raised no click (CTAB still
showed the layout). A tab dragged and dropped back on itself shows its layout too.
**CHANGED.** A `command` in a routine writes its prompts as AutoCAD 2021: a get function or `princ` among the arguments
follows the prompt on its line (`Specify first point: PA: 30,1`).

**FIXED.** A periodic spline stays periodic through U, REDO, COPYCLIP and PASTECLIP, OOPS and the Block Editor, one of fit
points too, and a list in the periodic form given to `entmake` or `entmod` makes one.

**CHANGED.** `entmod` of a periodic spline gives it as not periodic, as AutoCAD 2021 does.

**FIXED.** A table of a DWG AutoCAD made, with a block with attributes in a cell, keeps what was edited in it when the drawing
is saved in its own version: the file held the table as it was before.

**BREAKING.** A routine takes `command` by its name alone, as AutoCAD 2021:
`vl-catch-all-apply`, `vl-some`, `vl-sort` and the other `vl-` list functions answer `bad order function: COMMAND`,
`(setq f command) (f)` is `cannot apply special form: COMMAND`, and `(apply command ...)` with the function's value is
`bad function`.

**FIXED.** The lines of a SCRIPT a routine runs answer the get functions, `entsel`, `ssget` and `PAUSE` that follow it,
where the user was asked. A table beside the drawing is listed by -PLOT's `?` and the Plot dialog.
A second SCRIPT the routine runs takes the place of the first, as in AutoCAD: its lines answer what is asked next.

**NEW.** `entmake` and `entmakex` make a LAYOUT, a VISUALSTYLE, an IDBUFFER and a LAYER_FILTER, which gave `nil`.

**FIXED.** A value of a dimensional constraint changed or typed moves what AutoCAD 2021 moves: the point picked first is
held and the other line or segment goes with it. A segment of a polyline 100 long given 120 now runs from 0 to 120 (was
-10 to 110); an arc given another radius keeps its centre (it moved by half the change); of an angle between two segments
the first stays. A dimension picked on the closing segment of a closed polyline names its start as segment 0, as
AutoCAD, so that a value changed there moves the same vertices. Two values changed at once, as of a rectangle's height
written `d1/2`, hold the first point too, where the whole figure moved.

**CHANGED.** GCCOINCIDENT of a point and an object moves the object of the second pick as it is onto the other, as
AutoCAD 2021: a line put by its start on another 10 below keeps its length, where only its start moved. GCFIX,
GCCOINCIDENT and the dimensional constraints name a vertex of a polyline on the segment AutoCAD names.

**FIXED.** MIRROR and ROTATE that keep the source gave a copy turned off the level GCHORIZONTAL, or off the upright
GCVERTICAL; it takes none, as AutoCAD 2021.

**CHANGED.** MIRROR with the source objects erased leaves every other object where it is, as AutoCAD 2021: a constraint
the mirrored object no longer meets goes (`1 constraint(s) removed`), where the other object was dragged after it before.

**NEW.** The solve of 50 constraints or more shows `Solving constraints` on the panel of long work and stops at Esc, a
Remote call that is cancelled or an MCP request that is cancelled, the command ended and the drawing left as it was.

**FIXED.** A network share that no longer answers holds a command 3 seconds and a window half a second, not the 20 or so
that Windows takes to give up: QNEW and NEW and their template, -LINETYPE Load, plot style tables, GETFILED's starting
folder, a file dropped on APPLOAD, external references, the Sheet Set Manager and its dialogs, drawings on another server
than their sheet set, and the list of a drawing's folder. What cannot be looked at is said, as "The server
\\\\plans\\drawings has not answered yet."; run the command again once the share is back. A share that is slow but alive is
waited for, up to 3 seconds by a command. Typed SAVE, SAVEAS and QSAVE, opening a drawing, a drawing dropped on the
window and the hatch pattern folders go the same way.

**NEW.** A plot whose plot style table is on a server that has not answered says so and what it uses instead: on the
command line, in the Plot dialog, in PUBLISH's report, and as `warning` of each page a plot by Remote, MCP or Python
answers; it says so too where a table may lie beside a drawing whose folder has not answered.

**BREAKING.** Python: `PlotInfo`, what `layout.plot_pdf` gives, has a fifth name, `warning`: code that takes it apart into
four (`file, sheet, scale, area = ...`) takes five, or reads `info.scale` by name.

**CHANGED.** GCTANGENT of two segments, or a segment and an arc, that do not touch moves what AutoCAD 2021 moves: the
object picked second goes as it is (a line along its normal, an arc or circle along the line of centres), and of two
neighbouring segments of a polyline the one picked first keeps its place, the vertex they share going to the point where
they touch. Neighbouring segments were refused before, and others could jump to the far side. Two circles or arcs of one
radius come to lie on each other, and a pick of another object, as a spline, is refused in AutoCAD's words.

**CHANGED.** Esc stops EXPLODE, XPLODE, BURST, JOIN, JUSTIFYTEXT, TXT2MTXT and PEDIT (Join, Width and its other
options, and the conversion of lines to polylines): the drawing is as before the command, with nothing to undo.

**FIXED.** TXT2MTXT and JUSTIFYTEXT of many texts no longer slow down with the square of their count: 100 000 texts
combined by TXT2MTXT in 2 s, not 30; 40 000 justified in 3 s, not 7.

**FIXED.** Esc while an old drawing with no handles is opened is heard at once: a drawing of 1 000 000 lines of R12 could
go on for 2 seconds more.
**FIXED.** Dimensions as AutoCAD 2021 draws and records them. A radius's or diameter's words the fit moves along the line
under DIMTMOVE 1, or a grip of the words pushes out, are recorded where they stand: level words dragged by their grip end
their landing at the dragged point and go out further for a greater height. An angle's words by a ray or over an
extension line under DIMTAD 2 go by the first point round the sweep: with it 40 out and the arc at 30, words of either ray
stand inside. Level words by an extension line of a slanting linear dimension stand clear by their box along the line.
DIMTEDIT of an arc length whose arc moves in puts that arc as far out as the point on the way of the old arc point (words
put 24 out on an arc of 40: the arc's centre moves 16.04, not 16), turns the words about the centre of the arc measured,
and keeps free words (DIMTMOVE 2) level under DIMTIH. An arc length's words off its arc leave the arrowheads in. Jog words
too long for the run between the jog and the arrowhead stand in its middle ("R21.12" at 14.85, not 16.9), and DIMTEDIT
brings words short of the jog past its end, as does the words' grip (DIMTIH off). Words put past an extension line under
DIMATFIT 0 or 1 turn the arrowheads out under every DIMTMOVE and with DIMTIX. An angle's free words (DIMTMOVE 2) stand
level under DIMTIH, words put on the bisector take the first third, and words put by DIMTEDIT under DIMTAD 2 and
DIMTMOVE 0 stand off the arc away from the points measured.
**CHANGED.** Selection as AutoCAD 2021: U at `Remove objects:` goes back to `Select objects:`, and a pick of objects taken
already is a step of U; with PICKADD 0 `(ssget ":E")` gathers its picks and a Multiple that takes nothing says
`1 selected, 0 found, 0 total`; SCALETEXT, JUSTIFYTEXT and DIMDISASSOCIATE say `0 found` for a line; `M` then `AU` draws
a window; a point picked at a command's `Select objects:` or at its pick of one object is LASTPOINT, not the corners of a
window typed as an option, nor `entsel`'s. Taking out an object that is not in the set is a step of U. `ssnamex` gives
method 6 for objects handed over as a set or a name or selected before `ssget`, 9 for a group by `G`, and the segment of
a polyline, where it gave 0.

**CHANGED.** `command` gives each argument to the command before it evaluates the next, as AutoCAD 2021:
`(command "_.LINE" "1,1" "2,2" (car 1))` leaves LINE waiting with one segment, where nothing was drawn.

**FIXED.** `command-s` of the command already waiting (LINE inside LINE) left both waiting; it runs inside and the outer
goes on. A script that a routine's `command` runs took its lines of AutoLISP for unknown commands; it is read once the
routine is done. A plot style table beside the drawing was `not found`. Load Linetypes and `linetypes.load` in Python did
not know `acadiso.lin` and `acad.lin`.

**NEW.** A new drawing has the multiline style STANDARD in ACAD_MLINESTYLE and the materials ByBlock, ByLayer and Global,
CMLSTYLE follows `dictrename` of the current style, and `entget` of a BLOCK_RECORD lists the block's beginning (360) and
its references (`{BLKREFS`).

**FIXED.** The cursor over a solid, a solid hatch or a gradient no longer fades or hides the words drawn over it: the
outline is ringed and the area left as drawn; one so large that no edge of it is in the view is washed with its colour at
half strength. A wipeout's ring is as heavy as a line's.

**CHANGED.** EXPLODE of an MTEXT in columns gives an MTEXT for each column, with that column's words, as AutoCAD 2021
does; a second EXPLODE breaks each into TEXT. Dynamic columns filling one column break into TEXT at once.

**FIXED.** A stack with a half that is empty or spaces alone, as the superscript and subscript buttons make them, is set
as AutoCAD 2021 sets it: in words 2 high the line of `a \Ssup^ ; b` stands at -2.70, was -4.70, so the lines after it,
the frame and the height follow; a half that starts with a space starts at the pen; EXPLODE writes an empty TEXT for an
empty half.

**FIXED.** MTEXT stacks as AutoCAD 2021 sets them: after a half that starts with a space (the subscript `\S^ 1;`) the
words stand where the space and the letters end (in words 2 high an M after `a\S^ 1;` at 3.78, was 3.40); an underlined or
overlined stack counts its lines in its height (`\La\S2^3;b` 2 high stands 0.8 lower than before); and a slanted TrueType
run is passed before a stack as before words of another look (0.40 further at 2 high and 15 degrees).

**FIXED.** MTEXT in TrueType fonts stands where AutoCAD 2021 puts it: a line with a run of spaces alone (`aaaa{\C1; }bbbb`),
or wrapped where the spaces dropped are of another run, stands 0.10 further right at 2 high, and the pen goes past a
slanted run (`{\Q15;b}`) by the lean of its tallest letter, 0.54 at 2 high.
**FIXED.** Radius, diameter and angular dimensions follow AutoCAD 2021 under more of the style. Words the fit places
(DIMATFIT 0 to 2) stand by the centre or the far rim under DIMJUST 1 and by the rim under 2: "R30" of a radius of 30
stands 6.733 and 23.267 out. Under 3 and 4 they stay inside but in a circle too small for its arrowheads ("R2.4" stands
outside, "R4" in), both dimension lines are drawn whatever DIMSD1 and DIMSD2 say, and DIMTIX keeps the words inside. DIMJUST 1
leaves out a radius's arrowhead where AutoCAD does, and there DIMSD2 takes the line past the words. Under ticks (DIMTSZ) the
justified words keep twice DIMTSZ clear, and level words clear the centre by the chord of their box.
A jogged radius's words under DIMTAD 2 stand under a line that slopes down, and level words under 2 and 3 clear their
box. An arc length's words moved under DIMTAD 2 stand away from the arc measured, and DIMTEDIT under DIMTMOVE 1 and 2
takes its arc point a third or two thirds round. Two-line angles under DIMJUST 1 and 2 have their words where AutoCAD has.

**FIXED.** STRETCH of a jogged radius's chord point alone moves it as its grip does, the centre staying; with a second
of its points the dimension moves whole. Words a chord point brings inside their default distance outside a circle are
default words again.

**FIXED.** Dimensions AutoCAD 2021 tied to a POLYLINE drawn as one (PLINETYPE 0) follow its edits: each names the vertex
its segment starts at, and MOVE, STRETCH, grips and PEDIT take the point along, a spline or curve fit included. Before, the
first edit of the polyline untied them. PEDIT's Edit vertex keeps each vertex's own record, so a vertex put in or taken out
leaves the other ties on their vertices.

**FIXED.** PEDIT Spline keeps the ties of dimensions as AutoCAD 2021 does, and Decurve gives the points back: on a
polyline the tie of corner k goes to point k - 1 of the curve; on a 3D polyline the ties of the first vertex stay, an
open one loses the others and a closed one takes them to the start of the curve. PEDIT Fit leaves the points.
**NEW.** An external reference gives the drawing its text styles and dimension styles, `xs|NOTES` flagged 48, on attaching,
opening and reloading, as AutoCAD 2021 does. TEXT on one is made by `entmake`, `entmod` and `setpropertyvalue`; a name
typed at -STYLE, TEXT Style, -DIMSTYLE, -RENAME or SETVAR is refused, and -DIMSTYLE ? lists the dimension styles with
`Xdep: xs`. A record is written to a file only where something uses it. AutoCAD 2021 writes none of them, and opens no
DXF that names one; here a dimension in one is saved in a bound style (`xs$0$XSD`), and in a DXF a text style an MTEXT is
written in is bound too, so that the file opens with AUDIT 0. Opening a drawing reads no reference for these records: they
are made at the first command, line of AutoLISP, edit or Remote request, so that a program that only opens a drawing and reads
its `Database` does not see them.

**FIXED.** A layer, linetype, text style or dimension style of the drawing's own with a | (`x|z`) is made current by the
Layer manager, the ribbon, SETVAR, LAYMCUR and LISP, and objects are drawn on it, as in AutoCAD 2021. A name typed at
-LAYER Set or Make and CHPROP is refused, as there. The Linetype Manager makes such a linetype current too, and Remote,
Python and the MCP tools give it and such a text style to objects.
**FIXED.** A plot to a file, EXPORTPDF, PUBLISH, PNGOUT, JPGOUT, BMPOUT, SVGOUT, WMFOUT and PSOUT stop at Esc while a
page, a picture or a file is being made, and a plot, publish, SVG export or picture a program asks of the app stops when it
cancels or goes away (Remote, and MCP attached to the app): nothing is written, and a file of the name stays as it was. A
program whose plot the user stopped by Esc is told it was cancelled.

**CHANGED.** LIST, Properties and STRETCH take a leader of a DWG with no hook line, and one of a DXF with no group 75, as
having none, as AutoCAD 2021 does; an elbow as long as the arrow is no longer taken for a hook. DXF files are as before.

**FIXED.** A DWG of R2004, R2010, R2013 or R2018 saved by 5.1.0 or before holds the hook line of a LEADER as a vertex of
its own, which AutoCAD 2021 reads as an elbow. Such a drawing is told by the writer it names and is put right as it is
opened: where the leader's end fits its note and the last segment lies along it, as long as the arrow, it is the hook line
again, and saved again it is right in AutoCAD too. Opening changes nothing else and does not mark the drawing as changed.
An elbow you drew just like that in such a file is taken for a hook line as well. Left as they are: a leader that no longer
fits its note, a DWG of R2000 or R2007, and a DXF saved from such a DWG, which names no writer.

**FIXED.** EXPLODE, BURST and INSERT with `*` keep a LEADER of a block tied to the note that comes out with it, and make its
end and hook line again from that note, as AutoCAD 2021 does, under any scale that is the same along both axes, mirrored,
turned or nested; before, the leader pointed to none. A leader that comes out without its note, one BLOCK takes without its
note and one NCOPY copies are let go and lose the hook line.

**FIXED.** A copy of a leader with its note (COPY, ARRAY, a path array) and a note put or added to a group make the leader fit the note again, as
AutoCAD 2021 does; `entmod` of a note in a block definition moves its leader there; the leader of each scale of an
annotative TOLERANCE or block note is made from where the note stands at that scale.

**FIXED.** A constraint parameter of a dynamic block takes its value set as AutoCAD 2021 does: the steps count from the
block's own distance, above the maximum the greatest step within it is taken (262.012, not 265.312), nought is taken but for
a radius and a diameter, and a value below nought leaves the parameter as it was. A linear, XY or polar value a hair above
the maximum goes to the greatest step within it too.
**FIXED.** A chain of constrained lines beside a GCFIX is solved in moments: MOVE of the line joined to the fixed one took
5 s in a chain of 150 lines and over 5 minutes in one of 500, now 0.03 s and 0.3 s; a MOVE no position meets in a chain of 500
took 3 minutes to be refused, now 0.4 s. GCFIX itself in a chain of 500 took 5 s, now 0.2 s.

**FIXED.** SCALE leaves a dimensioned size as it was, as AutoCAD 2021: an ARC with a radius keeps both ends where the chord
still fits, else its start and sweep; an aligned, horizontal or vertical distance of a line or a polyline segment holds its
start (or what GCFIX holds) and moves the other end; of two objects with a distance between them, both scaled, the point
picked first moves.

**FIXED.** BREAK, TRIM, EXTEND, FILLET and CHAMFER take the constraints off an end they cut away or move, and an equal
length off a line or segment they shorten or lengthen, as AutoCAD 2021: left there, a coincidence pulled the neighbour after
it, or undid the TRIM, and an equal length shortened the other line. The segments of a polyline keep their constraints and
dimensions through every one of the five, those BREAK takes to a new polyline too (FILLET of a constrained corner used to
leave the constraints uneditable). The command line says how many went (`1 constraint(s) removed`), and a circle broken into
an arc loses its own. An equal length stays where the two lengths are equal still, as after a corner of two equal sides
filleted, or chamfered 10 and 10.

**FIXED.** Taken as AutoCAD 2021 takes them: DCANGULAR 3Point on the ends of arc segments, DCALIGNED and DCLINEAR Object of
an ARC, and GCTANGENT of polyline segments that touch already. Three-point angles on the segments of one polyline are
written so that AutoCAD drives them; one saved by 5.1.0 is written right when the drawing is saved, copied by DXFOUT or
WBLOCK, one in a block definition too.

**FIXED.** ERASE of a constrained object says how many constraints went with it (`3 constraint(s) removed`), as AutoCAD
2021 does.

**FIXED.** A polyline whose later segment is constrained first (a DCALIGNED of it before the earlier one, a dimension
picked end to start) holds its two segments by the ends that meet: AutoCAD 2021's AUDIT found 1 error in such a DWG, now
none. An angle of three points on a polyline is written from the later segment first, as AutoCAD 2021 writes it, so that
AutoCAD turns the point picked third. Where a ray of such an angle runs along no segment (vertex (140, 60), points (0, 0)
and (100, 0) of an open polyline), the sector is written as AutoCAD writes it: the DWG had 1 AUDIT error and a value
changed there threw a vertex to (274, 132). Two points picked on one segment are both named on it, so that a value
changed later holds the end AutoCAD holds.

**FIXED.** A LEADER follows its note: its MTEXT, TOLERANCE or block moved, turned, scaled, mirrored or edited takes the end
and the hook line with it, at every annotation scale and in the same undo step, as AutoCAD 2021 does; the arrow stays. A
leader whose note is erased, exploded or left behind by a copy loses its hook line as well. A leader made to a block now
writes how far its end stands from the block's insertion point (212). Words above the line (DIMTAD not 0) are met under
their bottom line, however they are attached. CHSPACE of a note lets its leader go. A level last segment the user drew,
as in a leader of a DWG with no hook line, is kept.

**NEW.** `setpropertyvalue` sets `DimensionStyle` of a LEADER and a TOLERANCE.

**CHANGED.** The words of undo steps follow AutoCAD 2021: a command a typed form runs that changes something is
`(Lisp Expression) GROUP`; a command that changes something after an open group is one step with it (`CIRCLE GROUP TE`); a
typed routine that runs no command names the next step, one cancelled with Esc too; an unknown command closes the open
group.

**CHANGED.** `'REDRAW` and `'REDRAWALL` run transparently; `'_.REDRAW`, `'_.ZOOM` and `'_.-PAN` typed at the Command
prompt are steps written `'.REDRAW`, `'.ZOOM` and `'.-PAN`.

**CHANGED.** BCLOSE with Discard that keeps other changes no longer reads the entities of the spaces: in a drawing with
200,000 lines, the block is put back in a tenth of a second where that took over half a second.
**FIXED.** A pick, a click and `ssget` in a drawing with groups walked every group each time. The groups an object is in are
now kept until the drawing changes: in a drawing of 1,000 groups 500 `(ssget pt)` take 19 ms, were 726, and 2,000 clicks
3 ms, were 3.6 s.

**CHANGED.** `ssnamex` gives the corners of a window or crossing as AutoCAD 2021 does, half a pixel of the view outside those
given and cut to the view; the places a program's fence crosses each object, exact on circles and arcs; and every point of a
program's `ssget` in the world under a UCS.

**FIXED.** `entmake` and `entmakex` of an INSERT dropped the columns, rows and spacings (70, 71, 44, 45): they make a
MINSERT, as AutoCAD 2021, but that a count of 0, which AutoCAD keeps and its AUDIT then reports, is written 1. `entmod` no
longer gives a plain INSERT a column count, which made a file AutoCAD does not open.

**FIXED.** A polyline of model space in a tilted plane, with an arc, had no END nor MID at its inner vertices and segments.

**FIXED.** A second Remote program asking while a dialog of the first one's work was up left that work going on after the
first one went away. A work Esc stopped closed the undo group a typed form had left open. ETRANSMIT cancelled in its window,
or stopped, made an undo step and forgot the REDO.

**NEW.** The MCP server attached to an app tells the app's progress of `audit` and of a recovery, and a cancelled request
stops them in the app; one cancelled while it waits for another program's work is not done once that work ends.

**FIXED.** A stop of a plot or a picture is heard while the objects of a large drawing are made ready for it, which was
most of the wait, and the MCP server on a drawing file stops `plot_pdf`, `publish_pdf`, `export_svg` and `render_png` when
the request is cancelled: nothing is written.

**FIXED.** In a DXF with no TABLES section, as some programs write one of version 2018 with its entities alone, the
pictures of the blocks and the previews of the pages went on showing the drawing as it was before an edit.

**FIXED.** A MINSERT of very many columns and rows hung the app: 32,767 by 32,767 are a billion cells. It is drawn up to
2,000,000 pieces (1,000 columns by 1,000 rows of a block of two lines), then its far corners alone, so that ZOOM Extents
still reaches them.
**FIXED.** Grips of arc length dimensions whose ends stand at different distances from the centre left the arc point off
AutoCAD's, and read the length on the first end where the arc runs from the second (36.13 x 293.67 degrees read as 4.76 x
293.67). Under DIMJUST 3 and 4 an arc length's words now stand over an extension line, as an angle's.

**CHANGED.** As AutoCAD 2021, a drag of a radius's or a diameter's chord point grip brings words put by hand a tenth of
their way nearer the centre (STRETCH of a chord point too; level words outside the circle keep their distance), and the
words are recorded where they are drawn; a jogged radius keeps its jog along the radius under the chord point and words
grips, and its words' grip dragged outside the circle changes nothing. A dimension's grip clicked and let go without
moving changes nothing.

**FIXED.** Two grips of a radius or a diameter hot moved its points one after the other; they move it whole, as AutoCAD
2021. Words of a jogged radius put under DIMTMOVE 2 broke its line however far off they stood; they break it where their
box and the gap reach it.

**CHANGED.** DIMROTATED is a command of its own that asks the angle of the dimension line first, as AutoCAD 2021, where it
was another name of DIMLINEAR.

**CHANGED.** What the cursor is on is drawn as AutoCAD 2021 draws it: its own width, its colour lifted a quarter towards
white, and a glow about 3 pixels wide round it, grey on a dark background and dark on a light one, for lines, words,
hatches, blocks and thick lineweights alike. SELECTIONEFFECT 0 keeps the earlier look, 2 pixels wide halfway to the
selection colour.

**FIXED.** The first pick or preview of HATCH and BOUNDARY among 2,000 splines that all cross took 11 to 16 s; it takes
about 0.2 s. Among 20,000 short crossing lines it took 1.4 s and takes 0.25 s. A point in a narrow neck of open space can
still take 4 to 5 s, and Esc stops it.

**FIXED.** EXPLODE of an MTEXT spreads no line, as AutoCAD 2021: a justified line is one TEXT set as the attachment says
and a distributed line one TEXT in the middle, where each was broken into words or letters. A tracked run,
`{\T1.6;a m}`, is one TEXT `a m`, where it was a TEXT a letter. A line of spaces alone is no TEXT.

**FIXED.** MTEXT paragraph codes after one with an `x` are read in heights of the text, as AutoCAD 2021 reads them: at a
height of 2, `\pl6;` after `\pxl2;` is an indent of 12, where it was 6.
**FIXED.** QUA of a circle or an arc in a turned or mirrored block reference gave the world's quadrants (1.8 off on a radius
of 6); it now takes the block's own axes, and follows the UCS where the reference is not turned, as AutoCAD 2021. A circle,
arc or polyline arc that a tilted or unevenly scaled reference shows as an ellipse has CEN; an ellipse in an unevenly scaled
reference has no QUA; a polyline arc in a tilted reference has QUA.

**FIXED.** In a block reference scaled (2, 1, 1) an arc had no MID and, to `(osnap)`, END only near its ends, and a polyline
with an arc had neither on its straight segments: each arc and segment has its END and MID, as AutoCAD 2021. A circle or an
arc of a reference not uniformly scaled that still stands as one, as in a reference scaled (1, 1, 3), has no QUA, NEA, PER
or TAN.

**CHANGED.** `ssget` with a point, a window, a polygon, a fence or `"L"` takes the whole group of what it finds where
PICKSTYLE is 1 or 3, and the boundary of an associative hatch where it is 2 or 3, before its filter is asked, as AutoCAD
2021 does; `ssnamex` numbers the objects so added 9. A `"+."` mode takes what is picked alone.

**FIXED.** A command whose long work Esc stopped (AUDIT, PURGE, OVERKILL, HATCH and the rest) left an empty undo step and
forgot what REDO would have brought back.

**FIXED.** PDFIMPORT stopped in the app's window while it read the page made an empty undo step and forgot the REDO.

**NEW.** A Remote program that goes away stops the long work the app does for it, and `Audit()` shows its progress in the
app. MCP on a drawing file tells the progress of a recovery and of `audit`, and a cancelled request stops them.

**FIXED.** `entdel` of one of a hatch and its boundary that a command erased drops their associativity; a paper space object given at Select objects by a form (`(ssadd q)`, `!s`) is left out, as
`command` leaves it.

**FIXED.** A layout with no sheet in an imperial drawing, the imperial template's Layout1 among them, read as ISO A3 in
millimetres until it was first shown; it reads as Letter (ANSI A) on its side in inches, which its first visit gives it.
**FIXED.** A template, plot style, font or other support folder on a share that is gone no longer holds the window. The ▾
beside New on the Start tab opens at once, says `Reading the template folder…` and fills in when the folder answers (it
opened after 21 s, and a second click did nothing meanwhile). Select Template, the plot style lists, STYLE, the hatch
patterns, DesignCenter, the tool palettes and the file dialogs wait half a second for a server and leave its folders out
while it is silent (half a second longer than it took the last time, 3 s at most, for one that has answered before); Select
Template and the Plot Styles folder say that it has not answered. The Sheet Set Manager, which read its set again each time
its window came to the front, keeps its tree as it is while the share of the set is silent.

**FIXED.** Turning "Allow other programs to connect" off and on again could fail with `Windows error 5` where a program left
just as the server stopped: its pipe was closed only after the server had stopped looking for it.

**FIXED.** A PNG or SVG preview with plot styles displayed and Plot transparency on, TRANSPARENCYDISPLAY off, makes its
display list once for previews that follow one another: 300,000 lines took about 400 ms a picture and take about 210 from the
second on. The list is let go at the next change of the drawing and at the next picture that is no such preview.
**FIXED.** A grip of a definition point or of the arc of an angle or an arc length leaves the dimension's arc point a
third of the way round its arc (two thirds where the words go outside), as AutoCAD 2021 writes it, and words placed by
hand go back to their place: the angle of (40, 0) and (20, 30) about (0, 0), its first origin dragged to (33, 4), has
its arc point at (20.525, 8.872). Words of a radius or a diameter dragged inside the circle are recorded where they are
drawn. An ordinate dimension's leader runs toward words placed by hand, whichever side of the point they are on. The
centre drawn of a jogged radius dragged puts the jog half way to the rim. Several hot grips leave the arc point as one
does, and the leader end of an ordinate dragged under DIMTMOVE 2 leaves its words.

**FIXED.** DIMJUST 3 and 4 put an angle's words over an extension line, as AutoCAD 2021 does; they stood in the middle
of the arc. Words by a ray (DIMJUST 1 and 2) stand where AutoCAD puts them, on the arc or level, and read as words in
the middle of the arc would.

**CHANGED.** An arc length has no grip at the centre of its arc, as AutoCAD 2021 has none.

**FIXED.** DIMLINEAR and DIMALIGNED of a picked line, arc or polyline segment start at the end nearer the pick, as
AutoCAD 2021 does; a pick at the middle keeps the object's start. They always started at the object's start.

**FIXED.** A dimension with one half of its line suppressed (DIMSD1, DIMSD2), its arrowheads outside and its words put
free under DIMTMOVE 2 keeps the piece of line AutoCAD 2021 draws past the arrowhead left; some short ones still differ.

**FIXED.** Ties of dimensions to 3D polylines are kept through BREAK, BLOCK with EXPLODE, WBLOCK and the Clipboard's
paste, and a vertex of a
3D polyline inside a block at a height is tied, as AutoCAD 2021 keeps them. BREAK ties a point still on a vertex to the
piece that holds it, takes an end that was cut off to the break point, and unties a vertex cut out.

**BREAKING.** BACTION and BACTIONTOOL ask no action location and no option of an action, as AutoCAD 2021: the command ends
at the objects. The prompts `Specify action location or [Multiplier/Offset/Base type/XY]:`, `Enter base point type
[Dependent/Independent]:` and `Enter XY distance to apply to action [X/Y/XY]:` are gone. A script, routine or program that
answers them must stop: an extra Enter starts BACTION again. Set these in Properties of the Block Editor, under Overrides:
Distance multiplier, Angle offset, Distance type, Base type, Base offset X and Base offset Y. A new action stands a tenth
of the block's size off the point of its parameter, and each further one of that point as far again. The MCP tools that define
dynamic blocks take no prompts and are unchanged.

**BREAKING.** BPARAMETER Polar asks `Specify base point or [Name/Label/Chain/Description/Palette/Value set]:` and has no
Base option, and Properties of a Polar parameter has no Base location, as AutoCAD 2021. A Move action of a Polar
parameter offers `<Start>:`, so that Enter ties it to the start point where it took the end point.

**BREAKING.** BPARAMETER asks how many grips after the label location, as AutoCAD 2021: `Enter number of grips [0/1/2]
<2>:` of a Linear and a Polar parameter, `Specify number of grips [0/1/2/4] <1>:` of an XY parameter and `Enter number of
grips [0/1] <1>:` of a Rotation parameter. A script or program that answers BPARAMETER needs one more Enter. An XY
parameter made with Enter has one grip, at its end; it had four, which 4 gives.

**CHANGED.** Properties of a Linear, Polar, XY and Rotation parameter in the Block Editor has no Name row, as AutoCAD 2021
(BPARAMETER's Name option still names it), and the angles of the rows are written in the drawing's angle units: `0` and
`360` where they were `0.0000` and `360.0000`.

**CHANGED.** Properties of an action in the Block Editor has AutoCAD's rows: the group Overrides (it was Action), and under
Misc Action name (it was Name), Action type and Selection set, `1 objects` (it was Number of objects). Base offset X and Y
stand while the action is Dependent too, read only (they were Base X and Base Y, shown when Independent), and a Scale
action of an XY parameter has Scale type.

**NEW.** A broken table whose cells are selected has the column letters and row numbers on every piece, the numbers going
on from piece to piece, as AutoCAD 2021. A click on a letter or a number picks that column or row of the piece.

**CHANGED.** A frame of a long broken table with a cell selected is drawn in half the time, the bands of every piece
included: of 1,000 rows in 10 pieces 21 ms where it took 44 ms with the first piece's bands alone (.NET Framework 4.8).

**NEW.** The grips of a linear parameter measured from its midpoint are dragged from both ends at once, as AutoCAD 2021
drags them: 20 on takes 100 to 140. They were refused.
**NEW.** DCRADIUS and DCDIAMETER take an arc segment of a polyline, and DCANGULAR (the angle of its sweep), DCLINEAR and
DCALIGNED (between its ends) do too, as AutoCAD 2021; they refused it. The arc from (100, 0) to (140, 30) of bulge 0.5
has rad1 = 31.25 about (108.75, 30): 40 grows it about that centre to (97.55, -8.4)-(148.75, 30), an angle of 90 in
place of 106.26 turns its end to (138.75, 21.25), and a level distance of 60 in place of 40 makes it a half circle to
(160, 30). DCCONVERT takes a radius or diameter dimension of an arc segment, as made in AutoCAD.

**FIXED.** An object GCFIX holds whole is where it was after an edit that takes it off what is fixed, as AutoCAD 2021:
MOVE of a fixed line from (0, 0) to (60, 10) by (5, -6) leaves it, where it slid along itself to (3.89, 0.65); MOVE by
(12, 2), along the line, moves it. What is fixed is the line or the circle, so its ends still go along it after what is
joined to them: with a second line from (60, 10) to (90, 55) moved by (12, 2) the fixed line's end goes to (72, 12),
while by (5, -6), off the line, the joint stays at (60, 10). Of 200 random networks MOVE of all differs from AutoCAD in 49
(63 before) and MOVE of one in 67 (77).

**FIXED.** A constraint on a segment of a polyline stays with its vertices when PEDIT puts a vertex in before it,
and when the polyline is reversed, as AutoCAD 2021: with a vertex put in on the segment before, the constraint was applied
to the wrong segment, and reversing took it off.

**FIXED.** DCANGULAR of an arc, the angle of its sweep, is written with a line from the centre to each end, as AutoCAD 2021
writes it: it was written with one, and AutoCAD dropped the constraint as it read the drawing (from DWG with an AUDIT
error).

**CHANGED.** STRETCH and the grips keep the circle of a constrained arc segment neither end of which was moved: of 100
drawings with a polyline, two lines and a circle, the geometry after STRETCH equals AutoCAD 2021's in 80 (73 before), and
of 60 with tangent arcs in 42 (3 before). Rounded rectangles that are tangent all round still differ.

**CHANGED.** A constrained network is solved much faster: MOVE of one line of a chain of 500 joined lines takes 0.2 s
(7 s or more before), and a step of a grip drag over 500 constraints 55 ms (1 s or more before).

**NEW.** Geometric constraints on an arc segment of a polyline, as AutoCAD 2021: GCTANGENT, GCCONCENTRIC, GCEQUAL,
GCFIX and GCCOINCIDENT take the arc, its ends and its centre, the drawing is written with them and read back, and ERASE,
MOVE, STRETCH and the grips keep or take them. With the arc from (100, 0) to (140, 30) at a bulge of 0.5, GCTANGENT of a
circle of 20 about (0, 0) and then the arc moves the arc to (40.65, -16.37)-(80.65, 13.63). A drawing of AutoCAD's with
such a constraint was kept unsolved. The middle of an arc segment is not taken yet.

**FIXED.** MOVE of constrained objects takes what is joined to them along, as AutoCAD 2021 does: of two lines joined end
to start, moving the first moves the whole of the second, where it dragged the shared end alone. Of 100 drawings with a
polyline, two lines and a circle, the geometry after MOVE equals AutoCAD's in all 100 (it did in 50). Nothing is taken
along through a point GCFIX holds or an object it fixes.

**FIXED.** An edit of a constrained object no longer moves what is on a locked layer: the edited object gives way to it, as
AutoCAD 2021 has it. Of two lines joined at (60, 10), the second locked, MOVE of the first by (5, -6) moves its start alone;
it moved the locked line's start too.

**FIXED.** A drawing of AutoCAD's with GCCOINCIDENT of a point on an object, the object picked first, is read: its
constraints were left unsolved and the GC commands refused.

**FIXED.** PEDIT that straightens a constrained arc segment takes the polyline's constraints away, as AutoCAD 2021 does.

**FIXED.** STRETCH and the grips keep the lengths of constrained lines, as AutoCAD 2021 does: a level line from (20, 30)
to (90, 30) with its right end stretched by (4, 7) ends at (19.67, 37)-(94, 37); it ended at (20, 37). Of the same 100
drawings, 73 equal AutoCAD's after STRETCH (47 did).

**FIXED.** GCFIX holds an ellipse; GCCONCENTRIC moves an ellipse bodily, where it moved its centre and left the end of
its axis behind; three circles made tangent in a ring close as AutoCAD 2021 closes them.
**CHANGED.** A typed AutoLISP form, or a routine, whose `(command ...)` changed nothing (REGEN, DIST, ID, an ERASE of
nothing, a command cancelled) leaves its undo group open until the next command, as AutoCAD 2021 does: `UNDO 2` and more
and UNDO Back stop there with "Start of Group encountered.", U writes "(Lisp Expression)" and then "GROUP" and takes
nothing visible with either, and UNDOCTL reads 13. After LINE, LINE and `(command "_.REGEN")`, `UNDO 3` took both lines.

**CHANGED.** BCLOSE with Discard takes back the block's definition alone, as AutoCAD 2021 does: layers, styles and
variables made or changed in the Block Editor stay, as one step that U takes back. It took back the whole drawing.
What the block as opened needs and was purged in the editor comes back with it, and what was renamed there keeps its new
name. BSAVEAS keeps the rest the same way.

**NEW.** `vla-get-StyleName` and `vla-put-StyleName` of a dimension, a leader, a tolerance, a multileader and a table. A
dimension is drawn in the style with its overrides gone, even given the style it has; a leader and a tolerance keep their
overrides, and a multileader the values it has of its own while it takes the rest from the new style.

**CHANGED.** `setpropertyvalue` of a dimension's `DimensionStyle` drops its overrides, as AutoCAD 2021 does.

**FIXED.** MIRROR's preview keeps words readable with MIRRTEXT 0, as the result does; it showed them mirrored. A
selection too large to draw so under the cursor (above 200 texts, or 20 dimensions) is previewed mirrored as before.
**NEW.** A LEADER can be annotative: Properties, CHPROP, CHANGE and `setpropertyvalue` make and unmake it, and LEADER and
QLEADER of an annotative dimension style draw one. It is drawn, plotted, exploded and dragged by grips at the scale shown.

**NEW.** STRETCH moves the vertices of a LEADER in the crossing window; it moved a leader only where the whole of it was
inside. An annotative leader is stretched at the scale shown alone.

**NEW.** A dimension style given to a LEADER in Properties or by -DIMSTYLE Apply makes it annotative or not as the style is,
and MATCHPROP passes Annotative from one leader to another, as AutoCAD 2021 does.

**FIXED.** An annotative leader of a drawing AutoCAD made was drawn with an arrow of DIMASZ alone, 2.5 where 125 belongs at
1:50.

**CHANGED.** OFFSET Multiple offsets the object picked, at one distance more for each pick on that side, as AutoCAD 2021
does, not the copy made last: after a pick outside a circle, a pick inside gives the circle inside it, not the circle again. A
pick that makes nothing ends the object, and with Erase on the object is erased when the next one is asked for.

**FIXED.** A layer, linetype, text style or dimension style with a | of the drawing's own is kept in a DWG and by WBLOCK,
purged by PURGE, taken by SETVAR CELTYPE, and left alone by an xref of the same name; it was renamed `x$0$z`.

**FIXED.** A layer or linetype of an attached reference that a DXF of another program holds without the flag of a reference
is the reference's again, and goes with it when it is detached. In a DWG it stays the drawing's own, as in AutoCAD 2021.

**FIXED.** MASSPROP closes a gap between the curves of a region by its chord, and the quick area of MEASUREGEOM of a room ten
kilometres from the origin is that of the room at the origin, as is what `vlax-curve-getArea` says of a spline there.

**NEW.** A scale action follows a polar parameter (BACTION and dynamic blocks made by a program).

**FIXED.** RESETBLOCK puts back a block reference scaled unlike along its axes. No grip is offered of a polar parameter measured
from its middle, which could not be dragged.

**NEW.** AUDIT and RECOVER show how far they are, a percent and a bar on the panel of the long work, and Esc stops them
inside the reading: a stopped AUDIT leaves drawing, undo and redo as they were, a stopped RECOVER, OPEN of a damaged
file among them, opens nothing.

**NEW.** BREAK, BREAKATPOINT, TRIM, EXTRIM, REVERSE and JOIN take a HELIX, as AutoCAD 2021: cut, its pieces are
helixes; reversed, it starts where it ended; joined, it and what meets it are a spline.

**FIXED.** A helix or a spline of points at several heights in a block tilted out of the plan, mirrored or scaled
unevenly was drawn, snapped and gripped beside where it stands (in the measured case 14 off for a helix 40 high), and END
of a helix in a plain block gave a wrong height (16.19 for 40).

**FIXED.** A snap in a block whose objects lie at several heights could take another object's height (END of a line at 5
with an ellipse, a solid or a leader at 20 over it gave 20), or in a tilted block miss the plane of a polyline by the
height of its first vertex.

**FIXED.** BREAK and BREAKATPOINT cut a sloping line, 3D polyline or spline where the typed point is seen from above, as
AutoCAD 2021: the line from (0, 0, 0) to (100, 0, 100) broken at `80,0` was cut at (40, 0, 40).

**BREAKING.** A routine's `(command "_.JOIN" ...)` takes its first object as the source, as AutoCAD 2021: a line source
takes lines only, and `(command "_.JOIN" set "")` joins nothing. Typed, JOIN still joins what is picked at once.

**FIXED.** The words of a dimension with a letter its font lacks (U+4E2D in Arial) stood 1.875 above the line in the
app; AutoCAD 2021 and now the app set them 2.2661 up.
**CHANGED.** U, UNDO, REDO and MREDO let go of the objects selected before them, as AutoCAD 2021 does: after `SELECT L`
and U, ERASE asks "Select objects:"; it took the object SELECT had taken.

**FIXED.** `entdel` brings back an object a command such as ERASE took, under its own handle, and OOPS then brings the
others of that erase; it gave nil. An erased object of a locked layer is left (nil), one `entdel` itself erased too, which
came back. `MREDO` `Last` after a U of typed changes alone says nothing the first time, as AutoCAD does; it said "The last
UNDO operation has been already redone.".

**FIXED.** A handle is not given twice in a session, as AutoCAD 2021 gives none: after U the next object was given the
handle of the object taken back, so that an entity name, a handle or a selection kept by a routine or a program pointed at
another object. `(entget old)` and `(handent)` now give nil. `$HANDSEED` stays above every handle given: a LINE undone,
the drawing saved and opened again, the next LINE has a handle of its own. REDO brings an object back under its own.

**FIXED.** A layout a program makes with no paper named in an imperial drawing (`CadLayouts.Add` with null, MCP
`create_layout` and `layout_wizard`, the Remote library, Python `layouts.add`) is ANSI A in inches, as LAYOUT New makes
it; it was ISO A3 in millimetres. A paper named is taken as it is.

**FIXED.** A line a program types (Remote, MCP, the command line) whose long work Esc stops drops the words after it;
they went on to the Command prompt.

**FIXED.** A picture with plot styles displayed (`PlotPreview`) is transparent only where the page setup plots
transparency, lines, fills, gradients and images alike; lines were opaque while gradients and images kept the screen's
transparency.

**FIXED.** A word typed on the Start tab with drawings open says "The Start tab takes no commands: click a drawing's tab,
or type NEW or OPEN.", not "No drawing is open". The Start tab's template list is read off the window's thread.
**FIXED.** Dimensions as AutoCAD 2021 draws them: the grip of an angle's or an arc length's words puts the arc through
the point and the words above it (DIMTMOVE 0); an arc length with one end off the circle draws that extension line from
the end; jogged words under DIMTMOVE 2 stand at their point, and DIMTEDIT keeps the point given past the rim; radius
and diameter words put just past the circle under DIMTMOVE 1 go out clear of the arrowhead; a dimension of a picked
object stands at the object's heights; TRIM and EXTEND of a dimension no longer take edges inside blocks.

**FIXED.** An origin of a linear or aligned dimension dragged by its grip keeps the line through the point it had (or,
under DIMTMOVE 0, through words put by hand), and an end of the line dragged takes hand-placed words the whole way
under DIMTMOVE 0 and leaves them under 1 and 2, as AutoCAD 2021. DIMLINEAR and DIMALIGNED of a picked circle at a
height keep its height at their origins.

**NEW.** Associative dimensions on the vertices and segments of 3D polylines; PEDIT Insert and Straighten leave each
tie on its vertex.

**FIXED.** A constraint on a side of a polyline that AutoCAD 2021 wrote, which names the side by the identifiers of its
two vertices alone, is read and kept; an edit used to drop every constraint of such a drawing.

**FIXED.** Constraints on the straight segments of polylines with arcs are solved and kept through ERASE, STRETCH and
grips, which used to drop them; those segments can be constrained.

**FIXED.** LAYUNISO shows the layout its LAYISO was given in. `CadBoundaryFinder.FromObjects` joins open objects by
their plan, at any heights, as a pattern hatch does.
**NEW.** Regions edged by splines. REGION takes closed and open splines, BOUNDARY and `HPBOUNDRETAIN` make regions of
spline loops, and UNION, SUBTRACT, INTERSECT, MASSPROP, AREA, LIST, HATCH, EXPLODE, viewport clipping, WBLOCK and
REFEDIT take such a region. MASSPROP integrates a spline knot span by knot span and gives the box of its control
points, as AutoCAD 2021 does. A spline that crosses itself or has a cusp is refused by REGION.

**FIXED.** BOUNDARY and HATCH at a picked point take an area that other objects cut out of a spline, or that a spline
makes by crossing itself, by the pieces of the curve itself, as AutoCAD 2021 does: the crossings are those of the curve
and not of the 64 points it is drawn through. Of 704 picks among splines, lines, arcs and circles BOUNDARY refused 198;
it now refuses 6, four of them refused by AutoCAD too. A hatch there has spline edges and was off by up to some parts in
100 on the chords.

**FIXED.** A point picked near the edge of a spline of many spans was taken by 64 points of it: in a wheel of 100 teeth
a point inside a tooth found nothing and one between two teeth found the wheel. A spline of more than 16 spans is now
followed with four chords a span; HATCH at a point in a wheel of 1,000 teeth takes about 0.08 s where it took 0.02 s, and
BOUNDARY there takes 2 s where it took 3.6 s. A circle
inside such a tooth selected with the wheel (Select objects) is an island and not a second outer loop, and so is a small
circle just inside the rim of an ellipse.

**FIXED.** A small loop of a spline that crosses itself, 0.2 high on a span 40 long, is found; an area beside two
splines that lie on each other in part is kept as a region; and a loop that closes beside one of the curve's sample
points no longer leaves a region that could not be read back.

**NEW.** A region's `Area`, `Perimeter` and `Centroid` in LISP (`vla-get-Area`, `vlax-property-available-p`,
`dumpallproperties`) and its `Centroid` field, the centroid two numbers in the UCS as AutoCAD 2021 gives it.

**CHANGED.** MASSPROP of regions with many arcs is faster: twenty runs on the union of 100 discs (360 arcs) take 0.36 s where they took 1.5 s on .NET Framework 4.8, and 0.24 s where they took 0.6 s on .NET 10.

**FIXED.** A viewport clipped by a region with a spline edge, as one AutoCAD made, showed the chord of the spline.

**NEW.** A table broken into pieces is handled as one table. Selected, it has its grips on the first piece and a grip
at the top left of each later one (with Manual heights one at its bottom too). The breaking grip sets the break
height, at most the table's own: dragged from 27 under the top to 40, the pieces hold 40. As in AutoCAD 2021 it breaks
a whole table too, breaking enabled by the drag, and dragged back to the full height makes it whole again; dragged above
the top it leaves the height as it was. A later piece's grip moves the whole table, or with Manual positions that piece,
those after it staying where they stand. Cells selected across two pieces are outlined in each. Properties has AutoCAD 2021's group Table Breaks
(Enabled, Break direction, Repeat top labels, Repeat bottom labels, Manual positions, Manual heights, Table break height,
Spacing), read only before R2007; `setpropertyvalue`, `getpropertyvalue` and ActiveX (`BreaksEnabled`,
`TableBreakHeight`, `SetBreakHeight` and the others) read and set them.

**FIXED.** An MTEXT laid out while another thread set the canvas's measure of letters (the first `CadRender` picture
of another drawing) kept the old widths until it was edited; the next `Regen` now lays it out by the new measure.

**FIXED.** The grips and cell drags of a broken table stood where the whole table would have: its height grip between
two pieces, a later piece's row dragged by the wrong amount.

**NEW.** The sizes of a 3DSOLID that is still a box, wedge, cylinder, cone, sphere, torus or pyramid are in Properties
(Solid type, Position X, Y and Z, Length, Width, Radius, Base radius, Top radius, Height, Torus radius, Tube radius,
Sides, Show History, Record History), and in `getpropertyvalue`, `setpropertyvalue` and `dumpallproperties` by AutoCAD
2021's names. A size set makes the body again where it stands, one undo step: a box 10 long set to 16 keeps its middle.
A length of -5 is refused with "Value must be positive and nonzero."

**NEW.** Block parameters have more of their options: the base angle of a rotation parameter (BPARAMETER's `Base angle`),
and as rows of Properties in the Block Editor the base type of a scale or rotate action (Dependent or Independent) and
the distance an XY parameter's move follows (X, Y or XY). A value cannot yet be set on the INSERT of a polar parameter
measured from its middle.

**FIXED.** What AutoLISP writes that AutoCAD 2021 takes is taken: `entmod` and `entmake` to a layer named with a `|`
(`x|y` is made, and saved as `x_y`; `entmod` did nothing and said nothing); `entmake` of a TEXT, MTEXT or ATTDEF of height 0 or below takes
TEXTSIZE; `setpropertyvalue` takes a layer's `Color` -1 to -255 (the layer is off), a `LineWeight` of nil, T or a point,
a table's `Rotation` (the table stays), `ScaleFactors` of 1e300 on a reference with attributes, and writes to an erased
object, which `entdel` brings back changed and U takes back.

**FIXED.** `entget` of a spline in one plane gives its normal (group 210) where the record holds none.

**FIXED.** `entnext` walks an object `entdel` brought back where it stood, before those made while it was erased; it was
last. `entlast` gives the last of that walk.

**CHANGED.** Undo of typed forms is AutoCAD 2021's: what a form changes before the drawing has a step is taken back by U
and UNDO with "Everything has been undone" and REDO does not follow that U (MREDO, the Redo button and Ctrl+Y put it
back); `setvar` in AutoLISP, of any variable, leaves nothing to redo.

**FIXED.** An MTEXT of width 0 takes no indents (`\pxi3,l3;` set each line 3 heights to the right), and a right justified
or centred line that the indents start past the right edge ends where it starts: 20 wide and 2 high, `\pxi6,l3,r3,qr;`
ends its word at 18, not at 14.

**NEW.** STLOUT writes MESH objects whose faces close them, not smoothed: a cube of side 10 gives 12 triangles. A
smoothed one is named and left out; an open one is filtered out.

**FIXED.** OFFSET offsets a spline lying in a tilted plane, in that plane; one seen edge-on is refused with "Cannot offset
that object at current view direction.".

**FIXED.** `-LAYOUT New` and `Layouts.Add` in an imperial drawing (MEASUREMENT 0) give a Letter sheet in inches, not ISO
A3 in millimetres.

**FIXED.** A DXF with no HEADER section reads CELTYPE ByLayer, as AutoCAD 2021 does, and is saved so; it read Continuous.

**FIXED.** XREF Reload says what the file lost, as Attach does; RECOVER counts a section of a DWG it passed over.

**FIXED.** LAYOUTWIZARD with more than 100 rows or columns says "Rows and Columns are 100 at most.".

**FIXED.** The start-up window draws the app's mark as the icon and ABOUT do; its O was smaller.
**CHANGED.** Select objects of HATCH, -HATCH, HATCHSETBOUNDARY and Add or Remove boundaries takes objects as AutoCAD 2021
does: a tilted circle, ellipse, arc, polyline or spline in its plan (a circle of radius 30 tilted 30 degrees hatches the
ellipse 30 by 25.98), a climbing 3D polyline, and lines that meet in space without lying flat. Lines apart in height where
they meet close no area of a solid or gradient fill any more, unless they were selected head to tail all round: four level
lines at heights 0, 5, 9 and 2 round a square take a SOLID selected in that order and not the other way round, and a pattern
in any order. A loop of 3D polylines alone closes across no step, whatever the fill.

**FIXED.** `SCREENSIZE` in MSPACE is the viewport's pixels, not the screen's: 449 by 359 through a viewport 250 by 200 shown
at 1.798 pixels to the unit, as AutoCAD 2021 answers to within two pixels.

**CHANGED.** FILLET and CHAMFER of two segments of one polyline, as AutoCAD 2021: two sides of a closed polyline with one side
between them are joined and that side goes; with more between, `Lines belonging to polylines must be consecutive or separated
by one segment` (`Lines diverge` of an open one, which lost every side between); parallel sides are `Lines are parallel`; one
object picked twice is `Cannot fillet an entity with itself.`. The first and last segments of an open polyline whose lines
meet beyond its two ends close it at that corner, the segments between kept; they were dropped.

**CHANGED.** `setvar` (AutoLISP, ActiveX, Remote, plugins) takes what AutoCAD 2021's takes where SETVAR typed refuses it:
`(setvar "GRIDMODE" 2)` turns the grid on, `SNAPMODE` takes 3 and -1 and saves the snap on, `DRAGMODE` 5 is taken and changes
nothing, `OLEFRAME` -1 is 255, `MATCHMODE` below 32768 is refused.

**FIXED.** A dimension stands at the elevation it is drawn at (the UCS origin's height and `ELEVATION`), the origins of its
extension lines at the heights of the points given; dimensions were made at height 0. A table stands along the X axis of
a UCS turned in plan.

**FIXED.** LAYISO keeps the layers as they stood in the drawing, in the layer state `_LAYISO_STATE` as AutoCAD 2021 keeps them,
so that LAYUNISO restores them after a save and an open, and AutoCAD's LAYUNISO restores them too.
A drawing with nowhere to keep it (R12, or a DXF without an OBJECTS section) keeps it in memory while it is open.

**FIXED.** TRIM and EXTEND cut at an MTEXT in columns by the columns' frame, the column height high: two columns 45 wide and 80
high with two lines in them cut at 81.667 below the top, not at the last line.

**FIXED.** GCTANGENT takes an ellipse, and moves the second object picked as it is where it is a line, an ellipse or meets
one: a line slides along its normal and was turned. GCEQUAL keeps the start of a polyline segment picked second.

**FIXED.** A window carried to a monitor of another scale zooms the views kept of the other drawings and layouts too.

**FIXED.** An edit of a drawing in which AutoCAD constrained a polyline with arcs no longer drops every constraint of the
space: they stay as they were read while the polyline is only moved, turned or scaled, or other objects are edited.
**NEW.** A panel over the canvas for long work that can be stopped, once it has run a second: what runs, the percent, a
bar, the count ("12 400 of 31 000 objects") and "Press Esc to cancel". OVERKILL, PURGE, HATCH (finding the boundary),
REGEN, DATAEXTRACTION, BOUNDARY, SUPERHATCH, STLOUT, -ETRANSMIT, PDFIMPORT, the PUBLISH runs on the window's thread and
the opening of a drawing use it; Esc leaves the drawing as it was, ends a routine that called the command with
`Function cancelled` and ends a script. While a work runs the app cannot be closed, and other programs wait for it. AUDIT and RECOVER show it too and stop at the end of the part being read. `CadProgress.Start(label, unit,
canCancel)`, `CadProgressMeter.Unit`, `CanCancel`, `Cancel()`, `ThrowIfCancelled()` and `Token` for plugins.

**NEW.** Composing with an input method in the MTEXT editor and in a table cell: the letters stand underlined at the
caret, the candidate list is asked below them, Esc drops them, Enter, Tab and a click elsewhere keep them. No input
method composes over the canvas, so commands are typed as letters.

**CHANGED.** The Start tab: New with a list of the templates, Open, Open a Sheet Set, and the recent drawings as a list or
as large pictures, searched by name and folder and sorted by date opened, name or size, pinned ones first. A drawing of
5 MB at most that keeps no preview is drawn for its picture.

**NEW.** File tabs over the canvas, as AutoCAD 2021's: Start and a tab for each open drawing, with its menu, `*` for
changes not saved, dragging, » for the tabs that do not fit, pictures of Model and the layouts on hover, Ctrl+Tab and
Ctrl+F6, and `FILETABPREVIEW`, `FILETABTHUMBHOVER` (0, read only) and `STARTMODE`.

**BREAKING.** `FILETAB`, `FILETABCLOSE` and `FILETABSTATE` drive the file tabs, not the Drawings list, which keeps its
button on View. A script that showed or hid the list with them now uses `QVDRAWING` and `QVDRAWINGCLOSE`.

**NEW.** `TRANSPARENCYDISPLAY` (1 by default): the canvas draws the transparency of objects, layers and viewports; also
a status bar toggle (TPY, from the ≡ menu) and a box in Options.

**NEW.** The row under the cursor in the Selection list of selection cycling highlights its object.
**NEW.** A HELIX of a DXF or DWG file is drawn, selected, snapped (END, MID, CEN at its base, NEA, PER), plotted and shown
in Properties, where its turns, radii, height, turn height, twist and constraint are set, and `getpropertyvalue` reads
them; a height below nought turns its axis round. AREA takes a flat one (4084.07 from radius 30 to 10 in 3 turns). Its two
grips and STRETCH take it by its ends: radii 30 and 10 stretched whole by (5, 7) become 35.69 and 19.10.
EXPLODE makes its SPLINE, OFFSET takes a flat one, BLEND joins it, and TRIM and EXTEND cut and reach by it. BREAK, TRIM,
EXTEND, LENGTHEN, FILLET, CHAMFER and REVERSE of a helix itself say that they cannot and leave it (AutoCAD 2021 breaks,
trims a flat one and reverses).

**CHANGED.** A `.ttf`, `.ttc` or `.otf` file that Windows has not installed is drawn in the drawing font and listed with
the missing fonts, as AutoCAD 2021 draws it, where there is a replacement font: it was drawn from the file beside the
drawing. The Text Style dialog marks such a file `(not installed)` (not where there is no replacement font, FONTALT `.`,
and the file is drawn), shows a family that a font file beside the drawing holds as that TrueType family (it was
`GH Folder Eight.shx (not found)`), and draws its preview, as PURGE's, in the fonts beside the drawing.

**CHANGED.** Several objects exploded or trimmed at once take their places in the draw order by a move each, not by one
writing of the whole order: EXPLODE of 100 polylines among 100,000 lines takes 360 ms for 417 (.NET Framework 4.8).

**FIXED.** A value the drawing cannot hold, set in a routine (`setpropertyvalue`, `vla-put-...`, `entmod`, `setvar`: a
line break in a text style's file name, a linetype's comments or `DIMPOST`), takes back that call alone; it took back
everything the routine had done and refused what it did next.

**NEW.** `setpropertyvalue` sets and `getpropertyvalue` reads: a text style's `BigFontFileName`, `IsShapeFile`,
`IsVertical` and `Annotative`; a layer's `LineWeight` -1 and -2; a linetype's `IsScaledToFit`; a multileader's
`ExtendLeaderToText` and its words' height, width, line spacing and background; a 3DFACE's edges; a table's position,
direction, style, width and height. The properties of an erased object are read, as in AutoCAD 2021.

**FIXED.** `dumpallproperties` of a table failed with an internal error.

**FIXED.** MTEXT lines of a paragraph with a right indent and a first-line indent start where AutoCAD 2021 starts them.
No line starts left of the MTEXT's box, and a right indent below 0 is taken as 0.

**FIXED.** `entnext` of an object erased before U and REDO gave an object no longer there, and `numberp: nil` after it.

**CHANGED.** `"Columns" i "Width"` and `"Rows" i "Height"` of `setpropertyvalue` set that column or row and every one
after it, and `getpropertyvalue` reads the last, as AutoCAD 2021 does.

**FIXED.** OBJECTSCALE places the words of a justified TEXT at a new scale by their new height, as AutoCAD 2021 does;
they started where those of the first scale did.

**CHANGED.** A SPLINE read from a DXF, or made or changed by `entmake` and `entmod`, is read as AutoCAD 2021 reads it: the
periodic flag is dropped from one of clamped knots (it stays a closed spline) and the planar flag is what its points say.
A periodic spline made in OpenCAD2D and saved as DXF opens closed and not periodic; a DWG keeps it.

**FIXED.** EATTEDIT's Select block took back values typed and not applied without asking; it asks whether to save them.

**FIXED.** No start-up window flashes where a file opened from Explorer goes to the OpenCAD2D already running, and the
window names each plugin as it loads.
**NEW.** ABOUT, and **About OpenCAD2D** in the Help menu: the versions, the licence and the third-party notices, with Copy.

**FIXED.** `THIRD-PARTY-NOTICES.md` names everything the setup and the packages carry: SkiaSharp with Skia and HarfBuzz,
Roslyn, the .NET runtime and libraries, the code of Clipper2 and ACadSharp inside GeometryHelper and the scripts of the help
pages; the `OpenCAD2D.Core` package and the Python wheel carry the file.

**NEW.** Publish has **Copy Selected Sheets**, and its list takes several sheets for Remove, Move Up and Move Down.

**NEW.** The Blocks palette has **Favorites**: a star on a block and on a folder, a tab of them in every drawing, and Insert,
Redefine and Remove from Favorites on each.

**NEW.** LAYOUTWIZARD, the Create Layout wizard: plotter, sheet, a title block as a block or an Xref, one viewport, the four
engineering views or an array, and their place; two title blocks of OpenCAD2D's own, A3 and A1.

**FIXED.** STRETCH moves the vertices inside its window of 3D polylines, 3D faces and 3D meshes, as AutoCAD 2021 does (a
spline-fitted one by its frame); they stayed where they were. A polygon mesh is drawn by the edges of its cells; only a dot
showed. A 3D mesh has a grip at each point.

**FIXED.** A TEXT, an MTEXT and an attribute a block reference shows cut TRIM and EXTEND by the frame round their words, and
a spline selected among the edges is extended to where it meets itself, as AutoCAD 2021 does. Of 400 random cases with words,
50 differ from AutoCAD now instead of 294, 38 of them in blocks scaled unevenly.

**FIXED.** A polyface mesh whose faces close a solid was not drawn, so nothing could select it.

**FIXED.** ARRAYPATH turns the items on a climbing leg of a 3D polyline as AutoCAD 2021 does, and by 180 degrees where the
path starts straight up; they were turned by the leg's heading in plan, up to 180 degrees off. ARRAYEDIT leaves the items of
eight such arrays made by AutoCAD as they are, within 0.02 degrees.

**FIXED.** GCTANGENT keeps the radius and moves the free circle, arc or line, also where the second object is the fixed one,
which said `Constraints cannot be satisfied.`; GCEQUAL of polyline segments fixed whole slides one free vertex, both as
AutoCAD 2021 does.

**FIXED.** A drawing with constraints saved after a solve could fail AutoCAD's AUDIT in DWG (2 errors), and lose constraints
read from DXF: a number moved by too little to be written was still counted on by the others, leaving two equal lines unlike
by 3.6E-9.

**FIXED.** An attribute of a block reference asked for by its handle (Properties, Remote, MCP) shows its rows and takes a
typed value; it answered `No selection`.

**CHANGED.** LAYUNISO puts every layer back as it was on, frozen and locked before the last LAYISO, as AutoCAD 2021 does; it
turned on or unlocked only what LAYISO had changed, those of every LAYISO since the last LAYUNISO. A layer renamed since gets
its state back too.

**FIXED.** A hatch pick in a room beside 20,000 blocks that each hold a RAY takes 0.39 s instead of 0.86 s.
**CHANGED.** HATCH and BOUNDARY at a picked point take a climbing line as AutoCAD 2021 does, by the view: one that rises no
more than half a pixel (VIEWSIZE over the height of SCREENSIZE over 2), whatever its length, where it was one that climbs
no more than 1.42E-3 of its run. In a view 200 high on a screen 534 high a side of 100 that rises 0.187 now closes its
area and one that rises 0.19 no longer does. Each segment of a 3D polyline is measured on its own. A circle, an arc or a
polyline that leans more than 1E-10 and a flat spline tilted by more than 1E-6 are left out. An associative hatch is looked
for again in the view of the change. Select objects and the finder asked by code with no view are as before.

**CHANGED.** DRAWORDERCTL is acted on. With 2 or 3 (3 as it comes) what BREAK, TRIM, OFFSET, EXPLODE, FILLET and CHAMFER
make takes the place of its original in the draw order, as AutoCAD 2021 does; it was drawn on top. With 0 or 1 HATCH no
longer follows HPDRAWORDER, as in AutoCAD. PEDIT turns a line into a polyline in its place.

**FIXED.** EXTEND's preview over blocks is quick: hovering a line that runs into 200 INSERTs of a block of 30,000 lines
took 11 to 18 seconds at each move of the cursor, and takes under 100 ms once the first has answered.

**NEW.** MTEXT's frame shows the sample letters "abc" at the text's height and the way its lines will follow one another
while the opposite corner is asked.

**FIXED.** The app is aware of each monitor's scale: a window on a second monitor of another scale is drawn sharp, is put
back where it was closed in pixels, and keeps its workspace inside the screen when maximised by the width of its resize
border.

**CHANGED.** A preview is made once for a cursor that stands still, not again at each repaint.

**FIXED.** SCALE draws a dimension again, as AutoCAD 2021 does: one of 60 scaled by a half reads 30 (it kept "60", its
arrowheads and offsets scaled with it). SCALE of dimensions takes longer for it.

**FIXED.** A closed filled arrowhead beside None (or a tick) wants the room of one arrowhead, not two. DIMJOGLINE's jog
stands beside words put by hand where AutoCAD 2021 puts it. STRETCH takes words at their default place under DIMTMOVE 1
and 2. An angle of 150 to 170 degrees at a small radius has its words and arrowheads where AutoCAD 2021 has them, and the
extension line of an angle smaller than DIMEXE runs past its vertex. Words put by hand on an associative linear dimension
go with the line when the object it measures is turned or changes length.

**FIXED.** Arrowheads that take no room (`_NONE`, `_SMALL`, `_ARCHTICK` and the like) no longer count as arrowheads that
do not fit: DIMTEDIT on a line of 4 leaves the words where AutoCAD 2021 does (7.99 past the line, not 10.49), and both short
lines are drawn under words that hang past an end. DIMSOXD keeps words where they are put between the lines and leaves the
line whole under one suppressed half.

**CHANGED.** ROTATE of 2,000 dimensions with level words takes a fifth to a third less time: the old picture is no longer turned
before it is drawn anew.

**FIXED.** DIMJOGLINE's jog keeps clear of the arrowheads and the words, and is not drawn on a line with no room for it; Enter
puts it where AutoCAD 2021 does (24.76 from the first extension line of a line 105.43 long).

**FIXED.** STRETCH takes an arc length by an end of its arc and a jogged radius by its drawn centre, and writes the arc point
of a 2-line angle a third of the way round from the second line, as AutoCAD 2021 does.

**FIXED.** DIMTEDIT of a radius with level words under DIMTMOVE 1 runs the leader to where the landing through the point
given meets the radius, as AutoCAD 2021 does. An empty line above `\X` is written `\A1;`.

**FIXED.** DIMTEDIT on a dimension too short for its arrowheads puts the words as AutoCAD 2021 does: between the lines in
the middle, past a line two arrowheads further out ("5" on a line of 5.25 at 11.70, not 9.20). Words put past a line under
DIMATFIT 0 and 1 turn the arrowheads out, and DIMSD1 and DIMSD2 keep the line AutoCAD keeps.

**FIXED.** DIMSOXD without DIMTIX leaves out the arrowheads that would stand outside, as AutoCAD 2021 does.
**NEW.** EXPLODE breaks 3D solids, as AutoCAD 2021 does: flat faces into REGIONs, curved ones into SURFACEs, with the
solid's layer, colour, linetype and lineweight. Of a block scaled unlike along its axes that holds solids, what else it holds
comes out and the solids stay in an anonymous block `*E`; one that holds solids alone says `Cannot explode that block.`.
XPLODE does the same, and gives what is chosen to that INSERT too.

**NEW.** STLOUT and EXPORT of Lithography write 3D solids to a binary or text STL file, with AutoCAD's prompts, moved to the
positive side as AutoCAD moves them. FACETRES (0.01 to 10, kept in a DWG) says how fine.

**FIXED.** A region edged by a spline is drawn, picked, stretched and snapped to by its edges; it was not shown at all.

**CHANGED.** SPLINEDIT Close and Properties' Closed close a spline of control points as AutoCAD 2021 does, the curve kept and
one span added; the spline was made periodic and its curve changed.

**CHANGED.** A font file in the folder of the drawing is found, as AutoCAD 2021 finds it: an SHX or TrueType file, and a
typeface by its family, drawn and measured from there before the font folders.

**FIXED.** -INSERT and ATTSYNC of a reference with a negative scale mirror its attributes' words, as AutoCAD 2021 does.

**FIXED.** `setpropertyvalue` and `vla-put-Rotation` refuse the Rotation of aligned and fitted words, which AutoCAD has read
only; it was taken and ignored.

**FIXED.** Backwards and upside-down aligned and fitted words of a DXF are fitted on opening, as AutoCAD 2021 fits them.

**FIXED.** `-INSERT *file` leaves no block definition of the file's name.

**FIXED.** INSERT and XATTACH of a DWG say what of it could not be read: `1 object of part.dwg could not be read (damaged 1).`

**FIXED.** Esc answers at once while a drawing of no handles is given them on opening; it could wait 2 seconds on a drawing
of 1,000,000 lines.

**CHANGED.** Undo steps take less memory to make: the chunk that holds the changed records is used up before another is made.
**NEW.** CAD standards: **STANDARDS** associates standards files (`.dws`) with a drawing, kept as AutoCAD keeps them, and
**CHECKSTANDARDS** checks layers, linetypes, text styles, dimension styles and multileader styles against them, one problem at a time, with
AutoCAD's replacements, preview, Fix, Next and ignore marks, and Check Complete; `-STANDARDS` and `-CHECKSTANDARDS`
(report as text or JSON, fix one, fix all recommended, ignore) do it with no window, as do the `cad_standards` MCP tool and
`CadRemoteDocument.DwsStandards`. A status bar icon, a balloon or an alert (`STANDARDSVIOLATION` 0 to 2) tell a violation as
it is made. The Manage tab's Check and Configure are on.

**FIXED.** A preview of a drawing file that cannot be made (External References, DesignCenter, tool palettes) always says
why in the log, with the exception's type and stack; a failure outside the reading itself was logged nowhere.

**NEW.** `setpropertyvalue` sets what AutoCAD 2021 sets and was read only here: `Annotative`, normals, the flags of an
attribute definition, a multileader's contents, scale and text location, a hatch's elevation, an MTEXT's flow direction,
text styles, linetypes and dimension styles.

**CHANGED.** `setpropertyvalue` takes values as AutoCAD 2021 does: a linetype scale of 0, a transparency of -3 or 91 (fully
transparent), the color "300,1,1" (44,1,1), a negative vertex width, an attribute tag with spaces; a dimension's
`TextPosition` takes its dimension line along (DIMTMOVE 0), and `DimLinePoint` is kept on the second extension line.

**FIXED.** A session with no window (Core, MCP, Remote) answers and sets `SNAPMODE`, `GRIDMODE`, `SNAPUNIT`, `GRIDUNIT`,
`SNAPBASE`, `SNAPSTYL`, `SNAPISOPAIR`, `GRIDMAJOR` and `GRIDDISPLAY`, which were nil there.

**FIXED.** A justified TEXT whose font is not found is placed the same way by TEXT, `entmake`, `entmod`,
`setpropertyvalue` and `vla-put-TextString`: by the words as they are drawn, in a tilted plane too. `entmod` put its first point at the held point.

**FIXED.** A text style's `ObliquingAngle` to the left (-0.3, read 5.9832 as in AutoCAD 2021) is taken by
`setpropertyvalue`.

**FIXED.** An annotative TEXT whose font is not found is placed at every scale it has by `setpropertyvalue`,
`vla-put-TextString`, `vla-put-Height` and the Properties palette, as `entmod` places it.

**FIXED.** An edit in a drawing with many entities no longer looks through every space for clipped viewports: 300
annotative texts edited by `entmod` in a drawing of 9,000 entities take about 150 ms, not 1.1 s.
**FIXED.** A constraint asked again on the same objects is answered `The constraint already exists on the selected objects.`,
as AutoCAD 2021 answers it; it was refused as over-constraining, or added twice. Between objects held by fixes GCHORIZONTAL,
GCVERTICAL, GCPARALLEL, GCPERPENDICULAR, GCCOLLINEAR, GCCONCENTRIC, GCTANGENT and GCEQUAL (of lines fixed whole GCEQUAL is
still added) add and say nothing, as AutoCAD does; they were refused.

**FIXED.** GCCOINCIDENT of two points moves a free second line, arc or polyline segment bodily to the first point, as AutoCAD
2021 does; it moved the picked point alone and stretched the object. Of 1,400 random sets of constraints, 216 more now end
as in AutoCAD and 5 that agreed no longer do.

**FIXED.** A new value of an angle constraint whose second line has lines or arcs tied to it end to end turns them all about
one point, rigidly, as AutoCAD 2021 does; only the second line turned and the tied ends were stretched.

**FIXED.** ARRAYPATH along a 3D polyline makes an associative array, as AutoCAD 2021 does; it made separate items. Align
items is the default of the next ARRAYPATH of the session.

**FIXED.** LAYERP takes back VPLAYER's freezes and thaws only in the viewport that was current when they were made, and the
overrides written from inside a viewport only in that one, as AutoCAD 2021 does; it took them back in any viewport.

**FIXED.** What a file brought by `vl-load-all` into another drawing prints, and what the reactors it raises there print, is
shown in that drawing; it was thrown away.

**FIXED.** A DIESEL field that showed words and now names a variable AutoCAD 2021 has not, a mistyped one, shows
`$(GETVAR,??)` as AutoCAD does; it kept the words.

**CHANGED.** A script or a routine that sets variables the app keeps one after another writes the settings file once, at its
end (at the latest five seconds after the first change), as the sets of a program do; it wrote it once each. A SETVAR typed
by hand is kept at once, as before.
**CHANGED.** OpenCAD2D is built on a GeometryHelper that brings the pictures of annotation scales along with a dimension
(INSERT, PASTE, XREF Bind and XBIND, WBLOCK, NCOPY, DesignCenter; in a block of an inserted file too), sets a dynamic
block by changing what is drawn wherever AutoCAD does, and explodes mirrored and unevenly scaled blocks as AutoCAD 2021.
A font written "Tahoma" or "arial" with no extension is measured in that family, and one of a family Windows has not is
drawn from the file of the font folders that holds it, as AutoCAD 2021 draws it; "gdt", as "txt" or "romans", is
AutoCAD's own SHX font. An INSERT of a `*U` block that keeps nothing of its own is no dynamic block, as in AutoCAD.

**FIXED.** MATCHPROP onto aligned or fitted words fits them again, as AutoCAD 2021 does: a TEXT 5 high of the width
factor 0.5 matched onto an aligned one 7.729 high gives it that width factor and the height 15.459, not 5.

**FIXED.** Opening a DXF fits its aligned and fitted attribute definitions, by their tag in model and paper space and by
their default value in a block, and the words of every vertical mode, as AutoCAD 2021 does: they kept the height and the
width factor the file gave.

**FIXED.** `(entnext)` of an entity ERASE (or BLOCK, WBLOCK, EXPLODE or JOIN) took out gives the entity after it, or
one made since where it was the last, as AutoCAD 2021 does, not nil.

**FIXED.** MIRROR with MIRRTEXT 0 keeps readable, as AutoCAD 2021 does, the attributes of an INSERT scaled -1 by 1
(their normal points down), attributes of several lines, and aligned words with a vertical mode, backwards words and
upside down ones. MIRROR3D across an upright plane keeps words readable as MIRROR does.

**FIXED.** NCOPY out of a mirrored reference in a tilted plane copies the words as they stand.

**FIXED.** FLATTEN leaves a level TEXT or attribute whose normal points down as it is: aligned ones came out reversed.

**FIXED.** TEXTEDIT onto aligned or fitted words fits them to their two points again, as AutoCAD 2021 does.

**NEW.** A damaged DWG is recovered: RECOVER reads what is there, OPEN asks whether to recover it, and Remote, MCP and
Python take `recover` (false by default; `app.Open(path, true)`, `open_drawing(path, recover=True)`). The damaged file is
never written over.

**FIXED.** A dynamic block reshaped without entities of its definition that are not read (a MESH of a DWG) says so: once
for a command, a routine or a typed form on the command line, and in the answers of Remote and MCP.

**FIXED.** The `%%c` of tahoma.ttf is the linked font's in SVG, EPS and WMF too, and a letter a face lacks is taken by
the outlines from the font, and at the size, the canvas draws it: the outlines of `%%c`, a Chinese letter and `A` 100
high in Segoe UI end at 304.74 as the words' box does, not at 294.14.

**FIXED.** A justified TEXT in a tilted plane whose font is not found, as on a machine without AutoCAD's fonts, has its first
point worked out in that plane by entmake, entmod and setpropertyvalue: one of 2.5 high held at (10, 20, 5) under the
normal (0, 0.6, 0.8) had it 45 off the plane.

**FIXED.** `(entnext)` of an entity `entdel` erased gives the entity after it, or one made since where it was the last,
as AutoCAD 2021 does, not nil.

**FIXED.** The Rotation of an aligned or fitted TEXT is read only in Properties and MATCHPROP leaves it, its two points
turning it.

**CHANGED.** A multileader's words turned from above and below or from the sides are placed by GeometryHelper, which also
lines them up on the side of their first leader, as AutoCAD 2021 does.
**NEW.** `getpropertyvalue`, `setpropertyvalue`, `ispropertyreadonly` and `dumpallproperties` in AutoLISP, for the
common kinds of entity, layers and styles, and `(arxload "AcApp.crx")`. Points are in the world, and an annotative
object is read and written at the current annotation scale.

**NEW.** ORTHO, SNAP and ELEV in a session with no window (Core, MCP, Remote): they ask AutoCAD's prompts and write what
the drawing keeps. HPNAME keeps a leading underscore, `_SOLID` or `_ANSI31`.

**FIXED.** `entget` and `entmod` of an annotative TEXT, ATTRIB, ATTDEF, MTEXT, INSERT, multileader or hatch read and
write what the current annotation scale shows, as AutoCAD 2021 does.

**FIXED.** `entget` of an MTEXT made without `71` lists `(71 . 1)`, and of an MTEXT of no words `43` as its height.

**NEW.** ELEV runs inside another command ('ELEV), and ORTHO takes 1 and 0.

**FIXED.** `entmake` and `entmod` place a justified TEXT or ATTDEF written backwards or upside down, and `entmake` a
justified ATTRIB, where AutoCAD 2021 does.

**FIXED.** U of a LINE, ARC or 3DPOLY puts back what Enter at the next LINE or ARC goes on from.

**FIXED.** EXOFFSET of many picks no longer saves the whole drawing at each one: 4,000 picks among 4,000 lines take
under a second where they took 6 to 13 s.
**FIXED.** Dimensions whose words were put by hand, as AutoCAD 2021 handles them: DIMTEDIT, DIMUPT, a grip of the words
and Text position X and Y of Properties push words put on or just past an extension line out clear of it (DIMTMOVE 0;
"40.00" 2.5 high stands at least 7.5 past); DIMTEDIT Angle moves words on a level line out again where turned they need
more room; DIMTEDIT of a jogged radius turns it to the point; the last segment of its jog is drawn; a radius or diameter
whose words are put past the rim under DIMATFIT 2 keeps its line from the centre.

**FIXED.** STRETCH of dimensions, as AutoCAD 2021: angular, radial, diametric and ordinate ones move the points the
window holds (they moved only whole before); an angle keeps the arc through its point and its words go back to their
place; a radius or diameter stretched off its circle is associative no more; words of a linear or aligned dimension go
with its line or with their own point, and a window about them alone moves the line under DIMTMOVE 0.

**FIXED.** ROTATE draws a dimension anew where the turned picture is not AutoCAD 2021's: words kept level, words put by
hand (pushed off the extension lines) and words left upside down. An ordinate dimension goes on measuring along the axes
it was made on. Words of a line a millionth of a radian past upright read from below. Turning 2,000 dimensions with level
words takes about a second longer for it.

**FIXED.** Annotative dimensions at the current scale: DIMBREAK at a scale that is not the default one, `vla-put-TextPosition`
of a dimension (new), the MCP server's text position, and a dimension inserted from another drawing through Remote, whose
scales now have pictures of their own.
**FIXED.** TRIM and EXTEND as AutoCAD 2021 in a turned UCS and in 3D: PROJMODE 1 projects along the UCS's Z, a tilted
circle, arc or ellipse is met as seen, a 3D polyline that climbs is met in plan inside a block too, and EDGEMODE 1 runs
polyline segments and an elliptical arc on as AutoCAD does.

**CHANGED.** A crossing box of TRIM and EXTEND picks each object where its sides cross it, clockwise from the first corner,
and leaves alone an object wholly inside; a crossing or fence EXTEND runs each end of an object on once. A box from 10 to 40
over a line cut at 30 and 60 takes both spans left of 60. Of an object it cannot cut, a
block or a text, TRIM says so once however often it is crossed.

**FIXED.** A HATCH point on open space among blocks that hold a RAY or an XLINE is answered without tracing them all:
below 20,000 such blocks in rows it took 1.8 s and takes 0.07 s.

**NEW.** Properties shows more rows of AutoCAD 2021's: Arc length symbol of an arc length dimension; Jog angle, Jog
location and Center location override of a jogged radius; Color 1, Color 2, Centered and Gradient name of a gradient,
whose Angle can now be typed; Tolerance alignment of every dimension; Dim and Alt sub-units scale of a linear, aligned,
ordinate or arc length one (read only); ISO pen width of a hatch of a pattern (written for an ISO pattern: 0.50 mm is a
scale of 0.5); and Layer property overrides of a viewport (read only).

**FIXED.** LIST writes an image, a wipeout and a tolerance as AutoCAD 2021 does (an image: Image, Insertion, Scale,
Rotation angle, Brightness, ..., Clip boundary type and the corners), where it wrote the rows of Properties.

**FIXED.** LIST of a leader leaves out the vertex its hook line starts at, as AutoCAD 2021 does: a leader from (0, 100)
to (10, 110) with words lists those two, not three.

**FIXED.** Properties takes 0 for the Dim scale overall of a leader, as AutoCAD 2021 does, and keeps 1; it refused it.

**FIXED.** A system variable the app keeps (PICKBOX, AUTOSNAPSIZE, ...) set by a program, through Remote, MCP or a
plugin's `SetVariable`, is kept in the settings without waiting for the next command to end. The writes of a program that
sets one after another are merged: one a second after the last change (at the latest five seconds after the first), and at
once when a drawing closes or the program ends. 1,000 alternating sets of AUTOSNAPSIZE took 16.9 s, one write of the file
each, and take 0.14 s; a crash can lose the changes of the last seconds.

**FIXED.** A table a block was made of with BLOCK's Retain is turned and scaled again: the block's copy was drawn with the
same picture, and a table of 190.5 by 22 that stayed, scaled by 2 or rotated by 90 degrees, moved and was still drawn as
before.

**FIXED.** A plot window corner built by FROM, M2P or a point filter of typed points, or typed in both fields of the
dynamic input, is a paper point in a layout worked through a viewport (MSPACE), as AutoCAD 2021 takes it: `FROM` 5,5
`@10,20` is the corner (15, 25) of the sheet. It was taken through the viewport as a picked point is.

**FIXED.** EXTEND and TRIM take a line or 3D polyline that climbs out of its plane to the edge in plan, with Project UCS or
View, as AutoCAD 2021 does (EXTEND said "Path does not intersect with the bounding edge.", TRIM left the line as it was):
(0, 30, 0) to (10, 30, 5) extended to the line x = 20 ends at (20, 30, 10). A 3D polyline or a tilted line is such an edge
too.

**CHANGED.** The rows of the Properties palette are written in the drawing's units, LUNITS, LUPREC, AUNITS and AUPREC, not
always in decimals to 4 places and degrees, and a value typed is read in them: in an architectural drawing a line 14.5 long
reads `1'-2 1/2"`, and `2'-3 1/2"` typed into End X is 27.5. Programs keep what they had: the `properties` answers of Remote
and MCP are still decimals to 4 places and degrees, and a bare number written to an angle row by a program is in degrees.

**FIXED.** A layout made in place of the deleted only sheet is named Layout1, the first LayoutN that no layout has, as
AutoCAD 2021 names it in a drawing of the acad template (it was Layout2, then Layout3).

**NEW.** Properties shows rows AutoCAD 2021 has that were missing: Start and End X, Y, Z and Normal of an arc and a
circle's Normal; the Major and Minor axis vectors of an ellipse; the ends, Planar and Periodic of a spline; Block Unit,
Unit factor and an external reference's Saved Path of a block reference; Verify, Preset, Lock position and Multiple lines
of an attribute definition; Dim line color and lineweight, Dim scale overall, Text offset and Text pos vert of a leader;
and Dim scale overall of a tolerance. A whole ellipse's End angle reads 360 (it read 0).
**NEW.** SPACETRANS converts a distance between model space and paper space by a viewport's scale, typed alone or as
'SPACETRANS at a command's prompt, and Convert PS to MS of the right-click menu runs it.

**NEW.** COPYHIST puts the command history on the Clipboard as text.

**FIXED.** A path array with Align items off turns its items with the way the path starts when the path is reversed,
rotated or reshaped, as AutoCAD 2021's does; they kept their first direction.

**FIXED.** A path array along a polyline aligns the item at a corner with the segment it arrives by, in the direction of
travel, as AutoCAD 2021 does: the item at the corner of an L of 100 by 100 stands at 0 degrees (it stood at 90).

**FIXED.** After `(initdia)` the next command a routine starts shows its dialogs, not the file dialogs alone: HATCH asks
"Pick internal point", MTEXT opens its editor, and LAYER is not replaced by -LAYER.

**FIXED.** LAYERP takes back freezes, thaws and overrides of layers in viewports too (VPLAYER, LAYFRZ, the Layer manager)
and the freeze of new viewports (VPLAYER Vpvisdflt); it left them. It takes them back in whichever viewport they were
made, where AutoCAD 2021 takes back those of the viewport that was current.

**FIXED.** Constraints, as AutoCAD 2021 answers: GCFIX of what the objects fixed before and the relations already hold (the
second of two parallel lines or of the two lines of an angle, a circle with its own radius dimension, a point a length
holds) is refused with "Dimensional value or resultant geometry is inconsistent with existing configuration"; a new angle
turns a first line that is tied to others by coincidences, or has a length, about its start where the second is fixed (it
could not be satisfied); a second line that stands alone turns about its own start where the lines cross 1000 or more from
the origin; and a constraint command's pick on a constraint dimension takes the object under it.
**NEW.** The variables LASTANGLE and SNAPANG.

**FIXED.** A symbol or a Chinese or Japanese letter a TEXT's TrueType font lacks is drawn from the font Windows links to
it, as AutoCAD 2021 does and as it is measured: the `%%c` of tahoma.ttf is MS UI Gothic's, on the canvas, in PDF, raster,
TXTEXP and the viewer.

**FIXED.** EXPLODE of a mirrored block under MIRRTEXT 1 writes its words backwards, those held by the right, the middle or
both ends and its MTEXT among them, as AutoCAD 2021 does.

**FIXED.** A style of txt or another SHX font of AutoCAD's that is not found, drawn in the replacement font, is measured
in that font too, not in the TrueType font of the same name AutoCAD installs, so that justified text is saved at the point
it is drawn from.

**FIXED.** A style whose font is a TrueType family written with no extension (`Tahoma`, `arial`) is drawn in that family,
as AutoCAD 2021 draws it, and no longer in the replacement font, and the Text Style dialog names it so; `txt`, `romans`
and AutoCAD's other SHX fonts are not.

**CHANGED.** GeometryHelper's newest text measures: a TrueType line is boxed by its first letter's left ink and its last
letter's right ink, and a style whose font file is missing and that names a typeface is measured in that typeface, as
AutoCAD 2021 does.

**FIXED.** 3DPOLY sets the way ARC and the next LINE go on, as LINE does, and a LINE of no length or one that rises or
falls leaves it along the X axis of the UCS, as AutoCAD 2021 does.

**FIXED.** After U in LINE took back some of its segments, Enter at the next LINE goes on from the point taken back (after
0,0 10,0 20,5 U from 20,5), as in AutoCAD 2021; where it took back all of them, from what was drawn before.

**FIXED.** A sheet's layer overrides apply to the shapes drawn while a command runs (rubber shapes, grip stretch, paste,
a long polyline, the block INSERT drags), and LAYERSTATE's "restore as viewport overrides" on a sheet with no viewport
active writes to the sheet's viewport, not the layer table.

**FIXED.** PER and TAN at a first point are drawn from LASTPOINT, as AutoCAD 2021 draws them; an arc of no sweep (from
30 to 30 degrees, or from 390 to 30) is a dot and bounds no hatch, where it was a circle; PER takes nothing on a
polyline's dot; VIEWCTR stands at ELEVATION; a long LASTPOINT is offered with an exponent; a negative FILLETRAD is
refused.

**FIXED.** A Remote command that fails after it changed another drawing names that drawing among the others.

**FIXED.** The dialog of a long lookup table opens at once (1,000 rows: from 1.3 to 2.6 s to 0.07 s); a hatch picked in
open space among 20,000 blocks with dimensions or wipeouts from 1.5 to 2.8 s to 0.2 s; toggling objects in a large
selection does not walk the selection.

**CHANGED.** The alternate unit formats of a dimension in Properties are spelled as AutoCAD 2021 spells them,
"Architectural (Stacked)" and "Fractional (Stacked)"; the old spellings are still taken when typed.

**FIXED.** PASTECLIP puts its base point at the insertion point's height, ELEVATION for a 2D point, as PASTEBLOCK does,
and COPYCLIP's base point is on the construction plane.

**FIXED.** An MTEXT whose width is at most a tenth of its height does not wrap.

**CHANGED.** With GeometryHelper's newest library: an MTEXT of neither group 11 nor 50 has the world x axis for its
`Direction` whatever its normal (drawn as before), and `entmake` of one with a normal alone writes it; a fitted or aligned
ATTRIB of a DXF is fitted on opening; "%%c" of a TEXT in Tahoma and the like, set to Fit or Aligned, is fitted on opening,
and `textbox` gives the letter of the font Windows links (68.77 wide and 60.17 high at 100), which is the one drawn; MTEXT in columns has its width, height and extents.

**NEW.** SUPERHATCH, AutoCAD 2021's Express Tools command: an image, block, xref or wipeout laid over the areas picked,
in rows and columns spaced by a window, clipped at the boundary and grouped, with a button on the Express Tools tab. A
block 10 by 10 fills a square 45 by 45 with 25 copies, 9 of them clipped. AutoCAD's dialog is asked on the command line.

**NEW.** BREAKLINE takes `Block`: a block or drawing file with two POINT objects on Defpoints is the break symbol. EXOFFSET
goes on from the copy at a Shift pick, erases the object offset at a Ctrl pick and deletes copies that lie on one another.
`(ssx)` asks SSX's filter from AutoLISP, and FASTSEL and FSMODE run inside another command.

**FIXED.** Bold italic of a font with neither face (Impact, Ink Free) is as wide as its regular letters, as AutoCAD 2021
keeps it, on the canvas and in plots: it was 4% wider.

**FIXED.** In a drawing of named plot styles the objects of a block plot in their own styles, ByBlock in their
reference's and ByLayer in their layer's, as AutoCAD 2021 does: the reference's style was given to all it drew, and an
object's own style in a block was not read.

**FIXED.** U and REDO take back and put back the values commands keep for their next run, as AutoCAD 2021 does:
CIRCLERAD, POLYSIDES, DONUTID, DONUTOD, OFFSETDIST, INSNAME, HPNAME, HPSCALE and HPANG stayed at what the undone command
left.

**FIXED.** `entmod` of an annotative TEXT or ATTDEF draws it anew where its current scale is its default one: set to Fit
between two points, it kept the old place and width factor on screen.

**FIXED.** A table and an arc length or large radial dimension are `IAcadTable`, `IAcadDimArcLength` and
`IAcadDimRadialLarge` in ActiveX, where they were plain entities. Dimensions give `Measurement`, hatches
`NumberOfLoops` and `Area`, and tables `Rows`, `Columns`, `GetText` and `SetText`.

**FIXED.** MOCORO takes its default `eXit` typed, as `X` or `eXit`: it was an invalid option keyword.

**FIXED.** BLOCKTOXREF gives the layers the xref brings the settings of the layers the block drew on (VISRETAIN 1), and
removes what only the old block used when the purge is answered Yes.
**FIXED.** Each annotation scale of an annotative dimension keeps its own words, as AutoCAD 2021's does: DIMTEDIT,
DIMEDIT Home and Rotate, the grips, a stretch of the line or of the words and Properties change the current scale alone
(words put at (700, 900) at 1:100 and at (1400, 600) at 1:50 stay apart, where every scale took the last ones); MOVE,
ROTATE, MIRROR, SCALE, COPY and EXPLODE take every scale along; each scale's picture is drawn from what it holds; and a
scale added takes the default scale's. A drawing written by WBLOCK, inserted from a file or pasted into another drawing
brings the pictures of every scale: AutoCAD 2021 refused such a DXF ("Invalid dimension block name."). `entget` gives
the current scale's words and points and `entmod` writes that scale alone, and DIMSPACE, DIMCONTINUE, DIMBASELINE, LIST
and the insertion snap read the current scale (DIMSPACE Auto at 1:100 spaces by 36 for words 0.18 high).

**FIXED.** PURGE and WBLOCK * keep the pictures of an annotative dimension's other scales, which only its scales name:
they were erased, and AutoCAD 2021 refused the DXF. XREF Bind, XBIND, NCOPY and an INSERT of a file give the scales
pictures of their own (a scale of an inserted file's dimension could name another dimension's picture).

**FIXED.** NCOPY draws a dimension where it puts it, at every annotation scale: it was drawn where the block's
definition has it.

**FIXED.** DIMUPT ("Place text manually") acts when a linear, aligned, angular or arc length dimension is made, and
in its preview: the point that places the dimension line places the words too, as AutoCAD 2021's does (the words of a
line 40 long given at 8 along it stand there, group 11 at the point, 70 with 128). Radius and diameter dimensions did
so already. The words are written as the dimension's style writes them ("80,0 mm"), and an arc length's arc point goes
with the words.

**FIXED.** Smaller differences from AutoCAD 2021 in dimensions: under DIMSAH an end that names no arrowhead takes
DIMBLK's (a tick at the first end, DIMBLK _ARCHTICK and DIMBLK2 _DOT, where a filled head was drawn); DIMTEDIT of an
arc length takes its arc round with the words; DIMTEDIT Right, and DIMJUST 2, put the arc point of an angle two thirds
of the way round (30 degrees of an angle of 45, not 15); MIRROR3D
of a flat dimension across an upright plane keeps the normal +Z; and a new angle or arc length has the four points on
Defpoints AutoCAD writes (the points measured, not the ends of its arc).

**FIXED.** MTEXT with stacks is as high as AutoCAD 2021 measures it and its halves stand where AutoCAD explodes them: an
empty half of a fraction (`\S1/;`, `\S#2;`) takes no height ("H\S1/;" 2.5 high is 3.34 high, it was 5.84), a lower
half alone of a tolerance is a third of the height higher, and under `\A1` and `\A2` the stack goes to the words of its
line, the height being the same under every code.

**FIXED.** Dimensions are drawn as AutoCAD 2021 draws them in more cases (of 4,837 pictures compared, 135 differ, 243
before): stacked tolerances under `\A1` and `\A2` stand up to 0.49 higher; words with a text angle on an angle or a
level radius; angles past 180 degrees with DIMSD1 or DIMSD2; round, angular and ordinate dimensions seen from below
(normal -Z); arrowhead pairs with a Dot small, None, Integral or tick ("45" of a line 45 long stands 1.25 towards the
dot); the line to words DIMTEDIT puts past an arrowhead; the arrowheads of an angle after DIMTEDIT; and the arc symbol
of DIMARC under DIMTXTDIRECTION.

**CHANGED.** The descriptions of LAYOUTREGENCTL and MAXACTVP say that the value is kept and not acted on.

**NEW.** MCP: `list_drawings`, `switch_drawing` and `close_drawing`, for a server attached to an app with several drawings
open (a close of a modified drawing refuses unless told to save or discard). Python: `drawing.activate()` shows a drawing
of the app.

**FIXED.** A copy written by MCP's `save_as` or by Remote's `SaveCopy` is told to the drawing's save events, the LISP
reactors `:vlr-beginSave` and `:vlr-saveComplete` among them, with the path of the copy, as SAVE to another name is.

**CHANGED.** SAVEALL no longer ends the commands waiting in the drawings it saves (a LINE left after its first segments in
another drawing is still asking for its next point), as AutoCAD 2021's SAVEALL does; what they have drawn is saved.

**FIXED.** ARRAYEDIT takes a path array with an item moved on its own, and keeps the item off its new place by the same
amount, as AutoCAD 2021 does; an array of any kind that AutoCAD saved right after moving an item is read (it was refused).

**FIXED.** An annotative hatch edited (-HATCHEDIT, Hatch Editor) keeps its scales and its lines, as AutoCAD 2021 does:
-HATCHEDIT ANnotative Yes on one that was annotative laid its lines unscaled (2.25 apart for 112.25 at 1:50), and a new
pattern added the scale of CANNOSCALE to it.

**FIXED.** A custom hatch pattern carried by Match Properties, or a hatch of one made annotative, under a turned UCS was turned by it twice: lines made with the UCS at 45 degrees and carried under it ran at 90.

**FIXED.** -HATCH and HATCH: Select objects, answered after points picked, takes the islands round texts out of the areas
picked before it, as AutoCAD 2021 does, with nothing selected too.

**FIXED.** Many constraints are quicker to make and to change: constraints that share no object are solved each by itself,
and only the dimensions that changed are drawn again. 200 DCANGULAR between 400 lines take 16 s (47 s before), the last of
them 0.13 s (0.51 s); 200 DCLINEAR take 16 s (38 s).

**FIXED.** A new value of an angle constraint where a fix constraint holds the second line moves the first, as AutoCAD 2021
does, where it said "Constraints cannot be satisfied.": the first turns about its own start, and a segment of a polyline
counts as a line. With one point of the second line fixed, that line turns about it.

**FIXED.** `\T` in a TrueType font is as AutoCAD 2021 sets it: a letter moves the pen by its own advance and the rest of
the tracking times the font's average width, not by its advance times the tracking, the last letter too, in each half of a
stack as well, and the extents reach the tracked width ("BBBB" of Arial 9 high at `\T0.75;` is 26.40 wide, where it was
27.79). SHX fonts, which AutoCAD scales by the tracking, are unchanged.

**FIXED.** A drawing opened again shows the lines the command line said while no drawing was open, and a command that a
`will-start` reactor changes the drawing before is one step of UNDO under the command's name.

**FIXED.** `_Y` and `_N` answer -DIMSTYLE's and PEDIT's yes or no questions, and a button of the docked Layer Properties
Manager or of the start screen no longer keeps the keyboard from the command line.

**FIXED.** A dimension in a plane seen from below (normal -Z) drawn again writes its words as AutoCAD 2021 does: they
were mirrored or upside down (slanted words of DIMJUST 0 under UCS X 180 read the wrong way, those of an upright line under
DIMTAD 1, 3 or 4 stood on the other side of it: 2198.9 for AutoCAD's 2195.1).

**FIXED.** Level words that DIMTMOVE 2 moves off a slanting line break it where it crosses their box, as AutoCAD 2021 does
("30" on a line at 60 degrees, 2.1 off it, left the line whole), and under DIMTAD 2 words on a landing stand on the side away
from the points (27.09 for AutoCAD's, where they were at 30.89).

**FIXED.** A DWG holding an angle constraint between lines picked in another sector than the first, or an angle of three
points, passes AutoCAD 2021's AUDIT, which erased the constraint's dimension and its variable: the sector is written as
AutoCAD numbers it, and a three-point angle with the construction line from its vertex.

**FIXED.** Separate hatches of objects selected (HPSEPARATE 1) come out as AutoCAD 2021 makes them where one circle stands
inside another level with its centre: circles 8 and 3 beside one of 40 make three hatches (two before), and concentric
circles 15, 10 and 5 two (one before). Ellipses and splines are asked like circles (an ellipse round a circle level with
its first point, a circle round an ellipse: two hatches), and a square that touches the circle round it is a hatch of its
own. The loops of these hatches are flagged external as AutoCAD flags them in the cases measured, but for slightly tilted
ellipses and for splines that touch the loop round them elsewhere (AutoCAD does not split those).

**FIXED.** DCANGULAR keeps the lines and ends in the order picked, so that a new value turns the second one, as AutoCAD 2021
does: with the slanting line picked first the flat one turns to (96.59, 25.88). A new value of an angle of three points
keeps the length of the line it turns (it went to (99.69, 26.71)), and MOVE of one of its two lines carries the other
across as AutoCAD does.

**FIXED.** Fit to paper on a layout's Layout area plots at 1:1, placed by the offset and the paper image origin, as AutoCAD
2021 does: on A4 with an origin of (10, 15) the line from (10, 20) to (60, 30) lies from 25.8 to 75.8 mm across, where it
was centred at 0.88 of its size. A sheet or a fit given to `CadPlot.WritePdf` alone still takes the whole layout onto the
sheet.

**CHANGED.** A drawing with dense hatch patterns holds a small part of the memory it held: the lines of a hatch of more
than 4 096 are kept as the stretches its loops cut and worked out as they are drawn, picked or snapped to, and the
library keeps the stretches, not the lines. 500 walls of AR-CONC, 37.8 million lines, hold 98 MB where they held 2.3 GB, and a PDF of
200 of them takes 1.2 GB where it took 2.8 GB. Pixels, PDF and SVG files, picks and snaps are the same.

**FIXED.** PSBSCALE of an annotative block reference scales it at the current annotation scale alone, where it scaled it by
the factor of the 1:1 scale. REVERT reads the file first, so a damaged one leaves the drawing and its changes as they are.
LAYOUTMERGE that cannot move the objects deletes no layout. TEXTUNMASK of 1,000 texts takes under 0.6 s (2.7 s).

**FIXED.** The frame TCIRCLE, TEXTMASK and TEXTFIT draw round TrueType words is that of their ink, as AutoCAD 2021 draws it.

**FIXED.** REFCLOSE Save keeps a change of draw order alone, and the layers of the vertices of an R12 polyline reversed or
edited in the reference.

**FIXED.** An MTEXT tilted out of the plane has its grips where its words are seen and is sized in its own plane; the
editor in place stands flat over it, turned as the words are seen.

**FIXED.** NCOPY takes a justified TEXT of a mirrored reference anywhere along the words as they are drawn, and copies
right justified words to the mirrored point.

**FIXED.** `(textbox)` in a style with a big font leans SHX words point by point by their oblique angle, as AutoCAD 2021
does ("AB" 100 high at 15 degrees ends at 188.9958, not 193.462), and measures words with %%u, %%o and %%k.

**FIXED.** PDFIMPORT of 100 clip paths of 2,000 corners takes 0.07 s where it took 7.6 s.

**FIXED.** `-PURGE All` with no verifying deletes blocks and dimension styles that keep only each other, as AutoCAD 2021
does, and one UNDO brings them back.

**FIXED.** A drawing that gives one handle to two objects, which AutoCAD 2021 refuses, opens with a handle of its own
for each, and the command line says so.

**NEW.** BPARAMETER of a linear parameter asks Base, Startpoint or Midpoint, as AutoCAD 2021 does.

**FIXED.** An MTEXT of width 0 takes none of its own tab stops, as AutoCAD 2021: `A`, tab, `B.5` with a stop at 50 is as wide
as with no code.

**CHANGED.** An ordinate dimension with `\X` in its words has two texts, one each side of the leader, as AutoCAD 2021
writes them, where it had one text of two lines.

**FIXED.** PURGE's dialog lists blocks and dimension styles that keep only each other and purges them.

**FIXED.** A new drawing from a template that gives one handle to two objects has a handle of its own for each.

**FIXED.** The open Blocks palette draws its pictures again after a text style is changed (the Text Style dialog, -STYLE,
ActiveX or `entmod`) or a linetype is loaded again: a block with a word in a style of its own, NOTES say, moved from
txt to Times, kept the picture in txt until the palette was opened anew.

**FIXED.** The pictures of blocks (the Blocks palette, the Insert gallery, DesignCenter, Tool Palettes and the block
dialogs) show the drawing's own layer 0, text style Standard and dimension styles: with Standard set to Times, layer 0
red and larger arrows in ISO-25, the pictures kept txt, white and the small arrows, even when opened anew. Layer 0 off or
frozen still shows its objects.

**FIXED.** A picture of a block or of a style holds the whole of a word: "UNIT" in Times lost the end of its T at the
right edge of its tile.

**NEW.** OpenCAD2D.Viewer: `CadDrawing.ToWpf` takes the part of the drawing to show, a `DisplayBox`: its upper left corner
is (0, 0) of the group, whatever the drawing holds, and the group is cut to it. A function says which items are drawn, by
handle or layer, so that some objects can be faded in a group of their own. The guide of the viewer says when a drawing
made in memory wants `Regen()`.

**FIXED.** `@dx,dy` after a TAN or PER taken deferred counts as AutoCAD 2021 counts it: TAN on a circle of 10 about (0, 0)
and then `@20,0` draws the line from (0, 10) to (20, 10), where it drew one from the point picked, and CIRCLE 2P and 3P
count the offset from LASTPOINT, which the pick no longer moves.

**FIXED.** OpenCAD2D.Viewer: `CadDrawing.ToWpf` of a part of the drawing cuts lines and areas that reach past some two million
pixels to that part in double precision. A line 200 000 long shown at 1 000 pixels a unit was not drawn.

**FIXED.** Under a plot style that ends lines Butt, the dots of a hatch pattern and the points are plotted as discs as wide
as the pen, as AutoCAD 2021 fills them, where they disappeared.

**FIXED.** The layer overrides of a sheet's own viewport (VPLAYER Color, Ltype, LWeight, TRansparency and PStyle in paper
space, `Current` or `All`) are written and drawn as AutoCAD 2021 draws them: the paper's objects, the parts of blocks on
the layer too, are shown and plotted so, where `Current` said there was no viewport and `All` left the sheet out. The Layer
Properties Manager's VP columns act on the sheet on a layout with no viewport active.

**FIXED.** A LINE of zero length, a polyline whose vertices are one point and a circle or arc of no radius to speak of are
shown and plotted as a dot, as wide as the lineweight, as AutoCAD 2021 does, in a clipped block too; a window selects
them, END, MID and NEA snap to the line's dot, END alone to the polyline's, and EXTMIN and EXTMAX include them.

**FIXED.** CIRCLE 2P with PER takes the foot of LASTPOINT on the object at once, as AutoCAD 2021 does, and no longer the
foot of the other end: LASTPOINT (50, 200), PER on the line y = -40 and (70, 30) give the circle about (60, -5) of radius
36.40, where the centre was (70, -5) and the radius 35.

**FIXED.** PER and TAN as AutoCAD 2021 takes them: ARC's start point takes them from LASTPOINT at once, as PLINE's does,
where the point picked was taken; PER on a circle picked as near to one foot as to the other takes the one on the side of
the point it is drawn from (LASTPOINT (200, 100), the circle of 10 about (200, 0) picked at (210, 0): (200, 10), where
either came); and PER from the centre of a circle gives its point at 0 or 180 degrees, where it gave none.

**FIXED.** SETVAR writes the read-only lengths and points, and SETVAR ? every length and point, in LUNITS and LUPREC, as
AutoCAD 2021 does: `VIEWSIZE = 57.43 (read only)` at LUPREC 2, where it wrote four places.

**FIXED.** Remote: `IsModified` follows a request that failed (one of a run ended with Esc too), the `Write`,
`RunCommand`, `End` and `Fail` of a tool's run, and a command that changed another drawing than the one it was sent to, where it kept its old value until the next
answer about the drawing or a walk of `Documents`. An older client or app is not affected.

**CHANGED.** LAYOUT Copy and the layouts of a template keep layers as AutoCAD 2021 does. A copy keeps the layers frozen on
the sheet and its viewports and their overrides of colour, linetype, lineweight and plot style, not of transparency, which
its viewports kept and its sheet lost altogether. A layout of a template or of another drawing (LAYOUT Template,
DesignCenter) keeps the frozen layers, those of its viewports too, which were lost, and takes no layer override, where its
viewports took them.

**FIXED.** VPLAYER in paper space takes `Current` for the sheet's own viewport, as AutoCAD 2021 does, where it said there
was no current viewport; and the paper's objects on a layer frozen there (by `Current` or `All`) are no longer shown or
plotted.

**CHANGED.** PASTECLIP and PASTEBLOCK turn the objects with the UCS, as AutoCAD 2021's WBLOCK and INSERT do: a line along X
copied under `UCS Z 30` and pasted under `UCS Z 90` comes in turned 60 degrees about the insertion point, where it was
only moved. Under the same UCS, or the world's, both times, nothing changes. Objects copied in AutoCAD turn by the whole
angle of the current UCS, and a viewport pasted turned becomes what ROTATE makes of it.

**FIXED.** A viewport on a layer that is off or frozen, or frozen on the sheet with VPLAYER, shows its model space without
its frame, as AutoCAD 2021 plots it, where the whole viewport disappeared: a viewport 200 by 100 on a layer switched off
to hide its border was blank.

**FIXED.** The autosave copy holds what a save would write: a UCS set since the last save (the copy had no new
`$UCSORG`), the tiles of model space, the snap and grid set in a viewport before a waiting command, and the objects
HIDEOBJECTS or ISOLATEOBJECTS hid are shown in it (they were written invisible, and stayed so when the copy was opened).

**FIXED.** PDFIMPORT and -PDFIMPORT draw forms nested up to 100 deep (12 before: of 30 forms one in another, what lay
deeper was left out), and a clip path that crosses itself, a pentagram or a bow tie, cuts nothing, as in AutoCAD 2021
(a pentagram cut to a pentagon).

**FIXED.** MATCHPROP of a pattern onto an annotative hatch that was solid or a gradient writes the lines at every
annotation scale, each at its size, where the other scales were left with none.

**CHANGED.** `(textbox)` of TrueType words is the box of their ink, as AutoCAD 2021 gives it, where it was the run of the
pen, from the left of the first letter to the right of the last, and words of spaces alone give a box of nothing. Of 332
texts measured, 233 now agree to 0.005 (44 before).

**FIXED.** Centred and right justified TrueType TEXT stands where AutoCAD 2021 stores its first point, and JUSTIFYTEXT to
Align and Fit gives AutoCAD's points: up to 0.25 and 0.17 off at height 10.

**FIXED.** MTEXT on a tilted normal is drawn projected onto the drawing plane, as TEXT is.

**FIXED.** A TrueType TEXT of spaces alone takes part in the extents, as in AutoCAD 2021.

**FIXED.** Words made bold where a font has no bold face keep the letter spacing of the regular face, as in AutoCAD
2021, on the canvas, in plots and in `OpenCAD2D.Viewer`: Impact bold was 4% wider.

**FIXED.** NCOPY out of a mirrored INSERT copies a TEXT as it stands there, reading backwards, where it came out
readable, and writes it and an attribute in the drawing's plane (normal +Z), as AutoCAD 2021 does.

**FIXED.** In a turned UCS the Delta rows of a line and the Rotation of an MTEXT in Properties are those of the UCS, as
AutoCAD 2021 holds them; the point rows stay world coordinates.

**FIXED.** The lengths the prompts offer (the radius of CIRCLE and FILLET, the distance of OFFSET and CHAMFER, the
settings of RECTANG, DONUT, PLINE, text heights, LIMITS and the others) are written in LUNITS and LUPREC, as AutoCAD 2021
writes them: `<5.00>` at LUPREC 2, `<5.0000>` before whatever LUPREC was. SETVAR offers its lengths and points the same
way (`<-5.13>` for an ELEVATION of -5.125 at LUPREC 2, `<-5.1250>` before). The percentage of LENGTHEN and the factors of
DIMOVERRIDE stay decimals whatever LUNITS is; scales of linetypes and hatches stay at four places.

**FIXED.** Quick Properties switched by its button or Ctrl+Shift+P is kept at once; it was kept when the next command
ended.

**FIXED.** `IsModified` of a drawing held by the Remote library (and `is_modified` of Python attached to the app) is
right after every request about it: after `Undo`, a variable or the current layer set on a saved drawing it stayed
`False`, so that a program that closes what has nothing to save could lose the change.

**FIXED.** With the library after GeometryHelper 15.0.0: EXPLODE of a hatch draws nothing along the edge of a hole or a slit
and cuts a line that crosses a slit, as AutoCAD 2021 does; backwards and upside-down texts of a mirrored block are turned
over as AutoCAD turns them; the attributes of a mirrored block on a tilted plane take AutoCAD's angle; U after a change of
the current colour gives back its RGB (rgb(10,20,30) came back as index 168); Background Mask takes ByLayer and ByBlock.

**FIXED.** ARRAYEDIT takes a rectangular or polar array with an item moved by itself, as AutoCAD 2021 does: the item stays
off its new place by the same amount. It was refused as no associative array.

**FIXED.** REFEDIT of a block drawn at a scale opens a table of it with its margins scaled too, as AutoCAD 2021's SCALE
does: a table with a margin of 1.5 in a block inserted at 2 is edited with a margin of 3.

**CHANGED.** Each drawing has a command history of its own, as in AutoCAD 2021; the command line of a window with several
drawings showed one history for all of them.

**FIXED.** A center mark or centerline of a drawing of R2010 read back from its file follows its circle or lines again, with
the sizes it was made with; it stayed where it was, the drawing holding them in the body of its action there.

**FIXED.** -HATCH's Select objects chosen a second time takes the place of the objects selected before, as AutoCAD 2021 does; it added to them.

**FIXED.** A layout plot moves by the paper image origin of the page setup (148, 149), as AutoCAD 2021 does; it was ignored.

**FIXED.** `entmod` of a SPLINE, LWPOLYLINE, MTEXT, ELLIPSE, RAY, XLINE or ATTDEF list with a `100` marker twice, or with
xdata beside fewer than two markers, answers `nil`, and a list of common properties and xdata with no marker sets the
xdata alone, as AutoCAD 2021 does.

**NEW.** `entmake` and `entmakex` make a FIELD (with a value of text or none) and a SORTENTSTABLE, as AutoCAD 2021 does.

**FIXED.** `entget` of a table in an R2000 or R2004 drawing lists the cells with their values, from `301 CELL_VALUE` to `304 ACVALUE_END`, as AutoCAD 2021 does (a table of 4 rows and 3 columns: 251 groups, where it listed 163), and `entmod` of the list writes it back, what it does not change (a field, a block in a cell) staying as it was.

**FIXED.** An angle constraint between two lines that no other constraint holds turns the second line about the point where the two cross and keeps its length, as AutoCAD 2021 does: lines from (0, 0) to (100, 0) and to (70, 70) with ang1 = 30 move the end of the second to (85.73, 49.50), where both lines moved.

**FIXED.** An angle constraint of an AutoCAD drawing kept at another sector (a line drawn against the angle, or the slanting
line picked first: 45 standing as -45 or 135) keeps its lines where they are when the drawing is solved, and a new value
turns two such lines as AutoCAD 2021 does; MOVE of both lines of such a drawing distorted them.

**CHANGED.** What an AutoLISP routine changes outside any command (`entmake`, `entmod`, `setvar`, an object function) is
taken back by U with the step before it, as AutoCAD 2021 does: with the command before the routine where it runs none
first, else with its own last `(command)`; after a `(command)` that changed nothing (DIST, REGEN) it is a step of its own.
It was one step of the routine's own.

**NEW.** `OpenCAD2D.Viewer`, a package that shows a drawing in a window of your own program, to look at only: the
control `CadViewer` (WPF, usable in Windows Forms through `ElementHost`) with pan, zoom and zoom to extents, and
`CadDrawing.ToWpf`, a display list as a frozen `DrawingGroup`. It needs `OpenCAD2D.Core` alone, no SkiaSharp. 100,000
lines: the `DrawingGroup` is made in 0.2 s.

**NEW.** The objects selected are moved by dragging one of them, as AutoCAD 2021: the left button moves them, Ctrl held as
it is let go copies them, Esc cancels, and the right button dragged opens Move Here, Copy Here, Paste as Block and Cancel.
MOVE's, COPY's and PASTEBLOCK's own code runs, one undo step, with the preview of MOVE and no object snap.

**FIXED.** A multileader whose words are one space has a frame as AutoCAD 2021's: a space of txt.shx 0.18 high and a gap
of 0.09 are framed 0.36 by 0.36.

**CHANGED.** The room between the two parts of a stacked fraction in an SHX font is that AutoCAD 2021 leaves, the room
the font's "0" has at its right: A\S1/2;B in txt.shx is 2.667 text heights wide, not 2.476. In a stack tracked wider (\T) the
room grows with the tracking, as AutoCAD 2021's.

**FIXED.** vla-getboundingbox of a framed multileader holds its frame where the text's font is not found.

**FIXED.** A text on a layer that is off enters EXTMIN, EXTMAX and ZOOM Extents by its letters, as AutoCAD 2021, not by
the point it is placed at. Attributes, constant attribute definitions and multileaders on such layers enter them by their
words too. The first ZOOM Extents after the drawing is opened or a style changes measures the hidden texts: 0.2 to 0.3 s
for 10 000 (under 0.06 before) and 1.4 to 3 s for 100 000 (0.2 to 1.2 before). The boxes are kept, so one after an edit takes
2 ms for 10 000 and 20 ms for 100 000 (8 to 35 ms and 80 to 500 before).

**FIXED.** A hatch point picked among 20,000 block references that each hold a dimension takes 0.1 s where it took 2.5,
and 0.1 s for 3.2 to 4 with a wipeout in each: only the references near the point are expanded first, and the words of the
blocks are made only near the area found (a point on no area: 1.8 s for 2.4). Among 4,000 references that each hold a RAY
it takes 0.7 s for 4.9, and among 20,000 it now ends, in 12 to 17 s. The areas found are the same.

**FIXED.** A pan or a zoom through a layout's viewport no longer writes the whole drawing for its undo step: 6 ms for 18
with 100,000 objects, and undoing it 0.2 ms for 33. `UNDO 10` reads the drawing once, not ten times (0.19 s for 1.2), and
`Changed`, and with it the object events and reactors, is told once of the ten steps together, each object
once, as of a U of a group. A DXF saved with options is copied once less (25 ms for 39), and a layer's description,
plot style or plot setting no longer builds the display again (17 ms for 80). A selection over PROPOBJLIMIT is no longer
sorted for the Properties palette (100,000 lines selected: 47 ms for 129).

**CHANGED.** Remote and MCP: a command typed for a drawing that is not shown and has a command of the user waiting is refused,
and the drawing is not shown; it typed into that command. A command the program left waiting itself is answered as before.

**FIXED.** With several drawings open: Close and Close All, cancelled or stopped by a drawing that cannot be saved, leave
the commands waiting in the drawings not saved as they were (they were ended before the question); an object snap typed for one point (`END`) is still on after another drawing was
shown; and a drawing not shown whose command waits is autosaved as it stood before that command, where it was not saved
until the command ended.

**FIXED.** Remote: the answer of `SendCommand` whose script goes on in another drawing (`OPEN`) holds what was written there,
and it is waited for there. MCP `server_status` after the chosen drawing was closed says so and leaves the one refusal for
the next tool that would change a drawing, where it used it up.

**FIXED.** PUBLISH with another open drawing that has changes and cannot be saved, read-only or opened from a DXF of R12,
names it and publishes the file as last saved, where it asked to save it and then refused.

**FIXED.** Under a raised UCS, PASTECLIP at a 2D point puts the objects on the plane of the UCS as PASTEBLOCK does, where it
left them at their height; and PASTEBLOCK of objects copied under that UCS no longer raises them a second time.

**FIXED.** The floating command line in a drawing area narrower than 260 takes its width, where its right end was cut off;
the width kept is as before.

**CHANGED.** Several drawings open at once, as AutoCAD 2021: a command under way in a drawing waits while another is shown and
goes on when its drawing is shown again, where showing another cancelled it. `Save` and `SaveAs` of Remote and MCP on a drawing
that is not shown save it where it is: it is no longer shown first, so the user's command in the shown drawing goes on.

**FIXED.** A variable set on a drawing that is not shown (Remote, MCP, a plugin) changed the drawing shown: ORTHOMODE,
SNAPMODE, GRIDMODE, SNAPUNIT, GRIDUNIT, GRIDDISPLAY, SNAPBASE, SNAPANG, GRIDMAJOR, SNAPSTYL, SNAPISOPAIR and LWDISPLAY are
now read and written in their own drawing.

**FIXED.** MCP: once the drawing that `open_drawing` or `new_drawing` chose is closed in the app, the next call does nothing and
says so, instead of working on the drawing shown there.

**FIXED.** PUBLISH asks to save the other open drawings it plots that have changes, as AutoCAD 2021 does ("You must save changes
before continuing with publish."), instead of plotting the files as last saved without a word; with no window to ask, or in a
script, it says they are published as last saved. PUBLISHALLSHEETS 1 (the default) lists the sheets of every open drawing, 0
those of the current one; the value was kept and never read.

**FIXED.** A script goes on in the drawing that its OPEN, NEW, QNEW or CLOSE shows: `OPEN b.dxf LINE 0,0 10,0` drew the line in
the drawing left and opened b.dxf after it. In the app too, where OPEN reads a drawing in the background, the script waits for
it; a script that closes the last drawing ends there, where the lines left were run in the drawing closed.

**FIXED.** `LWDISPLAY` and `XCLIPFRAME` set to the value shown are saved in a drawing that said nothing of them. A drawing
with no `$LWDISPLAY` was shown with lineweights, `LWDISPLAY 1` wrote nothing, and AutoCAD 2021 opened the file with 0; it
reads a missing `$XCLIPFRAME` as 2, where 1 is shown.

**FIXED.** An acad.pgp line that names its command as a menu macro does, `A, *_ARC` or `A, *.ARC`, gave an alias that did
nothing; the prefixes are taken off.

**FIXED.** After a program's `Undo(3)` (Remote, MCP), `Redo()` or a typed REDO put back one step; it puts back all three, as
REDO after U does.

**FIXED.** `-VIEW Save` through a twisted viewport keeps its centre, target and twist, and `-VIEW Restore` gives them
back to a viewport, as AutoCAD 2021's; a view that has a target is restored where it is.

**FIXED.** A registered `python.exe` that does not run no longer stands in the way of the Python the setup ships.

**CHANGED.** SAVE to another name leaves the fields worked out for the copy (its file name, the new SaveDate) in the drawing too, as AutoCAD 2021's.

**FIXED.** A C# source plugin with a `.xaml` file says that XAML is not compiled.

**FIXED.** `opencad2d` in a tool's `requirements.txt` is not installed from the index, where it hid the app's own copy.

**NEW.** `ISAVEBAK` is set in the MCP server: 0 keeps no `.bak` when a drawing is saved over a file.

**CHANGED.** A typed SAVE of a DXF asks its decimal places, as AutoCAD 2021's; Enter keeps 16.

**FIXED.** EXPLODE of a mirrored block leaves its texts as MIRRTEXT says, as AutoCAD 2021's: readable at 0, where justified
texts came out backwards, and backwards at 1.

**NEW.** `BVMODE` of 1 shows in the Block Editor, greyed and to be picked, what the visibility state hides.

**CHANGED.** `ATTEDIT` shows AutoCAD's Edit Attributes dialog over the block picked, not the Enhanced Attribute Editor
(that is `EATTEDIT`).

**FIXED.** The height ZOOM Center offers and the weight and fit tolerance of SPLINEDIT show the decimals of LUPREC.

**NEW.** CECOLOR, SETVAR and `-COLOR` take a true colour for new objects, as AutoCAD 2021; `ssget`, `entmake` and the
objects drawn take it. The colour books are not there.

**NEW.** ActiveX: `AddSpline`, `AddHatch` with `AppendOuterLoop`, `AppendInnerLoop` and `Evaluate`, `AddLeader`,
`AddMInsertBlock`, `Add3DPoly`, `Add3DFace`, `AddTable`, `AddMLine`, the angular, ordinate and arc length dimensions,
`Documents`, `Dictionaries`, `Preferences` (`Files`, `Selection`, `Display`), and `Alignment` of attribute definitions.

**FIXED.** `vla-AddDimAligned` and the other ActiveX dimensions are made in the current dimension style.

**CHANGED.** `(ssget "_A")` takes the objects of every space, as AutoCAD 2021's, the viewport of each sheet among them,
not only those of the current one. A selection set or entity name a routine hands to `Select objects:` leaves the objects
of other spaces and the sheet's viewport out, and says so: `(command "_.ERASE" (ssget "_X") "")` erased the paper's
objects from the Model tab.

**FIXED.** NCOPY picks a table with words in it out of a sheared insert, as it picks an empty one.

**FIXED.** A LEADER tied to an object follows it through STRETCH and SCALE too, and where the tie is a crossing or lies
through a viewport; the object erased unties the leader (`Dimension disassociated.`), and COPY, MIRROR, ROTATE with Copy
and ARRAY tie the copy to the copy of the object.

**FIXED.** A click on a button of the quick access bar, the Drawings list, the head of Properties or a layout tab no
longer takes the keyboard: Space or Enter after it pressed the button again (Save saved again) and repeated no command.
A value being typed in Properties, or a layout tab being renamed, is set as such a button is pressed, before it acts.

**FIXED.** Selection cycling with Shift+Space takes the next object at each click: the release of the mouse disarmed it
before the click was read, so that each click took the object on top. It is armed with the keyboard on the command line
too, where Shift+Space ran the last command, cycles at "Select objects:", takes one object of a viewport's pair only
once, and replaces the selection with PICKADD 0. A click elsewhere keeps what was taken before, and what was selected
before the cycling is never taken out.

**FIXED.** INT and APP typed where a polyline crosses itself, or at a vertex between two of its sides, take the point at
once, as AutoCAD 2021, where they asked for a second object and found none; so does a polyline of the model seen
through a layout viewport.

**FIXED.** A press on a selected object, dragged, no longer draws a lasso or a box that changes the selection, as AutoCAD
2021 takes it for a drag of the object. With Shift held it draws the one that takes away, as before.

**FIXED.** TAN and PER, as AutoCAD 2021: an ellipse or a spline is no longer deferred on, its point being measured from the
last point at once, where LINE, CIRCLE 2P and 3P found no answer for most pairs with one. On a layout the objects a
viewport shows are now deferred on, in LINE, CIRCLE 2P, 3P and Ttr, and solved on the sheet. PER on a line beside a circle
takes the answer by the pick on the circle alone.

**FIXED.** CIRCLE's Tan, Tan, Tan and Ttr take no running object snap for the point that says which object is touched,
after `_tan` or at Ttr's prompts, as AutoCAD 2021: with Endpoint on, `(command "_CIRCLE" "3P" "_tan" '(50 0) ...)` took
the end of a line for the point given on it and drew another circle or none.

**FIXED.** PASTECLIP puts the base point at the insertion point in all three coordinates, as PASTEBLOCK does: objects keep
their heights above a point typed or snapped with a Z (it was left out), and a COPYBASE base point keeps its height.

**NEW.** The timed autosave says what it wrote on the command line, as AutoCAD: `Automatic save to ...`.

**CHANGED.** A new profile starts with OSMODE 4133, as AutoCAD: Endpoint, Center, Intersection and Extension (it started
with every object snap but Nearest). Settings already saved keep the snaps they have.

**NEW.** FONTALT, FONTMAP and DWGCODEPAGE are system variables, as AutoCAD 2021's. FONTALT and FONTMAP are Options'
Replacement font and Font mapping file; a font or a file that is not found is refused, and U puts FONTALT back.
DWGCODEPAGE is read only: the system's code page, as ANSI_1252.

**FIXED.** The text editors write in a TrueType font of a folder of your own (Options, Files) that Windows does not have,
as the canvas draws it; they fell back to another font.

**FIXED.** The Up and Down arrows on the drawing bring back the lines typed before, as at the command line.

**FIXED.** HELP, F1 and the Help buttons open the user's guide. With no command running they open the list of the commands
(they opened the developers' page of the packages), and so does a command with no page of its own. NEW, OPEN, CLOSE, UCS,
OSNAP, UNION, PLOT, OPTIONS, SHEETSET, APPLOAD and others open the chapter that tells about them. The Help buttons of Grip
Colors, Drawing Window Colors, Field Update Settings, Hidden Messages, Plot Style Table Settings and Right-Click
Customization reach their own heading, and the UCS Manager's opens the chapter on user coordinate systems.

**FIXED.** `OpenCAD2D.Viewer`: a drawing zoomed deep lies where its coordinates say. With the extents 1,000,000 wide at
100 pixels a unit, lines were 8 pixels off; 10,000,000 wide at 1,000, 200 pixels (one stray object is enough).

**FIXED.** `OpenCAD2D.Viewer`: the dashes of a hatch under half a pixel long are dots, as on the app's canvas, where
they faded away, and the dots of a hatch are as large as the canvas's, where they were a third of that.

**FIXED.** `OpenCAD2D.Viewer`: dashed lines keep their dashes where a drawing unit is many pixels. Past some 400 pixels
a unit, as in a drawing in metres or inches zoomed in, a dash of 20 pixels was 50 at 1,000 and the line solid further
in, in the control and in a group of `CadDrawing.ToWpf`.

**FIXED.** `OpenCAD2D.Viewer`: a text style in bold or italic of a font file or family with no such face (Calibri Light
by `calibril.ttf`, Arial Black italic) is drawn made bold or slanted, as AutoCAD 2021 draws it, where it was drawn plain.

**FIXED.** Words in a named instance of a variable font (Sitka Small) are on the canvas and in plots as large as
AutoCAD 2021 draws them: "Hamburgefonts" 10 high is 117.24 wide, where it was 121.27.

**FIXED.** Dimensions drawn as AutoCAD 2021 draws them: oblique ticks (DIMTSZ, a tick arrowhead) too close for their
words have the line outside them, an arrowhead long, with no DIMDLE; words over an extension line (DIMJUST 3 and 4) of
a dimension run other than left to right, or in a plane seen from below, stand on AutoCAD's side of it, and under
DIMFXLON that line keeps its fixed length; words moved off a slanting line under DIMTMOVE 1 are levelled by DIMTIH and
DIMTOH, and one line of them under DIMTAD 2 and 3 with DIMTMOVE 0 stands off the point given; a diameter under DIMSD2 with its words on the
line has no arrowhead there; jogged radius lines and words, and the fitted point of an arc, follow AutoCAD's.

**FIXED.** EXPLODE gives the parts of a dimension its linetype where the style names none for a line, and its arrowheads
and words the dimension's lineweight. Under DIMASSOC 0 the parts take the current linetype, colour and lineweight, and
in a turned UCS are laid out along its axes.

**FIXED.** A second annotation scale added to a dimension in a plane seen from below has its picture the right way
round.

**FIXED.** Dimensions: DIMSD1 and DIMSD2 of linear and aligned dimensions whose words were moved or stand past the ends
keep the line AutoCAD 2021 keeps; words of a dimension are parted at the first `\\X`, even `\\\\X`, and a second `\\X` is
printed as typed, in an MTEXT too.

**FIXED.** MTEXT tab stops set on or past the width are passed over, and a tab that starts its line stays alone where the word
after it does not fit, as AutoCAD 2021 lays them.

**FIXED.** Drawing: the words of complex linetypes in a scaled viewport are covered by what is drawn later, a wipeout among
it; a layout of five or more viewport scales no longer sets them anew at every frame (6 viewports, 10,000 `GAS_LINE`
lines: 76 ms to 2 ms); lines, arcs and circles at a height in tilted blocks, and clipped references in a viewport with a
3D view, are drawn where AutoCAD 2021 draws them; a decomposed letter in `opencad2d.shx` is drawn composed; the preview
of HATCH with a corner origin and several areas is phased as the hatch made.

**CHANGED.** Opening a DXF writes into each fitted or aligned TEXT the width factor or height that fills its two points,
as AutoCAD 2021 saves it, where the letters of its font are read (one with `%%c` in a TrueType font keeps what the file
says: its diameter sign is not measured as AutoCAD measures it).

**CHANGED.** Fitted and aligned texts of a DXF keep the factor they were measured by until the text, its style or the
fonts change: 20,000 are drawn again in about 110 ms where each build took about 420 ms; the first build takes as long as
before.

**NEW.** The Express Tools AutoCAD 2021 has and the app had not: TCASE, TCIRCLE, TEXTFIT, TEXTMASK, TEXTUNMASK,
PSTSCALE, EXTRIM, MOCORO, BSCALE, PSBSCALE, ALIGNSPACE, CLIPIT, GETSEL, SSX, FASTSEL (FS), FSMODE, QLATTACH,
QLATTACHSET, QLDETACHSET, BREAKLINE, EXOFFSET, XLIST, DIMEX, DIMIM, BLOCKTOXREF, LAYOUTMERGE and REVERT, with their
buttons on the Express Tools tab. A dialog of AutoCAD's is asked on the command line.

**FIXED.** NCOPY picked inside a fill takes a line within the aperture before the fill, as AutoCAD 2021 does.

## 5.1.0 (2026-12-26)

Needs GeometryHelper 15.0.0, as 5.0.0 does.

**NEW.** OpenCAD2D.Viewer: `CadDrawing.ToWpf` takes the part of the drawing to show, a `DisplayBox`: its upper left corner
is (0, 0) of the group, whatever the drawing holds, and the group is cut to it. A function says which items are drawn, by
handle or layer, so that some objects can be faded in a group of their own. The guide of the viewer says when a drawing
made in memory wants `Regen()`.

## 5.0.0 (2026-12-26)

A major version for two changes that break, marked **BREAKING.** below. Needs GeometryHelper 15.0.0.

**NEW.** `OpenCAD2D.Viewer`, a package that shows a drawing in a window of your own program, to look at only: the
control `CadViewer` (WPF, usable in Windows Forms through `ElementHost`) with pan, zoom and zoom to extents, and
`CadDrawing.ToWpf`, a display list as a frozen `DrawingGroup`. It needs `OpenCAD2D.Core` alone, no SkiaSharp. 100,000
lines: the `DrawingGroup` is made in 0.2 s.
**FIXED.** The mask behind words whose background colour is ByLayer or ByBlock, as that of a dimension under DIMTFILL 2,
takes the colour of the layer or the block, as AutoCAD 2021 plots it, where it was drawn black.

**FIXED.** A dimension with one of its two dimension lines suppressed (DIMSD1, DIMSD2) is drawn as AutoCAD 2021 draws it:
with the arrowheads outside, the line between the extension lines is kept as far as the words over it reach; a jogged
radius under DIMSD1 keeps the line from the back of its jog alone, not the jog and the arrowhead.

**FIXED.** A right, centre or decimal tab of an MTEXT places every word to the next tab, spaces and all, as AutoCAD 2021
places them: after \pxtr50; "A", a tab and "Steel Beam" end at the stop, where "Steel" alone did.

**FIXED.** %%d, %%p and %%c in stacked words of an MTEXT are drawn as the signs, not as written.

**FIXED.** TXTEXP draws the Chinese, Japanese and Korean letters of a Latin font from the fonts of Windows, where they
were dropped.

**FIXED.** A TEXT set to Fit or Aligned of a DXF another program wrote is drawn between its two points, as AutoCAD 2021
computes it on opening: "ABC" 5 high with a width factor of 1 fitted over 100 units was drawn 13 wide. The drawing is
not changed, and a DWG is drawn as stored.

**FIXED.** A constant attribute definition of an inserted block follows ATTDISP as AutoCAD 2021 draws it: none under OFF,
the visible ones under Normal, the invisible ones too under ON; it was drawn whatever ATTDISP said.

**FIXED.** An attached drawing is drawn as the drawing that shows it says, as AutoCAD 2021 draws it: its annotative
objects at the CANNOSCALE (or the viewport's scale) and ANNOALLVISIBLE of the drawing, not at the size they were saved at,
and its points, wide lines, words, image and wipeout frames by the drawing's PDMODE, PDSIZE, FILLMODE, QTEXTMODE,
IMAGEFRAME and WIPEOUTFRAME, not by those it was saved with.

**FIXED.** An attribute of several lines is drawn as the MTEXT it holds, its lines one under the other, and not as one
flat line of its words: on screen, in the plot, in its box, pick and snap, as EXPLODE, BURST and ATTDISP take it.

**FIXED.** A pattern hatch of a long thin area is drawn by its lines, not solid: AR-CONC at scale 1 over 30000 by 150
needs 77,000 lines (under the 250,000 drawn), where the count was judged by the area's diagonal both ways.

**FIXED.** The DIM commands write group 51 in a turned UCS, as AutoCAD 2021 does, and lay the picture out along its
axes: in a UCS turned 160 degrees the words of a new dimension read at 160, where they stood at 340.

**FIXED.** The two lines of `\X` words on linear and aligned dimensions stand as AutoCAD 2021 puts them once they have a
place of their own or the fit moves them out: the point of the words is the middle between the lines, one above the
dimension line and one below (words put at (1700, 500) on a line there stand at y 580 and 420, not on the line and 160
above it). The two are fitted and boxed as one block, a leader's words start at its end, and words turned to an angle
are one text of two lines. A tolerance or limits keep their alignment on both lines.

**FIXED.** DIMTEDIT that puts the words of a linear or aligned dimension at the point they stand at marks them put by
hand, as AutoCAD 2021 does.

**FIXED.** Inherit Properties from an annotative hatch whose pattern is in no file, in a drawing AutoCAD saved at another
annotation scale than the hatch was made at: the lines are taken at the scale they are of. Lines 5 apart, made at 1:50 and
saved at 1:7, came 35 apart in a new hatch at 1:50 and now come 250 apart.
**FIXED.** The first display of a drawing with text in a program waits less for the fonts of the machine: the font files
are read several at once. With 2 447 of them the list takes 0.12 s on .NET Framework 4.8 where it took 0.34, and the first
`GetDisplay` of a drawing of 11 500 lines with a Korean title block 0.28 s where it took 0.52. The families and files found
are the same. A program that shows drawings can read them ahead with `CadTrueTypeFonts.WarmUp()`.

**FIXED.** PICKDRAG, as AutoCAD 2021: with 2 and the lasso off (PICKAUTO's 4) a box dragged is made as the button is let go
and no longer stays open; with 1 a click on nothing no longer starts a box. PICKAUTO's 2 lets a box or a lasso start on an
object with 2 as with 1.

**FIXED.** With GRIPBLOCK 1, the clip corners of an image or an underlay inside a block move the block, as every grip inside
it: dragging one reshaped the block's own clip boundary, or was refused. The clip arrow and a spline's method triangle of an
object inside are no longer shown.

**FIXED.** Faster where the same work was done over and over, with the same results: a window over 8,000 clipped references
whose frames are not shown (XCLIPFRAME 0) took 328 ms and takes 7; GCE over a block of 600 open polylines under the cursor
took 68 ms a snap and takes under 1; an apparent intersection of two objects at different heights drawn early among
100,000 reads two places, not the whole list.

**FIXED.** One object far from the rest no longer slows picking, hover, selection boxes and object snaps: with 100,000
lines in a square 6,320 wide and one point at 1e9, 300 picks took 1,058 ms and now take under 1 ms, as without the point.

**NEW.** Space while a lasso is drawn turns it to the next of Window, Crossing and Fence, as AutoCAD 2021, the command line
saying which.

**FIXED.** 'FILTER at a command's "Select objects:" filters each pick as it is made, not only when Enter ends it.

**FIXED.** TAN or PER clicked at LINE's first point, or at a point of CIRCLE 2P or 3P, takes the object, as AutoCAD 2021's
Deferred Tangent: a click gave the point under the cursor. At the second point it takes the common tangent or perpendicular.
PLINE measures TAN and PER at its start from the last point.

**FIXED.** A typed INT given one object and then another after " and" finds where they would cross run on.

**FIXED.** OSOPTIONS 4 (Options, Ignore dimension extension lines) is obeyed: END takes no origin end of an extension line.

**FIXED.** A raster image is selected by its outline, as AutoCAD 2021: a crossing box, fence or crossing polygon wholly
inside a picture took it (a click already did not).

**CHANGED.** OSOPTIONS starts at 3, AutoCAD's initial value, in place of 7: END takes the origin end of a dimension's
extension line until **Ignore dimension extension lines** is ticked. A value kept in the settings stays.

**FIXED.** LINE after a deferred TAN refuses a second point with no tangent (`No tangent possible`) and asks again, where it
drew from the point picked on the circle; CIRCLE 2P with TAN on two lines says `Diameter can't be tangent to two lines.`;
CIRCLE 3P's TAN touches the object picked, not another one beside it.

**FIXED.** A wipeout is selected by its outline, as AutoCAD 2021: a click inside one took it, and so did a crossing box,
fence or polygon wholly inside it.
**FIXED.** The `<style overrides>` row of the Dimension Style Manager: Modify opens the Override dialog, Delete takes the
overrides away and Rename saves them to a new style, where the three buttons did nothing; the row's menu has AutoCAD's
Save to current style. STYLE Apply with Match orientation
keeps the style's annotative marks, and POLAR and OTRACK switched off stay off at the next start.

**NEW.** Select object in the Field dialog opened from the MTEXT editor or a text edited in place lets an object be clicked
in the drawing, where it could only take one selected before.

**NEW.** Shift held while a command asks for a point turns ORTHO about for as long, as AutoCAD 2021's temporary override;
TEMPOVERRIDES 0 switches it off.

**NEW.** A `.dll`, a `.csproj` or a C# plugin folder dropped on the window is loaded as Load/Unload Applications loads it,
with its question for a file outside the trusted folders, where it said "No association".

**FIXED.** LIST of a long listing opens the text window.

**FIXED.** At a first point, "@100" Tab "50" typed into the fields of dynamic input counted from the origin, not the last
point; "100,50" typed at a second point showed 50 as an angle.

**FIXED.** A pan or zoom with nothing selected rebuilt the Properties panel, 30 to 45 ms a step on a large window; it now
writes the View rows alone.

**FIXED.** Through a viewport of a layout (MSPACE), QSELECT, Find and Replace in the current space, a click in a table
cell, the Block Attribute Manager's count, STATUS and -VIEW Save read the paper instead of model space; -VIEW Save saved a
paper view where AutoCAD saves the viewport's view of model space. Find's Zoom to a hit of model space zooms the viewport,
where it switched to the Model tab.

**FIXED.** A drawing edited while Install and Restart was still checking the downloaded setup is asked about again before the
app leaves; Cancel keeps the app running.

**FIXED.** Plot transparency applied to a layout or saved in a page setup was not written, so a saved drawing and PUBLISH plotted
the sheet opaque. It is kept as AutoCAD keeps it, and read from drawings AutoCAD saved with it; LAYOUT Copy and a layout
taken from a template keep it too.

**FIXED.** A plot upside down on a sheet whose margins differ put the plot off the printable area, cutting part of it.

**FIXED.** A sheet turned on the plotter whose margins differ stands in its layout, and is plotted, by the margins AutoCAD
2021 brings to its left and bottom: the top and left ones at a quarter turn, the right and top at half a turn, the bottom
and right at three quarters. SuperB 305 by 487 with a bottom margin of 4.4 alone, turned a quarter, began its plot 4.4 from
the left edge and now begins at it.

**FIXED.** After SAVEAS a Filename field (and `$(getvar,dwgname)`) still named the file before, in the drawing and in the new file;
a copy (SAVE) and a WBLOCK now name their own file too.

**FIXED.** A field in the words of a block definition was not worked out again on open, save, plot or regen; its inserts
are drawn again, so that the screen and a plot have the new words.

**FIXED.** In the Dimension Style Manager, Modify, Delete and Rename of the `<style overrides>` row did nothing. Modify opens the
overrides in the Override dialog, Delete takes them away and Rename saves them to a new style, made current.

**FIXED.** Apply of the Text Style dialog took "Match text orientation to layout" off an annotative style.

**FIXED.** Polar tracking or object snap tracking switched off with no command run afterwards came back on at the next start.
**CHANGED.** A dimension or a LEADER moved, mirrored or turned without its objects stays tied only where its points still
lie on them, as AutoCAD 2021: a LEADER moved 50 away from its line is untied with `Dimension disassociated.`, one turned
about its arrow stays tied, and UNDO brings the tie back. A dimension copied without its objects is tied to nothing.

**FIXED.** The arrow of a LEADER tied to an object goes with it: a line moved 20 up takes the arrow 20 up, the other
vertices where they were, as AutoCAD 2021.

**FIXED.** EXPLODE and `-INSERT *` keep the dimensions and leaders of a block tied, as AutoCAD 2021: to the pieces of the
block's objects and to the objects of the space their points lie on.

**CHANGED.** A SOLID or gradient hatch whose boundary is opened so that no loop is closed loses its association and stays
as it was, as AutoCAD 2021; a pattern hatch chosen by Select objects now stays associative when its polyline is opened by
PEDIT Open, BREAK or Closed set to No, its loop flagged not closed.

**FIXED.** A table's words raise its rows as AutoCAD 2021 lays them out also where OpenCAD2D did not measure them: 40 M's
in a column of 30 of a style of width factor 0.8 make a row of 9 into 52.5, and tabs and \H codes at an oblique angle
raise theirs. No row is lower than before.

**FIXED.** A table's own lines of a kind of row (the colour, lineweight or showing set for the data rows) are saved on every
row of the kind: a DXF drew them on the first such row only.

**CHANGED.** A MINSERT of a dynamic block is no dynamic block, as AutoCAD 2021: no properties and no grips of its own.

**FIXED.** A dynamic block of a real drawing is set as AutoCAD 2021 sets it (21 of 21 values of a door, 1 before), its
arrays kept when the block is inserted, and a value is set on a mirrored INSERT with its words readable.

**FIXED.** REFCLOSE that saves into a reference of R12 keeps each polyline vertex's layer with the vertex after REVERSE or a
vertex edit (two vertices on one point of a polyline reversed too), and says `The draw order is not saved: a drawing of R12 keeps none.` where DRAWORDER changed it.

**FIXED.** REGION and 3DSOLID objects have extents: FLATTEN puts an INSERT of a flat solid flat as a whole.

**FIXED.** The pictures of dimensions are nearer AutoCAD 2021, line for line (of 2,000 random dimensions, 1,836 now
match within 0.01 mm, 1,254 before). An angular dimension has the definition points of its record on Defpoints; a radius
or diameter dimension at its default place writes group 11 at its words and takes the arrowhead of its chord from DIMBLK2;
words turned to an angle of their own on them are laid out as level ones are; a dimension of a turned UCS is laid out
along its axes; an extension line of a point on the dimension line runs up or left of it; `\X` writes a second line on
radius, diameter and angular dimensions, the words standing on their line or arc (along a line outside the circle, at
their default place, one line above it and one below); an ordinate dimension with a basic box stands its words another gap
off.

**FIXED.** The words of a dimension whose text style has a height of its own are that high, as AutoCAD 2021 writes them: a
style 3 mm high gives words 3 mm high under DIMSCALE 2, not 6 mm or twice DIMTXT, and an annotative dimension takes the
height times its scale (150 mm at 1:50). The jog of DIMJOGLINE is sized by the same height.

**FIXED.** DIMSD1 and DIMSD2 of angular and arc length dimensions follow AutoCAD 2021 where the arrowheads are outside:
one of the two takes its own tail and arrowhead away while the words stand between the extension lines, and takes nothing
where the fit moved the words out (an angle of 4 degrees 10 out with DIMSD1 keeps the second arrowhead only).

**CHANGED.** The arrowheads of AutoCAD's own blocks (`_ArchTick`, `_Dot`, `_Open30`, ...) are INSERTs of those blocks in a
dimension's picture, as AutoCAD 2021 draws them, where they were shapes of lines and polylines.

**FIXED.** A dimension off z = 0 keeps its height in the picture and in groups 10 and 11 when it is drawn again
(-DIMSTYLE Apply, UPDATE, DIMREGEN, TEXTEDIT, grips, a style changed), in a UCS turned about X too.

**CHANGED.** The DIM commands write their words at the DIMTXT of the current dimension style and write no override for
the text height of Global settings, which is now the DIMTXT of the current style of a new drawing made from the built-in
metric template. Drawings that hold the overrides of an earlier version keep them.
**NEW.** Hatches are bounded by a REGION, a WIPEOUT, a level 3DPOLY and (by a pick) XLINEs and RAYs, and keep clear of the
words of a dimension or a multileader, in blocks too, as AutoCAD 2021; BOUNDARY finds areas with the new boundaries too.

**NEW.** A new hatch takes the angle and origin of the current UCS, and HPORIGIN is a point of the UCS, as AutoCAD 2021:
ANSI31 at 0 under a UCS turned 45 runs at 90 degrees of the world. An edit that lays the lines anew (a pattern, scale,
angle or origin changed, MATCHPROP, -HATCHEDIT Properties, ADd or Remove boundaries) turns them to the UCS of that moment.

**FIXED.** STRETCH left a hatch with no association behind; it moves it whole where the window holds the centre of its box.
An associative hatch whose window holds its centre but moves no boundary point moves alone, as AutoCAD 2021. Walls of an
alcove MOVEd or STRETCHed along a longer line cost the hatch its association, which AutoCAD 2021 keeps.

**FIXED.** HATCH made two equal loops, which draw nothing, of the same area picked twice; it says `This area has already been
specified.`, and takes an object selected twice once.

**FIXED.** -HATCHEDIT ADd boundaries, and an island moved out of its hatch or back, left loop type flags AutoCAD 2021 writes
otherwise (a circle added inside is 16, not 1).

**FIXED.** HATCHSETORIGIN moved nothing on screen for an annotative hatch, and Scale or Angle in Properties moved the origin
of an AR-* pattern by minus its base point.

**FIXED.** A TrueType TEXT held by its bottom, and a TrueType or SHX TEXT justified Middle, are drawn where AutoCAD 2021
draws them: the bottom of arial.ttf is its descent, 2.96 of a height of 10, below the baseline (the text was drawn that much
low), and Middle is the middle of the ink of the words ("Hgpx" of arial.ttf has its baseline 3.53 below the point, "HHH" 5).

**FIXED.** A TEXT on a tilted plane is drawn as the plane is seen in plan, turned, squeezed and leaned as it is; on a plane
seen edge on, as a line as long as the text.

**FIXED.** JUSTIFYTEXT Align and Fit go by the ink of the words, as AutoCAD 2021, in TrueType and SHX fonts: "Hgpx " of
arial.ttf 10 high becomes 8.908 high from (101.835, 100.385) to (134.346, 100.385).

**FIXED.** A grip stretch of a long polyline follows the pointer: the preview of a vertex of 100,000 takes 1 ms a move in
place of 350 ms (a polyline with no widths, arcs or dashes made segment by segment).

**FIXED.** The faces of a TrueType collection (`.ttc`) share one copy of the file's bytes in memory.
**FIXED.** `entmod` answers `nil` as AutoCAD 2021 does to a list without its subclass markers that carries xdata beside
groups of its own (SPLINE, LWPOLYLINE, MTEXT and the other kinds after R12), to a plot style (390) so given on the older
kinds, and to a DIMENSION list with a marker twice; a TEXT's obliquing is brought into one turn by `entmake` and `entmod`.

**FIXED.** The Modify Table Style dialog and the Table Cell tab show a colour that is not in their list, a true colour as
`10,20,30` or an index as `Color 42`, where the box was blank or showed another colour.

**NEW.** `(getvar "MILLISECS")`, the milliseconds since Windows started, as AutoCAD 2021.

**FIXED.** `entget` of a whole ellipse made by `entmake` lists its normal and parameters (210, 41, 42), as AutoCAD 2021.

**FIXED.** The MCP `undo` tool and the Remote `Undo` call (Python's too) stop at the start of a group that UNDO BEgin left
open, as U and AutoCAD 2021 do: they took back what stood before it.

**FIXED.** A command refused as it starts (`** Command not allowed in Model Tab **`) leaves REDO able to bring back what U
took, as AutoCAD 2021: it forgot it.

**FIXED.** A dimensional constraint takes a distance of 0 (a line becomes a point, laid along X when an aligned one is given a length again) and a radius or diameter below 0 (-5 is 5)
as AutoCAD 2021, where they were refused, and a parameter renamed only in case (`MARK` to `Mark`) is renamed beside an
attribute of its name.

**FIXED.** `entmod` of group 67 keeps the entity's handle, as AutoCAD 2021: dimensions, arrays and paths stay tied to it
(it got a new handle), and the constraints and their dimensions stay in the first space.

**FIXED.** CHSPACE scales associative arrays as SCALE does and unties a dimension parted from what it measures (`Dimension
disassociated.`), and -ARRAY ties the copy of a dimension to the copies of what it measures, as AutoCAD 2021.

**FIXED.** COPY of an associative array with an item moved on its own makes an array with the item moved (it made a plain
block reference), and UNDO of a redefined block no longer leaves its hatches read anew on the next move.

**FIXED.** Two columns named Width and one named `Width (2)` of a block properties table each keep their own default.

**CHANGED.** The Property Lookup Table of 200 rows opens in 0.33 s instead of 0.70 s after the first time.

**FIXED.** REFEDIT of an external reference inserted scaled saves a table of its file with the cells and margins it had:
opened at a scale of 2 it was written with text heights, row heights and margins of its own.

**CHANGED.** COPY and ERASE of thousands of associative arrays are many times faster: with 4,000 arrays COPY took 21 s and
takes 3 s (path arrays copied with their paths, 107 s and 26 s), and ERASE of their paths 37 s and 2 s.

**FIXED.** BURST brings a block's constraints into the drawing as EXPLODE does, also where the block has attributes, and
XBIND brings the constraints of the blocks it binds with their parameters, as AutoCAD 2021's XBIND.

**CHANGED.** A change of LUNITS, LUPREC, AUNITS or AUPREC writes the words of the constraint dimensions again
(`d1=50.5000` becomes `d1=50.50` with LUPREC 2), as AutoCAD 2021. DIMZIN alone rewrites nothing until then, as there.

**FIXED.** WBLOCK and -WBLOCK write the parameters the constraints' expressions read into the file, as AutoCAD 2021: with
d1 = Wide*8 the file has Wide. It had the value alone (d1 = 56).

**FIXED.** CENTERMARK and CENTERLINE in a drawing of R2010 write their associative edges as AutoCAD 2021 reads them; a
DXF saved with center marks in it was discarded on opening (`Premature end of object`). A drawing of R2010 saved with
those edges, or with an array along an arc or an ellipse written by an older version, is put right when it is opened.
**FIXED.** FLATTEN took apart a tilted block reference whose block holds a solid or another object an explode would lose,
and so lost it; the reference is left as it is and said, as EXPLODE does.

**FIXED.** A TEXT or attribute definition justified Aligned or Fit is no longer made annotative (CHPROP, the Properties
palette, TEXT in an annotative style, vla-put-Alignment on an annotative one), as AutoCAD 2021 has no such object.
-HATCHEDIT ANnotative now scales a hatch whose pattern is in no file.
With its Annotative mode on, -ATTDEF makes a definition asked to be Fit or Aligned an annotative Left one, level at the
first point, as AutoCAD 2021, where it made a plain Fit or Aligned one.

**FIXED.** A layer state AutoCAD saved in a drawing of named plot styles, which holds each layer's style by its handle,
restored and exported without the plot styles.

**FIXED.** The MCP server's `edit_viewport` and `set_viewport_scale` left a viewport at the annotation scale of its old
scale; it takes that of the new one.

**FIXED.** The footer of the Dimension Style Manager counted a child style (`ISO-25$0`) as a
style of its own.

**FIXED.** `Associative = No` on a hatch that is not, and `Closed = No` on a spline that cannot be opened, left an undo
step that changed nothing. A grip taken while a line of AutoLISP waited at `(_>` dropped the line without a word; it is
cancelled, `*Cancel*` written.

**FIXED.** EXPLODE of a mirrored INSERT wrote a TEXT held on the left of its baseline backwards.

**FIXED.** The attributes of an INSERT placed or synced (ATTSYNC) with a negative factor are readable and stand on their
mirrored points, as AutoCAD 2021 places them, where they read backwards.

**FIXED.** COPY, MIRROR and ARRAY dropped the field of a text, an attribute definition or a block's attribute, and INSERT
that of an attribute definition whose default was taken. A field of a copy that reads an object copied with it reads the
copy of that object, as AutoCAD 2021: the label of a room copied with the room shows the copy's area.

**FIXED.** A horizontal, vertical, parallel, perpendicular or collinear constraint on an ellipse was written on the ellipse
itself, and AutoCAD 2021 then dropped every constraint of the DXF. It is written on the major axis, as AutoCAD writes it;
one AutoCAD made on the minor axis is kept and not worked out.

**FIXED.** REFEDIT of a leader picked without its note lost the leader's link to the note when the edit was saved.

**FIXED.** `entdel` twice of a LEADER brought a second copy of its note; the leader is back on the note that stands. The
frame polyline of a framed MTEXT in a drawing older than R2018 is no longer met by `entnext` and `entlast`, counted by
data extraction or written by the JSON export.

**CHANGED.** EXPLODE called by `command` takes one object, as AutoCAD 2021: `(command "_.EXPLODE" e)` needs no further
Enter, and of a selection set the last member alone is exploded. **NEW.** The variable QAFLAGS; with 1, a routine's EXPLODE
gathers objects until `""`, as before.

**NEW.** The MCP server's `open_drawing` answers `notRead`, and a Remote drawing has `ReadLosses`: what of the file could
not be read, which saving the drawing over it loses.

**CHANGED.** PSOUT defines the outline of a letter once and places it where it stands: a drawing of thousands of
Vietnamese texts gives an EPS of some megabytes, not a hundred.

**FIXED.** A save of the settings keeps the keys a newer version wrote, a trusted folder written as one `%NAME%` that
holds two folders stays written so, and a tenth damaged settings file replaces the oldest `.bad` copy, not the newest.

**CHANGED.** A drawing whose file is of the other kind than Options' "Save as" (a DXF under a DWG type, the type a new
installation holds, or a DWG under a DXF type) is saved by name as AutoCAD 2021 saves it: typed SAVE offers the name with
that extension, SAVEAS offers that type for a DWG too, and QSAVE with FILEDIA 0 or from a script or a routine asks the
format. Ctrl+S with FILEDIA 1 writes the drawing's own file as before.

**NEW.** BCPARAMETER and -BCPARAMETER convert dimensional constraints into constraint parameters (`Select dimensional
constraints to convert:`), with their names, values and one grip, and take the middle of an arc and the middle or the
centre of a polyline's segment as points.

**NEW.** In the Block Editor a dimensional constraint made before the block had parameters takes a new value or name from
-PARAMETERS and the Parameters Manager, and their Delete, ERASE or DELCONSTRAINT takes it out.

**FIXED.** A distance constraint given a negative value keeps its side, as AutoCAD 2021: `d1` of a line from (0, 0) to
(100, 0) set to -5 ends at (5, 0) and reads `d1=-5`. It turned the line the other way.

**FIXED.** `edit_dynamic_block` and `make_dynamic_block` draw the constraint dimensions again after they move the
geometry, and `edit_dynamic_block` renames a user parameter of a constant value (it was refused) without giving it the
tag of an attribute of the block.

**FIXED.** A name or a value BCPARAMETER refuses is asked again instead of ending the command and losing the picks, and a
user parameter no longer takes the name of an attribute of the block.

**CHANGED.** After an edit in the Block Editor the block is solved by GeometryHelper's `SolveConstraints`, which replaces
the copy of it the app held.

**FIXED.** A user parameter changed in BEDIT (`-PARAMETERS Edit`, the Parameters Manager, LISP) or renamed moves what it
drives and rewrites the constraint dimensions: a line of 56 given `wide=64` is 64 long and reads `64`. It stayed 56, and a
block with no constraint parameter refused the change.

**FIXED.** EXPLODE of a constrained block, a constraint made in model space and a value changed write a constraint's value
as AutoCAD 2021: a length by LUNITS, LUPREC and DIMZIN (`56.0000`, `56`, `.75`, `4'-8"`), an angle by AUNITS, AUPREC and
DIMZIN (30 degrees at AUPREC 2 is `30.00`, at DIMZIN 8 `30`). They wrote the places of the dimension style.

**FIXED.** BLOCK of constrained objects leaves no unused `*D` block behind for each constraint dimension.

**FIXED.** An angular constraint parameter with a list or steps of values is defined by the MCP server's
`define_dynamic_block` as `get_block` reads it; it said `A value set of an angle cannot be written yet.` Properties in
BEDIT gives it the Value set rows too (`Angle type` None, List or Increment, the values in degrees).

**FIXED.** Table styles keep their true colours and book colours: TABLESTYLE, its dialog, MCP and LISP refused any change to
a style that had one, and a change of margins wrote over the margins of kinds of rows that have their own. A cell's fill and
borders take true colours. In a drawing of AutoCAD 2000, which has none, a true colour typed or pasted becomes the nearest
index colour.

**FIXED.** A table copied by SCALE with Copy, or exploded out of a scaled path array, has its margins scaled as SCALE scales
them: 3 by 2 is 6, it stayed 3.

**FIXED.** A table's rows and columns are sized by the margins each cell is drawn with, so that a kind of row whose table
style gives it margins of its own (data rows of 2.5 by 4 under a title of 1 by 0.8) is as high as AutoCAD 2021 draws it.

**FIXED.** NCOPY of a table out of an insert scales its words as its rows are scaled and leaves its margins, as AutoCAD
2021: out of an insert at 1 by 3 a title of 6 is 18, it stayed 6. A row its words no longer fit is raised.

**FIXED.** A word too long for its cell, broken between its letters, raises its row as AutoCAD 2021 does (40 M's 4.5 high
in a column of 30 with margins of 1.5 make a row of 60, it stayed 9), and words turned a quarter in their cell no longer
raise it when the table is edited. The editor of a cell is as wide as the cell less the cell's own margins.

**FIXED.** With the GeometryHelper of this release, more of what AutoCAD 2021 does is done:

- INSERT of a file with `*` keeps the drawing's value of a user variable of the same name and brings the other value under
  a name of its own (`wide` as `wide1`), with no message, as AutoCAD.
- A dynamic block brought into a drawing of AutoCAD 2000 to 2007 stays dynamic, where it came as a static copy.
- A leader tied to an object stays tied to it when the two are pasted from the clipboard, at the new place, or made into a
  block or written by WBLOCK.
- 2D constraints on ellipses are kept in a DWG.

**FIXED.** A table that nothing was edited in comes back from REFEDIT of a scaled reference with the text heights it took
from its style, not with heights of its own.

**FIXED.** BLOCK of constrained objects keeps the expressions of their lengths and brings the parameters they read, and
the block shows a length as its value alone; EXPLODE shows it by CONSTRAINTNAMEFORMAT again (`d1=wide*8`), as AutoCAD 2021.

**FIXED.** Tables are drawn with the double lines, linetypes, margins and turned words of AutoCAD 2021, and a DXF or DWG
saved here keeps a table style's double lines: AutoCAD drew 11 lines of 28 of such a table.

**FIXED.** More properties of dynamic blocks are set as AutoCAD 2021 sets them, those that turn or scale other parameters
too: 370 of 580 values tried on 48 real drawings, 194 before; most of the rest are refused by name. RESETBLOCK puts locked
attributes back at their places in the block.

**CHANGED.** ERASE of the path of an associative path array leaves the array an array that keeps the curve and no path, as
AutoCAD 2021 does; it became a plain block reference.

**FIXED.** REFCLOSE leaves no unused `*U` blocks behind: a session on a block that holds arrays left two for each array. A
table of a reference scaled has its words scaled in the working set of REFEDIT, and back on Save.

**FIXED.** AutoCAD 2021 opens a drawing of R2010 that holds an associative array along an arc, a circle, an ellipse or a
polyline with arcs; it said `Premature end of object` and read nothing.

**FIXED.** An array that keeps its curve and no path is written again along the curve where it was: along an elliptic arc its
items moved to other places of the ellipse, and along a polyline drawn from below (normal -Z) they were mirrored.

**FIXED.** Writing a space's constraints takes time that grows with their number, not with its square: EXPLODE of 2,000
references of a constrained block takes about 3 seconds instead of 4.6 to 7.5, and a second EXPLODE of 1,000 into a space that has
1,000 takes 2.2 seconds instead of 5.5.

**CHANGED.** U, `UNDO <N>`, `UNDO Back` and Ctrl+Z stop at the start of a group `UNDO BEgin` left open and write `Start of
Group encountered.` and `Must enter UNDO END to go back further.`, as AutoCAD 2021 does; they took back what was made before
the group. `BEgin` and `End` with nothing between them are a step (`GROUP`), REDO of a group brings it without the steps U
had taken from it, and `UNDOMARKS` does not count marks set in an open group. Programs that undo over the remote server,
Python or MCP are not stopped, nor is U under `UNDO Control One`, which offers no End.

**NEW.** `entmake` and `entmakex` make a page setup (`PLOTSETTINGS`) and a book colour (`DBCOLOR`), which `dictadd` puts in
`ACAD_PLOTSETTINGS` and `ACAD_COLOR`; they were `nil`. A new drawing has the two dictionaries, as AutoCAD's has.

**CHANGED.** `entmod` answers `nil` where AutoCAD 2021 does: any list of a VIEWPORT; the marker `(100 . "AcDbEntity")` alone
on an MLINE, HATCH, REGION, BODY, mesh, light, table, attribute or attribute definition; a group of their own without its
marker on the first seven (only the groups every entity has, but `440`, and xdata are taken), and `41`, `42`, `44`,
`45`, `71`, `72` or `280` so on a DIMENSION. A whole list keeps an
attribute's angle of more than a turn.

**FIXED.** `UNDO Back` inside one AutoLISP routine no longer takes back what the routine made before `UNDO Mark`: after
`entmake`, `(command "_.UNDO" "_M")`, `entmake` and `(command "_.UNDO" "_B")` the first object stays. `UNDO BEgin` and
`vla-StartUndoMark` part what follows from what came before, also after U has gone back to the start of a group still open.
One U takes a change forms made right after a mark together with the mark, unless `UNDO BEgin` stands between them, and a
mark set inside a group is gone with `UNDO End`, as AutoCAD 2021 does.

**CHANGED.** `entmod` of a list of common properties alone, without `(100 . "AcDbEntity")`, changes nothing on an
LWPOLYLINE, MTEXT, SPLINE, MULTILEADER, table and the other kinds that came after R12, as in AutoCAD 2021.

**CHANGED.** `entmake` makes an ELLIPSE whose `41` or `42` lies outside 0 to 2 pi, as AutoCAD 2021 does: the start is kept
and the end brought to within one turn above it, and an arc of no sweep is `nil`.

**FIXED.** `entmake` and `entmod` wrap the rotation of a TEXT, MTEXT, attribute, INSERT or POINT into one turn and keep
only flags 1 and 128 of an LWPOLYLINE; `entget` lists a MULTILEADER's leader line settings (and `270` to `295` of one
read from a drawing older than R2010) and a table's block reference groups, as AutoCAD 2021 does.

**FIXED.** A DWG of AutoCAD 2000 opens with the true colours, colour book names, gradients and MTEXT background masks AutoCAD 2021 keeps in it as data, and saves them so again; it opened with the nearest index colours and solid fills. Layers of such a drawing take true colours, by hand, from a layer state, a layer translation, DesignCenter or a reference, and for one viewport. A drawing opened from a DXF of AutoCAD 2000 still takes index colours only.

**FIXED.** EXPLODE of a block, and INSERT with `*`, bring the block's 2D constraints into the drawing as AutoCAD 2021 does; they were dropped. A reference turned by other than a multiple of 90 degrees still leaves out its horizontal and vertical ones. A dynamic block with constraint parameters brings its geometric ones.

**FIXED.** 2D constraints made in AutoCAD under a turned UCS, or by exploding a turned block, are read in the drawing's axes: a vertical line read as Horizontal, which the next edit would have turned flat, distances were refused as slanting, and a horizontal or vertical distance could be measured to the far side, moving the line it measured. Those that slant in the drawing's axes are kept and not worked out.

**FIXED.** SCALE and ALIGN of an associative array scale its spacings, radius and source objects as AutoCAD 2021 does, and leave its INSERT unscaled; a path array scaled with its path, or copied by SCALE with Copy, stays tied to it, where it lost it.

**FIXED.** REFEDIT of a block keeps its associative arrays, dimensions and hatches tied while it is edited and after it is saved: an array in the working set was a plain block reference, and a dimension or hatch of the block was left tied to nothing by a save.

**FIXED.** In a drawing opened from a DXF of AutoCAD 2000, the mask behind an MTEXT is set off in Properties, and MATCHPROP
changes or takes it off too, and gives a text without one a new one, as Properties, TEXTEDIT and MTEXT do.
A layout of a template or of another drawing, with a layer's colour, transparency or plot style set for a viewport, is now
copied into a drawing that cannot keep it: the colour as the nearest of the index, the transparency (none in AutoCAD 2000)
and the plot style (none in a drawing plotted by colour) left out.

**FIXED.** True colours and colour book names of table cells and table styles are kept in a DWG of every version; they were lost on saving.

**FIXED.** Drawings with an empty 3D solid, or with a constraint dimension in a block, open in AutoCAD 2021 after being saved here in an older version; AutoCAD refused some of these files. An empty solid an older version cannot hold is left out, and the command line says so.

**FIXED.** A multiline attribute moved, copied, turned or saved in an older version stands where AutoCAD 2021 puts it, and keeps its position lock and width factor. A multileader keeps its setting to extend the leader to the text.

**FIXED.** A SOLID or gradient hatch whose loops are all open draws and plots nothing, as AutoCAD 2021; it was filled as if the lines closed.

**FIXED.** 2D constraints go with the objects copied: BLOCK, PASTECLIP, PASTEBLOCK, PASTEORIG, WBLOCK and INSERT of a file, as in AutoCAD 2021, and BSAVEAS, a block taken from another drawing and `entmod` to another space bring them with their constraint dimensions, and UNDO takes them back. A line with a horizontal constraint and a length d1, pasted beside itself, has both, the length named d2; they were left behind. A block defined again, by BLOCK or `-INSERT name=file`, holds those of its new objects.

**FIXED.** REFEDIT of an external reference keeps the 2D constraints of the file, also where only some of the constrained objects are edited, under the names and expressions they had; a save took them all out. A reference whose lengths are dynamic, as they are made, can be edited: it was refused.

**FIXED.** AutoCAD 2021 opens the DXF of a drawing with a dynamic constraint dimension in a block; it discarded the file with `Invalid Block Name:*D2`.

**FIXED.** 2D constraints of a drawing of AutoCAD 2010 are read, and written as that version holds them: they were refused as of an older layout, and AutoCAD 2021 discarded a DXF of that version the app had put constraints in.

**FIXED.** Changing a constraint of a drawing in which AutoCAD had erased one no longer loses them all.

**FIXED.** Dynamic blocks of a drawing saved in AutoCAD 2000 to 2007 are dynamic blocks again, under their own names, in the app, Python and MCP: they were plain blocks named `*U1`. Saved in such a version, the drawing keeps them as AutoCAD 2021 does. A property whose name ends in a space, as `Width `, is listed as AutoCAD lists it and is set by its name with or without the space.

**FIXED.** In a dynamic block, an associative hatch follows its boundary when a stretch or a move reshapes it, an arc of a polyline stretched by one end keeps its height, and a visibility state that a table of sizes chooses changes with the sizes, all as in AutoCAD 2021. What cannot be worked out is refused with a message, not drawn wrong.

- **FIXED.** The view the MCP server keeps for a deleted layout is dropped, not given to the sheet that takes its place.
- **FIXED.** A text style that names a font file bolder or more slanted than the style asks is drawn by that file: `seguisb.ttf` was drawn as Segoe UI Regular, `arialbd.ttf` as Arial.
- **FIXED.** A drawing canvas whose window ended without being unloaded is no longer held for good by the cache of image pictures.
- **FIXED.** ZOOM Object, a new viewport of MVIEW and of a new layout, and the paper of a layout with no page setup take a text by its letters, as ZOOM Extents does, not by a guess of 0.6 of its height a letter.
- **FIXED.** A plot of the Extents takes the objects of layers that are off, as AutoCAD 2021's does: a line 100 to the right of the rest on an off layer widens the plot area to it, though it is not printed. Frozen layers stay out.
- **FIXED.** A Check for Updates or Download from Share window that grew while the app was minimised is put in the middle again as the app is restored.
- **FIXED.** CLEANSCREENON (Ctrl+0) hides a docked Layer Properties Manager too, as it does the other docked palettes, and CLEANSCREENOFF shows it again; a floating one stays.
- **NEW.** BCPARAMETER and -BCPARAMETER make constraint parameters in the Block Editor, as AutoCAD 2021: horizontal, vertical, aligned, angular, radial and diameter, or Linear, which takes horizontal or vertical from where the line stands. A plate of 100 by 50 whose sides are held level and upright, given `Width=150`, is 150 wide, and each block reference has the property `Width` in Properties, with its grip and value set. The Block Editor tab has a Parameter Constraint menu and the Authoring Palettes a Constraints tab. Geometry moved, stretched, trimmed, exploded or erased afterwards takes its constraints and parameters with it, in the Block Editor and by REFEDIT. Convert answers that nothing can be converted yet.
- **NEW.** The `fx` button of the Block Properties Table makes a user parameter (name, value or expression, type, Display in Properties palette) and its column; constraint parameters and user parameters are columns that Add properties offers, and their cells are typed over. A name or value refused leaves the window and what was made in it as they were.
- **FIXED.** Redefining a dynamic block with -BLOCK left its parameters and constraints on objects that were gone; the block is a plain one now, as AutoCAD 2021 makes it.
- **FIXED.** Moving one line of a rectangle held by a dimensional constraint could answer that the constraints cannot be satisfied.
- **NEW.** MCP `define_dynamic_block` takes `constraints`, `constraintParameters` and `userParameters`, `edit_dynamic_block` adds, changes and removes them, and `get_block` gives them back as they are taken.
- **CHANGED.** In the Block Editor a block that has constraint or user parameters takes the geometric constraint commands one constraint at a time and refuses the dimensional ones; a parameter made by New in the Parameters Manager is a user parameter of the block.
- **NEW.** `entmake` makes attributes and attribute definitions of several lines (the `101` "Embedded Object" part of their list), and `entmod` changes their lines as AutoCAD 2021 does: a new point, height, style, angle, plane or justification of the attribute goes into them.
- **NEW.** `entmake` makes a `BODY` and a `3DSOLID` from the list `entget` gives, and `entget` lists the lines of their solid in drawings of R2013 and later.
- **FIXED.** `entmake` and `entmod` of a `REGION`, `BODY` or `3DSOLID` whose lines are cut short or damaged answer `nil`: AutoCAD 2021 did not open a DWG with such a solid. `entmod` gives a solid other lines in drawings of R2013 and later too, where it answered as if it had and changed nothing.
- **FIXED.** `entdel` of an object put in a dictionary under two names takes it out of both.
- **FIXED.** `entget` of a multiline attribute made by the commands lists the `71`, `72` and `11` of its lines after the lock of the position and the whole embedded object, with the measured `42` and `43`.
- **NEW.** `entmake` and `entmakex` make multileader styles and table styles, so a routine can copy one with `dictsearch`, change it and put it in its dictionary with `dictadd`; groups left out get the values AutoCAD 2021 gives them.
- **FIXED.** A dimension on a point inside a block reference, nested ones too, is tied to it as AutoCAD 2021 ties it and follows the reference, a change of a dynamic block and an edit of the block; it had no tie. DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER, DIMANGULAR and DIMREASSOCIATE do, in DXF and DWG.
- **FIXED.** REFEDIT of a dynamic block reference whose values are changed opens the block's definition; it said `** Cannot REFEDIT anonymous block **`. Saving works the references out again, each with its values.
- **CHANGED.** HATCH of a block reference selected keeps the block's open lines, each a loop flagged not closed, and joins none into a closed loop, as AutoCAD 2021 stores it. SOLID and a gradient fill the closed loops alone and are refused where there is none; a pattern is cut at the loose lines as AutoCAD cuts it (a title block of 400 by 200 with three lines, ANSI31 with 5 between its lines: 13,104 of lines in all, both) and is refused for one open line or arc by itself; a hatch with an open loop has no area; `recreate Boundary` and HATCHGENERATEBOUNDARY make an open polyline of an open loop.
- **FIXED.** A full turn shows as `360` or `400g` in AUNITS 1 and 2, not nought, in a lookup table and a block properties table; an angle of a dynamic block is shown and typed in Properties in AUNITS, from ANGBASE and the way of ANGDIR or with its own mark (`100g`), and the distances of its grip list in LUNITS.
- **FIXED.** A row the block properties table has not is refused in words that say how many it has; two columns of one name each keep their own default (`unmatched` names the second `Width (2)`); BTABLE in a drawing older than AutoCAD 2010 is refused before anything is asked.
- **NEW.** 3DSOLIDs, BODYs and plane, NURBS, extruded, revolved, lofted and swept surfaces are drawn, selected, snapped and plotted as AutoCAD 2021 does in 2D Wireframe: edges and `ISOLINES` lines, in model space, blocks, layouts, plots, PDF and pictures. A click or a crossing inside a face takes nothing, and object snap takes the edges, the apex of a cone and, on a sphere or a torus, its centre. ZOOM Extents, `EXTMIN` and `EXTMAX`, plot Extents and Properties take them in; they have AutoCAD's grips, and STRETCH moves the whole of one with any of its points in the window. `ISOLINES` and `DISPSILH` are variables (silhouettes are not drawn), and LIST and Properties say their box.
- **NEW.** A drawing with solids and surfaces saved as another version keeps them, where most were left out: 20 solids of an R2000 drawing are all in its R2018 DWG (4 before), 18 of 20 the other way (2 before), as AutoCAD 2021 opens them with AUDIT 0; what is left out is named. `ISOLINES` of a DWG is read and saved (12 opened as 4).
- **NEW.** An associative array stays one when it goes to another drawing: PASTECLIP, PASTEBLOCK and PASTEORIG, INSERT of a file, XREF Bind, WBLOCK and REFEDIT of a reference bring it as AutoCAD 2021 does, ARRAYEDIT changes it there, and UNDO gives the drawing back as it was. A pasted path array follows its pasted path.
- **FIXED.** A path array copied together with its path by COPY, ROTATE with Copy, MIRROR or -ARRAY is tied to the copy of the path, as AutoCAD 2021's is.
- **FIXED.** A path array turned or mirrored with its path stays tied to it, and one moved, turned or scaled without it stays an array without a path; both became plain blocks. An array that AutoCAD 2021 turned or mirrored with its path is edited on the path where it is, not beside it, and starts from the same end.
- **FIXED.** BLOCK and LAYOUT Copy keep associative arrays, tied to their paths where these go along, as AutoCAD 2021 does, and so does BSAVEAS; a block defined again leaves no record of the arrays it held.
- **FIXED.** ARRAYEDIT Base point of a path array copied without its path takes the point where the copy stands, and REPlace of a turned one draws the objects as they lie. A path array on an arc or a circle of a DXF of AutoCAD 2010 is read without its path too.
- **FIXED.** REFCLOSE Save of a block that holds an associative array keeps it an array and leaves no record of the old one behind; a reference edited and saved, or discarded, leaves none either. A path moved during the edit takes the items along, an array moved without its path leaves it, and an array made during the edit goes into the block as one.
- **FIXED.** COPYCLIP, WBLOCK, REFEDIT and LAYOUT Template say which arrays came as plain blocks.
- **CHANGED.** What a DWG leaves out is said as "Left out of the DWG: RASTERVARIABLES 1.", without the words "not written yet": the list also names what the version of the file cannot hold.
- **FIXED.** An associative hatch of a dynamic block reference reads its loops anew after a flip, a stretch or another value of the block, as AutoCAD 2021's does. It was moved as the INSERT moved: a Door flipped about a 750 opening took its hatch 750 along, and a stretch left the hatch where it was. A point picked in one of two rooms keeps its room, whichever is the larger, or takes the nearest where it lies in none; an island stays one, and comes back after a visibility state that closes nothing.
- **FIXED.** A hatch AutoCAD made of a block reference of several closed objects follows it whole, moved or changed: AutoCAD names the INSERT with the first loop alone, and the others stayed behind.
- **FIXED.** A grip of a dynamic block reference that a flip has moved in place sets its distance on the mirrored side; on a reference a flip has moved off its point, a drag of any grip but the flip grip is refused on the command line.
- **CHANGED.** A property that a block properties table to match holds, in a column that repeats a value, reads read only and is refused in Properties and by MCP `set_dynamic_property` with the reason, as AutoCAD 2021 greys it; ActiveX `vla-put-Value` sets it, as AutoCAD 2021's does, and MCP `test_block` still lists its value.
- **FIXED.** The list at a block table grip takes the row chosen by its place, not its text (rows of 200.00001 and 200.00002 both read `200.0000`, and the third chose the second), and writes angles in the drawing's angular units, not in radians.
- **FIXED.** 3DSOLIDs, BODYs, REGIONs and plane and NURBS surfaces go with MOVE, COPY, ROTATE, SCALE, MIRROR, MIRROR3D, ALIGN, the arrays, STRETCH, BLOCK, WBLOCK, REFEDIT, EXPLODE, BURST, the pastes, CHSPACE and NCOPY as in AutoCAD 2021. Before, one solid in the selection made MOVE, COPY and a paste fail whole, and BLOCK and WBLOCK left the solid where it stood. What still cannot go (an extruded, revolved, lofted or swept surface, a solid with no data of its shape) is left as it is, the rest done, and said: "1 object cannot be moved (EXTRUDEDSURFACE 1): it is left as it is."
- **FIXED.** No solid or surface is erased where its copy was not made: CUTCLIP leaves in the drawing what no paste could move, WBLOCK with Delete what the DWG does not hold, and REFCLOSE keeps an extruded surface in the block or in the file of a reference at (0, 0).
- **FIXED.** WBLOCK of objects or a block with a solid or surface that the file's version cannot hold writes the rest and says what it leaves out; one such solid made it write no file. Delete keeps in the drawing every object the file does not hold whole, a reference of a block with such a solid in it too: that one was erased.
- **NEW.** INSERT of a file, a reference bound (XREF Bind) and a paste say on the command line what they leave out: a solid or surface the drawing's version cannot hold ("Left out of the copy, having no ACIS data to give AC1032: 3DSOLID 1."). The rest is copied. PASTECLIP of a selection that holds such a solid pastes the rest and says so, and a block defined again from a file leaves it out too.
- **NEW.** AutoLISP `entmake` and `entmakex` make ARC_DIMENSION and LARGE_RADIAL_DIMENSION, from the list `entget` gives or from the points alone, as AutoCAD 2021 does.
- **FIXED.** AutoLISP takes a real where a group holds a 32-bit integer, cut towards nought (`(90 . 2.0)`), answers `nil` to an `entmod` of an MLINE whose element data do not fit its counts (saved, such a drawing could crash AutoCAD), and lists no proxy graphics in `entget`. It keeps the low 24 bits of a colour (`(420 . -5)` is `16777211`), answers `nil` to a negative number of vertices of an LWPOLYLINE, and gives a jogged radius dimension made by `entmake` its own type (`70`).
- **FIXED.** A dimension whose picture came without flag 32 of group 70 is moved and rotated with its picture, as AutoCAD 2021 moves it.
- **FIXED.** Of the group 70 AutoLISP `entmod` is given for a dimension the app keeps, as AutoCAD 2021 does, only whether the words were put by hand (128) and the axis of an ordinate (64): `(70 . 1)` for a linear dimension lists `(70 . 32)`. It was written as given, and without the 32 MOVE left the picture behind.
- **FIXED.** A dimension that a file holds with no picture is drawn as the drawing opens, as AutoCAD 2021 draws it: one whose record names no block or a block that is not there, and in a DXF one with an empty block and no dimension style, or a 3-point angular one with an empty block. It showed nothing until it was edited. The drawing is not marked changed and there is nothing to undo. As in AutoCAD, any other empty block is the picture, and a dimension inside a block definition or an external reference is drawn once it is exploded into a space. A DXF saved from such a drawing names the new blocks, so AutoCAD opens it.
- **NEW.** BTABLE in the Block Editor makes and changes the Block Properties Table, as AutoCAD 2021: the location and number of grips, then the window with its columns (parameter properties and attribute definitions), rows typed or pasted, sorted and reordered, default values, `Block properties must match a row in the table` and Audit. A block reference then offers each row by its grip and as `Block Table1` in Properties. MCP `define_dynamic_block` and `edit_dynamic_block` take a table as `get_block` gives it. New user parameters (fx), expressions in cells and a table with no grip are not offered yet.
- **FIXED.** Solids, regions and surfaces keep their shape when a block that holds them is inserted, bound or pasted into another drawing. Before, one inside a block lost its data without a word.
- **FIXED.** Drawings of R12 (GeometryHelper 011df22b): a save as R12 keeps the dimension style of a dimension, the view, twist and hidden plot of a viewport, and is no longer discarded by AutoCAD 2021 for a second block `$MODEL_SPACE`; an R12 drawing saved as DWG keeps the views of its viewports, and one that is off stays off.
- **FIXED.** MATCHPROP from a viewport whose shade plot and flag of hidden lines disagree, as other programs write them, copies the shade plot.
- **NEW.** AutoLISP `entmake` and `entmakex` make MLINE, WIPEOUT, TOLERANCE, MULTILEADER, IMAGE (and its IMAGEDEF), ACAD_TABLE and REGION from the list `entget` gives, where they answered `nil`: `(entmake (entget x))` copies them, as AutoCAD 2021 does. `entget` gives the third coordinate of the pixel and clip points of an IMAGE, a WIPEOUT and an IMAGEDEF, and the `210` and `11` of a TOLERANCE, as AutoCAD 2021 (`docs/presenter/lisp.md`). What a short list leaves out is filled in, a table made by hand is drawn, and `entget` lists the solid's lines of a region of a drawing of AC1027 or later, so it copies too. A list that cannot be made gives `nil` and leaves the drawing as it was: a WIPEOUT of no boundary (AutoCAD 2021 makes it, then crashes opening the file), a MULTILEADER without its content, a table with uneven rows, a MLINE whose element data does not fit its counts.
- **FIXED.** AutoLISP `entmod` no longer makes a drawing that AutoCAD 2021 refuses to open. `(entmod (entget e))` of an attribute definition or an attribute, with or without extended data added, wrote the text groups (50, 41, 51, 7 ...) after its subclass ("Unexpected DXF group code: 50"). A group `entget` filled in by default is now not written when the list gives it back, a group the entity has none of goes into its subclass, `(reverse (entget e))` is read back to front, a polyline given its points and no bulges loses them, `entget` no longer lists what an MTEXT of R2018 embeds for its columns (`101`), and `entmod` gives `nil` for a spline of control points whose knots fall.
- **FIXED.** AutoLISP `entmake` of a HATCH list sorted by code is `nil`, as in AutoCAD, where it made a drawing AutoCAD refuses.
- **FIXED.** AutoLISP `entget` of the vertices of a heavy polyline that have no group 70 of their own read the whole polyline for each one: a pass of `entget` and `entmod` over 4 000 such vertices took 43 s, now 1 s.
- **NEW.** BCONSTRUCTION in the Block Editor, as AutoCAD 2021: construction geometry is drawn grey and dashed in the editor and by no block reference, and is kept in DXF and DWG as AutoCAD keeps it. Blocks AutoCAD saved with construction geometry show it so in the editor.
- **NEW.** Lookup in the Block Editor: BPARAMETER looKup, BACTION Lookup and BLOOKUPTABLE with the Property Lookup Table and Add Parameter Properties. A cell takes a value or a list such as `1200, 1300`, that of a flip or a visibility state is chosen from a list; a range is refused, as AutoCAD 2021 cannot read such a table back. Audit and OK keep a table with a visibility state the block does not have, or with no lookup property, from being saved. A visibility state renamed is renamed in the tables; a row that names a deleted state keeps the state shown.
- **NEW.** BGRIPSET (the number of grips of a parameter, Reposition) and BCYCLEORDER (the Insertion Cycling Order dialog).
- **CHANGED.** MCP `get_block` gives the cells of a lookup table as `edit_dynamic_block` takes them back: an angle in degrees where it gave radians, a flip as `Flipped` or `Not flipped` where it gave 1 or 0, `89.00000000000000` as `89` and a list as `1200, 1300`. A parameter that takes grips and has none gives `grips: 0`, where it was left out.

- **NEW.** MCP: `define_dynamic_block` takes a flip or a visibility state as an input of a lookup, and it and `edit_dynamic_block` take the number of grips, a lookup table's lists, reverse lookup and unmatched text, construction geometry and the insertion cycling order, and `edit_dynamic_block` changes a lookup table in place, a flip or a visibility state among its inputs or the table's other lookup property beside them, and puts grips back in their places (`resetGrips`); `get_block` gives all of it back (`cyclingOrder`, `construction`, a lookup's angles in degrees, flips by their words), and `test_block` lists a read-only lookup's label.
- **FIXED.** EXPLODE of a block reference leaves no construction geometry in the drawing, and of a block with visibility states nothing that is hidden, as AutoCAD 2021; `-INSERT *name`, BURST and `vla-Explode` leave out the same, and a solid they would leave out no longer refuses the explode.
- **NEW.** MOVE and COPY move and copy the parameters and actions of the Block Editor: an action copied with its parameter and objects is tied to the copies. What a block has one of and a lookup action are not copied, and the command names what it left out.
- **FIXED.** A stretch action given ALL, or a window that takes objects outside its frame, is made of those with a point in the frame and says how many were left out; before, nothing was made and nothing said. A refused action is now said on the command line.
- **NEW.** BATTORDER in the Block Editor: the order of the attribute definitions, which INSERT asks the values in.
- **NEW.** Ctrl tapped while INSERT drags a dynamic block takes the insertion point to the block's next cycling grip.
- **CHANGED.** BACTION writes `Specify selection set for action` before `Select objects:`, and the value sets of an XY parameter ask for the horizontal and the vertical set type, as AutoCAD 2021's.

**FIXED.** An MTEXT with a frame width or in columns breaks its lines beside a `~.` stack (DIMTALN) as AutoCAD 2021 does, as if the halves had not moved to their separators. At height 2.5 and width 11.25, `AA BB \S111.1~.1.111; CC DD \S2~.111.1; EE` stands in four lines 20.2 high, as with `^` stacks, where it stood 21.2 high.

- **FIXED.** A DXF that AutoCAD 2021 refuses for what it lacks, such as a table, a handle, or a layer or style that is named and not there, opens there once saved here: of 142 such files 136 open after a save, 3 before. A save that puts something in says so (SAVE, QSAVE, SAVEAS, and the MCP `save`, in `leftOut`); opening a drawing, and copying it to read back, put nothing in.
- **FIXED.** SAVE in the window (FILEDIA 1) with another name writes a copy and the drawing stays known by its own, as the typed SAVE does: with `master.dwg` open, SAVE and `issue1.dwg` chosen in the dialog writes `issue1.dwg`, and the next QSAVE writes `master.dwg`. It renamed the drawing. SAVEAS still renames; a drawing with no file, and a template type chosen in the dialog, are saved as before. AutoCAD 2021's dialog is not measured (the console has none); the typed form is.
- **CHANGED.** WBLOCK and DXFOUT write the version of Options' File Save "Save as", as AutoCAD 2021 does (measured in accoreconsole): with "Save as" at AutoCAD 2010 DXFOUT writes AC1024 and WBLOCK a DWG of AC1024, at AutoCAD 2004 DXF both write AC1018. WBLOCK to a `.dxf` name writes AC1032 under any DWG type, and the version of a DXF type. DXFOUT offers the version a SAVEAS chose before that of the option. A drawing opened from a DXF is offered the type "Save as" names in Save Drawing As: a DWG of 2010, or the DXF of 2004.
- **FIXED.** The MCP server's `save` on a file of its own keeps the file it replaces as the `.bak` beside it, as the app's saves do.
- **FIXED.** A half-written or damaged `settings.json` no longer empties the lists in it (recent files, TRUSTEDPATHS, workspaces) at start: it is read again for a moment, and where it still does not read it is copied aside under another name, the defaults are used and the command line says so.
- **FIXED.** A trusted folder written with a variable (`%USERPROFILE%\Lisp`) keeps your text, and one removed by one running copy of OpenCAD2D no longer comes back when another changes a trust setting. `D:/share` and `D:\share` are one folder, when the settings of two copies are merged and on the Security page of Options.
- **FIXED.** With two copies of OpenCAD2D running, the width DesignCenter gave a column and the note of the width it widened it from are written together: one copy's widening and the other's drag no longer leave a width that goes back to the wrong one.
- **FIXED.** Entities of a DWG that OpenCAD2D does not read, such as surfaces, are no longer lost without a word: a DWG saved keeps them. A DXF saved, a layout copied, and a block or objects written or copied to another drawing say how many there are. A block defined again drops them, LAYDEL erases them, LAYMRG moves them, PURGE keeps what they use, and undo brings them back.
- **CHANGED.** EXPLODE, BURST, `-INSERT *name` and ActiveX `Explode` leave a block reference whole, and say why, where exploding it would lose objects of the block: solids, surfaces, helixes, meshes, lights and section planes, also in a drawing opened from DXF. They were dropped without a word.
- **FIXED.** A DWG copy that the MCP server or Remote writes of an open drawing keeps the objects of AutoCAD that a save keeps.
- **FIXED.** DIMMZF, DIMMZS, DIMALTMZF and DIMALTMZS are not variables, as in AutoCAD ("Unknown command"), and -DIMSTYLE STatus lists them with AutoCAD's words.
- **FIXED.** The tolerances of DIMTALN 1 are drawn and exploded stacked with their decimal points one over the other, where they were drawn as one line of text.
- **FIXED.** EXPLODE of a block and -INSERT *name no longer drop a multiline or a region of the block. A multiline scaled unevenly comes out as its lines and arcs.
- **FIXED.** Multilines with cuts are drawn and exploded as AutoCAD draws them after another scale or justification.
- **FIXED.** A stack aligned at the decimal point (`~.`) in centred or right-justified text stands where AutoCAD puts it, and `\S+0.2~;` is written without the `~`.
- **CHANGED.** WBLOCK * writes no groups, as AutoCAD 2021.
- **NEW.** The MCP server edits a block that is there, dynamic or not, without defining it again: `open_block_editor` and `close_block_editor` (between them every drawing, reading and modifying tool works in the block, and closing is one undo step), and `edit_dynamic_block`, which adds, changes or removes one parameter or action and makes, renames, orders, fills or deletes visibility states, all or none. The block references keep their values. `get_block` of a dynamic block also gives the `indexes` of an action and of a visibility state, the `frame` of a stretch and the number of `grips` of a parameter.
- **NEW.** The MCP server changes a block itself with `edit_block` (units, description, allow exploding, scale uniformly, annotative, the base point of a plain block, the attribute definitions, their order and ATTSYNC, one undo step), copies it with `save_block_as`, and draws it at several values with `test_block`, the drawing untouched. `get_block` also gives the description, `scaleUniformly`, `annotative`, the modes and text properties of each attribute definition, and the `turnOnly` entities of a polar stretch.
- **FIXED.** Reordering the attribute definitions of a dynamic block (BATTMAN) keeps each one's handle: a stretch or a visibility state that holds a definition went without it. The block's draw order stays as it was too.
- **FIXED.** `ALL` at `Select objects:` in the Block Editor takes the parameters and actions too, and so does `(ssget "A")`, as AutoCAD 2021's do: `ERASE` `ALL` left them, and `SELECT` `ALL` did not count them. `BVHIDE` and `BVSHOW` leave them out, picked or with `ALL`; a parameter clicked there was refused as "not in the block".
- **FIXED.** With the Block Editor open, the MCP tools that draw, read and render work in the block, where they worked in model space; `save`, `save_as` and `plot_pdf` are refused until it is closed.
- **FIXED.** Properties of a parameter in the Block Editor shows the number of grips the parameter has: 2 for a linear parameter, where it showed 1, and 4 for an XY parameter, where it showed 3.
- **FIXED.** The block references that showed a visibility state since renamed or deleted (BVSTATE, then BSAVE) show the first state, as in AutoCAD.
- **FIXED.** A dynamic block saved with every parameter erased: its block references show the block itself again, with their attributes, and follow it.
- **FIXED.** Objects added in the Block Editor to a dynamic block saved with BSAVEAS follow the properties of the new block, and a copy whose source was erased there no longer leaves errors for AutoCAD's AUDIT.
- **FIXED.** A drawing opened from DWG keeps the objects the library does not read, such as what `vlax-ldata-put` writes, when a DWG saved of it follows an UNDO or a REDO; before, one UNDO lost them all. The whole drawing written by WBLOCK *, a layout saved as a template, and the copy written in place of a drawing with names of external references that AutoCAD does not take keep them too; a copy of some of its objects into another drawing does not take them.
- **FIXED.** After HIDEPALETTES, a toggle such as Ctrl+3 or the ribbon's Layer Properties shows the palette it asks for, where it closed it unseen; SHOWPALETTES then brings back the others. The Layer Properties Manager keeps its place over HIDEPALETTES with "Remember position" off too.
- **FIXED.** A column of docked palettes widened to 500 for DesignCenter goes back to the width it had when DesignCenter leaves it, unless you have resized it since, and it widens no column you have given a width with DesignCenter in it. A palette dragged off a side and dropped near the middle of the drawing has its strip under the pointer, where it could be up to 312 from it.
- **FIXED.** A host whose own handler cancels the closing of the window keeps its palettes: they were no longer arranged. The place of a System Variables window left open at quit is kept.
- **FIXED.** The open Blocks palette draws its pictures again when a layer or a style of the drawing is changed.
- **FIXED.** A split button of any ribbon tab keeps the command picked last until the app closes, not only those of Home and Express Tools; to a screen reader each item of its menu has its own name. A second pick in a ribbon box before the first opened its dialog counts, the last one winning, and the style boxes show the current style again after their dialog is cancelled.
- **CHANGED.** In a window too narrow for the ribbon's tab names, the sides of the names shrink from 10 to 4, and below that the row scrolls, with an arrow at each end and the wheel over it; the current tab is brought into view when it becomes current or the window is resized. It was cut off.
- **FIXED.** eTransmit with Bind external references leaves an unticked picture or PDF underlay of a bound reference with the path it had, where the copy got the full path of the sender's disk; where that path would find another file of the package, the path is written so that nothing is found.
- **NEW.** A dynamic block takes a flip beside other parameters and actions, in BPARAMETER and BACTION and in the MCP tool `define_dynamic_block`: a door with a Width and two flips at a right angle is made, flipped and set to any width, and AutoCAD 2021 reads and sets it the same. A flip may mirror a part of what another action works on where the order does not tell (a move or a stretch along the reflection line, a scale about a point on it): a door whose Width stretches the frame and scales the leaf and its swing about the hinge takes a flip of the leaf and the swing alone about the wall line. Refused: a part where the order tells, two flips of one object whose lines are neither the same nor at a right angle, an arc a stretch holds by one end and a flip mirrors, an attribute definition a flip would turn over, and one a flip mirrors and another action works on too (one the flip leaves is worked out). An Angle offset set afterwards in Properties that would break the rule is refused. So is Chain actions on a parameter a flip holds (in BPARAMETER with BACTION, Properties and `define_dynamic_block`), where AutoCAD 2021's shape depends on the order the values are set in.
- **CHANGED.** Number of objects of every action counts its entities alone, not the parameters, grips and actions it works on or carries: a move of parameters only has 0.
- **NEW.** A move and a stretch follow the start point of a linear or polar parameter and the corners of an XY parameter (`parameterPoint` in `define_dynamic_block`, the keywords of BACTION), and a stretch frame may be a crossing polygon (CPolygon), which does not cross or touch itself.
- **NEW.** `define_dynamic_block` takes the options of BPARAMETER and BACTION (`description`, `chainActions`, `showProperties`, `labelAt`, `multiplier`, `angleOffset`), and `get_block` gives them back.
- **FIXED.** A linetype of an attached reference (`xr|DASHED`) is no longer given to objects or layers of the drawing, nor made current: `-LINETYPE Set`, `-LAYER Ltype`, `CHPROP`, `CHANGE`, `CELTYPE`, `XPLODE`, the Properties, Layer and Linetype palettes, tool palettes, `entmod`, `entmake` and ActiveX `Linetype` refuse it as AutoCAD 2021 does (`Invalid linetype name.`), and `MATCHPROP` passes on the rest of an object that has one. Given as the current linetype, it made a DXF that AutoCAD refused; given to a layer, a DXF and a DWG with 2 audit errors.
- **FIXED.** A drawing that holds a name of a reference that AutoCAD 2021 does not take is saved so that AutoCAD opens it, DXF and DWG, with 0 audit errors: a record `xr|NAME` not marked as a reference's, or in a DXF any dimension style of such a name, is bound (`xr$0$NAME`), and a name with no record goes to the Standard of its kind, and a layer of such a name with no record, on which AutoCAD 2021 audits an object with errors, gets a record of the legal name (`xr$0$WALL`, `A$0$B`), its objects and the current layer with it; a file that lacks a symbol table gets it in the copy, and the save no longer fails on it (AutoCAD 2021 still refuses a DXF of R13 or later that lacks tables it needs). Such a name comes from a file, or from `entmod`, which AutoCAD lets set `xr|ISO-25` on a dimension and whose own DXF it then refuses. The file is written from a copy: the drawing open keeps what it has, as AutoCAD's does.
- **FIXED.** A reference that has a layer whose name starts with `*` (`*ADSK_CONSTRAINTS`, in any drawing with dynamic constraints) can be attached. `-XREF Attach` failed with `'*ADSK_CONSTRAINTS' has one.`
- **FIXED.** `NCOPY` copies tables, multilines, the PDF underlays of an external reference, and the attributes of an insert that is inside a block or a reference, as AutoCAD 2021 does. It left them out. A table comes out of a turned, scaled, mirrored or unevenly scaled insert as AutoCAD puts it: at the image of its point, along the image of its direction, not mirrored, its columns and rows scaled.
- **FIXED.** A copy of a table, by `COPY`, `MIRROR`, `ARRAY`, a paste, `EXPLODE` of the block that holds it or `NCOPY`, has a picture block of its own, as every table of AutoCAD has. It shared its original's, so a copy turned or scaled, or taken out of a turned insert, was drawn unturned. A copy moved, turned or scaled alike gets a copy of the picture's entities carried with it, so the borders AutoCAD drew and a picture another program drew are kept; the table is drawn anew only where no such placement fits.
- **FIXED.** The words of a table scaled alike are scaled with it, as AutoCAD 2021 scales them, by `SCALE` with Copy, `EXPLODE` of a scaled insert, `-INSERT *`, `BURST`, ActiveX `Explode` and `NCOPY`: a table of 6 and 4.5 has 12 and 9 at scale 2. They kept their height.
- **NEW.** A drawing somebody has open is treated as AutoCAD 2021 treats it. The app holds each open drawing, with `plan.dwl` and `plan.dwl2` beside it, so AutoCAD says who has it; opening a drawing that is in use, or whose file is read-only, asks whether to open it read-only, and Select File has **Open Read-Only**. A read-only drawing shows "- Read Only" and a lock in the Drawings list, and QSAVE says `Drawing file is write protected.`. New: the variable `WRITESTAT`, ActiveX `ReadOnly`, `Documents.Open(path, readOnly)` for plugins, `IsReadOnly` for Remote programs, and the MCP server holds the drawing it edits. The Sheet Set Manager's Open Read-Only now opens read-only, and Rename & Renumber and Resave All Sheets refuse a drawing that is in use before writing anything. Other programs can no longer write over a drawing while the app has it open, and where that hold was lost (sleep, a dropped network share) and another has saved the file since, a save is refused and Save As keeps your changes.
- **FIXED.** A drawing that AutoCAD 2021 has open can be opened, attached as an external reference and rendered; reading it failed with "being used by another process".
- **FIXED.** The frame of an MTEXT in a drawing older than R2018, which AutoCAD keeps in the file as a polyline beside the text, goes as the text goes. That polyline was an object of its own: MOVE, a grip, new words or ERASE of the text left the rectangle where it was. It is no longer drawn, picked, snapped to or selected (click, window, ALL, QSELECT, SELECTSIMILAR, `ssget`); the text draws its frame itself; and the first edit of the text takes the polyline out, in the same undo step; where two texts name one polyline, or the polyline is taken out on its own, no text is left naming it. NCOPY, REFEDIT, DBLIST, ISOLATEOBJECTS and the count of objects leave it out. EXPLODE of a block holding such a text no longer leaves the rectangle behind. A drawing whose framed texts are left alone is saved as it was. A copy of such a text, pasted or made by COPY in a drawing older than R2018, no longer loses its frame in AutoCAD.
- **FIXED.** AutoCAD 2021 opens a DWG that holds a hatch made round a picked point. Since 3.0.0, `HATCH` and `-HATCH` gave such a hatch its extended data twice, and AutoCAD refused the DWG (ErrorStatus=53), though it opened the DXF of the same drawing. A DWG that AutoCAD refused is cured by opening it here and saving it again, and so is a DXF of one of those versions; a hatch edited in one of them keeps what was last set, in the DWG and in the DXF.
- **FIXED.** A centre mark, an array or a constraint added to a drawing whose associativity network carries extended data leaves that data once. It was written twice.
- **CHANGED.** A DXF of R12 is brought to AutoCAD 2018 as it is opened, as AutoCAD 2021 does: PLINE, RECTANG, LEADER, MTEXT leaders, tables, splines, ellipses and hatches work in it, Save As 2018 writes it, and a dimension can be copied out of it. The entities keep their handles; 2D polylines become lightweight polylines. The drawing is not marked changed, and Save asks for a name, offering a .dwg, so that the file of R12 is never written over by a plain save; Save As over it asks first. REFCLOSE writes into a reference of R12 as R12: untouched objects as stored, changed and new ones with what R12 holds (linetypes kept, lineweights and the like left out as SAVEAS leaves them, application names made ones R12 takes), and refuses, the edit left open, a kind R12 has not or a new link by handle in a file without handles. RECOVER renumbers a handle beyond FFFFFFFF00000000. eTransmit leaves the names of an R12 drawing as they are.
- **FIXED.** A drawing holding an MTEXT with a text frame, or with its background mask switched off again, was saved so that AutoCAD 2021 refused the whole drawing; the released versions do it too. Saved again by this version such a drawing opens there, in DWG and in DXF of every version, a framed text of several lines of an attribute among them. The frame of a drawing older than R2018, kept there as a polyline, is drawn once.
- **FIXED.** A table of a DWG is no longer lost on opening where its list of merged cells reaches past its rows or columns; the words, fields and edges of merged cells, and a title or header row left out, are kept.
- **FIXED.** -XREF Bind and Insert keep the PDF underlays of the reference, and its styles of multilines, tables and multileaders and its materials; two pictures of one name each keep their own file, bound as `grid$0$logo`. The same definitions come with WBLOCK, INSERT and a paste into another drawing.
- **FIXED.** The cuts MLEDIT made in a multiline stay where they are when its scale or justification changes, as AutoCAD 2021 leaves them; they slid by up to 4.5 mm in a multiline scaled from 2 to 5.
- **FIXED.** An Undo in a drawing opened from DWG no longer drops the annotation scales of a TOLERANCE.
- **FIXED.** A DWG with objects that cannot be read opens with a line on the command line that says so, with how many, the types that are not read yet and the damaged ones, and that saving over the file loses them: "1 object of this drawing could not be read (damaged 1). Saving the drawing over the file loses it." It was told to nobody, and a save lost them. Said by Open, reload and RECOVER.
- **FIXED.** Esc drops an AutoLISP form that waits under `(_>` for its closing parenthesis; it stayed, and took the next line typed.
- **FIXED.** PSOUT writes a diameter sign (`%%c40`) as Latin-1's slashed O, where it wrote `?40`, and a text with letters its base fonts have not (Vietnamese in Unicode, TCVN and VNI fonts) as the filled outlines of its own font, where it wrote `?` or other letters.
- **FIXED.** AutoLISP's `textbox` gives a box for a TrueType text with a letter its font lacks (`\U+2205` in Arial) and for a text in a symbol font, as AutoCAD 2021 does, where it gave `nil`.
- **FIXED.** Above the 400 lines of command history kept, a line written while the command history is at its end no longer lays the window out at once: 100 lines took 34 ms in a test window, where they took 100 ms.
- **FIXED.** eTransmit to a folder: picking the drawing's own folder, where the picker starts, puts the files in a folder of the package's name in it, where the package was refused; a second run into a folder another run is writing is refused, where the two could mix their files.
- **FIXED.** Picking in the Dim style list of Properties or Quick Properties the style a dimension has takes its overrides off, as AutoCAD 2021 does; it did nothing.
- **NEW.** Workspaces, as AutoCAD 2021's Workspace Switching: the arrangement of the window (ribbon, Properties, Drawings list, command line, palettes and status bar controls) kept under a name, with a gear on the status bar, WORKSPACE, WSSAVE, -WSSAVE, WSSETTINGS and the variables WSCURRENT, WSAUTOSAVE, RIBBONSTATE, WORKSPACELABEL and MENUBAR. See [Workspaces](docs/presenter/app.md#workspaces).
- **CHANGED.** The app opens as it was left in what it shows too: a ribbon, Properties, Drawings list or command line that was closed stays closed, and the palettes that were open open again once a drawing is shown.
- **FIXED.** Two apps running at once no longer drop each other's recent files, recent commands and sheet sets, AutoCorrect corrections, plugin settings and snaps, trusted folders, search folders, startup suites, always loaded files, hidden status bar controls, open palettes and custom image sizes: each was written as one list, so that the app saving last removed what the other had added. A file taken off the recent files goes, and a pin stays when the other app opens the file.
- **FIXED.** Two apps running at once keep each other's ETRANSMIT setups and content types of Input Search Options: a setup saved in one was gone from the settings once the other saved one of its own. Each list is merged name by name, as the workspaces are.
- **FIXED.** `WBLOCK` of objects after `-XREF` Bind keeps what the bound blocks hold; the file had them as references still, and AutoCAD 2021 opened it without the dimensions and lines inside.
- **FIXED.** `WBLOCK` of objects, and a paste into another drawing, give an object drawn in a record of an external reference left behind (a dimension in `xr|XD`) the name Bind gives it, `xr$0$XD`. AutoCAD 2021 refused the DXF: `Invalid symbol table record name`. A layer, linetype or text style of a reference that goes with the objects keeps its name, and so does everything pasted back into the drawing it was copied from.
- **FIXED.** A drawing of R12 saved as a DWG keeps its dimensions and opens in AutoCAD 2021 with no AUDIT errors.
- **FIXED.** `COPYCLIP` in a drawing of R12 copies text, circles and other plain objects; it was refused, whatever was selected. A selection with a dimension, or with an object that has a linetype of its own, is still refused whole.
- **FIXED.** `ERASE` of the note of a leader leaves the leader pointing to none, as AutoCAD 2021 does; the saved drawing had 2 AUDIT errors (`Bad mtext id`). A copy of a leader points at the copy of its note, or at none where the note was not copied, as AutoCAD 2021's does.
- **NEW.** PDFIMPORT and -PDFIMPORT, as AutoCAD 2021's: a page of a PDF, from a file or an area of an underlay attached, becomes polylines, circles, arcs, splines, solids or hatches, MTEXT and pictures on PDF_ layers, in one undo step, with PDFIMPORTMODE, PDFIMPORTFILTER, PDFIMPORTLAYERS and PDFIMPORTIMAGEPATH, the dialogs Import PDF and PDF Import Settings, and PDF Import on the Insert and PDF Underlay tabs.
- **NEW.** As AutoCAD 2021's, the command line can float over the drawing and dock at its top or bottom: drag the grip in the margin left of its input. Floating, it is a bar with the last CLIPROMPTLINES lines above it for 3 seconds; F2 opens its history up to half of the drawing's height. CLIPROMPTLINES (0 to 50, 3 by default) and CLISTATE are new variables. A command line never dragged looks as before.
- **CHANGED.** The command line shows "Type a command" only while nothing is asked: beside a prompt such as `Specify first point:` the box is empty, docked or floating, as AutoCAD 2021 has it.
- **NEW.** The Properties of a dimension have the rows of AutoCAD 2021 (measured) that were missing: Center mark, Center mark size, Dim line and Show Ext line of a radius or diameter, Suppress zero feet and inches, and the Alternate Units and Tolerances groups. A row that cannot be set as the dimension stands is read only.
- **FIXED.** An angular dimension has Angle format in Properties, which changes the angle it writes, in place of Dim units, which did nothing to it.
- **CHANGED.** Giving a dimension another Dim style in Properties (and by MCP and Python) takes its overrides away, as AutoCAD 2021 does, for the style it has already too: an arrow size of 5 is that of the new style again. Its words, their place and their rotation stay.
- **FIXED.** Every radius, diameter and jogged radius with both dimension lines suppressed (DIMSD1 and DIMSD2) is drawn without line and arrowhead, its words inside or outside, as AutoCAD 2021 draws it.
- **NEW.** ETRANSMIT and -ETRANSMIT package the open drawing with its external references, images, PDF underlays, data-link files, plot style tables and fonts into a zip or a folder, with a report, by named transmittal setups, as AutoCAD 2021's eTransmit: three path options, a file version, Bind, Purge and the default plotter None, done on copies and never written over the files the package is made of, and an **eTransmit** button on the Output tab.
- **FIXED.** A plot of the Extents (PDF, picture or printer) and the pages of WMFOUT, SVGOUT and PSOUT no longer cut the letters of a text at the edge of a drawing, or leave an empty margin beside it. ZOOM Extents, EXTMIN and EXTMAX change with them: a text is taken as AutoCAD 2021 takes it (measured), an SHX text by its strokes, a TrueType text by its letters' advances and its font's cell, where it was guessed at 0.6 of its height a letter. "AgWMWq jyf_|" of Arial 10 high at (100, 100) is now (99.98, 97.04) to (192.11, 112.65), where it was (100, 100) to (172, 110). A drawing whose texts lie inside its other objects plots as before. STATUS and PNGOUT with no window take the same box.
- **FIXED.** A diameter sign (`%%c`) in a TrueType font that has no U+2205, such as Arial, is drawn as the font's own Ø, as AutoCAD 2021 draws it, where it was taken from another font, wider than it was measured: the last figures of `%%c%%c%%c40` were cut off by a fitted plot. In a font that keeps another letter there the sign is that letter, as in AutoCAD: `%%c40` reads "ỉ40" in the TCVN font `.VnTime` and "Ĩ40" in VNArchitechH, where a real diameter sign was drawn; write such a text in a style of another font.
- **NEW.** Properties has more of AutoCAD 2021's rows, each written as AutoCAD writes it (measured): an MTEXT's Background mask, Text frame and Defined height (Paper and Model defined height when annotative); a multiline, which showed the General rows alone and was named as an unknown entity, has Mline style, Mline justification and Mline scale, and a scale or justification draws it anew; a feature control frame's Text override and Position; a table's Insertion point; a wipeout's Position, Width and Height; a 2D solid's Elevation; a spline's Closed and Method, and for one of fit points its Knot parameterization and end tangent vectors; and a hatch's Associative can be set to No.
- **FIXED.** `CHANGE` of an annotative text keeps it annotative and takes heights as the model has them at the current scale, as AutoCAD 2021 does: with the style left as it is, a style of a fixed height no longer writes its height on paper as the height in the model; the height prompt offers the model height (5.0000 at 1:2 for 2.5 on paper); and a new style, annotative or not, gives its fixed height as the model height. A plain text given an annotative style stays plain, at the style's fixed height.
- **FIXED.** `SPLINEDIT` Open now opens a closed spline of control points that is not periodic, as AutoCAD 2021 makes by closing one; it did nothing and left an undo step.
- **FIXED.** Text in the TCVN fonts `.VnTimeH`, `.VnArialH` and Hatien is drawn and measured in those fonts. "Mã", stored as M and U+00B7, showed as "M·" with the dot taken from another font, and a TEXT "Handgloves" 10 high in `.VnTimeH` had a pick box 60 wide where its letters are 99.9. The MTEXT editor, which drew a family whose name begins with a full stop in its default font, and the edit box of a TEXT now show these fonts too, and picking one of them in the Text Style dialog and pressing Apply keeps its file, its family and Bold, where it wrote a style of no family. Lines of MTEXT in these fonts now break and stand where AutoCAD 2021 has them, so they may move in drawings you already have: "MAT CAT A-A abc def µÈ ghi jkl", 1000 high in a width of 15 000, is 12 926 by 3 257, as in AutoCAD.
- **FIXED.** Text in a later face of a TrueType collection (MS PGothic, Cambria Math) is measured from that face: a TEXT "Handgloves" 10 high in MS PGothic had a pick box 60 wide where it is drawn 68.8 wide. `WMFIN` of a metafile that names such a font sizes and places its text by that font too, as AutoCAD 2021 does (measured): a text in Cambria Math comes in 3.4447 times as high as one in Arial, where it came in as high as Arial's.
- **NEW.** As in AutoCAD 2021, Properties can float, and Tool Palettes, DesignCenter, External References, the Sheet Set Manager and the Blocks palette can dock left or right: by the palette's menu (the ≡ button or a right click on the title), by dragging the title to an edge of the drawing area (Ctrl keeps it floating) or by a double click on it. Palettes at one side share its height with a bar between them, none less than 120 high. Each keeps its side, place, size, share of the height and Allow Docking; without a change the window is laid out as before; the title of Properties has the menu button and a cross. Docking DesignCenter makes its column 500 wide where the drawing keeps 400.
- **CHANGED.** A floating palette has a strip with its name upright in place of its title row. CLEANSCREENON hides the docked palettes and leaves floating ones, a floating Properties among them. HIDEPALETTES hides these six palettes, QuickCalc and the Layer Properties Manager too, docked and floating, and SHOWPALETTES shows them again; a second HIDEPALETTES hides what was opened since. SHOWPALETTES and CLEANSCREENOFF no longer close what was opened after HIDEPALETTES or CLEANSCREENON. Tool Palettes opens where and as big as it was left.
- **FIXED.** A program that closes a window of `OpenCAD2D.Wpf` and runs on no longer keeps that window's view model, with its drawings, in memory: Help held the last one made for the life of the process.
- **NEW.** The ribbon has an **Express Tools** tab between Plugins and Settings, as AutoCAD 2021's: Explode Attributes, Replace Block, Copy Nested Objects, Count Blocks, Modify Text (Explode, Rotate, Justify), Convert to Mtext, Auto Number, Copy Multiple, Flatten Objects, List Viewport Scale, Command Aliases and System Variables. ALIASEDIT now runs with no drawing open too.
- **FIXED.** TrueType text is drawn at the size AutoCAD 2021 draws it (measured): the text height is the top of the font's capital A, on the canvas, in PDF and image plots, the plot stamp, WMFOUT, PSOUT, SVGOUT and the text editors. Every font was set as if its capital were 0.72 of the em, so a TEXT 10 high in Courier New was 7.94 high, in Calibri 8.86, in ISOCPEUR 8.95, in Times New Roman 9.40 and in Tahoma 10.10; a Times New Roman word 91.9 long in AutoCAD was 86.5. The words of TEXT, attributes, dimensions, tables and multileaders grow or shrink with it, and a font the machine has not takes the size of the drawing font it is drawn in; SHX fonts are unchanged. A family only its font files name (Calibri Light, Franklin Gothic Medium, Segoe UI Light) is drawn in its own face, where it was drawn in Arial (and is no longer reported missing). WMFOUT, SVGOUT and the text editors size by the same capital, also for the fonts whose files are read by the canvas alone (.VnTimeH and other symbol-encoded fonts, the later faces of a collection such as MS PGothic).
- **FIXED.** A dimension's picture is written as AutoCAD 2021 writes it (measured): its lines, arrowheads and words have the colour ByBlock, or the one the style names (DIMCLRD, DIMCLRE, DIMCLRT), where they were ByLayer under ByBlock, so a red dimension on a blue layer had blue lines. The lines have the lineweight ByBlock or the style's (DIMLWD, DIMLWE) and the linetype the style names, ByLayer where it names none (the ticks of DIMTSZ ByLayer too); arrowheads and words have the lineweight ByLayer, the definition points are ByBlock, and the words begin with the alignment code of DIMTOLJ (`\A1;60.00`). EXPLODE of a dimension gives its parts the dimension's layer, and its colour, linetype and lineweight where they were ByBlock, as AutoCAD 2021 does, where they stayed on layer 0. A dimension saved before keeps its picture until it is drawn again.
- **FIXED.** A radius or a diameter whose words were put by hand keeps their point when the text height, arrow size, precision or text rotation changes, as AutoCAD 2021 keeps it (measured), the landing running out to the words; only where the standard place passes them does the point move out along the landing, where it was taken for the point of the line and the leader went down. Words put past a linear or aligned dimension with DIMTIH or DIMTOH on stand level on a landing, the dimension line run to it, where they were turned along the line. Words moved free of their line (DIMTMOVE 2) are levelled by DIMTIH only between the extension lines and near the dimension line, else by DIMTOH.
- **FIXED.** A DXF older than R2000 (R12, R13 or R14) that leaves dimension variables out of its header reads AutoCAD 2021's (measured), where it read the metric ones: DIMTXT and DIMASZ 0.18, DIMZIN 0, the current style Standard (DIMDEC is 4, as it was). Those the header gives are kept. Those that differ from the metric ones are written into the header, so a saved drawing holds them.
- **FIXED.** A DXF of R12, or one with no version, written without a `TABLES` or `BLOCKS` section, or without the LTYPE, LAYER, STYLE, APPID or DIMSTYLE table, can be drawn and dimensioned in, as AutoCAD 2021 does: it is given the sections, the tables and the dimension style Standard it is without, every other byte as it was. DIMLINEAR said `The drawing has no dimension style to draw in.` or `The file has no BLOCKS section to add the block *D1 to.`, and -LAYER, -LINETYPE, -STYLE and -BLOCK found nowhere to write. RECOVER and a new drawing from a DXF template do the same, and a DXF without handles or so completed keeps `Database.Filename`, so `XrefStatus` finds a reference beside it. RECOVER and a new drawing from a DXF template now also give a drawing of R2000 or later that leaves them out the header defaults Open gives it: DIMTXT 0.18 where 2.5 was read, MEASUREMENT 0. A DXF of R2000 or later with no `HEADER` section opens, where it said `The file has no HEADER section to set $MEASUREMENT in.`
- **FIXED.** A dimension style added to a drawing of R12 (-DIMSTYLE Save) names its three arrows, so AutoCAD opens the saved file, which it discarded without them.
- **FIXED.** Style of a TEXT or attribute definition set in Properties, by CHANGE or by MCP's `edit_text` takes the style's width factor, obliquing angle, Backward and Upside down, and its height where the style fixes one, as AutoCAD 2021 does (measured): a text 0.5 wide given a style 0.8 wide is 0.8 wide. In Properties and `edit_text` an annotative style makes the text annotative, its height a paper height (3 is 150 in the model at 1:50); `CHANGE` leaves a text plain or annotative as it was. Only the name was changed (CHANGE set a fixed height too). A height given in the same `edit_text` call wins. CHANGE fits a mirrored Fit text again as AutoCAD does: 1.6421 wide where it stored 2.1960.
- **CHANGED.** Justify of a TEXT or attribute definition in Properties keeps the point the text is held by and moves the words about it, as AutoCAD 2021's property does (measured with `setpropertyvalue`; the palette itself cannot be opened headless): "Plate 10" left at (0, 100) justified Right is held by (0, 100) and ends there, where the words stayed and the alignment point moved. A turned text made Aligned or Fit is levelled; a text that leaves Fit gets a width factor of 1 (Fit 5 high and 1.8 wide made Aligned is 9 high and 1 wide). JUSTIFYTEXT still keeps the words and the turn.
- **FIXED.** JUSTIFYTEXT and the Properties Justify row go by the width the fonts give the words, as AutoCAD 2021 does, where they went by the box drawn: "Plate 10" 5 high in arial.ttf justified Right is held by (25.631, 100). With the fonts off they go by the box drawn, as before.
- **NEW.** The Properties of a TEXT and an attribute definition have Text alignment X, Y and Z, Upside down and Backward. For a justified text Position is read only and Text alignment moves it; for one justified Left it is the other way round; Aligned and Fit have both.
- **CHANGED.** `CadPropertyEditor.Set` (and what drives it, MCP's and Python's property calls) refuses `Position X`, `Y` and `Z` of a justified text, where it moved it: set `Text alignment X`, `Y` or `Z`.
- **FIXED.** Arrow size of a leader in Properties moves the vertex at the end of the hook line, and Type set to Spline takes the hook line out (Straight puts it back), as AutoCAD 2021 does (measured): only the override was written, and group 72.
- **FIXED.** Properties on annotative objects, as AutoCAD 2021 (measured). An annotative multileader's Justify and attachment rows change the current annotation scale, and Text height, Arrowhead Size, Landing distance and Landing gap every scale at its own size (a Text height of 5 is 5 at 1:1 and 10 at 1:2); all of them changed the default scale alone. An annotative hatch's Type, Pattern name, Angle, Scale, Spacing, Double and Origin are written at every scale, so the canvas shows them; they changed nothing drawn. Position of an annotative TEXT and Text position and Text rotation of an annotative dimension change the current scale alone. A TEXT, MTEXT or dimension given a style that is not annotative, and a TEXT, MTEXT or multileader given Annotative No, stops being annotative and is left as the current scale shows it; a multileader given such a style is left as its default scale shows it. Words placed on a dimension at a scale stay there when it stops being annotative. The overall scale rows of annotative multileaders and dimensions are read only.
- **FIXED.** Justify, Text alignment X and Y, Rotation and JUSTIFYTEXT of an annotative TEXT of several scales change the current annotation scale alone, as AutoCAD 2021 does (measured): at 1:2, "Plate 10" of paper height 2.5 from (30, 100) justified Right is held by (30, 100) there, and stays at (10, 100) at 1:1. Its Contents, text height, Upside down, Backward, Width factor, Obliquing and Style (by Properties, CHANGE or `edit_text`) hold the words of the current scale by their point again. It is not made Aligned or Fit, as in AutoCAD.
- **FIXED.** Justify of a multileader leaves its words where they are and moves the point they are held by, as AutoCAD 2021 (measured); the words moved over their leader.
- **FIXED.** A hatch given another pattern in Properties or by MATCHPROP has that pattern's lines (ANSI31 given ANSI32 has two), where it had none and was not drawn, an annotative hatch at every scale; a pattern of the acadiso.pat of a support folder is taken by Properties, HPNAME and -HATCH. MATCHPROP from an annotative hatch copies them at their own size, whatever scale it is shown at.
- **FIXED.** Properties: an unknown hatch Pattern name is refused, where the hatch then drew nothing; an ellipse's Major radius keeps its minor radius (20 by 10 given 30 is 30 by 10, where it became 30 by 15) and is refused below it; Closed set to No on a polyline keeps a hatch made by selecting it associative; a multileader's Horizontal landing No takes off the dogleg only; and its Attachment type moves the landing to the new attachment.
- **FIXED.** AutoLISP's `entmake` and `entmod` of a TEXT, attribute definition or attribute set to Fit or Aligned fit it again and turn it along its two points, as AutoCAD 2021 does (measured), where the width factor or height of the list was kept: a fit from (7, 3) to (200, 0) kept the width factor 0.5 where AutoCAD stores 26.44. An attribute definition is fitted by its tag. Texts written backwards or upside down, and texts with a vertical mode, are fitted too; vertical SHX texts are left as they are.
- **NEW.** AutoLISP has `acad_truecolordlg` (the Select Color dialog, true colours included) and `initcommandversion`.
- **NEW.** AutoLISP's ActiveX has the document's `HandleToObject`, `ObjectIdToObject`, `PurgeAll`, `Save`, `SaveAs` and `SendCommand`, the application's `ZoomAll`, `ZoomWindow`, `ZoomCenter`, `ZoomScaled` and `ZoomPrevious`, and `AddPolyline`, `AddEllipse`, `AddRay`, `AddXline`, `AddSolid`, `AddAttribute` and the aligned, rotated, radial and diametric `AddDim` methods of model space, paper space and blocks. `SaveAs` in the app goes through the window's Save As without its questions, so a file open as another drawing is not overwritten; `SendCommand` takes the Esc and Ctrl+C characters and reads on after a refused word.
- **FIXED.** A drawing of R12 is dimensioned: DIMLINEAR and the other dimension commands said `The drawing has no dimension style to draw in.`, also right after `-DIMSTYLE Restore`. Its dimensions are tied to no object, as R12 has no dictionary to keep the tie in, and DIMREASSOCIATE says so. DIMARC and DIMJOGGED are still refused there, the format having no such dimensions, and so are LEADER and multileaders.
- **FIXED.** A drawing older than R2000 (R12, R13, R14) or a file with no header, that leaves MEASUREMENT out, reads it as 0, as AutoCAD 2021 reads it (measured): CENTER loaded into one has dashes of 1.25, where it had 31.75, and a hatch pattern is the inch one.
- **NEW.** The Dimension Style Manager lists a child style (ISO-25$2) indented beneath its parent, named Linear, Angular, Diameter, Radial, Ordinate or Leader, where it left it out.
- **CHANGED.** A new multileader style starts from the current style where no other is named (the Multileader Style Manager's New, MCP's `add_multileader_style`), else from the Standard of the drawing's units: text and arrowheads 4 in a new metric drawing, where they were 2.5 whatever the drawing.
- **CHANGED.** MCP's `new_drawing` makes the app's new metric drawing: MEASUREMENT 1 and the Annotative text, dimension and multileader styles, the Standard multileader and table styles, as AutoCAD's acadiso.dwt has them. The text style Standard is arial.ttf where it was txt, and an `add_mleader` with its landing at (40,40) at scale 10 starts its words at x = 140 where it started them at 63.6 (a landing of 8, not 0.36).
- **NEW.** NCOPY copies objects held in a block or an external reference, where they stand, with AutoCAD 2021's Settings (Insert or Bind), Displacement and Multiple: from a reference `ref`, the layer `XL` comes as `XL` or `ref$0$XL`.
- **NEW.** Express Tools: FLATTEN, TCOUNT, TORIENT, BLOCKREPLACE (and -BLOCKREPLACE), COPYM and BCOUNT, asked on the command line: COPYM divides 30 into 3 with copies at 10, 20 and 30, and TCOUNT numbers each paragraph of an MTEXT.
- **FIXED.** The words of a multileader whose Text color is ByBlock or ByLayer are drawn and exploded in the multileader's own colour, as AutoCAD 2021 does (measured): on a red multileader they are red, where they were drawn in the layer's colour.
- **FIXED.** The frame of a multileader with Frame text on is drawn, plotted, shown in the style preview and given by EXPLODE (ByBlock), the landing gap off the ink of the words, as AutoCAD 2021 draws it: in the colour of the leader lines, the multileader's own where that is ByBlock or ByLayer. It was left off.
- **FIXED.** The words of an MTEXT or a multileader mirrored with MIRRTEXT 1, and a TEXT of the normal (0, 0, -1) such as EXPLODE makes of them, are drawn mirrored over the mirror image of where they stood, as AutoCAD 2021 draws them, on screen and in plots. An MTEXT held at its top left was drawn above its point instead of below it, and such a TEXT was drawn unmirrored. JUSTIFYTEXT, SCALETEXT about a base point and TXT2MTXT keep those words where they are, TXT2MTXT leaving them mirrored; the double-click on multileader words and the island a hatch makes of them are where they are drawn; MIRROR of such a TEXT keeps its normal (0, 0, -1), as AutoCAD does.
- **FIXED.** Text color, Text style, Rotation and Defined width set in the Properties palette for an annotative multileader changed the words of the default scale only. Text color, Text style and Defined width now reach every annotation scale; Rotation changes the scale shown, and the palette and Quick Select show that scale's value. One undo step.
- **FIXED.** The width grip of a multileader writes the words' width at every annotation scale and leaves words drawn BYBLOCK as they were; it changed the default scale only and made the text colour BYLAYER.
- **FIXED.** FIND's Replace in the words of a multileader writes them at every annotation scale, as MLEADERCONTENTEDIT does, and leaves words drawn BYBLOCK as they were; other scales kept the old words and the text colour became BYLAYER.
- **FIXED.** An attribute definition in model space, paper space, the Block Editor or REFEDIT is drawn by its tag, as AutoCAD 2021 draws it (measured), where it was drawn by its default value: a definition tagged NAME with the default `val` showed `val`, and one with an empty default showed nothing and could not be picked. A constant, an invisible one and one that holds a field show the tag too (the tag `FT`, not the field's number), its FIELD now marked `ACFD_FIELDTEXT_ATTDEF` by -ATTDEF, the dialog and an edit of the default, as AutoCAD marks it; one whose field has no mark, as `entmake` or an earlier version made it, shows its value (`12346` of `12345+1`), as AutoCAD does; an INSERT shows the value of a constant definition as before. Picking, snaps, MIRROR, JUSTIFYTEXT, aligned and fitted definitions, `textbox` and `vla-getboundingbox` measure what is shown, and an annotative definition that is justified, aligned or fitted is placed by its tag as well. A definition inside a block is placed by its default value, as AutoCAD places it, so one that goes from a space into a block or back (BLOCK, -BLOCK, `entmake`, INSERT of a file, WBLOCK, EXPLODE, REFEDIT, the Block Editor, PASTECLIP, NCOPY, FLATTEN) is placed again: held by its middle at (20, 40), 5 high in `txt`, with the tag `MIDDLETAG` and the default `M1` it starts at x = -0.8333 in model space and at 16.6667 in a block. Through a mirrored INSERT it is placed for where it goes first and mirrored after: held by the right at -20 and inserted at a scale of -1, 1, it comes out of EXPLODE held at 20, and REFEDIT saved untouched leaves it where it stood.
- **CHANGED.** INSERT's Blocks palette stays open beside the drawing, as AutoCAD 2021's: INSERT shows it and ends, a click on a block starts its insertion (ending a command running), and it follows the drawing shown, listing its blocks again once a command is done and making only the tiles seen (some 20 of 5 000). A script or a program that runs INSERT is now asked -INSERT's prompts instead of being shown the palette.
- **NEW.** BLOCKSPALETTE and BLOCKSPALETTECLOSE show and close the Blocks palette.
- **NEW.** DesignCenter, External References, QuickCalc and the Blocks palette can be resized, and they and the Sheet Set Manager open where and as big as they were left.
- **BREAKING.** `BlocksPaletteWindow.Show(owner, model)`, which waited for the palette to close, is `BlocksPaletteWindow.ShowPalette(owner, mainModel, model)`, which does not.
- **NEW.** A layout has its own ribbon tab, **Layout**, at the right end, as in AutoCAD 2021: New (New Layout, From Template...), Page Setup, and the viewport tools Rectangular (with Polygonal and Object), Named, Clip and Lock/Unlock. It shows while a layout is current, does not take over by itself, and gives way to Home when you go back to model space.
- **NEW.** The View tab's Interface panel has **Switch Windows**, a list of the open drawings (a tick on the current one, `*` on one with unsaved changes), and **Layout Tabs**, which shows or hides the Model and layout tabs as LAYOUTTAB does.
- **NEW.** FILETAB and FILETABCLOSE show and hide the Drawings list; the read-only variable FILETABSTATE reads 1 while it is shown.
- **FIXED.** `ssnamex` of a set picked interactively says how each entity was taken, as AutoCAD 2021 does (measured), where it said method 0 for all: a pick `(1 name 0 (0 (5.0 0.0 0.0)))`, a window or crossing 2 or 3 with its number and corners, a polygon with its points, a fence 4 with each place it crosses the entity. Each entity keeps its own method through Remove and Previous, and Previous after a command's selection no longer borrows that of the last `ssget`.
- **CHANGED.** A point of `(command ...)` on no object at `Select objects:` waits, as AutoCAD 2021 does (measured): another argument of `command`, in the same call or a later one, makes it `0 found`, so `(command "_.ERASE" "-3,-3" "12,8" "")` erases nothing where it erased what the window held; the window starts only where the routine ends or fails with the point still waiting. Write `"_W"` or `"_C"` before the corners, or `"_AU"`, which now starts the window of the one point after it.
- **FIXED.** A word of the selection typed at FROM's `Base point:` at `Select objects:` is that option, as in AutoCAD 2021: `ALL` takes all and `A` at `(ssget ":S")` asks `ALL or AUto?`, where it was `*Invalid selection*`.
- **FIXED.** A distance given by two points keeps the first point's Z through a transparent command that itself takes a distance by two points: `(getdist)` from 0,0,10, `'SETVAR TEXTSIZE` by two points, then 0,0,0 gives 10, where it gave 0.
- **FIXED.** A double click on a feature control frame shows the Geometric Tolerance dialog once with TEXTEDITMODE 0, where it showed it twice.
- **NEW.** A double click on an attribute definition, and TEXTEDIT (DDEDIT) picking one, open the Edit Attribute Definition dialog (Tag, Prompt, Default, with the field button), as AutoCAD 2021 does, where they opened Properties; OK is one undo step. A routine, a script, a program, FILEDIA 0 or CMDDIA 0 gets AutoCAD's prompts, `Enter attribute tag <GRID>:`, `Enter attribute prompt <Grid letter>:` and `Enter attribute default value <A>:`.
- **FIXED.** A line, a polyline or an arc in a linetype that starts with a dot (DOT, and patterns such as a dot, a gap, a dash) has a dot at each end, as AutoCAD 2021 plots it (measured): on a line 50 long in Dot the dots are at 0, 9.13, 15.48, ..., 40.88 and 50, where they stood from 2.78 to 47.23 with none at the ends. A line shorter than the pattern has two dots, one at each end, where it had one in its middle.
- **FIXED.** A PDF or an image plot keeps the dots of a dotted line a pattern's length apart: the dot, drawn 0.04 mm long so that it shows, lengthened each period and moved the later dots along the line.
- **FIXED.** -LINETYPE Load takes `acadiso.lin` and `acad.lin`, as an AutoCAD routine names them: where no such file is found they are the shipped linetypes in millimetres and in inches. It said `Cannot find linetype file`, and a file that is not there now says `"name": Can't find file.` as AutoCAD 2021 does.
- **FIXED.** -PLOT and -PAGESETUP take a plot style table by its full path at `Enter plot style table name`, and a `.ctb` or `.stb` of the other kind than the drawing's where the extension is typed, as AutoCAD 2021 does (measured), where both said `not found.`. A layout that holds a full path plots with the file there, or with the folder's table of that name where the file is gone.
- **NEW.** AutoLISP's `entget` and `entmod` take a symbol table (the `330` of any of its records): `(0 . "TABLE")`, the number of records and its extension dictionary, so a routine reaches what it keeps on a table. `entmod` writes its extended data, as AutoCAD 2021 does.
- **NEW.** `entmake` and `entmakex` make a SCALE, a DICTIONARYVAR, a MLINESTYLE, a GROUP and a MATERIAL with AutoCAD 2021's defaults and refusals, and the drawing saves them to DXF and DWG.
- **FIXED.** `entget` of the BLOCK or ENDBLK of a block lists its extension dictionary and reactors.
- **FIXED.** `entmod` of a BLOCK's list is `nil` as in AutoCAD 2021, where it rewrote the block's name and flags and broke `tblsearch`; a list without `70` changes the layer and the base point.
- **CHANGED.** A multiline style's angles (`51`, `52`) are radians in `entget` and `entmod` as in AutoCAD 2021, where they were the file's degrees: a script that writes `(51 . 90.0)` must now write `(51 . 1.5708)`. An angle outside 10 to 170 degrees is `nil`.
- **FIXED.** `dictadd` and `dictrename` give a multiline style or a material the name of its key, as AutoCAD 2021 does, so MLINE can use a style added under a key.
- **FIXED.** `entmod` of a scale keeps `290` as 0 or 1, and of a group `70` and `71` as AutoCAD 2021 does; a scale with another `290` no longer saves a file AutoCAD cannot open.
- **FIXED.** -LAYER PStyle takes and lists (`?`) the plot styles of the layout's plot style table, as AutoCAD 2021 does, where it knew only those the drawing already had; names with spaces are taken.
- **CHANGED.** Enter at -LAYER PStyle's `Enter Plot Style Name` goes back to the options, as AutoCAD 2021 does, where it took Normal and asked for layers.
- **NEW.** A double click on the words of a multileader (inside their box, its frame included, turned with them) edits them in the MTEXT editor, where they stand, as AutoCAD 2021 does; on its leader line, arrowhead or landing it still opens Quick Properties. TEXTEDIT and MLEADERCONTENTEDIT take a multileader too, picked anywhere. Closing the editor writes the words in one undo step and lands the leader for their new size; Esc leaves the drawing as it was. An annotative multileader opens as the current annotation scale shows it, and every scale takes the new words. A multileader of a block or of nothing still gets Quick Properties; Set Mtext Height, Background Mask, Columns and Insert Field are greyed for a multileader's words.
- **FIXED.** Contents typed in the Properties palette for an annotative multileader now reaches every annotation scale it is shown at, in one undo step; the other scales kept the old words.
- **FIXED.** Contents, Text style, Rotation and Defined width typed in the Properties palette for a multileader left words drawn BYBLOCK as BYLAYER; they stay BYBLOCK.
- **FIXED.** A double click on an external reference starts REFEDIT at the point clicked, as AutoCAD 2021 does: the Reference Edit dialog lists the references nested under the cursor, as a pick typed there does (SITE, then SITE > INNER), where it listed the outer reference alone.
- **CHANGED.** Child dimension styles work as in AutoCAD 2021 (measured). With ABC current and a style ABC$0 in the drawing, a new linear dimension is one of ABC$0 and is drawn with its values (text 7 high where ABC has 2.5), where it was one of ABC; `$2` is for angular, `$3` diameter, `$4` radius and jogged, `$6` ordinate, `$7` leader dimensions, and `-DIMSTYLE Apply` and DIMUPDATE give each object its own. Variables set over ABC are set over the child too. `-DIMSTYLE Restore` of a child makes ABC current with the child's values as overrides. Whether a new dimension is annotative is the child's own setting: an annotative ABC$0 draws text of 2.5 as 125 at 1:50 under an ABC that is not, and the reverse draws it at full size. A row drawn under DIMCONTINUEMODE 1, its preview too, has the base style's colours.
- **FIXED.** The dimension style boxes and Properties show the style a selected dimension, leader or tolerance names where it is a child style (ABC$0), where they were blank; names with `$` that are no child (`A$B`, ABC$1) are listed as styles of their own, and `-DIMSTYLE ?` lists every style, child styles included, as AutoCAD 2021 does.
- **FIXED.** `(entmod)` gives a dimension style a new name holding `$` (`A$B`, ABC$0), as AutoCAD 2021 does, where it returned nil; renaming Standard still returns nil, as in AutoCAD.
- **FIXED.** DIMCONTINUE and DIMBASELINE from a dimension of an annotative style draw the row at the annotation scale, whatever the style's DIMSCALE and with or without child styles (words of 2.5 drawn 125 high at 1:50). DIMBASELINE spaces its lines by the annotation scale where the current style is annotative (DIMDLI 3.75 gives 187.5), else by the base dimension's DIMSCALE (3.75), as AutoCAD 2021 does.
- **FIXED.** `-DIMSTYLE Save` takes a name with `$`, such as ABC$0, as AutoCAD 2021 does, where it said `Invalid style name.`, and `-RENAME` takes a new dimension style name with `$`.
- **FIXED.** `-DIMSTYLE Restore` of a picked dimension makes the dimension's own style current where its name holds a `$` that is not a child's (`A$B`, ABC$1), where it cut the name at the first `$`.
- **BREAKING.** Renaming a dimension style (RENAME, the Dimension Style Manager, LISP, plugins) leaves its child styles and the dimensions drawn in them as they are, as AutoCAD 2021 does: renaming ABC to XYZ leaves ABC$0, where it became XYZ$0.
- **FIXED.** A damaged or crafted drawing whose fields name one another over and over no longer freezes the app when its field codes are read, and a chain of fields thousands deep no longer risks ending it. One made to carry very long codes or thousands of objects in such fields can still run it out of memory.
- **NEW.** PLOTSTYLE opens AutoCAD 2021's Current Plot Style dialog, or Select Plot Style with objects selected, in a drawing of named plot styles: ByLayer, ByBlock, Normal and the styles of the active table, the table of the current layout (with its editor), one OK one undo step. The Plot Style box of the ribbon gets a last item, Select Plot Style.... -PLOTSTYLE is as it was, and PLOTSTYLE asks its prompts with FILEDIA or CMDDIA 0, from AutoLISP, a script or a program.
- **NEW.** Turning the current layer off by its On bulb in the Layer manager or by the light bulb of the layer box asks Layer - Current Layer Off, as AutoCAD 2021 does: turn it off, or keep it on (the default), with Always perform my current choice, kept in Global settings and listed in Hidden Messages Settings. The manager's Isolate Selected Layers asks it too.
- **FIXED.** A reactor of AutoLISP no longer loses what its callback writes when the event (a save, a command, a variable) is the first evaluation after another drawing's `vl-load-all`: the callback ran but its text was lost. A file loaded that way that asks the user (`getstring`) at such an event is refused with `AutoCAD rejected function`, where AutoLISP stayed stuck in the drawing.
- **CHANGED.** A new drawing has the styles of AutoCAD 2021's acadiso.dwt and acad.dwt. It gains the dimension style Annotative (the current style with DIMSCALE 0, made annotative), Arial set as the TrueType font of the text styles Standard and Annotative, and the description "Standard" on the multileader and table styles; a new imperial drawing no longer has the dimension style ISO-25, which acad.dwt does not have (a script that restores ISO-25 in a new imperial drawing no longer finds it). Template files you saved and the sample template OpenCAD2D-mm.dwt are as they were.
- **FIXED.** PURGE and -PURGE delete the dimension style Standard where it is not current and nothing is drawn in it, as AutoCAD 2021 does (measured: `Deleting dimension style "Standard".` on a new metric drawing), where they kept it.
- **FIXED.** PURGE and -PURGE keep a dimension style while a style of one of its kinds of dimension is used (FOO while a dimension is drawn in FOO$0), where they deleted FOO; keep the current style where `$DIMSTYLE` names one the drawing has not, where they could empty the table and DIMLINEAR then did not run; and copying a dimensional constraint in a drawing without Standard makes its dimension.
- **FIXED.** WBLOCK of objects or of a block writes the drawing's own layer 0, current layer, text style Standard, dimension styles, dimension variables with their overrides, and table and multiline style Standard, where it wrote those of a new drawing: an imperial drawing whose Annotative style has DIMTXT 7 gave a file where it was 2.5.
- **FIXED.** WBLOCK writes the dimension styles AutoCAD 2021 writes (measured), of objects, a block or the entire drawing (`*`): those the head of the DIMSTYLE table lists, used or not, the current one and those the written objects are drawn in, with ISO-25 and Annotative kept as before. A user's style SITE that nothing uses is now in a file of objects, where it was left out. AutoCAD keeps six styles in that list, the ones made or drawn in last, so of a drawing AutoCAD saved with 20 styles B1 to B20 the file has B15 to B20; a drawing made here lists every style made in it, and a style that an inserted file or a bound external reference brings is not listed, as in AutoCAD. A child style (SITE$0) is written only where something in the file is drawn in it. `-WBLOCK *` drops the other styles, where it kept all, but keeps one that an XRECORD or other data points at and those of external references, which a file of objects or of a block has only where an object written is drawn in one. A drawing of R12 gives its current style with its values (DIMTXT 5), where the file had the styles of a new drawing.
- **FIXED.** WBLOCK of objects or of a block keeps the drawing's MEASUREMENT: a file of an imperial drawing had 1.
- **FIXED.** WBLOCK writes the drawing's multileader styles Standard and Annotative of the multileaders it writes, where it wrote those of a new drawing (text 4 high for one of 7.4), and no multileader style Annotative where none is written.
- **FIXED.** A DXF file WBLOCK writes with a multiline opens in AutoCAD 2021, which refused it (`Invalid or incomplete DXF input`): the multiline named no style.
- **FIXED.** WBLOCK keeps the multiline, multileader and table styles of the user's own names that the written objects are drawn in, those of nested blocks included, where a multiline, a multileader or a table lost its style.
- **FIXED.** `entmod` of a layout, a group or a `BLOCK_RECORD` no longer fails with an internal error, and a multileader style, table style, scale or other object is no longer unreadable afterwards: `(entmod (entget <Layout1 LAYOUT>))` gives the list, and `(7 . "monochrome.ctb")` in it sets the layout's plot style table, undone by one `U`, as AutoCAD 2021 does
- **FIXED.** VPLAYER has AutoCAD's PStyle option in a drawing of named plot styles: `VPLAYER PStyle`, `Solid`, `WALL` gives the layer the plot style `Solid` in the viewport alone, and PLOT and plot preview use it (an override a drawing already had was not plotted)
- **FIXED.** Restoring a layer state freezes a layer it saved as frozen in the viewport (flag 32) even when Frozen is off the state's mask, as AutoCAD 2021 does (measured): the layer stayed thawed
- **FIXED.** ORTHOMODE set to 1 turns POLAR off, when ORTHO is on already too, as AutoCAD 2021 does (measured): with both on, `(setvar "ORTHOMODE" 1)` takes AUTOSNAP from 63 to 55, where it left 63. ORTHOMODE 0 leaves POLAR as it is
- **FIXED.** `entdel` of a layout no longer erases it from under its tab: `(entdel <Layout1 LAYOUT>)` is `nil` and the layout stays, as AutoCAD 2021 does (measured), and so for a plot style, a visual style, the materials ByBlock, ByLayer and Global and the drawing's own dictionaries (`ACAD_LAYOUT`, `ACAD_GROUP`, `ACAD_SCALELIST` and five more)
- **FIXED.** The words typed at `Select objects:` follow AutoCAD 2021 (measured). `AL` is ALL, and `B` and `BO` are BOX, at commands and at `(ssget)`. `SU` and `O` (SUbobject and Object) are taken and listed only by ERASE, MOVE, COPY, ROTATE, SCALE and SELECT; the other commands and a plain `(ssget)` refuse them and list neither. `S` at those six asks `Ambiguous response, please clarify...` and `SIngle or SUbobject?`; anywhere else it is taken and does nothing, so that in MIRROR `S`, `5,0`, `5,5` selects both lines. `U` with nothing selected says `All selections have been undone.`
- **FIXED.** An object on a locked layer leaves the selection as it is picked: in ERASE, a locked line and then another say `1 found`, `1 was on a locked layer.` and `1 found, 1 total`, where the total was 2. SELECT keeps it, as before. GROUP, JOIN, SCALETEXT and JUSTIFYTEXT now say `1 was on a locked layer.` at the pick.
- **FIXED.** With `PICKADD` 0, an option typed adds to the set: `ALL` after a picked line, of four objects, says `4 found (1 duplicate), 4 total`. A window round nothing after a pick says `0 found, 0 total` and leaves nothing selected.
- **FIXED.** GROUP with objects already picked makes the group as soon as its name (or its description) is given, where it asked `Select objects` again. After `SI` and a pick there is no second `Select objects:` line.
- **FIXED.** `N found` says `, N total` when AutoCAD 2021 does (measured): once a pick or option of the selection has found something, every later one that finds something says the total. `(ssget)` with a pick, `U` and another pick now says `1 found, 1 total`, as do a pick after one the filter dropped, and `R` with a second pick of an object already gone (`1 found, 0 total`). A window round nothing says `0 found` with no total, where it said `0 found, 1 total`. `-GROUP` Add and Remove keep the total after a transparent command such as `'ZOOM`. A routine's `command` that feeds a selection an empty set, as `(command "_.ERASE" l1 (ssadd) l2 "")`, is no longer cancelled there: it goes on and erases both lines, as AutoCAD does.
- **FIXED.** A transparent command typed at the question of two options that start alike runs on its own, and the question comes back: after `(initget "LIne LAyer") (getpoint)`, `L` asks `LIne or LAyer?`, and `'ZOOM` then `E` zooms to the extents and asks it again, where the `E` was taken as the answer to the question and ZOOM was left waiting. The same at the `ALL or AUto?` of `(ssget ":S")`, where Esc inside a command also leaves no question behind for the command's `Select objects:`.
- **FIXED.** The `Select objects:` of `(ssget ":S")` takes the options AutoCAD 2021 takes there (measured), the same for `":S:E"`, `":E:S"`, `":S:L"` and with a filter. It took `SI`, `M`, `R` and `U`; now `SI` typed there says `*Invalid selection*`, `Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Previous/AUto` and asks again, and so do `M`, `R`, `U`, `ADD` and `REMOVE`. `A` asks `ALL or AUto?`, and an option is taken by any start of its name that fits it alone (`AL` for ALL, `B` for BOX).
- **FIXED.** PURGE and -PURGE take a style as one of a dimension style's kinds only where its name ends in $ and 0, 2, 3, 4, 6 or 7, and delete such a child style that nothing is drawn in, as AutoCAD 2021 does (measured: with a dimension drawn in FOO, FOO$0 goes). FOO$1, and X$0$FOO bound from an external reference, are styles of their own: an unused X$0$BAR no longer stays because X is used.
- **FIXED.** A table edited here keeps its borders and words: the picture is drawn as AutoCAD 2021 draws it, with the borders of merged cells and the lines between two kinds of row, where an edit of a table AutoCAD made could lose every line (53 lines to none in one drawing). A border that is not drawn is a line on the layer Defpoints, seen on the screen and not plotted, as in AutoCAD.
- **FIXED.** DXF files AutoCAD 2021 refused to open: a drawing of R12 with hatches, symbols or 3D polylines saved in a later version; an R2018 drawing with sheet previews to which a region or solid was added; proxy objects saved in another version; and a drawing with a dimension that has no picture saved as R12. AUDIT there finds nothing in them.

## 4.1.0 (2026-12-21)

A minor version: new features and fixes, nothing removed or renamed. Needs GeometryHelper 14.1.0.

- **FIXED.** `(ssget ":E")` at a point that lies on no object says `0 found` and asks again, as AutoCAD 2021 does (measured), where it asked for the opposite corner of a window and took the next point as part of it; a second point on nothing says it again, Enter ends with `nil`, and a window typed with `W` still works. The same for `":E:L"`; a click on nothing says `0 found` the same way, with no rubber band.
- **FIXED.** A new drawing has the multileader style Annotative beside Standard, as acadiso.dwt and acad.dwt have it: Standard's values (text and arrows 4 in millimetres, 0.18 in inches) made annotative. PURGE deletes it as AutoCAD does (`Deleting multileader style "Annotative".`) and keeps Standard.
- **FIXED.** SELECT with Multiple and two points on nothing says `0 found` and asks `Select objects:` again, as AutoCAD 2021 does (measured), where it said `2 selected, 0 found`; the points are two misses and never a window, also with two lines between them. With a point on an object among them it still says `3 selected, 1 found`.
- **NEW.** The right-click Edit menu of one associative array has the Array submenu AutoCAD 2021's menu file gives it, after the object items and before Clipboard. A rectangular array: Edit Array, Reset, Edit Source Objects In-place, Replace Item, Base Point, Columns, Rows and Levels; a polar one: Angle Between Items, Fill Angle, Base Point, Items, Rows, Levels and Rotate Items; a path one: Method (Divide, Measure), Base Point, Items, Rows, Levels, Align Items and Z Direction. Each starts ARRAYEDIT on the array with its option (`_arrayedit _columns`); the right-click menu of an array had none of these before.
- **NEW.** A double click on an object runs the editing command AutoCAD 2021 gives its kind (its Double Click Actions, read from acad.cuix). Text, MTEXT, dimensions, feature control frames, a block with attributes, a table cell and a viewport in a layout already answered; the rest did nothing. Now a polyline opens PEDIT, a spline SPLINEDIT, a block the Block Editor (BEDIT; Properties where BLOCKEDITLOCK is above 0), an external reference REFEDIT, an attribute definition TEXTEDIT, an image IMAGEADJUST, a multiline MLEDIT, a hatch brings its Hatch Editor tab forward, and a line, circle, arc, ellipse, point, ray, xline, solid, trace, 3D face, region, leader, multileader, table, wipeout, associative array, center mark and centerline shows Quick Properties; each starts on the object, with nothing selected needed first. The right-click menu agrees: an associative array, a center mark and a centerline no longer offer Reset Block, Block Editor and Edit Block In-place, which AutoCAD does not give them (the Array submenu is not built yet). DBLCLKEDIT 0 still turns it all off, and nothing happens while a command runs. A multileader gets Quick Properties, not an edit of its text in place, which OpenCAD2D has no command for; a polygon mesh, a viewport on the Model tab, an OLE object and a PDF underlay do nothing.
- **FIXED.** `(ssget ":E:S")` (and `":S:E"`) at a point that lies on no object gives `nil` at once, as AutoCAD 2021 does: it asked for the opposite corner of a window and took the next point as part of it. `(ssget ":S")` still asks for a window, and a point on an object still takes it. A click on nothing in the window ends it the same way, with no rubber band.
- **FIXED.** Plugin Settings no longer half-applies: when a plugin's own property refuses a value that its setting had accepted (a setter that throws, of any kind but a fatal one), none of the values of that OK is kept, where the ones before it were set and saved. The row that was refused turns red with `The setting Text height refused its value: ...` and the dialog stays open.
- **FIXED.** Eight ribbon buttons were greyed for good, whatever their command said: Mask, Field, Edit Dictionaries, Find & Replace and Import Text of the Text Editor tab, and Link Cell, Download from Source and Upload to Source of the Table Cell tab. They are enabled now, as their commands say.
- **FIXED.** A click on a button, a toggle or a tab of the ribbon, or on a toggle of the status bar, no longer takes the keyboard from the canvas: clicking ORTHO and then pressing Space repeats the last command as AutoCAD does, where Space flipped ORTHO back. The buttons of dialogs keep taking it as any button does, and a click on a button of the ribbon first sets the text typed in a box of the ribbon, if it was changed and the click is not inside the box (type 45 in the Angle box of the Hatch Creation tab and click Close, and the hatch is at 45 degrees).
- **FIXED.** After a combo box of the ribbon (the layer, colour, linetype or lineweight box) closes its list, or Esc is pressed in it, the keyboard goes back to the canvas, so the letters typed next reach the command line and no longer search the combo's list.
- **FIXED.** The Match Properties items of the Hatch Creation tab (Use Current Origin, Use Source Hatch Origin) no longer end HATCH and drop the areas picked: they run HATCH's own Inherit Properties, which asks `Select hatch object:`, takes the hatch picked's pattern, scale and angle (or the angle, spacing and crossing of lines the user made, or its gradient and gradient angle, or its solid fill) for the hatches made next, and asks for a point again. Its origin is taken too where HPINHERIT is 1; where it is 0 the origin set is used. HATCH tells what it took as AutoCAD does, `Inherited Properties: Name <ANSI37>, Scale <2.0000>, Angle <45>` (the scale to four places, a factor whatever LUNITS says). A custom pattern that only the hatch picked holds (one that is not in the presenter's own set, as a custom pattern a drawing came with) has its lines copied from that hatch, plain where that hatch is annotative, to the hatches made next, laid from their origin, so the fill is the same pattern; where the hatch picked holds no lines of it either, nothing is inherited and HATCH says so. The step is a hidden option of HATCH, `Inherit properties`, that can also be typed.
- **FIXED.** The Match Properties items of the Hatch Editor tab (Use Current Origin, Use Source Hatch Origin) work as AutoCAD 2021's Hatch Editor does: they ask `Select hatch object:` and lay the properties of the hatch picked on the hatches being edited, where they ran MATCHPROP, which made the edited hatch the source. A custom pattern that is not in the presenter's own set is carried the same way (its lines are copied onto each hatch edited, an annotative one staying annotative with its scales, moved by the difference of the origins), where the lines would have been lost, and a pattern with no lines anywhere is refused with every hatch left as it was. A gradient picked turns an ANSI31 hatch into that gradient and a pattern picked turns a gradient hatch into that pattern (name, scale and angle), or the lines a user made, or a solid fill, as HATCH's Inherit Properties takes them; Use Current Origin keeps each hatch's own origin and Use Source Hatch Origin (HPINHERIT 1) lays each from the origin of the source. All the hatches selected change in one undo step, keep their boundaries, association, island style and annotation, and are told `Inherited Properties: Name <ANSI37>, Scale <2.0000>, Angle <45>`; Esc at the prompt leaves them as they were, and a miss or an object that is no hatch is asked again. The step is a hidden option of -HATCHEDIT, `Inherit properties`, that can also be typed.
- **FIXED.** After Select, the Pick Points, Remove, Match Properties and Close buttons of the Hatch Creation tab no longer feed their answer to the `Select objects:` prompt or to the point of Origin (Pick Points did nothing, Remove sent `B` to the selection and Close ended the selection only): each leaves that prompt first, so Pick Points asks for a point again, Remove asks `Select objects or [Add boundaries]:` and Close makes the hatch. At the second corner of a window they do nothing, for only a corner or Esc answers it.
- **NEW.** The Blocks palette's scale box, which was locked to Uniform Scale, now offers `Uniform Scale` and `Scale`, as AutoCAD 2021's does. With `Scale` the one box becomes three, X, Y and Z, so a door mirrored in the plan is placed in one go: a block with X `-1`, Y `1`, Z `1` comes in as an INSERT with scale factors -1, 1, 1 (a negative factor mirrors, zero is refused as INSERT refuses it). `Uniform Scale` puts the one value on X, Y and Z as before. The kind and the three values stay as typed while the palette is open; with the scale check box on, the scale is still asked on the command line as INSERT asks it (X then Y, or one factor for a block that scales only uniformly or is exploded). A block that scales only uniformly takes X on all three axes whatever the kind (a block set to Scale X -2, Y 1, Z 3 comes in at -2, -2, -2), as AutoCAD 2021 allows it a uniform scale only, and the drag shows it so; a block placed with Explode keeps its three, as AutoCAD 2021's -INSERT asks X and Y for it; it is the block placed that decides, the drawing's own where it has one of that name, not the file the palette showed. With the scale check box on, the three boxes are not used, so a word or a nought left in them no longer keeps the palette from placing the block.
- **FIXED.** A drawing whose FIELDs point at one another (a crafted file) no longer makes a field update read without end: a FIELD is not read again below itself and one text reads at most 4 096 FIELD records. A cycle whose link is written four times took over a minute and 19 GB before it was stopped by hand, and now updates in about half a second with the text kept; a child that two references share is still read for each, as before.
- **FIXED.** A DIESEL expression that evaluates itself twice over (a variable that holds `$(eval,$(getvar,v))` twice) no longer hangs: one expression makes at most 100 000 calls, a call beyond that is empty, as one nested past 256 levels already was.
- **FIXED.** Highlighting thousands of items under the cursor (hover) with hundreds of gradient fills among them no longer fails with "Collection was modified" or draws a gradient with another's colours: a hovered gradient fill is drawn by one thread alone, the picture the same as one thread draws it.
- **FIXED.** `(ssget "_+.:E:S" '((0 . "LINE")))`, the usual single-pick idiom of office routines, and the other `+.` modes asked nothing and gave `nil`; they now ask `Select objects:` and take a pick, as AutoCAD 2021's console does (measured): a pick at 5,0 on a line from 0,0 to 10,0 gives a set of that line and ends the call, a pick at 5,5 on nothing gives `nil` at once and starts no window (`:S` without `+.` would ask `Specify opposite corner:`), `W`, `ALL` and the other options of a window are `*Invalid selection*` with `Expects a single object.`, and `(ssget "+.")` alone is `; error: too few arguments`; a mode with a filter and a third argument, `(ssget ":E:S" '((0 . "LINE")) 7)`, is `; error: too many arguments`, where the extra was passed over; `(ssget ":S" '((0 . "CIRCLE")))` with a pick of a line, or a window that finds nothing, ends with `nil` at once where it went on asking.
- **FIXED.** `entmake` and `entmakex` put an entity in the space groups 410 and 67 name, as AutoCAD 2021 does (measured), where they ignored both and used the current space: `(entmakex '((0 . "LINE") (67 . 1) (410 . "Layout1") (10 0.0 0.0 0.0) (11 100.0 0.0 0.0)))` on the Model tab makes the line on Layout1 (`(cdr (assoc 410 (entget e)))` is `"Layout1"`; a POLYLINE with its VERTEX and SEQEND and a block reference with ATTRIBs go where their first record says), `(410 . "Model")` on a layout tab makes it in model space, `(67 . 1)` alone goes to the layout last shown, and a `410` that is not text is `; error: bad DXF group: (410 . 5)`.
- **NEW.** AutoLISP `layoutlist` (`("Layout1" "Second")` for the tabs but Model), `initdia` (the next command a routine runs shows its file dialog, the way back from the file dialogs that `command` no longer opens: `(initdia) (command "_.SAVEAS")` opens Save As; the dialogs of HATCH, TEXT and MTEXT still stay on the command line for a routine), `acad_colordlg` (the Select Color dialog on an index colour, giving the index chosen, `nil` for Cancel or where no window shows it) and `startapp` (`(startapp "notepad.exe" "D:/out.txt")` starts the program and gives 33, or `nil` where it did not start). AutoCAD 2021's console has none of them, so they follow its reference.
- **NEW.** The system variable ACADLSPASDOC, 0 at first and kept in the settings: `(setvar "ACADLSPASDOC" 1)` loads `acad.lsp` into every drawing that opens, 0 into the first one only, as AutoCAD 2021 (measured: 0 and 1 are taken, 2 is rejected).
- **NEW.** ActiveX members an office routine calls: the document's `Layouts` (Model and the tabs, `Count`, `Item` by name or index, `Add`), `ActiveLayout` (read and write) and the layout's `Name`, `TabOrder`, `ModelType` and `Block`, `GetVariable`, `SetVariable` and `Regen`, and the application's `ZoomExtents`: `(vla-ZoomExtents (vlax-get-acad-object))` shows the drawing as ZOOM Extents does, and `(vlax-variant-value (vla-GetVariable doc "CTAB"))` is `"Model"`.
- **FIXED.** ZOOM, PAN and the wheel in a viewport whose display is locked move its view in model space while VPMAX has it maximized, as AutoCAD 2021 does (measured in accoreconsole): a locked viewport of view height 100.3 maximized and given ZOOM Extents goes to 80.9 and ZOOM Window to 50, CVPORT staying 3 and no switch to Paper space; ZOOM wrote `Viewport is view-locked. Switching to Paper space.` and zoomed the sheet. VPMIN gives the view it had back and the lock stays. A viewport locked and not maximized still switches, as before
- **FIXED.** A click on the border of a clipped viewport is a click on the viewport for VPCLIP, VPMAX, VPLAYER ? and VPSCALE (AutoCAD 2021 takes it so): with a viewport clipped to a triangle, VPCLIP and a click on its edge asks `Select clipping object or [Polygonal/Delete] <Polygonal>:` where it said `Object selected was not a viewport.`; and a clipped viewport selected on the paper (with its boundary, `2 found`) shows its Viewport Scale on the status bar and its VP columns in the Layer manager, which a selection of two objects hid
- **FIXED.** `add_viewport` (MCP, Remote and Python `add_viewport`) gives the viewport the annotation scale of the scale asked for, where the drawing lists it: a viewport at `1:50` in a drawing whose CANNOSCALE is `1:1` shows the annotative text of `1:50`, where it had the annotation scale `1:1` and hid it. A scale the drawing does not list (`1:37`) keeps CANNOSCALE
- **FIXED.** Layer states keep the layers of external references and a viewport's freeze and overrides, as AutoCAD 2021 writes them (read from a state it saved): `-LAYER stAte Save` of a drawing with the xref layer `grid|GRID` names it in the state (it left it out) and Restore puts its colour back; saved with a viewport worked through, a layer frozen in it carries flag 32 and a layer drawn yellow there is saved yellow, and restored plain it is frozen in the drawing and yellow, as AutoCAD restored it, or restored as viewport overrides in another viewport it is frozen and yellow there
- **FIXED.** SAVE with FILEDIA 0 to another name writes a copy of a drawing that has a file and the drawing stays known by its own, as AutoCAD 2021 does (measured in accoreconsole: DWGNAME stays, the file of the drawing is not touched): `SAVE issue1.dwg` on `master.dwg`, then more drawing and QSAVE, writes `master.dwg` and leaves `issue1.dwg` as it was saved; it renamed the drawing, so that the next QSAVE wrote into the issue copy. The copy leaves the drawing as modified as it was, so that closing it still asks (AutoCAD 2021 reports it unmodified, which would lose the edits since the last QSAVE). A drawing with no file is still named by SAVE, and SAVEAS and the window's Save Drawing As still rename. The copy is a save in its other respects: the handlers of BeginSave and SaveComplete and the reactors of vlr-beginSave and vlr-saveComplete are told (whether AutoCAD 2021 calls them for SAVE to another name is not measured, the reactors crashed in accoreconsole; the copy does what QSAVE does, and each save, QSAVE and SAVEAS too, raises vlr-saveComplete once with the path written), the fields that update on a save are worked out in the copy, it is stamped with the time of the save, and a file it replaces is kept as the .bak with ISAVEBAK 1; the drawing keeps its file, its save version and its own save times.
- **FIXED.** QSAVE, Ctrl+S and the Save As offered for a drawing opened from a DWG take Options' File Save "Save as": with it at AutoCAD 2010, QSAVE of a drawing of 2018 writes AC1024 (measured in AutoCAD 2021, which writes AC1024 and offers 2010 in SAVEAS), where it wrote AC1032 whatever Options said; "Save as" was used only for a drawing with no file. A SAVEAS to another version is kept over it (SAVEAS 2000 then QSAVE writes AC1015, as AutoCAD does), and under a DXF type of "Save as" a DWG stays at AutoCAD 2018 (a difference: AutoCAD offers the DXF type there). The same holds for every save the window makes without a version: a plugin's `SaveAs(path)`, a Remote save and the copy SAVE writes to another name. Options' "Save as" is not kept as the version the drawing was saved as: QSAVE with it at 2010 (AC1024) and then at 2018 writes AC1032, and only a version chosen for a save (SAVEAS) is kept.
- **FIXED.** A big font that is none of the ten AutoCAD names (ghs.shx, hztxt.shx, ksc.shx) is read in the drawing's code page where `$DWGCODEPAGE` is a double-byte page (932, 936, 949, 950, 1361), and a folder before a big font's name is taken off before its name is looked up: a Korean drawing's text `거실` in ghs.shx draws its letters where they were question marks, and `C:\Fonts\gbcbig.shx` is read as GBK like `gbcbig.shx`. A drawing of ANSI_1252 still draws none for a big font of an unknown name. The measuring of dimension text, multileader text and `(textbox)` reads the big font in the same page, so a measured text is as wide as the one drawn. This follows AutoCAD's use of the drawing's code page and is not measured in AutoCAD 2021.
- **FIXED.** `-XREF` Attach and Overlay and XATTACH with FILEDIA 0 take a name typed with no extension as the `.dwg` of that name, as AutoCAD 2021 does (`Attach Xref "grid": grid.dwg`, and `"grid.dwg" cannot be found.` where only grid.dxf is there, measured in accoreconsole), where they looked for `grid.dxf`: with `grid.dwg` beside the drawing, `-XREF A grid` attaches it. A name typed with an extension is taken as typed, so `grid.dxf` still attaches a DXF.
- **FIXED.** A template opened to be edited keeps its description: `office.dwt` described "ISO A3 Company", opened with Open, one layer added and QSAVE, still reads "ISO A3 Company" in the New dialog and Save As shows it in Template Options; it was blank.
- **CHANGED.** The multileader style Standard a drawing is given has AutoCAD's values, as measured in accoreconsole. A new drawing of the presenter's template gets acadiso.dwt's in millimetres (text and arrows 4, landing 8, gap 2, break 3.75, right attachment the middle of the top line) and acad.dwt's in inches (text and arrows 0.18, landing 0.36, gap 0.09, break 0.125), where the metric one had text and arrows 2.5. A drawing with no multileader style (read from a file; the first MLEADER; `CMLEADERSTYLE Standard`; the Manager) is given the Standard AutoCAD gives a drawing it reads with none: text and arrows 4 in millimetres or 0.18 in inches, landing 0.36, break 0.125 and the right attachment underline top line in both (the metric one had 2.5 text, landing 8 and break 3.75); a MLEADER in a metric drawing with no style takes text 4 high (it was 2.5), and the Manager's Standard of a drawing in inches has the imperial values (it was always the metric one). Opening the Multileader Style Manager no longer changes CMLEADERSTYLE of a drawing whose current style is one of its own.
- **FIXED.** PURGE and -PURGE inside the Block Editor leave the block being edited alone, where `-PURGE Blocks *` deleted it (it is used by no INSERT) and BCLOSE then found no block, the work lost: with the editor open on DOOR_900 and a spare block SPARE, `-PURGE Blocks * No` deletes SPARE only, and the PURGE dialog lists DOOR_900 under the objects in use (`Block DOOR_900 is open in the Block Editor.`). BLOCK and -BLOCK already refused to redefine the open block.
- **FIXED.** A new drawing has the multileader style Standard (current) and the table style Standard, as AutoCAD's acad.dwt has them, and `CMLEADERSTYLE Standard` and `CTABLESTYLE Standard` make the style where a drawing has none (a drawing read from a file without them: AutoCAD gives it Standard on opening, measured in accoreconsole) in one undo step, where both were refused with `Cannot set CMLEADERSTYLE to that value.` and a script that set them failed; a name of no style is still refused. A new drawing's saved file holds both styles (`ACAD_MLEADERSTYLE` and `ACAD_TABLESTYLE` with Standard in each).
- **FIXED.** MLEADERSCALE follows the current multileader style as AutoCAD 2021 does (measured through `entmod` and the .NET API in accoreconsole; the Modify dialog itself cannot be run there). A new scale of the current style in the Manager's Modify leaves MLEADERSCALE as it is (it was set to the new scale, so the next MLEADER was drawn at a scale nobody typed): with Five of scale 5 current and MLEADERSCALE 2, Modify to 3 leaves 2, and making Five current again gives 3. While the current style is annotative MLEADERSCALE reads 0 and takes 0 only (`Cannot set MLEADERSCALE to that value.` and `*Invalid*` for 3), the value it held is kept and comes back when the style is no longer annotative (2.5 set, Five made annotative and then not: 2.5, where it gave Five's scale 5), and the drawing file keeps that value.
- **FIXED.** TEXTEDIT and MTEDIT of a TEXT or an MTEXT on a locked layer say `The object is on a locked layer.` and ask for the next object, as AutoCAD 2021 does (measured), where the editor opened on an MTEXT and let its words be typed (a TEXT was refused only when the edit ended).
- **FIXED.** ATTSYNC, ATTREDEF, the Enhanced Attribute Editor (EATTEDIT) and ATTIPEDIT keep the lines of a multiline attribute: an attribute holding `Alpha` and `Beta` on two lines keeps both through ATTSYNC after its definition changed and through ATTREDEF (each came back as `Alpha Beta` on one line, the lines joined by a space), and EATTEDIT and ATTIPEDIT show it as `Alpha\PBeta`, as INSERT offers it, and write what is typed back with its lines (a new line in the editor's box is a `\P`).
- **FIXED.** A ghost dragged by MOVE, COPY, ROTATE, SCALE, MIRROR or a grip edit, and the preview of an entity a command is about to make (RECTANG's rectangle, for one) draw a line, a polyline or an arc with its linetype and, with line weights shown (LWDISPLAY), its line weight, as AutoCAD 2021 does; they were one solid pixel: a DASHED line 300 long moved by MOVE drags with its 15 whole gaps (12.7 on, 6.35 off) and a short one at its end where it dragged solid, a polyline of 0.70 mm drags 2.6 pixels wide where it dragged a hairline, and RECTANG with CELTYPE DASHED previews its edges dashed. The rubber band and the other helper lines stay a pixel wide. A frame of a drag of 900 objects takes the same time (22 ms), and a box drag over 100 000 lines 88 ms, as before. A frame of DASHED lines 300 long laid at random over the view (a pattern 20 pixels long, every line in view, drawn through WPF's software renderer) takes 204 ms for 10 000 lines against 175 ms for the same lines solid, and 1 155 ms for 100 000 against 1 138 ms; lines 0.70 mm wide take 108 and 1 126 ms. A frame draws about 40 000 dashes at most, counted with the scale of the move (a SCALE by 30 counts 30 times as many), and the lines past that are dragged solid with their width (the frame took 298 and 1 990 ms before that limit).
- **FIXED.** A grip edit's ROTATE and SCALE by Reference answered with Points preview the objects turned or scaled at the second point, as the ROTATE and SCALE commands do: a line from (0, 0) to (100, 0) with Reference 0 and the new angle by the points (0, 0) and (0, 50) is drawn turned to (0, 100) before the click, and with Reference 10 and the new length by (0, 0) and (30, 0) drawn scaled to (300, 0).
- **FIXED.** TABLESTYLE Modify and MLEADERSTYLE Modify with the Block Editor open on a block that holds a table or a multileader in that style draw the INSERTs of the block at once, where they kept the old look until the editor was closed (a REGEN drew them right): with a multileader of text height 3.5 in the block PACK and the editor open on PACK, Modify to 6.0 drew the INSERTs in model space and in a layout with words 3.5 high, and with a table the line under its title at 181 where a regeneration draws it at 177. The tables and multileaders of the block the editor shows are drawn again as before and their block is drawn again where it is placed, so the INSERTs are drawn again and no other entity (with the editor open on `<Current Drawing>` the tables and multileaders of model space are drawn again as they were); undo, redo and closing the editor with or without saving draw as a regeneration does. New tests: `Bes1StyleModifyWithBlockEditorTests` (table, multileader, text and dimension styles and a layer's colour, and the tables and multileaders of model space with the editor on `<Current Drawing>`, each after Modify, undo, redo and close, in every space and in the editor's own).
- **FIXED.** A right-click that is Enter (a command runs and its prompt offers no options) takes what is typed in the command line and a field of dynamic input locked by Tab, as the key Enter does: at the radius of CIRCLE with "500" typed, a right click gives a circle of radius 500, where it gave the default and left the 500 in the box.
- **FIXED.** Select Color in Properties opens on the colour the objects have and writes nothing when it is kept: on a red line, Select Color then OK with red unchanged leaves the line red and adds no undo step, where it made the line ByLayer.
- **FIXED.** A Properties edit and the ribbon's boxes of a selection with objects on a locked layer among others change the others and say how many were left (`1 was on a locked layer.`), where one locked object refused the whole edit: three lines, one on a locked layer, Color Red in Properties turns two red. A selection locked whole is still refused, and the API (MCP, Remote, plugins) still refuses a selection with any locked object. The count in the palette is the words of the selection's own; whether AutoCAD 2021 says it there is not measured.
- **FIXED.** The command line's box keeps Ctrl+A for its text while it holds some, Ctrl+C and Ctrl+X while some of it is selected, and Ctrl+V while it holds text or a command waits at a prompt and the clipboard holds text, where they ran SELECTALL, COPYCLIP, CUTCLIP and PASTECLIP and cancelled the command: Ctrl+V at "Specify first point:" pastes `1250,800` into the prompt. With the box empty, Ctrl+C still cancels and copies the objects.
- **FIXED.** Paste To CmdLine runs a blank line of the text as Enter, as a script does, where it dropped it: "LINE", "0,0", "100,0" and a blank line ends the line. The line break that ends the last line is not one more Enter.
- **FIXED.** A PDF holds the pictures the plot makes itself at 288 dots an inch (4 times the 72 of a point, near the 300 the guide says), not 72: an Excel table embedded as an OLE object 40 mm across is a metafile played at 512 pixels across in the PDF (128, and blurred, before; it was never more than the 236 pixels of its own size at 150 dots an inch), up to 2 048 pixels across for a frame of 180 mm or more.
- **FIXED.** A plot draws a fine linetype as dashes: a pattern was drawn solid when its dashes and gaps, each first raised to the least a screen shows (0.5 and 1 point on a PDF page), added up to under 3 points. Dashes of 0.4 mm with gaps of 0.4 mm (a period of 2.3 points) plotted as one stroke; the plot now keeps a dash or gap down to 1/600 inch (0.042 mm) and draws a pattern solid only under 0.085 mm, or where its widest gap is narrower than the pen and the pen's ends are round or square (a pen of 1 mm closes gaps of 0.4 mm anyway, and the PDF no longer holds a stroke for each dash).
- **FIXED.** A dot of a hatch pattern and a POINT of PDMODE 0 plot as dots as wide as the pen, where in a PDF a hatch dot was a square of 1 point and a point a disc of 3 points (1.06 mm): with a pen of 0.25 mm each is a dot 0.7 point across, and a hatch of 15 600 dots writes a file of 95 KB where it wrote 208 KB.
- **FIXED.** A TEXT or MTEXT in a block inserted with X and Y scales that differ is drawn as the block stretches it, as AutoCAD's EXPLODE of the block writes it (measured in accoreconsole; an oblique text and a block turned over differ a little, see the guide), not by the geometric mean of the scales: a text 2.5 high in a block of X 2 and Y 1 is 2.5 high with a width factor of 2 (it was 3.54 high), and in X 1 and Y 2 it is 5 high with a width factor of 0.5; text turned 30 degrees in X 2, Y 1 is 2.77 high, width factor 1.625, leaning -33 degrees. The frame, mask and lines of an MTEXT go through the block's scales too.
- **FIXED.** A hatch of the Outer or Ignore island style is shown and plotted as its style fills it: Outer fills the outermost loop less the islands just inside it, Ignore the outermost loop alone. A square of 100 with an island of 60 and one of 20 inside that, solid, was filled with the island of 60 left empty at Ignore (and the island of 20 filled again at Outer); every loop was filled by the even-odd rule whatever the style said.
- **FIXED.** Scale lineweights scales a lineweight by the plot scale as it is written, not by the millimetres of the sheet to a drawing unit: at 1:2 a line of 1 mm plots 0.5 mm as before, but on a layout set to 1 inch = 1 unit a line of 0.5 mm stays 0.5 mm (it plotted 12.7 mm thick, 25.4 times).
- **FIXED.** Two viewports of a layout that differ only in a layer's VP Transparency each plot their own: a layer at 50 per cent in one and 85 in the other showed 50 in both, the second viewport taking the first one's picture of model space.
- **FIXED.** GeometryHelper 04f9c3f0: a DXF without `$PLIMMAX` reads the paper limits' upper corner as (12, 9), as AutoCAD 2021 does, where it read (420, 297); a flat SPLINE keeps its planar flag (8) and normal right after a scale that differs along X and Y, and after a knot is added.
- **CHANGED.** GeometryHelper 2738964b: a SPLINE whose points lie in a plane carries the planar flag (8) and its normal, and one on a line the linear flag (16), as AutoCAD 2021 writes them (a fit spline in XY is `70 = 1064`, was 1056); an MTEXT without group 72 reads as by style (5), as AutoCAD's `entget` gives, so the Properties palette and LIST show "By style" for such text where they showed left to right, and a DWG saves it as 5. LEADER and QLEADER still write their text left to right (`72 = 1`).
- **FIXED.** `(ssget "X" filter)` with a filter on how an object is drawn (colour 62, linetype 6, lineweight 370, thickness 39, linetype scale 48, visibility 60, true colour 420, shadow mode 284), on the applications with extended data (-3), judges each object on those groups read from its record, not on the whole list `entget` gives (the owner, the subclass markers and the defaults of its type made for every object). On 100 000 lines a filter on colour 1 takes 0.12 s (0.28 s before; a filter on the type takes 0.05 s), one on extended data 0.17 s (0.34 s) and one on `LINE` and layer A or colour 1 0.15 s (0.25 s); the objects found are the same, which a test over 600 random filters, with `-4` operators and relations, checks on every object, attribute and vertex of a drawing. A filter that names any other group (a point, a text, 330, 410) is judged on the whole list as before.
- **FIXED.** The External References palette with Preview on no longer reads the referenced drawing from disk and draws it on the thread of the window at each row selected. In the app the drawing is read and drawn on another thread and the preview shows when it is made: selecting the row of a drawing of 100 000 lines returns in 3 ms (0.25 s before, 0.5 s the first time). The picture of a file is kept (the last 16, by path, time written and size, size of picture and fonts), so that selecting a row again gives it at once (0.4 ms, 0.25 s before), and a file written since is read again. The picture is the one the file gave before.
- **FIXED.** The multileader style Standard, made where the drawing has none (the Multileader Style Manager's New, the first MLEADER, MCP's `add_mleader`), no longer draws the drawing again as a whole. It told a plain change of a table, which dropped the display lists and the index of handles: on a plan of 300 000 lines the next frame took 0.38 to 0.45 s after New (0 s now, the list of model space is kept), 0.41 to 0.47 s after `add_mleader` and 0.39 to 0.47 s after MLEADER (0.05 s now, the one multileader made is added to the list). A multileader cannot be added to a drawing that lacks its style, so none can name the style before it is made; the record names the multileaders that do (none) and draws only them again, and the drawing is as a regeneration draws it in every space, after the edit, its undo and its redo. The edit itself (about 0.2 s on that plan, which any edit of a table takes there) is unchanged.
- **FIXED.** The DesignCenter palette and the tool palettes no longer read a drawing file from disk and draw it on the thread of the window each time a row or tool is shown. A drawing row (its tile and the preview pane) and a block tool of a whole drawing file take the pictures the External References palette keeps, and in the app the file is read and drawn on another thread, two files at a time at most and a file nobody shows any more not at all, and the row, tile, tool or preview pane is told when the picture is made (the pane of DesignCenter shows blank until then, and a read of the pane that has not started is not made once another row is the first selected): on a drawing of 300 000 lines a row returns in 7 to 9 ms (2.5 to 2.6 s before, the file read twice, once for the tile and once for the pane), a tool in 2 ms (1.05 to 1.18 s), and a file read before gives its picture in 0.5 ms (1.14 to 1.15 s); a file written since is read again. The picture is the one the file gave before, pixel for pixel.
- **FIXED.** An object added by a program (Remote or MCP) on a layer the drawing lacks, the styles, linetypes and blocks of a small drawing it brings, a hatch made from handles by MCP on a new layer, and a layer made frozen in every viewport (VPLAYER New frozen) no longer draw the drawing again as a whole. They told a plain change of a table, which dropped the display lists and the index of handles: on a plan of 300 000 lines the next frame took 0.2 to 0.3 s after an object on a new layer, 0.25 to 0.4 s after new styles, linetypes and blocks and 0.26 to 0.37 s after a hatch on a new layer; it takes 0.05 to 0.08 s now after an object on a new layer, 0 s after new styles, linetypes and blocks and 0.005 s after the hatch. The copy of the objects into the drawing also brings, without a word, the layers, linetypes, text styles, dimension styles and blocks that the objects (and the blocks they place) name; each one the copy brought is told as it is made by the commands, so that a layer, text style or linetype that an object drawn already named before there was a record (a line on layer GHOST with no GHOST record, drawn white where a regeneration draws it red) still draws the drawing again. The drawing is as a regeneration draws it in every space, after the edit, its undo and its redo.
- **FIXED.** Dynamic input while a grip is stretched shows the object's own dimensions, as AutoCAD 2021's DYNDIGRIP and DYNDIVIS set them, not the distance and angle from the grip: a line from (0, 0) to (100, 0) with its end grip taken to (150, 0) shows "Length 150.00" and "Length change 50.00" (it showed 50.00 and 0.0), with the angle and the change in angle at DYNDIVIS 2. A polyline vertex shows the segment before it and the one after it, an arc's end its length change and radius, a circle's quadrant its radius. Tab goes from field to field and a number typed into one holds the grip (a length of 200 on that line's end puts it 200 from its start towards the cursor); a plain number typed at a stretched grip now goes into the first field (Length), where it was a distance along the rubber band; one that names no point (a radius of 0, a line shortened below nothing) is refused with "Value must be positive and nonzero." or "*Invalid*" and the prompt waits. DYNDIGRIP and DYNDIVIS, which only held their values before, now set the fields; Tab's reach at DYNDIVIS 1 is our choice, not measured in AutoCAD. DYNDIGRIP 0, or a grip with no dimensions of its own, keeps the length and angle from the grip. The fields stand in a list beside the middle of the rubber band; the dimension lines AutoCAD draws are not drawn yet.
- **FIXED.** At a grip stretch with three or more fields shown (DYNDIVIS 2), a number locked in a third field showed its lock but was ignored: on the vertex (100, 100) of a polyline from (0, 100) to (100, 150), locking 100 and 60 as the two lengths and then 0 as the angle of the segment before it put the vertex where the lengths said while all three fields looked locked. Only two values are held at once (our choice, not measured in AutoCAD): the third lock lets the oldest go (the length 100 here, which follows the cursor again, and the vertex goes to (133.17, 100)), and a length and its change in length, or an angle and its change, are one dimension, the later taking the earlier's place (also our choice). A number Enter refuses (-150 as the change in length of a line 100 long, two lengths of 10 that meet nowhere) now stays in its field, active, for correcting, where the text was lost.
- **FIXED.** LENGTHEN DElta, Percent and Total preview the object under the cursor as the pick will leave it, as AutoCAD 2021 does (DElta 20 over a line from (0, 0) to (100, 0), the cursor on its right half, draws the line to (120, 0), on its left half from (-20, 0) to (100, 0)); only DYnamic previewed. The preview is made by the code the pick runs, so that what is drawn is what is made, and COMMANDPREVIEW 0 leaves it out.
- **FIXED.** A grip edit's ROTATE and SCALE by Reference draw the objects turned or scaled while "Specify new angle" and "Specify new length" wait, as the ROTATE and SCALE commands do: a line from (0, 0) to (100, 0) with Reference 0 and a cursor due north of the base point is drawn at (0, 100), where the click leaves it; the prompts drew nothing.
- **FIXED.** TRIM and EXTEND preview what a fence, a crossing box and, in Quick mode, a path dragged on nothing will cut, as AutoCAD 2021 does: a vertical fence across three rungs between two uprights fades the three pieces between the uprights before the fence is closed, and the cut then takes exactly them. The preview shows what each crossing does to the drawing as it stands: EXTEND draws the objects run on, and an object that an earlier pick of the fence extends, which the cut then takes as a boundary for a later pick, is not one in the preview. The pieces are made by the code the cut runs, those on locked layers left out as it leaves them, and COMMANDPREVIEW 0 leaves them out. A fence across 250 lines of a drawing of 100 000 previews in 11 to 14 ms a cursor move (1.0 s when each of the 250 cuts searched the whole drawing for xlines and rays, which the preview now does once). The preview of the one object under the cursor no longer scans the drawing for xlines and rays at each move either: among 100 000 lines a move took 6 ms and takes 0.01 ms, the xlines found again after each edit.
- **FIXED.** The preview of a window, crossing or lasso box highlights every object the box takes, as AutoCAD 2021 does, up to 100 000; it stopped at the first 2 000, by the order of their handles' text ("FF" after "100"), so that a window over 3 000 lines left 1 000 of them plain. A window over more than 100 000 objects highlights the first 100 000 by the value of the handle ("FF" before "100"), the same ones at every frame. A frame while the box is dragged costs what the highlight costs: over 100 000 lines 88 ms (it was 41 ms with 2 000 highlighted), over 50 000 47 ms (27), over 10 000 11 ms (8); over 300 000 lines 189 ms (111 to 128 ms before, 250 ms with no ceiling), most of it the box's own query of the pick index.
- **NEW.** The system variable CPLOTSTYLE and the commands -PLOTSTYLE and PLOTSTYLE set the plot style new objects take in a drawing of named plot styles, as AutoCAD 2021 does (measured in accoreconsole): CPLOTSTYLE reads `ByLayer` until it is set to `ByBlock`, `Normal` or a style of the plot style table the current layout names (`10% screen` is kept as `10% Screen`); a name the table has not is refused with `"Bogus" is not defined in active plot style table <"Autodesk-Color.stb">.` and `Cannot set CPLOTSTYLE to that value.`; in a drawing plotted by colour it reads `ByColor` and typing it says `(read only)` and `Cannot change CPLOTSTYLE while in color-dependent mode.`. The header holds it as AutoCAD writes it (`$CEPSNTYPE` 0, 1 or 3 with `$CEPSNID`, the handle of the style's entry in ACAD_PLOTSTYLENAME, which a style of the table not yet in the dictionary is given), and every object a command draws then carries it: group 380 of 1 for ByBlock, group 390 with the style's handle otherwise. -PLOTSTYLE says `Current plot style is "ByLayer"` and asks `Enter an option [?/Current]:`, listing `ByLayer`, `ByBlock`, `Normal` and the table's styles for `?` and asking `Set current plot style:` for `Current`. PLOTSTYLE has no Current Plot Style dialog yet and asks what -PLOTSTYLE asks.
- **FIXED.** The Plot Style box of Home > Properties is no longer always greyed on `ByColor`: in a drawing of named plot styles it lists ByLayer, ByBlock, Normal and the styles of the layout's plot style table, shows the plot style of the selected objects (blank where they differ) or CPLOTSTYLE with nothing selected, and a pick sets them as one undo step; in a drawing plotted by colour it stays greyed and reads `ByColor`. The Properties palette with nothing selected shows the same as an editable Plot style row in a named drawing, where it read a greyed `ByLayer`.
- **CHANGED.** The Esc line of a Remote `command` request (`"\u001b"`, which MCP sends to cancel) now ends the running command and the commands it is nested in, as `^C^C` does; it ended only the innermost one. A -LAYER that Esc only takes back to its option prompt is ended whole.
- **FIXED.** A DXF whose header leaves out FILLETRAD, CMLSCALE, SKETCHINC, TRACEWID or the limits opens with AutoCAD 2021's values for a file without them (measured in accoreconsole): a first FILLET of such a file says `Radius = 0.0000` (it said 10.0000), an MLINE is drawn at scale 1 (it was 20, so 20 times wider), SKETCHINC is 0.1, TRACEWID 0.05 and LIMMAX 12,9 (it was 420,297). A drawing that carries the values, as every file AutoCAD writes, opens as it did. This takes effect with GeometryHelper's next update; the templates and the MCP server's new drawing write the values of acadiso.dwt into the header, so they start as before.
- **FIXED.** A new drawing starts FILLET with the radius 0, as AutoCAD 2021's acad.dwt and acadiso.dwt do (measured in accoreconsole; the template had left it to the library, which read 10): `Current settings: Mode = TRIM, Radius = 0.0000`, and the first FILLET of two lines, or of a closed polyline of four sides with Polyline, leaves the corners sharp (4 vertices) where it rounded them with radius 10. The metric, imperial and sample templates write `$FILLETRAD` 0 into the header. The imperial template also starts TRACEWID at 0.05, as acad.dwt does (it was 1).
- **FIXED.** XLINE Offset and OFFSET share one distance, OFFSETDIST, as AutoCAD 2021 does: after OFFSET 7, XLINE Offset asks `Specify offset distance or [Through] <7.0000>:`, and an XLINE Offset by 5 makes OFFSET offer `<5.0000>` (each kept its own before).
- **FIXED.** JOIN asks `Select objects to join:`, and TRIM and EXTEND in Standard mode `Select objects:`, for the objects after the first pick, as AutoCAD 2021 does; they repeated `Select source object or multiple objects to join at once:` and `Select objects or [mOde] <select all>:`. `mOde` is no longer taken there once an edge is picked, as in AutoCAD.
- **FIXED.** FILLET and CHAMFER Polyline take `L`, the object made last: with a closed polyline last, FILLET Radius 5 Polyline L gives 8 vertices (`4 lines were filleted`) where it wrote `*Invalid selection*`; a line, made last or picked, is told `Object selected is not a 2D polyline` and the prompt is asked again. Text that is no point is refused with `Expects a point or Window/Last/Crossing/BOX/Fence/WPolygon/CPolygon/...` as AutoCAD writes it.
- **FIXED.** Esc at a prompt of -LAYER after its option goes back to `Enter an option [?/Make/Set/...]:` and does not end the command, as AutoCAD 2021 does: `-LAYER Set`, Enter, Esc, then M asks `Enter name for new layer (becomes the current layer) <0>:` (M started MOVE before). It holds for every prompt of -LAYER (OFF's `Select objects:`, the name of Make, the value of Color, `?`), and a second Esc ends it. The current layer is told once. Programs that cancel a command (the MCP script tool, Remote, the app when it switches space) press Esc until none runs, so that a -LAYER left at a nested prompt ends too (a routine that waits at it with PAUSE, or started it with `command`, is cancelled by Esc as before). Esc at a corner of a Window inside -LAYER's selection (`OFF`, Enter, `W`) goes back to `Enter an option [...]:` at once, as AutoCAD 2021 does.
- **FIXED.** TRIM and EXTEND in Standard mode offer Undo after a pick that cut nothing (`Does not intersect with the cutting edge.`), as AutoCAD 2021 does; Undo takes that pick back and says `Command has been completely undone.`.
- **FIXED.** SETVAR, `(getvar)` and `(setvar)` know TRACEWID (the width TRACE starts with, kept in the drawing, 1 in a metric drawing and 0.05 in an imperial one), INSNAME (the block -INSERT offers; an insert sets it; a period is none), HPMAXLINES (100 to 10000000, default 100000), HPOBJWARNING (1 or more, default 10000), HPINHERIT and BLOCKEDITLOCK (0 or 1), ATTIPE (OFF or ON) and MAXSORT (0 to 32767, default 1000), with AutoCAD 2021's refusals (measured in accoreconsole): HPMAXLINES 99 writes `Cannot set HPMAXLINES to that value.` and `*Invalid*`, -5 `Requires an integer value.`, MAXSORT 32768 `Requires an integer between 0 and 32767.`; `(getvar)` of each gave nil before.
- **FIXED.** U and UNDO take back the command that ended last, whether it changed anything or not, as AutoCAD 2021 does: `LINE`, `CIRCLE`, `DIST`, `LIST` cancelled and two `U` write "LIST" and then "DIST" and keep both objects (measured in accoreconsole, audit AC-02), where the presenter wrote "CIRCLE" and then "LINE" and emptied the drawing; and a `U` after a `PLINE` ended by Esc says "PLINE" and leaves the layer a `-LAYER M X1` made before it, where it took the layer back. Every command that ends is a step of the undo list, `DIST`, `ID`, `LIST`, `AREA`, `REGEN`, a `ZOOM Previous` with nothing to go back to, a `SETVAR` that kept the value, and one that Esc ended at its first prompt; a command that Esc ended after it drew keeps what it drew, as before. The step of a command that changed nothing holds no edit: it shares the drawing kept before it, so that 1 000 `LIST` and Esc in a drawing of 100 000 lines keep no drawing and allocate 1.5 MB (1 000 `LIST` of an object in 300 000 lines take 0.05 to 0.08 ms each, as before), taking it back reads none, and it leaves the drawing as modified as it was (DBMOD unchanged, as measured). `UNDO 2` counts it ("ID DIST"), a group of `UNDO BEgin` and `End` holds it ("GROUP ID DIST"), under `UNDO Control One` a `DIST` is the step kept, and REDO puts it again and writes its name; like any step it forgets the steps undone, so `REDO` after a cancelled `DIST` says "Nothing to redo". A routine's `(command "ID" ...)` is a step, "GROUP (Lisp Expression)" for a form typed and "GROUP TE" for a `c:TE`, and the forms typed after a `REGEN` join its step; a routine that runs no command is none. U, UNDO, REDO, an unknown command, one refused as it starts and a transparent command inside another make none, and the Block Editor does not count the step of a command that changed nothing as an unsaved change.
- **CHANGED.** One `U` after a `DIST`, `ID`, `LIST`, `REGEN` or any command that changed nothing now takes back that command and no longer the change before it, which the next `U` takes back, as in AutoCAD 2021; the Undo button and Ctrl+Z are enabled after any command. The commands a program types keep making no step where they changed nothing: what a Remote client types, the commands of the MCP server, the `LIST` of `CadInquiry.List` and a command inside a group a tool or a plan opened leave a step only for what they changed, so that an agent's undo takes back the last change and not an inquiry.
- **FIXED.** TABLESTYLE Modify and MLEADERSTYLE Modify apply to the tables and multileaders inside block definitions too, as AutoCAD 2021 applies a style change to every object in the style: with a table and a multileader made into a block by -BLOCK, Modify was refused ("The drawing has no entity 11F." for the table style, "... 120." for the multileader style) because the style listed the handles of every block and the edit looked for each among the entities of the spaces. The tables and multileaders of spaces are planned as before; those of block definitions are one record per block, so that only the INSERTs that draw the block are drawn again, as when LISP writes into a block, and one undo takes the change back and one redo makes it again. A handle the drawing really has not is still refused. New tests: `Tsb1StyleModifyInBlockTests` (the references in model space and in a layout drawn as a regeneration draws them, after Modify, undo and redo; the in-block table's height and multileader's text height; the refusal of a missing handle).
- **FIXED.** Taking objects out of the selection at "Select objects:" (a box drawn with Shift, the Remove option, or Undo) no longer looks for each object in every list the selection keeps: 20 000 objects out of 50 000 gathered by one window took 12.9 s to take out and take 0.02 s, and Undo of that window took 21.2 s and takes 0.04 s (median of three runs; the best were 12.8 s and 0.02 s, 19.7 s and 0.03 s). The objects that stay keep the order they were gathered in.
- **FIXED.** "L" (Last) at "Select objects:" and `(ssget "L")` no longer walk every object of the space: the last selectable object is the one of the highest handle that is not erased, not on a layer that is off or frozen and not paper viewport 1, and the handles are kept in order from one ask to the next, so 200 objects made one after another on a drawing of 30 000 lines, each asked for with `(ssget "L")`, took 4.34 s and take 1.30 s (median of three runs; the best were 4.33 s and 1.26 s, the rest being the 200 edits themselves). The object taken is the same, also where the handles are out of order in the file.
- **FIXED.** -PURGE All and the PURGE window count what uses each object once for all the kinds of a pass, where each kind counted it again by reading every record of the file: -PURGE All on a drawing of 4 000 blocks in use, 180 unused blocks nested three deep, 100 unused layers and 100 000 lines took 2.21 s and takes 1.00 s (median of three runs; the best were 2.19 s and 0.94 s), and the PURGE window on it 0.88 s and 0.61 s. What is purged, in which order, and what is written are as before.
- **FIXED.** The Block Definition window draws the picture of the objects selected from copies of those objects alone, not of a copy of the whole drawing made from its text: on a drawing of 300 000 lines the picture took 0.45 s of the window's thread (median of three runs; the best 0.42 s) and takes under 0.01 s once the code is warm (0.19 s on the first run). The picture is the same.
- **FIXED.** The arrowhead lists of the Dimension Style, Leader Settings and Multileader Style windows draw an arrow of the drawing's own (a block) from that block copied alone, with the layers, linetypes, styles and blocks it needs, not from a copy of the whole drawing made from its text: opening the Dimension Style window on a drawing of 300 000 lines whose style uses such an arrow took 0.55 s and takes 0.09 s (median of three runs; the best were 0.51 s and 0.08 s). The pictures are the same, and the drawing is not touched.
- **CHANGED.** Ctrl+2 and Ctrl+3 are AutoCAD 2021's: Ctrl+2 shows or closes DesignCenter (ADCENTER) and Ctrl+3 the tool palettes (TOOLPALETTES), where they were the Drawings list (DRAWINGS) and the ribbon (RIBBON). DRAWINGS and RIBBON have no key at first, and keep their rows in Options › User Preferences › Command Aliases and Keys to be given one. A settings file saved before, still holding DRAWINGS on Ctrl+2 and RIBBON on Ctrl+3, takes AutoCAD's once, unless the file already gave DesignCenter or the tool palettes another key (it then keeps DRAWINGS or RIBBON where it is); any other command a file has on those keys is left where it is, and a key the file cleared is not put back.
- **NEW.** The other Ctrl keys of AutoCAD 2021's table the presenter has a command for: Ctrl+4 SHEETSET and Ctrl+8 QUICKCALC (each shows its palette when closed and closes it when shown, a command running going on where the palette can be shown with one), Ctrl+L ORTHO, Ctrl+G GRID, Ctrl+B SNAP, Ctrl+F OSNAP and Ctrl+U POLAR (the toggles of F8, F7, F9, F3 and F10, beside them; Ctrl+F works whether or not F3TogglesSnaps is on), Ctrl+K HYPERLINK and Ctrl+Q QUIT (also with no drawing open). Read from AutoCAD 2021's ACAD.CUIX (Ctrl+2, 3, 4, 8, K, L, Q, I) and its shortcut key table (Ctrl+B, F, G, U). Ctrl+I, which cycles COORDS, is left out: there is no such command. In the MTEXT editor and in any text box the keys stay the text's own (Ctrl+B, Ctrl+I and Ctrl+U format, Ctrl+F inserts a field). A settings file saved before gets the free ones once, a key the user set winning.
- **FIXED.** The user's acad.pgp is read at start, for every drawing opened, and REINIT (and RE-INIT with bit 16) reads it again into every drawing open, taking back an alias the files no longer hold and giving back one it replaced, as AutoCAD's REINIT reloads the table from the file: before, REINIT read the file into the drawing it was typed in alone, only added aliases, and a drawing opened later or already open kept its own (a user alias `QQ, *LINE` did nothing until REINIT, and then in one drawing). The files are the first acad.pgp of the folders of Support File Search Path (the drawing's own folder is not looked in) and `%AppData%\OpenCAD2D\acad.pgp` over it; its aliases stay when the settings are applied again.
- **FIXED.** ALIASEDIT (Options › Command Aliases and Keys) writes the aliases changed there back to `%AppData%\OpenCAD2D\acad.pgp` when Apply or OK is pressed, as AutoCAD's alias editor does, so that they survive a restart, and the command line says which file was written: an alias set or changed is written, one cleared is taken out, and the comments, external commands and other lines of the file stay as they are, with its encoding (an ANSI file keeps its accented characters byte for byte), its line endings and the trailing comment of a changed line; a file not there is made with a header and the changed aliases alone, under User Defined Command Aliases. The app never writes into a support folder or AutoCAD's own acad.pgp: clearing an alias that comes from the acad.pgp of a support folder says on the command line that it comes from that file and can only be removed there. A reset to AutoCAD's aliases does not copy AutoCAD's own aliases into the file. An alias acad.pgp holds is not copied into settings.json, so that taking it out of the file takes it out of the app. A file that cannot be written is said on the command line, and the settings keep the aliases all the same.
- **FIXED.** -HATCH Properties with `?` asks `Enter pattern(s) to list <*>:`, lists the patterns that match one to a line with the description (`ANSI31          -  ANSI Iron, Brick, Stone masonry`, SOLID first; the answer is a list of names with wildcards) and goes back to `Specify internal point or [Properties/...]:`, as AutoCAD 2021 does (measured in accoreconsole, audit AC-06); it wrote one line of names separated by commas and asked for the pattern again.
- **FIXED.** The long prompts of TRIM and EXTEND (`Select object to trim or shift-select to extend or` and ` [cuTting edges/...]:`), of PEDIT Edit vertex on a 2D or 3D polyline (`Enter a vertex editing option` and `[Next/Previous/...] <N>:`) and of SPLINEDIT Fit data (`Enter a fit data option` and `[Add/Close/...] <eXit>:`) are broken before their options as AutoCAD 2021 breaks them (audit AC-10); they were one line.
- **FIXED.** SPLINEDIT says `Object selected is not a spline.` for a pick that is none (it asked again with no word), QDIM says `No objects found to dimension.` where Esc ends the selection as it does after Enter, and FILLET Polyline writes `1 was parallel` for an arc that runs on into a line tangent: the closed polyline (0,100), (50,100), (50,150), an arc to (0,150) and a line back, filleted with radius 5, says `2 lines were filleted` and `1 was parallel` (audit AC-11, AC-12, AC-14).
- **FIXED.** A number typed at MEASURE's or DIVIDE's `Select object to measure:` writes `*Invalid*` and ends the command, as AutoCAD 2021 does; it was `*Invalid selection*` and asked again (other text still is). LIST of a line pads the values of its Delta line as AutoCAD does (`Delta X =  30.0000, Delta Y =   40.0000, Delta Z =   0.0000`), and AREA Add or Subtract with Object writes the last Area line and the Total area again after the Enter that ends it (audit AC-13, AC-15, AC-16).
- **CHANGED.** RECTANG with both corners at one place, or in a line, draws the closed polyline of four vertices all the same (eight with a fillet), and MIRROR with the two points of its line at one place copies the objects in place after `Erase source objects?`, as AutoCAD 2021 does (measured in accoreconsole); they refused with `*Invalid* The corners lie in a line.` and `Invalid point: the mirror line needs two points apart.` (audit AC-17, AC-18).
- **FIXED.** XLINE Offset refuses `L` at `Select a line object:` with `Expects a point or Group`, -INSERT of a name that is no block and no file says `"NOPE.dwg": Can't find file in search path:`, the folders searched and `*Invalid*`, PEDIT asks `Select polyline or [Multiple]:` again with no word for a pick on nothing, and the MTEXT of LEADER and QLEADER carries group 72 of 1, as AutoCAD 2021 writes them (audit AC-19, AC-20, AC-21, AC-23).
- **FIXED.** Object snap tracking with ORTHO on holds the cursor on the ortho axis, as AutoCAD 2021 does (measured in acad.exe, a LINE from 30,40 with the point 100,100 acquired and the aperture 10 pixels): a tracking line from a point acquired that passes within the aperture of the cursor puts the point where it crosses the axis, wherever that lies, unless an object snap is within the aperture (the cursor at 100,80 on the upright line x = 100 gives 100,40, where it gave 100,80 off the axis; at 101.5,42 gives 100,40, at 103.1,42.1 only the ortho point 103.1,40), a line along the axis or the crossing of two lines moves nothing off the axis (the cursor at 101,149 with 100,100 and 250,150 acquired gives 30,150, not 100,150). Tracking lines and the polar rays without ORTHO are unchanged. New tests: `OrthoTrackingTests`.
- **FIXED.** The Check for Updates window stays in the middle of the main window as it grows: it opened centred at the height of "Checking" (159 px) and then became 600 px tall for the release notes with its top edge where it was, so on a 1600 x 960 screen (work area 920 px) its lower edge went from 540 px to 980 px, below the work area, under the taskbar, where the Download and Install buttons are. Download from Share (SHAREDOWNLOAD), which grows the same way when a tool is found, is kept centred too. It is now centred again on each change of size (top 160 px, bottom 760 px in that example), over the main window maximised or restored, also on a second monitor with a negative left, and kept inside the work area of its monitor; a window you have dragged stays where you put it.
- **FIXED.** The block INSERT drags while it asks "Specify rotation angle" turns by the angle the click answers with, counted from ANGBASE in the user coordinate system, where it turned by the raw angle of the cursor in the world: with ANGBASE 90 and the cursor due north of the insertion point the drag showed the block turned 90 degrees and the click made it at 0 (measured: the drag's turn and the INSERT's rotation now agree at 0, -90 and 90 degrees for picks east and north, under a UCS turned 30 degrees too).
- **FIXED.** The ghost of a grip edit's ROTATE (hot grip, Enter twice) turns by the angle the click commits, counted from ANGBASE in the UCS, where it turned by the raw world angle of the cursor: with ANGBASE 90 and a pick at (0, 10) over a base point at the origin the ghost of a line 100 long ended at (0, 100) and the click left it at (100, 0).
- **FIXED.** The ghost of MOVE and COPY while they gather objects or ask the second point, and of a grip edit's MOVE, ROTATE, SCALE and MIRROR, drags only the objects the command will change: a line on a locked layer selected with one on an open layer was dragged by the ghost and stayed where it stood on the click.
- **NEW.** The system variables DRAGMODE (0 to 2, 2), DRAGP1 (0 to 32767, 5000), DRAGP2 (0 to 32767, 10), SELECTIONEFFECT (0 or 1, 1), SELECTIONAREA (0 or 1, 1), SELECTIONAREAOPACITY (0 to 100, 25), COMMANDPREVIEW (0 or 1, 1), PREVIEWCREATIONTRANSPARENCY (0 to 90, 60), DYNPIFORMAT (0 or 1, 0), DYNPICOORDS (0 or 1, 0), DYNPIVIS (0 to 2, 1), DYNDIVIS (0 to 2, 1), DYNDIGRIP (0 to 31, 31), DYNTOOLTIPS (0 or 1, 1) and DYNINFOTIPS (0 or 1, 1) exist, with the start and range AutoCAD 2021 gives them (measured in accoreconsole and its window) and its refusals (`Requires an integer between 0 and 2.`, `Requires 0 or 1 only.`), kept in the settings file as AutoCAD keeps them in the registry: `(setvar "DRAGMODE" 0)` used to stop a routine with "AutoCAD variable setting rejected" and SETVAR answered "Unknown variable name.". DRAGMODE 0 draws no ghost of the objects a command drags (MOVE, COPY, ROTATE, SCALE, MIRROR, the grip edits and the block INSERT carries) and leaves the originals of ROTATE and SCALE drawn as they are, and 1 (AutoCAD's "only when DRAG is typed") drags nothing too, as OpenCAD2D has no DRAG keyword; COMMANDPREVIEW 0 draws no preview of the result of TRIM, EXTEND, BREAK, OFFSET, FILLET, CHAMFER and BLEND, and the Command preview box of Options is COMMANDPREVIEW; the others keep their value for a routine and change nothing drawn yet. PREVIEWEFFECT is not added: AutoCAD 2021 has no such variable (`getvar` gives nil in its console and its window).
- **FIXED.** OpenCAD2D opens at its first start (no saved window place) maximised on the main monitor, and with the rectangle it goes back to inside the work area: on a 1 920 by 1 080 laptop at 150 % the window of 1 600 by 960 stood at left -160 and top -134, its title bar and the Minimise, Maximise and Close buttons above the top of the screen; it is now 1 280 by 693 when restored, whole on the screen. The window is still never smaller than 960 by 600, so on a work area lower than 600 (582 on 1 366 by 768 at 125 %) the restored window reaches 18 under the taskbar; maximised it fits.
- **FIXED.** Tool Palettes, the Parameters palette and the Block Authoring palettes open beside the main window where it is, on its own monitor: with the window maximised they were put from the left it goes back to and opened off the screen (restored at 960, maximised on 1 920, Tool Palettes at 2 530), and on a monitor left of the main one Tool Palettes jumped to the main monitor; they are kept inside the work area of the window's monitor (a minimised window that goes back to maximised counts as maximised) and cut to its height (Tool Palettes is 640 high, the work area of a 1 366 by 768 screen at 125 % 582).
- **FIXED.** Twenty-two dialogs designed taller than 590 (Sheet Set Manager, the Dimension, Multileader and Table style editors, Global settings, Command Aliases, Data Extraction, Excel Data Link, Layer Filter Properties, Publish, Security Options, Hatch Settings, Block Definition, Design Center, Group Manager, New View, Quick Select, Sheet Set PDF Publish Options, Attach Reference, Edit Layer State, View Manager and Tool Palettes) open whole on a small screen, as the first ten already did: cut to the work area of their monitor with the title bar and buttons pinned and the body scrolling, where on a work area of 1 093 by 582 (1 366 by 768 at 125 %) their top and bottom, with OK and Cancel, were off the screen. The Dimension, Multileader and Table style editors can be made as low as 480 (660 before).
- **FIXED.** The question about saving at exit or CLOSEALL, the refusal of Bind for unloaded xrefs and Plugin Settings stay inside the work area however long their list is: with 60 changed drawings the Save, Don't save and Cancel buttons were below the screen; the list scrolls (240 high at most in the first two, the work area less the title bar and buttons in Plugin Settings). Tool Properties, the page setup name box and those three, which grow once shown, are moved back inside the work area of their own monitor each time they change size; a window the user resizes is not moved.
- **FIXED.** A loop of AutoLISP `entmod` over the attributes of a block reference, the vertices of a polyline or the entities of a block definition no longer lists every item of every block definition again after each write: the index `entget`, `entnext` and `entmod` find those records by handle was made again whole at every edit, so a title block of 50 attributes in a drawing of 2 000 blocks of 100 lines took 1 757 ms to fill in and takes 84 ms, and 1 000 `entmod` of the vertices of a heavy polyline 42.2 s and 2.1 s (median of three runs; the best were 1 685 ms and 76 ms, 38.3 s and 2.0 s). The index is kept across writes and made again only for a handle it does not know, so a block made since, or an entity erased, is found and left out as before.
- **FIXED.** AutoLISP `entmod` of an entity of a block definition, `entmod` of a layer that keeps its name (colour, flags, linetype, lineweight), `entmake` of a layer and the ActiveX adds into a block definition no longer draw every space again: each was a plain change of a table, which dropped the index of handles and every display list, so 1 000 `entmod` of the lines of a block on a plan of 300 000 lines (the block placed 10 times) and the frame after took 56.0 s and take 0.26 s, and one `entmod` of a layer's colour with the frame 0.43 s and 0.13 s (median of three runs). Only the references to the block (and the blocks that place it) are drawn again, or the entities on the layers that draw otherwise, or nothing for a layer made that no drawn entity names; a layer renamed, or one an entity of the edit names without its being there, still draws every space again. A block open in the Block Editor, or placed by the block open in it, is drawn again with the rest. The display after each edit is what a REGEN draws, item by item (tested with the Block Editor open on the block written, on a block that places it, and after it closed).
- **FIXED.** `tblnext` and `tblsearch` keep their list of a table's records through writes that leave its names as they were, where they made it again after every write to the drawing: a walk of the 10 000 blocks of a drawing that changes a line of model space at each step took 108 s and takes 1.3 s, and one that changes the line of each block 230 s and 0.8 s (median of three runs). The list is made again after a record is added, erased or renamed, a block is freed, or a step is undone or redone, and the walk goes on from where it was, listing the same records in the same order.
- **FIXED.** Making, renaming, deleting or loading a text style, a linetype, a layer, a layer filter, a table style, a multileader style, a cell style, a multiline style or a layout, and renaming a view, no longer draws every space again: each wrote a plain change of a table, which dropped the index of handles and every display list, so the next frame took 0.17 to 0.66 s on a plan of 300 000 lines (3 s on one of 309 134 objects). The lists, the pick indexes and the handles are kept now and the frame takes the list it had (medians of three, before and after: STYLE New 317 and under 1 ms, STYLE Rename of a style a text uses 661 and under 1, LINETYPE Load 274 and under 1, a layer with nothing on it deleted 306 and under 1, layer filters made and deleted 177 and under 1, TABLESTYLE Rename 229 and under 1, LAYOUT Rename 271 and under 1; a layer renamed draws the entities on it only, 179 and 4 ms, and a layout made keeps model space and the other layouts as well). A text or a line that names a text style or a linetype the drawing has not (drawn in the default font, continuous), and a multiline that names a multiline style it has not (drawn as nothing), are still drawn again when one of that name is made, loaded or renamed to, a layer merged or deleted with its objects keeps the lists where every object on it has a record of its own and no Block Editor is open, and a block renamed, a multiline style modified, a layer translated (LAYTRANS) and the STANDARD styles a drawing lacks are drawn again as before. Each is drawn as a regeneration draws it, in model space, the layouts and the Block Editor, after the edit, its undo and its redo.
- **FIXED.** Writing a table style or a multileader style (Modify) draws again only the tables or multileaders drawn in it: the edit already named them as records of their own but also wrote a plain change of a table, which drew every space again (0.26 s here, 3 s on a plan of 309 134 objects). On a plan of 300 000 lines the frame after it took 256 ms for a table style and 260 ms for a multileader style, and takes 4 and 18 ms (medians of three).
- **FIXED.** Saving a block in the Block Editor (BSAVE, and BCLOSE with Save) and redefining one with BLOCK or -BLOCK draw again only the references to the block, and the blocks that place it, where the whole drawing was drawn again: the frame after it took 254 ms and 206 ms on a plan of 300 000 lines with the block placed once, and takes 36 and 7 ms (medians of three). A dynamic block, whose references name a *U block of their own, and the drawing itself edited as a block, are drawn again whole as before.

- **FIXED.** A value DIMJOGANG refuses (below 5 or above 90 degrees), typed over a command at `'DIMJOGANG` or SETVAR, writes `Cannot set DIMJOGANG to that value.`, and one set by AutoLISP `setvar` gives `; error: AutoCAD variable setting rejected: "DIMJOGANG" 0.01`, and changes nothing: it used to throw inside the edit, which took back everything the open command had drawn (three segments of a LINE, then `'DIMJOGANG` 2, left no line and every later segment failed with `The command was taken back after an edit of it failed.`). The range is now checked before the value is stored, as the other refused values of a system variable are.
- **FIXED.** A point filter keeps its Z: `.XY` of `100,200` with `50` at `(need Z):` gives (100, 200, 50), `.Z` of a point typed with a Z or snapped to a 3D object takes that Z, and M2P between (0, 0, 10) and (100, 0, 30) gives (50, 0, 20), as AutoCAD 2021 does (measured in accoreconsole); each lay at the elevation, the Z left out.
- **FIXED.** OFFSET of a polyline (light or heavy) picked on the side nearest one of its corners goes to the side the point is on seen from the whole polyline, as AutoCAD 2021 does (measured: OFFSET 10 of the closed triangle (0, 0), (100, 0), (0, 100) with the point (105, -20) gives (-10, -10), (124.1421, -10), (-10, 124.1421); the open triangle, the closed square picked at (-20, 0), (130, -30), (103, 103) and (100, 100) and an open L likewise): the side was taken from the segment that leaves the corner alone, so a point beside an acute corner, or in line with a side, offset inwards.
- **FIXED.** CIRCLE Ttr and CIRCLE 3P with Tan draw a circle that goes round a circle or arc it touches, as AutoCAD 2021 does (measured in accoreconsole): the circle of 33.0940 round three circles of 10 about (0, 0), (40, 0) and (20, 34.641) picked on their outer rims (the inner circle of 13.0940 was all that was found), the circle of 30 round two circles of 10 about (0, 0) and (30, 0), the circle of 13 round the circle of 5 about (0, 0) and inside the circle of 20 about (2, 0). Of the circles that touch, the one drawn is the one whose points of touching lie the least squared distance from the picks in all (the sum of the distances before, which chose the other circle for picks such as 20 and 170 degrees round two circles of 10 about (0, 0) and (30, 0): (-5, -19.3649) where it chose (35, 19.3649)). FILLET, which AutoCAD takes only outside or inside the shapes, is unchanged; two parallel lines 20 apart with a radius of 10 are no circle in AutoCAD (`Circle does not exist.`), and none here.
- **FIXED.** The hover menu of a grip that is not shown is empty and starts nothing: with GRIPS 0 or on a locked layer `CadGripMenus.Of` listed Stretch and Lengthen and `StartGripAction` started them; with GRIPS 1 the corners 4 and 6 of the revision cloud of a rectangle 60 by 40 (the grips of its sides are left out, the corners keep the numbers 0, 2, 4 and 6) had no menu, the grips being found by place in the list shown and not by their number.
- **FIXED.** Two attribute grips of one block reference dragged together move those two attributes and leave the reference where it is, as each moves alone; with the insertion grip hot as well the whole reference moves with its attributes, as before. Any two of them moved the whole reference.
- **FIXED.** On a layout, an endpoint, centre or other snap of the model space a viewport shows, within the aperture, is taken over the Nearest snap of a paper object, as AutoCAD takes Nearest only where no other snap lies within the aperture; the nearer of two snaps of the same standing still wins. A Nearest of the paper nearer the cursor than the model's endpoint used to win.
- **FIXED.** The Plot dialog's Drawing units, Paper units and Number of copies boxes can be typed in key by key: `25.4` was cut to `25` at the dot, so the next key gave `254` (a plot ten times too large), and a `1` in Copies cleared and replaced by a `2` gave `12`. The box now keeps what was typed (the copies used stay the last good number until it holds one, and Print and a change of printer show them).
- **FIXED.** Closing OpenCAD2D with a sheet set open in the Sheet Set Manager deletes its `.DBL` lock file, as closing the set does; the file used to stay and keep other users on a shared folder out of the set (read-only) until it was deleted by hand. A lock of another user is left.
- **FIXED.** The `python -m pip` and `python -m venv` the app starts for a Python tool's environment run with `-I -X utf8`, so a `pip.py` in the folder the app was started from, or a `PYTHONPATH` or `PYTHONSTARTUP`, is no longer read by them (the UTF-8 mode is said again because `-I` drops `PYTHONUTF8`, and a folder with a letter outside the ANSI page, such as `Thắng`, would fail in pip). The app also takes `PYTHONPATH`, `PYTHONHOME` and `PYTHONSTARTUP` out of the environment of the pip and venv runs (a tool's own run keeps them), so the venv's Python that pip is pointed at runs without them as well.
- **FIXED.** `vla-put-MajorRadius` below the minor radius and `vla-put-MinorRadius` above the major radius of an ellipse are refused with `Automation Error. General modeling failure` and change nothing, as AutoCAD 2021 refuses them (measured in acad.exe with `vlax-put-property` on ellipses made by `entmake`, whole and partial, in the plane of the drawing and tilted, at radii from 0.0001 to 10 000): a 10 by 5 ellipse given `MajorRadius` 3 or `MinorRadius` 12 stays 10 by 5, where the axes were swapped and an arc's angles turned a quarter of a turn. A radius equal to the other makes a circle (`MajorRadius` 5 gives 5 by 5, ratio 1), and one over it by no more than 1E-7 of it is taken as equal (`MajorRadius` 4.9999999 gives 4.9999999 by 4.9999999; 4.999999 is refused). A radius of 0 or less gives `Automation Error. Description was not provided.`. `vla-put-RadiusRatio` above 1 + 1E-7 or below 0 gives `Automation Error. Invalid input` (it was `Invalid argument`), 0 gives `Automation Error. Degenerate geometry`, and one up to 1 + 1E-7 is taken as 1. `vla-put-MinorRadius` below the major radius now keeps the angles of an arc, as AutoCAD does and `vla-put-MajorRadius` already did, and moves its parameters: on the arc of parameters 0.5 to 2 of a 10 by 5 ellipse whose major axis points along (8, 6), `MinorRadius` 2 keeps StartAngle 0.266647 and EndAngle 2.312009 and makes the parameters 0.938788 and 1.751855 (they stayed 0.5 and 2, with the angles moving, before); `vla-put-RadiusRatio` keeps the parameters and moves the angles, as it did.
- **CHANGED.** A plugin (a .dll, a folder of .dll files or a C# plugin given as source, asked about once by its .csproj, the answer kept against the .csproj and its .cs files together) outside the `Plugins` folder now obeys SECURELOAD and TRUSTEDPATHS as AutoCAD 2021 does for NETLOAD (measured in accoreconsole with a .NET assembly: SECURELOAD 0 loads it from anywhere, 1 refuses it outside the trusted folders where nothing can ask, 2 refuses it, and an entry such as `D:\Dev\Labels\bin` trusts that folder only while `D:\Dev\Labels\bin\...` trusts the folders below too). The plugin manager had its own question, "Load a plugin from a folder that is not trusted?", which ignored SECURELOAD and kept a yes for the whole folder for the session. The app now gives the manager the gate AutoLISP and Python use (`CadPluginManager.LoadSecurity`): at SECURELOAD 1 a plugin outside the trusted folders is asked about with **Security - Unsigned Executable File** (Always Load, kept with the file's bytes; Load Once, kept for the run, so `PLUGINRELOAD` of a build made again does not ask; Do Not Load), at 2 it is refused with `... is outside the trusted folders, and SECURELOAD 2 loads from them only. Add its folder to TRUSTEDPATHS.`, and at 0 it loads. A plugin author puts the build folder in TRUSTEDPATHS (`C:\Dev\Labels\bin\...`) to build and reload with no question. The `Plugins` folder beside the app and the manager's own trusted folders stay trusted. A manager given no gate keeps `ConfirmUntrusted` as before.
- **FIXED.** An object read through Remote (`GetObject`, `GetObjects`, `GetObjectsByHandle`, a pick or the answer of an edit) can be given a linetype, text style or dimension style the drawing has but the object does not use: `line.Linetype = "DASHED"`, `text.TextStyleName = "NOTE"` and `dimension.DimensionStyleName = "Plan"` threw "The drawing has no ... named ..." because the copy's small drawing held only the records the object uses (rem8 tried to name every record in each answer and was taken out: an answer grew from 6.3 KB to 23.4 KB at 50 linetypes, 20 text styles and 10 dimension styles, building it cost 234 ms at 1 000 styles, and a drawing with an external reference's records (`grid|DASHED`) threw). Now the small drawing asks the client for a name it has no record of, when one is set (GeometryHelper's new `DxfDatabase.MissingNameResolver`): the client asks the app once for the names (the new request `tableNames`, announced as the feature `tableNames`), holds them, and adds a record of that name alone in the app's spelling (`note` is the style `NOTE`) (the object's own records stay, and the app keeps its own record at the commit, so a dimension style set by name keeps its 3.5 text height). A read costs what it did: one line in a drawing of 1 000 linetypes, 1 000 text styles and 1 000 dimension styles is 5 196 bytes (5 196 before) and 0.4 to 0.8 ms (0.4 to 0.7 before); the first set of a name takes 0.3 to 0.5 ms with 50 styles of each kind and 4 to 7 ms with 1 000, the next 0.03 ms. A name added in the app since the names were held is found (a miss asks again), and `Modify` or `Insert` of an object given a name this way asks again once for each batch and refuses it (`ArgumentException`, nothing queued) where the app purged it since (a purge after that first check of the batch is not caught); with the connection gone setting such a name throws `CadRemoteException` (`ObjectDisposedException` once the client is disposed); letters of either case are the same, a name nobody has is refused as before, and records of an external reference are left out. The wire stays compatible: an older app does not announce `tableNames` and the copy is as it was. Needs GeometryHelper with `MissingNameResolver` (`Lib`).
- **FIXED.** A plan that goes on after a failed step (`run_plan` with `stop_on_error` false) no longer saves and packs the whole drawing again before every step: the savepoint that takes back a failed step's edits alone (rem8) cost a full save and deflate, so 100 `set_properties` steps on 50 000 lines took 502 to 535 ms against 11 to 12 ms for a plan that stops at the first failure. A savepoint is now saved as the undo list saves a step (the runs of bytes the drawing was read as kept where they lie) and packed at once, the blocks of the array the drawing was read from packed one time for every state and only the records edited since deflated: the same plan takes 51 to 55 ms, and 100 savepoints of the same drawing in a group of edits take 16 to 17 ms (934 to 971 ms before, .NET Framework 4.8). The drawing a savepoint reads back is the same text, byte for byte, as before, and a savepoint holds no reference to the array the drawing was read from, so the savepoints a command keeps (the Undo option of TRIM, EXTEND, LENGTHEN, OFFSET, FILLET, CHAMFER and PEDIT, which this makes cheaper too) do not pin the old text of the drawing after a read back: twelve savepoints and six read backs of 100 000 lines hold 8 MB less than at the start (53 MB more when the savepoints were kept unpacked), twenty savepoints of a drawing built in code hold 4 MB (98 MB unpacked) (rem10).
- **FIXED.** HATCH and BOUNDARY, picking a point or selecting objects, take a spline whose control points (or fit points) stand at different heights and project it onto the plane, as AutoCAD 2021 does (measured in accoreconsole with `-HATCH`, a pick point and Retain boundary on, at the top level and in a block): they refused it, so a spline cutting a square or closing an area was left out and the square closed whole. A square of 100 and the cubic of the control points (20, -20, 0), (40, 40, 30), (80, 70, -30) and (70, 130, 0) now picks the part left of the curve in the plan, bounded by the curve from (27.76, 0) to (70.93, 100) (area 5 220.95, the same as for the spline with all four on the floor) and the part on its right (4 779.05); a spline through the fit points (20, -20, 0), (40, 40, 30), (80, 70, -30) and (70, 130, 0) is the cubic AutoCAD fits through them in space (control point (24.28, 3.60, 19.02) and so on, as AutoCAD gave it), whose plan crosses at (23.84, 0) and (78.69, 100); a closed spline at different heights closes the area of its plan, picked inside it, as an island of a room and selected alone; an open one selected with a line between its ends makes the loop of its plan. The loops, the hatch and the boundary kept are at elevation 0 as before (the open spline of a selection kept its heights in the edges of the loop). The same in a block, in a block turned by 30 degrees and stretched by 2, with and without a view. A spline on the floor, or all at one height, is read as before, and a room crossed by a spline of 5 000 control points picks in 67 to 86 ms at height 0 and 74 to 84 ms at 5 (47 to 95 and 67 to 224 before: the same), 41 to 58 ms with the spline at different heights (3 to 5 ms when it was left out). A spline is projected where its control points are on no plane or on one straight line (a degree-1 spline from (50, -10, 0) to (50, 110, 200) cuts the square at x = 50 though the same line, which climbs, is left out, measured), and a rational one keeps its weights; one on a plane that is not the plane of the drawing (a cubic or a conic of three control points in a plane tilted to normal (1, 0, 1), a cubic in the vertical plane x = 50, a degree-1 spline of three control points) is left out whole as AutoCAD 2021 leaves it out, as a line that climbs, a circle, an arc, an ellipse or a polyline whose plane is not the plane of the drawing are still left out.
- **FIXED.** HATCH and BOUNDARY, picking a point, no longer leave a whole block out of the search because one entity of it is refused: a line that climbs more than 1.42E-3 of its run, a circle, an ellipse or a polyline whose plane is not that of the drawing, a shape too small to be read, a polyline of one corner. Only that entity is left out, as AutoCAD 2021 leaves it out (measured in accoreconsole with `-HATCH`, a pick point and Retain boundary on): a block of a square of 100 and a line from (200, 200, 0) to (210, 200, 50) closes the square, so does one whose climbing line (50, -10, 0) to (50, 110, 200) or tilted circle of 40 or tilted ellipse or tilted closed polyline stands across the square without cutting it, a block in a block where each holds such a line, and a MINSERT of two columns whose block holds one (the pick in the second square). The block is no longer left out whole, near or far, with or without a view, and the speed of the pick is unchanged (best of three runs, before and after on the same machine): a room among four blocks of 20 000 lines picks in 136 to 139 ms (140 to 145 before), 137 to 139 ms with the lines 5 up (143 to 157), 161 to 163 ms with the lines 2E-15 up (142 to 177), and 134 to 136 ms in four blocks that each hold a line that climbs besides.

- **FIXED.** SPLINEDIT Close of a spline of fit points, and the MCP tool `add_spline` with `fit_points` and `closed` true, make the closed spline AutoCAD 2021 makes instead of a periodic one: one clamped cubic through the points and the first again (not periodic, group 70 of 1059 for chord knots (AutoCAD writes 1067 for a flat one: the planar bit), 7 control points through four points), the same unit tangent at both ends. SPLINEDIT takes the unit vector from the last point to the second as that tangent, and `add_spline` the tangent the SPLINE command takes when Enter is pressed at its Close (the cubic through the first four points of the ring, by the square roots of the chords). Through (0, 0), (100, 0), (120, 30) and (20, 60) the second control point is (26.6667, -20.0) for SPLINEDIT and (29.9006, -14.7332) for SPLINE and `add_spline`, where the periodic form gave neither (AutoCAD 2021 probed to 12 digits, accoreconsole, three knot parameterizations and flat and tilted points); undo and redo give the open and the closed spline back exactly.
- **FIXED.** `entmod` of a SPLINE of fit points fits the control points, knots and flags again, as AutoCAD 2021 does, where it wrote the groups of the list as they were given and left the control points of the old curve beside the new fit points. The fit points (`11`), the tangents (`12`, `13`) and the fit tolerance (`44`) are the spline: where any group of the curve of the list differs from the spline's, the cubic is worked out anew through the points as `entmake` works it, whatever control points `10`, knots `40`, degree `71`, flags `70` and counts `72` to `74` the list carries (a count left stale is no matter, nor are the flags: the written flags are those of the fit). A list that carries fit points is the whole fit, so a tangent it leaves out is taken out. Moving the third of (30, 30), (70, 30), (70, 70), (30, 70) from (70, 70) to (80, 80) gives the knots 0, 40, 90.9902, 141.9804 and the fourth control point (93.0423, 99.8962), where the old curve stayed; moving the first point of the closed five-point square alone opens it (the last point is no longer the first) with 7 control points, the second (39.9411, 18.2547); adding the tangent (0, 1, 0) at both ends of the closed square makes the second control point (30, 43.3333); a point moved onto its neighbour is one point, and one fit point left is `nil` (AutoCAD 2021 probed to 9 digits, accoreconsole, open and closed splines). On a spline with fit points, a list whose fit points, tangents and tolerance are the spline's own changes nothing of the curve whatever it says of control points, knots, flags, degree or counts, as AutoCAD takes them (the curve the spline holds is kept as it is, one with a fit tolerance above 1E-10 included); fit points given to a spline of control points, of square-root or uniform knots (no fit points written) or a periodic one make a spline of fit points, the cubic by the chord, open and not periodic, 70 1064 (AutoCAD 2021: through (0, 0), (40, 1), (50, 30), (10, 25), (-20, 10) the second control point (14.7598, -4.2409)); the handle stays and one U takes the change back. Not changed: a fit tolerance above 1E-10 (`44`) is written but the curve still passes through the points (AutoCAD fits one that passes near them, for `entmake` as for `entmod`: tolerance 5 through the square gives the second control point (44.5959, 25.9456) where the cubic through the points has (46.0, 25.5556)), fit points that are all one point give `nil` here where AutoCAD makes a spline of one fit point, and a control point moved on a spline of square-root knots with no fit points makes AutoCAD write 70 1288 where it is kept 1096 here (uniform knots keep 1160 in both).
- **FIXED.** `entmake` of a spline of fit points (groups `11`) takes the flags of group `70` as AutoCAD 2021 does, for nothing: the spline is a clamped cubic through the points, closed where the last point is the first again and open where not, never periodic. A list with fit points and no `10` read bit 2 (and 2048) as periodic, so the list AutoCAD gives a closed fit spline without its control points (`70` 1067 with five points, the first again, and the tangents `12` and `13`) made a periodic spline with no fit points, and one of four points with bit 1 set was closed by adding the first point, where AutoCAD leaves it open. Through (30, 30), (70, 30), (70, 70), (30, 70) and (30, 30) every flags value (0, 1024, 1059, 1065, 1067, 3115) now gives the closed cubic of 7 control points, the second (45.7143, 25.7143), and with the tangent (0.7071, -0.7071) at both ends (39.4281, 20.5719); through the first four points alone every flags value gives the open cubic of 6 control points, the second (46.0, 25.5556) (AutoCAD 2021 probed to 9 digits, accoreconsole, flags 0 to 3115, four and five points, start tangent only, tilted points). A list with two fit points or more is now always made from the fit points, whatever control points `10`, knots `40`, counts `72` and `73` and flags it carries (it was made from the control points, the fit points only listed beside them, or, with a `10` and no `40`, refused with `nil`): `entget` lists the refit cubic, as AutoCAD does with a list of stale control points (70 3115, four points: 10 knots, 6 control points, the fourth (78.0, 83.3333, 0.0)). Lists of control points alone, the sqrt and uniform splines OpenCAD2D writes among them, are not changed. A last point 1E-7 to 1E-5 from the first still closes the spline here, where AutoCAD leaves it open.
- **FIXED.** Adding a dimension style (DIMSTYLE New, `-DIMSTYLE` Save of a new name, an `entmake` of a DIMSTYLE, the ActiveX `DimStyles.Add`, the MCP tool `add_dim_style`, a Remote commit that adds one, Design Center) and deleting an unused one (the Manager's Delete, PURGE and `-PURGE` Dimstyles) no longer draw the whole drawing again: each threw away every display list of every space, though a new style is read by nothing but a leader or a tolerance that already names it, and a deleted one (Erase refuses a style any dimension, leader or tolerance is drawn in) by nothing. Now only a leader or a tolerance that already names the style (a leader of a style the drawing had none of is drawn from the new one, as a REGEN draws it), and the INSERTs that draw a block that holds one, are drawn again, and no other list is dropped; where the new style makes an arrowhead block (Dimblk Dot) that an INSERT of the drawing already names, which drew nothing, every space is drawn again, as for a Modify; the lists are the ones a REGEN makes, and undo and redo give the text of the drawing back exactly. On a model space of 204 000 items the display after adding a style took 207 ms and now takes 58 to 75 ms, the delete 576 ms (the style check of the delete itself, 206 ms, is what is left) and the undo 654 ms and now 230 ms. Making a style current (`SetCurrent`, `-DIMSTYLE` Restore) drops no list, as before (pds4).
- **FIXED.** An arrowhead block made while an INSERT of the drawing already names it now draws that INSERT at once, as a REGEN does, in the places that made it without telling the display: setting DIMBLK, DIMBLK1, DIMBLK2 or DIMLDRBLK to an arrowhead the drawing has no block for (`Dot`) from the command line or by `setvar`, the Arrow, Arrow 1, Arrow 2 and Arrowhead rows of the Properties palette on a leader, a dimension or a multileader, DIMOVERRIDE and the dimension overrides of the current style, and the arrowhead of QLEADER Settings. The INSERT of the missing `_Dot` stayed blank until a REGEN, because the edit's record did not say that a block an INSERT names was made; every space is now drawn again where one is, and no list is dropped where none is (pds5).
- **FIXED.** A radius or a diameter with its words at their default place and a leader (group 70 of 36 or 35, group 40 above nought, as other writers record one) no longer moves its words further along the line each time it is drawn again, at both scales of an annotative one, nor stands them wrong after an array, an EXPLODE or a mirror of a block: the picture read the words of its own block back as the place to lay them out by, and the layout stands them past that place, so a radius of 30 at DIMSCALE 50 with scales 1:50 and 1:100 had its words at 512.593, 543.553, 574.513 and 605.473 on four redraws (+34.62 mm along the line each time, the 1:100 picture reading the 1:50 one). Words at their default place are laid out afresh as for a point on the rim, as AutoCAD 2021 does on MOVE (probed, radius and diameter: group 40 of 12 and group 11 at (600, 200) give the fit's place, y 71.466, and a leader of nought, the same after a move of 10 and one back), so the first redraw puts them where a dimension with no leader has them, and each item of an array, the pieces of an exploded array or block and a mirrored copy have them where that layout puts them for their own points; words put by hand (DIMTEDIT, flag 128) stay where they were put.
- **FIXED.** Intersection no longer offers the crossing of two lines of one block reference that stand at different heights: a block holding a line at height 0 and a line at height 10 that cross in the plan gave the point (and so did a block in a block, a reference placed at a height, and every cell of an array), as if they met; AutoCAD 2021's `(osnap pt "_int")` gives nothing there and Apparent Intersection gives the point, as for the same two lines drawn on their own or in two references. Two lines of one reference now meet where two curves of its block that pass through the point and are drawn (not on a frozen or off layer) stand at one height, within the point tolerance (1E-3 by default); the curves are read where the point is, from a list of each block's curves and their boxes kept until the next edit of the file, so that a nested reference far from the point is not entered. Over 34 000 nested references of 20 lines the first snap takes 142 ms (893 ms reading every curve), and a move among 600 crossings of two heights in one block takes 11 ms (1.9 s). The curves of an external reference, curves drawn twice, and the front and back planes of an XCLIP are not told apart, so those still meet as before.
- **FIXED.** The Geometric Center snap (GCE) of a closed polyline with bulge arcs, light or heavy, whose plane is tilted out of the plan (an INSERT turned about X or Y, or an extrusion that is not Z) is the centroid of the tilted shape seen from above: it was found with the arcs taken as straight chords, 2.48 mm off for a 10 by 10 shape with two bulges in a reference with extrusion (0, 0.707, 0.707) and 2.54 mm off turned 30 degrees about X (AutoCAD 2021 gives -105.725, -125.161 and 107.540, 162.535, as now). Only the centroid is found in the plane of the polyline, where its arcs are circles, and carried to the world; a polyline flat in the plan gives the same point as before.
- **FIXED.** U and REDO keep `TILEMODE` and `PSLTSCALE` of the drawing in step with the space shown: the drawing read back for an undo carried the header of the state it was kept as, so after a layout was shown with no step (a space the program showed), or after a LINE made in a layout following a tab step, U left `TILEMODE` 0 on the Model tab (or 1 on a layout) and a Save then wrote a file that reopened on the other space. AutoCAD 2021 keeps the two together (probed in accoreconsole: TILEMODE 0, LINE, TILEMODE 1, LINE, then U four times gave TILEMODE 1 / Model, 0 / Layout1, 0 / Layout1, 1 / Model, and with `CTAB` the two agreed after every U too); the header now follows the space shown after every undo and redo, and the same for the layout's `PSLTSCALE`, with U and REDO otherwise unchanged.
- **FIXED.** HATCH, BOUNDARY and `-BOUNDARY`, picking a point or selecting objects, take the objects that close an area at any height and project them onto the plane, as AutoCAD 2021 does (measured in accoreconsole with `-HATCH`, a pick point and Retain boundary on): a square of four lines at 5, a closed polyline at 5 or at -5 (also one whose normal is (0, 0, -1)), a circle, two arcs, an ellipse, a closed spline or an old-style polyline at 5, four horizontal lines each at a height of its own (1, 2, 3 and 4), two lines at 0 and two at 5, a block whose entities stand at 5 or which is inserted at 5 or both (entities at 2 in a block at 3, a block in a block at 2 in one at 1), and an island at 5 inside a loop at nought, all close the area they close at height nought: the pick found the room round them, or none, for everything off the floor by more than the point tolerance, and left a block of lines 5 up out whole. The only height that matters is a line's climb: one that rises more than 1.42E-3 of its run and more than the point tolerance (0.001) in itself is not a boundary object, at any height (a short line rising 0.0009 over 0.5 is taken at 0 and at 5) (a square of 1000 whose right side rises 1.40 closes, at 1.45 it does not, and at 100 across 0.1 closes and 0.2 does not, as in AutoCAD 2021); a circle, arc, ellipse or polyline whose plane is not that of the drawing is left out as before. The height of the hatch and the retained boundary is the plane of the UCS, not the height of the objects (see the entry on the UCS plane above). Near-nought heights (2E-15) and the speed of the pick are unchanged: a room among four blocks of 20 000 lines picks in 145 ms at height nought, 175 ms at 2E-15 (166 ms before) and now 146 ms with the lines 5 up, where it took 23 ms because those blocks were left out whole.
- **FIXED.** HATCH, BOUNDARY and `-BOUNDARY`, picking a point or selecting objects, take the objects that close an area at any height and project them onto the plane, as AutoCAD 2021 does (measured in accoreconsole with `-HATCH`, a pick point and Retain boundary on): a square of four lines at 5, a closed polyline at 5 or at -5 (also one whose normal is (0, 0, -1)), a circle, two arcs, an ellipse, a closed spline or an old-style polyline at 5, four horizontal lines each at a height of its own (1, 2, 3 and 4), two lines at 0 and two at 5, a block whose entities stand at 5 or which is inserted at 5 or both (entities at 2 in a block at 3, a block in a block at 2 in one at 1), and an island at 5 inside a loop at nought, all close the area they close at height nought: the pick found the room round them, or none, for everything off the floor by more than the point tolerance, and left a block of lines 5 up out whole. The only height that matters is a line's climb: one that rises more than 1.42E-3 of its run and more than the point tolerance (0.001) in itself is not a boundary object, at any height (a short line rising 0.0009 over 0.5 is taken at 0 and at 5) (a square of 1000 whose right side rises 1.40 closes, at 1.45 it does not, and at 100 across 0.1 closes and 0.2 does not, as in AutoCAD 2021); a circle, arc, ellipse or polyline whose plane is not that of the drawing is left out as before. A block that holds a line that climbs is still left out whole, where AutoCAD 2021 leaves out only the line. The height of the hatch and of the boundary kept is the plane of the UCS, not the height of the objects (the next entry). Near-nought heights (2E-15) and the speed of the pick are unchanged: a room among four blocks of 20 000 lines picks in 145 ms at height nought, 175 ms at 2E-15 (166 ms before) and now 146 ms with the lines 5 up, where it took 23 ms because those blocks were left out whole.
- **FIXED.** HATCH, `-HATCH` and BOUNDARY make the hatch and the boundary they keep (the polyline of the kind PLINETYPE asks, or the region) in the plane of the UCS, as AutoCAD 2021 does (measured in accoreconsole with `-HATCH`, Retain boundary on): under a UCS whose origin is (0, 0, 5) a square of lines at 0, or at 5, gives a HATCH with group 10 `0 0 5` and an LWPOLYLINE at elevation 5, where OpenCAD2D made both at 0; `ELEVATION 3` in the world UCS gives 3 and UCS 5 with `ELEVATION 3` gives 8, and in the world UCS with `ELEVATION` 0 the square at 5 still gives 0. Pick internal point, Select objects (a hatch of lines at 0 under UCS 5 is at 5), draW boundary, `HPSEPARATE`, a heavy polyline (`PLINETYPE 0`), a region (`HPBOUND 0`, or a whole ellipse kept, whose exploded lines and ellipse stand at Z 5) and the retained boundary of BOUNDARY and `-BOUNDARY` all follow, and an associative hatch keeps its height when its boundary moves, in the world UCS later too, whatever its loops are made of (lines, arcs and polylines, a circle, an ellipse or a spline: an associative hatch of an ellipse or of a closed spline moved with MOVE kept its loop at 5 where it was left with none, and HATCHSETBOUNDARY and `-HATCHEDIT` Add of an ellipse onto a hatch at 5, or a hatch whose Elevation was set in Properties or read from a file, took the ellipse where they refused it); a draW boundary polyline stands at the height of its first point (an object snapped at 0 or at 7 gives 0 or 7) with the hatch at 5, as AutoCAD 2021 does. A UCS turned out of the plane of the drawing cannot be made current here, so the tilted-UCS cases (AutoCAD finds no area in objects lying in the world floor under `UCS X 30`) are left as they are.
- **FIXED.** -XREF Bind of a large drawing copies its model space into the host in one pass (GeometryHelper 7516deb0): binding 164 layers and 150 000 objects into a host of 300 000 lines took 8.8 s and takes 3.1 s with flat blocks, 4.5 s and 2.6 s with blocks nested 60 deep; the bound drawing is the same, byte for byte.
- **FIXED.** The box of a block reference with blocks nested in it (which ARRAY, ZOOM Extents and the snaps of a reference measure) is taken without writing the shapes out as DXF records first: 300 references of a block nested three deep took 439 ms and take 187 ms (.NET Framework), 291 ms and 90 ms (.NET 10), the boxes the same to the bit.
- **FIXED.** MOVE or STRETCH of the boundary of a clipped viewport with the viewport not in the selection takes the viewport along with its view kept, as AutoCAD 2021 does (probed: boundary 100 by 60 moved by (10, 5), the view's centre stays (1 000, 500) where it slid to (1 100, 550)); it came to light through a selection made in code (Remote, LISP), as a click on either of the pair picks both. A stretch that changes the boundary's shape still fits the viewport to its box with the view's centre moved by the step of the frame's centre; in OpenCAD2D a viewport on a locked layer follows its boundary the same way (not probed in AutoCAD).
- **FIXED.** STRETCH over a viewport clipped by a boundary (VPCLIP) leaves it as AutoCAD 2021 does (probed in accoreconsole on a viewport 100 by 60 clipped by a pentagon, every window displaced by (10, 5)): a window about the whole pair moves both with the view kept, where the viewport followed its boundary with the view slid along (the view's centre 1 100 where AutoCAD leaves 1 000), and a clipped viewport selected before without its boundary stays as it is, view and all, where it was fitted back with the view moved (900, 450 for 1 000, 500). A window about a corner of the boundary stretches it and fits the viewport to its box, as before (110 by 60 about (75, 50), the view's centre moved 50), and a window that crosses the frame alone changes nothing.
- **FIXED.** `-XREF Bind` keeps an associative dimension of the reference tied to the line it was drawn on, as AutoCAD 2021 does (measured in accoreconsole with BINDTYPE 0 and 1): the dimensions came out of the bind tied to nothing, their ACAD_DIMASSOC dropped. A DIMLINEAR snapped to both ends of a line of the reference now holds a DIMASSOC naming the dimension's bound copy and the bound copy of the line (not the handles of the referenced drawing), the dimension and the line each listing it among their reactors. The undo of the bind leaves the drawing as it was and the redo gives back the same bytes. The same holds for every command that copies entities together through GeometryHelper's `WblockCloneObjects`, as AutoCAD 2021 does for BLOCK, an INSERT of a drawing (as a block and exploded at (500, 300)) and WBLOCK (measured): a dimension copied with its objects is tied to their copies; one copied without an object stays tied to that object where the copy is in the same drawing (`-BLOCK` of a dimension and one of its two lines: the second point still on the second line, and a dimension alone stays tied to its lines) and is tied to the copied objects only in another drawing (`-WBLOCK`, measured with one point tied; `PASTECLIP` goes the same way). The points the DIMASSOC remembers move with a copy that is moved after it is made (`PASTECLIP` at another point, `-BLOCK` about a base point, `-WBLOCK`, `REFEDIT`), so they stay at the ends of the copied line. `COPY` is unchanged: it ties a dimension to the copies only, as AutoCAD does. A stretch preview of a line and its dimension draws the same at one cursor point however many points came before (GeometryHelper c978ce29 and the commit after it; `docs/presenter/editing.md`).
- **FIXED.** An `entmod` of a dimension style's record, and a rename of a style (RENAME, the Dimension Style Manager's Rename, the ActiveX `Name` of a style), no longer draw the whole drawing again: each threw away every display list, though DIMSTYLE Modify draws again only what reads the style. Now only the leaders and tolerances that name the style or a child style of it, and the INSERTs that draw a block that holds one (the Block Editor's block too), are drawn again, and every other entity keeps its items; no dimension is drawn again, as AutoCAD 2021 (accoreconsole) leaves the text of a dimension at 0.18 after an `entmod` of its style's DIMTXT to 5.0, after REGEN and after DIMREGEN. The list is the one a REGEN makes, in model space, in a layout, in a block inserted twice, and after undo and redo (the text of the drawing back exactly). ActiveX has no member that writes a style's variables (a style has `Name`), so no other write through AutoLISP was left (pds3).
- **FIXED.** IMAGEFRAME and XCLIPFRAME no longer draw the whole drawing again: only the frames of images and of clipped references read them, so a change draws those entities again (the images of every space, and the INSERTs that draw a block holding one) and keeps every other item as it was. In a drawing of 150 000 objects with 50 000 block references and one picture the screen after IMAGEFRAME took 0.89 to 1.08 s and now takes 11 ms (the command itself 3 ms, from 1 ms, for finding the images); the lists are as a REGEN makes them, after the change, its Undo and its Redo. FRAME, which sets the frames together, still draws the drawing again.
- **FIXED.** A PDF of several layouts with plot transparency on no longer draws model space again for each page: the list of model space made for plotting is the same whichever page asks for it, so the first page makes it and the others take it. Four pages of a layout that shows 100 000 lines took 0.8 to 1.0 s and allocated 248 MB, against 0.2 s and 62 MB for one page, and now take 0.5 s and 81 MB (with 20 000 lines, 51 MB for four pages against 13 MB for one, and now 17 MB). Each page is as a PDF of that page alone has it. The same holds where the plot's draw order differs from the screen's (SORTENTS bits 16 and 32).
- **FIXED.** DIVIDE and MEASURE no longer bring the header up to date for every point: each point was given the drawing's defaults right after the one before was appended, and each append left the header's $HANDSEED and extents to be worked out again. The points are now made first and appended after, in the same order with the same handles: 1 000 points in a drawing of 50 000 lines took 38 to 46 ms and 64 kB of allocation each, and now take 9 to 12 ms and 11 kB each (274 ms against 8 ms in the drawing the slowdown was found in).
- **FIXED.** A drawing with 7 or more PDF underlays no longer reads them again at every regeneration: the cache of PDFs held 6, so 8 underlays pushed each other out in turn. It now holds the 32 most recently used, and a PDF written again leaves no old version behind; a regeneration of 8 PDFs of 4 000 rectangles took 48 to 50 ms and now takes 20 to 28 ms.
- **FIXED.** The MTEXT editor no longer lays the words out and draws every letter again when only the caret or the selection moves: an arrow key, Home, End or a click drew the whole frame again, and the model named the width on every change, which laid the words out again too. A caret move now draws the words from a record of the last frame (made at the second frame after a change, the first being drawn straight as before), so that over 10 000 letters in an SHX style an arrow key takes 0.5 ms where it took 30 ms (5 000 letters 0.2 ms and 9 to 13 ms, 2 000 letters 0.1 ms and 3 to 6 ms; in an Arial style 0.4 ms and 7 ms at 10 000). A typed letter lays the words out once and draws them straight, as before (30 ms at 10 000 letters in an SHX style, 7 ms in Arial); the picture is the same, pixel for pixel, with the caret moved or not. The words of the editor are gathered into runs without joining a string for every letter, the runs the same.
- **FIXED.** LIST and DBLIST past the history's cap give the windows only the lines the history keeps: a command that wrote 4 800 lines put all of them into the history box and then took 4 400 off the top again, and now puts in the last 400. DBLIST of 600 lines in the workspace took 195 ms and takes 63 ms; the history, the box and the lines "since" a mark are the same lines as before.
- **FIXED.** Plotting to PDF cuts the fonts without reading the whole file as text: the glyph subset read the PDF as one string, made a string of every object and of the 144 MB page of a plan of 288 000 items, and a string for every number in it. On that plan the subset took 1.85 s and allocated 1 990 MB and now takes 0.76 s and allocates 135 MB (0.94 s and 0.45 s under .NET 10; 1 999 MB and 118 MB allocated); the page is read as it is inflated, a megabyte at a time, so what is allocated no longer grows with the page. The PDF written is the same, byte for byte, for what SkiaSharp writes (checked on the PDF of that plan and of seven drawings of other kinds). One thing is mended on the way: the old subset skipped a content stream that held no `Tf`, `Tj` or `TJ`, so a second stream of a page with only the `'` and `"` operators had its glyphs cut and its text came out blank; the glyphs of every stream are kept now.
- **FIXED.** Panning and zooming the plot preview no longer draw the plot again at every step: the last picture follows the pan and the wheel, and the plot is drawn again when the button is let go after a drag, or once the wheel has been still for 80 ms (never under a button held still), as the drawing window does. On the plan of 288 000 items a pan step took 0.54 s (2.06 s with transparency plotted) and now takes under a millisecond; the preview at rest is the same picture, pixel for pixel. The frame of a Zoom Window drag is drawn over the picture without drawing the plot again.
- **FIXED.** The Plot dialog, PUBLISH and -PLOT ask a Windows printer for its sheets once while the program runs, not every time: the driver is asked for the margins of each sheet one by one, 0.51 s for the 34 sheets of "Microsoft Print to PDF" at each call, now 0.6 s for the first and nothing after. A printer taken out of Windows, or moved to another port, is asked again, and so is a printer picked again in the Plot or Page Setup dialog, so that a form added in Windows shows after the printer is chosen once more (-PLOT keeps the list until the program is closed). Where the driver cannot be read, the list is now empty and is not kept, so that the next call asks again; it used to be the sheets read so far.
- **FIXED.** Drawing an OLE frame reads the picture out of its binary once: the first display of a drawing read the 310 lines of a frame twice, decoding the hex and parsing the compound file for the picture of a static object and again for the presentation of an embedded one (a sheet of Excel, the usual frame), through `DxfOle2Frame.GetPictureOrPresentationData` of GeometryHelper. On a drawing of 188 MB with 910 frames the first display took 4.9 to 5.1 s and takes 3.4 to 3.6 s on .NET Framework 4.8 (4.1 to 4.3 s and 2.5 to 2.7 s on .NET 10), the 1 012 pictures the same bytes and names; 300 frames of 120 kilobytes are drawn in 0.22 to 0.27 s where they took 0.35 to 0.37 s. The rest is the decoding of the binary itself, once for each frame.
- **FIXED.** -XREF Bind keeps the extension dictionary of each entity it copies, as GeometryHelper now copies it: an INSERT clipped by XCLIP inside a bound external reference keeps its clip (10 of 10 on a plan whose bound drawing lost all 10). An entity brought back by `entdel` (the second call) takes the dictionary it was erased with and leaves no dictionary of the clipped copy behind: a clipped INSERT with a record, erased and brought back, leaves the same 5 DICTIONARY objects, not 7.
- **FIXED.** Changing the colour, layer, linetype or another row of many objects in the Properties palette no longer writes out every row of every object to read the one it changes: the value an object had is now read by its row alone, which is what Undo gives back. On a plan of 309 134 objects the Color of the first 10 000 took 1.4 s and now takes 0.5 s, Layer 2.0 s and now 1.0 s, Linetype 2.1 s and now 1.1 s; on a drawing of 2 374 objects, 910 of them OLE frames, Color took 5.4 s and now takes 1.1 s, Layer 4.3 s and now 0.5 s. The values shown, written and undone are the same.
- **FIXED.** Quick Select no longer writes out every row of every object to compare the one property it was asked for: on the same plan, Layer took 0.49 s and now takes 0.18 s, Color 0.49 s and 0.19 s, and Line Length greater than 1000 (74 083 lines found) 1.6 s and 0.49 s. The objects selected are the same.
- **FIXED.** FIND with Search blocks no longer reads the texts of a block again for every INSERT of it: each block is read once and its matches are handed to each INSERT in the order they came out before, so the results, their order and the INSERT and block each names are the same. On the 13 557-INSERT plan FIND took 2.9 to 3.6 s with or without a hit and now takes 0.31 to 0.38 s, on the 9 322-INSERT plan 0.6 to 1.1 s and now 0.24 to 0.51 s, and on the parking plan of 8 MB 1.8 to 2.9 s and now 0.05 to 0.08 s; a plan of 10 000 INSERTs of 6 blocks with dimensions went from 0.23 s a FIND to 0.02 s. A block that holds an INSERT of itself, and a chain of blocks deeper than 12, are walked as before.
- **FIXED.** Replace All in a table no longer works out the formulas and draws the table again after each cell: the cells are replaced and the table is worked out and drawn once at the end. In a table of 20 rows by 10 columns Replace All of 191 cells took 1.5 s and now takes 0.09 s. A row is now grown only for the new words of the cells, not also for the old words of the cells replaced after the first.
- **FIXED.** The Blocks palette (INSERT) and the Insert gallery no longer copy the whole drawing and draw every block again each time they open, and no longer hold the window while they draw. The first open still copies the drawing once and draws every block once (on a parking plan of 182 blocks that is 12 to 15 s of drawing, on a plan of 214 blocks and 990 000 display items, a 46 MB DWG, 27 s), but the window takes only the drawing's text, 0.03 to 0.2 s, and the copy and the pictures are made one after another off the window's thread, the tiles filling in as they are drawn; closing the palette or the gallery stops those not yet begun. The speed-up is the second open: the copy and the pictures are kept while the drawing is not edited (the copy is let go 20 seconds after it was last used, the pictures are kept to 64 MB, the oldest first), so a palette shown again draws all its tiles at once, where the 182 blocks took 12 s again and the first tile of the 214 took 1.3 s again; two opens in a row on that plan, which held a second copy of 1 GB and reached 4.8 GB of memory, now reach 2.4 GB. The drawing is read only on the window's thread, so an edit made while the tiles are drawn can no longer meet a read of it, and an erase before the first picture no longer makes the next tile copy the drawing again. The pictures are those drawn before, pixel for pixel (checked on all 407 blocks of four plans). A palette shown again after the copy was let go, with its pictures still kept, takes no text of the drawing at all. A drawing edited since is copied and drawn afresh for the next palette or gallery, also for one kept open across the edit that asks for a picture after the copy was let go. A block that nests hundreds of other blocks still takes seconds to draw (2 056 objects nesting 2 061 blocks: 3.4 s, nearly all in copying them), which only the library can shorten.
- **FIXED.** Modifying a dimension style (DIMSTYLE Modify, the Dimension Style Manager's OK, `-DIMSTYLE` Save of a style the drawing has) no longer draws the whole drawing again: it drew again the dimensions of the style and then threw away every display list, though only the dimensions of that style change. Now the dimensions drawn in the style or a child style of it, the leaders and tolerances that name it, and the INSERTs and dimensions that draw a block that holds such a dimension (however deep, through the picture of a dimension too, and in the Block Editor's block) are drawn again, and every other entity keeps its items; the list is the one a REGEN makes, item for item, in model space, in a layout, inside a block inserted twice, annotative, with a draw order table, and after undo and redo. On a plan of 288 087 display items (240 dimensions of the style, 130 of them in a block inserted 7 times) a Dimtxt change took 1.0 to 1.3 s of drawing and now takes 0.09 to 0.12 s, its undo 1.1 to 1.2 s and now 0.08 s; on one of 990 091 items, where 3 517 entities read the style (3 483 of its 7 979 dimensions are in model space) and are drawn again, 5.1 to 5.5 s and now 3.3 to 3.5 s, the undo 3.7 to 3.9 s and now 1.2 to 1.3 s. A plan of 300 000 lines with 10 dimensions of the style took 0.25 s and now 0.03 s. A style no entity reads drops no list. Where a table names a block that holds a dimension of the style, or the style makes an arrowhead block that an INSERT already names, every space is drawn again as before.
- **CHANGED.** For a plugin or a program listening to `CadDocument.Changed`: modifying a dimension style reports `TablesChanged` true with `Spaces` holding the spaces of the entities that read the style (for model space, model space and every layout) and `Handles` those entities, where it named every space and no handle; a style no entity reads reports `Spaces` and `Handles` empty. The handle index and the builder are kept.
- **FIXED.** DRAWORDER and TEXTTOFRONT no longer draw the whole drawing again: the draw order table they write was a change of a table, which dropped the display list of every space. The list of the space is now kept and put in its new order by one walk of its runs, and no other space is touched. On a plan of 309 134 objects (990 091 display items) DRAWORDER of one object took 3.4 s of drawing and now takes 0.15 to 0.25 s, DRAWORDER of 10 000 lines 3.9 s and now 0.18 s, TEXTTOFRONT of all text 3.1 s and now 0.15 to 0.65 s, and the undo of a DRAWORDER 4.3 s and now 0.3 to 0.5 s. HATCHTOBACK and the draw order of the hatch editor still draw everything again.
- **FIXED.** In a drawing with a draw order table an edit is patched in place, as it is in one without: MOVE of one line on that plan took 0.17 to 0.39 s of drawing and now takes 0.01 to 0.04 s, COPY 0.29 s and now 0.12 to 0.24 s. The list keeps the order of the table it was drawn from; an entity added stands last only where the table puts it last, and an entity put back in the middle of its block by OOPS or ENTDEL, a table written since and two entities of one handle are drawn by the walk of the entities, which gives the same picture.
- **FIXED.** ERASE of an object the draw order table lists no longer makes the next frame draw the whole space again: the cleaning that takes the erased object's two groups out of the table writes the table again, which the display list, drawn in the order of the table, took for the table reordered. The table now keeps the same token through that cleaning (GeometryHelper), so the list is patched in place and keeps its order, as it is after the ERASE of an object the table does not list. On a plan of 300 000 lines whose table lists 150 000 of them the frame after ERASE of one line took 0.14 to 0.31 s and now takes 0.007 to 0.027 s; the list, the pick order and the text of the drawing are those of a regeneration after ERASE, MOVE, DRAWORDER, OOPS, Undo and Redo. A table written any other way (DRAWORDER, TEXTTOFRONT, OOPS bringing an object back) is still drawn from again once.
- **FIXED.** -BLOCK and BLOCK of a new name no longer throw away the display lists of the drawing: a new block draws nothing until an INSERT, a DIMENSION or a table names it. On that plan the frame after BLOCK of 5 000 objects with Retain took 3.1 s and now takes 0 ms, and its undo 4.0 s and now 0 ms (0.3 to 0.4 s remain in the undo itself); with Delete the frame took 1.9 s and now 0.2 to 0.5 s. A block that an INSERT, a DIMENSION or a table already names (it was drawn as nothing) still draws them again.
- **CHANGED.** For a plugin or a program listening to `CadDocument.Changed`: DRAWORDER and TEXTTOFRONT report `TablesChanged` true with `Spaces` holding the space whose order changed (for model space, model space and every layout), where they named every space; BLOCK and -BLOCK of a new name report `TablesChanged` true with `Spaces` empty, unless an INSERT, a DIMENSION or a table already names the block, when it names every space as before. The handle index is still dropped by a new block.
- **FIXED.** REFEDIT and REFCLOSE no longer draw the whole of model space again: only the references that draw the block being edited (the INSERTs of it, and the INSERTs, dimensions and leaders of the blocks and arrowheads that place it, in every space), the copies of the working set and the copies REFCLOSE erases are drawn again, and every other object keeps its display items; REFSET, which only writes the pairs of the working set, draws nothing again. On a plan of 309 134 objects, REFEDIT of a block placed three times took 2.8 to 3.2 s of drawing and now takes 0.01 to 0.12 s, and REFCLOSE Discard 2.5 to 2.8 s and now 0.01 s; of a block placed 4 836 times and used as the arrowhead of 2 299 dimensions (7 163 references to draw) REFEDIT took 2.9 to 3.5 s and now 1.5 to 2.0 s, and REFCLOSE 2.6 to 2.8 s and now 1.2 to 1.7 s. The two commands now spend 0.06 to 0.09 s on that plan finding the references that draw the block, twice each. On a plan of 300 000 lines the frame after REFEDIT took 0.21 to 0.27 s and now takes 0.01 s, and after REFCLOSE 0.16 to 0.20 s and now 0.01 s. The edit of an external reference still draws every space again.
- **CHANGED.** For a plugin or a program listening to `CadDocument.Changed`: REFEDIT, REFCLOSE, ARRAYEDIT Source and ARRAYCLOSE of a block of the drawing report `TablesChanged` true with `Spaces` holding the spaces that hold a reference to the block (an INSERT, a dimension, a table, a leader or a multileader that draws it) (and the space of the copies it makes or erases, and every layout where model space is among them), where they named every space; REFSET reports `TablesChanged` true with `Spaces` empty, for an external reference too. The open and close of an external reference's edit name every space as before.
- **FIXED.** MIRROR (Erase old objects No) of many dimensions no longer copies the picture of each dimension only to draw it again over the copy: the copy is given a picture with nothing in it, which the redraw fills, and Undo no longer pays for the entities the copy would have left erased. For 1,000 dimensions of a plan of 309,000 objects the command takes 2.9 s where it took 4.0 s, and the step kept for Undo 77 ms where it took 473 ms.
- **FIXED.** MIRROR of a radius or a diameter whose words stand at their default place past a leader (a leader of 12, not moved by hand; AutoCAD 2021 writes a picked radius with its words put and a leader of nought, so this one comes from other programs) now stands the words where the mirror of the original's words is, with Erase old objects Yes or No, annotative or not: the picture was still in the system of the turned-over normal when the normal was put back up, and the words were read from it there, so a radius of a circle of 30 at (400, 50) mirrored across x = 0 stood its words at (263, -279), about 780 mm from where the mirror of the original's words is (-439, 72). A dimension the file gives no block of its own (flag 32) or places by group 12 keeps its picture where it was when it is moved, and is laid out as before.
- **FIXED.** COPY, MIRROR and ARRAY of OLE frames (Excel sheets, pictures) no longer read the picture of each copy out of its binary again: a copy has the picture of its original, as its binary differs from the original's only in the corners. On a drawing of 910 sheets, the screen after COPY takes 0.12 s where it took 3.9 s, and the command 4.4 s where it took 5.4 s.
- **FIXED.** The screen after an Undo or a Redo of an edit that touched many OLE frames (Excel sheets, pictures) no longer decodes the picture of each frame again: undo and redo read the drawing again, so every frame is a new object, and each now finds its picture by the content of its binary (the groups 310 after the 124-byte head the picture is not read from, hashed from the bytes of the record; the same with or without carriage returns), which the drawing keeps, up to 128 MB for a drawing, the one used longest ago let go first. On a drawing of 910 sheets, the screen after the Undo of a MOVE of them all takes 0.56 s where it took 4.6 s, after the Redo of it 1.0 s where it took 5.0 s, and after the Redo of a COPY of them all 1.7 s where it took 5.5 s; the first screen takes as long as before (5.2 s), 128 of its pictures being the same as others. A frame whose binary differs by a byte is read again, and the pictures drawn are the same. A timing test covers 80 pictures of 400 by 300 pixels (0.10 s after the Undo where the first screen took 0.36 s; it took 0.42 s).
- **FIXED.** ARRAYRECT, associative, no longer find the box of the objects twice, once for the spacing and once for the base point: 1,000 block references took 10.5 s for the command and take 5.8 s, and 1,000 dimensions 4.6 s and 4.1 s. The array is the same, bit for bit.
- **FIXED.** One small edit of a big drawing opened from a DWG no longer takes 60 to 85 ms for the undo step, and edits one after the other no longer make a copy of the whole drawing each. Saving the drawing for the undo list looked at every record of it for the pointers to objects the DWG reader leaves out (they are never saved), and each edit began a reading ahead of the drawing for the next undo that made an array of the whole drawing (185 MB) and threw it away at the next edit. The records that can hold such a pointer are found once (in GeometryHelper), and a reading ahead that an edit asks for waits 75 ms for quiet, and does not begin if another edit comes first; an undo asked within those 75 ms reads the drawing itself at once, and one asked a little later waits for the reading begun, so an undo soon after an edit can end up to 75 ms later than before. In a 46 MB DWG (309 000 entities, 185 MB of text), one line added went from 82 ms to 1.0 ms, and 200 lines added through the MCP server (`add_line`) from 18.0 s to 0.31 s, allocating 0.23 GB where it allocated 36.8 GB and with no full collection where it had 49; in a 7.9 MB DWG (44 MB of text), 15 ms to 0.7 ms and 3.4 s to 0.20 s. Every saved byte, and every undo and redo, is as it was.
- **FIXED.** `-XREF Unload` under VISRETAIN 0 no longer reads the whole drawing twice for each layer and each linetype of the reference it takes out: the layers the drawing is not on are told from the rest in one read, erased together, and the linetypes then in one read for the names its objects draw with and one for the objects that point at them. On a plan of 309,134 objects (608,324 records) unloading a reference of 164 layers and 28 linetypes took 78.8 s (62.6 s in the first audit) and takes 2.5 s; a synthetic drawing of 200,000 lines and a reference of 150 layers and 30 linetypes takes 0.4 s, where it took 13.8 s. What is taken out and what is kept, flagged unresolved because an object of the drawing is on it, draws with it or points at it, is unchanged, and so are the undo step and the saved file (the same bytes on the plan above under VISRETAIN 0 and 1).
- **FIXED.** `-XREF Bind` (BINDTYPE 0) no longer rewrites the whole copy of the reference once for each of its blocks and dimension styles to give them their new names (`grid$0$TAG`): each table is renamed in one walk. A reference of 182 blocks and 14 dimension styles, a drawing of 43 MB, took 20 s (24 s in the first audit) and takes 6.5 s, and a synthetic reference of 150 blocks and 20 dimension styles takes 1.2 s where it took 6.3 s; the rest is the records being merged into the drawing. The names, every INSERT, dimension and arrow that refers to them, the undo step and the saved file are unchanged (the same bytes on that plan).
- **FIXED.** COPY and MIRROR of a great many dimensions, and COPY of OLE frames, pay less inside the core library (GeometryHelper): the name of the picture each dimension is given (`*D12001`, `*D12002`, ...) is no longer sought from `*D1` up for every copy, the drawing's placed blocks are no longer forgotten each time a picture is added or an extension dictionary is made, and an OLE frame's record of 900 000 bytes is read and written once for its corners and not at all for a space it is in already. 1 000 dimensions copied in a drawing of 309 000 objects take 1.5 s, where they took 3.1 to 4.2 s; the 1 000 mirrored, 3.6 to 4.8 s where they took 5.6 to 6.6 s; the 910 OLE frames of another drawing, 2.1 s where they took 4.8 s. The drawing saved is the same byte for byte, and so are the names of the pictures and their order, after an erase or an undo too. A timing test covers 1 000 dimensions copied in a drawing of 10 000 pictures (0.34 s, where it took 1.55 s).
- **FIXED.** Setting CANNOSCALE with ANNOAUTOSCALE on (the scale added to the annotative objects of model space) no longer asks every INSERT, one by one, whether it is annotative: an INSERT is annotative as its block is, and the answer reads the block's extended data and then the dynamic block's, so on a plan of 13,557 INSERTs it took 6.7 s of the 8.5 s the command took (492 us for each). The answer is now found once for each block and kept for the run, with the same objects given the scale. On a plan of 7,503 objects (3,002 annotative) three of whose blocks hold 400 extended-data groups each, the run that gives the scale takes 0.20 s, where it took 0.58 s, and the same run when every object already has it takes 0.07 s, where it took 0.46 s.
- **CHANGED.** For a plugin or a program listening to `CadDocument.Changed`: GROUP, UNGROUP, GROUPEDIT, the Group Manager and the data link edits (create, edit, rename, delete, write back) now report `TablesChanged` true with `Spaces` empty, where they named every space of the drawing, because the display lists and pick indexes of the spaces are no longer dropped for them. A handler that redrew the spaces named for such an edit has nothing to redraw; one that reads the groups or the data links still hears the edit, and finds it in `Records` (kind `TableChanged`, property `Group`, `Ungroup` or `Data link`).
- **FIXED.** GROUP, UNGROUP, GROUPEDIT, the Group Manager and the data link edits (DATALINK create, edit, rename, delete and write back) no longer throw away the whole drawing's picture and draw it again: they only write a dictionary of the drawing (the groups, the data links), which nothing drawn reads, but they were recorded like a change of a layer or a style, so the display list and the pick index were dropped and made again for the next screen. On a plan of 309,134 objects (990,091 display items) the screen after GROUP of 1,000 or 10,000 objects took 4.3 to 4.7 s, after UNGROUP 4.7 to 4.9 s, after a data link made 4.1 to 4.7 s, and after undo or redo of them 5.1 to 6.0 s; it now takes 0 ms, the display list and the pick index being kept (the canvas still paints from the kept list, and undo and redo still read the drawing back) (AutoCAD 2021: `-GROUP` of 10,000 objects 31 ms). The groups, the pick that takes a group whole, undo and redo and the saved file are unchanged. The one case left that draws again is a drawing with no dictionary of named objects, where the first group makes it by reading the drawing again.
- **FIXED.** Closing a drawing now gives back the memory of the last drawing shown on the canvas: a thread that draws the canvas in bands kept the last frame it drew, and with it the whole drawing, alive until a later frame happened to run on that thread, so after the drawing was closed and the memory collected, a plan of 45 sheets still held 672 MB and a smaller plan 262 MB, and the next drawing opened with the old one still in memory. After closing, 8 MB of a 672 MB drawing and 7 MB of a 262 MB drawing are left, the same as when the drawing is never shown. Drawing a frame takes as long as before (a plan of 45 sheets, median of 14 frames: 111 ms before and 113 ms after at the full view).
- **FIXED.** Dragging a lasso, or picking by WPolygon, CPolygon or a polygon in `ssget`, over a big area no longer takes seconds for each mouse move: every segment of every object in the area was tested against every edge of the polygon, so the cost grew with the corners of the lasso as well as with the objects. The edges are now filed in bands by height, so a point or a segment looks at the few edges near it, and an object that no edge comes near is taken whole or left whole without testing its segments. The objects chosen are the same, in the same order, except that a window polygon now takes a clipped object whose only visible part is a sliver below the point tolerance, as a rectangle window takes it. On a plan of 309,000 objects, a window lasso of 120 corners over 0.6 of the plan's width takes 47 ms where it took 1.8 s, and over the whole plan 0.36 s where it took 12.8 s; with 360 corners the whole plan takes 0.36 s where it took 34.8 s. A crossing lasso of 360 corners takes 26 ms where it took 5.5 s (0.6 of the width) and 0.24 s where it took 2.9 s (the whole plan).
- **FIXED.** `-HATCH` with Create separate hatches no longer takes minutes to put each hatch in the draw order: each hatch read the draw order table of the whole drawing and sorted it about three times and wrote it once, so the time grew with the hatches times the objects of the drawing. The draw order is now worked out once for the whole run and given to the table once, with each hatch put where it was put before (to the back, to the front, behind or in front of the lowest or the topmost object of its boundary, the hatches before it and the polylines kept by HPBOUNDRETAIN counted as they were). 200 separate boundaries in a plan of 30 000 lines took 13.0 s at the default draw order (behind the boundary) and take 0.20 s (to the back 10.3 s and 0.10 s, to the front 3.5 s and 0.18 s, in front of the boundary 13.2 s and 0.20 s; HPDRAWORDER 0 never read the table and takes 0.07 s as before), and in a plan of 100 000 lines 44 s and 0.9 s. The drawing saved is byte for byte the same for every draw order, with and without HPBOUNDRETAIN and a draw order table already in the file (40 runs compared by the text of the whole file).
- **FIXED.** Snapping over a block reference that holds a great many objects no longer freezes when Intersection, Geometric Center or Insertion is a running snap. Intersection (on by default): the first crossing of two lines of one reference read the height of every object in its block, 30.6 s for a reference of 169,570 objects with 34,072 references to other blocks in it; the crossing is now decided from the curves where it lies, without the height of every object, 142 ms for the first one among 34,000 nested references of 20 lines (see the Intersection fix at the top of this list). Geometric Center (off by default): each move over such a reference took 5.1 to 10.2 s, because every nested reference was placed again to learn whether a closed polyline with a bulge lay near the cursor (most of it for the 5,784 of the 34,072 references whose blocks hold one); the closed polylines of a block are now listed once, 0.6 s the first time, and the move takes 1 to 4 ms after. The list is dropped after every edit of the drawing, any edit, so that 0.6 s comes back once after each edit, on the next move over that reference. Apart from the two fixes below, the centroids found are the same. Insertion (on by default): at a point with 47,839 items of the reference under the cursor, 0.6 to 1.4 s went on offering the reference's 176 insertion points once for each item (8.4 million offers); each is now offered once, which takes 40 to 147 ms there (Endpoint takes 37 to 43 ms at the same point), and the point chosen is the same. The first crossing between a line of such a reference and another object still reads the block's heights (2.1 to 2.5 s for a block of 9,941 objects).
- **FIXED.** Geometric Center on a block that holds an array (MINSERT) of a block with a closed polyline now finds the polyline in every cell of the array, each at its own centroid, as AutoCAD 2021 does; it used to find none of them. A block of two columns spaced 50 apart gave nothing at either pocket, and gives both. An array placed directly in the drawing now gives the centroid in every cell too, where only the first cell was searched; only the cells whose box lies near the cursor are visited, so that a move over an array of 300 by 300 cells of a block with 50 pockets takes under a millisecond where visiting every cell took 1.1 s. (Timings of this entry: one run on a shop drawing, the 169,570-object reference, before and after.)
- **FIXED.** Geometric Center no longer loses a closed polyline because of what stands beside it in its block. A block that held a circle, or an arc, next to the polyline was left out of the search whenever the scale of an outer reference followed the turn of an inner one (so that the circle could not be given a box); the polyline is now found, at the centroid its placed copy has.
- **FIXED.** HATCH and BOUNDARY, picking a point, no longer leave out every block whose lines, arcs, circles or polylines lie a hair off the floor (a height of 2E-15 for nought, as a drawing moved and turned leaves it): such an INSERT was refused whole, so a pick in an area closed by block objects found no area, or a bigger one than AutoCAD 2021 does. An object whose heights are within the point tolerance of the floor (0.001 mm by default, as the core library reads a plan) now closes an area as one at height nought does, in a block as in the space; one that stands higher (0.01 up, or 5) closes it as well (the entry at the top of this section). The same change reaches CAL: `rad` on a polyline at an elevation of 2E-15 (up to the point tolerance) now answers the radius of the arc segment nearest the pick, where it answered "Improper type of object picked." for it; at an elevation of 0.01 or 5 it answers as before. A direction stays exact (a RAY or XLINE rising by 2E-15, the end of the major axis of an ELLIPSE, an extrusion that is not (0, 0, 1) or (0, 0, -1) to the bit). On a car-park plan of 309,000 objects, picks in a sharp triangle 950 by 2,540 mm that blocks cut now give 479,952.8 mm² at three points (AutoCAD 2021 gives 479,952.8; it was 603,250.0) and 557,048.3 mm² at two others (AutoCAD 2021 gives 557,134.9 at two points of the same area; it was 603,163.4); picks that no block comes near give what they gave (72,000.0, 84,000.0 and 1,377,671.4 mm², the same as AutoCAD 2021), in the same 0.7 s. The area of the whole plan, 504 m by 356 m, is now closed by the outline of the building (9,722.8 m²) and no longer by the 24 loops that remained with the blocks left out (137,386.3 m²), and takes 7.6 to 8.8 s where it took 0.8 s, since the 309,000 objects of its blocks are now read.
- **FIXED.** Picking a point inside an area for HATCH and BOUNDARY no longer copies and moves every entity of every block that may reach the area before looking at which of them can bound it. An INSERT is now exploded keeping only the entities of its block that can reach the area (checked level by level for blocks in blocks), and none of the OLE pictures, nor, where the INSERT is placed alike along its axes, the dimensions, multileaders, leaders, points, solids, rays, xlines, tables, images and wipeouts, are copied at all. A block of 20 000 lines whose box covers a room 100 by 100 but none of whose lines comes near it cost 1.2 s to find the room and costs 0.14 s. On a car-park plan of 990 000 objects, a room 0.5 m across took 27 s and takes 0.6 s (1.3 s the first time; the rest is reading the 990 000 objects), and the area of 504 m by 356 m on it took 31 s and takes 1.4 s; on a plan of 22 868 objects whose blocks hold OLE pictures of 500 KB, a room 140 by 140 took 2.1 to 3.7 s and takes 4 to 12 ms (7 to 179 ms the first time); on a shop drawing, a room 42 by 42 took 26 s and takes 1.2 s, and an area 98 m by 36 m holding 834 islands 24 s and 1.8 s. The areas found are the same, loop by loop and corner by corner, and the hatch saved is byte for byte the same. What the finder refuses (a line that climbs more than 1.42E-3 of its run, a shape too small to be read, a polyline of one corner, in the block or in a block nested in it) is left out alone, the rest of the block still closing what it closes (the entry at the top of this section). The plans above hold blocks whose lines lie 2E-15 above the floor, so that every one of those INSERTs was left out of the search whole, and was seen at the first line, without copying the rest; the entry above takes such blocks into the search. The one difference is an OLE picture the library cannot copy (a damaged one), which no longer takes its INSERT out of the search.
- **FIXED.** Changing a dimension-style row of many dimensions at once no longer asks the whole drawing, for each dimension, whether another dimension draws with the same picture: the answer is counted once for the command and kept right as the command gives dimensions pictures of their own. On a plan of 309,000 objects, Properties (Arrow size) on 100 dimensions takes 1.8 to 2.3 s where it took 12.8 s, on 1,000 dimensions 4.5 s where it took 107.7 s (Text override on 100: 1.0 to 1.4 s where it took 13.1 s), `DIMEDIT` Rotate on 100 dimensions 1.8 to 1.9 s where it took 12.0 s (AutoCAD 2021: 16 ms), `MATCHPROP` of a dimension onto 100 others 1.7 to 2.1 s where it took 11.9 s, and `MOVE` of 200 lines with the dimensions tied to them 0.4 s where it took 21.8 s; `DIMTEDIT`, `DIMSPACE`, `DIMOVERRIDE`, `STRETCH`, `DIMBREAK` and every edit that moves the objects dimensions are tied to ask it the same way. What is left on one dimension (1.7 s) is the command's own cost on a drawing that size, not the dimensions. Which dimensions get a picture of their own is as before, picture by picture (two dimensions drawn with one picture that are changed together: the first is given a copy, the second then finds its picture alone and keeps it), and the saved drawing is byte for byte what it was.
- **FIXED.** Purge Layers in the LAYWALK window no longer takes seconds for every layer it deletes: each layer was deleted by an edit of its own, which read the whole drawing for the layers it is drawn on, kept a copy of the drawing for undo and told the window the drawing had changed. In the window, 20 of the 26 empty layers of a plan of 309 000 objects on 355 layers took 19.5 to 25.7 s (`-PURGE` Layers in AutoCAD 2021: 0.34 s) and now take 1.2 s, and 6 layers of a second large plan took 1.8 s and now take 0.39 s; in the engine alone the 20 layers take 0.45 s where they took 5.0 s, and 20 empty layers of a drawing of 100 000 lines 0.2 s where they took 3.2 s. The layers chosen are deleted in one edit, so one Undo takes back every layer purged, as one U does after `-PURGE` Layers in AutoCAD; the layers in use, the current layer, 0 and Defpoints are kept, a layer a viewport freezes is thawed there and deleted, and the saved file is the same as when the layers are deleted one at a time (checked on both plans by the text of the whole file). The window still draws the drawing again once after the purge.
- **FIXED.** QDIM, CHANGE and Check Spelling (SPELL Change all) no longer take seconds on a big drawing: every object they changed was a change of the drawing of its own, announced to the whole window, which counted the drawing's entities again for the line under the file's name and read every layout for viewport clips each time. On a drawing of 309 000 objects QDIM Continuous of 500 lines took 20 s and now takes 4 to 6 s (998 changes announced, now 1; what is left is the making of each dimension), CHANGE of 250 lines 4.3 s and now 0.16 s, and SPELL Change all of 100 texts 2.3 s and now 1.1 s (0.9 s of it the check itself); 250 edits of one command on a drawing of 50 000 lines took 0.3 s with the window attached and now take 0.02 s. The commands announce one change and the drawing saved after each is the same file as before; U takes back the whole command as it did. CHANGE still changes a line on its own when something follows it (an associative hatch, a dimension, a constraint, a clipped viewport), so that a hatch whose two boundary lines are moved keeps losing its associativity as before. A QDIM that makes nothing announces nothing. The line under a file's name is worked out when it is read and shown once for the edits that follow one another.
- **FIXED.** Two installs of a tool from Share into one folder, or an install that finished while another began, no longer fail now and then with "Cannot create a file when that file already exists": the clean-up that gives an old version back to a tool folder that has gone missing also ran while the folder was gone for the moment between the two renames of an install, and put the old version in the place the install was about to rename the new one to. It now looks again under the folder's install lock, without waiting for it; where an install owns the folder at that moment the old version is kept for the next clean. A cut-off install is still repaired as before.
- **FIXED.** Dragging the insertion grip of a block reference no longer freezes for seconds at each mouse move: the preview made a copy of the reference, with every block that follows it, and drew it again at each cursor point (5.7 s for a reference of 22,346 objects, 159 ms for one of 5,013, 13 ms for one of 110). The reference is now previewed as MOVE previews it, its objects drawn where the cursor puts them, so that the step of the engine (the preview asked for at each point) takes under a millisecond whatever the size of the block, the canvas drawing the kept outlines as it does for MOVE; a grip of an object inside the reference (GRIPBLOCK 1) does the same. While it drags, the fills in the reference (hatches, solids, wipeouts) show as outlines, and past the budget of letters the canvas outlines, texts show as boxes, as in MOVE. The result is the same: the saved drawing after the drag is byte for byte what it was. The grip of an attribute of a reference keeps its copy for the whole drag and makes it once, so that a step costs 28 to 32 ms where it cost 160 to 270 ms on a reference of 5,013 objects (the first point of the drag still makes the copy). A dynamic block's grips and an associative array's, a clipped reference's, and a reference dragged by two grips still make a copy at every point.
- **FIXED.** STRETCH no longer freezes at each mouse move while its second point is asked with a big block reference in the window (or selected before the command): the preview made a copy of every object the stretch moves whole, with the block of each reference, and drew it again at each cursor point (0.56 s for a reference of 22,346 objects on a plan of 621 objects, 34 ms for one of 10,756 objects on a plan of 309,000, before the canvas drew them). Objects moved whole (a reference whose insertion point is in the window, a circle, a text, a line wholly inside, every object selected before the command) are now previewed as MOVE previews them, their objects drawn where the cursor puts them and none made anew, so a move of the mouse costs under 0.1 ms in the preview where it took 0.5 to 0.6 s; only the polylines, lines and the like that the window cuts are made anew, as AutoCAD 2021 drags them. While it drags, the fills among the objects moved whole (hatches, solids, wipeouts) show as outlines, and past the budget of letters the canvas outlines, long texts show as boxes, as in MOVE. What the click gives, undo, redo and the files written are as they were.
- **FIXED.** Commands that look at every object of a big drawing no longer look the object's layer up by reading the name of every layer in the table: a layer is found in one step. On a plan of 309 000 objects on 355 layers, `SELECTALL` takes 0.2 s where it took 61 s (AutoCAD 2021: 0.17 s), `SELECTSIMILAR` 0.2 s where it took 61 s, the Purge dialog 6.3 s where it took 295 s, and `-PURGE All` 42 s where it took 198 s (what is left of it is finding and erasing the unused text styles, dimension styles and linetypes one at a time). The Purge dialog's list of what uses a name, for Select Objects, no longer searches the list for each object (100 000 lines on 300 layers: the dialog took 18.5 s with it and takes 1 s without). The same objects are found in the same order, and the lists and messages are as they were.
- **FIXED.** Select all in a large drawing no longer freezes the window while the Home ribbon is shown: the layer, colour, linetype, lineweight and transparency boxes (and the text, dimension, multileader and table style boxes of the ribbon) read every selected object to find what they share, whatever PROPOBJLIMIT said, 2.6 to 2.8 s for 309,000 objects (3.6 to 3.9 s in an earlier run). Over PROPOBJLIMIT objects (25,000 by default; 0 sets no limit) they now show nothing, as the Properties palette shows no row, and take 0.4 ms; the four style boxes go blank too (they show no style, not the drawing's current one), and a style picked in one of them still restyles the selected objects of its kind, which are read at the pick. Changing PROPOBJLIMIT while objects are selected updates the boxes as it does the palette.
- **FIXED.** Saving, deleting, renaming or editing a layer state (`-LAYER` State Save, Delete, Name and Edit, the Layer States Manager's Delete, Rename and mask), and saving, renaming or deleting a view or its layer snapshot, no longer draws the whole drawing again: the state changes no layer, but the edit was not marked so, and the next screen took 2.5 to 2.8 s after a Save and 3.8 to 4.1 s after a Delete on a drawing of 309,000 objects. It takes 0.17 to 0.32 s after a Save and 0.63 to 0.83 s after a Delete now, the command itself included (a Delete command is 0.45 to 0.68 s of that); a state restored still draws what its layers changed. In model space nothing is drawn again; on a layout the layout is still drawn again at the next screen.
- **FIXED.** MEASUREGEOM Quick no longer freezes a large drawing while the cursor is over a gap: it looked up the layer of every object twice, scanning the layer table each time, before asking what the object was, so each mouse move cost 59 s on a drawing of 309,000 objects on 355 layers. The layer table is read once for the move: the first move takes 131 ms and each later one 10 ms, and the room it finds is the same (the first 20,000 objects drawn are still the only ones asked, and the walk now ends at the last of them).
- **FIXED.** JOIN and PEDIT Join no longer redraw the whole drawing: they named the lines they changed without saying which space those are in, so the next drawing of the space started from the start, as REGEN does. On a drawing of 288,000 items the screen took 870 ms after a JOIN of two lines (899 and 803 ms after JOIN of ten and PEDIT Join of one line), on one of 309,000 objects 2,935 ms (2,693 and 4,289 ms), and now 4.5 ms (1.4 and 3.5 ms) and 174 ms (175 and 135 ms, about what a MOVE of one line costs there, 138 to 266 ms). The same goes for any program that records a change of an entity without saying its space (a plug-in, Remote): the document fills it in from the entity.
- **FIXED.** Undo and Redo no longer keep every drawing they replace alive until two REGENs: the layouts the display keeps for MTEXT were tied to the objects of the drawing left, so on a drawing of 309,000 objects each (MOVE of 1,000 objects, Undo) cycle left 657 MB behind (the live memory went 1,606, 2,263, 2,921 MB ... 4,893 MB over six cycles, and an 8 GB limit ran out after about twelve steps). The drawing left is let go at once: the live memory stays at 927 MB after each Undo, over the same cycles and three more with Redo. An MTEXT drawn again in the same drawing still keeps its layout.
- **FIXED.** A command on a large drawing no longer writes the whole drawing again at its end for undo: the state kept for a step was a copy of the drawing saved as text and compressed, so that every command paid for the size of the drawing, not for what it changed. The step now keeps the long runs of bytes the drawing was read from where they lie, and the records the edits wrote anew, and a run is packed once for every step that has it. A single-layer `-LAYER` `ON` in a DWG of 309 000 objects and 355 layers (185 MB as text), 100 in a row: 30 to 35 s before (110 to 130 ms each, 430 to 550 ms where a collection of the whole heap fell in the step, at 6 steps in 10; 457 MB allocated, 1.2 CPU-seconds of packing and 25 MB held for each step), 11.4 s now (88 ms at the median, 200 to 330 ms at the 1 in 5 that has a collection; 215 MB allocated, 211 MB of it by the undo reading ahead, 0.4 CPU-seconds, a few kilobytes held for each step). Undo, redo, UNDO Back, Mark and Control, the marks of a group, and BEDIT and REFEDIT give the drawing back byte for byte as before. What a DWG that has objects the reader skipped still pays at every command (about 60 ms in this one, the file scanned for the skipped handles at each save) is the library's, and is left.
- **FIXED.** Two circles one inside the other that nearly share a centre (a circle of radius 100 at (0, 0) and one of 99.997 at (0.0021, 0), with the tolerance at 0.001) no longer give Intersection and Apparent Intersection a touching point 42.9 mm off both circles: they give the point where the circles come closest, (100, 0), 0.0009 off the second circle, and a pair that comes no closer than the tolerance gives none. Circles that touch, outside or inside, give the point where they touch as before, and a small circle whose edge is short of the big one's by half the tolerance (5 and 3 with the centres 1.9995 apart) gives the point of the big circle nearest to it, (5, 0), where it gave a point 0.00125 off the small one.
- **FIXED.** Moving the mouse over a drawing with big blocks no longer freezes for seconds after each edit when Intersection is one of the running snaps (the default): the first move after an edit read the heights inside every block under the cursor again (3 references of a block of 22 346 objects, 2.7 s each, 8 to 9 s in all on a car-park plan of 288 000 items seen whole), and now the heights read before the edit are kept for every block reference the edit did not touch (the first move after an edit takes 84 to 161 ms). The heights of the references the edit names, and of every block that is redefined (a block saved in the Block Editor, REFEDIT, redefining a block), are read again, so a block moved in height or redrawn at another height still decides the snap. The reading itself is 3 to 7 times faster at a dense point (every box of the block is looked at in one run of memory: at one dense point a move took 350 to 500 ms and takes 50 to 140 ms), and over 300 random points seen whole the middle move takes 5.6 ms (13.4 ms), the 90th percentile 31 ms (157 ms); the first move over a reference whose block is read for the first time still takes seconds. The points snapped to are the same.
- **FIXED.** Apparent Intersection (off by default) no longer takes 1 to 3 s a move at a dense point of a drawing seen whole (11 243 items under the cursor: 2.9 s): it looks at the pairs nearest the cursor first and stops where no pair further out could give a nearer crossing, which takes 10 to 23 ms there and 5 ms (41 ms) at a typical point; the point snapped to is the same as before, also where several pairs cross at one point.
- **FIXED.** A number typed at a prompt is read within the limits AutoCAD 2021 reads it in (measured in accoreconsole), where any number a double holds was taken: written with an exponent it needs one from -99 to 99, whatever its value (`9E99` and `10E99` are taken, `1E100`, `1E-100`, `0.1E101` and `0E100` are refused, a point `1E100,0` says `Point or option keyword required.` or `Invalid point.`, a radius `Requires numeric radius, point on circumference, or "D".`, `SETVAR FILLETRAD 1E100` `Requires numeric distance or two points.`, `LTSCALE 1E100` `Requires numeric value.`, `ZOOM` scale `Requires a distance (or numberX).`), a number written in digits has no limit (a one and a hundred noughts is taken), and an angle is read only up to 1E8 radians, 5729577951 degrees (`ROTATE` by `1E9` turns, by `1E10` says `Requires valid numeric angle, second point, or option keyword.`, a polar point `5<1E10` says `Point or option keyword required.` and `SETVAR ANGBASE 1E10` says `Requires valid numeric angle or two points.`, each prompt keeping its own wording, in degrees, grads or radians). The Properties palette Length and Angle rows, the polar angle box of Drafting Settings and the angle box of Drawing Units read numbers by the same limits, and `'CAL` writes an answer such as `1e60*1e60` in digits so the prompt takes it. `distof` and `angtof` give nil for these, a real a routine gives to `command` is refused at the prompt as the text of it is (`(command "_.CIRCLE" "0,0" 1e200)`), and a point it gives as a list, or a value for `setvar`, `atof` or `read`, keeps no limit, as in AutoCAD.
- **FIXED.** The MCP tool `add_insert` of a block that has attribute definitions makes its attributes with their defaults, as AutoCAD's `INSERT` does, where it placed an insert with none (`get_attributes` listed every tag as missing and `set_attribute` failed): it takes the path of `insert_block_with_attributes` with no values, so the block's units are applied as `INSERT` applies them (the explicit `INSUNITS` of the block and the drawing only). `at` may be `[x, y, z]`, and the insert keeps that height, where it was dropped to 0. As `INSERT` makes an object, a colour, linetype, linetype scale, lineweight or transparency left out is the current one (`CECOLOR`, `CELTYPE` and the others), not always `BYLAYER`; the tool's descriptions say so. A `linetype` the drawing does not have is refused with `The drawing has no linetype NAME.` in an app as in a file.
- **FIXED.** A dynamic block whose parameter was changed (`set_dynamic_property`) is named by its block (`DOOR`), as AutoCAD's effective name is, in `get_entity`, `get_attributes` (whose missing tags and prompts it also finds again), `query_entities`, `count_entities` with `group_by: block` and `select_similar`'s block match, where it showed the anonymous block of the instance (`*U1`); so is one scaled differently along its axes (2, 3, 2), and the Name row of the Properties palette, the block name of a data extraction, the LISP `EffectiveName`, BATTMAN's choice of block and SELECTSIMILAR follow.
- **FIXED.** `edit_text` with a `rotation` turns the text that many degrees counter-clockwise from east in a drawing with `ANGBASE` or `ANGDIR` set, as `add_text` does: with `ANGBASE` 90 and `ANGDIR` 1 a rotation of 30 stored 60. It keeps the spaces at the ends of `contents` (`  Note  ` was stored as `Note`), as AutoCAD's TEXT and MTEXT keep them; TEXTEDIT in place, SPELL and a Properties palette row Contents of a TEXT or an MTEXT, which trimmed them, now keep them too. Words of spaces alone are still refused.
- **FIXED.** `array_polar` takes its `angle` as degrees counter-clockwise whatever `AUNITS` and `ANGDIR` are: with `AUNITS` 3 the angle 90 was read as 90 radians and with `ANGDIR` 1 the copies went the other way round.
- **FIXED.** The MCP tool `stretch` in an app takes every object the crossing window crosses, also those outside what the view shows: it picked them with `STRETCH` `C`, which keeps only what the canvas shows, so an off-screen wall stayed where it was or the call failed with "ended before it had all its inputs". It now types the corners as a crossing polygon, which is not held to the view; a window with no width or no height (which takes what it touches) is still typed as a crossing window, which takes only what the view shows.
- **FIXED.** `get_texts` with `layers` keeps a block attribute by the attribute's own layer, not the layer of its block reference: a reference on `Frames` whose attribute is on `Notes` is found by `layers: ["Notes"]` and not by `["Frames"]`, while an attribute on layer 0 (the usual title block) is on the layer of its block reference and is found by that one.
- **FIXED.** `zoom_object` on a drawing file leaves a margin of 1/178 of the longer side of the objects on each side (1/180 of the view, as ZOOM Object and the tool's description say), where it left 5 per cent and at least 1 mm: objects 1 780 mm long give a view 1 800 mm long, not 1 956 mm.
- **FIXED.** A program driving the app (Remote, the MCP server attached, a Python tool) is refused, as it is for every other writing request, while the user has a command running: `save` and `save_as` (which ended the user's command as Esc does), the current layer and dimension style, `set_variable` and saving or deleting a named view (which joined the command's undo step) answer `The app is busy with a command of the user: LINE. A command is running in the app: end it (answer it or press Esc) and try again.` and the user's command goes on. A tool's run still saves and sets in its own drawing.
- **FIXED.** `open_drawing` and Remote's `Open` in the app no longer show the Missing SHX files dialog for a drawing whose SHX fonts are not found: the call waited for a person, and so did every other program waiting behind it. The fonts are drawn in the replacement font, and the command line says so as the text is drawn; a drawing the user opens still shows the dialog.
- **FIXED.** In the MCP server on a drawing file, `run_plan` with `stop_on_error` false keeps what the other steps did when a tool step fails: a failed `set_properties` on a locked layer took the whole plan back (`add_line` and `add_circle` around it were lost, the circle skipped), and now takes back its own edits alone. A `run_command` that fails keeps what its earlier lines made, and a command the engine itself takes back inside the plan's group still takes the whole plan back, as before.
- **FIXED.** A plan's `run_command` is refused when a command that writes the file or steps through the history (`QSAVE`, `SAVE`, `SAVEAS`, `OPEN`, `NEW`, `CLOSE`, `QUIT`, `EXIT`, `U`, `UNDO`, `REDO`, `MREDO`) starts on a later line or later in the same line, after a command that ended on its answers (`CIRCLE 0,0 5` and `QSAVE`, which saved the file in the middle of the plan); the Undo option of `LINE` is still let through.
- **FIXED.** Remote and the MCP server are refused as busy while any window is shown modally in the app (PLOT, OPTIONS), as they are for a DCL dialog and the question "Save changes?": a close or an edit sent then ran inside the dialog's message loop.
- **FIXED.** A group of undo steps a program opens over Remote (`undoGroup` begin, which the MCP server and Python tools use) is closed when that program's connection goes away, as a dry run is: a tool killed in the middle of its group left it open, and every later edit of the drawing, the user's own commands included, joined it, so one `U` took them all back. After the connection drops the next edit is a step of its own; a group begun by another program after it is left open.
- **FIXED.** `vl-bb-set` and `vl-propagate` refuse an entity name, alone or inside a list, with `; error: Visual LISP: Illegal inter-doc import/export object <Entity name: ...>`, as AutoCAD 2021 does (measured in accoreconsole), leaving the old value of the name as it was. A name stored in one drawing and read in another stood for the object with the same handle there, so an `entdel` in the second drawing erased that drawing's own object.
- **FIXED.** While a dialog modal to the app is up (a dialog of a routine, a style dialog, BATTMAN or FIND, or the question "Save changes?" and the other questions about closing), the requests of a running tool that open a drawing, make a new one, show one or put a commit into one are refused with `OpenCAD2D is busy: a dialog is open in the app`, as its `close` and `save` already were: they ran in the message loop of the dialog and could change the drawing it was about.
- **FIXED.** `ARC` and `PLINE` take a point picked at the "Specify included angle" prompt as an angle from 0 up to 360 degrees, as AutoCAD 2021 does (measured in accoreconsole): `ARC` `100,0` `C` `0,0` `A` with the point `0,-100` picked makes the arc from 0 to 270 degrees, where it made the one of 90 degrees the other way round (270 to 0); a `PLINE` arc segment picked the same way gets the bulge of 270 degrees, 2.41421, not -0.414214. A negative angle typed (`-90`) stays clockwise as before.
- **FIXED.** `TRIM` of a polyline that is one of its own cutting edges takes the piece between its corners and the lines that cut it, as AutoCAD 2021 does (measured in accoreconsole, a rectangle (0, 0)-(100, 60) and a line at X 50): a pick at (100, 40) on the right side, which the line does not meet, takes that side from corner to corner and leaves (100, 60), (0, 60), (0, 0), (100, 0), where it cut through the corners to (50, 60), (0, 60), (0, 0), (50, 0); a pick at (80, 0) takes the stretch from the line to the corner (100, 0). A polyline of two sides or more with nothing cutting it is trimmed the same way instead of erased in Quick mode: a rectangle alone, or (0, 0), (100, 0), (100, 50), picked on a side, loses that side; one of a single side is still erased. A heavy polyline (a `POLYLINE` that is not fitted) is trimmed the same way, a closed one left in the pieces its first vertex divides unless the piece that goes runs over that vertex, and a vertex in the middle of a straight run (given twice too) is no corner unless another side of the polyline passes through it: `(0, 0)`, `(50, 0)`, `(100, 0)` with a line at X 75, picked at (60, 0), loses the stretch from the start to the line. In Standard mode the rectangle cuts so only where it was picked among the edges (or all objects were); with the line alone as the edge it is still cut at the line.
- **FIXED.** A wild-card pattern with a run of stars (`****b`) no longer takes seconds for each name it is tried on (200 characters took 2.3 s, and the Quick Select and Find of a drawing try every name): a run of stars is one star, and a match that runs past a second (`*a*a*a*a*a*a*a*a*b` against sixty a's) is no match instead of a hang, and **FIND** with a wild-card pattern that backtracks that long ends with the texts it found before, not a hang; Quick Select, the MTEXT editor's Find and Replace, the Replace of **FIND**, `ATTSYNC`, the attribute commands and the CAD standards check take such a pattern as no match for that text, where the timeout reached the window as an error. Each name or text is given its own second, so a pattern that backtracks on every one of a long list still takes that long to go through them.
- **FIXED.** Two points so far apart that the distance between them is no number (`-1e308,0` and `1e308,0`) are refused where a distance is asked by two points, as AutoCAD 2021 refuses a distance that is none (`Requires numeric distance or two points.`, `Requires numeric distance, two points, or option keyword.` at `OFFSET`), and the question is asked again: `RECTANG` Fillet kept a fillet of Infinity and `FILLET` Radius said `Parameter name: value`, `M2P` of two points at 1.7e308 overflowed into Infinity, `XLINE` Bisect ended with `*Error* ... [NaN, NaN, 0]` (it now says `Invalid point.` at the start point and `*Invalid*` at the end point and asks again), and `OFFSET` took Infinity as its distance.
- **FIXED.** `-BLOCK` (and `BLOCK`) of the name of the block the Block Editor has open says `"A" is open in the Block Editor. It cannot be redefined.` and ends (the wording is ours, modelled on AutoCAD's "It cannot be redefined." line: accoreconsole has no Block Editor to measure it in), where it said `The entities to copy hold a null.` after the questions had been answered.
- **FIXED.** The undo list is cut to its weight budget inside the Block Editor as it is outside it (a drawing of 800 MB kept every drawing of a long BEDIT session, 12 lines under a budget of 1 held all 12): `BCLOSE` Discard still reads back the drawing the block was opened or last saved at, and steps made after `BCLOSE` can be undone, and so can the whole session itself: `BCLOSE` Save, or `BSAVE` then `BCLOSE`, then `U` brings the block back as it was before `BEDIT`, as it does without a budget. A `REFEDIT` still keeps its own steps, which become one at `REFCLOSE`; the steps before it are cut as before.
- **FIXED.** For programs that drive the app: setting `CurrentSpace` to another layout lets go of the selection, as showing a space from the tabs does (an erase in a layout no longer erased the line selected in model space); an edit of one drawing refuses to append to a space of another (`The space is one of another drawing.`) where it wrote into the other drawing; a property set on handles that no longer resolve to objects is refused where it changed the current layer; erasing a handle given twice erases the object once where it failed.
- **FIXED.** A command that puts back what it changed when it ends (`ADDSELECTED` giving the drawing its layer and colour again) now does so inside its own undo step: after `ADDSELECTED` on a red line of layer WALL, Esc, a `LINE` and U, the current layer and colour stay as they were, where U brought WALL and red back.
- **FIXED.** Esc at the corner of `VIEW`'s Edit Boundaries or New View Define window takes back what the View Manager had changed (a view deleted, renamed or added), as Cancel does, where those changes stayed.
- **FIXED.** `UNDO Control None` then `-BEDIT` of a new block and `BCLOSE` Discard closes the editor and leaves no block, where it said `Object reference not set to an instance of an object.` and the editor stayed open; and after `UNDO Control One`, a Block Editor session saved with `BCLOSE` leaves the last command to undo (the session, or the command after it), where U said `Nothing to undo`.
- **FIXED.** `HIDEOBJECTS` and `ISOLATEOBJECTS` followed by `UNISOLATEOBJECTS` and U keep the list of what is hidden for the session with the objects: a save after that writes the objects shown, where it wrote them invisible.
- **FIXED.** U after `LAYUNISO` brings back what `LAYISO` saved, so a second `LAYUNISO` restores the layers again, as in AutoCAD 2021 (measured), where it said `No layers to restore from LAYISO command.` and left the layers off; U of `LAYISO` leaves nothing for `LAYUNISO` to restore, and REDO gives it back.
- **FIXED.** The arc length of `REVCLOUD` and the tolerance of `SKETCH`, answered and then left by Esc, are one undo step and mark the drawing modified, as in AutoCAD 2021 (measured: the value stays after Esc and U takes it back), where they changed with no step and no mark.
- **FIXED.** A transparent `'ZOOM` or `'PAN` typed at the question of `BCLOSE`, `REFCLOSE` or `-ARRAYCLOSE` no longer makes the answer fail with `A command is running: end it first.`
- **FIXED.** Reloading an external reference takes out the layers the new file no longer has, as AutoCAD 2021 does (measured in accoreconsole): `nb|ROOFB` goes once nb.dwg lost ROOFB, for a reference and for one nested in it, and the new `nb|ROOFNEW` comes in. A layer an object is on stays, flagged unresolved, and a linetype the file lost is flagged and kept; the layer a viewport froze goes with its entry there, and `U` brings it back. Reloading a reference echoes, for each nested reference that is loaded, changed or not, `Reload Xref "nb": nb.dwg` and `"nb" loaded: <full path>` as AutoCAD does, and leaves the layers of a nested name alone where the drawing attaches an `nb` of its own (placed, or from another file).
- **FIXED.** The drawing that attaches an external reference which attaches another holds the block record of the nested one as AutoCAD writes it, `nb` flagged 36 with the path its parent stores, and, where it or a drawing nested in it overlays a reference, an empty anonymous block `*U1` (one for each depth, written only when that number is free); `-XREF Unload` of the parent flags the nested record 4, Reload gives 36 back and Detach takes it out. `LAYOFF` and `LAYFRZ` on a line on layer 0 inside a block of an external reference, or of one nested in another, turn off the layer of that block (`grid|FURN`), as AutoCAD does at the default Block selection; a text of an external reference, a text in a block of one and an MTEXT are picked anywhere on the box of their words (that of a block turned at an angle being the box of its turned box, a little larger), where only their insertion point took the pick.
- **FIXED.** Reloading an external reference that lost 300 layers, and `-PURGE` of 300 unused layers, take 0.35 s and 0.3 s in a drawing of 200 000 lines, where they took 43 s and 37 s: the layers are erased together, the drawing read once for them all and not twice for each (30 layers: 0.3 s, where 3.6 s). Needs GeometryHelper's `DxfLayerTable.Erase(layers)`.
- **FIXED.** `LAYISO`, `LAYUNISO`, `LAYON` and `LAYTHW` change all the layers they act on in one edit, where they made one edit for each layer and the window read the layer list and the layer states again after every one: on a drawing of 309 000 objects and 355 layers, with saved layer states, `LAYISO` on one TEXT froze the window for 21.3 s (turning the other layers off) or 19.7 s (locking them), and `LAYUNISO` for 16.7 s; now they take 0.54 s, 0.47 s and 0.32 s (measured in the window, the layer box and the layer states drawn offscreen). The result of each command, the one undo step, U and REDO, `LAYERP` and `LAYUNISO` restoring what `LAYISO` changed are as before; a program that listens to the drawing's changes (`Changed`) is told 3 times by `LAYISO` on 355 layers where it was told 355, with all the layers in the records of one of them.
- **NEW.** MCP: `set_current_dimension_style(name)` makes a dimension style the current one, as Set Current in the Dimension Style Manager does (`set_variable` leaves `DIMSTYLE` read only), so the `add_*_dim` tools draw in it; `edit_table(handle, cells)` writes the words of a table's cells from the top left cell, a row of texts at a time, an empty text leaving its cell; `set_page_setup(layout, paper, landscape=)` gives a layout another sheet and turns it. Each is one undo step, works on a file and in the app, and is refused by `--read-only`.
- **NEW.** MCP: `add_mtext` takes a `rotation` in degrees and a `justify` (`TL` to `BR`, as `measure_mtext` does, so the box measured is the box added); `add_polyline` takes a `bulges` entry and a `widths` pair `[start, end]` for each corner, as an LWPOLYLINE keeps them (`bulges` `[1, 0, 0]` on three corners makes a half circle of the first side); `add_insert` and `insert_block_with_attributes` take `scale_x`, `scale_y` and `scale_z`, so a block mirrored about its own y axis is `scale_x` `-1` in one call (a mirrored door, where it took an INSERT and a mirror); `scale` stands for x and y left out and z left out takes the size of x, as AutoCAD's `-INSERT` gives it (`scale` 2 with `scale_x` `-1` is -1, 2, 1).
- **FIXED.** MCP: `query_entities` gives the plain words of an MTEXT in `geometry.text` as `get_entity` does (`{\C1;Red} text` was given with its formatting codes), and the `geometry` of an ellipse, a spline, a multileader, a table, a point, an infinite line, a ray and a leader is what `get_entity` gives for it, where it was `{}`; a table is cut at its first 24 cells (`cellCount` is how many it has) and a leader at its first 24 points (`pointCount`), as a polyline is cut at 24 vertices, so a page stays small (`get_entity` gives up to 500). `get_block` (the entities of a block) and `id_point` describe entities the same way, and so do the tools that report which objects a command changed, which see an ellipse, a spline or a multileader changed in place now. `get_entity` of a table and of a leader also say `cellCount` and `pointCount`.
- **FIXED.** MCP: `compare_drawings(a: "before")` finds the `before.dxf` that `dump_drawing(path: "before")` wrote, a name with no extension being read as the `.dxf` that `dump_drawing` adds (it said `Give a full path`); a name no file answers to is told with the path looked at.
- **CHANGED.** MCP: the descriptions of `list_layers`, `get_entity` and the tools that take a lineweight say that a lineweight is read in millimetres or hundredths of a millimetre but answered in hundredths only (`0.5` is answered as `50`, a negative number is a code); the answers are unchanged.
- **FIXED.** `-LAYER` ON, OFF, Freeze, Thaw, LOck and Unlock given a list or a wild card (`L*`), and a click on the state glyph of a row of the Layer Manager (the bulb, the sun, the padlock, VP Freeze) with several rows chosen, change all their layers in one edit, as `LAYISO` now does, where they made one edit for each layer: on a drawing of 800 layers `-LAYER F L*` told the drawing's listeners 799 times, now at most 3 times (the layers in one edit). What is said (`Cannot freeze layer "A2".  It is the CURRENT layer.` for the current layer among them, the other layers frozen), the one undo step and `LAYERP` are as before.
- **FIXED.** A single edit of a layer (the bulb in the layer box, `-LAYER ON` of one name, a routine's `setpropertyvalue`) no longer waits 90 ms on a drawing of 355 layers for the layers `LAYERP` keeps to be compared with the drawing by a search of the table for every layer (30 edits on 800 layers took 5.3 s, now under 1 s), and the Layer State box of the ribbon reads the saved layer states against the layers once after a run of edits, not after each (180 ms each on a drawing of 355 layers with a saved layer state); what the box shows is what the layers are. A loop of 100 single-layer `-LAYER ON` commands in the window, on the drawing of 309 000 objects, took 56.7 s and now takes 35 s; the rest is the undo step each command keeps (about 100 ms on that drawing).
- **CHANGED.** `LAYISO` starts with `Viewports=Vpfreeze`, the setting AutoCAD 2021 shows on a profile that has never changed it (measured in accoreconsole with the profile's `ISO_Vpfreeze` value absent: `Current setting: Hide layers, Viewports=Vpfreeze`, the question of Settings offering `<Off>` first), where it said `Viewports=Off`: in a viewport of a layout it freezes the layers it hides in that viewport and leaves them on in the others, as AutoCAD does; Settings, Off, Off gives the old behaviour. The setting (Off with Viewports Off or Vpfreeze, or Lock and fade) is kept between drawings and sessions in the settings file (`layerIsolate`: 0, 1 or 2, the values of AutoCAD's `ISO_Vpfreeze`), as AutoCAD keeps it in the profile; the fade value is `LAYLOCKFADECTL` of the drawing, as before.
- **FIXED.** `ERASE` of many objects of a big plan, and `BLOCK` and `-WBLOCK` with Delete, no longer copy what they take out into a drawing of its own so that `OOPS` can bring it back: the copy cost what the inserts and dimensions among the objects bring along (their blocks), not how many objects were erased, and ran at every erase. On a plan of 309 000 objects, `ERASE` of the first 1 000 objects (742 dimensions, 86 texts, 74 inserts) takes 0.7 s where it took 23.5 s, and of 100 inserts 0.65 s where it took 36 s. `OOPS` brings back the same objects as before. Only where the drawing was read anew between the erase and `OOPS` (a later command was undone), or where an object cannot be put back in place (a viewport of a layout, a layer, block or style it names that is gone), does it read the drawing as it stood before the erase and copy them then, which on that plan takes 4.6 s for the 1 000 objects (3.1 s before, paid at the erase) and 1.3 s for 1 000 lines (0.3 s instead of 0.13 s on a plan of 100 000 lines). Inside a group of undo steps that has already written (a run of a program over Remote or the MCP server), the erase copies the objects into a small drawing of its own as before, the drawing no longer being the one the undo list holds.
- **FIXED.** `-WBLOCK` of objects with Delete from drawing copies them once, for the file, where it copied them a second time to be able to bring them back with `OOPS`: 100 objects of a plan of 8 MB (19 inserts of a block that nests 320 blocks) take 10.1 s where they took 20.3 s, and the first 100 of a plan of 309 000 objects 7.9 s where they took 14.7 s. What is left is the copy for the file (5.6 s) and writing the DWG (4 s). `OOPS` after it brings back the same objects.
- **FIXED.** `MVIEW` and the first display of a layout whose viewport shows model space at another scale no longer draw model space a second time in a drawing where nothing is annotative: any object that held an extension dictionary (a text with a field, a hatch, a group's data) made the drawing count as annotative, so on a plan of 309 000 objects of which 503 hold one and none is annotative, the layout with one viewport at 1:500 took 2.6 s to show, and adding a second layout and showing it 5.9 s. A drawing counts as annotative where an object is that holds scale contexts (an extension dictionary or contexts copied from another drawing) and is annotative (a text, multiline text, hatch, dimension, multileader, leader, tolerance or INSERT of an annotative block), as before, and draws its scales as before: the layout is shown in 4 ms, and the second one after 2.9 s. Adding a layout still draws model space again (that 2.9 s), which is left for another fix.
- **FIXED.** `VPLAYER` over many layers and viewports no longer makes an edit for each pair, and the Layer manager's VP Color, VP Linetype, VP Lineweight, VP Transparency, VP Plot Style and New VP Freeze columns no longer make one for each layer chosen: the Color, Ltype, LWeight and TRansparency options, reMoveoverrides, Reset, Vpvisdflt and Newfrz of one `VPLAYER` answer are now one edit and one change announced to the window, as AutoCAD makes them, where each layer and viewport was a change of its own (80 changes for 20 layers in 4 viewports, each one making the window count the drawing's entities again). On a drawing of 20 000 lines on 40 layers, `VPLAYER` Color over all 40 layers in 4 viewports takes 0.16 s in one change where it took 0.9 to 1.3 s in 160. The overrides, freezes and layers written are the same, and one `U` still takes the whole `VPLAYER` back.
- **FIXED.** An MCP tool that groups several edits and fails after the first leaves the app as it was: `create_layout` or `add_viewport` attached to an app, failing after its layout or viewport was made, kept that half as one step of the app's undo list (the file backend took it back), so one `undo` then took away a layout the call had reported as failed. The group is now cancelled in the app (see the new `cancel` action of `undoGroup` below): a group of two lines cancelled takes both away, leaves nothing to redo and leaves the step before it for the next U; a group that made no step takes back nothing, and an app of an older version keeps the half as before.
- **FIXED.** `stretch`, `lengthen`, `fillet` and the other MCP tools that report what changed no longer say "The command changed nothing" for an edit of a polyline vertex past the 24th, after the command had already changed the drawing and so invited a second try that applied it twice: a polyline of 30 vertices with vertex 27 moved 5 mm down inside the box the others make is reported as changed (its handle is in `changed`), where only its first 24 corners and its box were compared. Every vertex, bulge and width is compared now.
- **FIXED.** MCP `trim` and `extend` read in full only the objects near the pick points (within 3 mm of a pick) before and after the command, where they read every object of the layout twice: attached to an app with a drawing of 4 000 lines, a `trim` took 1 210 988 bytes of objects over the pipe and now takes 12 994, the two lines within 3 mm of the pick, and 85 295 bytes of boxes of every object (427 to 449 ms before, 108 to 125 ms now). The boxes find the object a wider or higher pick took when the near ones did not change: with the pick box at 8 mm, the target 5 mm from the pick and drawn on top and a decoy 1 mm away, `trim` reports the target as changed and not "The command changed nothing". Where no object is within 3 mm of a pick, every object is read in full, as before.
- **FIXED.** Python `get_selection()` and `drawing.pick_objects()` of a tool read the objects selected in requests of 500 handles, where each took two calls to the app (the list of drawings, then the object): 2 000 selected objects were 4 000 calls and are four requests. The list is the same, in the order selected.
- **FIXED.** Python `drawing.entities("CIRCLE")` from outside the app is answered by the app with the circles alone, where it was sent every object of the drawing to filter in Python: in a drawing of 5 lines and a circle, one object arrives and not six. An app of an older version ignores the new filter and the list is the same.
- **FIXED.** The Python example `pick_and_mark.py` ran in a fresh `python pick_and_mark.py` with `ModuleNotFoundError: No module named 'System'`: `from System import TimeSpan` came before `from opencad2d.cad import ...`, and the CLR namespaces exist only after `opencad2d` has started .NET (the tests had imported it already). The import is below it now, and `tools/python/verify-python.sh` runs every example of `src/python/examples` in a fresh process.
- **NEW.** `CadRemoteDocument.GetObjectsWithBlocks(handles)` reads many objects by handle as `GetObject` reads one (an INSERT comes with the blocks it places), 500 handles to a request, in the order asked, a handle with no object left out: 2 000 handles are four requests, where `GetObject` for each is 2 000 calls (28 to 47 ms against 617 to 1 507 ms measured). The MCP server's read of objects on an app without `objectsShallow` uses it too.
- **NEW.** `CadObjectFilter.DxfType` narrows `GetObjects` to one DXF name, either case, exactly (`Kind` takes a class and its subclasses): `new CadObjectFilter { DxfType = "CIRCLE" }` is the 20 circles of a drawing of 2 000 lines and 20 circles (1 to 3 ms, against 20 to 59 ms for reading all 2 020 objects and filtering). An app announces `queryDxfType` in `CadApplication.Features` when it takes it; an older app ignores it and answers every object the other members let through.
- **NEW.** The `undoGroup` request of Remote takes the action `cancel` (announced as the feature `undoGroupCancel`): it ends the group the connection began and takes back the steps it made, forgetting them, so that a program whose work failed in the middle leaves the undo list as it was (a group of two lines, cancelled, takes both away and leaves nothing to redo). A group that made no step takes back nothing, a command of the user that runs has no step taken back, and an older app keeps the steps as the end of the group leaves them.
