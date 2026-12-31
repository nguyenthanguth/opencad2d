# Progress

The work list of OpenCAD2D: the 2D CAD app that works like AutoCAD 2021, with AutoLISP, Python, plugins and Remote,
split out of the GeometryHelper repository (`D:\GitHub\GeometryHelper`) in November 2026.

- `[x]` done; `[ ]` to do; `(running)` an agent is on it now. A bundle has a coder and then another agent's review, goes into an
  integration (`int169`) and from there, after the whole check, into main. C bundles are the app's, G bundles GeometryHelper's.
- The maintainer adds, removes or reorders items; the lead takes the next open item from the top, ticks it when it is
  merged, and writes here what it leaves behind.
- If work stops (a usage limit, a crash), the next session reads this file first and carries on from the first open item.
- Finished work is summed up under "Done". Every step, decision and number is in the history: `git show 54b563287:PROGRESS.md` is the
  last long version (242 of 261 items done; shortened 2026-12-28), `77911ee4` the one before (2026-12-14), then `3e44ef92` and
  `cf1018c6`, GeometryHelper `ddf1ff27` before the split.

## Open

Release 6.0.0 (int171), each bundle coded and then reviewed by another agent:

- [x] LT1: a click on a layout tab shows the layout; every such click was lost since 3.0.0 (told by the maintainer 2026-12-28).
- [x] C53: a dead network share no longer holds the window, Esc in EXPLODE, JOIN, PEDIT, TXT2MTXT and other long commands, GCTANGENT of objects that do not touch.
- [x] C54: dimensions after random edits, 577 of 5 000 pictures unlike AutoCAD's (735 before).
- [x] C55: Esc stops a constraint solve, a value holds the point picked first, MIRROR with erase.
- [x] C56: get functions inside `(command)`, the lines of a SCRIPT a routine runs, `entmake` of LAYOUT and VISUALSTYLE.
- [x] C57: constraints that turn a line with what is joined to it, edits of one of tied objects.
- [x] G45: constraint parameters of dynamic blocks, flips of chains.
- [x] G47: holes that touch the outline to within rounding are holes, a part hung on a sliver is kept only where it is wide enough.
- [x] G48: periodic splines and hatches with loose loops as AutoCAD.
- [x] G49: edits of a table are no longer lost in a DWG saved in its own version, second contents of cells, annotation taken off.
- [x] Checks of GeometryHelper 15.1.0 (26 505 tests, IfcConvert, TeklaConvert, benchmarks, docs) and the full check of OpenCAD2D 6.0.0.
- [x] GeometryHelper 15.1.0 released on 2026-12-29 at 00:07 and OpenCAD2D 6.0.0 at 01:07; 6.0.0 installed on the maintainer's machine at 01:18 (4.1.0 before), the settings kept.

Left by the bundles of 6.0.0:

