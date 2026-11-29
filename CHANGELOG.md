# Changelog

Older versions, from 2.1.0 back, are in [CHANGELOG-ARCHIVE.md](CHANGELOG-ARCHIVE.md).

## Unreleased

- **CHANGED.** A block made by BLOCK, -BLOCK, WBLOCK with Convert to block and ATTREDEF holds its base point as AutoCAD 2021 stores it
  (checked in its console): the block's own base point is (0, 0, 0) and its objects are moved by minus the point chosen, where the
  presenter kept the point chosen as the block's base point and the objects where they stood. -BLOCK BB at 105,50 of a line from
  (105, 50) to (115, 50) and a circle of radius 5 about (110, 60) now stores the line from (0, 0) to (10, 0) and the circle about
  (5, 10), and the reference Convert to block leaves stands at (105, 50), so the drawing looks as it did; in a UCS that is turned the
  objects are turned back to its axes as before, from the base point. A file WBLOCK writes was already so (its INSBASE is nought). A
  selection holding an object the library cannot move (a 3DSOLID and the like) keeps the old way, the objects as they stand and
  the point chosen as the block's base point. Blocks already in a drawing are not changed; the DXF of a block made now differs from
  what an earlier version wrote, and draws the same. A dimension in the selection is copied into the block with a picture block of its
  own, moved with it (as COPY does); its copy shared the original's picture, which the move left where it was, so a dimension
  blocked from a base point off the origin (or in a turned UCS) was drawn shifted by the base point.
- **CHANGED.** -PLOT, -PAGESETUP and -EXPORT write `<>` where AutoCAD does while nothing is chosen (checked in its console): -PLOT's
  `Enter a page setup name <>:`, and `Enter view name <>:` and `Enter plot style table name or [?] (enter . for none) <>:` in -PLOT
  and -PAGESETUP (-EXPORT's Pdf asks the second after its detailed configuration; -PAGESETUP asks no page setup name). The style table
  prompt read `<.>` and the other two had no brackets; Enter still takes nothing. A table the layout has, or a view the page setup
  names, stands in the brackets as before.
- **NEW.** OpenCAD2D.exe shows a start-up window while it loads, as AutoCAD does: a 600 by 340 window with the mark, the name, the
  version and the copyright, the step the start is at (Building the ribbon and palettes…, Reading settings…, Loading plugins…,
  Preparing Python…, Opening plan.dxf…, Starting Remote…, Opening the window…) and a bar that moves by the step, never back. It is drawn
  on a thread of its own, centred on the monitor the main window opens on, and closes when the main window has drawn, or at once when the
  start hands its file to an OpenCAD2D that is already running, or as soon as a question of the start is shown (an untrusted plugin, the
  packages of a C# plugin), which it would otherwise hide. A start with `--screenshot`, `--register` or `--unregister`, a test and
  a presenter hosted in another program show none (`CadAppHost.StartProgress` is null unless the app sets it). It does not slow the
  start (time to the main window's first draw, median of 6 runs: 2.00 s without, 1.91 s with, within noise).
- **NEW.** The main window opens where it was closed: the same size, place and monitor, maximised if it was. Kept in the
  settings file as `mainWindow`; a file with none opens the window as before. If that place is on no
  monitor now (a monitor unplugged, a lower resolution) or shows less than 100 pixels of the window, the window opens centred on the
  main monitor's work area; one half off the screen is pushed inside it. It is never started minimised.
- **FIXED.** The canvas has the keyboard after a drawing is made, opened or switched to, and after a dialog closes: a command typed
  after the first NEW reaches the command line with no click on the canvas first, as in AutoCAD. A box the user is typing in
  (the command line, a value of Properties) keeps the keyboard, also when the keyboard has left the window for a moment. A workspace
  hosted in another program, with no window of its own, takes the keyboard only for a drawing shown and only from within itself.
- **CHANGED.** Recent Input of the Command menu follows AutoCAD 2021 as measured in its window: it keeps 20 entries (it kept 10),
  stores a point as the absolute point it gave in the drawing's units however it was given (`@10,0` after `1,1` is `11.0000,1.0000`
  where it showed `@10.0000,0.0000`), keeps the points picked on the canvas too (it kept none), and offers nothing at Select
  objects (it offered "Selection set (2 items)"). A radius, offset or other distance prompt lists the distances typed at that
  command first, then, after a line, those typed at other commands and the distance of each point from the origin (CIRCLE 2,2 then
  the radius prompt offers 2.8284), and an angle prompt the same with the angles of the points. Input from a script, a LISP
  `(command)` and a menu macro is not kept, as in AutoCAD, nor what a Remote client, a tool of Python or the MCP feeds, nor the
  points SKETCH and REVCLOUD Freehand take from each move of the mouse. OFFSET's distance prompt keeps and offers the distances
  typed at it, as AutoCAD does (it offered points). The two corners of a window made at a command's Select objects (clicked, dragged or typed) are kept like any point; the implied
  window at the Command prompt keeps none.
- **NEW.** The INPUTHISTORYMODE variable, 0 to 15 and 15 as AutoCAD 2021 starts, kept in the settings of this machine: 2 offers the
  entries of the prompt's own kind, 4 those from other input in one list, 15 both with a line between, and 0, 1 or 8 hide Recent
  Input. Bit 1 is said to be the history of the command line and dynamic input and bit 8 markers for the recent points; neither is
  built, and AutoCAD 2021's menu shows no difference for them.
- **FIXED.** LENGTHEN Dynamic refuses an open lightweight polyline, an old-style 2D polyline, a 3D polyline and a spline with
  `Cannot LENGTHEN this object by dynamic point.` and asks the next object, as AutoCAD 2021 does (checked in its window); it ran the
  end on of a polyline. A closed polyline, a circle, a whole ellipse, a ray, a construction line and a text say `Cannot LENGTHEN this
  object.` in capitals (they said `Cannot lengthen this object.`), and so does a spline that Delta,
  Percent or Total would run on, where it said `Cannot lengthen this object: a spline is shortened, not run on.`
- **FIXED.** The Plot dialog (PLOT), PREVIEW, the Page Setup Manager (PAGESETUP) and the layout name -PLOT offers as its default take
  the current layout while a viewport of it is worked through (after MSPACE), as AutoCAD does with its current tab; they took
  Model, whose page setup they then showed and changed. -PAGESETUP already did. The corners the Window< button of the Plot dialog picks
  through that viewport are model points and are taken to where they stand on the paper (AutoCAD's -PLOT takes a window's corners as
  paper coordinates, checked in its console); they were kept as model coordinates, a window of the layout in the wrong place.
- **FIXED.** A save from the window or from QSAVE, SAVEAS or SAVE works out the fields of the drawing again with the session's system
  variables, as FIELDEVAL's save bit asks and AutoCAD does: a DIESEL field of `$(getvar,cdate)` or `$(getvar,expert)`, which the DXF
  header does not hold, kept the words it showed at the last edit and was written so. A variable neither the session nor the header
  holds (USERS1 to USERS5) cannot be worked out, and its field keeps the words it showed, at save and at REGEN, where it was written as
  `$(GETVAR,??)` once a session was asked.
- **FIXED.** BLOCK, -BLOCK and WBLOCK in a UCS that is turned make the block in the world axes, saying so, where the selection holds a
  REGION whose ACIS data the library cannot read (a spline-bounded one) or an MLINE whose style the drawing has not, as they do for a
  3DSOLID; they counted every REGION and MLINE as movable, and the edit failed with "not supported", taken back, no block.
- **FIXED.** -WBLOCK and WBLOCK of a 3DSOLID or another object the library cannot move (an unreadable REGION, an MLINE without its
  style), with a base point off the origin, or of a block with such an object whose base point is off the origin, write the file with
  the objects as they stand and the base point as the file's INSBASE; they said the block was defined in the world axes (in a turned
  UCS) and then failed with "Cannot write ...", in the world UCS and for a block as well. Convert to block says the world axes once,
  not twice.
- **FIXED.** A PDF of several sheets gives each page its own exact size where two sheets round to the same whole points: ISO A3 on
  its side (1190.5512 by 841.8898 points) and a sheet of 420.1 by 297 mm (1190.8346 by 841.8898) both come out of SkiaSharp as
  1191 by 842, and the second page took the first's size; each page's box is now set in its own page object.
- **FIXED.** A PDF (PLOT, EXPORTPDF, PUBLISH) is written in one piece, a temporary file beside it and the file replaced when whole,
  as the other files a user saves are; a write that failed halfway (a full disk) left a broken or empty PDF where the old one was.
- **FIXED.** -LAYOUT Delete of the layout that holds `*Paper_Space` leaves the layout that follows everything it had, as AutoCAD 2021
  does (checked in its console: with Layout1, handle 59, deleted from Layout1 and Layout2, handle 5E, viewport 166 and entity 16B,
  Layout2 is listed with the handle 5E, tab 2, the block `*Paper_Space`, its own sheet viewport 166, its own last active viewport and
  the entity on 16B). The layout that took the block got the deleted layout's sheet viewport (its grid, snap and paper view, and
  the window a plot of area Display uses) and new handles for its own viewports and entities, and kept the deleted layout's
  handle, so a sheet of a sheet set that named Layout1 found Layout2 for it without a word, and a publish of the set printed Layout2
  twice and never said Layout1's sheet was missing. Now Layout1's sheet is reported "Layout not found", Layout2 is published once,
  and Layout2's viewports and entities are on their own handles, also saved and read again. The layout also keeps its draw order (DRAWORDER), which went with the old block, and the deleted layout's
  draw order no longer stays on `*Paper_Space` naming erased entities; a layout that had no sheet viewport of its own gets a new one made
  from its own sheet, as AutoCAD does, where it kept the deleted layout's. Needs the core library 13.16.1.
