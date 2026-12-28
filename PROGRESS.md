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

Running:

- [ ] (C54, in review) Dimensions after random sequences: 646 of 5 000 pictures unlike AutoCAD's (877 before C48; the aim is under 500): level words after
      STRETCH, the drawn centre of jogs, arc lengths under grips, ties of splined POLYLINEs; its speed is measured before it goes in.
- [ ] (C55, to be reviewed) Constraints: Esc stops a long solve, a value holds the point picked first, MIRROR with erase of one of two joined objects. Parked in it:
      DCALIGNED after two point fixes.
- [ ] Left by C52: `entmakex` of LAYOUT and VISUALSTYLE, dots of arcs in a plot, a get function inside `(command)` asks before the command's own prompt, `getpoint` after
      SCRIPT in one routine.
- [ ] (C53, review half done) A dead network share never holds the window; Esc in every long command (TXT2MTXT still to come); GCTANGENT of objects that do not touch
      (10 of 240 DWGs with an AUDIT error).
- [ ] (G45, review half done) Dynamic blocks: constraint values on an INSERT keep the parameter's base point (29 of 200 hung cases are silently wrong in main: to be refused
      where they cannot be had), flips of chains (Weld Symbols), the side after a distance of 0. Left: GCSMOOTH, MESH and LIGHT in a reshaped block.
- [ ] Left by G46: the second content of a cell in the DXF of a DWG older than 2010, boxes of sweeps along a helix or an open spline turned by odd angles and scaled.
- [ ] (G47, five tests red) Booleans of polygons: holes that touch the outline counted as holes, with no area changed; spirals searched in time.
- [ ] (G48, to be reviewed) Periodic splines as AutoCAD reads and writes them, hatches with open loops (11 of 1 684 differ), the DXF save of drawings opened from a DWG
      (48 of them 0.85 s, 0.04 s in 14.1.0).

To be measured in AutoCAD's window (no mouse or key is sent; the maintainer is told before):

- [ ] Grip locks: a third lock at DYNDIVIS 2, a locked field typed again, Length against Length change, a refused Enter's text and caret.
- [ ] Extension and Parallel with tracking under ORTHO; tracking under a one-shot snap; window or crossing by direction or by winding.
- [ ] A click at "ALL or AUto?" (a posted one is ignored by AutoCAD); the Viewports dialog's Four, Right and Left.

## Planned, not begun: the maintainer says when

- **OpenCAD2D.Mgd**: a C# tool written for AutoCAD runs here after its namespaces are changed (`Autodesk.AutoCAD` to `OpenCAD2D`) and it is built for .NET 8. One DLL and one package over
  OpenCAD2D.Core, which stays as it is; the whole 2D API before its first release, 3D left out. 34 bundles in seven phases, the first two to try calls that wait for the user and
  transactions. The plan is approved (2026-12-28) and kept by the lead; nobody begins it before the maintainer's word.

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