- [x] C60: Dimensions after random sequences: 488 of 5 000 pictures unlike AutoCAD's (577 before; the aim was under 500). Ties to polylines drawn as one.
- [x] C58, and G52 (a tied spline, block or xline saved as DXF or DWG): Constraints: STRETCH of tied and tangent sets, chains with a GCFIX in them, two lines joined at their starts with a value picked from the second's end; an elliptical arc is written without its ends (one AUDIT error).
- [x] C58: Programs: a number `command` gives at a point prompt is a direct distance in AutoCAD; `grread` in a SCRIPT; the table beside a drawing in the Plot dialog's list, to be measured in the window.
- [x] C59: JOIN and PEDIT Join of many objects no longer grow with the square (20 000 in 133 s, now 1.1; a mesh of 20 200 lines 19 s, now 1.9); FIND, CHPROP, MATCHPROP, COPYCLIP and WBLOCK hear Esc (the last two after 2 to 2.7 s of 100 000 objects: C61 goes on).
- [x] C59: shares that are slow or silent: some fifty more file reads asked first, warnings in Remote, MCP and Python where a file fell back.
- [x] G51: Dynamic blocks: of 1 382 values set on an INSERT 1 055 are as AutoCAD (694 before), 5 differ (53 before), the rest is refused in words; Bind of a reshaped block, GCSMOOTH, MESH and LIGHT in one.
- [x] G51: Tables: a row or column put into one with attributes in a cell loses the doubled edges in a DWG; hidden cells of merged ranges come out with an empty value.
- [x] (G50 and C61: 11 ms now) `UndoStepCostTests.TwentyEdits...`: 20 edits in 200 000 objects take 40 to 45 ms on this machine, the limit is 40.
- [x] G50: boxes of sweeps turned by odd angles and scaled: no way found in five rounds, left for good and said in the guide.
- [x] G50 and C61: Periodic splines: the save 6 ms for 184, grips, STRETCH and SPLINEDIT as AutoCAD.
- [x] G53: The library: constrained objects moved with their drawing (one tied object moved alone keeps its tie in a DWG only, as in AutoCAD), words of MTEXT with heights and TrueType fractions, a stop in the last long copies; the slower INSERT did not show again.
- [x] G54: tables read by the cell after a write, 500 regions united in under a second (30 to 39 before), erased records brought back.
- [x] (G55, G56, G57, G59 and G60, the draw order of what is brought back, smoothed meshes) The library: what tools set and it could not (page setups, views, multileaders, margins of tables); a switch for the app's own solver; heights of rows, erased objects written.
- [x] C70: that library in the app: seams of closed splines, TRIM and EXTEND at fitted edges as AutoCAD (124 of 124 cases, 73 before; 112 of 112 more, 80 before), an object moved out of the plane of its constraints loses them.
- [x] C69: dots of points and of hatches are one pixel on the screen, as AutoCAD's; pasted layers drawn by their look.
- [x] C71: small things of the window: the magnifier of the style preview, the preview of table styles moved, the red frame of a refused field, the Viewports dialog in a layout.
- [x] C72: the run without AutoCAD's fonts measures as CI's machine does; length and angle shown at the prompts of tools.
- [x] C73: a table of 2 000 rows is first drawn in 1.5 s (44 before) and drawn again in 0.9 (1.6); VPORTS and 62 other commands ask prompts of a script or a program; MVIEW's named views keep target and twist.
- [x] C75: named views give a viewport their UCS, clip and layers as AutoCAD; 1 000 drawings of a tool on the screen in 1 to 6 ms a frame (8 to 10); words of the dimension sample.
- [x] C76: U to the very start with AutoLISP between, XCLIP's Invert on xrefs, variables set by dialogs told to tools, each once.
- [x] C77: PUBLISH opens one drawing after another (each of a long list was held to the end, some 100 MB a big drawing).
- [x] C78: a viewport made by a named view is locked as AutoCAD locks it, the ribbon's view box, the last overlaps of the dimension sample.
- [x] GeometryHelper 15.2.0 released on 2026-12-30 at 14:20 and OpenCAD2D 7.0.0 at 15:41, with the NuGet package OpenCAD2D.Mgd for the first time; 7.0.0 installed on the maintainer's machine at 15:50 (6.0.0 before), the settings kept.
- [x] C79: an inverted clip that AutoCAD sees as one, variables set at a command's prompt told to tools, REDO's order in the header.
- [x] C80: each tile of the Model tab keeps its own direction, UCS, snap and grid; the other names typed with a space; two running apps keep each other's lists.
- [x] G61: the library, 15.2.0: annotative hatches in R12, layers of group filters, letters past U+FFFF.
- [x] M35: tools tried in the app's real window, before OpenCAD2D.Mgd is offered.
- [x] C74: AutoCAD keeps every constraint of 1 200 files of ours (it dropped some from 14 of 800); an edit no longer moves constrained lines that are tied to nothing edited; 126 of 200 random drawings follow a MOVE as AutoCAD's (112 before).
- [x] G58: tables copied with their formulas and fields; tables of R2004 copied into newer drawings keep their words.
- [x] C63: System variables that programs use and were missing: USERS1 to USERS5, PICKBOX, AUTOSNAP; INSBASE keeps no Z.
- [x] C64: FILLET and other commands given names of entities by a program, ties of dimensions through PEDIT Join, BREAK and TRIM, U of PEDIT Multiple.
- [x] C62: Small things the last reviews saw: BREAK of a closed old polyline, JOIN of a mixed selection, SPLINEDIT Add, words of radii after STRETCH, a coincidence with an elliptical arc's end.
- [x] G50: booleans of polygons with holes that touch the outline by more than rounding: no answer that bends no side; the guide says how to move the corner first. Spirals stay as they are.