- **FIXED.** -LAYOUT Delete of the only sheet leaves a new empty layout on the tab after the deleted one, named as AutoCAD 2021 names
  it (checked in its console): the first LayoutN that no layout has and none deleted in the session had, by the names they had when
  they went. Deleting Layout1 leaves Layout2 on tab 2 and deleting that one Layout3 on tab 3; a Layout1 renamed Plan and deleted
  leaves Layout1 on tab 2; it was always Layout1, on tab 1. The names deleted are kept for the session by the document, not saved in
  the file, and an Undo of the delete takes its name back out (checked in the console: Layout1 deleted and the delete undone, a
  later replacement may be named Layout1 again) and a Redo does not give it again (also checked there). The MCP tool delete_layout does the same.
- **FIXED.** The recall list of the command line (Up and Down) keeps the last 500 lines typed; it grew by every line of a session,
  those of Remote, the MCP and scripts among them, and kept them all.
- **FIXED.** Save As to another folder leaves the row of the file the drawing came from in the Drawings list (the full view), as the
  file is still on the disk; the row came back only at Refresh.
- **FIXED.** OK in Drafting Settings no longer rounds the polar increment angle to four places when the box was not touched: a
  POLARANG of 22.123456 was written back as 22.1235 by every OK. An OK that touches nothing writes back the very degrees
  the settings hold, so POLARANG 30 stays exactly 30.0.
- **FIXED.** An Attach dialog (external reference, image, PDF) whose scale box holds no number ("2,5x", an empty box), or 0,
  refuses OK and stays open, where it read the box as 1 without a word. It says it in the words of AutoCAD 2021's own dialogs,
  read from its resource files: "Invalid scale factor. Please enter non-zero numbers." for an external reference and "Invalid
  scale factor." for an image or a PDF. The insertion point boxes and the angle box do the same ("Invalid insertion point.",
  "Invalid rotation setting."), where they read as 0.
- **FIXED.** The Sheet Set Manager's Publish, Publish Dialog Box and eTransmit on a row the set's file no longer has say "The part
  ... is no longer in the sheet set: refresh the palette." and do nothing; with every row of the selection gone the selection was
  empty, which stands for the whole set, and the whole set was published or sent. The Open in drawing editor of New Sheet says "The sheet is
  no longer in the sheet set." where the sheet is not in the tree, adding "refresh the palette" only where the set still has it.
- **FIXED.** The other tiles of model space (-VPORTS 2 to 4) are drawn a quarter of a second after the last edit once drawing them
  took 50 ms or more, keeping their old pictures meanwhile; three tiles over 100 000 lines took about 0.4 s on the window's thread
  after every edit, so Undo held down or a script of edits was that much slower for each.
- **FIXED.** -LAYOUT Delete of the layout that holds `*Paper_Space` leaves the named views saved in it in no layout, and keeps the views
  of the layout moved into its place in that layout, as AutoCAD 2021 treats the views of a deleted layout (checked in its console:
  they stay in the VIEW table); the views of the deleted layout showed as the next layout's, and the next layout's as no one's.
- **FIXED.** OFFSET Through a point past an end of an open arc, ellipse, polyline or spline measures to the line tangent at that end,
  as AutoCAD 2021 does, where it measured to the end (or, for an arc, to the circle through the point): on the arc of radius 10
  about (0, 0) from 30 to 100 degrees, Through (12, -6) gives the arc of radius 7.3923 (it gave 21.4958), and Through (6, -12)
  makes nothing, as AutoCAD makes nothing; on the polyline (0, 0), (10, 0), (10, 10), Through (12, 14) gives (0, -2), (12, -2),
  (12, 10) (it gave y = -4.4721). A point whose nearest place is inside the curve gives the same as before. A polyline
  whose end vertex is given twice (FILLET Polyline leaves one after an arc) gives the same copy as without the repeat, on the
  side of the point, where the copy of a polyline (0, 0), (10, 0), (10, 10), (10, 10) went to the left whatever side the point
  stood. A vertex given twice in the middle does the same: on (0, 0), (10, 0), (10, 0), (2, 9), Through (12, 1) puts the
  copy on the side of the point as it does without the repeat, where it went to the other side.
- **FIXED.** CHANGE with ORTHOMODE on squares the line to the axes of the UCS, as AutoCAD does, not to the world's: with the UCS
  turned 30 degrees, LINE (0, 0) to (10, 0) given the point (9, -4) of the UCS ends at (9, 0) of the UCS (7.794, 4.5), where the end
  went level in the world. SNAPANG turns those axes, as AutoCAD 2021 does: with SNAPANG 20 and ORTHOMODE on, the same line given
  (9, -4) ends at (6.6616, 2.4246), along the snap's turned X axis from (0, 0). With an isometric snap (SNAPSTYL 1) the line is
  held along an axis of the isoplane (SNAPISOPAIR), as AutoCAD 2021 does, where it was held to the rectangular axes: LINE (0, 0)
  to (10, 0) given (9, -4) ends at (9, -5.1962) on the Left plane, (7.9641, -4.5981) on the Top and (0, -9.1962) on the Right,
  on the axis the way to the point lies nearer (an upright axis counted 1 and a slanted one the cosine of 30 degrees), at the
  place the line along the plane's other axis through the point meets it. SNAPANG turns the axes.
- **FIXED.** U says "Nothing to undo" once "Everything has been undone" has been said, until REDO puts a step again, as AutoCAD
  2021 does (checked in its console): LINE, LINE, U, U, U, U writes "LINE", "LINE", "Everything has been undone", "Nothing to
  undo"; under UNDO Control One, LINE, U, REDO, U, U writes "LINE" and "Everything has been undone", "LINE" and "Everything has
  been redone", "LINE" and "Everything has been undone", "Nothing to undo". It said "Everything has been undone" every time.
  UNDO Control One or None, which throw the list away, make the next U say "Nothing to undo" at once. UNDO Back follows the same
  rule: after "Everything has been undone" it asks "This will undo everything. OK?" again and says "Nothing to undo".
- **FIXED.** A request another program sends (Remote, the MCP, a Python tool) while a DCL dialog is up is refused at once, "OpenCAD2D
  is busy: a dialog is open in the app. Close it and try again.", as one is while the app waits for a pick: the dialog is modal to
  the whole app, and the work could open a window over it. A command already running keeps its own time limit; a save is still
  waited for.
- **FIXED.** WIPEOUT Polyline takes a closed old-style 2D POLYLINE of straight segments (it asked again with no word), puts the
  wipeout of a polyline with an elevation at that elevation (a LWPOLYLINE at 10 made a wipeout at Z 0), and says `Invalid polyline
  type selected.` and ends for a 3D polyline, a polyface mesh or a polygon mesh, as AutoCAD 2021 does.
- **FIXED.** TRIM and BREAK of a circle keep its handle: the ARC they leave is the circle's object (AutoCAD 2021: CIRCLE:181
  becomes ARC:181), so a group, an associative dimension or a Remote client that held the handle still holds it.
- **NEW.** LENGTHEN works on an old-style 2D POLYLINE and a 3D polyline (it said `Cannot lengthen this object.`): lengthening keeps
  the handle, shortening makes a new object, both as AutoCAD 2021 does; the end of (0, 0, 0), (10, 0, 0), (10, 10, 5) given
  Delta 3 goes to (10, 12.6833, 6.3416).
- **FIXED.** EXTEND of a polyline whose last segment has no length (a vertex given twice, as FILLET Polyline leaves one) no longer
  fails with `Cannot normalize a zero-length vector.` and undoes the objects extended before it: it says `Object does not intersect
  an edge.` and asks the next object, as AutoCAD 2021 does.
- **FIXED.** `entmod` of a CIRCLE with a negative radius writes `Invalid circle radius (-5.0000) defaulted to 1.0000.` and sets the
  radius to 1, and an ARC, with `entmake` too, the same with `arc`, as AutoCAD 2021 does (the radius stayed -5).
