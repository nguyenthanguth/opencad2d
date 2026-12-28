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

- [ ] (C54) Dimensions after random sequences: 735 of 5 000 pictures unlike AutoCAD's (877 before C48; the aim is under 500): level words under
      DIMTMOVE 0, jogs, arc lengths under grips, ties of splined POLYLINEs.
- [ ] (C55) Constraints: Esc stops a long solve, which side a value moves, MIRROR with erase of one of two joined objects, STRETCH beside a GCFIX in a
      chain of 500 in 1.1 s. Parked in it: DCALIGNED after two point fixes.
- [ ] (C52, in review) Selection, programs and lists as AutoCAD: undo of picks, `ssnamex`, `command-s`, a new drawing's multiline style; then MTEXT with
      indents on both sides (24 of 150 random ones wrap otherwise). Left by it: `entmakex` of LAYOUT and VISUALSTYLE, dots of arcs in a plot.
- [ ] (C53) A dead network share never holds the window; Esc in every long command, also while handles are added to an old drawing; GCTANGENT of objects
      that do not touch.
- [ ] (G45, in review) Dynamic blocks: constraint values (of 200 cases 162 as AutoCAD, 28 refused, none wrong), flips of chains (Weld Symbols), which side is
      kept after a distance of 0. Left: GCSMOOTH, MESH and LIGHT in a reshaped block.
- [ ] (G46, in review) Columns of annotative MTEXT, a table's title through a DWG, boxes of sweeps turned and scaled, rich cells of a DWG before 2010 in a DXF.
- [ ] (G47) Booleans of polygons: holes that touch the outline counted as holes; spirals searched in time.
- [ ] (G48) The DXF save as fast as before the hidden true colours, hatches with open loops, periodic splines as AutoCAD reads them.

To be measured in AutoCAD's window (no mouse or key is sent; the maintainer is told before):

- [ ] Grip locks: a third lock at DYNDIVIS 2, a locked field typed again, Length against Length change, a refused Enter's text and caret.
- [ ] Extension and Parallel with tracking under ORTHO; tracking under a one-shot snap; window or crossing by direction or by winding.
- [ ] A click at "ALL or AUto?" (a posted one is ignored by AutoCAD); the Viewports dialog's Four, Right and Left.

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