W1, reviewed: measured in AutoCAD's window and done so here (the red frame of a refused field and the Viewports dialog in a layout wait for their design):

- [x] Grip locks: a third lock at DYNDIVIS 2, a locked field typed again, Length against Length change, a refused Enter's text and caret.
- [x] Extension and Parallel with tracking under ORTHO; tracking under a one-shot snap; window or crossing by direction or by winding.
- [x] A click at "ALL or AUto?" (a posted one is ignored by AutoCAD); the Viewports dialog's Four, Right and Left.

## Feedback of 2026-12-30 (the maintainer, on 7.0.0)

- [x] C81, version 7.0.1: LAYERP after LAYISO took 3.3 s in the window on a drawing of 38,712 entities and takes 0.15 (LAYUNISO, LAYON, U and the layer box in the same way): the list of before the layers were hidden is kept. The first pick after U 450 ms, now 2 to 25.

Asked for by the maintainer on 2026-12-31, what 7.0.1 left slow:

- [x] G63: a state of the undo list is read back 2 to 4 times as fast (0.65 to 0.25 s on one of his drawings), a layer found by handle at once, half the memory (GeometryHelper 15.2.1).
- [x] C83: U and REDO of a layer change in 0.07 to 0.14 s on his drawing (0.8 to 2.0 before), of other changes in half the time or less; links of the site in any language in Download from Share.
- [x] C82: LAYON of a layer inside blocks draws what is new to see, not each reference whole (1.4 to 1.8 s became 0.34 to 0.53 on a drawing of 309,134 entities, layers off 0.02 to 0.2 where they took up to 6 s).
- [x] C84: a layer that is off hides what lies on it, not the whole reference, as AutoCAD 2021 (found by C82's review; frozen hides all of it); dimensions and tables by their blocks alike. LAYISO stays quick: 25 to 56 ms on three of his drawings. Left, with AutoCAD's answers in the reviews: the plot colour of ByBlock content on an off layer (7 there), a leader with an arrowhead block of its own on an off layer, layer 0 frozen under an INSERT on Defpoints.
- [x] C85: the first frame after a U on very large drawings, looked into, nothing changed: U of a MOVE on a drawing of 801 MB takes 1.2 s with its frame where 7.0.1 took 2.8 (the frame alone 15 ms before, 335 now, for .NET collects its memory there), U of a layer's colour 0.3 s where it took 2.9. The slower figures told before came from the probe's own limit of memory.

## Feedback of 2026-12-29 (the maintainer; notes and pictures in `.reports/feedback-2026-12-29`), first

Given by the maintainer at 16:10.

- [x] C68, a drawing of his: some hatches at the top left are drawn here and not in AutoCAD 2021.
- [x] C65, points in dimensions (`dim`): AutoCAD shows the definition points of a dimension as dots while the Point Style is another (PDMODE 35 in his drawing); here they take the
  Point Style.
  - [x] Measure in AutoCAD how far PDMODE and PDSIZE reach: a POINT in model and paper space, in a dimension's `*D` block, on Defpoints outside one, in a plain, a nested and a dynamic block, in an xref,
    in tables and leaders, exploded, while a grip is dragged, and in a plot. Write the table into `docs/presenter/display.md`.
  - [x] Draw each as measured on the canvas, in PDF and pictures, in `CadRender` and the Viewer; picking, Node snap and extents follow what is drawn. A test for each row of the table.
- [x] C66, the preview of the styles and the window by drag (`dim-style`, `drag`):
  - [x] The preview of Modify Dimension Style can be moved: a drag of the left or the wheel button moves the sample, a click without a drag still goes to the field of the part, the wheel zooms at the
    pointer, a double click or Fit shows all, a new value keeps the view. One control serves the dimension and the multileader styles, so all four windows get it.
  - [x] Window selection method "Both - Automatic detection" (PICKDRAG 2): a press begins as click and click and turns into press and drag only when the button is held for a short time. Today the
    distance alone decides, no time is measured. Measure AutoCAD's time and distance first; tests with a clock of their own, for a window, a crossing and a lasso, PICKDRAG 0 and 1 unchanged.
- [x] C67, the ribbon's Settings tab and the DRAWINGS panel (`ribbon`, `ui-panel`), designed in the Design artifact first:
  - [x] Settings: one button for each tab of Options, by the same names and in the same order (Files, Display, Open and Save, Plot and Publish, System, User Preferences, Drafting, Selection, Profiles,
    OpenCAD2D), and beside them the windows people look for by name (Units, Text Style, Shortcuts, Security).
  - [x] DRAWINGS (the maintainer agreed 2026-12-29): closed in a new profile and after the update, the drawing area gets its width; the file tabs serve the open drawings. The panel stays one click away (View, `DRAWINGS`) for what
    the tabs cannot do: the other files of the folder and the buttons plugins add. Taking it out for good would be BREAKING for plugins (`FileListButtons`), so it stays.

## OpenCAD2D.Mgd, begun on the maintainer's word of 2026-12-29

A C# tool written for AutoCAD runs here after its namespaces are changed (`Autodesk.AutoCAD` to `OpenCAD2D`) and it is built for .NET 8. One DLL and one package over OpenCAD2D.Core, which stays as it is; the whole
2D API before its first release, 3D left out. 34 bundles in seven phases, kept by the lead; its release waits for the maintainer's word.

- [x] Phase 0: [x] M01 calls that wait for the user and NETLOAD; [x] M02 transactions, object ids and drawings open in the background; [x] gate 0: ten tools give AutoCAD 2021's drawing and transcript; [x] the join reviewed, six changes of the ground.
- [x] Phase 1, the base: [x] M03 every enum (336), the generator, the comparison of names; [x] M05 points, vectors, matrices, planes and lists; [x] M04 Runtime and Colors, joined with the others; [x] M06 the curves of Geometry; [x] M06B what was left of Geometry.
- [x] Phase 2, the drawing: [x] M07 objects, entities and the drawing, [x] M08 curves, [x] M09 texts, blocks and attributes, [x] M10 layers, layouts and viewports; [x] the speed of all of them (read at twice the library's time, the aim is 1.2); [x] M12 hatches, regions and images; [x] M11 dimensions and leaders, [x] M14 copies between drawings and xrefs; [x] M13 tables; [x] M15 constraints, arrays, multilines.
- [x] Phase 3, the application: [x] M17 selection (70 of 94 commands want it); [x] M16 the other questions, UCS, commands run by a tool; [x] M18 documents, dialogs and events; [x] M19 loading, LISP functions, .bundle folders. Tried in the app's real window by M35, the seven points of dialogs among it.
- [x] Phase 4, the conversion of a tool: [x] M20 the converter, its engine and command line (its dialog after a design); [x] M21 the guide from AutoCAD, samples, F5, tests without a window, the package prepared.
- [x] Phase 5, windows and cursor: [x] M22 jigs, [x] M26 ribbon tabs and buttons, also in the app's own tabs; [x] M28 dialogs, right-click menu, status bar; [x] M27 split buttons, combos, contextual tabs; [x] M23 transient graphics and overrules that draw; [x] M25 palettes; [x] M24 the other overrules, grips of tools, what follows the cursor.
- [x] Phase 6, the deeper parts: [x] M30 plotting; [x] M29 events of objects, the drawing and layouts; [x] M31 layer filters, clips and publishing; [x] M34 the last names of tables and what stands for COM, with the library of G57 to G59 in the app; [x] M32 the menus and ribbon of a tool's .cuix; M33 left out (no tool looked at uses it).

## Parked (left out, the maintainer 2026-12-28: not taken up, also when the open list is empty, unless he asks)

- TRIM and EXTEND with very big blocks, after three rounds (branches fix3/pfr1 and GeometryHelper fix/ghpg1 kept).
- Plot style overrides of a drawing with named styles saved from a viewport (AutoCAD's console lists only Normal); feedback GH-05 and GH-14.
- Canvas draw of dashed items (C22, measured again); COPYCLIP and PASTECLIP events raised by analogy (window); boards to bring in line (RibbonSettings, colour box);
  OLE Text Size and Convert (need the OLE server).
- Editing: the cursor's ortho in an isometric snap squares the point (CHANGE follows AutoCAD's oblique rule).
- Recent Input: UCS or world storage unmeasured; INPUTHISTORYMODE bits 1 and 8 not built; a point refused by its prompt
  is still kept; the first point of a two-point distance is not kept; the implied window at the Command prompt keeps no
  corner.
- Start-up window: a brief flash when a start hands its file to a running app; no per-plugin line.
- Repaint pump during a save (every request that changes a drawing already waits for the save).
- With numbers, no rule found: MLEDIT corner joints and oblique tees (cases gone, measured anew in C23); MTEXT flow direction 3; R12 gradient meshes.
- Old window tests of Review 2 (V7, V10) never close their window.

## Done

- **int178, version 7.1.0** (2027-01-01): what 7.0.1 left slow: G63 (GeometryHelper 15.2.1), C82, C83, C84, C85. Left: on a drawing of 801 MB the frame after U of a MOVE waits 0.3 s for .NET's memory, and switching off
  a layer with one very large block takes 0.08 s for 0.02, for more is shown.
  F3INT178 (a3e83f068), every step green at the first run: Unit 35 206 of 35 207 (one skipped), timing 353 of 353, Wpf 7 094 of 7 096 (two skipped), Python 1 951 twice, Mcp 1 217, Remote 628,
  Plugins 193 + 142, Mgd 2 175 (as many with the fonts hidden), Converter 196, PyStubs 77, Viewer 78 twice; hidden fonts 35 195 of 35 205 (ten skipped), csharpier clean.
- **int177, version 7.0.1** (2026-12-30): C81, layers shown again, told by the maintainer on 7.0.0 the same day. Left: LAYON of a layer inside blocks draws each reference whole (1.6 to 1.9 s on a drawing of 309 134
  entities), U and LAYUNISO as commands (0.2 to 1.3 s, the library reads and writes the whole state), LAYERP with a tool's overrule registered.
  F3INT177 (8fa387385): Unit 35 082 of 35 083 (one skipped), timing 351 of 351, Wpf 7 093 of 7 096 (two skipped; one limit of memory set anew, for a page takes less now), Python 1 951 twice, Mcp 1 217,
  Remote 628, Plugins 193 + 142, Mgd 2 174 (as many with the fonts hidden), Converter 196, PyStubs 77, Viewer 78 twice; hidden fonts 35 070 of 35 081 (ten skipped; the test of many threads that ran out of
  time in int175 did so again, green 31 times by itself), csharpier clean.
- **int176, version 7.0.0** (2026-12-30): the plan of OpenCAD2D.Mgd is done, M33 and the COM objects left out: M21 the guide, samples, F5 and the package, M24 overrules, M31 publishing, M32 menus of a CUIX, M34 the
  last names, M35 tools in the app's real window. C75 to C80: named views, U to the very start, PUBLISH within the memory, clips as AutoCAD, each tile's own settings. The library 15.2.0 (G60, G61). The setup of 6.0.0
  loaded no C# source plugin: cured, and the publish checks the versions its programs share.
  F3INT176 (030c181da): Unit 35 058 of 35 059 (one skipped; hidden fonts 35 047 of 35 057, none red), timing 348 of 348, Wpf 7 093 of 7 095 (two skipped), Python 1 951 twice, Mcp 1 217, Remote 628,
  Plugins 193 + 142, Mgd 2 174 (as many with the fonts hidden), Converter 196, PyStubs 77, Viewer 78 twice, csharpier clean.
- **int173** (2026-12-29): the maintainer's feedback of the day, reviewed: C65 points on Defpoints are dots, C66 press and drag after a hold as measured in AutoCAD and the preview of the styles moved, C67 the Settings
  tab after Options' tabs and the Drawings list closed by default (a drawing in a folder of 2 000 files opens in 0.17 s with the list shown, 3.5 before), C68 annotative objects with no scale hidden as AutoCAD hides them
  (343 of 4 064 in ten real drawings, none hidden that AutoCAD shows). C62 joins, breaks, SPLINEDIT and constrained elliptical arcs, C63 system variables. OpenCAD2D.Mgd: M07 to M12, M14, M16 to M19, the speed of its
  wrappers, the converter's second part (8 of 13 projects of real tools build, 3 before).
  F3INT173 (b47f99296): Unit 34 407 of 34 408 (hidden fonts 34 404, none red), Wpf 6 952 of 6 954 (two skipped, none red), Python 1 931 twice, Mcp 1 197,
  Remote 627, Plugins 189 + 142, Mgd 1 387, Converter 195, PyStubs 77, Viewer 74 twice; timing 332 of 335 under load: two of the three green three times alone, 250 edits
  red now and then, in turns with main as fast (least of five runs 184 to 201 ms, main 167 to 256). GeometryHelper stays 0cf2ddf8 here; its main 1f5d6004 (G52, G53): 26 688 of 26 690.
- **int171, release 6.0.0** (2026-12-29): a click on a layout tab shows the layout (lost since 3.0.0). C53 dead network shares, Esc in long commands, GCTANGENT. C54 dimensions (577 of 5 000 unlike AutoCAD's, 735 before). C55 and C57
  constraints: Esc, values, MIRROR, lines turned with their chain, edits of one of tied objects. C56 get functions inside `(command)`, scripts of routines, LAYOUT and VISUALSTYLE by `entmake`. GeometryHelper 15.1.0, released, with G45, G48, G49 and G47: dynamic
  blocks, periodic splines, hatches with loose loops, lost edits of tables in a DWG, annotation taken off. F3INT171: Unit 33 912 of 33 913 (hidden fonts 33 909, none red), Wpf 6 836 of
  6 838 (two skipped), Python 1 929 twice, Mcp 1 197, Remote 626, Plugins 189 + 142, PyStubs 77, Viewer 74 twice; timing 331 of 332: 20 edits in 200 000 objects 40.3 ms, the limit 40, as slow with the library
  before (40.6 to 42.1 ms, now 41.5 to 45.1, in turns). GeometryHelper 0ef978c7: 26 505 of 26 507, IfcConvert 389, TeklaConvert 126 three times.
- **int170** (2026-12-28): C52 selection, programs and lists as AutoCAD (undo of picks, LASTPOINT, `ssnamex`, `command-s`, a .ctb beside the drawing), a new drawing's
  multiline style and materials. GeometryHelper 1fa78b00 with G46: columns of annotative MTEXT, titles of tables through a DWG. F3INT170: Unit 33,197 of 33,198 (hidden fonts 33,194, none red), Wpf 6,820 of
  6,824, its two red ones read the corner of a window from LASTPOINT, which AutoCAD leaves alone, and are turned (32 of 32 of their classes), Python 1,929 twice,
  Mcp 1,194, Remote 622, Plugins 189 + 142, PyStubs 77, Viewer 74 twice, timing 331 of 331.
- **int169** (2026-12-28): C46 and C51 constraints (large figures as the dense step moves them, BREAK, TRIM, FILLET, three-point angles). C47 plots and exports
  stopped part way. C48 dimensions, ties of polylines drawn as one. C49 superscripts and subscripts, the hovered object's outline. C50 hook lines of
  leaders in DWGs of 5.1.0, leaders tied through EXPLODE and INSERT *. GeometryHelper 6d590d53 (15.1.0, not released): booleans of polygons that filled a
  notch, grew or lost a hole without a word, also in the released 15.0.0. F3INT169: Unit 33,135 of 33,136 (hidden fonts 33,132, none red), Wpf
  6,819 of 6,822, Python 1,926 twice, Mcp 1,194, Remote 622, Plugins 189 + 142, PyStubs 77, Viewer 74 twice; timing 325 of 331 under load, five of the
  six green alone twice, the frame after an erase green once of two and level with int168 in turns (5.1 and 4.9 ms).
- **2026-12-15 to 2026-12-28** (int54 to int168): the audits of commands, speed, AutoCAD, UI and preview; constraints, tables, regions, solids, HELIX, the Block
  Editor, CAD standards, recovery of damaged files, long work stopped by Esc. Releases 4.0.0 to 5.1.0. In full: `git show 54b563287:PROGRESS.md`.
- **2026-11-23 to 2026-12-14**: the split from GeometryHelper, AutoLISP, Python, plugins, the MCP server, Remote, the website and Share, the review of the whole
  repository. Releases 2.0.0 to 3.3.1. In full: `git show 77911ee4:PROGRESS.md`.