- **FIXED.** DIESEL (a DieselExpression field, `(menucmd "M=...")`) writes AutoCAD's words where a call cannot be worked out, each with
  a space either side: `$(foo)` is ` $(FOO)?? ` (it was empty), a call with too few or too many arguments ` $(STRLEN,??) `, a word where a
  number is needed ` $(+,??) ` or ` $(FIX,??) `, and `$(getvar,nosuch)` ` $(GETVAR,??) `. The comparisons take two numbers (`$(=,a,b)` is
  an error, not a text comparison), `and`, `or` and `xor` work bit by bit (`$(and,6,3)` is 2, it was 1), a number is the longest one at the
  start of the text (`1abc` is 1, an exponent has two digits so `1e400` is 1e40), and a name is taken as typed (` strlen` is no function);
  `$(fix,1e20)` is -2147483648 as AutoCAD's. A result from 1E16 up is written with eight places and an exponent (`$(*,1e9,1e9)` is
  `1.00000000E+18`) and one beyond a double is the error text (AutoCAD writes `0.00000000E+99`). A DIESEL field of a variable the drawing's header lacks (`$(getvar,cdate)`)
  keeps its words at open and save, and REGEN, plotting, ATTDEF, the attribute editors and Insert Field in a table cell read the session's variables
  (a new field shows the date, as AutoCAD does); `loginname` is the login.
- **FIXED.** A data link that grows or shrinks its table (Update, Link Cell) moves the references of the table's formulas with the
  rows and columns it adds or takes out, as inserting and deleting a row or column does (a formula that read A6 reads A8 after two rows
  are added above it).
- **FIXED.** A cell style a table uses is not deleted (Manage Cell Styles, Delete): "The cell style "Heavy" is used by 1 table and cannot
  be deleted." The table is left as it was, on an open layer or a locked one, as AutoCAD 2021 refuses it (checked in its console:
  `AcDbTableStyle::deleteCellStyle` answers eCannotBeErasedByCaller and `isCellStyleInUse` is true once a cell names the style, whatever
  the layer); give the cells another cell style (or By Row/Column) first. Deleting a cell style used to rewrite the cells of every table
  that named it, on locked layers and outside the working set of a reference edited in place as well, and gave them back to their row.
- **FIXED.** A number in scientific form (`3e9`, `1.5E-3*2`, `2E+2`) is read in a field's `\AcExpr` and in a table formula; it was "not a
  number" (`####`).
- **FIXED.** `cvunit` converts temperatures (kelvin, celsius or centigrade, rankine, fahrenheit) with AutoCAD's own factors and offsets:
  `(cvunit 100 "celsius" "fahrenheit")` is 212.0 (it was `nil`).
- **FIXED.** `done_dialog` called by an action that made another dialog with `new_dialog` ends the dialog of the action, not the new
  one (which it left alone, so that the dialog stayed open and the call gave `(0 0)`).
- **FIXED.** `write-char` of the two halves of a character beyond plane 0 writes the one character (it wrote each half alone, U+FFFD in
  UTF-8); a first half that nothing follows is written alone when the file is closed.
- **FIXED.** `angtos` in surveyor's units at precision 0 writes AutoCAD's letters: only a bearing of 89d30' to 89d31' from north or south is
  `E` or `W` (`(angtos 0.0087 4 0)` is `"E"`, it was `"N 90d E"`), and the quarters are `"N 90d E"`, `"N 0d W"`, `"S 90d W"` and `"S 0d E"`
  (they were `"E"`, `"N"`, `"W"` and `"S"`). The side is that of the angle as given: `(angtos 3.14159265358979 4 0)`, a hair under pi, is
  `"N 90d W"`.
