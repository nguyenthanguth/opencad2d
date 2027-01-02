# Progress

The work list of OpenCAD2D: the 2D CAD app that works like AutoCAD 2021, with AutoLISP, Python, plugins and Remote,
split out of the GeometryHelper repository (`D:\GitHub\GeometryHelper`) in November 2026.

- `[x]` done; `[ ]` to do; `(running)` an agent is on it now. A bundle has a coder and then another agent's review, goes
  into an integration (the next is `int180`) and from there, after the whole check, into main. C bundles are the app's,
  G bundles GeometryHelper's; the next free numbers are C101, G64 and int180.
- The maintainer adds, removes or reorders items; the lead takes the next open item from the top, ticks it when it is
  merged, and writes here what it leaves behind.
- If work stops (a usage limit, a crash), the next session reads this file first and carries on from the first open item.
- Finished work is summed up under "Done". Every step, decision and number is in the history:
  `git show b846f6e17:PROGRESS.md` is the last long version (shortened 2027-01-01), then `54b563287` (2026-12-28),
  `77911ee4` (2026-12-14), `3e44ef92` and `cf1018c6`, GeometryHelper `ddf1ff27` before the split.

## Open

Nothing. The maintainer adds the next items here.

## Left by finished work (small, known, no bundle yet)

- The nine translations were made and read a second time with AI: a native draughtsman should read them. The words in doubt stand at
  the end of `.claude/tmp/c98/<tag>/questions.md`, the words kept short for want of room in `.claude/tmp/c99cut/stay-short.tsv`.
- Languages, small (C99, C100): in Russian the last column of Layer Properties lacks 6 pixels and "Единица:" in Attach stands
  against its value; the "After" box of Paragraph is cut by a few pixels in Spanish and Russian; Yes, No, Default and snap names in
  LIST and STATUS stay English; one word for on and off serves nouns of both genders in Spanish, French and Portuguese.
- The contextual ribbon tabs (Hatch, Table Cell, Image, PDF, Block Editor, Array) scroll sideways where they are wider than the window; to scale and collapse as the main tabs do, each needs its groups written as `RibbonPanel` in a `RibbonStrip` (six files, some 2 500 lines). Found in C99.
- A drawing of 801 MB: the frame after U of a MOVE waits 0.3 s for .NET's memory (C85); switching off a layer with one
  very large block takes 0.08 s, 0.02 before, for more is shown (C84).
- Layers off, unlike AutoCAD (C84): ByBlock content on an off layer plots in colour 7 there; a leader with an arrowhead
  block of its own on an off layer; layer 0 frozen under an INSERT on Defpoints; snap and NCOPY of a dimension or table
  inside a block on an off layer; FIND and the plain texts of an INSERT that is off.
- Constraints: 126 of 200 random drawings follow a MOVE as AutoCAD's (C74). Dimensions: 488 of 5 000 random pictures are
  unlike AutoCAD's (C60).
- OpenCAD2D.Mgd: M33 and the COM objects are left out, no tool looked at uses them.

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

- **8.0.0** (2027-01-02, int179): the app, its setup and its command line in ten languages (en, zh-CN, es, pt-BR, fr, de, ja, ko,
  ru, vi), changed while it runs; programs and drawings read English as before (C86 to C100). The release is compiled ahead. TRIM by
  a fence, HATCH beside a dense MINSERT, black words of check boxes and of Purge. The website says so too.
- **7.1.0** (2027-01-01, int178, GeometryHelper 15.2.1): U and REDO of layers and layers inside blocks quick, a layer that
  is off hides only what lies on it, as AutoCAD 2021 (C82 to C85, G63). On the maintainer's machine.
- **7.0.1** (2026-12-30, int177): LAYERP after LAYISO 3.3 s, now 0.15 (C81).
- **7.0.0** (2026-12-30, int172 to int176, GeometryHelper 15.2.0): OpenCAD2D.Mgd, the package that runs AutoCAD's C# tools
  here (M01 to M35), the maintainer's feedback of 2026-12-29 (C65 to C68), C58 to C80, G50 to G62.
- **6.0.0** (2026-12-29, int169 to int171, GeometryHelper 15.1.0): layout tabs by a click, dead network shares, Esc in long
  commands, constraints, dimensions, dynamic blocks, tables (LT1, C46 to C57, G45 to G49).
- **2026-12-15 to 2026-12-28** (int54 to int168): the audits of commands, speed, AutoCAD, UI and preview; constraints,
  tables, regions, solids, HELIX, the Block Editor, CAD standards, recovery of damaged files, long work stopped by Esc.
  Releases 4.0.0 to 5.1.0. In full: `git show 54b563287:PROGRESS.md`.
- **2026-11-23 to 2026-12-14**: the split from GeometryHelper, AutoLISP, Python, plugins, the MCP server, Remote, the
  website and Share, the review of the whole repository. Releases 2.0.0 to 3.3.1. In full:
  `git show 77911ee4:PROGRESS.md`.

The last whole check, F3INT178 (a3e83f068), every step green at the first run: Unit 35 206 of 35 207 (one skipped),
timing 353 of 353, Wpf 7 094 of 7 096 (two skipped), Python 1 951 twice, Mcp 1 217, Remote 628, Plugins 193 + 142,
Mgd 2 175 twice, Converter 196, PyStubs 77, Viewer 78 twice, hidden fonts 35 195 of 35 205 (ten skipped).
