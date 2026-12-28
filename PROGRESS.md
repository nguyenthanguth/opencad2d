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
- [ ] (running) Release of GeometryHelper 15.1.0 on NuGet, then of OpenCAD2D 6.0.0, then installed on the maintainer's machine.

Left by the bundles of 6.0.0:

- [ ] Dimensions after random sequences: 577 of 5 000 pictures unlike AutoCAD's (arc lengths 219, jogs 106, radii 80, angles 67, diameters 63, the rest 42); the aim is under 500. Ties to polylines drawn as one.
- [ ] Constraints: STRETCH of tied and tangent sets, chains with a GCFIX in them, two lines joined at their starts with a value picked from the second's end; an elliptical arc is written without its ends (one AUDIT error).
- [ ] Programs: a number `command` gives at a point prompt is a direct distance in AutoCAD; `grread` in a SCRIPT; the table beside a drawing in the Plot dialog's list, to be measured in the window.
- [ ] JOIN and PEDIT Join of many objects grow with the square (20 000 in 133 s): a grid in the library's `JoinEntities`. FIND, DATAEXTRACTION, SAVEAS and EXPORT of 100 000 objects timed, and Esc in them.
- [ ] Shares: a slow one that is alive, a mapped drive, a wrong server; what Remote and MCP say where a template, a linetype file or a reference falls back.
- [ ] Dynamic blocks: 13 values set in the block itself and two on an INSERT silently wrong (a polyline segment in line with a moving side), Bind of a reshaped block, GCSMOOTH, MESH and LIGHT in one.
- [ ] Tables: a row or column put into one with attributes in a cell loses the doubled edges in a DWG; hidden cells of merged ranges come out with an empty value.
- [ ] `UndoStepCostTests.TwentyEdits...`: 20 edits in 200 000 objects take 40 to 45 ms on this machine, with the library before too; the limit is 40: the cost found and brought down, or the limit set right.
- [ ] Boxes of sweeps along a helix or an open spline turned by odd angles and scaled.
- [ ] Periodic splines: grips (one moved breaks the seam), the copy of the whole file at a DXF save (100 000 lines and one such spline 160 ms, 3.8 before), a Remote client's periodic spline of fit points.
- [ ] Booleans of polygons: holes that touch the outline with a gap under the tolerance but over rounding stay folded; spirals searched in time.

To be measured in AutoCAD's window (no mouse or key is sent; the maintainer is told before):

- [ ] Grip locks: a third lock at DYNDIVIS 2, a locked field typed again, Length against Length change, a refused Enter's text and caret.
- [ ] Extension and Parallel with tracking under ORTHO; tracking under a one-shot snap; window or crossing by direction or by winding.
- [ ] A click at "ALL or AUto?" (a posted one is ignored by AutoCAD); the Viewports dialog's Four, Right and Left.

## OpenCAD2D.Mgd, begun on the maintainer's word of 2026-12-29

A C# tool written for AutoCAD runs here after its namespaces are changed (`Autodesk.AutoCAD` to `OpenCAD2D`) and it is built for .NET 8. One DLL and one package over OpenCAD2D.Core, which stays as it is; the whole
2D API before its first release, 3D left out. 34 bundles in seven phases, kept by the lead; its release waits for the maintainer's word.

- [ ] Phase 0, the two hardest things tried first: M01 calls that wait for the user, M02 transactions, object ids and drawings open in the background.
- [ ] Phase 1, the base: M03 generator, comparison of the names and enums, M04 Runtime and Colors, M05 and M06 Geometry.
- [ ] Phase 2, the drawing: M07 to M15.
- [ ] Phase 3, the application: M16 to M19.
- [ ] Phase 4, the conversion of a tool: M20, M21.
- [ ] Phase 5, windows and cursor: M22 to M28.
- [ ] Phase 6, the deeper parts: M29 to M34.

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
