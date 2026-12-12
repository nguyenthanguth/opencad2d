# Changelog archive

The released versions of OpenCAD2D, newest first. What is not released yet is in [CHANGELOG.md](CHANGELOG.md).

## 2.4.1 (2026-12-04)

- **FIXED.** The Insertion (`INS`) object snap now still finds the base point of a clipped block reference (`XCLIP`) when the aperture is on its clip boundary with `XCLIPFRAME` set to `0`, matching AutoCAD 2021; all other object snap modes (`END`, `MID`, `NEA`, `INT`, `GCE`, `PER`, and the rest) continue to ignore the hidden frame.

- **CHANGED.** Saving a drawing after moving, copying, rotating or otherwise editing an INSERT no longer places the whole block again just to check the drawing extents when the INSERT still lies inside them (GeometryHelper 13.17.3). Saving after moving an INSERT of a block of 100 000 lines that stays inside the extents took 518 ms and now takes 36 ms; $EXTMIN and $EXTMAX are written exactly as before.

- **CHANGED.** The Intersection object snap stays fast under many long parallel lines, such as hatch-like level lines or a long contour polyline, at any angle; before, it compared nearly every pair of them. It finds the same point as before. With 6 000 parallel lines 0.2 mm apart across a 700 mm aperture, a snap took 72 ms at 0 degrees and 317 ms at 45 degrees and now takes about 4 ms and 2 ms; a vertical polyline of 6 000 vertices went from 89 ms to 2 ms, and 6 000 vertical dashes in a row from 62 ms to 1.5 ms. Other drawings snap in about the same time as before (a dense 45-degree lattice of short dashes can take up to 0.7 ms more).

- **CHANGED.** A clipped block or XREF (XCLIP) is built faster and with far less memory: the parts its clip hides entirely are no longer built or kept, and the clipped parts share their drawing settings instead of each holding its own. When `XCLIPFRAME` is 0 the clip boundary is still not drawn, but it can still be picked or caught by a window or crossing, so an XREF whose content is all hidden stays selectable, as in AutoCAD 2021. On a 7.9 MB drawing of ten clipped XREF sheets (2.45 million display items, of which 2.18 million are hidden): opening it takes 3.3 s and 0.86 GB of allocation instead of 5.7 s and 4.1 GB, REGEN 0.8 s instead of 3.6 s, the first pick 20 ms instead of 150 ms, and moving one XREF 0.23 s instead of 0.45 s. The picture is the same pixel for pixel for rectangular clips; for a concave or inverted clip it can differ along the clip edge, one pixel wide (9 pixels on an inverted four-sided clip at 400 x 300), because hidden parts no longer leak their antialiasing across the edge.

- **FIXED.** Object snaps and picks near the edge of an XCLIP no longer latch onto geometry wholly hidden outside the clip boundary. Before, hidden items kept in the display list could answer a snap whose aperture met the clip box or a pick within one pickbox of a cut edge (on `ps001.dwg`, snapping near clipped XREF item `16164F` returned the hidden corner `(26887409.79, -4422652.42)` outside its clip box starting at `x = 26887517.52`; it now returns the visible endpoint `(26887944.61, -4422456.76)`).

- **CHANGED.** Moving, copying or otherwise editing one INSERT of a block (or a bound XREF) that holds dimensions draws only that INSERT again, not every other INSERT of the same block. A dimension that is edited still redraws every block that shows it. Measured on a drawing of 2.45 million display items with ten XREF INSERTs: the display patch after moving one XREF INSERT now takes 513 ms and 609 MB of allocation instead of 4 104 ms and 3 883 MB (second move 455 ms / 610 MB instead of 3 692 ms / 3 886 MB; undo patch 724 ms / 872 MB instead of 4 054 ms / 4 145 MB; redo patch 683 ms / 639 MB instead of 3 905 ms / 3 912 MB); the patched list equals a full REGEN item for item.

- **NEW.** `User Arrow...` at the end of the arrowhead lists of the Dimension Style dialog (First, Second and Leader of Symbols and arrows) and of the Multileader Style dialog (Symbol of Leader Format), as in AutoCAD 2021. It opens Select Custom Arrow Block, the one Leader Settings already has, over the dialog: pick or type a block of the drawing and press OK, and the block is the arrow, listed in the arrowhead lists with its picture and written into the style (DIMBLK, DIMBLK1, DIMBLK2, DIMLDRBLK, or the multileader style's arrow block); Cancel leaves the arrow as it was, and a drawing with no block says so. A dimension drawn in a style whose arrow is a user block now draws the block at each arrow's tip, as big as the arrow size and turned to point the way (before, it drew a closed filled arrow instead), and the sample of the style dialogs draws it too.

- **FIXED.** Object snaps on a clipped block reference (`XCLIP`), and on a clipped PDF underlay, now match AutoCAD 2021. A line whose visible part does not reach the aperture gives no endpoint, midpoint, nearest, intersection, node, quadrant or centre, even when the aperture overlaps the clip edge; the clip frame gives none either. A line whose visible part does reach the aperture still snaps to its true points, even one outside the clip: with the cursor 1 mm inside the edge, a line ending 2 mm past the edge snaps to that hidden end, as in AutoCAD. Insertion (`INS`) is unchanged: it comes from a hidden line when the aperture also meets the clip, and from the frame when `XCLIPFRAME` is 1 or 2.

- **CHANGED.** A PDF with hyperlinks (EXPORTPDF's Include hyperlinks, which is on by default, and PUBLISH) reads the address of each object once for the whole file instead of again on every page, and asks for it only after the object is found to lie inside the viewport's frame. For a layout whose viewport shows 1 000 000 lines, each page after the first now takes 99 ms and 53 MB of allocation in this step instead of 740 ms and 652 MB (the first page still reads every address that its viewport shows: 0.95 s and 0.8 GB); at 100 000 lines 11 ms and 5 MB instead of 47 ms and 66 MB. The PDF written is the same, byte for byte, apart from its creation date and file ID.

- **CHANGED.** The boxes of a space (`CadSpatial.Bounds`, and the remote `bounds` request that `drawing.bounds()` of the Python package sends) are made in arrays of their own size, counted first, and not in lists that grow and are copied: a drawing of 500 000 entities allocates 19 MB per call, the table itself, instead of 38 MB, and takes 8.5 ms instead of 10.1 ms. The remote reply builds its list of numbers at its size (61 MB instead of 78 MB for 500 000 rows), and a page of rows (`skip` and `take`) is copied out directly. The rows and their order are the same.

- **FIXED.** `DRAWINGRECOVERY` (`DRM`, both the Drawing Recovery Manager palette and the command-line list) now also scans the folders of Recent Documents (`RecentFiles`) in a fixed order, each folder once, skipping missing or unreadable folders quietly and without listing any copy twice, so `.autosave` copies left after a crash are found on restart before any drawing is opened; the command-line list also skips a copy deleted or unreadable meanwhile instead of stopping with an error.

- **FIXED.** A large drawing that is closed now frees its memory at once. Before, its undo buffer (up to about 800 MB) stayed in memory for up to 30 seconds after the close. An open drawing still keeps the buffer between edits, as before.

- **FIXED.** DXFOUT (and the save-as-a-copy of the MCP server and Remote) writes the file straight to disk instead of building it in memory first. The file is the same byte for byte. Measured on an 80 000-entity drawing (5.9 MB DXF): 11.9 MB allocated before, 3.6 KB after; 23.7 MB before, 7.8 KB after once the drawing has been edited.

- **CHANGED.** Display: a dots-only hatch (such as `DOTS` or `AR-SAND`) whose mean dot spacing falls under 2 pixels on screen is now filled with an even tint matching what its stroked 1 by 1 dots cover (about 3 square pixels a dot at width 1 and `(1 + w)^2` above it, so `DOTS` at 1.9 pixels apart fills at about 83 per cent, keeping brightness steady across the 2-pixel threshold) instead of drawing every dot as its own rectangle; patterns that mix dots and dashes keep their line-direction spacing, plots never tint, and, where pictures are labelled by item, the whole area of the hatch is its. Filled rings (`DisplayFill2`, block clips, dense hatch tints, and clipped viewports) now reuse the renderer's per-thread `SKPath` instead of allocating a new `SKPathBuilder` and `SKPath` per item, with byte-for-byte identical pixels. On a drawing of ten clipped XREF sheets with 6.94 million pattern dots (net8.0, median of 5): hovering one sheet drops from 553–877 ms to 141–284 ms at one sheet to the screen (and from 598–772 ms to 19–22 ms at the whole extents), selecting everything at the whole extents drops from 3.43–4.23 s to 125–200 ms, and rendering one sheet uses 14–15 per cent less memory (8.1 MB, down from 9.4–9.5 MB).

- **CHANGED.** Display: a clipped block (XCLIP) is drawn and highlighted faster. The canvas set the clip of every item again, 52 120 times for one sheet of a drawing of ten clipped XREF sheets; it now sets a clip once for each run of items that share it, and the picture is the same, pixel for pixel. A highlight (a hover or a selection) kept every item of a block whose box met the view, even one whose part inside the clip was off it; it now leaves such an item out. On that drawing (net8.0, median of 5): the hover of one sheet takes 470 ms at the whole extents (it was 1 030) and 530 ms at one sheet to the screen (600), selecting everything at the whole extents 3.8 s (9.0), and one sheet draws in 180 to 270 ms with half the memory (11 MB, it was 22).

- **CHANGED.** Display: every highlight (the hover and the selection laid over a drawing, clipped block or not) draws an item under half a pixel across as one pixel of the highlight's colour, none where its middle is outside its clip, and a wipeout or a text that small draws nothing, where it drew a short stroke 2 pixels wide. A selected or hovered item drawn by `Render` through `CanvasOptions.Selected` and `Hover` is still drawn whole.

- **FIXED.** A C# source plugin whose `plugin.json` gives a name such as `..`, `.` or `...` is refused with `Plugin .. was not loaded: its name cannot be used as a cache folder.` before anything is built; it used to write its .dll and .pdb beside the plugin cache and delete the other files there.

- **FIXED.** A folder in the trusted folders is trusted itself, not only what lies inside it, so loading that folder as a plugin no longer asks or is refused as untrusted.

- **CHANGED.** Picking where two large objects overlap (external references, big blocks) is faster on the first pick after opening or editing a drawing: across two objects of 200 000 items each, from about 8.6 ms to about 2.6 ms. Which object is picked first is unchanged, with `SORTENTS` on and off.

- **FIXED.** A PNG whose first chunk claims a length that, added to its offset, passes `int.MaxValue` (such as 2 147 483 627 bytes in a file of a few dozen bytes) no longer throws `IndexOutOfRangeException` (a crash dialog on the Image tab) from the size and resolution read: the walk through the chunks stops at a chunk that runs past the end of the file, and the size from the header is given.

- **FIXED.** The lock file of a sheet set (`.DBL`) is written and read in UTF-8, so a user named `Thắng` no longer leaves `UserName=Th?ng` that closing the set cannot recognise as their own (the set stayed locked and every later open was read-only); a lock an older version wrote with `?` in place of those letters is still recognised as that user's own (only where the whole file is ASCII and the stored name has a `?`, so another user's `Th?ng` is not taken for `Thắng` when the file holds other letters), the names are compared in normalization form C (a letter stored as base and marks is the composed one), a `.DBL` that starts with a UTF-8 mark and has a bad byte after it is read with the byte replaced instead of stopping the set from opening, and an ASCII name is written byte for byte as before.

- **FIXED.** An external reference or image on another server or share than the drawing's (`\\serverB\share\x.dwg` from a drawing in `\\serverA\share\plans`, or `\\serverA\shareB\x.dwg`) keeps its full path with Relative path, instead of a `..\..\..\serverB\share\x.dwg` that was not found on reopening; a relative path is written only within the same drive, or the same server and share. The same holds for the workbook path of a data link written as Relative path (`..\..\shB\x.xlsx` for a file on another share of the server is now the full path), and a drawing's link to its sheet set is no longer taken from the drawing's folder to a set on another share of the same server.

- **FIXED.** `UNDO Back` with no mark set now asks `This will undo everything. OK? <Y>` with hidden `Yes`/`No` keywords (`Yes or No, please.` to anything else, asking again) instead of treating every non-`N` text such as `"cancel"` or `"0"` as `Yes` and undoing the whole drawing, matching AutoCAD 2021.

- **FIXED.** `ZOOM` through an unlocked viewport (`MSPACE`) now shares the model-space `ZOOM` prompt and option handlers, adding `Center` (including `nXP` paper scale and twisted views), `Scale`, `Object` (keeping the transparent `'ZOOM Object` refusal `** Requires a regen, cannot be transparent.`) and `Dynamic`; both `ZOOM` paths now re-ask on invalid input instead of ending the command, answering `Value must be positive and nonzero.` to non-positive numbers (`0`, `-2`, `-2X`, `0XP`, `-1/2`) and `Requires a distance, numberX, or option keyword.` (or `Requires a distance (or numberX).` in `Scale`/`Center`) to non-numeric text or fractions with a non-positive denominator (also refusing `-1/-50XP` through a viewport, which `TryFactor` previously accepted as `+1/50`). In model space, `ZOOM`, `ZOOM Scale` and `ZOOM Center` now also accept fractions (`1/2`, `1/2X`), and invalid `nXP` at `ZOOM Scale` (`fooXP`, `0XP`) now re-asks instead of ending with the paper-scale note, matching AutoCAD 2021.

- **FIXED.** OFFSET Multiple: `Undo` now takes back the last offset and returns to `Select object to offset or [Exit/Undo] <Exit>:`, as AutoCAD 2021 does, instead of staying in the Multiple loop with the erased handle as the source where every later pick failed with `Cannot offset that object.`.

- **FIXED.** PEDIT Multiple: `Undo` after `Join` now brings the joined polylines back into the active editing set instead of dropping their handles permanently, so a following option such as `Width` (`5`) updates every restored polyline rather than only the surviving one (matching AutoCAD 2021).

- **FIXED.** STRETCH: a `Window` (or left-to-right implied window) box now moves the objects it encloses whole without stretching vertices of other objects selected by a `Crossing` box (a line `(0, 0)-(100, 0)` crossed at `(100, 0)` and a circle windowed at `(0, 5)` moved by `(10, 0)` now leaves the line at `(0, 0)-(110, 0)` as in AutoCAD 2021 instead of `(10, 0)-(110, 0)`), and an object hit by both a `Crossing` and a `Window` box keeps how it was first selected (`C` then `W` stretches; `W` then `C` moves whole); `STRETCH` now records its selection as `Previous` (so `MOVE` `P` finds the stretched objects); objects on locked layers are reported right after each pick or box's `N found` line with their joined count (`2 were on a locked layer.`) rather than one line per object after Enter; and `CPolygon` now selects with `CrossingPolygon` instead of the polygon's bounding box so `N found` excludes objects outside a concave polygon.

- **FIXED.** LENGTHEN `Total` -> `Angle` now requires an angle strictly between 0 and 360 degrees, refusing values outside `(0, 360)` (such as `-10`, `0`, `360`, or a positive turn when `ANGDIR=1`) with `Value must be greater than 0 and less than 360.` and asking `Specify total angle` again, as AutoCAD 2021 does.

- **FIXED.** XCLIP: a clip on a block whose base point is not (0, 0, 0) was drawn shifted by that base point from where AutoCAD 2021 draws it, and items too small to see were drawn outside the clip. The clip is now read by the whole placing of the block, base point included, as AutoCAD writes it: a block of base point (1000, 500) inserted at (5000, 2000) and clipped to the world (5020, 2020) to (5080, 2080) is shown there (OpenCAD2D put it at 6020 to 6080), and so is a drawing bound with -XREF Bind, whose block keeps the base point of the xref, and a clip made in a tilted system on such a block cuts the block where its prism meets it. XCLIP in OpenCAD2D now writes the same matrix AutoCAD does (the shift by -4000 and -1500 for that block, where it wrote -5000 and -2000). A clip OpenCAD2D wrote earlier on a block of non-zero base point has the old matrix, which AutoCAD draws shifted by the base point too, so such a drawing now shows the same shift in OpenCAD2D: re-clip it (XCLIP, Delete, then New boundary) to put the clip where it was meant. A clip on a block of base point (0, 0, 0), and the clip of an attached external reference, are as before. An item under half a pixel (a drawing zoomed far out) that the clip hides, outside a rectangle, a polygon or an inverted clip, is no longer drawn as a one-pixel dot on the canvas and in a rendered image, and a clipped item whose clip is off the view is skipped: a block of 100 000 lines clipped to 500 by 400, seen whole, draws in 6 to 7 ms where it took 172 to 189 ms (.NET Framework 4.8); an unclipped drawing of 100 000 lines draws in the same 111 to 125 ms. Brings in GeometryHelper 13.17.2. Tests: `XClipDisplayTests`, `XClipPrismTests`, `RenderTests`.

- **CHANGED.** Grips show faster when many objects are selected on a large drawing: with 100 000 objects selected (`SELECTALL`), finding the grips after a zoom, a pan or a change of selection takes 2.5 ms instead of 18.9 ms (16.8 ms instead of 209.8 ms with 1 000 000), on the canvas and in tiled model viewports; the grips and layout viewport tags shown are the same.

- **CHANGED.** Drawings with many dashed lines pan and zoom faster: a view of 100 000 dashed lines draws in 116.7 ms instead of 159.6 ms and allocates 1.0 MB instead of 14.0 MB; the picture is the same, plot-style linetypes included.

- **CHANGED.** Highlighting a large selection is faster: with 100 000 dashed lines selected the highlight draws in 51.9 ms instead of 175.9 ms; with 1 000 000 objects selected, finding what to highlight takes 43.4 ms instead of 105.7 ms zoomed to extents (7.6 MB instead of 46.1 MB) and 0.97 ms zoomed in 20 times; the highlight is the same.

- **CHANGED.** Panning and zooming with the grid on no longer allocates 7.3 MB a redraw at 1600 × 1200 (14.6 MB with grid limits or through a viewport); a grid redraw takes 2.2 ms instead of 3.1 ms (3.8 ms instead of 5.4 ms with limits), and the grid looks the same.

- **FIXED.** DIMLINEAR and DIMALIGNED `<select object>` now accept a segment of a light polyline (line or arc segment, such as a RECTANG side of 50 mm, tied directly to the picked segment's marker and ends rather than through a vertex snap), a circle (measuring its diameter of 20 mm along the chosen horizontal, vertical or rotated direction for DIMLINEAR and through the pick point for DIMALIGNED, tied as `Quadrant` at each end's angle) and an arc (measuring its chord ends, 10 mm horizontally for a quarter circle of radius 10), refusing unsupported objects with `Object selected is not a line, arc or circle.` and asking `Select object to dimension:` again, as AutoCAD 2021 does; they previously accepted only a LINE and exited.

- **FIXED.** ARRAYRECT, ARRAYPOLAR and ARRAYPATH (and ARRAY) no longer repeat `"or or"` in their `Base point` and `Tangent direction` prompts (`Specify base point or [Key point] <centroid>:`, `Specify base point or [Key point] <end of path curve>:`, `Specify first point of tangent direction vector or [Normal]:`), use `[EXpression]` at ARRAYPOLAR's `Angle between` prompt as AutoCAD 2021 does, and implement `Key point` (`Specify a key point on a source object as the base point:`, taking the nearest constraint point — end, middle or centre — on the picked source object and refusing picks off the source objects with `No valid constraint point found.`) and `Expression` (`Enter expression<default>:` / `Enter expression:`, evaluating arithmetic expressions and drawing parameters and refusing invalid syntax, out-of-range/non-integer counts with `Requires an integer between 1 an 32767, or option keyword.`, or disallowed zero values with AutoCAD 2021's messages) instead of silently ignoring them.

- **FIXED.** TEXT now accepts its justification keywords (`Left`, `Center`, `Right`, `Align`, `Middle`, `Fit`, `TL` to `BR`) directly at `Specify start point of text or [Justify/Style]:` and asks `Specify height <...>:` again after `Value must be positive and nonzero.` on a height of nought or less, as AutoCAD 2021 does; it previously refused `MC` there and ended the command on height 0.

- **FIXED.** -OVERKILL: the Ignore keywords `Ltype`, `ltScale` and `LWeight` now map to `CadOverkillIgnore.Linetype`, `LinetypeScale` and `Lineweight` (replacing the previous choice, as AutoCAD 2021 does) instead of leaving Ignore unchanged.

- **FIXED.** -PURGE `Regapps` and the `PURGE` dialog's Registered Applications category now find and delete registered applications (`APPID` records) that no extended data (group `1001`) in the drawing references across entities (including follower records such as `VERTEX` and `ATTRIB`), blocks, tables and `OBJECTS` (including layouts, dictionaries and xrecords), keeping `ACAD` and xref-dependent applications, and writing AutoCAD 2021's `Deleting registered application "...".` and `N registered application(s) deleted.` lines.

- **FIXED.** -LAYER `?` now prompts `Enter layer name(s) to list <*>:`, matches comma-separated wildcard patterns, and prints AutoCAD 2021's five-column layer table (`Layer name`, `State`, `Color`, `Linetype`, `Lineweight`) sorted alphabetically followed by `Current layer: "..."` (or `No matching layer names found.`), instead of reporting that `-LAYER ?` is not available. `LAYMRG ?` and `-COPYTOLAYER ?` now list in the same order.

- **FIXED.** Display: a `CadDocument.PrepareDisplay` cancelled while it draws a block, or after its last progress report, keeps nothing it drew: a drawing of 4 096 lines and an INSERT of a 5 000-line block, cancelled at 4 096, gave a `GetDisplay` of 4 096 items afterwards, and now gives all 9 096.

- **FIXED.** Display: the lists of the entities of the blocks drawn are no longer held after a display is made (19 MB at 50 000 blocks of 20 entities).

- **FIXED.** Closing the last drawing while in the Block Editor (`BEDIT`) now hides and unselects the contextual Block Editor tab (and any open Table Cell tab) on the start screen, detaches the Parameters Manager palette (`PARAMETERS`) so it no longer shows or edits the closed drawing, and refreshes the ribbon's colour, linetype and lineweight boxes.

- **FIXED.** Closing a drawing now clears cached references held by tiled model viewports (`CadTilesView`), Tool Palettes block previews (`ToolPalettesViewModel`), an abandoned Hatch origin pick (`Click to set new origin`), and the View tab's picked named view so the closed drawing can be collected immediately.

- **FIXED.** Remote: stopping the remote server (turning "Allow other programs to connect" off, or closing the app) no longer waits a full second for a wake-up connection to its listener when the machine is busy. `Stop` tried to connect once and waited up to 1000 ms for a pipe that the listener had not made yet or never would, so on a busy machine it took about 1000 ms every time (20 of 20 stops in the test); it now tries for 50 ms at a time while the listener is still there, and the same stops take 72 to 88 ms. The restart tests that allow `Stop` under a second no longer fail by chance.

- **FIXED.** MCP: `set_properties` with a blank or unknown `linetype` (`"   "`, `"NOPE"`) is now refused with the drawing's own message (`The drawing has no linetype ...`) in both file mode and attached mode — whether or not `lineweight`, `linetype_scale` or `transparency` is also given — instead of setting `ByLayer`, masking the refusal behind `No group of edits is open.`, or committing an invalid name, while `ByLayer` and `ByBlock` remain accepted on R12 DXF drawings whose `LTYPE` table omits them.

- **FIXED.** MCP: the tool descriptions of `open_drawing` and `new_drawing` now explain that when attached to a running OpenCAD2D, `open_drawing` opens in a new tab or the tab that already has the file, `new_drawing` opens a new tab, and `discard` is not used.

- **FIXED.** MCP: `set_draw_order` with `above` or `under` now compares `reference` against `handles` ignoring case, so a reference differing only in hex case is refused instead of failing `DRAWORDER` silently.

- **FIXED.** MCP: `describe_kinds` now lists every argument of every entity `add_*` tool (`LWPOLYLINE`, `DIMENSION`, `INSERT`, `MULTILEADER`, `ACAD_TABLE`, `ATTDEF`).

- **FIXED.** Core / MCP: `OpenCAD2D.Core` now registers `CodePagesEncodingProvider` once through its module initializer (`CadCodePages`), so every .NET 8 host and Core entry point — including `OpenCAD2D.Mcp.exe`, `CadDrawingFile.Open`, `CadDocument.Open(Stream)`, `CadDocument.Open(string)`, `CadFonts` and the Python wheel — reads and saves R2000-R2004 DXF and DWG drawings with non-UTF-8 `$DWGCODEPAGE` (such as `ANSI_949` Korean, `ANSI_1258` Vietnamese, `ANSI_936`, `ANSI_950` or `ANSI_932`) without mojibake (for example, `"도면"` previously came back as `"\u00B5\u00B5\u00B8\u00E9"` from `get_texts`).

- **FIXED.** Saving over a read-only drawing now refuses before writing a temporary file or touching the `.bak`, and any other failed save (such as a file held open by another program with `FileShare.Read`) restores the older `.bak` unchanged instead of overwriting it with the current drawing (while files held with delete or write sharing still save as before, and a copy-over that fails part way after changing the target keeps the staged copy of the previous file on disk and names it in the error).