- **FIXED.** `vla-Item` of a selection set no longer reads every member for each call: 1000 calls over a set of 20 000 lines took 2.4 s
  and take 22 ms (the list of members is kept until the set or the drawing's entities change, and after an undo it is made again).
- **FIXED.** BLOCK, -BLOCK and WBLOCK in a UCS other than the world's define the block in the axes of the UCS, as AutoCAD 2021 does
  (checked in its console): in UCS Z 90 a line drawn from 0,0 to 10,0 is stored from (0, 0) to (10, 0) in the block, where it was stored
  along the world's X as (0, 10), and an INSERT put later in that UCS at rotation 0 shows the block as it was drawn. The reference that
  Convert to block leaves is turned by the UCS (rotation 90) so that the drawing looks unchanged, and a file WBLOCK writes holds its
  objects in the UCS axes with the base point at its origin. ATTREDEF defines its new block the same way and puts each reference at the
  rotation of the old one, as AutoCAD's routine does. A UCS that only moves the origin changes nothing.
  A selection holding a 3DSOLID, a BODY, a surface, a mesh or a proxy, which the library cannot move, makes its block in the world axes and says
  so (`A 3DSOLID cannot be turned to the axes of the UCS: the block is defined in the world axes.`) rather than failing.
- **FIXED.** BATTMAN keeps the values of a renamed tag when the rename is applied first and synchronized after: Apply with "Apply
  changes to existing references" off, then Sync in the same dialog (or after Select block), gives each INSERT the value of the tag it
  had, where it gave the new tag its default and dropped the old attribute.
- **FIXED.** GROUPEDIT on an object in more than one group asks `Object is a member of more than one group [Accept/Next] <Accept>` as
  UNGROUP does (checked in AutoCAD 2021's console), the groups offered by name, and edits the one reached; it took the first group in
  the dictionary's order without asking.
- **FIXED.** HATCHSETORIGIN and the Origin option of -HATCHEDIT and the Hatch Editor on a hatch whose pattern is a user's (a file of its
  own name on the support path, ZIGLINE in ZIGLINE.pat) lay its lines from the real origin: the pattern is read from its file, where
  it was taken to have been laid from (0, 0), so a hatch laid from (10, 5) and set to (0, 0) did not move.
- **FIXED.** DesignCenter's Open Drawings tab copies a block out of the drawing as it is when the item is copied: a block redefined
  (or an edit undone) after the tab was filled came over as the old definition, from a copy read once.
- **FIXED.** Turning "Allow other programs to connect" off and on again quickly, or restarting the Remote server of a process, no
  longer fails with `The pipe OpenCAD2D.<pid> could not be made: Windows error 5`: a client's connection waited in a read that closing
  its handle does not end, and kept the name of the pipe for as long as the client stayed, so a server started in its place could not
  take it (2 of 3 runs of a loop of 100 stops and starts with a client connected failed, 8 of 8 pass now). `Stop` cancels the reads first,
  and a client's read that it cancels is the end of that connection in the log, no longer a warning with a stack.
- **FIXED.** The Remote client reads a number exactly over the whole range of a double on .NET Framework (it had left everything
  beyond 1E290 and under 1E-290, and every subnormal, to the runtime's parser, which read 2.4703282292062327E-324 as 4.94E-324):
  300 000 random numbers of 1E-345 to 1E311 read to the bits .NET 8 gives, and only a number past 1.8E308 is left to the runtime.
- **FIXED.** A picture of a plot, a preview or a render between two frames of the canvas no longer lets go of the pictures of the
  canvas's scene (over the cache's cap they were decoded again at the next frame): each renderer has a scene of its own in the cache of
  decoded pictures, and the scene of a renderer that is disposed, or that nobody disposes and is collected, is let go like any picture
  (the plot preview disposes its renderer when it closes: its pictures stayed over the cap for good).
- **FIXED.** `run_many` runs a function of a tool folder the app imports by its path (a folder named `json`, or `Stairs.v2`) in worker
  processes, with a `timeout` too, instead of refusing it: the function is pickled as the place of its folder, and the worker imports
  the folder there.
- **FIXED.** Closing the app within 5 s of Esc on a tool command that does not stop no longer waits the 5 s for the tool: the tool is
  still in the command, and cannot hear of the unload before it is out of it, so it is ended at once as one in the middle of a command is.
- **FIXED.** Printing no longer draws the sheet once for each band of the page: it is drawn once and played into each band, and each band
  goes to Windows as its pixels, not as a PNG written and read again (an A3 of 60 000 objects took 2.4 s, now 1.0 s; the pixels are the
  same but for the antialiasing of 93 edge pixels in a band of 4 million, a level or two apart).
- **FIXED.** -PLOT's prompts and refusals are AutoCAD 2021's words, checked in its console: a layout, paper size, plot style table or
  page setup that is not there is `<x> not found.`, a scale or an offset that is not one `<x> not a valid scale.` or `<x> not a valid
  offset.`, the plot style prompt is `Enter plot style table name or [?] (enter . for none)`, the last two prompts are `Save changes to
  page setup [Yes/No]? <N>` and `Proceed with plot [Yes/No] <Y>:`, `?` lists under `Layout(s) in drawing:`, `Available plot devices.`,
  `Available media sizes.` and `Available plot style tables.` (each name in quotes, as AutoCAD writes them), and the plot area Layout
  offers no Center for the offset.
- **NEW.** -PAGESETUP, the command-line page setup of AutoCAD 2021: the questions of -PLOT's detailed configuration from the output
  device on, for the current layout (the Model tab or the layout shown, even with a viewport worked through), kept in it as one undo
  step; nothing is plotted.
- **FIXED.** The test of the Windows clipboard (a watcher asking for the text while a copy is made) runs only where `OPENCAD2D_CLIPBOARD_TEST=1`
  (the GitHub build sets it): it wrote the real clipboard of whoever ran the suite, and lost a picture or files they had copied. The
  test that counts the folders `--screenshot` leaves under the temporary folder looks only at those of its own runs, which have a
  temporary folder of their own; it failed when another check's screenshot ran at the same time.
- **FIXED.** A settings file (and the plugin startup list) in UTF-16, with or without a byte order mark, that holds an escaped quote
  (`"Fancy\"Sans"`) is read, not taken for cut off: the check that tells a file cut short by a crash looked at bytes, so the byte
  after a backslash was half of the quote it escapes, and the file was copied aside as `.bad` and replaced by the defaults.
- **FIXED.** The files a user saves or exports that hold work of their own are written in one piece, a temporary file beside them and
  the file replaced when whole, as the settings are: a new workbook and a data extraction (.xlsx, .csv, .txt), the CSV of a data link,
  a data extraction settings file (.dxe), the list of named selection filters, the custom spelling dictionary after a word is deleted,
  a plot style table (.ctb, .stb), a plot stamp parameter file (.pss), a publish list (.dsd), a layer state export (.las), a layout
  template (-LAYOUT Save as, .dwt and .dwg) and the registry file of `vl-registry-write`. A text no XML holds (a control character) in a cell used to leave the user's workbook cut off
  once the write had begun; it now fails the write and leaves the old file. Where the folder lets the file be changed but no file be
  made in it (a share's access list), the file is written in the system's temporary folder and its bytes copied over the file, as a
  plain write would, so a text no XML holds leaves the old file there too. Exports that make a new file of a drawing (pictures,
  reports) are written as before.
- **CHANGED.** Whether a TIFF is bitonal, which building the display asks for every IMAGE, is read from the file's header and its first
  directory (4 KiB pages, a seek to the directory at the end of a scan) and not from the whole file: for a scan of 200 MB the answer takes
  under 1 ms, where reading it took 87 ms with the file cached and the file's size from the disk without (up to 1 GB held in memory).
  The result is the same.
- **CHANGED.** UNDO Control None and One keep no copy of the drawing for steps that can no longer be undone, so 40 edits under None hold
  one drawing in memory and under One two (under All 41). REDO is off under None as AutoCAD 2021 has it (`REDO command disabled. Use
  UNDO C to turn it on.`); under One it puts the step just undone back, as AutoCAD 2021 does, and says `Nothing to redo` for a step
  undone before One was set, which setting One forgets. Under One a REDO leaves only the step redone to undo.
- **FIXED.** A viewport configuration changed (-VPORTS Save, Restore, Delete, a split, RENAME) in the same step as an edit of the drawing
  (a RENAME that renames a configuration and a layer, a routine's command) is taken back by U and put again by REDO with it, and by a
  command that is cancelled or fails; the configuration kept its new value before.
- **FIXED.** `DxfDatabase.Filename` follows a Save As, DXF or DWG (a DXF is written through a stream, which left the path of the file
  the drawing was opened from), so a relative path of an external reference is checked against the folder saved to, and it stays on the
  drawing after U, REDO and a command that is cancelled, which read the drawing back from bytes (it was lost there, after Open too), and a REDO after a Save As keeps the new path, not the one the drawing had when the undo left it; it takes
  GeometryHelper 13.16.0.

## 2.1.1 (2026-11-29)

- **FIXED.** A setting an `@on_unload` function sets as the app closes is written to the settings file (the save was posted to a
  window thread that no longer ran, so it was lost). `run_many` called from a tool folder the app imports by its path (named like a
  module, or with a dot) raises a `ValueError` that says why for more than one worker or a `timeout`, where the workers could not
  import the function and failed with a traceback each.
- **FIXED.** A Python tool's snap finder that reads `setting()` is answered while a command of the same tool waits at a prompt
  (`get_point`, `get_entity`, `cmd(..., PAUSE)`): the finder's thread has a connection of its own to the channel of the tools, where
  before it waited for the prompt's, so the tool's snaps were dead while the user picked a point for it (the question went
  unanswered until the prompt ended).
- **FIXED.** `@on_unload` runs when the app closes, as the guide says: each tool's process is told to leave and given up to 5
  seconds altogether to run its unloaders before it is ended (a tool in the middle of a command is ended at once). A tool's token
  is taken back only after its unloaders have run, so an unloader can read and set the tool's settings; what an unloader prints goes
  to the app's log. The `on_unload` example no longer calls `write`, which raises there.
- **FIXED.** `connect()` inside a Python tool connects to the channel of the tools, the app that started the tool, as the guide says:
  it needs no "Allow other programs to connect" and is the right app when several are running (before it raised "No OpenCAD2D is
  running" with the setting off). `connect(pid=...)` and `connect(drawing=...)` look for a running app as before.
- **FIXED.** Text a tool command printed without ending the line, before it failed or was cancelled, no longer starts the first line of
  the next command (`abchello`): it is written to its own run, or dropped where the app has ended the run.
- **FIXED.** `run_many` no longer lets one item bring the run down: a value the caller cannot rebuild is that item's error with a
  timeout (it raised out of the call) and in the pool (it broke the pool, failing every item after it), and an item that calls
  `sys.exit` is its error in the pool, with `workers=1` and with a timeout (it raised `SystemExit` out of the call, or was a
  lost worker).
- **FIXED.** A tool whose folder is named like a module that is loaded or installed (`json`, `queue`) or has a dot or a space in its name
  (`Stairs.v2`) loads and binds its commands: it is imported by its path under a name of its own. A snap finder that raises with a
  lone surrogate in its message (an unpaired one in a Windows file name) no longer ends the tool's snap thread for good: the question
  is answered with an error and the next is answered.
- **FIXED.** The DrawRandom Python sample (PYRANDOM) ends cleanly on Enter at "Specify opposite corner" instead of failing with an
  `AttributeError`.
- **FIXED.** The guide's stub numbers are those of the generator now (938 types, 19 547 members, 19 namespaces, 36 members named
  `None`, `True` or `False`, three types written `Any`), the Ctrl+C sentence for the pool path of `run_many` says that the running
  items are not waited for, and the tool tests of `tests/python` run on both runtimes, as a tool does on a machine without .NET 8.
- **FIXED.** A Python tool whose packages could not be installed no longer leaves a half-made venv behind: deleting it is tried again,
  five times in 1.5 s, where a virus scanner or the indexer still holds a file of the pip run that has just ended (a single try that
  failed left the folder in place).
- **FIXED.** Uninstalling OpenCAD2D removes the .dxf and .dwg file association on a first install too: the uninstaller's check of
  the registry ran when the setup was run, before the association existed, so it never ran `--unregister` and a double-click on a DXF
  afterwards said "Windows cannot find ...OpenCAD2D.exe". `OpenCAD2D.exe --unregister` now decides when it runs: it leaves an
  association that names another folder's OpenCAD2D.exe and removes one that names itself.
- **FIXED.** A setup over an installed OpenCAD2D no longer overwrites a sample Plugin or Python tool you edited (a sample folder you
  deleted comes back), and uninstalling removes the `__pycache__` that running a sample Python tool wrote.
- **FIXED.** `OpenCAD2D.exe --screenshot` removes its settings and plugin folders under the temporary folder when it ends, and those
  of earlier runs that were killed or are a day old; they piled up (1 960 folders, 137 MB after a test run).
- **FIXED.** A save no longer writes over the drawing in place: the file is written to a temporary file beside it (`plan.dxf.<guid>.tmp`)
  and put in the place of the old one only when whole, so that a disk that fills, a share that drops or a crash part way leaves the old
  file as it was (the old way left a truncated file and no other copy). Where the replace is refused (a file another program holds) the
  finished file is copied over, as a plain write would, so a save never fails where the old way worked; a drawing that is a symbolic link
  is written where it leads. QSAVE, SAVEAS and SAVE keep the old file as `plan.bak` beside it, for a DXF and a DWG, as AutoCAD does with
  ISAVEBAK 1 (a read-only `plan.bak` is cleared and replaced; one another program holds is left and the save made without a
  backup, said in the log). **NEW.** ISAVEBAK (1 at the start, 0 for no backup) is kept in Global settings (`saveBackup`), as AutoCAD keeps it in
  its registry, so every drawing and session follows it, and so do the saves Remote and the MCP attached to the app make (they go
  through the window's Save As); only the MCP's local backend and plugin code calling `CadDocument.Save`/`SaveAs` keep no `.bak`.
  A file another program holds open is still written, by copying the finished file over it, with the old one copied to `plan.bak`.
  DXFOUT, the autosave copy and the other drawing writers (WBLOCK, the transmittal) are atomic too.
- **FIXED.** A typed SAVEAS (FILEDIA 0 or no window), QSAVE of a drawing with no file, and DXFOUT onto a file that is there now ask
  "A drawing with this name already exists." and "Do you want to replace it? <N>:" and write only on Yes, as AutoCAD 2021 does (checked in
  accoreconsole: SAVEAS asks after the file, DXFOUT after the settings, and a SAVEAS to the drawing's own file does not ask); the file was
  replaced without a word, and a script written for AutoCAD that answers Y had its answer read as a command (`Unknown command "Y"`).
- **FIXED.** RECOVER opens a DWG: it is read by the DWG reader and audited with its errors fixed, as a drawing of no file "plan.dwg
  (recovered)"; a sound DWG was read as DXF text and gave "Nothing could be recovered".
- **FIXED.** UNDO Mark and Back work as AutoCAD's marks do: marks stack, Back goes to the latest and uses it up (the next Back goes to
  the one before, or asks "This will undo everything. OK?"), and a mark whose step an undo has taken back is gone; before, one place was
  kept for ever, so a second Back said "Mark encountered" at a mark that was no more, and left objects erased.
- **FIXED.** UNDO Control One keeps the last step alone after REDO too: after `U U`, `UNDO Control One`, `REDO REDO` a second U still
  undid the step before the last.
- **FIXED.** DXFOUT, and the MCP tools that write a copy, write the objects ISOLATEOBJECTS or HIDEOBJECTS hid as shown, as SAVEAS does:
  the copy of a drawing with one line isolated held every other object invisible.
- **FIXED.** A tangent, parallel or other constraint solves far from the origin: a drawing in millimetres on a national grid
  (X near 5E8, Y near 2.3E9) answered "Constraints cannot be satisfied" or left the objects not tangent, as the solver's steps and
  tolerances were those of a drawing near the origin. Drawings within 1E6 mm of the origin are solved as before, bit for bit.
- **FIXED.** A constraint correction of 0.1 mm at 2.3E9 mm from the origin is written to the object: the solution was taken for rounding
  where it differed by less than 1E-10 of the number (0.23 mm there); the threshold stops growing at 1E6 (1E-4 mm).
- **FIXED.** A save writes the editing time and the user's timer into the file (`$TDINDWG`, `$TDUSRTIMER`, `$USRTIMER`), as AutoCAD does,
  so TIME's total editing time and the timer carry on from the earlier sessions; they went back to what the file held when it was opened.
  The clocks of TIME now start when the drawing is opened, not when TIME is first used.
- **FIXED.** PASTECLIP of viewports copied on a layout into model space no longer puts VIEWPORT objects there: they are left out and
  said, and the other objects pasted.
- **FIXED.** Windows logging off, shutting down or restarting no longer ends OpenCAD2D with no question: the app asks
  "Save changes to ...?" for the drawings with changes, as AutoCAD does, and Cancel stops the logoff or shutdown. Before, 9 minutes
  of work since the last autosave were lost to a Windows Update restart.
- **FIXED.** A drawing double-clicked in Explorer while the first start still shows a startup question (a plugin outside the
  trusted folders) no longer ends in "Object reference not set to an instance of an object" with the drawing never opened: it is
  kept and opens once the window runs.
- **FIXED.** A pan with the middle button no longer sticks on when Alt+Tab, the Windows key or a prompt of another program takes the
  mouse away: the view stopped following the mouse with no button held. Esc ends a pan too, and a box or a grip press that loses
  the mouse is dropped.
- **FIXED.** A fault that comes back while the "An error occurred" box is up (a timer or a render pass raising it again) is written
  to crash.log but no longer stacks a second box on the first. A fatal error is written once, not twice, and an out of memory error
  first saves the autosave copies of the drawings with changes and says so in its box. A crash log path the system refuses
  (`C:\a:b`) no longer throws from the log.
- **FIXED.** `(getfiled "Pick" "" "dwg|dxf" 0)` opens the dialog (with `dwg;dxf` as the filter) instead of "internal error".
- **FIXED.** Esc closes the Blocks palette, Load/Unload Applications and the Geometric Tolerance Symbol and Material Condition
  pickers; Enter in the "Save changes to ...?" question answers Save, as in AutoCAD.
- **FIXED.** DRAWINGRECOVERY shows one Drawing Recovery palette, brought to the front and given the new list, not another palette
  on top each time it is typed.
- **FIXED.** The MCP `save` with a path no longer replaces any file it is given: `save path "C:\plans\A-101.pdf"` over the plot of
  that sheet wrote DXF text into the PDF, and `save path "...\other.dxf"` replaced another drawing, with no question. It now takes
  only `.dxf`, `.dwg` and `.dwt` (`.dxf` where there is no extension) and refuses a file that is there ("is there already") unless the new
  argument `overwrite` is `true`, as `save_as`, `plot_pdf` and the other writers do; the drawing's own file needs no `overwrite`.
- **CHANGED.** The MCP file tools (`save`, `save_as`, `plot_pdf`, `export_svg`, `export_to_file`, `open_drawing`, `check_standard`,
  `compare_drawings`) refuse a relative path with "Give a full path": it was read from the folder the client started the server in
  (Claude Desktop's install folder, System32), which nobody had told the agent.
- **FIXED.** `CadApplication.GetRunning()`, `new CadApplication()` and the MCP `--attach` lookup no longer throw `Access is denied`
  when a stale instance file in `%LocalAppData%\OpenCAD2D\Remote` names a process id that now belongs to a process the client may
  not open (System, a service, another user's; 117 of 388 processes on a test machine). Such a file is not listed. A file whose
  process id was taken by an ordinary program is ignored and removed, where it counted as a running app and made
  `new CadApplication()` wait 5 seconds and fail: the app now writes when its process started into its file (`processStarted`), and
  a client compares it with the process that has the id (an older file is judged by its write time).
- **FIXED.** An MCP server attached to the app looks for it again when OpenCAD2D is closed and started again (a new process, a new
  pipe): every tool failed with "did not take the connection" until the MCP client itself was restarted. It looks again only when
  the old process is gone, not when the app refuses a request as busy (the drawing chosen is kept then), and it does not go on
  with the new app unannounced: the first call says "OpenCAD2D was restarted ... open it again with open_drawing", so no call acts
  on another app's active drawing. A server started with `--pid` still says its process is gone.
- **FIXED.** `CadApplication.GetRunning()` waits at most 2 seconds for each app: an app whose window was busy with a long command
  (a regeneration, a big hatch, another program's 30-second `SendCommand`) held the call for as long as it lasted, and every app
  listed after it. It is now listed with no drawings, as the documentation said.
- **FIXED.** The Remote client (`RemoteJson`, and the numbers `CadRemoteRun.RunCommand` types) writes and reads a coordinate as the
  same double between .NET Framework and .NET 8. Framework's `"R"` text read a unit in the last place off on .NET 8 for 48 of
  1 000 000 random coordinates (`9869.0054891021009` was written as `9869.0054891021`), and Framework's own parser read 508 of 1 000 000
  numbers written by .NET 8 a unit off (`4330.910343830898` came back as `4330.9103438308985`). On the Framework a number is now written
  in the first of 15, 16 and 17 digits that reads back, and read by integers, correctly rounded.
- **FIXED.** The MCP layout reads of an attached server (`query_entities` and the others of a layout) no longer compare every
  entity with the whole list of handles of the layout: a layout of 20 000 lines took 4e8 compares.
- **FIXED.** A PDF of many pages is written faster: the sheet boxes are patched into the cross-reference table in place, not by
  removing and inserting ten characters of the whole file for each entry (200 pages of 5 000 lines, 3.5 s to 2.3 s).
- **FIXED.** The cache of decoded pictures (images and OLE frames drawn) is bounded to 512 MB, where a session or an MCP server that
  opened many drawings with pictures kept every one for the life of the process: the ones asked for longest ago are let go. The
  cap is soft: the pictures of the scene being drawn (this frame and the one before) are never let go, so that a drawing of nine
  pictures of 64 MB keeps all nine and does not decode and draw them again for ever. A picture let go is not disposed, as the canvas
  may still hold it; the garbage collector is told what each decoded picture weighs (`GC.AddMemoryPressure`) and that it is gone when
  the picture is collected, so that it does not leave the native memory of an unreferenced picture to the next collection that happens.
- **FIXED.** In the app (.NET 8) AutoLISP `open`, `load` and `load_dialog` read a file that is not UTF-8 as UTF-8 and wrote with
  no encoding named as UTF-8: an ANSI `.lsp` or `.dcl` with `é` came out as `caf?`, and `(write-line "café Ā" f)` wrote UTF-8 bytes
  (`C3 A9`) where AutoCAD writes `E9 20 5C 55 2B 30 31 30 30` (the system's ANSI page, `\U+0100` for a letter it lacks). The page
  is now the system's (1252, 1258 ...), not `Encoding.Default`, which is UTF-8 there; a CSV read for a data link had the same fault.
- **FIXED.** `vl-file-rename` no longer loses the target when the move fails: with `src.txt` open in the routine,
  `(vl-file-rename "src.txt" "dst.txt")` gave nil and had already deleted `dst.txt`; it now gives nil and `dst.txt` keeps its text. A
  read-only target is not replaced (nil), and a target moved aside that cannot be deleted puts everything back.
- **FIXED.** The `vlax-curve-*` functions take an entity of a block definition (the name `nentsel`, `tblsearch` with -2 or `entnext`
  gives), as AutoCAD does: `(vlax-curve-getEndPoint nl)` of a line (0,0)-(10,0) in a block gave `bad argument value: AcDbCurve 259`
  and now gives `(10.0 0.0 0.0)`. An erased entity is still refused.
- **FIXED.** After a hard error in a reactor's callback, all the callbacks still queued are dropped; they ran later
  inside the next unrelated evaluation (a `(getvar "CLAYER")` ran the second reactor's callback). The `; error: ...` line a callback's
  error writes now ends with a line end, so what comes next is no longer glued to it (`; error: divide by zero1`).
- **FIXED.** `(vlr-notification reactor)` of a reactor that never set one gives the symbol `ACTIVE-DOCUMENT-ONLY`, so
  `(eq (vlr-notification r) 'active-document-only)` is T.
- **FIXED.** `vla-Item` of a block called in a loop no longer wraps every member of the block for each call: 1000 calls over a model
  space of 20 000 lines took 15 s, and take under a second.
- **FIXED.** `angtos` in mode 4 (surveyor's units) writes the letter alone near an axis as AutoCAD does where the bearing rounds to the
  quarter at the precision: `(angtos 1e-7 4 2)` is `"E"` (it was `"N 90d0' E"`), `(angtos 0.0087 4 2)` `"N 89d30' E"`, 89.9999 degrees at precision 4
  `"N"`; checked against 1477 values of AutoCAD 2021 for precision 1 to 8. Precision 0 keeps its old result.
- **FIXED.** A string with a line break, a tab or another control character, given to AutoLISP `entmod` or `entmakex` for a text, no
  longer breaks the drawing: it is written in the caret form of a DXF (`a^Jb`, a literal caret as `^` and a space) and `entget` gives
  `"a\nb"` back, as AutoCAD 2021 does. Before, `(entmod ... (1 . "a\nb"))` on a TEXT kept `"a"` and a drawing saved after it could
  not be opened again (`line 745 should be a group code`); the same for an XRECORD from `entmakex` with `(1 . "line1\nline2")`.
  `entmake` of a TEXT with a line break keeps it too (it gave `"x y"`), and a control character in a name, or in a group that holds a
  path (an IMAGEDEF's file, a DIMENSION's style), gives nil in `entmod`, `entmake` and `entmakex` (an XRECORD too); the groups 1 and 3 of those
  records keep a `^` as it is. A line break in a 1000 string of extended data is written in caret form too, as AutoCAD writes it (`a^Jb^ c`).
- **FIXED.** AutoLISP `entmake` of an INSERT takes a whole number for its scales and turn: `(41 . 2)` and `(50 . 1)` made scale 1
  and turn 0, and now give `(41 . 2.0)` and `(50 . 1.0)` as AutoCAD does.
- **FIXED.** AutoLISP `initget` reads a comma as AutoCAD does: `"LTYPE,LT"` is the one keyword LTYPE, typed as LT, LTY, LTYP or
  LTYPE, and the get function gives `"LTYPE"`; before, LT was a keyword of its own and LTY was refused.
- **FIXED.** AutoLISP `entmake` and `entmod` give nil, as AutoCAD does, for a layer name the drawing refuses (`"A<B>C"`; `entmod`
  ended the routine with `internal error`, `entmake` made the layer), and for a colour outside 0 to 256; `entmake` of a CIRCLE with a
  radius of -5 makes radius 1 and writes `Invalid circle radius (-5.0000) defaulted to 1.0000.`; a lineweight that is none of the
  standard ones (`(370 . 7)`) is stored as -3. A real that is infinite or not a number (`(exp 1000)`) gives nil, also in an XRECORD from `entmakex` and in
  extended data (1010 to 1013, 1040 to 1042), so a saved drawing never holds `Infinity` or `NaN`.
- **FIXED.** AutoLISP `wcmatch` and the `ssget` filter no longer freeze on a pattern with many stars: `"*a*a*a*a*a*a*b"` on 44
  letters took 227 ms and each star or letter more multiplied it (100 letters and 8 stars took hours); it is now answered at once.
- **FIXED.** A JSON text nested more than 256 levels deep (a Remote message, a `plugin.json`, a `share.json`, the answer of
  the Share site, a standards file) is refused with a plain error where it ended the whole app on a stack overflow, with every
  unsaved drawing; a `plugin.json` of that kind in the Plugins folder no longer ends the app at every start.
- **FIXED.** The settings file, the plugin startup list and trusted folders, and the tool palettes are written to a temporary
  file that replaces the old one when whole, so a crash or a power cut inside a save leaves the old file; one that does not read
  (cut off) is copied beside it as `settings.json.bad` before the defaults are used, so the next save no longer writes
  them over the user's settings for good (an empty file is not copied: it holds nothing to keep). An empty settings file no
  longer stops the start with an error. A settings file or workbook that is a symbolic link is written where the link leads,
  and a file another program holds open so that it cannot be replaced is still written (over, as before).
- **FIXED.** A Remote message that declares a length of up to 512 MiB no longer makes the app reserve that much memory before
  one byte of it arrives; the message is read in as it comes.
- **FIXED.** A workbook (`.xlsx`) with a cell beyond Excel's sheet (past row 1 048 576 or column XFD, as `A2000000000`) is read
  with that cell passed over, where a data link to it failed with an out-of-memory error.
- **FIXED.** Writing cells back into a workbook goes through a copy that replaces the workbook when whole, so a failure (a text
  with a control character no XML part can hold) leaves the workbook as it was, with its sheet.
- **CHANGED.** `AttachReferenceViewModel.Close(CadDialogAction)` (OpenCAD2D.Wpf) now returns `bool`, false where OK was refused
  (a scale typed as 0) and the dialog must stay open; it returned nothing before. Callers that ignore the result compile as they did.
- **FIXED.** The Attach PDF Underlay dialog no longer rounds the scale the Unit box sets to two places: millimetres in a drawing
  of metres gave `0.00`, which OK read as scale 1 (an underlay 1000 times too big), and inches in metres gave 0.03 for 0.0254.
  The box shows four places and OK keeps the exact factor until the box is edited; the point, scale and rotation of the xref and
  image Attach dialogs are kept whole the same way. A scale typed as 0 in an Attach dialog is refused with "Value must be positive
  and nonzero." and the dialog stays open, where it was silently read as 1.
- **FIXED.** BLOCK and WBLOCK keep the base point exactly as picked: after Pick point the dialog showed 1234.57, 987.65 for a point
  at 1234.5678, 987.6543 and the block was made at the rounded point (up to 5 mm off in a drawing in metres). The point is read
  from the boxes only where one was edited.
- **FIXED.** FIND's Replace after Find what or an option was changed no longer replaces in the result found for the old text: it
  searches again first, and with no match it records no undo step and leaves the drawing unmodified.
- **FIXED.** OK and Apply in Global settings keep the recent files, command uses and plugin setting values recorded while the
  dialog was open (by Remote, MCP or a tool), instead of putting back those it opened with.
- **FIXED.** The sheet set dialogs say "The sheet is no longer in the sheet set." (or "subset") on OK when another copy took it out
  of the file, instead of raising an error, and a sheet set file that cannot be read again as a dialog opens shows the set as it
  was last read with a yellow notice instead of failing to open.
- **FIXED.** A second drawing recovered from the same file (room.dxf opened twice after it was damaged, or room.dxf in two
  folders), and a second BTESTBLOCK of one block, no longer replace the first without asking: the first, with its unsaved
  changes, stays open and the second is titled and listed as "room.dxf (recovered 2)". A drawing given to the window under the key of one with
  changes not saved is numbered the same way (a file already open with changes is shown, not opened twice), and one with none that it replaces is closed as CLOSE closes it (the extensions
  told, AutoLISP's reactors raised and its files closed, the Xrefs let go).
- **FIXED.** Save As, Ctrl+S and Save All write the drawing they were asked to save and keep the list right even when work queued
  on the window's thread (a file handed over by a second start, the Remote channel) runs while the status bar's meter repaints: the
  drawing shown at that moment was saved to the file chosen and the drawing asked about left the list. Work sent by Remote, the
  MCP server or a Python tool, CLOSE and QUIT, and a file handed over by a second start now wait for a save to end, and the window
  does not close in the middle of one.
- **FIXED.** The settings file is no longer written for every command (Undo, Redo and Delete each wrote it): the commands used and
  Recent Commands are written once a minute and when the window closes.
- **FIXED.** A drawing opened in the background and stopped (Esc) after it was read now tells the extensions it is closed, as it
  told them it opened.
- **FIXED.** Autosave of plan.dwt (or plan.dws) and plan.dxf in one folder no longer write one copy: the copy of plan.dwt is
  plan.dwt.autosave.dxf. Autosave leaves a drawing in a reference edit alone (its copy held the working set twice), writes a
  drawing again only when it changed since its last copy, and removes the copy it wrote when the drawing is saved or closed.
- **FIXED.** Quitting, and closing the window, let go of each drawing as CLOSE does: AutoLISP's `vlr-beginClose` reactors are raised,
  the files a routine left open are closed and the extensions are told the drawing is closed.
- **FIXED.** A Python tool's packages no longer run any code before you say yes: the list for the question is made from wheels only
  (`--only-binary :all:`), where pip's dry run used to build a package that came as a source archive (running its `setup.py`)
  and to fetch a `name @ https://...` link; the install after the yes takes wheels only too. A package with no wheel for the
  Python is refused with pip's lines and `A tool's packages come as wheels only`, and a line of `requirements.txt` that is a
  link or a path (`name @ url`, `git+https://...`, `./pkg`, a `.whl` or `.tar.gz` file) is refused, `requirements.txt line 2: a
  link or a path is not taken, only the names of packages`.
- **CHANGED.** A Python tool's packages install as wheels only, before the question and after it: a package, or a dependency of
  one, that has only a source archive is refused (`A tool's packages come as wheels only`) where pip used to build it. To use such
  code, put it in the tool's own folder (the tool imports from there) or ask the package's author for a wheel; and a line of
  `requirements.txt` is kept only where all of it is a package requirement in plain ASCII: a name, optional `[extras]`, optional
  version clauses (`>=1.26,<2`, `==1.0.*`, `~=1.4`), an optional `; marker` of letters, digits, spaces, quotes, dots, brackets and
  comparison signs, then a comment. Anything else is refused with its line number: a word that starts with `-` (pip reads it, and
  the rest of the line, as options: `evil --no-binary evil` made it build the package), ``, a link or a path, a name that ends
  as an archive does, a character that is not ASCII (a byte order mark only as the first character of the file), a control
  character or line break pip splits at, and a line that ends in a backslash.
- **FIXED.** A DCL dialog is modal to the whole app, as AutoCAD's are: a floating palette (Tool Palettes, Design Center and the
  rest) takes no input and the taskbar cannot close the window while a routine waits in `start_dialog`, where only the window
  under the dialog was switched off and a palette tool could start a command under the suspended routine. Each window has its
  input back when the dialog ends, nested dialogs from the inside out.
- **FIXED.** A DCL dialog opened with no position over a maximized window on a second monitor is centred on that monitor, not on
  the primary one.
- **FIXED.** A pip run of a Python tool that takes over 10 minutes is ended with every program it started (the build of a package
  runs in children of pip), and the wait for its output has an end: before, the run waited for those children, and with it every
  other tool's first command, which waits for the same gate.
- **FIXED.** A cover picture of a Share tool that the decoder rejects with any error (a bad argument, an overflow, a COM error) is no
  picture on the Download from Share card, not a crash box.
- **FIXED.** The Intersection snap no longer shows at the sample points of a spline or an ellipse: two pieces of one curve drawn
  in pieces that meet end to end are not a crossing (an ellipse 200 by 100 gave Intersection at any of its 180 sample points
  under the cursor). A spline that crosses itself still gives Intersection at the crossing, and so does any other object
  crossing the curve.
- **FIXED.** Starting a command (a ribbon button, or a `^C^C` macro) while an AutoLISP form waits at another command's prompt now
  ends that command too, with its `*Cancel*` and the close of its undo step; before, the form ended and the next command ran inside
  the first one's undo step (LINE, `(getpoint)`, then CIRCLE and U took back the line as well).
- **FIXED.** A wild-card pattern with a range back to front (`[Z-A]`) or an empty set (`[~]`) no longer raises an error in Quick
  Select, the Layer Translator filter, FIND, -PURGE and the other commands that take a pattern: `[Z-A]` matches nothing, `[~]` any one
  character.
- **FIXED.** SELECTSIMILAR with Name on takes the references of a dynamic block in any state, as AutoCAD does: it compared the
  anonymous block names (`*U12`, `*U13`), so a stretched DOOR was not like the unstretched one.
- **FIXED.** FILTER's Text Height of an MTEXT is its letter height (group 40), not the height of its box (group 46, 0 for most):
  an MTEXT of 2.5 mm letters with no box height passed `Text Height = 2.5` for none of the objects, and Add Selected Object wrote
  `Text Height = 0.0000` for it.
- **FIXED.** LAYOFF, LAYFRZ, `(nentsel)` and the snaps of plugins no longer reach an object inside a block that is not drawn (on a
  frozen or switched-off layer, layer 0 taking the layer of the reference it is in, or invisible): picking the visible line over a
  circle of 1 mm radius on a frozen layer turned off the circle's layer, not the line's.
- **FIXED.** A filter.nfl whose element holds text where a number is needed, or a group code past 2 147 483 647, now gives "Syntax error
  in Named Filter List file.  Delete filter.nfl." and FILTER goes on, instead of failing every time it is used.
- **FIXED.** The preview of Add Vertex with Copy (and of Base point in the grip menu's Lengthen, Radius and similar items) is drawn
  again at once after Undo, a vertex added or a new base point, where it showed the drawing as it was until the mouse moved.
- **FIXED.** OVERKILL missed a duplicate of a near-vertical line that leans the other way: a line (100, 0)-(100, 50) and one
  (100, 0)-(99.9999999, 50), 1E-7 apart at the far end and under the default tolerance of 1E-6, were left as two ("0 duplicate(s)
  deleted") while the same pair leaning right was found. A line a hair either side of vertical is now compared with the ones across
  the wrap of its direction.
- **FIXED.** FILLET and CHAMFER now apply a sharp corner when the second object is picked with Shift held, as AutoCAD 2021 does
  ("Select second object or shift-select to apply corner"): the two lines are cut or run to their corner whatever FILLETRAD or the
  chamfer distances say, in the preview too, and the radius and distances stay as they were set.
- **FIXED.** LENGTHEN (shortening), TRIM and BREAK keep the handle of a polyline, an elliptical arc and a spline as they do a line
  and an arc: the object is changed in place, with the first piece kept, and only the other pieces are new objects. Before, they
  were erased and drawn again under new handles, so a group, an associative dimension or hatch, or a Remote client that held the
  handle lost the object. (A POLYLINE of the old kind and a 3D polyline are still drawn again.)
- **FIXED.** REVERSE of a closed old-style POLYLINE of straight and arc segments puts its first vertex last, as it does a
  LWPOLYLINE: a closed triangle (0, 0), (10, 0), (10, 10) is (10, 10), (10, 0), (0, 0) afterwards.
- **FIXED.** ARRAYEDIT Replace (Source objects) on a polar array put the replacement at twice the radius: its base point was
  counted twice. A circle of radius 3 picked with its own centre as base point now stands where the radius-5 circles of an array
  of 6 about (0, 0) at radius 60 stood, at radius 60.
- **FIXED.** MOVE and the grips no longer turn a path array into a plain block when its path is in the same selection and they
  only move it: the array stays associative and its items follow the path to where it is now. Moved on its own, or turned, scaled
  or mirrored with its path, the array is still made plain.
- **FIXED.** MLSTYLE Save of a bare file name (`walls`) wrote it in the folder the app was started from, and Load could not find it.
  A name with no folder is now looked for in the support folders and else taken beside the drawing (in Documents where the
  drawing has none yet) by Save and Load alike, and Save says the full path it wrote.
- **FIXED.** A SKETCH of type Spline writes SKTOLERANCE as the spline's fit tolerance; it was always 0.
- **FIXED.** POLYGON with a typed radius lays its bottom side along the UCS X axis, as AutoCAD does, not the world's: in a UCS
  turned 30 degrees the square of radius 10 is turned 30 degrees too.
- **FIXED.** A table formula that reads its own cell, directly (`=Sum(B3:B5)` in B5) or through other formulas, grew at every
  regen, save, open and plot (B3 = 4 and B4 = 6 gave 20, then 40, then 60). The cells of such a loop now show `#####`, as
  AutoCAD 2021 shows an error for them, and stay the same at every update; a formula that reads one shows `#####` too.
- **FIXED.** Rows and columns put in or taken out of a table now move the references of its formulas, as AutoCAD 2021 does
  (checked in its console): `=Sum(A3:A5)` with a row put in above row 4 becomes `=Sum(A3:A6)`, with row 4 taken out
  `=Sum(A3:A4)`; a `$` anchor moves too; a reference to a cell taken out becomes `#ERR`, which shows `#####`.
- **FIXED.** A formula over a range typed far past the table (`=Sum(A1:ZZ99999)`, 6 seconds; `A1:ZZZ999999`, half an hour) is
  cut to the table before it is worked out, the result the same.
- **FIXED.** A field format with a number too long for an int (`%pr99999999999`) or written in non-ASCII digits made
  opening, saving or regenerating the drawing throw: the number is now read as ASCII digits and clamped, and a field that
  cannot be worked out is skipped without stopping the fields after it.
- **FIXED.** A DIESEL field with an argument out of range (`$(index,1e20,abc)`, `$(edtime,1e12,YYYY)`) threw while the drawing
  opened. A negative index, a division by nought and a date past what a date holds now give AutoCAD's error text
  (` $(INDEX,??) `, ` $(/,??) `, ` $(EDTIME,??) `); an index past the list gives nothing, as before. An expression that
  evaluates itself (a file name `$(eval,$(getvar,dwgname))`) ends after 256 levels, and a formula nested more than about 128 brackets deep (each bracket counts twice) is no formula, instead of
  overflowing the stack.
- **FIXED.** A field, a table or a drawing whose fields could not be worked out and was skipped is written to `crash.log` (not fatal, "Caught by: GeometryHelperLog.Err"), not only to the trace; the code pages Import Text and TABLEEXPORT need are registered by the engine itself, in the MCP server and the Python wheel as in the app.
- **FIXED.** The Angle field of a line that points down is between 0 and 2 pi, as AutoCAD's (a line from (30, 40) to (0, 0)
  shows 233.13 degrees, not -126.87).
- **FIXED.** ANNOAUTOSCALE 3 gives the scale to the objects on layers that are not locked, off and frozen ones too, and not to
  those on locked layers (checked in AutoCAD 2021's console: 1 on, thawed and unlocked; 2 on and thawed, locked or not;
  3 unlocked; 4 all). It had it the other way round.
- **FIXED.** An AcExpr field whose whole result is beyond a 32-bit integer (`3000000000`, `2147483647+1`) shows `####`, as AutoCAD
  shows it, instead of a number saved as -2147483648.
- **FIXED.** TABLEEXPORT writes the file in the system's ANSI code page on .NET 8 as it did on .NET Framework (it wrote UTF-8
  without a mark there), and Import Text reads a text file that is not UTF-8 in that page too.
- **FIXED.** Import Text reads the letters of an RTF's `\'hh` in the code page of their font's `\fcharset` or the document's
  `\ansicpg`: a Cyrillic, Greek, Vietnamese or Japanese RTF written that way imports as its letters, not as Latin-1 ones.
- **FIXED.** TXT2MTXT leaves attribute definitions alone ("1 was filtered out.") instead of erasing them and putting their
  default value into the MTEXT; a TEXT's `%%u` and `%%o` become the MTEXT's `\L \l` and `\O \o` and `%%nnn` its character; the
  MTEXT keeps the elevation of the first text.
- **FIXED.** An MTEXT with static columns and a column count of billions, from a damaged DXF, is laid out in at most 1000
  columns instead of hanging or running out of memory.
- **FIXED.** DIMJOGLINE on a linear dimension whose two points coincide no longer writes NaN into the jog's extended data.
- **FIXED.** BATTMAN with "Apply changes to existing references" (or Sync) after a tag was renamed dropped the value of that
  attribute in every INSERT of the block, giving the new attribute its default (GRID renamed AXIS: the INSERT valued B read
  AXIS=A). Each INSERT now keeps its attribute under the renamed tag, also in INSERTs nested in other blocks, one definition
  moved and two tags swapped included.
- **FIXED.** ATTREDEF with a user coordinate system other than World moved the new block's origin by the UCS a second time
  (UCS 100,50 and a base point picked at (5, 0) made the origin (105, 50)); the base point is now the point picked. ATTREDEF
  also stops, leaving every reference as it was, when the block is refused ("Block "TB" references itself.") and no longer puts
  the references anew on the current layer.
- **FIXED.** INSERT's opposite corner and MINSERT's unit cell were measured along the world axes, so in "UCS Z 90" a corner at UCS
  (2, 3) gave the scales (-3, 2) and a mirrored block; they are measured along the UCS axes (scale 2 by 3), the drag preview too.
- **FIXED.** -HATCHEDIT Origin, Default to boundary extents, boxed a loop by its corners and left out the bulges of its arcs, so a
  hatch of a circle drawn as two half circles took its top corners 10 too low; it boxes the loop through its arcs, as HATCH does
  when it makes the hatch.
- **FIXED.** REFSET Add took another INSERT of the block being edited (or of a block that places it), and REFCLOSE Save then failed
  with "would make the block DOOR insert itself. Parameter name: entity"; such objects are left out. -INSERT of the block being
  edited in BEDIT says `Block "DOOR" references itself.`
- **FIXED.** MINSERT refused a block with attributes; AutoCAD 2021 places it and asks the values once.
- **FIXED.** XATTACH and -XREF Attach of the drawing that is open attached it to itself; AutoCAD refuses ("Possible circular
  reference to current drawing."), and so does the app now.
- **FIXED.** U after -XREF Unload left the reference unloaded (only its layer flags went back); it is loaded again, and REDO unloads it.
  -XREF Reload of an unloaded reference is an undo step of its own too, even where the file brings no layers: U unloads it again.
- **FIXED.** -INSERT of `*BOX` (exploded) in the Block Editor of BOX reached the library and printed its raw exception; it says
  `Block "BOX" references itself.` like INSERT. An INSERT whose opposite corner lies on a UCS axis in a turned UCS no longer makes a
  block of scale 1E-16; it says "Value must be nonzero."
- **FIXED.** The hatch and boundary finder dropped the sides of a polyline that lie off the screen, so a boundary partly off the
  screen was not found ("Valid hatch boundary not found."); an object with any part in the view is now taken whole.
- **FIXED.** Picking a hatch inside an area next to a very long open polyline (32 000 vertices touching a wall) took 3.8 s, and HATCH's
  hover preview froze for that long on every mouse move; the dangling pieces are dropped in one pass, and the finder no longer
  counts every pair of overlapping boxes of a long thin chain to choose its sweep (a 200 000-vertex polyline crossing the view took
  15.4 s, now under a second), 3.8 s to about 0.1 s for 32 000 vertices.
- **FIXED.** REGION left out an open heavy 2D POLYLINE that closes a loop with other curves ("0 loops extracted.").
- **FIXED.** UNGROUP of an object in more than one group exploded all of them; it asks "Object is a member of more than one
  group [Accept/Next] <Accept>" as AutoCAD 2021 does and explodes the group accepted; so does a selection made first, and with
  PICKSTYLE taking groups whole a group that holds only members the pick added is not offered.
- **FIXED.** Object Grouping's Rename, Description, Selectable and Re-Order said they were made when the edit was refused; the
  dialog now shows why.
- **FIXED.** A drawing saved, copied with DXFOUT, autosaved, plotted, printed, published, previewed or handed out by Remote (the
  copy MCP and Python save, plot and export from) while a viewport is maximized (VPMAX)
  now has the layout as it was before: before, the viewport was written 392 wide instead of 200, the other viewports of the
  layout off, and a drawing reopened could not be put back with VPMIN ("No viewport is currently maximized."). The drawing in the
  window stays maximized after the write.
- **FIXED.** Deleting the layout that holds `*Paper_Space` (the first tab, normally) keeps the layer overrides (colour, linetype,
  lineweight, transparency, plot style) of the viewports of the layout moved into its place, a deleted layout takes the overrides of its
  own viewports with it (they stayed in the layer), and -LAYOUT Copy and the Template
  layouts give the viewports they copy the overrides of the originals; before, a layer DIM overridden red in a viewport lost the
  override on the move and the copy showed it in its own colour.
- **FIXED.** VPLAYER Newfrz with a name a layer cannot have (`A<B`) says `Invalid layer name.` and goes on; before it took the
  whole command back, the Freeze options before it among them, after the raw text of an exception.
- **FIXED.** LAYDEL, LAYMRG, the Layer manager's Delete and LAYWALK's Purge Layers delete a layer frozen in a viewport, thawing it
  there in the same undo step (which one undo takes back), as LAYTRANS does; before they failed with "The layer TMP is pointed at by
  an object of the file", and in LAYWALK the failure took back the layers purged before it and the walk's own switches.
- **FIXED.** A layer filter expression is no expression where it comes to more than 10 000 alternatives once AND is distributed
  over OR (fourteen groups of two joined by AND), to more than 100 000 rules counted over all its alternatives (fifty-one chains of
  2 000 ANDs joined by OR), or where its brackets nest deeper than 64: thirty groups `(NAME=="a" OR NAME=="b") AND ...` from a crafted
  DXF needed over a billion lists and froze the Layer manager.
- **FIXED.** `CadViewportLayerEditor.SetColor` and `SetTransparency` throw `ArgumentNullException` for a null drawing, as their
  documentation says, instead of refusing it as one older than AutoCAD 2004.
- **FIXED.** A plot style table (.ctb) is read by the object's colour index, not by the index nearest its RGB: colours 10, 50, 90, 130,
  170, 210 and 255, which have the RGB of colours 1 to 7, plotted with the style of 1 to 7 (a table giving colour 1 0.13 mm and colour 10
  0.50 mm plotted a colour 10 line at 0.13 mm). PLOT, EXPORTPDF, PUBLISH and the image plot now carry the index of the object, its
  layer's or its block's resolved as the display does; a true colour still takes the index nearest it.
- **FIXED.** Walking a drawing to its shapes (the drawing JSON, graph and diff of the MCP server and Python) places no more than
  2 000 000 entities through block references: blocks nested a few deep with many references each (40 in each of four levels is 102
  million lines) filled the memory. Each reference it refuses stays as one INSERT and is named in the `refused` list of the report.
- **FIXED.** A TIFF in one strip or tile too big for an array, over about 2 GiB unpacked (40 000 by 20 000 pixels of RGB in one strip; a one-strip scan of 19 000 by 19 000 is still read) is refused, as a picture
  that cannot be read, where it threw an overflow error out of the reader (IMAGEADJUST crashed); a BMP of the smallest height an
  `int` holds is no picture, not an error that dropped the whole image from the display; a PDF stream whose predictor columns passed
  an `int` is left undecoded, not decoded to wrong bytes or allocated at hundreds of megabytes; a PDF picture with a soft mask of
  millions of rows is kept; the TIFF predictor of a PDF picture works for 16 and 1, 2 and 4 bit samples; a true colour TGA with a
  colour map is read by its own pixels.
- **FIXED.** A plot stamp file (.pss) with NaN for an offset or the text height keeps the stamp's own, and a user field that ends in
  a brace is read back whole with the fields after it.
- **FIXED.** The transmittal zip is written through a temporary file with a name of its own, so a file `<zip>.tmp` beside it is no
  longer overwritten and deleted (and a sheet set drawing saved as DWG likewise).