- **FIXED.** PLINE: an arc segment whose end lies straight back along the way the polyline came (Close to a start behind the last vertex, a point there, or Direction pointing the other way from the chord) now says `*Invalid*` and asks the end again, as AutoCAD 2021 does; it wrote a bulge of 1.6E16, an arc of 360 degrees of a radius of 8E16 mm, which broke the extents, the display and the DXF. The Polygonal of VPCLIP and MVIEW and the draW boundary of HATCH share the code and ask the same (AutoCAD's own words there were not measured). A point off the way by less than the point tolerance counts as on it; one 1 mm off over 20 mm is still an arc.

- **FIXED.** U puts the last point (LASTPOINT) back at the vertex left in LINE, PLINE, the Polygonal of VPCLIP and MVIEW, the draW boundary of HATCH, 3DPOLY, MLINE, LEADER, WIPEOUT and the Polygonal of XCLIP, so `@5,0` after `0,0`, `10,0`, `10,20`, U in LINE or PLINE goes to (15, 0), not (15, 20) (measured in AutoCAD 2021 for LINE and PLINE; the others follow them). Enter at LINE's first point goes on from the end of the line or arc drawn last, as AutoCAD 2021 does, and asks `Length of line:` after an arc, leaving along the way the arc ended; it used to end the command. Not measured in AutoCAD: Enter at LINE after a PLINE (an arc segment asks the length here too), a point typed at `Length of line:` (a distance from the arc's end here), a negative length (draws backwards here) and a length of nought (a line of no length here). After U the next LINE goes on from the line left last, and from the line or arc drawn before the command where U took back every segment (a line of no length leaves nothing to go on from, so U brings back what stood before it).

- **FIXED.** MVIEW, VPORTS and -VPORTS worked through a viewport (MSPACE) test the layout, not the model space they work in: they write `Switching to Paper space.`, ask MVIEW's prompt on the paper and write `Switching to Model space.` into the same viewport where they end, as AutoCAD 2021 does; MVIEW refused with `** Command not allowed in Model Tab **` there, and VPORTS and -VPORTS asked the tiled-viewport options of the Model tab on a layout.

- **FIXED.** VPCLIP of a viewport on a locked layer says `The object is on a locked layer.` and `No object found.` and asks `Select viewport to clip:` again, as AutoCAD 2021 does; it clipped it, or deleted its clip.

- **FIXED.** CIRCLE Ttr touches the sides of a polyline (the four sides of a RECTANG, the line and arc segments of a PLINE) as it touches lines and arcs: in the corner of a RECTANG 50 by 30 it makes the circle of radius 5 about (5, 5). CIRCLE 3P with `_tan` before each pick takes the sides of a polyline the same way (`_tan` at (25, 0), (0, 15) and (25, 30) of that RECTANG makes the circle of radius 15 about (15, 15)); only a light polyline (LWPOLYLINE) is taken, not an old-style POLYLINE. Picked at a vertex it takes the side that arrives there (at the first vertex the one that leaves), and steps over a side of no length (a vertex given twice). The radius prompt of Ttr has no base point, as AutoCAD 2021's: a point typed or picked there asks `Specify second point:` and the distance between the two is the radius, and a radius of nought or less says `Value must be positive and nonzero.` and asks again, where it ended the command.

- **CHANGED.** CIRCLE Ttr no longer previews the circle at the cursor at its radius prompt. That follows from the prompt having no base point (a point there starts two points instead of giving the radius); AutoCAD 2021's own window was not checked for a preview.

- **FIXED.** Buttons and menu items bound to `DelegateCommand` that stayed grey after their state changed (UI-01): DesignCenter **Back**, **Forward** and **Up** after navigating (`ADCENTER`), Visibility States **New** (for a block with no states yet, as well as **Rename**, **Delete**, **Move Up**, **Move Down** and **Set Current** on name, selection or order changes, `BVSTATE`), MTEXT Paragraph **Add**, **Modify** and **Remove** (`Paragraph` dialog), External References toolbar and **Change Path** menu items (`XREF`/`ER`), Parametric **Geometric** settings launcher, Home **Properties** launcher, Parameters Manager **New User Parameter** and **Delete** (`PARAMETERS`), and Modify Table Style **Format** (`…` button) now raise `CanExecuteChanged` directly when their state changes instead of calling `CommandManager.InvalidateRequerySuggested()` or leaving commands unraised. `ParametersPaletteViewModel` also ignores **New** when no document is set.

- **FIXED.** Selection: `ALL` at `Select objects:` (for example `ERASE ALL`) now leaves out objects on frozen layers (as AutoCAD 2021 does) and on layers frozen in the active viewport; objects on layers turned off or hidden with `HIDEOBJECTS`/`ISOLATEOBJECTS` are still taken, objects on locked layers are found then left out with `"N was/were on a locked layer."`, and `(ssget "X")` is unchanged. `SELECTALL` (Ctrl+A) now also leaves out layers frozen in the active viewport.

- **FIXED.** Transparent commands and AutoLISP at a prompt: every transparent command and every AutoLISP form typed at a command prompt (such as `(ssget)` during `MOVE`) now saves and restores the outer command's gathered selection (including its selection undo steps), clearing the gathering at the first selection or entity prompt rather than leaking or emptying the outer command's set; `'ZOOM` `Object` invoked transparently now answers `** Requires a regen, cannot be transparent.` without zooming and resumes the outer command, as AutoCAD 2021 does.

- **FIXED.** MCP: `add_*` tools (`add_line`, `add_circle`, `add_polyline`, `add_arc`, `add_text`, `add_mtext`, `add_hatch`, `add_insert`, the five `add_*_dim` tools, `add_rectangle`, `add_polygon`, `add_ellipse`, `add_spline`, `add_point`, `add_donut`, `add_xline`, `add_ray`, `add_leader`, `add_attribute_definition`, and `hatchFromHandles` when attached to an app) now draw on the drawing's current layer (`CLAYER`, set by `set_current_layer` or `set_variable`) when `layer` is left out, instead of always landing on layer `"0"`. Explicit `layer` arguments (including explicit `"0"` while another layer is current) are preserved, and colour and linetype remain `BYLAYER` when left out as the tool descriptions promise.

- **CHANGED.** Core / Remote: `CadMake.Run(document, "hatchFromHandles", args)` (and the Remote `make` kind `hatchFromHandles`) with no `layer` now places the hatch on the drawing's current layer (`CLAYER`) for any caller, where it previously used `"0"`.

- **CHANGED.** The Intersection object snap no longer crosses every pair of the curves under the cursor, only those whose boxes meet; it gives the same point, kind and handle as before. One mouse move under a command that asks a point, on the 10-sheet view of a drawing of ten clipped external-reference sheets, took 132 to 172 ms and now takes 2.6 to 3.4 ms (the worst move fell from about 1 s to under 30 ms, and the memory it allocated from about 700 MB to 2 MB).

- **CHANGED.** MOVE, COPY, ROTATE and the other commands that drag a copy of the objects find those objects' outlines through the drawing's pick index (once the canvas has drawn them selected or under the cursor) instead of going over every item of the drawing: the drag of 5 lines in a drawing of 2 450 000 items (ten clipped XREFs of 240 000 items each) starts in 0.1 ms, where it took 55 ms. Where the index is not there yet it goes over the list as before, so that a drag never pays for making it. The drag of a clipped XREF no longer outlines what the clip leaves out entirely, as the canvas draws none of it: one XREF of 240 000 items clipped to a window of a thousandth of its area is dragged as 268 637 outlines instead of 1 144 923 (an outline is one line, polyline, arc or ring of a fill, one for each segment of a hatch, counted with arcs flattened to 0.01 mm; at another zoom the counts differ a little, by the texts drawn as letters or boxes), made in 110 to 175 ms and 127 MB instead of 205 to 260 ms and 236 MB. An item the clip cuts through is still dragged whole.

- **CHANGED.** A drag (MOVE, COPY, ROTATE, SCALE, MIRROR, INSERT and command previews) now draws only the part of the copy in view, in groups of about 256 outlines that lie near one another (fewer for drags under about 65 000 outlines; the rings of a letter stay in one group); nothing in view is dropped, and edges where lines of the same colour overlap across groups may look slightly stronger. Drawing in groups of about 256 cuts one clipped XREF of 268 637 outlines (1600 × 900, software renderer) with the whole clip in view from 32.6 s a move to 846 ms; culling what lies off screen cuts it further to 383 ms zoomed 5×, 171 ms zoomed 10× and 25.5 ms dragged off screen (against 24.6 ms idle), and cuts 15 000 off-screen polylines with 10 visible lines from 2.83 s to 8.9 ms.

## 2.4.0 (2026-12-03)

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

## 2.2.0 (2026-11-30)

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
  GeometryHelper 13.16.1.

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

## 2.1.0 (2026-11-28)

- **NEW.** SHAREDOWNLOAD and the From Share button (Manage tab, Applications) show Download from Share: paste a tool's link
  (`https://opencad2d.com/share/stairs`; the link box has the keyboard when the window opens and is filled from the clipboard
  when it is empty and the clipboard holds a Share link), press Find, and the window shows its cover picture, name,
  summary, type, live version and
  author, SHA-256, what is on this PC (the same file, a newer or an older one, or "Changed on this PC" where a file was edited since,
  by hashing the files against the `share.json` the install left in the tool's folder), the review, the commands it adds and the file
  with its licence. Nothing runs unless "Load it now, and at every start" is ticked: ticked, Download saves it in the folder its kind
  loads from (AutoLISP in `Lisps\<slug>`, a Python tool in `Pythons\<slug>`, C# source in `Plugins\<slug>`) and loads it through
  Load/Unload Applications' loaders; unticked it is saved in `Share\<slug>` beside them, which the app never loads from ("Saved; not
  loaded. Load it from the Applications window."); the … button picks another folder. Every file's SHA-256 is checked against Share's
  API in a hidden staging folder outside the folders the app walks, the new tool folder is built there and swapped for the old one (a
  mismatch, a locked file, a cancel, a zip entry with a path out of the folder, a stream, a Windows device name, a name in another
  case or a file that is not source leaves the old version as it was), and a file you changed is never overwritten without asking:
  Update and Download again ask first and keep a copy as `<name>.local-<date>`. Each request has a time limit and a size limit, a
  redirect is an error, files come only from opencad2d.com, a dropped connection and a full disk are told apart, and Close cancels.
  Share is asked only when Find or Download is pressed: no update check, no call in the background.
- **NEW.** The DRAWINGS list can show the open drawings only: a 20 by 20 button left of Open in its header (two stacked sheets)
  turns it. On, which is how the app starts, the button is pressed and the list holds
  just the drawings open in the app, each once under its folder (folders in the order their first drawing was opened, drawings
  in the order they were opened), a drawing never saved under "Not saved", every row with its close cross (the drawing in front is the selected row).
  The chips count these rows only; search, double click, the right-click menu and plugin items work as in the
  full list, and Refresh rereads the folders in the full view only. Opening or closing a drawing updates the list at once. Off, the list shows every DWG and DXF file of the folders as before. The
  choice is kept in the global settings (`GlobalSettings.DrawingsShowOpenOnly`, on by default) and set from code with
  `MainViewModel.DrawingsShowOpenOnly`.
- **CHANGED.** The New, Modify and Override dimension style dialog lays each tab out in group boxes as AutoCAD 2021 does, not as one
  column of rows: a 1 px bordered box per group with its title in the top line (Dimension lines, Extension lines, Arrowheads, Centre
  marks, Text appearance, Text placement, Linear dimensions, Angular dimensions, Alternate units, Tolerance format and the rest),
  the preview at the top right (300 wide) with the right column's boxes under it (Arc length symbol, Radius jog dimension, Text
  alignment, Scale for dimension features, Fine tuning, Angular dimensions, Placement), the left column's boxes beside it, and the
  Extension lines of the Lines tab across the width in two columns. The two Suppress pairs sit on one row each ("Suppress: [ ] Dim
  line 1 [ ] Dim line 2", "Suppress: [ ] Ext line 1 [ ] Ext line 2"), the variables of both beside the caption. The window is 860 by
  660 (it was 960 by 660), with the Description across its width; a tab that does not fit scrolls. The lists of the right column and
  the two long lists of the Fit tab sit under their labels at the width of their box. Tab goes through the left column, the right
  column and the wide boxes, then the buttons: the preview's Fit button, in every style dialog that has a preview, is no longer a tab stop (it still works with
  the mouse and a double click). Fields, bindings and variables are unchanged, but four labels changed: DIMZIN, DIMALTZ and DIMTZIN now read
  "Leading and trailing" (under boxes titled Zero suppression, Zero suppression and Tolerance zero suppression; the angular DIMAZIN
  keeps "Zero suppression"), and DIMLFAC reads "Scale factor" (under Measurement scale, it was "Measurement scale factor"). Group
  titles changed or were added: "Radius jog dimension" (was "Radius dimension jog"), and the new boxes Display (the Display alternate
  units box), Measurement scale, Zero suppression (linear and alternate) and Tolerance zero suppression. Group boxes have one shared style (`StyleGroupBox`).
- **FIXED.** Esc did nothing after a routine's dialog (`start_dialog`, such as a LISP edit-text command asking for the next
  object): the main window is switched off while a dialog is shown, which took the keyboard from the element that held it, and
  nothing took it back, so keys reached no part of the workspace until a click on the canvas gave it focus. The element that
  held the keyboard when the dialog opened holds it again when it closes, and where that cannot be (it was in a popup or another
  window, or nothing held it) the canvas takes it, so that typing reaches the command line.
- **FIXED.** An MTEXT of Korean (or Chinese, Japanese) words could be hovered, picked and crossed only over the left part of
  its lines. A run in a TrueType font whose file the core does not read (Gulim and Batang are `.ttc` collections) was given a pick
  box of 0.6 of its height a letter, where the canvas draws a Hangul syllable a full em wide, an em being 1 / 0.72 of the height
  (about 1.39, a box 2.3 times too narrow for a line of syllables): a point or a crossing window over the right of a line found
  nothing. The box now takes the width the layout set the run by. A TEXT or ATTRIB of such letters (Hangul, Han including the
  letters past the first plane, kana, full-width forms) in a TrueType font had the same guess and is measured the same way, by the
  file's advances brought to the canvas's (as an MTEXT run is) or by the canvas's measure where the file is not read; words of other
  letters keep the guess. The width reaches beyond picking: the box of a QTEXT, the grey ground of a field, the frame TEXTALIGN
  sets texts by, the width MIRROR turns a centred TEXT about with MIRRTEXT 0, the extents that ZOOM Extents fits and the list reports, and the
  `box` of the Remote and JSON export are those of the new width for such a TEXT, and for any MTEXT run in a face whose file is
  not read.
- **CHANGED.** A double click on a style in the Styles list of the Dimension Style Manager, the Text Style, Multileader Style, Table Style
  and Multiline Style dialogs makes that style current, as the dialog's Set Current button does (a click on a row only, not on the empty area
  under the rows or the scroll bar; one undo step and the same words in the dialog, except in the Multiline Style dialog, where Set Current
  only marks the style and OK applies it), where the Dimension Style Manager, the Multileader Style Manager and the Multiline Style
  dialog opened Modify and the Text and Table Style dialogs did nothing; Modify… stays the button for that. The foot of the two managers says so: "14 styles · double-click a
  style to make it current".
- **FIXED.** A light line along the top edge of the Modify Dimension Style window, and of the Modify Multileader Style, Modify Table
  Style, Sheet Set Manager and Transmittal Report windows: a window with no frame of the system that can be resized is given a thin
  frame by Windows 10 and 11 unless it says it has none. Each now carries a `WindowChrome` with no caption and no glass frame, as the Text
  Window and the palettes already did.
- **CHANGED.** The canvas draws a text under 5 pixels high as a solid bar of its colour the size of its box, never under a pixel each way, as
  AutoCAD 2021 draws the lines of a sheet zoomed out to its extents; before, a text under 3 pixels high was left out (so the small words of
  a sheet vanished when it was zoomed out) and one of 3 to 5 pixels was a speck of letters. Text of 5 pixels or more is drawn in its
  letters as before; a plot and a PDF are unchanged, and the pictures of `render_png`/`render_svg`, `render_masks` and the Remote screenshot follow the canvas (their guides now say a bar where they said "left out"). A zoom-extents redraw of 50 000 small
  texts takes about 27 ms (9 ms with them left out) at under 3 pixels high and 28 ms (was 150 ms) at 3 to 5 pixels. A text of several lines is a bar for each line, each as wide as its own line.
- **NEW.** Global settings `smallTextAsBars` and its row "Draw text too small to read (as AutoCAD; off hides it when zoomed out)" under Appearance, Display (`GlobalSettings.SmallTextAsBars`, `CanvasOptions.SmallTextAsBars`, on by default) and the
  variable `SMALLTEXTBARS` (OpenCAD2D's own, `ON`/`OFF`): off, the canvas goes back to leaving a text under 3 pixels high out and drawing
  one of 3 to 5 pixels in its letters.
- **NEW.** Remote `drawing.GetLayouts()`, `drawing.GetLinetypes()` and `drawing.GetBlocks()` (the requests `layoutDetails`,
  `linetypeDetails` and `blockSummaries`): the layouts in tab order with paper name, size, units (`millimetres`, `inches` or `pixels`),
  plot rotation, entity count, current/model flags and each paper-space viewport's frame, view centre, height, scale and frozen layers;
  the linetypes with description, pattern length and dashes; and the insertable blocks with their entity counts (layouts, anonymous
  blocks, external references and `xref|block` records left out), all without copying the drawing or every block's objects.
- **CHANGED.** MCP attached to an app: `list_layouts`, `list_linetypes` and `list_blocks` ask the app for those summaries alone instead of
  copying the whole drawing (`GetDatabase`) or every block's objects (`Blocks`); `list_blocks` leaves external references and
  xref-dependent blocks out in both modes, so file and app modes give the same rows.
- **NEW.** Python `opencad2d.synth.generate(..., layout=, masks=, classes=)` and `Sample.masks`: COCO annotations (`to_coco`) and class
  and instance masks (`render_masks(instances=True)`) for the A3 layout `synth.SHEET` (`"Plate A3"`, with its border, filled `TITLE`
  block and viewport) as well as model space. `generate` now checks `width` (a whole number above nought) and `classes` even where it
  writes no picture.
- **NEW.** Remote `drawing.GetMultileaderStyles()` and `drawing.GetTableStyles()` (the request `annotationStyles`): the settings of each
  multileader style (text style and height, arrowhead and size, landing length and gap, scale, annotative, current) and table style (text
  style, title, header and data heights, margins, current), sorted by name, without a copy of the drawing. A multileader or a table read
  with `GetObject` now carries the name of its style.
- **CHANGED.** MCP attached to an app: `list_multileader_styles`, `list_table_styles` and the scale of `measure_leader(style=)` ask the app
  for the styles alone, and a multileader or table is read with its style name from the app's own answer, so none of them copies the whole
  drawing (a viewport still does). The rows are the same in a file and in an app; `list_multileader_styles` gives `annotative` too.
- **FIXED.** MCP `add_hatch(handles=)` from objects: an ellipse or elliptic arc at a height (z 5) was refused by the library ("not in the plane of
  the HATCH") where lines, arcs, polylines and circles at that height were flattened: all are flattened now, and a line whose ends differ in
  height is refused (it was flattened silently). A piece shorter than the tolerance (a line of no length, an arc of 359.9997 degrees of a
  small radius) no longer closes on itself and refuses the whole hatch: it is left out, and a hatch of nothing else is refused; an outline
  with an elliptic arc is refused for no area as one of lines and arcs is.
- **FIXED.** MCP attached to an app: a multileader or table was read from a copy of the whole drawing for every handle (`find_at` of 20 handles,
  `select` previous); they now come with their style name from the app itself (see the `annotationStyles` entry), and every way of
  reading them gives the same name.
- **FIXED.** Python `run_many(timeout=)`: a worker that ended before it was ready (a replacement after a timeout too) raised `RuntimeError` and
  lost the outcomes collected, a worker ended while idle gave the next item a `BrokenPipeError`, and a worker that hung while it started hung
  the run. A run with a timeout never raises once its workers are started: a worker lost outside an item is replaced (it has `START_TIMEOUT`,
  120 s, to say it is ready), and after 3 the items not yet sent get a `WorkerStartError` each. `timeout=math.inf` raised `OverflowError`; a
  timeout must be finite. Ctrl+C in a timed run stops the workers.
- **NEW.** MCP `add_hatch(handles=)` takes the objects of a boundary as AutoCAD does, not closed polylines and circles only: whole
  ellipses, and lines, arcs, open polylines and elliptic arcs that join end to end (within 0.001 mm, any order, any direction) into a
  closed loop, which are one outline together at the place of their first handle (four lines 100 by 60 hatch an area of 6000; two lines
  and two half circles of radius 10 an area of 2000 + 100 pi). Pieces that do not close are refused, naming the handles and the point
  where the chain stops. A part of an ellipse is kept as the exact spline of it (the library has no elliptic arc edge).
- **FIXED.** MCP `offset` in an app left the Erase option OFFSET remembers at the value the call typed, so the user's next OFFSET
  offered it: the setting the user had is put back (read from the `Current settings: Erase source=...` line OFFSET writes).
- **NEW.** Python `run_many(..., timeout=)`: the seconds one item may take. An item over it is an `Outcome` whose `error` starts
  `TimeoutError`, its worker process is stopped and replaced, and the others go on, in the order of the items; the time counts from
  the item's start in a worker that has loaded .NET. A run with a timeout uses worker processes even for `workers=1`.
- **FIXED.** MCP `get_entity` of a MULTILEADER or a table attached to an app gave a null `style`: the app's copy of the object has no
  style table to find the name in; the entity is read from a copy of the drawing's database (only for these two kinds). `describe_kinds`
  named `linetype` as an argument of `add_mleader`, `add_table` and `add_attribute_definition`, and `color` and `linetype` of
  `add_viewport`, which those tools do not have; a new test holds every argument the table names to the tools that write the kind.
- **NEW.** MCP tools that make and change multileader styles and table styles: `add_multileader_style`, `set_multileader_style`,
  `set_current_multileader_style`, `add_table_style`, `set_table_style` and `set_current_table_style` (6 more tools, 137 in all), in a
  drawing file and attached to an app, one undo step each and refused by `--read-only`. A style is a copy of another (`from`) with the
  settings given: for a multileader style `text_style`, `text_height`, `arrow`, `arrow_size`, `landing_gap`, `landing_length`, `landing`
  and a `scale` or `annotative`; for a table style `text_style`, `title_height`, `header_height`, `data_height`, `horizontal_margin`,
  `vertical_margin` and `description`; every length in millimetres as drawn, so a note on a sheet plotted at 1:10 is `scale=10` with
  `text_height=2.5` (words 25 high in model space). A refusal part way (a text style the drawing lacks, a height of 0, `scale` with
  `annotative`) leaves no style behind. They are four new edits of `CadMake` (`add_mleader_style`, `set_mleader_style`,
  `add_table_style`, `set_table_style`), which the Remote `make` request carries, built on `CadMLeaderStyleEditor` and
  `CadTableStyleEditor`. The acceptance of the server now draws its note and a parts table in styles made for the 1:10 sheet (the
  table's words 2.5 on paper, 25 in model space, where the default table's 4.5 would print 0.45 mm).
- **FIXED.** MCP `add_mleader(style=)` in a drawing with no multileader style Standard (a new one) left the style it used current, and with it
  MLEADERSCALE (a later note without a style came out 10 times too big at a style of scale 10): the scale is kept whenever a style is
  given, and the style and then the scale are put back, a drawing with no style being given its Standard first, as MLEADER does
  (`current_style` of `Standard` makes it). `add_multileader_style` and `add_table_style` refused nothing for a `from` the drawing lacks and
  started from the default; they refuse it (`Standard` excepted). `set_multileader_style(annotative=false)` without a `scale` did
  nothing; it makes the style a fixed one again at the scale it holds. `measure_leader` of a style of scale 0 measures at 1, as
  `add_mleader` draws.
- **FIXED.** MCP `add_mleader` with a `style` failed in a drawing that had no multileader style named Standard yet (a new drawing): the call
  tried to put back the style that was current, which the drawing did not have, and a file took the note back; it puts back only a style
  the drawing has. `measure_leader` with a `style` the drawing has failed in such a
  drawing ("no multileader style Standard in ACAD_MLEADERSTYLE for the MULTILEADER to take"; `CadMeasure.Leader` now gives its scratch drawing
  a Standard), and measured at the scale left in MLEADERSCALE and not the style's, which `add_mleader` draws in (a style of scale 10
  measured 3.25 high where the note is drawn ten times that); with a `style` and no `scale` it is measured at the style's scale.
- **FIXED.** Python and Remote: an INSERT of a block whose attribute definitions use a text style of the drawing, not Standard, failed at the
  commit with "The text style SYN is not in the file's text style table". The attributes an INSERT carries are texts of their own, in the
  style (and linetype) of their definitions, and the step that gives the commit's small drawing the styles an object names (`needs` in
  `opencad2d.cad`, `CadRemoteDocument.Provide`) did not look at them. `add_insert(..., attributes=)` of a block of NOTE attributes
  worked only in the same commit as the Remote `AddRecords` of the block; a file failed at once. The MCP server was not affected: its
  inserts are made in the drawing itself. `opencad2d.synth` gives its title block's attributes its own style SYN again.
- **NEW.** Parallel workers with the same answers, and seeded synthetic drawings (PW7.8, PW7.9). `opencad2d.parallel.run_many(function, items,
  workers, seed)` runs `function(item, item_seed)` in spawned worker processes, each loading .NET once, with the seed of an item a hash of
  the run's seed and its place in the list, so the values are the same for one worker or eight and for any order of finishing; the
  `Outcome`s come back in the order of the items, an item that raises (or returns what cannot be pickled) is reported with its traceback and
  the others finish. `opencad2d.synth.generate(seed, crowding, image)` makes a steel plate detail on an A3 layout (holes, a corner notch, a
  weld as an offset, dimension chains, notes, a title block, a viewport at 1:5 or 1:10, layers of a small standard `synth.STANDARD`) with its
  ground truth: `to_json()`, the score and rules of `check`, the overlaps and, with a picture, the COCO annotations; the same seed gives the
  same JSON and picture byte for byte, `crowding` 0 to 1 adds notes across the holes and lines for a placement agent to clear (none at 0,
  for example 11 to 55 over the seeds 0 to 39 at 1). A drawing takes 41 ms without a picture and 76 ms with one on .NET 8 (21 and 58 ms on .NET
  Framework 4.8); 240 drawings with pictures and labels take 16.1 s alone and 6.7 s on 4 workers. A run uses at most 61 processes (Windows'
  limit) and Ctrl+C cancels the items not yet started.
  Guide: Parallel workers with the same answers, Synthetic drawings for training data.
- **FIXED.** MCP server and the sheets of the Python package, from the third independent review. (1) Attached, a plan was not one undo step
  when a step grouped itself: the app does not nest UNDO groups, so the UNDO End a tool such as `add_table`, `add_mleader`, `define_block`,
  `create_layout`, `add_viewport`, `fillet` or `offset` typed closed the plan's group, and one undo took back only the steps after it
  (a plan of `add_line`, `add_table`, `add_line` left 2 of 3 after one undo); a tool types no group of its own inside a plan now. (2) A
  dry run, or a plan taken back, still wrote the files of a step in the middle of it (`export_svg`, `plot_pdf`) and `export_to_file` and
  `dump_drawing` were not known as writers at all; every tool that writes a file says so (an attribute, not a list of names), such a step is
  allowed only at the end of a plan, where it is written after the edits are kept and not in a dry run, and is refused anywhere else, in a
  dry run too. A plan whose file step at the end failed said "it had changed nothing" while its edits were kept; it says they were kept as
  one undo step. (3) `add_hatch` of the handle of a polyline that faces down (normal -Z) hatched the mirror place, from the polyline's own
  coordinates; it takes the world points and turns its arcs the right way, and refuses an outline in a plane that is not the plane of
  the drawing, a handle given twice, a handle of another layout, and two corners whose arcs go there and back. (4) A `--read-only` server
  ran `snapshot`, `release_snapshot`, `audit` (without `fix`), `dump_drawing` and, on a file, `zoom_*` alone but refused them in a plan; a
  plan decides call by call as a call alone does. `snapshot` and `reset` always failed inside a plan on a file and are refused by name.
  (5) A `null` for an argument that has a default was answered "An error occurred invoking"; it leaves the argument out, in a call and in a
  plan. (6) The app was asked for no second look at a running command where a tool typed: the first line of a script that starts a
  command is refused by the app itself when one has started since the tool looked (the Remote request `strict`), and the plan's two UNDO
  lines are typed so. (7) A lineweight of `-0.5` set 0.00 mm (only the codes -1, -2 and -3 are negative weights now), the refusal of a whole
  number named the weights in hundredths where the description says millimetres, `add_layer` refused the `-3` its description names, a viewport
  scale below 0.000000000000001 was written as 1:0 (also `Layout.add_viewport` in Python), a path that names the open drawing's file another
  way (a hard link, a short name) was not seen as its own, and a `plot_pdf` that was refused still made its folder. (8) `run_command` in a
  plan on a file may not start `U`, `UNDO`, `REDO`, `QSAVE`, `SAVE`, `SAVEAS`, `OPEN`, `NEW`, `CLOSE` or `QUIT`, which defeat the plan's
  undo step. (9) `CadLayouts.Add` and `AddViewport` inside a group of the caller kept what they had made when they failed; they take it
  back, and the caller's own edits stay. (10) Python: `add_insert(attributes={})` for a block with no attribute to fill is a `ValueError`,
  as its docstring says; a preset attribute keeps its default as the insert command does; `entities(DxfClass, layout=Layout)` passes the
  layout as the plain name; the `Layout` class says why its equality is that of `str`.

- **FIXED.** MCP server, from the end-to-end acceptance (a plate drafted and plotted with the tools alone). (1) A server attached
  with `--read-only` was not refused `open_drawing` and `new_drawing`, which replace the drawing the user has on screen; they are
  refused now (on a drawing file they still work: a read-only server starts that way). (2) A call with a missing, unknown or wrongly
  typed argument was answered "An error occurred invoking 'add_line'."; it is checked against the tool's schema first, as a step of a
  plan is, and refused with the argument and what the tool takes. (3) `overlaps` left out the attributes of a block reference and the
  text of its block, which `check_standard` counted; INSERT is one of the kinds whose words it looks at by default (the core's
  `CadSpatial.Overlaps` is unchanged: pass `INSERT` to ask for them there). (4) An `offset` without `erase_source` erased its source
  where an earlier `offset` had set OFFSET's Erase option to Yes; the option is typed every time. (5) `describe_kinds` named no tool
  for ELLIPSE, SPLINE, POINT, MULTILEADER, ACAD_TABLE, ATTDEF and VIEWPORT and left out XLINE, RAY, LEADER and the records the `add_*`
  tools make (STYLE, DIMSTYLE, LAYER); every `add_*` tool is named now, and a test keeps it so. (6) The descriptions and the server
  instructions said that nothing reaches a file until `save` and that `save` is the only tool that writes a file (`save_as`,
  `plot_pdf`, `export_svg`, `export_to_file` and `dump_drawing` write files), that `set_current_layout` sets the layout the tools work
  in (the `add_*` and reading tools take their own `layout`, model space where left out), and listed only the first tools; they say
  which space each tool acts in, name every group of tools, and give millimetres, degrees and lineweights.
- **CHANGED.** MCP `plot_pdf` plots model space where `layout` is left out, as every other tool does (it plotted the layout shown); it
  plots through `CadPlot.WritePdf`, and `create_layout` and `add_viewport` make the layout and the viewport through `CadLayouts` and not by
  typing `-LAYOUT` and `MVIEW`. A lineweight of `add_layer`, `set_layer` and `set_properties` is given in millimetres as AutoCAD shows
  it (`0.5`), the hundredths of a millimetre of before (`50`) still read; `add_layer` takes `plot`. `run_plan` may end with
  `plot_pdf`, `export_svg` and `save_as`, which are written once the plan's edits are kept (and not in a dry run or a plan that
  stopped); `save_as` is allowed nowhere else in a plan.
- **NEW.** MCP: `fits` and `free_space` take the frame object `{x, y, width, height, rotation}` a `measure_*` tool gives (so
  `"$m.frames[0]"` works in a plan); `add_hatch` takes arcs (`bulges`), a circle (`circle_center`, `circle_radius`) and the closed
  polylines and circles of the drawing by `handles`; `add_text` takes `justify`; `rename_layout` and `delete_layout` (the core's
  `CadMake` edits of the same names; not Model, the layout shown is not deleted); `add_viewport` takes `layer`; `query_entities` and
  `get_entity` give the viewports of a layout in an app, as they do on a file.
- **FIXED.** The graph export (`CadDrawingGraph.Build`, `to_graph`, the `export` request) slows with the square of the number of
  entities no more: the edge and grid-cell tables hashed their numbers by xor-ing the two halves, so that the edges (i, i+1) of a
  chain fell into some 17 buckets and the cells into some 2 000. A chain of lines each touching the next now builds in time that
  grows with its length: 10 000 lines 175 ms before and 55 ms now, 40 000 1.5 s and 0.36 s, 160 000 22.8 s and 1.7 s; the edges are
  the same.
- **FIXED.** A request sent to the app by hand that is malformed is refused in words that name the member, not answered with "could
  not do the request": `export` with a `maxEdges` of minus 4 294 967 295 was taken for 1 (a cap below 1 is refused now), and
  `maxEdges`, `tolerance`, `what` and `layout` of the wrong kind; a `frame`, `candidate`, `arrow` or `landing` holding a word was
  measured from nought; `scale`, `margin`, `minWidth`, `minHeight`, `kinds`, `words`, `over`, `handles` and `fragment` of the wrong kind,
  a negative `tolerance` of `overlaps`, `fits`, `freeSpace` or `check`, and the `records` of a `commit` with no `tables` or an
  `LTYPE` that is no list of names.
- **FIXED.** `CadMeasure.Leader` refused a landing only where it was exactly on the arrow; a landing 1E-12 mm away drew no leader line
  and was measured. It is refused within a tolerance now (the new overload takes it; the old one uses the library's, 1E-3 mm).
- **FIXED.** The labels of a wipeout: its fill blanks what is under it and is class 0, as in the picture, and only its frame (where
  `WIPEOUTFRAME` shows it) is class 4, hatches. The documentation said a wipeout's pattern and fill were class 4; no behaviour changed.
- **FIXED.** `coco_dataset.py` numbered its objects from 1 000 times the number of the picture, so a drawing of more than 1 000
  objects gave ids that clashed across images; the ids are one running count now.
- **FIXED.** Python's `Drawing.save_as` wrote DXF text to any name (`plan.txt`, `plan.pdf`); a name that does not end in `.dxf` or
  `.dwg` is a `ValueError` now, with nothing committed or written.
- **FIXED.** MCP server, from an independent review. (1) A block name that starts like AutoLISP (`(princ...)`, `!x`, `'x`) was typed at the
  `-INSERT` prompt and ran as LISP without `--allow-scripts`; `insert_block_with_attributes` and `define_block` now insert through an
  edit of the core (`CadMake` `insert_block`), so no name is typed, and a word of a command may not start with `(`, `!` or `'` nor a note
  hold a control character; names are refused over 255 characters. (2) Attached, `add_mleader`, `add_table`, `define_block`,
  `insert_block_with_attributes`, `create_layout`, `add_viewport`, `undo` and `redo` typed into the command the user had running (a `U`
  took the user's last LINE segment back); they are refused while a command runs, `UNDO Begin` and `End` are typed only if UNDO waits
  for them, and `undo` and `redo` say whether a step was taken. (3) An insert no longer depends on the block's scaling, on ATTREQ or
  on ATTDIA, which opened the Edit Attributes dialog in the user's window; an attribute value may hold spaces in the app. (4) Attached,
  `set_layer` no longer turns a true-colour layer into an index colour. (5) `export_to_file` writes a `.json` file only, refuses a file
  that is there unless `overwrite` is true, and makes the folder (it refused one that was not there). (8) `save_as`, `plot_pdf`,
  `export_svg` and `export_to_file` never write the drawing's own file, `overwrite` or not (`save_as` did with it). Also: `render_png`
  and `export_svg` with a box given by its far corner first drew the whole drawing; `save_as` of a DWG as version 12 is refused up front;
  `fillet`, `chamfer` and `offset` leave FILLETRAD, CHAMFERA, CHAMFERB and OFFSETDIST as they were; `add_mleader` and `add_table` put
  their style and scale back when they fail; the rows of `CadDrawingDiff` tie-break on the index path; the Remote server forgets the
  snapshots of a drawing when it is closed.
- **NEW.** Two drawings compared from Python (PW7.6). `drawing.compare(other)` takes a `Drawing` of any backend (a file, the app, a running
  app, read as a copy of its database as the renders read it) or the path of a DXF or DWG file, and gives a `Diff`: the objects `other` has
  and the drawing has not (`added`), those only the drawing has (`removed`), and those both have that differ (`changed`, each with the
  names of what differs and, where the box kept its size and moved, `moved_by`, listed also as `moved`), with the boxes as NumPy arrays
  (`added_boxes`, `removed_boxes`, `before_boxes`, `after_boxes`, `moved_by`). A drawing put back by `reset` compares the same as the copy
  saved before the episode. Two drawings of 10 000 objects are compared in about 0.4 s. It runs the core's `CadDrawingDiff.Compare` in
  the Python process, so the app needs no new request.
- **NEW.** Sheets from code (PW7.7). `drawing.layouts` is now a table like `layers` (iterable of `Layout`, `len`, `[index]`/`[name]`, `in`,
  `add(name, paper="ISO_A3", units="mm")`, `current`); a `Layout` is its name as a `str`, so `drawing.layouts[1]` still goes where a layout
  name does. A layout reads and sets its page setup (`paper`, `landscape`, `plot_area`, `scale` as `"1:50"` or `0.02`, `plot_style`),
  `add_viewport(frame, scale, center, frozen_layers)` puts a viewport on it at a scale, and `plot_pdf(path, paper=, scale=, fit=)` plots it
  through the plot pipeline, the text of an SHX font also written so that a reader's search and a program that reads the PDF back find the
  words. `add_insert` takes `layout=` and `attributes=` (the words of a title block by tag, the rest at the defaults of the block's
  definitions). On a file, in the app and from outside it (the new request `sheets`; the PDF of an app's drawing is plotted in the Python
  process from a copy). `examples/library/sheet_from_code.py` makes a plate, an A3 layout in millimetres with a filled title block and two
  viewports at 1:10 and 1:5, and a PDF whose words read back are the title block's. In C#: `CadLayouts` (`List`, `Add`, `SetPageSetup`,
  `AddViewport`, `ParseScale`, `ScaleText`, `Paper`) in the core, `CadPlot.WritePdf` in the rendering library (the plot the MCP `plot_pdf`
  does, now callable by name), and `CadRemoteDocument.GetLayoutSetups`, `AddLayout`, `SetPageSetup`, `AddViewport`.
- **NEW.** The MCP server reads and queries a drawing in depth, and an agent can try a layout and roll it back (MCP phase 2, group A:
  25 tools). `get_entity` gives one entity in full (its values by kind, its drawn
  box and the rows of the Properties palette), `count_entities` and `aggregate` count and add up lengths and areas by kind, layer,
  block or colour, `get_texts` and `get_dimensions` list the words and the dimensions with their places and measured values,
  `get_block` and `get_attributes` read a block's definition and a reference's attributes, `list_layouts` gives each layout's sheet
  size and its viewports with their scale and view centre, `list_linetypes`, `list_multileader_styles` and `list_table_styles` the
  styles, `measure_distance`, `measure_area`, `measure_length`, `list_properties` (LIST) and `id_point` (ID) the inquiry commands,
  `select` (window, crossing, fence, polygon, crossing polygon, all, previous) and `select_similar` the handles by where and how
  they are drawn, `get_variables` and `set_variable` the system variables (38 documented, set only for the ones the drawing keeps),
  `server_status` and `describe_kinds` how the server stands and what it reads and writes. `snapshot`, `reset` and
  `release_snapshot` keep the drawing, put it back (a writer: refused with `--read-only`; the handles come back too) and let it go,
  in a file and in the app. Three new requests of [Remote](docs/presenter/remote.md#the-palette-the-entities-in-an-area-and-list) make
  the app answer for itself: `properties` (`CadRemoteDocument.GetProperties`), `selectGeometry` (`GetHandlesIn`: window, crossing,
  fence, polygons and a point, whole and not held to the app's window, as the new `CadSpatial.Select`) and `list`
  (`ListObjects`: LIST run in a command session of its own, as the new `CadInquiry.List`). The guide is
  [MCP](docs/presenter/mcp.md).
- **NEW.** The MCP server's `run_plan(steps, dry_run, stop_on_error)` runs a list of tool calls in one call and gives each step's answer
  (`{id, tool, ok, result or error}` and totals), which cuts an agent's round trips: the place, render, score, refine loop of a plate takes 4
  calls as plans where it took 19 as single calls, over a file and over an app, with the same result. A step may name any tool the server
  serves, so tools added later work in a plan unchanged; its arguments are checked against the tool's schema first and a plan with any
  wrong step runs nothing and says all of them. A string argument that is exactly `$id.path` (`"$tag1.handle"`, `"$free.boxes[0]"`)
  is replaced by that value of an earlier step's answer. All the writing steps are one undo step (one group of edits on a file; attached,
  the app's own UNDO BEgin and End typed on its command line, with a snapshot taken first), so one undo takes them all back; the first
  step that fails stops the plan and the drawing is put back as it was (`stop_on_error` false keeps what worked), and `dry_run` runs the plan
  and puts it all back to show what it would give, handles included. `run_plan`, `open_drawing`, `new_drawing`, `undo`, `save`
  and `save_as` are not allowed inside a plan; `run_command` only with `--allow-scripts`, never on an app, and its text is typed as written with no reference read in it; an app that is busy with a command is never typed into (the plan is refused); `--read-only` refuses a plan with a writer before
  anything runs.
- **NEW.** MCP phase 2, the tools to draw (groups B, C and D of PW7.10): `OpenCAD2D.Mcp.exe` serves 46 more tools, in a drawing file and
  attached to the app, so that an agent can take a drawing from nothing to a sheet with no command typed. Create: `add_rectangle`
  (with a fillet or a chamfer), `add_polygon`, `add_ellipse`, `add_spline`, `add_point`, `add_donut`, `add_xline`, `add_ray`,
  `add_leader`, `add_mleader` (with a `scale`), `add_table` (with its cells), `add_text_style`, `add_dimension_style`,
  `load_linetype`, `add_attribute_definition`, `define_block` (keeping, converting or deleting the objects),
  `insert_block_with_attributes` and `set_attribute`. Modify: `copy`, `mirror`, `offset`, `array_rectangular`, `array_polar`,
  `explode`, `join`, `break_at`, `trim`, `extend`, `fillet`, `chamfer`, `stretch`, `lengthen`, `set_draw_order`, `edit_text`,
  `edit_dimension`, `match_properties` and `redo`; `set_properties` also sets `linetype_scale`, `lineweight` and `transparency`.
  Layers and layouts: `set_current_layer`, `set_layer`, `rename_layer`, `delete_layer` (with `move_to`), `create_layout` (a sheet in
  millimetres), `set_current_layout`, `add_viewport` (at 1:n, with its centre and layers frozen in it), `set_viewport_scale` and
  `lock_viewport`. A modify tool types the command on the drawing's own command line with the numbers, handles and names it has
  checked, and answers with the handles it made, took away and changed; every writing tool is one undo step and is refused under
  `--read-only`. For the app the Remote channel has two new requests, `make` (an edit of the core in one call, `CadMake`) and
  `feedSelection` (answers the object prompt of a command by handle), and a line of Esc sent by `command` ends the command running.
  One scripted session draws a plate 1 000 by 600 mm (an offset, a notch with a fillet and its mirror, six holes in a polar array, a
  hatch, a block with attributes inserted twice, dimensions, a multileader, a table), then an A3 sheet with a title block and two
  viewports at 1:10 and 1:5, a picture and a DWG, in 47 calls in both modes. See
  [Letting an AI agent drive OpenCAD2D](docs/presenter/mcp.md).
- **NEW.** The MCP server gives an AI agent the place, render, score, refine loop that Python already had (PW7.5), on a file and on an
  app attached with `--attach`. `measure_text`, `measure_mtext`, `measure_dimension` and `measure_leader` give the box and the word
  frames a thing would take before it is added, nothing added and no undo step made (for a text the box equals what `bounds` gives once it
  is added, to 0.001 mm); `free_space` lists the empty rectangles of a frame, the largest first, paged; `fits` tests one box or one
  turned frame; `check_standard` scores the drawing against a company standard given as a JSON object or the path of a file, with the
  score of each rule and the violations a page at a time; `export_json` and `export_graph` give a summary of the drawing's document or
  graph and a page of its entities, edges or nodes; `export_to_file` writes the whole of either to a path and is the one new tool
  `--read-only` refuses. A frame's rotation is in degrees, as every angle of the server is. A scripted session in the tests adds two
  tags across a line (3 overlaps, score 0.778), measures them, finds the free places, moves each into the largest, and ends with 0
  overlaps, score 1.000 and a PNG, over a file and over an app. The server has 43 tools; the guide shows the loop as a session.
- **FIXED.** The description of `render_png` said an attached server draws the saved file; it draws the app's drawing as it is, changes
  not saved included, as the guide says.
- **NEW.** A fast snapshot and reset of a drawing in memory, for a program that runs thousands of episodes of edits from the same start
  (PW7.3). `drawing.snapshot()` keeps the drawing as it stands (a few milliseconds the first time) and `drawing.reset(snapshot)` puts it
  back to the byte: the JSON export, the objects and their handles (the next object made gets the handle it got the first time, as the
  handle seed comes back), the layers, styles, linetypes, blocks and layouts, and the header variables such as the current layer and
  styles. The display, the cached spatial index and the pictures of dimensions are drawn again only where the episode touched them: a
  drawing of 10 000 objects after 100 random edits resets in about 0.2 ms and draws again in 1 to 3 ms (the first reset to a snapshot
  takes 4 to 6 ms; opening the file and drawing it takes 20 to 40 ms), and 1 000 episodes of 100 edits each, ended by a reset, leave the
  managed memory where the first hundred put it (measured: 101.7 MB after 100 episodes and 101.7 MB after 1 000; the test allows 8 MB of growth). It works on the undo list the document already keeps: a snapshot is a point of
  it and a reset one jump back to the point, the steps since forgotten (not made one more step, so memory does not grow, and what the
  user did before the snapshot stays undoable while the list holds the point of the snapshot), with the drawing of the next reset read ahead on a worker thread while the episode runs.
  Where the list no longer holds the point (the drawing was undone below it and edited again) the reset reads the drawing back from
  the snapshot's own bytes: as exact, every display list drawn again, the undo list started afresh, so that what the user did before the snapshot can then no longer be undone (a snapshot A, edits, a snapshot B, a reset to A and a reset to B reach it). Refused while a command runs in the
  drawing and while the Block Editor is open. On a file, in the app and from outside it (the requests `snapshot`, `reset` and
  `releaseSnapshot`; `snapshot.release()` lets the app forget one). In C#: `CadDocument.TakeSnapshot`, `CadDocument.Reset`,
  `CadSnapshot`, and `CadRemoteDocument.TakeSnapshot`, `Reset`, `Release` with `CadRemoteSnapshot`.
- **CHANGED.** The layouts of a new drawing are in millimetres on a real sheet. The library's own new drawing has Layout1 with the paper
  in inches and a sheet of 0 by 0, which the export (`toMillimetres` 25.4), the standards checker (text heights on paper 25.4 times
  too large) and the renders read as inches. The app's NEW (the presenter's metric template, `CadTemplate.CreateMetric`), Python's `new_file()`
  and the MCP server's new drawing now give Layout1 as AutoCAD's acadiso.dwt has it: ISO A3 on its side, 420 by 297 mm, in
  millimetres, plot area the layout, through the new `CadTemplate.UseMillimetreSheet`; a text 4 high on it is 4 on paper and its
  `toMillimetres` is 1. The imperial template and every drawing read from a file keep their layouts as they are, and a space with
  no sheet (model space, a layout of a drawing made in code) is still fitted to the page in a PDF.
- **CHANGED.** The `box` of an entity in the JSON export (`to_json`, `to_dict`, `flatten`, the nodes of `to_graph`, and
  `CadDrawingJson`, `CadDrawingGraph`) is the box the entity is drawn in, the one `entity.bounds` and `CadSpatial.Bounds` give: a
  word by its letters, a dimension by its picture, a polyline by its width, to 1e-6. A piece of a block reference, which the display
  list holds no box of apart from its reference's, and an entity its space draws nothing of (on a frozen layer) keep the library's
  extents. The schema stays version 1 (the shape is unchanged; the description of `box` says what it is).
- **NEW.** `to_graph(max_edges=None)` caps the edges of the graph, so a dense drawing does not take as many edges as it has crossings
  (600 lines across 600 others: 360 000 touches in 0.7 s, or the first 50 edges in 1 ms). The graph keeps the first `max_edges`
  edges of the whole one in its order (kind, source, target), stops once it has found more, and says so: `truncated` and
  `edgesFound` (the edges found when it stopped) are in every graph, `False` and the number of edges where it was not cut. The same
  on a file, in the app and from outside. In C#: `CadDrawingGraph.Build(document, layout, tolerance, maxEdges)` and
  `Build(flat, tolerance, maxEdges)` with `Truncated` and `EdgesFound`, the request member `maxEdges` of `export`, and
  `CadRemoteDocument.ExportGraph(layout, tolerance, maxEdges)`.
- **FIXED.** What Python measures of words on a drawing of a file no longer depends on whether a picture was drawn first in the
  process. `measure_text`, `measure_mtext`, `measure_dimension`, `measure_leader`, `free_space`, `fits`, `bounds`, `entity.bounds`,
  `overlaps` and `check` read a drawing that had not been set up as the app sets one up on opening it (the
  fonts of the default settings, the canvas's measure of TrueType letters), and the first `render_*` call of the process set that
  measure for every drawing in it: an MTEXT 50 wide of 4 high words in an SHX style of a `new_file()` drawing was 45.6 wide before the
  first picture and 31.2 after, where the app gives 45.8. The calls now set the drawing up first (what `CadRender.Prepare` does), so the
  box is 45.8 before and after, and the same as the app's; the Remote test server sets its drawings up the same way.
- **NEW.** A guide and two examples for batch and AI pipelines (PW6.4). The section "Batch and AI pipelines" of the Python guide shows
  how reading, normalising, feeding a network, rendering, evaluating and placing fit together in one small loop that runs as it is
  written, with the timings of each step for a drawing of 2 000 objects on .NET 8 and on .NET Framework 4.8, and a paragraph on driving
  OpenCAD2D from an LLM through the MCP server. `batch_export.py` prepares a folder of DXF and DWG files for a model: for each, the
  JSON (`flatten` and `to_json`), the graph edges and nodes and the polyline vertices as NumPy arrays (`opencad2d.arrays`), a PNG,
  and a line of `manifest.jsonl` with the counts, the unit the drawing was drawn in (read from its header with `GeometryHelper.Dxf`),
  the seconds of each step and the error of a file that failed, the next file going on. `layout_loop.py` is the generate, render,
  evaluate, refine loop of an AI that places annotation: twelve tags and two dimensions on a sheet are scored by a `reward` built from
  `check` and `overlaps` and moved to the nearest free place found with `measure_*`, `free_space` and `fits`, seeded, until the score
  stops rising (0.321 to 1.000 in one round for the seed 1), with `before.png` and `after.png`. Each is run by a test on drawings built
  in code. The examples are now eighteen.
- **CHANGED.** The Python render calls work on a drawing that is in the app: `render_png`, `render_svg`, `render_pdf`, `render_image`,
  `render_transform`, `render_masks` and `to_coco` of a drawing from `connect()` or of `active_drawing()` in a tool no longer raise
  `RuntimeError("... works on a drawing of a file ...")`. The call asks the app for its whole drawing (the request `database`, the
  changes not saved included), reads it into a `CadDocument` of the Python process and draws it with the code a file is drawn by, so the
  PNG of a drawing in the app is, byte for byte, the PNG of the same drawing saved and opened as a file; a line added and not yet
  committed is in it, a call naming no layout draws the tab the app shows, and the app's file is never written. A copy is taken at each
  call: for a drawing of 10 000 objects a PNG takes 0.16 s against 0.08 s for a file, `render_image` 0.07 s against 0.02 s. `to_coco` takes one
  copy for its labels and its picture.
- **NEW.** Labelled renders for training vision models on drawings (PW7.4). `drawing.render_transform(...)` is the 3 by 3 matrix, a
  numpy array, from the drawing to the pixels of the picture `render_png` and `render_image` make: the view the renderer draws by,
  taken from the same code path, so a point of a line maps to a pixel the line coloured (a drawing 400 by 300 at 1 600 by 1 200 pixels:
  `[[3.6, 0, 80], [0, -3.6, 1140], [0, 0, 1]]`). `drawing.render_masks(classes=..., instances=False, ...)` gives a `RenderMasks`: the
  class of every pixel (`words` 1, `dimensions` 2, `lines` 3, `hatches` 4, `blocks` 5, 0 the ground; a `uint8` array of the picture's
  shape) and with `instances=True` the object that draws it (an `int32` array, `handles` naming the objects), drawn by the canvas's own
  renderer in flat ids with no antialiasing and in the order the drawing draws, so what is on top in the picture is on top in the
  masks. `drawing.to_coco(image_path, classes=..., segmentation=False, ...)` writes the picture and gives its objects as a COCO
  detection `dict` (images, annotations with `bbox` in pixels from the objects' bounds through the matrix and widened to hold every
  pixel of the object, `area`, `iscrowd` 0 and optionally the turned frames of the words, and the five fixed categories). A 10 000
  object drawing at 1 600 by 1 200 pixels: the masks in 0.08 s and the COCO file with its PNG in 0.2 s on .NET 8 and on .NET
  Framework. In C#: `CadRender.Transform`, `CadRender.DrawLabels`, `CadRenderLabels` and `CadLabelClass` in `OpenCAD2D.Rendering`.
  On a drawing of a file and, since the render calls reach the app, of the app. The example `coco_dataset.py` writes
  pictures, class masks and one COCO file of three drawings built in code.
- **CHANGED.** The renderer of the canvas has an internal id mode (`CanvasOptions.IdOf`) the labelled renders use; it is off by
  default and no picture of the app, the PNG, the SVG or the PDF changes by a byte.
- **NEW.** A drawing standards checker, for the reward of a program that lays a drawing out (PW7.2). A company writes its standard once
  as a JSON file (`docs/schemas/opencad2d-standard-v1.schema.json`, `opencad2d.standard` version 1, with an example beside it) and
  `drawing.check(standard)` scores any drawing against it: a score from 0 to 1 for each of 14 rules (`layer-name`, `layer-properties`,
  `layer-zero`, `by-layer-color`, `by-layer-linetype`, `by-layer-lineweight`, `text-style`, `text-font`, `dim-style`, `dim-font`,
  `text-height`, `gap-word-line`, `gap-word-word`, `dim-chain`), a total with the weights of the file, and every violation with its rule,
  objects, box, the number found and the number allowed, in a fixed order. A rule scores `1 - offenders / subjects`; a rule the file
  does not mention is not run. Words are measured on paper: in a layout as drawn, in model space through each viewport that shows
  them at its scale (annotative objects at the annotation scale the viewport draws them at), or at the `model_scale` given (`0.01`
  or `"1:100"`); gaps are exact distances between a word's frame and a line, an arc, a hatch or another word, found through the
  spatial index; a chain is dimensions of one direction that meet end to end, whose dimension lines should lie on one line. 10 000
  objects are checked against every rule in about 0.4 s on .NET Framework 4.8. Python gives a `CheckResult` (`scores`, `total`,
  `rules`, `violations`, NumPy `boxes`) on a file, in the app and from outside it. In C#: `CadStandard`, `CadStandards.Check`,
  `CadStandardResult`, and `CadRemoteDocument.CheckStandard` (the request `check`).
- **NEW.** Python measures before it places, for a program that lays a drawing out: `drawing.measure_text`, `measure_mtext`,
  `measure_dimension` and `measure_leader` give the box a thing would take and the frame of each of its words (a `Measurement`:
  `box` and `frames`, each a `Frame` of a first corner, a width, a height and an angle), without adding it, by the code that draws
  and measures the thing once it is added, so the box equals `entity.bounds` of the thing added to 1e-6 (SHX and TrueType words,
  turned and justified, the lines of an MTEXT, a dimension's picture in its style, a multileader with its landing).
  `drawing.free_space(box, kinds, margin, min_width, min_height)` gives the empty places of a frame, the maximal empty rectangles
  (a box lies in one exactly when it fits), the largest first, and `drawing.fits(candidate, kinds, margin)` says whether a box, a
  turned frame or a measurement is free of what is drawn, tested on the real lines, arcs, fills and word frames and not their boxes.
  On a file, in the app and from outside. 100 000 objects: `fits` 0.2 ms a call, a TEXT measured in 0.6 ms and a dimension in
  2.3 ms, the empty places of a 300 by 300 frame in 0.4 s and those at least 20 by 20 of the whole drawing in 1 s.
- **NEW.** `CadMeasure` in the core: `Of(document, entity)` and `Leader(document, style, arrow, landing, words, scale)` give a
  `CadMeasurement` (a `DisplayBox` and the `CadFrame` of each word) of a thing not in the drawing, without touching the drawing;
  `CadSpatial.FreeSpace(document, space, frame, options, tolerance)` gives the maximal empty rectangles as a `CadFreeSpace`
  and `CadSpatial.Fits(document, space, candidate, options, tolerance)` whether a `CadFrame` is free, with the kinds, margin
  and least size of a `CadFreeSpaceOptions`. The client library of a running app has `Measure`, `MeasureLeader`, `GetFreeSpace` and
  `Fits` (`CadRemoteMeasurement`, `CadRemoteFreeSpace`), which are the new requests `measure`, `measureLeader`, `freeSpace` and
  `fits` of the channel.
- **NEW.** `OpenCAD2D.Mcp.exe`, an MCP server over stdio, installed beside `OpenCAD2D.exe`: an AI agent (Claude Desktop, Claude
  Code, Cursor) opens a DXF or DWG file (`--file`, or `open_drawing`, in the server's own process, no app and no window) or
  attaches to the running app through its Remote channel (`--attach`), and reads (`info`, `list_layers`, `list_text_styles`,
  `list_dimension_styles`, `list_blocks`, `query_entities`, `bounds`, `overlaps`), draws (`add_line`, `add_polyline`, `add_circle`,
  `add_arc`, `add_text`, `add_mtext`, the five `add_*_dim`, `add_hatch`, `add_insert`), changes (`move`, `rotate`, `scale`,
  `erase`, `set_properties`, `undo`), looks at the result (`render_png`, an image drawn as the app's canvas draws it) and saves.
  Each writing call is one undo step. `--read-only` refuses every tool that writes, and `run_command`, which types free
  command or AutoLISP text, is refused unless the server was started with `--allow-scripts`; only `save` writes a file. It is a
  project of its own, `src/OpenCAD2D.Mcp` on .NET 8, with the official C# SDK `ModelContextProtocol.Core` 2.4.0 (Apache-2.0),
  which stays out of `OpenCAD2D.Core`, its NuGet package and the Python wheel. `add_layer` makes a layer with a look. Attached,
  `render_png` draws the app's drawing as it is now, unsaved changes included, and never writes its file. See
  [Letting an AI agent drive OpenCAD2D](docs/presenter/mcp.md).
- **NEW.** `CadRemoteDocument.GetDatabase()` gives a copy of the whole drawing of a running app as it is now, unsaved changes included
  (header, tables, blocks, layouts with their viewports, every object), read from the DXF text the app writes of its database: the new
  request `database` of the channel. The app's file is not written. 10 000 entities, 1 070 KB of text: about 20 ms.
- **NEW.** Real drawings read for AI pipelines (PW6.3). `drawing.flatten()` walks every block reference of a drawing, nested ones and
  arrays of them (MINSERT) included, to the objects it draws, in world coordinates and millimetres, each with its handle, the path of
  block names it came out of, the 4 by 4 matrix that placed it, and the layer, colour and linetype it is drawn with (what is on layer 0
  or ByBlock takes the reference's, as BURST gives it); the shapes are the ones EXPLODE gives, so a circle under a scale unlike along
  its axes is an ellipse, and the drawing is not changed. `drawing.to_json()` (and `to_dict()`) is the whole drawing as one document
  of schema `opencad2d.drawing`, version 1, with a JSON Schema in `docs/schemas`, validated by a test: entities in handle order,
  tables by name, numbers to a nanometre, the same text on every run and on both runtimes. `drawing.to_graph(tolerance=0.001)` is
  the drawing as a graph for a GNN or a transformer, a node for each object and edges that `touches` (ends within the tolerance, or
  crossing), `contains`, `dimensions` (DIMASSOC, else the points of the dimension) and `annotates` (a leader's arrow), found with a
  grid over the boxes (10 000 objects in 0.25 s on .NET 8, 0.4 s on .NET Framework), with `edge_index` and `edge_kind` numpy arrays. Units are normalised to millimetres
  from INSUNITS (paper space from the plot paper units); a drawing of no unit is left as it is and says so; a block drawn in another
  unit, a clipped or external reference and a reference that could not be walked are listed in the document's `report`. The same on a
  file, in the app and from outside it. In C#: `CadFlatten`, `CadUnitScale`, `CadDrawingJson` and `CadDrawingGraph` of the core,
  and `CadRemoteDocument.ExportJson` and `ExportGraph` (the request `export`).
- **FIXED.** On a drawing file with no app, a layer switched off or frozen by Python (`drawing.layers["Steel"].is_on = False`, then
  `commit()`) left the drawing's display list as it was, so what the display list feeds (`entity.bounds`, `drawing.bounds()`,
  `drawing.overlaps()`, picks) still counted the layer's objects: the commit wrote the layer but told the document nothing for a
  layer that already existed. It now tells it, and the spaces are drawn again: the objects of a layer switched off or frozen have no
  bounds and no overlaps, and are back when it is switched on or thawed. In the app and from outside the app this already worked.
- **NEW.** Python asks where things are drawn, for a program that lays out a drawing and scores it: `entity.bounds` is the box an
  object takes (`Box(min_x, min_y, max_x, max_y)`, `None` where nothing is drawn), `drawing.bounds(layout=None)` the boxes of a
  whole space as a `BoundsTable` (`handles` and `boxes`, a NumPy array of n by 4), and `drawing.overlaps(kinds, over, layout, of,
  tolerance)` the pairs whose words overlap what is near them as an `OverlapTable` (`words`, `others` and the `boxes` of the
  places they meet). The boxes are the display list's, so an SHX or TrueType word is its letters and not its insertion point, a
  dimension its lines, arrows and words, a block however deep and scaled its contents, an MTEXT its columns and a wide polyline
  its width; a TrueType TEXT, whose display width is a guess of 0.6 of the height a letter, is measured by its font. A word is
  its turned frame (an MTEXT run by run, so the gap between two columns is no word); it overlaps a line, arc, polyline, hatch
  edge or filled area that runs through it and another word it shares an area with, and not what only touches it within the
  tolerance or a part of its own object. On a file, in the app and from outside. 100 000 objects: the overlaps in 0.3 to 0.6 s,
  the pairs of one object in a few milliseconds.
- **NEW.** `CadSpatial` in the core: `Bounds(document, space)`, `Bounds(document, handles)` and `Overlaps(document, space, options,
  tolerance)` give `CadBoundsTable` and `CadOverlapTable` (handles and four numbers a row, as arrays), over an STR-packed R-tree
  made once for each display list. The client library of a running app has `GetBounds`, `GetBoundsOf` and `GetOverlaps`
  (`CadRemoteBounds`, `CadRemoteOverlaps`), which are the new requests `bounds` and `overlaps` of the channel.
- **NEW.** `CadRender`, `CadRenderOptions` and `CadRenderImage` in `OpenCAD2D.Rendering` (namespace `OpenCAD2D`): a drawing of a
  file drawn with no window as the app's canvas draws it. `CadRender.Draw` gives the pixels (red, green and blue, rows from the
  top), `WritePng` a PNG of colour type 2, `WriteSvg` the same picture in vectors (at the screen's level of detail: an item
  under half a pixel is a dot, a text under 3 pixels is left out) and `WritePdf` the plot of EXPORTPDF, one page, full detail.
  A layout or model space, a part of it (`Box`), a size in pixels or a `Dpi` (an A3 sheet at 96 is 1 587 by 1 123 pixels), and
  a black or white ground. `CadRender.Prepare` gives a drawing the fonts and measure the app gives it on opening. The pixels
  are the canvas's: ten drawings of every kind of entity differ by 0 bytes from the app's.
- **NEW.** `--screenshot out.png plan.dxf --canvas canvas.png` also writes the drawing canvas's own picture, the pixels under
  the UCS icon, grips and crosshair, as a PNG, and says where the canvas lies in the window; with it an image is read before
  the picture is drawn, so the image is in it and not its frame alone.
- **CHANGED.** The canvas renderer and the PDF and raster writers moved from `OpenCAD2D.Wpf.dll` into a new
  `OpenCAD2D.Rendering.dll` (netstandard2.0, no WPF), so they can draw without a window. Their namespace stays
  `OpenCAD2D.Wpf` and `OpenCAD2D.Wpf.dll` forwards the five public types (`CanvasOptions`, `SkiaCanvasRenderer`,
  `CadPdfWriter`, `CadPdfBookmark`, `CadRasterWriter`), so no plugin, built or given as source, breaks.
- **NEW.** `drawing.render_png(path)`, `render_svg(path)`, `render_pdf(path)` and `render_image()` of `opencad2d.cad` draw a drawing of a
  file (`open_file`, `new_file`) with no app and no window, as the app's canvas draws it, on .NET 8 and on .NET Framework 4.8: a part
  of the space (`box`), a size in pixels (`width`, `height`) or pixels to the inch of a layout's sheet (`dpi`), a `"black"` or
  `"white"` ground, a layout; `render_image` gives a numpy array of shape `(height, width, 3)`, `uint8`. A drawing of the app
  (`active_drawing()`, `connect()`) is drawn too, since the render calls reach the app. The renderer, SkiaSharp and its native
  library load at the first render call and not at `import opencad2d`; they add 5.85 MB zipped to the wheel (16.4 MB).
  `opencad2d.arrays.to_numpy` also copies a .NET `Byte` array, as `uint8`. The stubs carry `CadRender`, `CadRenderOptions` and
  `CadRenderImage` and leave out the `OpenCAD2D.Wpf` namespace of `OpenCAD2D.Rendering`. The example `render_views.py` writes two
  PNGs, an SVG and a PDF of a drawing; the guide has "Rendering without a window".
- **FIXED.** `CadRender.WritePdf` of a space that was never given a sheet (a drawing made in code, `new_file()`) plotted at 1 inch to
  the unit and ran off the page: it is fitted to ISO A3, as AutoCAD fits a page setup it has not been given (a 400 by 300 drawing is
  at 0.9567 millimetres to the unit, not 25.4); a space with a page setup keeps its scale.
- **FIXED.** `CadRender` sized the picture of a layout whose paper units are inches as if they were millimetres: a sheet of 16.54 by
  11.69 inches at 96 dpi was 63 by 44 pixels and is 1 587 by 1 123, the size of the same sheet in millimetres.
- **FIXED.** `drawing.add(entity)` of a text, an MTEXT or a line that names a text style or a linetype the drawing has failed at
  `commit()` (`The text style NOTE is not in the file's text style table.`, `The linetype DASHED is not in the file's linetype
  table`), on a file, in the app and from outside: the commit appended the copy to a small drawing that had none of the
  drawing's records. The small drawing is now given a record of each name the object brings and the drawing has (or the commit
  adds), and the drawing keeps its own record of the name when the copy goes in: a text in NOTE (romans.shx, 0.8 wide) is in NOTE
  after the commit, the style unchanged and the table still of two styles. The client library of a running app (`CadRemoteDocument.Insert`)
  did the same and does it no more. An object that names a style or linetype nobody has is a `ValueError` naming the call that adds
  it, the same on every backend. (A dimension in a dimension style the drawing has did not fail on this code.)
- **NEW.** Python makes styles, linetypes, dimensions, hatches and blocks with the Drawing API, queued with the objects that use them and
  applied as one undo step on a file, in the app and from outside: `text_styles.add(name, font, x_scale, height)`,
  `dimension_styles.add(name, text_style, scale, text_height, arrow_size, **variables)` (it starts from ISO-25's variables; `Dimdec=1`
  or any other variable by its library name sets one more), `linetypes.load(name, file)` (the built-in set, in the units of the
  drawing, or a `.lin` file), `blocks.add(name, entities, base_point)`, `current_text_style`, `current_dim_style`,
  `add_text` and `add_mtext` with `text_style`, `add_linear_dim`, `add_aligned_dim`, `add_radial_dim`, `add_diameter_dim`,
  `add_angular_dim` (the `*D` picture is drawn as DIM draws it), `add_hatch(boundary, pattern, scale, angle)` and `add_insert`. A commit of
  the records, the block and the objects that use them is one `U`. A guide section ("Styles, linetypes, dimensions, hatches and
  blocks") with code that is run as a test, and how to write below the calls inside the undo step (`CadDocument.ApplyEdit`).
- **CHANGED.** `drawing.text_styles`, `dimension_styles` and `blocks` are tables with `add` (`blocks.add`, `text_styles.add`...), not
  lists: they iterate, take `len`, `in` and `[index]` or `[name]` (ignoring case) as before, but are no longer a `list` (`.sort()`, `+`).
- **NEW.** The client library of a running app writes table records in a commit: `CadRemoteDocument.AddRecords(database)` queues the
  text styles, linetypes, blocks and dimension styles of a drawing of yours, written before the layers and the objects, and
  `Linetypes` and `CurrentDimensionStyle` read the linetypes and read and set the current dimension style. The core has
  `CadTableRecords.Add`, which brings named records of one `DxfDatabase` into another without the defaults a new one is made
  with, and `CadDimStyleEditor.Write` is public: it writes a dimension style's variables by their names.

- **NEW.** The Edit Reference panel of AutoCAD 2021's REFEDIT tab: while a reference is open for editing the ribbon shows it at
  the right end of whichever tab is shown (Home, Insert, any), four large buttons under a green title, Save Changes and Discard
  Changes (REFCLOSE Save, REFCLOSE Discard), a line, Add to Working Set and Remove from Working Set (REFSET Add, REFSET Remove),
  with four new icons from the A13 kit. The strip of the tab measures in the width left of it (Home at 1 920 takes steps it did
  not before) and the panel goes at REFCLOSE. `MainViewModel.IsRefEditOpen` (new, read only) says whether the drawing shown has
  an edit open; it is raised as an edit opens or closes and as another drawing is shown.
- **CHANGED.** Every dialog that draws its own footer ends in one order, AutoCAD 2021's: the primary answer first, then the other
  answers of a question, Cancel or Close, Apply, Help. 54 footers were reordered (OK before Cancel in most; Save, Don't
  save, Cancel in the save question; Yes before No in the package question; Apply, OK, Cancel kept in the Attribute Editor and
  the Block Attribute Manager as AutoCAD has them; OK, Cancel, Apply in Global settings and in the View Manager). Every footer
  text button is 75 wide at least with a padding of 14 and 5 (the 94 of 318 that had another padding, and the 7 of the UCS
  dialogs and the plugin settings with a fixed width of 75, are changed), and the 13 footer Close buttons that were the accent
  or plain are the orange-red Close style the managers have.
- **CHANGED.** One colour for a problem, `GhProblem` (#FF8A7A, 6.2 to 1 on the dialog panel and 5.5 to 1 on the footer): the
  red of `GhError` (#F85149, 4.2 and 3.7 to 1) and the orange #F26B3A and #FF8A7A written by hand or kept as a local brush in
  seven dialogs are gone, 81 uses in 56 files, and `GhError` and `GhErrorColor` are removed from `Dark.xaml`. The two Plot
  Styles messages that report a failure were yellow and are the problem colour. Open folder of the Plot Styles dialog is Open
  Folder.
- **FIXED.** Ten dialogs that draw their own header could not be dragged by it (Save question, Column Settings, Compare Dimension
  Styles, Background Mask, Text Size, New Layer State, Paragraph, Edit Scale, Style Name, the UCS notice). The Plot Style Table
  Editor's Table View header started 8 pixels left of its cells, did not scroll with them, and a style with no colour shifted its
  row 19 left; its Form View used a mono box with no gap between rows. The lists of the Plot Styles dialogs and the Select
  Template list were black or unframed where the other dialogs' are on the box ground.
- **NEW.** The ribbon is laid out at 120 and 144 dots per inch in the tests: Home takes the same steps at the same strip
  widths, no label of any tab, slide-out, collapsed panel's drop-down or the Insert gallery is cut, and the pin and Esc work.
  Home's panels are no wider than their design (Block 161 against 160; sum 1 695).
- **NEW.** Ctrl cycles the options of a multi-functional grip, as AutoCAD 2021 does with GRIPMULTIFUNCTIONAL's bit 1 set
  (1 or 3; the hover menu is bit 2, so 2 has the menu alone and 0 neither). With a grip clicked and the edit waiting for its
  first point, each tap of Ctrl (down and up with no other key or mouse button between, the cycle made at the key up) goes on to the next item of the grip's menu and round again: a polyline's vertex Stretch,
  Add Vertex, Remove Vertex, Stretch (`** ADD VERTEX **`, `** REMOVE VERTEX **` with `Pick to remove vertex:`); the middle of
  a straight segment Stretch, Add Vertex, Convert to Arc (`Specify midpoint of arc segment:`), of an arc segment Convert to
  Line (`Pick to convert to line segment:`); a line's end Stretch and Lengthen. The grip stays hot, the drawing is untouched
  until a point is given, and a grey item (Remove Vertex on a polyline of two vertices) is skipped: a vertex of a rectangle
  100 by 50, Ctrl once, then a point at (120, 25), makes a fifth vertex there; Ctrl twice and any point takes the vertex out.
  Ctrl held for a click still turns Copy on, and Ctrl+Z or any other shortcut does not cycle. The sequence follows AutoCAD's help; what AutoCAD's window does at each tap has not been checked there.
- **FIXED.** MTEXT line spacing set by a paragraph (`\pxsm`, `\pxsa`, `\pxse`) is laid out as AutoCAD 2021 lays it (accoreconsole, 1 000+ cases of
  lines and heights within 1E-4). A multiple is the factor times 5/4 of the line's box, so a tall run in the middle of three lines at
  2x moved the next line 6.67 too little (57.30 against 50.63 apart); "at least" puts the first baseline at (4 x factor - 1) / 3
  of the height (23.33 at 2, 36.67 at 3, not 13.33 and 33.33) and the leading at a quarter of the line's box; the MTEXT's own
  line spacing factor and style no longer scale a paragraph that sets its own; the last line of a multiple under 0.8 and of
  exactly at a factor under 1 ends at its cell.
- **FIXED.** The mask and the frame of an MTEXT reach the defined height where it is taller than the lines (a mask 5 beyond a box
  60 high was 33 high), and an MTEXT in columns has a mask box for each column, as high as the column is set or its lines are
  and hung by its own height, as AutoCAD draws it.
- **FIXED.** An MTEXT in dynamic columns of their own heights puts the lines the columns do not hold in one column more with no
  height, as AutoCAD does (they all went in the last column), counts as many columns as the lines fill, and hangs each column by
  its own lines at the middle and the bottom (the columns shorter than the tallest were 5 and 10 too high). That column has a
  height grip at the height of its lines, and dragging it sets its height.
- **NEW.** A dimension on a layout clicked through a viewport onto the model is tied to the model, as AutoCAD 2021's
  trans-spatial association: a DIMLINEAR or DIMALIGNED (DIMCONTINUE after one too) whose points were snapped
  through a viewport at DIMASSOC 2 writes a DIMASSOC of group 70 = 1 that names the viewport before each object, and shows the
  size of the model (its DIMLFAC the negative of the viewport's scale over one: -2 at 1:2). It follows an edit of the model
  at once (a line moved 10 up takes the first origin from (95, 57.5) to (95, 62.5) and the dimension line from 40 to 45), and
  the new command DIMREGEN takes such dimensions to where the viewport shows their objects after a zoom or pan, their lines at
  the distance they kept on the paper and their size to the scale of the viewport now. The viewport erased unties the
  dimension. A DXF of one opens in AutoCAD 2021 with AUDIT 0 errors, the dimension still associative, and a model line moved,
  the viewport zoomed and DIMREGEN gave the same points. A dimension of a point of the paper and one through a viewport is
  tied to nothing, as AutoCAD leaves it.
- **NEW.** An object snap typed at a point prompt on a layout (END, MID, INT ...) takes the model objects a viewport shows
  under the typed point, the aperture in the viewport's scale and the point however far from the typed one, as it takes the
  objects of the paper: END and 95.4,57.1 give (95, 57.5), the end of a model line from (0, 0) shown at 1:2 in a frame about
  (120, 70). It was the paper's own objects alone; a click with the override chosen already did.
- **NEW.** Object snap tracking acquires through a viewport: the cursor rested on a model endpoint, midpoint ... a viewport
  shows acquires it at the place the viewport shows it, and the tracking lines run on the paper from it. Extension and Parallel
  are not acquired through a viewport.
- **NEW.** The previews of the Modify Table Style dialog are drawn to scale and linked to the settings (A14, the table half). The
  table preview shows five columns of 25 mm, a title, a header and three rows of data, each as tall as its text with the margins
  (a text height of 4.5 and margins of 1.5 make a row 9 high, the table 125 by 47), and the cell style preview one row of the cell
  style picked in three columns, the words at their text height times the scale instead of 6 to 16 pixels as before (4.5 is 11
  pixels in the table preview and 32 in the cell style one); the rows of a table that runs up are drawn with the title at the
  bottom and the lines of each group of rows where they belong. The setting being edited or hovered lights what it sets in the
  accent and fades the rest: the words (Alignment with a dot in each cell at its point, Format, the margins, the text style,
  height and colour), the fill (a dashed ghost and the chip Suppressed where there is none), the lines the Borders tab's buttons
  give, the lineweight and colour of the lines of the button pressed last, every row for the table direction, with a chip that
  names it. The margins and the text height are measured in place (`Horizontal margin = 1.5`, `Text height = 4.5`), the small
  ones with a magnifier. Hovering a border button lights the lines it would give, dashed for No Border; pointing at a row of the
  table lights it with a tooltip (`Header · cell style`) and a click picks that cell style; pointing at the words, a line or the
  fill in the cell style preview lights them and the settings that set them (an accent bar on the row) and a click goes to the first
  of the tab shown, else the first in tab order, switching the tab and focusing the box. The dialog is 940 by 660 (was 840 by 640)
  and can be resized. New public members: `TableStylePreviewViewModel`, `TableStyleModifyViewModel.Preview` and `ActiveSetting`,
  `TableStylePreview.Model` and the attached `TableStyleFieldLinks.Key` and `RowKeys`. The Table Style, Insert Table, Sheet List
  Table and Purge dialogs draw the table to scale too.
- **NEW.** The previews of the dimension and multileader style dialogs are readable and linked to the fields (A14, the presenter
  half). They are drawn at the real size of their frame and the real scale of the display, sharp at 150 %, every line at least 1.5
  pixels wide, with a black or a white ground, a wheel zoom about the pointer and Fit. The field being edited or hovered lights its
  part of a sample made for its tab (a baseline pair for Lines, a radius, centre mark, arc length, jogged radius and leader for
  Symbols and arrows, a narrow dimension for Fit, 28.375 and an angle for the units tabs) in the accent with the rest faded, a
  callout of the distance it sets (DIMEXE = 1.25), a magnifier for a small one, a chip for a field that has no part
  (Every part · DIMSCALE = 1) or formats the words (DIMDEC = 0.00 · 28,38), and a dashed ghost with Suppressed for a part the
  style leaves out. Pointing at a part of the preview lights its fields (an accent bar on the row, a dot on the tabs that hold
  others) with a tooltip, and a click goes to the first one. The New, Modify and Override Dimension Style dialogs and the Modify
  Multileader Style dialog are 960 by 660 (were 800 by 640) and can be resized. New public members: StylePreviewViewModel,
  StylePreviewGround, StylePreviewView, StylePreviewPanel, CadStylePreview.PartAt, PreviewModel on the four style view
  models, and ActiveField, PreviewKey, IsActive, IsLit and HasLitField on the dialogs, fields and tabs; Preview stays
  an image.
- **CHANGED.** A multileader style that does not include the landing is previewed without it, as AutoCAD draws it: the leader line
  runs on to the words. The DIMLDRBLK field of the dimension style dialogs lights the line of the leader as well as
  its arrowhead.
- **NEW.** The samples of the style previews, with their parts told apart (A14, the core half; the previews themselves follow):
  `CadDimStyleEditor.Sample` draws the sample of one tab of the dimension style dialogs (`CadDimSampleKind`: the Overview of the
  Manager, Lines with a baseline pair, Symbols and arrows with a radius, centre mark, arc length, jogged radius and leader, Text,
  Fit with a narrow dimension and one whose words were moved by hand, and the units tabs with 28.375 and an angle of 37.5), made by
  the builders the DIM commands use, each part of each dimension an entity of its own with its own handle (extension line 1 or 2,
  dimension line 1 or 2, arrowhead 1 or 2, the words, their frame and fill, the centre mark, the arc symbol, the jog, a leader's
  arrowhead). The dimension line of a dimension is both halves where one line spans its middle. The Overview sample draws what
  `Samples` draws, item for item, so that nothing drawn changes; the samples copy the linetypes of DIMLTYPE, DIMLTEX1 and DIMLTEX2
  into the drawing, which `Samples` leaves out, so that a dashed dimension line shows. `CadDimStyleEditor.PartsOf` and `KeysOf` say
  which parts each of the 68 fields of the four dimension style dialogs sets (and the reverse, in the dialog's order), and `Measures`
  measures what a field sets on the sample as a callout: with DIMSCALE 1 DIMEXE is 1.25 along the first extension line past the
  dimension line, DIMEXO 0.625, DIMASZ 2.5, DIMGAP 0.625 (Text tab), DIMDLI 3.75 (Lines tab), at DIMSCALE 25 each 25 times as long,
  its label still `DIMEXE = 1.25`; a part the style leaves out (DIMSE1, DIMSD2, no centre mark) comes as a ghost measure of where it
  would be. `CadMLeaderStyleEditor.PreviewSample`, `PartsOf`, `KeysOf` and `Measures` do the same for the Modify Multileader Style
  dialog: the pieces of the multileader (words or block, landing, leader line, arrowhead) are entities of their own, with
  ArrowSize 2.5, LandingDistance 8 and LandingGap 2 as callouts. New public members: `CadStylePart`, `CadDimSampleKind`,
  `CadStyleSample`, `CadStyleSamplePart`, `CadStyleMeasure`, `CadDimStyleEditor.Sample`, `PartsOf`, `KeysOf`, `Measures`, and the
  same four on `CadMLeaderStyleEditor` (`PreviewSample` for `Sample`); `CadDimStyleEditor` and `CadMLeaderStyleEditor` are now
  `partial`.
- **CHANGED.** PDFs carry only the glyphs their text uses (P4), as AutoCAD's and every PDF writer's do. SkiaSharp embedded each
  TrueType font whole, so a plot of 100 lines and one text in Arial was 543 KB (10 375 bytes now), a plan with a line in
  Malgun Gothic 8 MB (47 KB), and one with Chinese text in Microsoft YaHei, MS Gothic or SimSun, which SkiaSharp embeds as
  the whole .ttc, 10 to 20 MB (15 to 17 KB). The font keeps the glyphs of the text and those a composite glyph is made of, under
  the tag of a subset in its name (`MYREES+ArialMT`); the glyphs keep their numbers, so the text is found and copied as before,
  Vietnamese, Korean and Chinese included, and the page draws as it did (the pixels are equal). A font whose OS/2 table
  forbids subsetting, one of CFF outlines, or one that cannot be read stays whole. The 18 pages of a publish share one subset.

- **BREAKING.** A `CadApplication` (and the app of a Python `with connect()`) used after `Dispose` raises
  `ObjectDisposedException` and opens no new pipe; it once reconnected without a word. A connection the app lost is still
  opened again. Make a new `CadApplication` to work on.
- **CHANGED.** The Python stubs say where `None` is allowed. A settable reference-type property takes `None` unless its comment
  documents `ArgumentNullException` (or `ArgumentException` with a summary that does not speak of null): 306 setters, from 140.
  A property whose summary says it can give null is `T | None` (359 more getters), so `CadApplication.ActiveDocument` is
  `CadRemoteDocument | None` and pyright asks a Remote script to check it. An optional parameter whose default is null takes
  `None` (152 more). The rule was measured on 223 properties set to null: none of the 91 that refused it is typed to take `None`.
- **NEW.** Global settings, Folder preference, shows the Pythons folder (with Open folder) and the Python Startup Suite, one tool
  to a line, where the app uses Python; the Remove tooltip and hint of Load/Unload Applications name the Pythons folder too.
- **NEW.** A script that imports `opencad2d` freezes with PyInstaller with no option given: the package brings a hook that names
  pythonnet and clr_loader and takes the .NET libraries into the frozen folder.
- **FIXED.** A failed edit inside a Python run took the run's whole undo group back without a word when the tool caught the
  error; the command line now says `<COMMAND>: an edit failed, and what this command changed so far was taken back: <why>`.
- **FIXED.** The title the app announces to other programs follows its window; it stayed the one at start, before the drawing
  given on the command line opened, until the window was next activated.
- **NEW.** -PLOT chooses a printer of Windows by name, as AutoCAD's command-line PLOT does: `?` at "Enter an output device
  name or [?]" lists the installed printers after the three OpenCAD2D plotters, a name (letters of either case, spaces
  allowed) chooses one, `Enter paper size or [?]` lists and takes the printer's own sheets by name, no file is asked
  ("Write the plot to a file" answered Yes is refused as the Plot dialog refuses it), and the plot is printed as the Plot
  dialog's OK prints it ("Plot sent to Office printer."). The prompts of the device and the paper size now take a space as
  part of the name in the window too. Not run on a paper printer.
- **NEW.** Python in the setup (S13): the setup carries python.org's own Python 3.12.10 (64-bit, with `venv`, `pip` and its
  PSF licence; the `python` package of nuget.org, pinned by version and SHA-512, fetched once into `artifacts\cache` by
  `tools\installer\fetch-python-runtime.ps1` and never held in the repository) in `python\runtime` beside the exe, so Python
  tools run on a computer with neither .NET nor Python. The app takes the Python of Global settings, else the machine's
  (PEP 514), else this one (Global settings names it as **Bundled with OpenCAD2D**); a tool's venv is made from it as from
  any Python. The setup grows from 83 886 219 to 94 125 007 bytes (83.9 to 89.8 MB; 41 MB installed, 1 322 files), and the
  uninstaller removes the folder with the `__pycache__` folders Python writes in it.
- **FIXED.** MLEDIT's CA at mitred corners (P8, M1): a cut of a closed multiline whose first pick lies off the stretch of an element (the
  inner element at a concave corner starts and ends 20 away from the vertex at scale 20, so a pick within 20 of the corner is not on it)
  was cut for that element from the pick through the sides to the second pick, as for the others; AutoCAD leaves the first side and the sides
  between whole and cuts the element at the second pick alone, from it on to the end of its side (up to it on the closing side of a
  closed multiline, from the first vertex up to it on the first side), and leaves the element whole where both picks lie off it on one
  side. The stretch of an element before the first vertex of a closed multiline stays where a cut runs on round past that vertex, and
  where the two ways round between the picks are equal the cut does not run past the first vertex. The staircase (0, 0)-(120, 0)-(120, 60)-(70, 60)-(70, 120)-(0, 120)
  cut from (70, 78) to (0, 60) now holds `{0}` for the second element on its third and fourth sides, `{80}` on the closing one. 700 cuts of six closed shapes
  of the earlier round: 57 differed from AutoCAD before and 0 now (of 2 368 such rows 89 and 0; 3 moves of a vertex afterwards still differ in the core's
  `MoveVertexAt`, which writes `{0, 0}` where the presenter writes `{}`); 600 new random cuts of open and closed shapes: 117 differed before and 87 now
  (the 87 are the last vertex of open multilines of 5 or more vertices and a closed shape that runs back over itself), none that matched before changed.
- **CHANGED.** The core library is GeometryHelper 13.13.0 (on nuget.org), which holds the core fixes and members
  2.0.0 shipped in Lib under 13.12.1; the NuGet packages of OpenCAD2D name it as their dependency.
- **FIXED.** BATTMAN counted model space where AutoCAD counts the current space: "Found in model space" said the INSERTs of
  the block in model space also on a layout's tab. The second count is now that of the current space, labelled as AutoCAD's
  own strings have it ("Found in model space" on the Model tab, "Found in current layout" on a layout's); a block with 2
  INSERTs in model space and 1 in Layout1 says 3 and 2 on Model, 3 and 1 on Layout1. New
  `CadAttributeManagerRequest.FoundInCurrentSpace`; `FoundInModelSpace` keeps counting model space.
- **FIXED.** Quick Select with "Append to current selection set" ticked and Apply to: Current selection looked among the
  selection alone, which it can only add what it holds already to. It now looks among every object of the space, and the
  dialog's types and values follow (back to the selection's when Append is unticked).
- **FIXED.** While a reference was edited in place the window's Save button, Ctrl+S and the Save As dialog wrote the drawing with
  the working set standing among its own objects; QSAVE and SAVEAS were refused already. They say `** Drawing save not allowed
  during reference editing **` now and write nothing.
- **FIXED.** REFEDIT's "Prompt to select nested objects" took the object whose box held the point, so a point in the middle of a
  circle or in the box of a slanting line took it though it lay far from the line. It takes the one whose own line is nearest the
  point within the pick aperture (a text, a hatch or a reference by its box), and a point that reaches nothing is the first corner
  of a window (opposite corner to the right: objects wholly inside) or a crossing (to the left: objects the box meets), asking
  `Specify opposite corner:`; `CadDocument.FindRefEditObjects` is new.
- **FIXED.** -HATCH's draW boundary flagged copies of a shape drawn over each other by their depth alone (1 and 1 for a square
  drawn twice); AutoCAD 2021 gives 17 and 17, and 0, 17 and 17 for three (16 16 and 1 0 16 16 for the same inside a bigger square).
  The flags follow AutoCAD's numbers for 1 to 6 copies, alone and inside other squares.
- **FIXED.** The documentation and XML documentation of the settings file, the tool palettes, the crash log, the plot style folder,
  the Template folder, the plugins folder, FILTER's filter.nfl and the Remote announcement file named `%AppData%\OpenCAD2D.Core\...`
  and `%LocalAppData%\OpenCAD2D.Core\...` where the app uses `%AppData%\OpenCAD2D` and `%LocalAppData%\OpenCAD2D` (11 files, 16 places).
- **FIXED.** A layout viewport whose view direction is not the world's Z (a viewport set up in AutoCAD to a south-east
  isometric, a front or a view from below, group 16) was drawn and plotted as a plan: its direction was read nowhere. Model
  space is now taken through such a viewport along its direction as AutoCAD's display coordinates take it (TRANS 0 to 2:
  the view's target, the arbitrary axis algorithm for the X and Y axes, the depth dropped, then the twist), as a parallel
  wire-frame projection, in the display, on paper and in the PDF, printer and raster plots: seen from (1, -1, 1), the box
  100 by 60 by 40 from the origin has its corner (100, 60, 40) at (113.137, 16.330) in the view. Lines, arcs, circles,
  polylines, ellipses, splines, points and faces keep their heights; text, hatches, dimensions and blocks stay where the
  plan of the world puts them. A viewport looking straight down is drawn as before, item for item. Such a viewport is
  still not entered (MSPACE says so on the command line) and nothing is snapped through it. New public members:
  `CadViewports.HasPlanView` and `CadViewports.ToView(DxfViewport, GeoPoint3)`.
- **NEW.** The MCP server prints, files and checks: `plot_pdf` (a layout or model space to a one-page PDF with the layout's own
  sheet and scale, or `paper`, `scale` or `fit` for that plot only; the words of an SHX style are searchable in it), `export_svg`,
  `save_as` (a copy of the drawing as a DXF or DWG of a version; the open drawing keeps its file and its unsaved changes),
  `purge` (the kinds nothing uses, through -PURGE with fixed input), `audit` (the errors counted by kind; `fix` fixes them as one undo
  step) and `zoom_extents`, `zoom_window` and `zoom_object` (the app's window attached; the view `render_png` and `export_svg` use
  on a file). A file that is there is refused unless `overwrite`. All but the check of `audit` and the zooms on a file are refused with
  `--read-only`.
- **NEW.** The MCP server helps debug the app you are working in (`OpenCAD2D.Mcp.exe --attach --read-only`): `app_screenshot`
  (the app's canvas as it last drew it, with its size and the part of the drawing it shows, so `render_png` draws the same part to compare
  the two), `command_history` (the last lines of the command line), `last_errors` (the app's crash log and the requests it could not
  answer, and the server's own failed calls), `dump_drawing` (the drawing as it is now, unsaved changes included, as a DXF in
  `%TEMP%\OpenCAD2D\mcp-debug`; the only writer allowed read-only), `compare_drawings` (added, removed and changed objects between two
  states, by handle) and `timings` (milliseconds of a regen, a render and an open). The guide has a section, "Debugging with MCP".
- **NEW.** Remote reads what the app is doing and what went wrong in it, with no window or dialog shown: `app.GetScreenshot(maxSide)`
  (the PNG of the drawing canvas as the window last drew it, its size and the part of the drawing it shows), `drawing.GetHistory(count)`
  (the last lines of the drawing's command line, whether a command runs and its prompt) and `app.GetErrors(count)` (the entries of
  `crash.log` and the requests the app could not answer). A host that is not the app's window implements the new
  `ICadRemoteDiagnostics` to answer the first and the last; `ICadRemoteHost` is not changed and the protocol stays at version 1.
- **NEW.** `CadDrawingDiff.Compare(before, after, tolerance)` compares two states of a drawing by handle through the walk and the JSON
  of the AI export: the objects added, removed and changed, with the names of the properties that differ, the box before and after
  and how far it moved (a line that moved 10 mm in x is `box` and `start` and `end` and `[10, 0]`). The MCP's `compare_drawings`
  uses it, and it is a class of the core so that Python's drawing comparison (PW7.6) can use it later.
- **NEW.** `CadCrashLogReader.Read(path, count)` reads the newest entries of the app's crash log (and of `crash.old.log` where the log
  holds fewer): when, where caught, the last command, whether fatal and the head of the exception.

## 2.0.0 (2026-11-26)

- **NEW.** eTransmit of a sheet set (A12): the eTransmit item of the Sheet List's set, subset and sheet menus opens
  Create Transmittal, the reduced dialog of AutoCAD's. Its Sheets tab ticks the sheets to send, its Files Table lists
  what they need (the .dst, the drawings, their external references, images, PDF underlays and data-link files, the
  sheet creation templates, the page setup overrides file, the plot style tables of the layouts, and font files found
  beside the drawings), and OK writes one zip, `<set folder>\Transmittals\<set name>.zip` unless changed, with a
  `transmittal.txt` report. The zip keeps the folders of the set; a file outside the set's folder goes in `Files`, and a
  path that would then be wrong is written again in the copy (the original is never touched). Unzipped elsewhere, the
  set opens and every sheet and external reference is found. New public members: `CadTransmittal`,
  `CadTransmittalFile`, `CadTransmittalFileKind`, `CadTransmittalResult`.
- **FIXED.** The fields of the attributes of a title block were lost when a layout was brought in with a template whose chosen layout
  is not the first (LAYOUT Template, New Sheet and Import of a sheet set, Save As template): the layout was copied without the FIELD
  behind each attribute, so the words stayed as they were and a `\AcVar` or `\AcSm` field never updated again. The copy keeps the
  fields (the cause was in the core library: its `WblockCloneObjects` dropped the field of a copied text, attribute or dimension, which
  Paste and Insert of a drawing suffered too); Lib brings the fix.
- **FIXED.** The fields and formulas in the cells of tables were never evaluated again on open, save or regen: they were looked for
  only through the drawing's list of fields, which the fields of a table's cells are not in (a cell given a field with Insert Field, or a
  table AutoCAD saved, which owns them by the text of its block). The tables of the spaces are looked through as well.

- **NEW.** OPENSHEETSET and NEWSHEETSET (A12): OPENSHEETSET shows the palette's Open dialog or, with FILEDIA 0 or no window, asks
  "Enter name of sheet set to open:" as AutoCAD 2021's -OPENSHEETSET does (also a command of its own), answering "File can not be
  opened." and "Sheet Set file is not valid." in AutoCAD's words; NEWSHEETSET asks the wizard's pages on the command line (an example
  set or existing drawings, the name, the description, the folder of the `.dst`, a folder hierarchy of the subsets), AutoCAD having no
  typed form of it. The set made or opened is opened in the Sheet Set Manager.
- **NEW.** The variables SSLOCATE and SSMAUTOOPEN (0 or 1, 1), SSMPOLLTIME (20 to 600, 60), SSMSHEETSTATUS (0 to 2, 2), SSMSTATE (1 while the
  palette is shown) and SSFOUND (the set found for the drawing), with the defaults, ranges and messages AutoCAD 2021 gave in its
  console, shared by the drawings and kept in the settings file. A drawing that is a sheet opens its set when it opens (SSLOCATE), found
  again where the set was moved with its sheets, and shows the palette (SSMAUTOOPEN).
- **NEW.** The lock file of a sheet set (A12): a set opened for editing writes `Name.DBL` beside it as AutoCAD does (58 bytes of text with
  `\r\r\n` line ends: the user and the machine) and deletes it when closed; a set whose file is read-only, or whose lock is another
  user's, opens read-only with the lock and the user's name in its tooltip, and refuses every change. A lock of this user on this
  machine is taken over.
- **NEW.** The sheet list table (A12, engine): `CadSheetListTable.Insert` puts a table of the set's sheets in set order in a layout, with the
  subsets as merged header rows where asked, the number and title cells as sheet set fields bound to their sheets with AutoCAD's
  hyperlink switch, and its settings kept in the table; `Update` lists the set again after a sheet was added or removed, in one undo step.
- **NEW.** Insert Sheet List Table and its table's right-click items (A12): the item of the Sheet List's menus opens a dialog in the
  design's two tabs, Table Data (the title text, a column for each line with its data type and heading, Add, Remove, Move Up and Move
  Down; the data types include the custom properties of the sheets) and Subsets and Sheets (the set's tree with check boxes, a checked
  subset taking in the sheets added to it later), with the table style and its preview and Include Subsets as Headers in Output; OK asks
  "Specify insertion point:" and draws the table in the sheet's layout in one undo step. A cell of the table has Update Sheet List
  Table (lists the set again, the cells typed by hand are lost, said on the command line) and Edit Sheet List Table Settings… (the same
  dialog on the settings the table keeps) at the top of its right-click menu. `CadSheetListTable.Update` takes new settings and
  `ReadSetFile` names the set a table was made from.
- **NEW.** Example sheet sets (A12): New Sheet Set and OpenCAD2D Metric Sheet Set (the subsets General, Plans and Details, the properties
  Client, Project Address, Drawn By and Checked By) with the template OpenCAD2D-sheets-mm.dwt (an A1 layout with a frame and a title
  block of sheet set fields), in a SheetSetExamples folder beside the program; our own, not AutoCAD's.
- **CHANGED.** New Sheet and Import Layouts as Sheets bind the `\AcSm` fields of the new sheet's layout to the sheet once the set is saved
  (the fields of a title block show the sheet's own words, and AutoCAD shows them too); the fields and the operations read a drawing's
  sheet set mark with one reader, `CadSheetSetHint`.
- **NEW.** The Sheet Views and Model Views tabs of the Sheet Set Manager (A12): Sheet Views lists the views placed on the
  sheets, by category or by sheet (the scale each was placed at in grey), with New View Category, Rename and Remove Category,
  Set Category (by menu, or by dragging a view onto a category), Rename & Renumber View with Previous and Next, and Display,
  which opens the sheet and shows the view. Model Views lists the set's resource locations (folders), the drawings in them
  and their named model views, read from the closed files, with Add New Location, Remove Location, Refresh and Open. Place on
  Sheet, from the menu or by dragging a view or a drawing onto the drawing area, attaches the drawing as an xref (Attach, as AutoCAD's own sample sheets do) in
  model space of the sheet's drawing (once), makes a viewport on the current layout at a scale of the drawing's list (the
  view's last scale, else 1:100; the Scale option changes it), saves a named view round the viewport, and records a sheet view
  in the set (the next number on the sheet, the view's name for a title), as one undo step; the named view is what AutoCAD's
  own sheet views point at (checked on its sample sheets). New public members: `CadSheetSetPlacement`,
  `CadPlaceOnSheetPlan`, `CadPlaceOnSheetResult`, `CadSheetSetResources`, `CadModelView`, and a setter for
  `CadSheetView.Category`. The label block (Place View Label Block) and callout blocks are left out.
- **NEW.** Publish a sheet set (A12): the Publish items of the Sheet List write the sheets of the set, a subset or the
  selected sheets to one multi-sheet PDF or a PDF for each sheet, in set order, as the set's Sheet Set PDF Publish
  Options say (folder, one file or a file each, file name asked for or not). A sheet left out of publishing, and the
  sheets of a subset whose Publish Sheets in Subset is off, are told on the command line and not written. A file for
  each sheet is named "A-101 Ground Floor Plan.pdf" as AutoCAD names it. The PDF carries AutoCAD's bookmarks: "Sheets
  and Views" with a bookmark for each page. Publish Using Page Setup Override and Publish in Reverse Order work; the
  progress window's Cancel stops at the next sheet. The `.dsd` of Publish Dialog Box… says `IsSheetSet=TRUE`. New
  public members: `CadSheetSetPublish`, `CadSheetSet.PublishOptions`, `CadSheetSubset.PublishSheets`,
  `CadPublishOptions.CreateBookmarks` / `IncludeHyperlinks`, `CadPublishList.AddLayout` / `SheetSetName`,
  `CadPdfBookmark`, and overloads of `CadPdfWriter.WritePages` and `CadPublisher.Publish` (with progress and cancel).
  An existing publish writes the same bytes as before (18 pages, same SHA-256).
- **NEW.** The Create Sheet Set wizard (A12, NEWSHEETSET's window): New Sheet Set… of the Sheet Set Manager opens a 660 by 470
  wizard with the pages of the route down the left. From **an example sheet set**: Sheet Set Example (the examples listed, or
  browse to any `.dst`), Sheet Set Details (name, description, the folder of the `.dst`, Create a folder hierarchy based on
  subsets, Sheet Set Properties…) and Confirm. From **existing drawings**: Sheet Set Details, Choose Layouts (a tree of folder,
  drawing and layout with tick boxes, mixed boxes above, a layout with a `#` or a sheet of another set grey with its reason) with
  Import Options (Prefix sheet titles with file name, Create subsets based on folder structure, Ignore top level folder, all on
  and kept in the settings), and Confirm with the Sheet Set Preview. Next is grey while the page's red line says what is wrong
  (an empty or unfit name, a `.dst` that is there already, an example that is no sheet set, no layout ticked); nothing is written
  before Finish, which makes the set, opens it in the palette and puts it first in Recent. The route, the folder and the
  import options are kept for the next time. The guide is `docs/presenter/sheet-sets.md`.
- **NEW.** The Sheet Set Manager (A12, the palette): SHEETSET shows it as a floating window beside the drawing and
  SHEETSETHIDE closes it. The sheet set control lists the sets open (the current one ticked), Recent (the last ten `.dst`
  files, newest first) and New Sheet Set… / Open…; the Sheet List tab shows the set, its subsets and its sheets in set order
  as "Number - Title", each sheet with an icon for a drawing open in the session, a sheet left out of publishing and a sheet
  whose drawing or layout is not found, and a Details or Preview pane under it (the file, folder, layout, size and date of
  the sheet, or its layout drawn). Sheets and subsets move by drag and drop; the menus of the set, a subset and a sheet
  open sheets on their layout, add a subset or a sheet, import layouts, rename and renumber (a drawing open in the app is
  saved, closed, renamed and opened again), remove (the drawing is kept), put a sheet in or out of publishing and resave all
  sheets; a read-only or locked set is shown with a lock and refuses every change. The dialogs of New Sheet, Import,
  Rename & Renumber and the Properties, the Sheet Views and Model Views tabs, publishing and eTransmit follow in the
  next packages. The guide is `docs/presenter/sheet-sets.md`.
- **NEW.** Sheet set fields (A12): `\AcSm Sheet.Number`, `Sheet.Title`, `Sheet.NumberAndTitle`, `Sheet.Description`, a sheet's
  custom properties, `Subset.Name`, `SheetSet.Name`, `SheetSet.ProjectName` and the set's custom properties are evaluated as
  AutoCAD 2021 evaluates them (checked on its own FIELD objects: `A-101 - Ground floor`, `----` for a property with no value,
  `####` for a name it does not know), in their unbound form, as a title block holds it, and in the bound form AutoCAD writes into
  a sheet (`\AcSm Database("...").SheetSet("g...").Component("g...").Number`); placeholders show their own name. The field
  keeps the words it showed where the set cannot be reached, and finds a set moved with its sheets. `CadSheetSetFields.Bind` binds
  the unbound fields of a new or imported sheet to it. The Field dialog has a SheetSet category: a tree of the sheet set and its
  properties, the nine placeholder types, and the 17 CurrentSheet names, which write `\AcSm Sheet.Number` and its kin (AutoCAD
  takes `\AcVar CurrentSheetNumber` for no variable and shows `####`).
- **FIXED.** The fields of an attribute were never evaluated again on open, save, regen or plot (only those of a TEXT or an MTEXT
  were): a title block's `%<\AcVar Author>%` kept the words it had until the attribute was edited. They are now updated with the
  other fields of the drawing.
- **FIXED.** A DXF saved from a drawing opened from a DWG that OpenCAD2D wrote (a new sheet, an imported layout) is
  no longer refused by AutoCAD 2021 ("Invalid or incomplete DXF input -- drawing discarded"): the current linetype of
  the DWG is now written and read back as ByLayer, and an empty current layer or text style reads as `0` or
  `Standard` (GeometryHelper ac9b4f96).
- **NEW.** Sheet set data files: `CadSheetSetFile` opens, changes and saves AutoCAD 2021's own `.dst` (UTF-8 XML under a
  one-byte cipher), with a typed model over it: the set, its subsets and sheets in set order, a sheet's drawing and
  layout in four forms of the path (found again after the folder is moved), custom properties by owner, resource
  locations, the sheet creation template, the page setup overrides file, view categories and sheet views. What the model
  does not know is saved as it was read. Every change is saved at once through `name.dst.tmp`, the file revision goes up
  by one, and a file that moved on disk is reloaded first. The ten `.dst` files AutoCAD 2021 installs read and write
  back to the same bytes, and AutoCAD's own sheet set API reads a set made here (names, subsets, sheets, custom
  properties, views) as this model does (the engine of A12; no command or window yet).
- **NEW.** Sheet set operations (A12, engine only): a set made from an example `.dst` (its subsets, custom properties
  and settings, no sheets, every file named again relative to the new set, optionally a folder per subset) or from
  existing drawings (`CadSheetImportSource`, subsets from folders); `NewSubset`; `NewSheet`, which makes a drawing from
  the layout of the sheet creation template, "Number Title" as its layout and file name, saved as a DWG of AutoCAD 2018
  where the subset or set puts new sheets; `ImportLayouts` and `CheckLayouts`, which refuse a layout whose name holds a
  `#` or that is a sheet of this set or of another set that is there; `CadSheetSetSheet.FindLayout` by handle and then
  name, `Associate`, `RenameAndRenumber` (renames the layout and moves the drawing, the other sheets of that drawing
  following) and `CadSheetSet.ResaveAllSheets`; custom properties by owner (`AddCustomProperty`, a sheet property given
  to every sheet, `DeleteCustomProperty`). Each drawing a sheet is made, imported, renamed or resaved in carries AutoCAD's
  `AcSheetSetData` mark (`CadSheetSetHint`), which AutoCAD 2021 reads back with the same values; layout handles survive
  our DWG save.
- **NEW.** The sheet set dialogs (A12, window; the palette opens them): Sheet Set Properties, Subset Properties
  (New Subset, Rename Subset, Properties) and Sheet Properties as property grids in AutoCAD 2021's sections, with the
  description of the row clicked under the grid and a read-only form for a locked set; Custom Properties and Add Custom
  Property (an add or a delete waits for OK, which writes the set once, a property of every sheet being given to every
  sheet); New Sheet with Select Layout as Sheet Template; Rename & Renumber Sheet with Previous and Next; and Import
  Layouts as Sheets. A value the set cannot take is refused in red in the dialog's own words (a subset name a sibling has,
  a file that is there already, a layout name with a `#`) with OK greyed; what the core refuses is said in the same line.
  Subset Properties has a new row, Publish Sheets in Subset (`CadSheetSubset.PublishSheets`, kept as the opposite of
  AutoCAD's `OverrideSheetPublish`). `--dialog sheetset`, `subset`, `sheet`, `customprops`, `addprop`, `newsheet`,
  `sheettemplate`, `renumber` and `importlayouts` draw them for the screenshot tool, some with a state after a hyphen.
- **CHANGED.** The Python guide says what a read sees after a write in one command: `drawing.add_line(...)` queues, so
  `drawing.entities()` right after it lists the drawing as the last commit left it (10 objects, where the line makes
  11), and `commit()` first makes the read see the line; a command that never commits has its line when it ends. It is so
  on every backend and both runtimes; a test pins it in a tool (`test_tool_read_after_add.py`).
- **FIXED.** A Python tool did not run on a Windows with no .NET 8 installed (the app brings its own .NET, a tool's
  process did not): it now runs on the .NET Framework 4.8 of Windows, and importing `opencad2d` with no .NET at all
  chooses it under `auto` instead of raising "Can not determine dotnet root". Found by the setup's test in Windows
  Sandbox.
- **FIXED.** Uninstalling OpenCAD2D left `python\opencad2d\__pycache__` and `python\opencad2d\cad\__pycache__` in the
  install folder.
- **CHANGED.** The ribbon's icons are drawn in colour (A13), one drawing for each of 378 commands in AutoCAD 2021's dark
  look and the program's own hand: light lines, blue points and arrows, teal windows and data, yellow results, red for
  delete and markup, green for add and ok. Each has a large drawing for 32 pixels and a small one for 16, lines whole
  pixels at 100 %; a slot of 16 at 150 % (24 pixels) shows the large drawing at 0.75. Home, Insert, Annotate, Parametric,
  View, Manage, Output, Settings, the Text Editor, Table Cell, Block Editor, Hatch, Array, Image and PDF Underlay tabs, the
  Quick Access Toolbar and the layer state glyph. The seven Block Editor buttons that had no icon (Block Table, Delete,
  Authoring Palettes, Parameter Manager, Construction, Make Visible, Make Invisible) have one, and the Close Text Editor
  button takes its icon like the others. The collapsed panel button is 4 pixels taller in its icon slot (32, from 28).
  The monochrome `GhIcon...` keys stay for the command line, the palettes and the dialogs.
- **NEW.** `RibbonIcon` (`Large` and `Small`, two drawings on a 32 grid), `IconView.Icon` (a colour icon drawn instead
  of `Data`, the drawing chosen by the device pixels of its size) and `RibbonPanel.RibbonIcon` (the colour icon of a
  collapsed panel's button). Plugins keep `IconView.Data` and `RibbonPanel.Icon`. The seven colours are the theme brushes
  `GhIconInk`, `GhIconGrey`, `GhIconBlue`, `GhIconTeal`, `GhIconYellow`, `GhIconRed` and `GhIconGreen`.
- **NEW.** Plugin Settings: Settings..., after Remove in Load/Unload Applications, opens a dialog for a loaded C#
  plugin's `[CadSetting]` properties or a Python tool's `"settings"`: a row per setting by kind, its description and
  range in grey, a refused value in red under it with OK greyed; OK applies every value at once and writes
  `pluginSettings` once; a slider mark follows the name of such a row. A C# plugin that loads now gets its kept
  values (they were not kept before). `--dialog plugin-settings` shows it to the screenshot tool.
- **NEW.** The window answers a Python tool's object snaps: listed under the tool's name, asked once per entity after
  the hover pass and kept until the drawing changes; a point typed after the keyword waits at most 1 s; a snap starts
  the tool's process only where its venv needs no question and no pip (2000 circles under the aperture: first pass
  8.7 ms, the question 23 ms, later passes 8.8 ms).
- **CHANGED.** The tools channel answers `hello`, and reads a tool's `ready`, with no wait for the window thread.
  `"snaps"` and `"settings"` in a C# plugin's `plugin.json` are ignored.
- **NEW.** Python tools get custom object snaps: `@snap("CTOP")` with a `"snaps"` entry in `plugin.json`, and
  `SnapRequest`; the finder runs in the tool, is asked once per entity and its points are kept until the drawing changes
  (one question 0.29 ms; 20 entities 0.85 ms). The snaps show in the window once its side is in (PW3 C2).
- **NEW.** Python tools get settings: a `"settings"` entry in `plugin.json`, read with `setting(name)` and written with
  `set_setting(name, value)`.
- **NEW.** The example tool `circle_marks`: the snap CTOP, the setting textHeight, the command MARKTOPS and a ribbon button.
- **CHANGED.** The remote Python examples take `cad: App` and connect with `with connect() as cad:`.
- **NEW.** `CadPluginManifest.Snaps` and `Settings`: a Python tool declares object snaps and settings in `plugin.json`,
  read without running it (PW3).
- **NEW.** `GlobalSettings.PluginSettings` (`pluginSettings` in the settings file): the values of plugin settings, one
  entry per setting, as `Circles/textHeight=2.5`.
- **NEW.** `CadApplication.GetToolSetting` and `SetToolSetting`: a tool reads and sets its settings over the channel of
  the tools, answered with no wait for the window.
- **FIXED.** The Layer box of Home › Layers and the Color, Linetype and Lineweight boxes of Home › Properties follow the
  selection as AutoCAD 2021's do. With nothing selected they show, and a pick sets, the current layer and CECOLOR, CELTYPE
  and CELWEIGHT, as before. With one object selected, or several that agree, they show that object's layer, colour,
  linetype and lineweight (a red ByLayer circle on COLUMNS shows COLUMNS and ByLayer with a red swatch), and a pick is
  applied to the selected objects as one undo step (the circle on COLUMNS, Lineweight 0.50 mm picked: the circle is
  0.50 mm, CELWEIGHT is what it was); with several that differ the box is blank and a pick applies to all of them. Before,
  the four boxes always showed the current settings, and a pick changed the current setting whatever was selected. The
  boxes follow every change of the selection and of the drawing, and Esc brings the current values back. The Color box
  draws a swatch before each colour, as the Properties palette does (ByLayer in the colour of the layer of the selected
  objects, of the current layer with none selected, white where they are on several; ByBlock white; White split black and
  white), and More colors... in its list has the colour wheel.
- **NEW.** A sample that draws ships with the app, as a C# plugin and as a Python tool: `Plugins\DrawRandom` (`CSRANDOM`) and
  `Pythons\DrawRandom` (`PYRANDOM`), from `examples/DrawRandom` and `examples/Pythons/DrawRandom`. Each asks `Number of objects
  <50>:` (1 to 10000) and the two corners of an area (Enter at the first takes the view shown, or the extents of the drawing
  where there is no window), makes the layers `RANDOM-1` to `RANDOM-5` where they are missing, each of a random colour, and
  draws that many LINEs, CIRCLEs, ARCs, LWPOLYLINEs (3 to 6 vertices, closed or open), TEXTs and rectangles inside the area, on a
  random one of the layers, ByLayer half the time and else of a random colour from 1 to 255. The layers and the objects are one
  undo step, and it ends with `Drew 50 objects on 5 layers.` Setting the environment variable `OPENCAD2D_RANDOM_SEED` to a whole
  number makes the same drawing every time.
- **CHANGED.** The `Stairs` sample plugin is no longer shipped: the app's `Plugins` folder holds `HelloWorld`, `DrawingInfo`
  and `DrawRandom`, and `examples/Stairs` is gone. The example of the plugin guide (a plugin named Stairs, command STAIRS) stays
  in the guide, and a test still compiles and runs it from the guide's text; it is no longer a folder of the app. The README of
  the `Plugins` folder no longer gives the compile and start times of the three samples, which were measured for the old three.
- **FIXED.** A routine that writes its prompts with AutoCAD's Unicode escapes (`(getpoint "\nCh\U+1ECDn \U+0111i\U+1EC3m
  \U+0111\U+1EA7u HCN :")`) showed `Ch\U+1ECDn \U+0111i...` on the command line, in the history and in the box of dynamic
  input; AutoCAD 2021 shows `Chọn điểm đầu HCN :`. Measured with accoreconsole: a string keeps its seven characters
  (`(strlen "\U+0111")` is 7) and the escape becomes the character where it is shown (`princ`, `prompt`, `alert` and the
  message of every `get` function) and where a routine hands it to the drawing (the text of an `entmake`d, `entmod`ed or
  `command`ed TEXT or MTEXT, a layer or block name, extended data, a name given to `tblsearch`). The messages of the `get`
  functions and `alert` showed the seven characters; a TEXT made with `(1 . "a\U+0111b")` held nine characters, and a layer
  named `L\U+0111` was refused. Four hex digits count, in either case: `\U+01111` is `đ1`, `\U+1F600` is `ὠ0`, `\U+0000`
  ends a stored text. The same escape typed at the `Enter text:` prompt of TEXT, or a layer name, is the character; text
  typed to `getstring` is not changed.
- **FIXED.** Every prompt for text took a space as part of the answer, in a script and on the command line, where AutoCAD
  2021 takes it only at a few (measured in accoreconsole with a .scr, 228 runs with a space in the answer): `-LAYER N A B` made
  one layer named `A B` (AutoCAD makes `A` and reads `B` as the next option), `-RENAME LA A B` looked for a layer `A B`
  and the window typed the space into a name. A name, a file name or a list of names now ends at a space (new, make, set,
  rename, on, off, freeze, thaw, lock and list of -LAYER, -RENAME, -VIEW, UCS, -STYLE, -LINETYPE, -GROUP, -PURGE,
  -DIMSTYLE, -LAYOUT, -VPORTS, MLINE, -OSNAP, SETVAR's variable names and the variables CLAYER and TEXTSTYLE, -WBLOCK,
  DXFOUT, SCRIPT, OPEN, -XREF, -IMAGE, -PLOT's file name), and the prompts that take the whole line are the text of TEXT,
  -MTEXT, MLEADER and LEADER, dimension text, a description (layer, group, linetype), an attribute's value, prompt and
  strings, a scale's name and ratio, a parameter's name and expression, CAL's expression, a page setup name and the text
  variables DIMPOST, DIMAPOST, POLARADDANG, CANNOSCALE, TRUSTEDPATHS, HPLAYER, DIMLAYER, TEXTLAYER, CENTERLAYER and
  CENTERLTYPE. `CadPrompt.ForString` ends at a space as `PromptStringOptions` does, and the new `AllowingSpaces()` makes
  one a prompt for a line of text (a plugin's text that took spaces before needs it); AutoLISP's `getstring` with and
  without `cr` and `getkword` are as they were.
- **NEW.** The blocks of the drawing of a loaded external reference (`grid|TAG` for the block TAG of the drawing `grid`),
  which AutoCAD 2021 holds in its block table while the reference is loaded and writes to no file (measured with
  accoreconsole: `tblnext` says `70 48`, -BLOCK ? says `Xdep: "grid"`, they go with -XREF Unload and Detach and come back
  with Reload, and its DXF reader refuses a drawing that names one), are carried where AutoCAD shows them. Remote `Blocks`
  and Python's `drawing.blocks`, from outside and inside the app, list them with their objects, flagged dependent and
  resolved (a drawing of the blocks TAG and PLAN attached as `grid` gives `grid|PLAN` and `grid|TAG` after `Bolt` and
  `grid`); `CadXrefManager.GetDependentBlocks()` gives them as copies; -BLOCK ? lists the references (`"grid"   Xref:
  resolved`, `unloaded`, `not found`) and their blocks (`"grid|TAG"   Xdep: "grid"`) with the counts of what matched, which
  it counted from the whole table before; -INSERT of one says `Cannot insert dependent block.`. None is in the drawing's own
  table or its saved file. This closes the first item of the PW1 parked note: the core library (GeometryHelper, built from
  the commit of its branch `feat/xref-dependent-blocks`) can now make such a record in the small drawings the Remote
  channel carries.
- **FIXED.** -INSERT's `?` wrote the table of four columns of -BLOCK's (user blocks, external references, dependent blocks,
  unnamed blocks); AutoCAD 2021 lists the blocks it can insert alone, with a table of two columns, `User` and `Unnamed`
  (`    1        0` for a drawing of one block of its own).
- **FIXED.** `save()` and `save_as()` inside a tool's run, and inside an `undo_group` of a script on a file, are one
  undo step with the edits around them. In a script on a file the group was ended for the save and opened again, which made
  two steps (a line, a `save()`, a circle: two `Undo()`s); the document now saves through the new
  `CadDocument.SavingInGroup(save)`, and one `Undo()` takes back the line and the circle. In a tool's run a save was
  refused with "A command is running: end it before saving." in the headless server, and in the window the save began with
  the Esc of Ctrl+S, which ends the run; the run now saves what it has made, the tool goes on, and the whole run is still
  one step named after its command (a run of three lines with a `save_as` after the first and a `save` after the
  second: the file has two of them, the drawing three, one `U` takes all three back). A run that fails after a save keeps what
  the file holds.
- **CHANGED.** `Entity.dxf_type` in Python is the `DxfName` of the entity, a new member of the core library's `DxfEntity`
  (GeometryHelper core commit pending), where it was the first word of `str(entity.net)`.
- **FIXED.** SCRIPT fed a whole line as one word, so `LINE 0,0 10,0 ` and `LINE END 60,1` were refused and only a line
  that was itself a snap word was a snap. A line is read as AutoCAD 2021 reads a .scr (measured in accoreconsole): a space,
  a tab and the end of a line are each Enter, so `LINE 0,0 10,0 ` draws a line from (0, 0) to (10, 0) and ends it, and two
  spaces in a row are two Enters (`LINE 0,0 10,0  CIRCLE 5,5 3` draws both). At a prompt for text (TEXT's `Enter text:`,
  -MTEXT) the rest of the line is the text, `Hello  World ` with both spaces and the one at the end, and a form of AutoLISP
  in parentheses, its strings and a form run over several lines keep their spaces and are followed by the next word of the
  line. A line is a comment only when its first character is a semicolon (` ;c` and `LINE 0,0 ; c` are not).
- **FIXED.** An object snap word typed with AutoCAD's underscore, `_END`, `_mid`, `_CEN`, `_NONE`, is the override of the
  next point as `END` is (it was refused): on the command line, in `-OSNAP`'s list, in a plugin's macro (which trimmed
  the underscore itself), and now also where a word is fed as typed, which took no snap word at all: a routine's
  `(command "_LINE" "_END" '(60 1))`, a script line and Remote. With END and a line from (0, 0) to (100, 0), 60,1 is
  (100, 0) in each. `TAN` typed at CIRCLE's 3P is now the circle's own tangent, as `_tan` is, so Tan, Tan, Tan typed
  with `tan` draws the circle (it took the snap and drew none).
- **CHANGED.** Measuring a text, an MTEXT or an attribute in the document's fonts (`(textbox)`, `vla-GetBoundingBox`,
  MIRROR, MLEADERALIGN, MLEADEREDIT, the table editor) borrows one set of fonts for each path (`DxfDatabase.BorrowFonts`)
  and keeps it for the life of the drawing, where each text read the font file again: `(textbox)` of 2000 texts in an SHX
  font took 212 ms and takes 126 ms (.NET Framework 4.8), MIRROR of 2000 texts 69 ms and 62 ms, and MLEADERALIGN of 200
  multileaders 45 ms and 40 ms, every result the same to the bit. A font file added to a folder the drawing already
  measured in is read again once the document's fonts are set, which Apply in Global settings does. The core library is
  updated to GeometryHelper 13.12.1 (core commit 4f575b09), which brings `DxfDatabase.BorrowFonts`.
- **FIXED.** Copying to the Windows clipboard (Copy Full File Path, the text window's Copy, the command line's Copy,
  copying objects) failed on a machine where a program watches the clipboard (clipboard history, a remote-desktop or phone
  sync): the watcher opens the clipboard at the change and asks the app for the text, and the app answers only while its
  thread takes messages, which the waits between its tries never did, so the copy gave up after about 5 s and left the
  clipboard unflushed. The waits now answer what other programs send, and the flush that keeps the copy after the app is
  closed is tried every 100 ms the same way: the copy goes through at the second try (about 100 ms).
- **NEW.** `CadEditor.Check(Action<CadEditor>)` (plugin API 1.5): the dry run of an edit. It runs the calls it is given
  with every check they make (the numbers, the objects, the plan of an offset, the owner's gate), writes nothing, and
  gives null or the words the call would throw: `Check(e => e.Offset(circle, 15, side))` of a circle of radius 10 inward
  gives `Cannot offset that object.`
- **FIXED.** Python on a file: an edit refused only while it is planned (an offset that makes no curve, a side point on
  the curve, a distance under the tolerance) applied what was queued with it first, inside the script's own
  `undo_group`. The edit is now checked by `CadEditor.Check` before anything queued is applied.
- **CHANGED.** Remote `CadRemoteDocument.HandleOfTicket(ticket)` gives the handle of an `Insert` after a commit or an
  edit call with no request; Python's remote edit calls no longer read each insert back (a thousand `add_line` and a
  `copy`: about 0.07 s, where 0.7 s on .NET 8 and 1.3 s on .NET Framework before).
- **FIXED.** The fractional arc of an SHX shape (code 11) is read as AutoCAD 2021 reads it, measured by `(textbox)` on
  1926 pairs of glyphs: each offset is rounded to whole degrees half up (an offset of 128 is 23 degrees, not 22), an end
  that rounds to 0 is the whole octant, an end before the start turns the long way in the octant byte's sense, equal ends
  are a whole circle, and a count of 0 is 8 octants with the sense from bit 7 of the octant byte (`0x80` is a whole
  circle clockwise). An arc of radius 100 with offsets 0 and 0 and octant byte `0x20` is now a whole circle, its box
  200 by 200, where it drew nothing. Codes 10 and 12 are as before.
- **BREAKING.** The last GeometryHelper and GH names are out of what OpenCAD2D writes and shows (A10), with no
  compatibility kept: a file or setting that carries an old name is no longer read as the new one. Renamed: the XRECORD
  `GH_REFEDIT` of a REFEDIT in progress is `OPENCAD2D_REFEDIT` (a drawing saved in the middle of an edit by an older build
  opens with no edit open), the Layer Translator's XRECORD `GH_LAYTRANS_MAP` is `OPENCAD2D_LAYTRANS_MAP` (a .dws saved
  before loads its layers and no mappings), the extended data application `GH_OWNER` is `OPENCAD2D_OWNER`
  (`CadOwnerTag.ApplicationName`; an entity tagged before reads as untagged and is free to edit until the owner tags it
  again), the sample template's dimension styles `GH` and `GH-Annotative` and its multileader style `GH` are `OpenCAD2D`
  and `OpenCAD2D-Annotative` (a drawing made from the old `OpenCAD2D-mm.dwt` keeps its own), the data extraction file's
  XML root `GeometryHelperDataExtraction` is `OpenCAD2DDataExtraction`, `CadToolPalettes.Format` is
  `"OpenCAD2D.ToolPalettes"` (a `ToolPalettes.json` of the old format is refused in words), the private clipboard
  format's header `GeometryHelper clipboard 1` is `OpenCAD2D clipboard 1`, the Lisps sample `GH-DrawingInfo.lsp` with its
  command `GHINFO` is `DrawingInfo.lsp` with `LSPINFO`, the Python sample's `GHPYINFO` is `PYINFO`, and the C# sample
  plugin's `GHDWGINFO` is `CSINFO`. Removed: the plotter names `GeometryHelper PDF`, `GeometryHelper PNG` and
  `GeometryHelper JPG` (a layout or page setup naming one is a plotter this computer lacks, and
  `CadPlotSettings.UseDevice` refuses them; saving no longer renames them), the file names `GeometryHelper.pat` and
  `GeometryHelper.lin` (now ordinary file names, found in a support folder or not at all), the template name
  `GeometryHelper-mm.dwt` (`CadTemplate.Find` no longer maps it to `OpenCAD2D-mm.dwt`), the copy of `%AppData%\GeometryHelper`
  into `%AppData%\OpenCAD2D` at the first start (`CadOldFolders` is deleted), and the removal of the ProgID
  `GeometryHelper.Drawing` by `--register` and `--unregister`. `CadPlotSettings.IsRasterDevice` and
  `CadPlotSettings.DeviceName` take only the new names. A copy installed over an older one keeps `Lisps\GH-DrawingInfo.lsp`,
  which still loads and still defines `GHINFO`: delete it by hand.
- **FIXED.** MIRROR with MIRRTEXT 0 of a TEXT in an SHX font turns it over by the box AutoCAD 2021 measures (the box
  `(textbox)` gives, where an arc is reached by the points it bulges to) and not by the strokes the display draws: the C,
  2 and 3 of the built-in `opencad2d.shx` put the copy off. `ABC123` 10 high at the origin mirrored across `y = 50` now
  starts at y = 89.9236, not 90.0; across `x = 50` at x = 56.7512, not 57.5046. Words with no arc (`HILT`), TrueType
  fonts and fonts the drawing does not find are as before.
- **NEW.** Python `Drawing.move`, `copy`, `rotate`, `scale`, `mirror` and `offset` (A8): the commands as calls on `Entity`
  objects, typed (`copy([circle], (0, 50))` is a `list[Entity[DxfCircle]]`, `offset` gives `list[Entity[DxfCurve]]`).
  What is queued goes with the edit in one undo step (`REMOTE` from outside the app, `PYTHON` for a file, the run's own in
  a tool), and an edit the drawing refuses applies none of it. In-place edits read the `Entity` objects given again.
- **FIXED.** `(textbox)` of a TEXT in the built-in font `opencad2d.shx` gave `nil`, and so did the other measures that take
  a text's box from the drawing's fonts the same way (`vla-GetBoundingBox` of a TEXT or MTEXT, the breaks of a dimension
  or a multileader, MLEADERALIGN): they looked in the folders a user set and Windows' Fonts folder but not in
  the Fonts folder shipped beside the program, where `opencad2d.shx` is. `ABC123` 10 high gives (1.0, -0.6299) to
  (42.2488, 10.7063) and 100 high (10.0, -6.2992) to (422.4882, 107.063), as AutoCAD 2021 does.
- **NEW.** `CadEditor.Move`, `Copy`, `Rotate`, `Scale`, `Mirror`, `Offset` and `Erase` (A8): the edits as calls for
  plugins, each doing what the command of its name does, through the code the command runs; refused whole with the
  object's words; one undo step named as the command, or joining the running command's step.
- **NEW.** Remote `Move`, `Copy`, `Rotate`, `Scale`, `Mirror` and `Offset` on `CadRemoteDocument`: queued changes and
  the edit in one commit (one step REMOTE), the new copies in its answer; `commit` takes the operations `transform` and
  `offset` (protocol version 1).
- **FIXED.** MTEXT format codes `\H`, `\W`, `\Q` and `\T` are read as AutoCAD 2021 reads them: a number (with a sign, a
  point or an exponent), an `x` for "times" and a semicolon, each optional, the number ending where it ends. A `\H` with
  nothing after it was laid out as the letter H, 115 by 120 at height 100; it is a code that lays out nothing, 0 wide by
  100 high, as are `\H;`, `\Hx;`, `\H2`, `\W`, `\Q15` and `\T`. `\H2B` is `\H2;B` (B 2 high), `\Hab;A` is `\H` and the
  text "ab;A", `\H2xA` doubles the height. A `\W` with no number or one below 0.1 sets the width factor 0.1, and a `\T`
  below 0.75 the tracking 0.75, as AutoCAD does.
- **FIXED.** Every reader of an MTEXT's format codes (the layout, the display's font and width, FIND, REPLACE and SPELL)
  now reads them as AutoCAD 2021 does, through one tokenizer, so they cannot disagree. `\C`, `\c` and `\A` take digits and
  no semicolon: `\C1A` shows A in colour 1 (it showed "C1A" and needed `\C1;A`), `\c255A` in true colour 255,0,0, and
  `\A1B` stands B in the middle of the line. No digits is 0 (`\CA` is ByBlock, `\cA` black); a colour above 255 or
  below 0, a true colour above 16 777 215 and an `\A` other than 1 or 2 now reset to ByLayer or the baseline, where the app
  kept the one before. `\f`, `\F`, `\S` and `\p` run to the next semicolon wherever it is, and to the end of the text where
  there is none (`\fArialA` shows nothing, `\SA/B` is a stack), where the app showed the letter and went on. FIND, REPLACE
  and SPELL found no word after `\H2xWord` or `\C1Word`; they do. An integer after `\H`, `\W`, `\Q` or `\T` that is
  followed by a space, a hyphen or a slash is a fraction (`\H2 1/2B` is 2.5 high, `\H2-1/2B` the same, `\H2/3B` 0.667) or
  no number: `\H2 B` is `\H` and the text "2 B" at the height of the MTEXT, where the app made B 2 high. MTextFormatCodeTests
  and MTextCodeReadersTests: 266 cases at AutoCAD's numbers, 184 failed before the fix. Laying out 10 000 MTEXTs takes
  about 490 ms, where it took 640 to 990 ms.
- **FIXED.** MIRROR with a second point 1E-8 to 2E-5 from the first no longer ends with "Cannot normalize a zero-length
  vector." after the Erase prompt: it says "Invalid point: the mirror line is too short." and asks again.
- **BREAKING.** The built-in font is now OpenCAD2D ISO (`opencad2d.shx`; `CadFonts.BuiltInName` is `"opencad2d"`,
  `CadFonts.BuiltInTitle` is `"OpenCAD2D ISO"`), our own single-stroke upright lettering in the proportions of ISO 3098
  type B (TCVN 7284), 242 glyphs including the 134 Vietnamese letters, in a compiled file of 8 685 bytes, replacing OpenCAD2D
  Simplex (`ghsimplex`, the Hershey Roman Simplex).
  `ghsimplex` and `ghsimplex.shx` are removed, with no alias: `CadFonts.IsBuiltIn("ghsimplex")` is false, and a text style
  naming `ghsimplex.shx` is a missing font, drawn in the FONTALT replacement. A settings file that saved the FONTALT
  replacement as exactly `ghsimplex` or `ghsimplex.shx` is read as `opencad2d` when the settings load (any other saved
  value, a list with a big font among them, is read as it was). The sample template `OpenCAD2D-mm.dwt` has its styles in
  `opencad2d.shx`. A plugin compiled against `CadFonts.BuiltInName` has the old name inlined and must be rebuilt. Text
  set in the new font has other widths than in the old one (ABC123 10 high is 42.5 wide), so the row heights of a table,
  the lines an MTEXT wraps to and the words of a dimension that were measured in the old one come out different, as
  AutoCAD 2021 gives them with `opencad2d.shx`; and a stacked fraction (`\SH/H;H`) in the built-in font moves the pen on
  by 0.1 of the text height past its ink, as AutoCAD does with `opencad2d.shx`, where other SHX fonts keep a seventh.
- **FIXED.** The ink of a half circle drawn by a bulge arc of exactly 180 degrees (code 12, bulge 127 or -127) in an SHX
  font was measured by the square about its circle when it started above the X axis, as an octant arc is; AutoCAD
  measures it by the rectangle of its chord, bulging to the arc's side. A one-glyph unifont `1 12 40 -30 127 0` has its
  box (-15, -50) to (40, 0), not (-5, -40) to (45, 10), and the `&` of `opencad2d.shx` 100 high (0, -10) to (70,
  103.685), not (10, 0) to (70, ...): text boxes, justification and wrapping of any SHX text with such an arc follow.
- **NEW.** `CadDocuments` for C# plugins, as AutoCAD's `DocumentManager` (A9): `CadPluginContext.Documents`,
  `CadCommandContext.Documents` and `CadCommandSession.Documents` list the open drawings, make one active, open a DWG or
  DXF, add a new one from the template, and close one with `Close`, `CloseAndDiscard` or `CloseAndSave`. A drawing with
  changes not saved, or with a command running, is refused as Remote's close refuses it, and a session with no window
  says so. Opening, adding and showing are refused while a command runs in the drawing shown. Plugin API 1.4.
- **NEW.** Python `Drawing.zoom_extents`, `zoom_window`, `zoom_objects`, `zoom_center`, `zoom_scaled`, `zoom_previous`,
  `pan`, `regen`, `view` (a `Box`) and `has_window`, the named views (`named_views`, `save_view`, `restore_view`,
  `delete_view`), the selection by area (`select_all`, `select_window`, `select_crossing`) and `get_variable` /
  `set_variable`, over `CadEditor` and the Remote calls (A6). A drawing of a file has no view: its view calls raise
  `RuntimeError`; the selections, the variables and `regen` work there.
- **CHANGED.** Python `Entity` is generic and `Entity.net` is typed: `drawing.entities(DxfCircle)` and the `add_*` calls
  give an `Entity[DxfCircle]` (a class asks for its subclasses too, and a class that is no `DxfEntity` raises `TypeError`),
  while an entity read by name, handle, selection or pick has a `DxfEntity` for `net`. A type checker now asks for
  `entities(DxfCircle)`, `if isinstance(e.net, DxfLine):` or `match e.net: case DxfCircle() as c:` before `e.net.Radius`,
  as C#'s `if (obj is DxfLine line)`; nothing changes at run time.
- **NEW.** `CadEditor`, reached as `CadCommandSession.Editor`, `CadCommandContext.Editor` and `CadPluginContext.Editor`
  (A6): zoom extents, window, objects, center, scaled and previous, pan, regen, the current view, named views, selection of
  all, by window and by crossing window, and system variables. Each call does what the command does, through the same
  code, as one undo step or inside the running command's step. Plugin API 1.3.
- **NEW.** Remote: `ZoomExtents`, `ZoomWindow`, `ZoomObjects`, `ZoomCenter`, `ZoomScaled`, `ZoomPrevious`, `Pan`, `Regen`,
  `CurrentView`, `SetCurrentView`, `HasWindow`, `NamedViews`, `SaveView`, `RestoreView`, `DeleteView`, `GetVariable`,
  `SetVariable`, `SelectAll`, `SelectWindow` and `SelectCrossingWindow` on `CadRemoteDocument`; the view requests are
  refused for a drawing not shown.
- **FIXED.** A typed -VIEW Restore in a session with no window now shows the view it restores.
- **FIXED.** Global settings > Folder preference: the kind of a default folder ("Drawing templates") was cut at 96 pixels and ran into its path; the kind column is now as wide as the longest kind of the page, with a gap of 16 pixels before the path, and the paths of Fonts, Hatch patterns, Linetypes, Lisps and Drawing templates start at one place. The Python block's "Passed over" list showed `3.10: no InstallPath` twice when HKCU and HKLM both register 3.10; where a tag is registered in both hives each line now names its hive (`3.10 (HKCU): no InstallPath`, `3.10 (HKLM): no InstallPath`, `3.13 (HKLM): 3.13 (HKCU) was chosen instead`).

- **NEW.** UCSMAN (UC, DDUCS) opens the UCS dialog as AutoCAD 2021's: Named UCSs (Unnamed, World, Previous and the named systems, with Set Current, Rename in place, Delete and Details to four decimals relative to World, Unnamed or another system), Orthographic UCSs (Top, Bottom, Front, Back, Left and Right with their depth) and Settings (the UCS icon, Allow Selecting UCS icon, Save UCS with viewport, Update view to Plan). Nothing reaches the drawing until OK, and OK is one undo step named UCSMAN; Cancel changes nothing. Names are refused with AutoCAD's three messages, and World, Previous and Unnamed as taken. UCSMAN with no window now says the window shows it, in place of listing the named systems.

- **BREAKING.** Python no longer runs inside the app: every Python tool runs in a `python.exe` process of its own, with a
  venv of its own, and a `.py` file directly in `Pythons` or in the Python Startup Suite no longer loads (Tools as folders).
  `OpenCAD2D.Python` (the pythonnet embedding) and its 22 test files are gone, `Python.Runtime.dll` and
  `OpenCAD2D.Python.dll` are no longer in the setup, and nothing of Python is in the app's process; the app brings no Python,
  and a tool runs on the CPython 3.11 to 3.15 (64-bit, with pip) of the machine or the one set in Global settings. A Python
  tool is now a folder with a `requirements.txt` (it may be empty), an `__init__.py` and a `plugin.json`. A lone `.py` in
  `Pythons`, in the Startup Suite, given to APPLOAD or PYLOAD or dropped on the window is refused with `Rings.py is a lone
  Python file: a Python tool is a folder with requirements.txt. Put it in Pythons\Rings\ as __init__.py (see the Python
  guide).`; to convert one, move it into a folder as `__init__.py`, add an empty `requirements.txt` and a `plugin.json` that
  names its commands. A `.py` entry left in the Startup Suite is refused at each start with the same line. Gone with the
  embedding: `add_ribbon_tab` and the other functions that added to the window (`ribbon_button`, `ribbon_panel`,
  `ribbon_tab`, `split_button`, `menu_item`, `separator`, `icon_from_*`, `add_ribbon_panel`, `add_drawings_button`,
  `add_drawings_menu`, `add_canvas_menu`, `add_properties`, `show_command_buttons`, `Context`) of `opencad2d.cad`, which a
  tool declares in its `plugin.json` instead (tabs of panels of buttons that start a command); `session()`, the raw .NET
  command session, which has no meaning in another process; the `PYTHONNET_PYDLL` setting; and the python3XY.dll checks of
  the finder (a process needs `python.exe` only). `@command`, the `get_*` prompts, `cmd`, `PAUSE`, `write`,
  `active_drawing`, `documents`, `Cancelled`, `@on_unload`, `connect()`, `open_file` and `new_file` keep their names. A tool
  that needs a ribbon callback, a menu, a Properties row, an object snap or a side panel is a C# plugin.

- **NEW.** A plugin's object snap works through a layout viewport (its point taken to the sheet, the snap's glyph and tip
  shown), on entities inside blocks (the finder gets a copy placed where the references draw it, up to eight levels;
  `CadSnapRequest.BlockReferences` lists the references, outermost first) and for a point typed after the snap's keyword
  (the point nearest the typed one is taken; `No Circle top found for specified point.` where there is none).
- **CHANGED.** The Block Editor works in the World UCS, as AutoCAD 2021's does: UCS and UCSMAN there say
  `** UCS command not allowed in block editor. **`. BCLOSE (Save, Discard, or with no change) puts the model's UCS back,
  unnamed; UCS Previous then gives the World UCS, then that UCS.
- **NEW.** A plugin's ribbon panels shrink as the window narrows (right-most first, each to icons, then each collapsed to
  one button with its title and its first item's icon) and may have a slide-out (`CadRibbonPanel.SlideOutItems`, opened
  by "Title ▾"), a dialog launcher (`DialogLauncher`) and macro buttons (`CadRibbonButton.FromMacro`, AutoCAD's
  `^C^C_CIRCLE;0,0;\` form). Plugin API 1.2: a plugin using them states `[assembly: CadPluginApi("1.2")]`.
- **NEW.** The coordinate rows of a point a plugin gives (`CadPropertyRow.Point` with a setter) show a pick-point button on
  the row being edited: `Pick a point in the drawing:`, a rubber band from the point, the setter called once.
- **NEW.** The coordinate rows of the presenter's own Properties show the pick-point button too, as AutoCAD 2021: Start and
  End of a line, Center of a circle, an arc, an ellipse and a viewport, Position of a text, an MTEXT, a block reference and an OLE
  object, Vertex of a polyline. The pick asks `Pick a point in the drawing:`, sets X and Y of every selected object as one
  undo step and keeps each Z; Radius, Scale and the read-only rows have none.
- **CHANGED.** Color rows in Properties and Quick Properties draw a swatch before the value, as AutoCAD 2021: the layer's
  colour for ByLayer, white for ByBlock, White (7) split black and white, none for *VARIES*; the list draws one before each
  colour and a wheel before Select Color.... The drop-down of a collapsed ribbon panel with a slide-out also shows the
  slide-out, after a line.
- **NEW.** A C# plugin is a folder with a `.csproj`, compiled by the app (Tools as folders; C# source plugins). A folder with
  a `.csproj` loads as a `.dll` does (the `Plugins` folder, PLUGINLOAD/NETLOAD of the folder or its `.csproj`, the startup
  list, PLUGINRELOAD), compiled by Roslyn when it loads, on .NET 8 only, and Visual Studio builds the same folder. The app
  reads the `.csproj` with no MSBuild: the sources are every `.cs` below the folder but `bin\` and `obj\`, less `<Compile
  Remove>`; `AssemblyName`, `Version` (written into the assembly as the SDK does, 1.0.0 where there is none, so the plugin
  loads as `Stairs 1.0.0`), `LangVersion`, `Nullable`, `ImplicitUsings`, `UseWPF`, `UseWindowsForms`, `<Using>` (`Remove`
  too), `DefineConstants`, `AllowUnsafeBlocks` and `GenerateAssemblyInfo` are read, the symbols are the SDK's for
  `net8.0-windows` Release, a `<Reference>` takes a `HintPath` to a `.dll` inside the folder (a name of the app's own is its
  own, whatever its `HintPath`), and a `<PackageReference>` to `OpenCAD2D.Core`, `OpenCAD2D.Remote`, `OpenCAD2D.Wpf` or
  `GeometryHelper` is the app's own and downloads nothing (a version above the app's gives a line and the compile goes on
  against the app's), and so does one for the build alone (`PrivateAssets="all"`, or an `IncludeAssets` with no `compile` or
  `runtime`). What is not read is a line of the load log, and the plugin loads: an element with a `Condition`
  (`Stairs.csproj: <PropertyGroup Condition="..."> was not read (conditions are not evaluated).`), a `Directory.Build.props`
  in the folder, a `$(...)` in a value, a target framework that is not .NET 8. What cannot be read is refused with a line
  per error in the form of a compiler's (`Stairs.csproj(7,10): error OC0002: ...`): a `<ProjectReference>`, a package with
  no version, `EnableDefaultCompileItems` false, a `<Compile Include>` or a `HintPath` outside the folder. A lone `.cs`, a
  folder of `.cs` files with no `.csproj`, and a folder with two `.csproj` files are refused, saying how to make a plugin of
  them. The build is cached in `%LocalAppData%\OpenCAD2D\PluginCache` by the SHA-256 of the `.csproj`, the sources, the
  libraries and the packages, so a start with unchanged files compiles nothing; the first compile of a session takes about
  0.9 s and a later one about 20 ms for a plugin of 220 lines. A source that does not compile is refused with a line per
  error, `Stairs.cs(12,9): error CS0103: The name 'x' does not exist in the current context`, the first 20.
  `CadPluginLoader.CanCompile` and `Compile(name, projectPath)`, `CadPluginBuild` (with `Warnings`),
  `CadLoadedPlugin.IsSource` and `CadPluginAssemblyLoader(cacheFolder)` are new. The screenshot mode
  (`--screenshot ... --plugin Stairs`) keeps its builds in its own temporary folder, never
  `%LocalAppData%\OpenCAD2D\PluginCache`.

- **NEW.** A C# plugin may use NuGet packages (Tools as folders). Any `<PackageReference>` that is not the app's own is a
  package of nuget.org, restored with no .NET SDK, as `dotnet restore` does: the lowest version that meets each reference
  (`Version="13.0.3"` is 13.0.3), its dependencies for `net8.0-windows`, cousins at the higher of their lowest versions,
  every range checked (`Stairs.csproj(6,10): error NU1107: Stairs needs Foo [2.0.0, 3.0.0); Bar 1.0.0 needs Foo [1.0.0,
  2.0.0); no version meets both.`, and NU1605 for a reference lower than another package needs), a floating `1.*` taking
  the highest once and keeping it until the `.csproj` changes, and the nearest framework's assets (`lib/net6.0` over
  `netstandard2.0`). Nothing is downloaded without a yes: before the first download and when the list changes the app lists
  the packages (the plugin's own first, each marked `download` or `in the cache`) in a window, **Packages for Stairs**, with
  the buttons `Don’t load` and `Download and load` (closing it is a no); a no, or an unreachable nuget.org, leaves the plugin
  not loaded with the line to reconnect and PLUGINRELOAD. A connection is given up after 5 s, so a source whose address
  drops packets is reported in 5 s (two runs), where Windows alone waits 42.8 s over its two tries. With FILEDIA 0 the question
  is asked on the command line: a typed PLUGINLOAD (which asks its path there) or PLUGINRELOAD stops before anything is
  downloaded, writes `Stairs needs these packages from nuget.org:` and a line `  Newtonsoft.Json 13.0.3` for each package
  not in the cache, and asks `Download these packages? [Yes/No] <No>:`; Yes downloads and loads, No or Enter leaves the
  plugin not loaded with the badge **needs packages**, and FILEDIA 1 asks the window as before. Packages are kept in
  `%LocalAppData%\OpenCAD2D\NuGet\packages` and the resolved list in `PluginCache`, so a start asks nothing of the network;
  two plugins with `Foo 1.0.0` and `Foo 2.0.0` both run, each in a load context of its own. A library the app carries itself
  (the .NET runtime, WPF, Roslyn, NuGet's own, `Newtonsoft.Json` among them) is shared: the source is compiled against the
  app's copy, as it runs on it, also where that copy lies in the app's folder and in no .NET folder, and a package that asks
  a higher assembly version gets a line (`Stairs asks System.Text.Json 9.0.0; the app runs 8.0.0.`). A package's native
  `.dll` is loaded by its full path, two of one name side by side. A package's library first used after a garbage
  collection still loads. The app carries NuGet.Protocol 7.9.0 (Apache-2.0): 7 files, 3 060 832 bytes more in its folder.
  `CadPluginAssemblyLoader.ConfirmDownload`, `CadPackage` and `CadPackageQuestion` are new.

- **NEW.** Load/Unload Applications takes C# source and Python tools (Tools as folders). A `.csproj` loaded with Load… or
  dropped on the table loads its folder; the row has the Kind `C# source` in light purple and a chip of its own, `C#
  source 1` (`Plugins` counts the .dll plugins only). A source that does not compile shows **Stairs.csproj** `did not
  compile: 2 errors.` and the first error on the red line, with `Every error is on the command line` on the right and every
  error in its tooltip. A new button, **Load folder…**, chooses a tool's folder: a folder with a `.csproj` loads as a C#
  plugin, and one with a `requirements.txt` as a Python tool. The file types of Load… (and of NETLOAD's Open dialog) offer
  **C# plugin (\*.csproj)**, Load… offers **Python tools (requirements.txt)**, the button reads `Load… (.lsp, .dll)`, and the
  foot says `Each tool run is one undo step. A tool runs its code, and its packages’ code, with your rights.` A plugin whose
  packages were not downloaded (the question answered No) stays in the table, unticked, with the amber badge **needs
  packages** after its name, and ticking it asks again; one whose packages could not be restored (nuget.org not reached, a
  package or version not found) has the red badge **install failed** and the red line says `Stairs was not installed:` and
  the first error, with `Every line is on the command line` on the right. `AppLoadViewModel.LoadFolder`, `AskFolder`,
  `LoadFolderCommand`, `AppLoadRow.Badge` and `AppLoadBadge`, `CadPluginAssemblyLoader.CompilingProject` and
  `CadPackageQuestion.Question` are new; the question's window, `PackageQuestionWindow`, takes its texts from
  `PackageQuestionViewModel`, so that the pip question of a Python tool can use it. A Python tool's row shows the blue badge
  **installing…** while pip installs its packages (the window stays free), **needs packages** after a No (the tool stays loaded
  and its next command asks again) and **install failed** with the red line `Grid was not installed: ERROR: ...` (pip's first
  error, every line on the command line); a change of `requirements.txt` that failed but left the tool on its old venv gives the
  red line and no badge. A tool's folder dropped on the table loads (a `.csproj` or a `requirements.txt` in it); other folders
  are still passed over. `MainViewModel.AskPythonPackages` and `AppLoadBadge.Installing` are new.

- **NEW.** Python tools in the app (Tools as folders). The Pythons folder, the Startup Suite, APPLOAD, PYLOAD and a drop
  load a folder with a `requirements.txt`; its commands and ribbon buttons come from its `plugin.json` (`"commands"` take
  names or objects with an alias, a description and `usesSelection`; `"ribbon"` takes tabs of panels of buttons that start a
  command), so they show at once with no Python running. The tool's process starts at its first command: the drawing waits
  at `NAME is working... (Esc to stop)`, the first command takes 0.37 s and the next 16 ms, and a process of about 66 MB stays
  until the tool is unloaded or the app closes: the app starts it suspended, in a job object, reads its standard output and error
  (what it `print`s goes to the command line of the run), and talks to it over two anonymous pipes of lines of JSON (`run`,
  `cancel`, `unload`; `ready`, `ended`). A command the `plugin.json` names and the tool does not define fails its run
  with `GHOST is declared by the tool, but it has no @command of that name.` PYRUN runs a lone `.py` once in a new process
  of the default venv (0.65 to 0.94 s), as a run named `PYRUN` (one undo step, Esc takes it back). A tool that raises
  (`STAIRSPY: ValueError: no stairs here`), exits (`... ended unexpectedly (exit code 3).`) or hangs (`... did not stop within
  5 s and was ended.`) leaves the drawing as it was and the next command works; Esc in `while True: pass` stops the loop at
  once, and the process is put in a job object that ends it, and every process it starts, even when the app is killed.
  `cmd()` inside a run nests the command as AutoLISP's `command` does, with no "Resuming" line. The examples of
  `src/python/examples/in_app` are now tool folders in `tools`, still run by tests.
  `--screenshot ... --plugin Pythons\HelloWorld --run PYHELLOWORLD` loads and runs a tool folder with no window, so that
  the installed app can be probed headless: its venvs are made under the run's own temporary folder and removed with it,
  the question of pip is answered no (a tool that needs packages exits 2 with `... its packages were not approved`; one with
  an empty `requirements.txt` runs, in about 3 s), and the lines the command wrote are on the output; a command that ends
  with an error (the tool raises or exits, no Python, no venv) exits 2 as well, its lines on the error output.

- **NEW.** A venv for each Python tool, and pip to fill it (Tools as folders). A tool's packages are installed into
  `%LocalAppData%\OpenCAD2D\python\envs\<name>-<8 hex>`, made from the Python of Global settings or the newest 3.11 to 3.15
  of the registry (the finder needs only `python.exe`), so two tools may pin two versions of one package and both run (numpy
  1.26.4 and 2.3.5 side by side). The app lists what pip's dry run would install and asks before anything is downloaded, in
  a dialog, `Packages for Python tool Survey` (a table of Package, Version and Asked as: the `requirements.txt` line, or `for
  shapely` for a package another needs; the tool's own packages first, in bold; `Don’t install` and `Install`), or on the
  command line, `Install with pip [Yes/No] <No>:`, with FILEDIA 0 (with no way to ask, nothing is installed and the tool is
  refused with the line to run by hand). `numpy>=1.26` is installed as `numpy==1.26`, as written where pip has no
  wheel of `1.26` for the Python in use (the pinned dry run takes wheels only, so a version that has just a source archive
  fails in 1.2 s instead of being built in minutes), with no warning; an option line in `requirements.txt` is refused. A
  missing version, a clash or no network gives pip's lines and the command to run by hand (where the venv is not made yet,
  `"<python>" -m venv --without-pip "<venv>", then "<python>" -m pip --python "<venv>\Scripts\python.exe" install -r
  "<folder>\requirements.txt"`) and changes nothing; a change of `requirements.txt` builds a new venv beside the old and
  swaps it in, and a failed change keeps the old venv, which the tool goes on running on, with the failure lines given beside
  it, on the command line and in the log. `opencad2d` is not installed in each venv: a `.pth` file puts the app's copy and a
  shared base (pythonnet 3.2.1, clr_loader 0.3.1, cffi 2.1.1, pycparser 3.12, installed once for a Python version from the
  wheels the app ships in `python\wheels`, 1 273 451 bytes) after the venv's own packages. A venv with its `.pth` takes 75 to
  98 ms and 0.54 MB, the base 1.7 s once and 2.7 MB; a tool with one package, 2.1 s.

- **NEW.** The run of a tool's command, for tools that run in a process of their own (Tools as folders). A program the app
  starts reaches the app on a second pipe, `OpenCAD2D.<process id>.tools`, which is never announced in the instance folder,
  stays open whatever "Allow other programs to connect" says, and takes a client only with the token of its tool (`hello`
  carries it; 32 random bytes as 64 hex letters; a connection without or with a revoked one is refused and closed). The
  command the user types is the run: the drawing waits at `STAIRSPY is working... (Esc to stop)`, which takes no typed text,
  point or Enter, only Esc. The tool joins the run (`app.JoinRun(7)`) and every request of it is part of the command:
  `run.Ask(CadAskKind.Point, "Specify the first step")` asks on the command line and waits for the user, with no lock held, so
  another client is served meanwhile; `CommitChanges` goes into the command's one undo step named after it; `run.End()` keeps
  the step, `run.Fail(line)` takes it back and writes the line; `RunCommand(name, answers)` runs a command inside the run and
  `CadRemoteRun.Pause` leaves a prompt to the user (the `feed` request); Esc takes back everything the run committed, answers
  a question open as cancelled (`IsCancelled`) and refuses every later request of the run. A request of an ended run is
  refused, `The run 7 of STAIRSPY has ended.`; `pick` and `command` are refused inside a run. `python -m opencad2d.tool
  <folder>` runs a folder's `@command` functions as commands of the app, and `OPENCAD2D_LIB` names the folder `import
  opencad2d` loads the assemblies from. For the app's host: `CadRemoteServer.ForTools`, `IssueToken`, `RevokeToken`,
  `CreateRunCommand` and `CadRemoteToolRun` (Core); `new CadApplication(pipe, token)`, `JoinRun`, `CadRemoteRun` and
  `CadRemoteAnswer` (OpenCAD2D.Remote); `CadPrompt.ForWaiting` and `IsWaiting`.

- **NEW.** `CadRemoteDocument.Extents` and the request `extents` of the channel read the extents a drawing's header holds
  (`EXTMIN`, `EXTMAX`) as a `CadRemoteExtents` with `Min`, `Max` and `IsEmpty`: a tool has no `drawing.net.Database`.
  `CadPluginManifest` gains `CommandEntries` and `Ribbon` (the commands as declared and the ribbon tabs, panels and buttons of
  `plugin.json`); its `commands` takes names or objects, and `Commands` stays the names.

- **NEW.** Three sample plugins and three sample tools ship with the app, each a folder that opens as it is (Tools as
  folders). The C# plugins are `Plugins\HelloWorld` (`HelloWorld.csproj` and `HelloWorldCommands.cs`: the command
  `HELLOWORLD` writes `Hello, World!`, the smallest plugin there can be), `Plugins\DrawingInfo` (`CSINFO`, the drawing's
  name, objects, layers, blocks and extents) and `Plugins\DrawRandom` (`CSRANDOM`); Visual Studio opens each from
  `examples/HelloWorld`, `examples/DrawingInfo` and `examples/DrawRandom`. The Python tools are `Pythons\HelloWorld`
  (`PYHELLOWORLD` writes `Hello, World!`), `Pythons\DrawingInfo` (`PYINFO`, the same lines as `CSINFO`, its `Extents`
  line read over the channel) and `Pythons\DrawRandom` (`PYRANDOM`), in `examples\Pythons`. Delete a folder to remove
  its sample.

- **CHANGED.** `Plugins\DrawingInfo` is the C# source of its plugin, and the built `OpenCAD2D.Plugins.DrawingInfo.dll` is no
  longer in the app's `Plugins` folder; the project `examples/OpenCAD2D.Plugins.DrawingInfo` (a netstandard2.0 library, in
  `OpenCAD2D.slnx`) is the folder `examples/DrawingInfo`, a plugin folder that Visual Studio opens, and is no longer built
  with the solution. The command keeps its name, `GHDWGINFO`, and writes the same lines; the Python sample
  `Pythons\GH-DrawingInfo.py` is the folder `Pythons\DrawingInfo`, with `GHPYINFO` as before.

- **FIXED.** An SHX octant arc (shape code 10) read its radius byte as unsigned, where AutoCAD 2021 reads it as a signed
  byte: from 128 on the radius is negative and the arc is reflected through the pen. A quarter arc (start octant 0, two
  octants, counter-clockwise) with the byte 200 now ends at (+56, -56), as AutoCAD measures it, where it ended at (-200,
  +200); the byte 128 ends at (+128, -128) and 255 at (+1, -1), and their ink boxes, which AutoCAD's TEXTBOX gives as
  -11.598 -67.598 to 56 0 for the byte 200, are the same. A radius byte below 128 draws as before.
- **FIXED.** A .NET 8 plugin could fail with "AssemblyLoadContext is unloading or was already unloaded" when one of its
  commands first used a library of its folder after a garbage collection: the app held the plugin's collectible load
  context only weakly, so a collection began unloading it while the plugin still ran. The app now keeps every plugin's
  context until the plugin is unloaded. This was in 1.0.0 for a `.dll` plugin with a dependency it loads late.

- **FIXED.** Two or more drawings dropped on the window opened only one of them: selecting `app.dwg` and `cad.dwg`
  (about 4 MB each) in Explorer and dropping them on the DRAWINGS list opened the first of the drop and refused the
  other, the command line saying "Cannot open app.dwg yet: cad.dwg is still opening." The app opens one drawing at a
  time in the background and refused any other asked for meanwhile. A drawing asked for while another opens now waits
  ("app.dwg will open once cad.dwg is shown.") and opens when the one before it is shown, so every drawing of the drop
  opens as its own drawing, in order, the last shown. A file that cannot be read is said and the rest still open; one
  open already is shown in its turn; Esc stops the one opening and those that wait. The same holds for the Select File
  dialog (OPEN, Ctrl+O), which now lets several files be chosen, and for several files on the command line
  (`OpenCAD2D.exe a.dwg b.dwg`, or files dropped on the exe's icon), of which only the first was opened or handed to the
  running app. A drop on the drawing area of a window with a drawing open still inserts the first drawing, as before.

- **CHANGED.** The Settings tab of the ribbon has a button for every page of Global settings. It had Options,
  Appearance, Canvas, Shortcuts and Save and export; it now has Options, Appearance, Canvas, Units, Text and fonts,
  Folders, Security, Shortcuts and Save and export, in the order of the dialog's list, each opening the dialog on its
  page (Units and rounding, Text and fonts, Folder preference, Security were reachable only from the dialog's own list
  or `--dialog settings:`). The tooltip of each names the page in full.

- **FIXED.** Load/Unload Applications (APPLOAD) dropped an unloaded file of the `Lisps` or `Pythons` folder beside the
  app from the table once the window was closed: a table of 20 rows came back with 14, with the unticked Lisp and Python
  rows gone. Only an unloaded file from elsewhere was kept in the known list. The files of those folders are now kept
  there too, so an unticked row stays, with its commands, in a new window and after a restart, and ticking it loads it.
  Remove still refuses these rows, since they load at every start.

- **CHANGED.** The old name is gone where a user can see it. The window's title-bar name, when a host gives none, is
  `OpenCAD2D` (it was `GeometryHelper Drawing`); Paste Special names the source of copied objects `OpenCAD2D entities`; the
  PSOUT file's `%%Creator:` line says `OpenCAD2D PSOUT`; the plugin load contexts in a debugger or a crash dump are
  `OpenCAD2D plugin <name>`; the Plot and Lisp "Help" links open the guides at `nguyenthanguth.github.io/opencad2d/guides/`,
  not the old site; and the NuGet description of `OpenCAD2D.Wpf` says OpenCAD2D. The private clipboard formats are now
  `OpenCAD2D.Entities`, `OpenCAD2D.DesignCenter`, `OpenCAD2D.ToolPaletteTool` and `OpenCAD2D.Objects`, so objects copied in
  an older GeometryHelper build do not paste into this one, and the other way round. The built-in plotters, font, pattern
  and linetype files and sample template are renamed too (next entry).
- **CHANGED.** The last built-in names of the old product are OpenCAD2D's, and the old ones are still read. The plotters
  are `OpenCAD2D PDF`, `OpenCAD2D PNG` and `OpenCAD2D JPG` (the values of `CadPlotSettings.PdfDevice`, `PngDevice` and
  `JpgDevice`), and the PDF's Creator and Producer say `OpenCAD2D PDF`. A layout or page setup that names `GeometryHelper
  PDF`, `PNG` or `JPG` plots to the new device, a raster one on its size in pixels, and `UseDevice`, `DeviceName` and
  `-PLOT` take the old names; saving a drawing writes the new names into every layout and page setup that held an old one,
  and a printer's name as it was. The built-in font is titled `OpenCAD2D Simplex` (`CadFonts.BuiltInTitle`, the header of
  `ghsimplex.shx`, now 4 835 bytes, the Font Name list and the missing-font line); its file name `ghsimplex`, which drawings
  and settings store, is unchanged. The built-in sets are `OpenCAD2D.pat` and `OpenCAD2D.lin` (`CadPatternFile.BuiltInName`,
  `CadLinetypeFile.BuiltInName`, and the copies in `Hatches` and `Linetypes`); `GeometryHelper.pat` and `GeometryHelper.lin`,
  typed at `-LINETYPE` or given as a hatch's pattern file, still mean the built-in sets. The sample template is
  `OpenCAD2D-mm.dwt` (`CadTemplate.SampleFileName`), described as an "OpenCAD2D metric sample"; a Default template for QNEW
  saved as `GeometryHelper-mm.dwt` finds it, where no file of the old name is there. No public member is renamed; a plugin
  compiled against the old constants passes the old strings, which are read as the new ones.
- **CHANGED.** The application menu button at the top left of the window shows the OpenCAD2D mark (the white tile with the
  O and the C, as the icon frames below 24 px) in place of the letter G. Under the pointer, pressed, or while the menu is
  open, it has a 2 px ring of light blue around it, where it used to turn lighter blue.
- **FIXED.** Convert to Line in the hover menu of a polyline's arc-segment midpoint grip asked "Pick to convert to line
  segment:" and waited for a point; as in AutoCAD 2021 it now makes the segment straight at once (bulge 0, vertices
  unchanged, one undo step), for LWPOLYLINE and 2D POLYLINE alike. Convert to Arc still asks for the arc's midpoint, and
  Remove Vertex still acts at once.
- **FIXED.** A .dwg or .dxf opened from Explorer while OpenCAD2D runs opened a second window. It now opens in the running
  window as a new drawing, the window brought to the front, as AutoCAD 2021 does: the new start hands the file's full path
  to the running app on a pipe named `<AppName>.Open.<session>` and exits with 0 in 121 to 153 ms (six runs on the built
  exe). A drawing already open is shown; two opened at once, or one handed over while another opens or a dialog is up,
  wait and open one after the other. A start with no file, or one the running app does not answer within 4 s, still opens
  a window of its own. Nothing public changes.
- **FIXED.** `OpenCAD2D.exe --screenshot ... --plugin x.dll` (and a source plugin's folder) rewrote the user's `%AppData%\OpenCAD2D\settings.json`
  with default settings plus the application it remembered. A screenshot now keeps its settings, tool palettes, plot
  styles and LISP registry in a folder of its own, `%TEMP%\OpenCAD2D\ScreenshotSettings\<process id>`, and never reads
  or writes the user's.
- **CHANGED.** The setup carries what tools as folders need, and no longer the Python embedding: the C# compiler (Roslyn
  4.14.0, with System.Collections.Immutable and System.Reflection.Metadata 9.0.0 in place of the runtime's 8.0), the NuGet
  client (`NuGet.Protocol` 7.9.0 with its five libraries and `Newtonsoft.Json`: 7 files, 3 060 832 bytes), the wheels of
  pythonnet, clr_loader, cffi and pycparser in `python\wheels` (8 files, 1 273 451 bytes) and `THIRD-PARTY-NOTICES.md` beside
  the exe, with the notices of the NuGet client (Apache-2.0), `Newtonsoft.Json` and the four wheels; `Python.Runtime.dll`
  and `OpenCAD2D.Python.dll` (4 files with their `.pdb` and `.xml`, 567 453 bytes) are gone. The setup is 83 726 648 bytes
  (79.8 MB) in place of 79 946 201 (76.2 MB) before the compiler, 4.7 % more, and the install folder holds 311 files in
  place of 286, 12.1 MB more (setups built by `make-installer.ps1` at 3f059fb7 and at f7475ff2 with the notices added).
  Installed from a probe setup of the same files, the three sample plugins (`HELLOWORLD`, `GHDWGINFO`, `STAIRS`) compiled
  and ran in the installed app, and the installed Python wheels installed offline into a venv of Python 3.14, where the
  installed `opencad2d` package and both sample tools imported.
- **CHANGED.** PLUGINLOAD asks `Enter the path of a plugin (.dll, .csproj or its folder)`, and a path that is no plugin is
  refused with `... a plugin is a .dll, a .csproj, or the folder of one.`
- **CHANGED.** A plugin whose assembly states no version (0.0.0.0) is shown with none: `Loaded Stairs: STAIRS.` in place of
  `Loaded Stairs 0.0.0.0: STAIRS.`
- **CHANGED.** The app is built English only: the translations .NET ships of WPF and WinForms (13 folders, `cs`
  to `zh-Hant`, 16 MB) are no longer beside the exe, and the setup's install folder holds 286 files in place of 507.
- **CHANGED.** The icon of a drawing file (.dwg, .dxf) is the app's tile with its corner folded over like a page, in place
  of a tall page: at 16 pixels in Explorer the mark is now as large as the app's own.

## 1.0.0 (2026-11-23)

**BREAKING.** The CAD app of GeometryHelper is now OpenCAD2D, in a repository of its own. The history of its files came
along; the notes of its earlier changes are in GeometryHelper's `CHANGELOG.md` up to 13.12.0, under the names
`GeometryHelper.Cad`, `GeometryHelper.Cad.Wpf` and `GeometryHelper.Cad.App`.

- **Names.**
  - The libraries: `GeometryHelper.Cad` is the assembly `OpenCAD2D.Core` with the namespace `OpenCAD2D`, and
    `GeometryHelper.Cad.Wpf`, `.Cad.Python`, `.Cad.Remote` are `OpenCAD2D.Wpf`, `OpenCAD2D.Python`, `OpenCAD2D.Remote`
    (assembly and namespace). Class names are unchanged. A C# plugin references `OpenCAD2D.Core.dll` (and
    `OpenCAD2D.Wpf.dll` for UI) and writes `using OpenCAD2D;`.
  - The app is `OpenCAD2D.exe`, shown as OpenCAD2D in its title, Task Manager and Explorer.
- **Python.** The package is `opencad2d`: `from opencad2d.cad import command`. `from opencad2d import command` works
  too: the package hands out the names of `opencad2d.cad`. The variable that picks the runtime is `OPENCAD2D_RUNTIME`.
  The stubs of the .NET names are two packages, `GeometryHelper-stubs` and `OpenCAD2D-stubs`.
- **The user's files.**
  - Settings, plot styles, templates, tool palettes, the crash log, the plugin list and `filter.nfl` are kept in
    `%AppData%\OpenCAD2D`. The first start copies them from `%AppData%\GeometryHelper\Drawing` and
    `%AppData%\GeometryHelper\Dxf`, and leaves those folders as they were.
  - Running apps announce themselves in `%LocalAppData%\OpenCAD2D\Remote`, and the pipe of an app is
    `OpenCAD2D.<process id>`.
  - **FIXED.** Only a start that opens the window copies the old folders: `OpenCAD2D.exe --screenshot`, `--register`
    and `--unregister` leave `%AppData%\OpenCAD2D` alone. **NEW.** `CadAppHost.ShowsWindow(args)` tells which
    arguments open the window.
- **CHANGED.** A new icon, for the app and for a drawing file: on a white rounded tile, a blue O holds a C, and the C
  holds the letters AD. The docs site carries it as its logo.
- **Files in Explorer.** `.dxf` and `.dwg` files are associated through the ProgID `OpenCAD2D.Drawing`. Writing or
  removing the association takes out `GeometryHelper.Drawing`, so "Open with" lists the app once.
- **The core.** GeometryHelper (geometry, DXF, DWG) is used as `Lib\GeometryHelper.dll`, built from GeometryHelper's
  `6bb8136e`.
- **NEW.** Packages: the Python package `opencad2d` on PyPI (`pip install opencad2d`), and the API on nuget.org as
  `OpenCAD2D.Core` and `OpenCAD2D.Remote`, which depend on the `GeometryHelper` package of the version in `Lib`. The
  core's default fonts, hatch patterns, linetypes and template come with `OpenCAD2D.Core` and are copied beside the
  program that uses it. A published GitHub Release puts out the wheel and the packages together.
- **NEW.** A Windows installer, `OpenCAD2D-Setup-<version>.exe` (78 MB for 1.0.0), built by
  `tools\installer\make-installer.ps1` with Inno Setup 6 and by the workflow `publish-installer.yml`, which attaches it
  to a GitHub Release. It carries the .NET 8 runtime, so no .NET is needed on the machine; it installs for the current
  user with no administrator, into `%LocalAppData%\Programs\OpenCAD2D`, with a Start menu shortcut, a desktop shortcut
  (not ticked by default) and a ticked task that associates .dxf and .dwg files (`OpenCAD2D.exe --register`).
  Installing over a running app closes it first. Uninstalling removes only what the setup installed and takes the file
  association out where it names that install; the settings in `%AppData%\OpenCAD2D` and the files a user added to
  `Lisps`, `Pythons`, `Plugins` and `Fonts` stay. Not signed, so SmartScreen warns on the first run.
