# Progress

The work list of OpenCAD2D: the 2D CAD app that works like AutoCAD 2021, with AutoLISP, Python, plugins and Remote,
split out of the GeometryHelper repository (`D:\GitHub\GeometryHelper`) in November 2026.

- `[x]` done; `[ ]` to do; `(running)` an agent is on it now.
- The maintainer adds, removes or reorders items; the lead takes the next open item from the top, ticks it when it is
  merged, and writes here what it leaves behind.
- If work stops (a usage limit, a crash), the next session reads this file first and carries on from the first open
  item. Every step says how it is checked.
- Finished work is summarised under "Done" and then dropped. The full list, with every step, decision and number, is in
  the history: `git show 3e44ef92:PROGRESS.md` is the last long version (trimmed 2026-11-30), `cf1018c6` the one
  before, GeometryHelper `ddf1ff27` the one before the split.

## Open

- [x] System Variables window (SYSVDLG), the maintainer's request of 2026-11-30: DONE (feat/sysvdlg, two review rounds;
      design board SYSVDLG v235). Every variable with value, kind, kept in (Drawing / App / Not saved), read only and a
      description of our own; search, chips, Set through SETVAR's rules silently (sysvar reactors, no command reactors,
      one undo step for a drawing variable); live update; Manage tab button. Open 35-45 ms for 310 variables.
- [x] Text Window and command history selection (.reports/text-window): merged 2026-11-30 22:20.
- Resumed 2026-11-30 ~16:05 (weekly usage 81%; 2-3 agents at once; PROGRESS updated at each start and end):
  - review2/V1 MERGED 20:30 (full check green; Remote restart flake once, rerun green). V6 fixer can start.
  - review2/V6 e1929771 DONE by the fixer 22:10 (7 of 7 fixed, full check green, on main 092152a3); (running)
    review: fit to merge with 3 Low from the fix (restore after OwnPicture -> empty *D; refused edit leaves a layer;
    dimension with no *D block refuses all entmod) -> round 2 56097932, main merged 812f7667, full check green;
    MERGED 23:25. Left: a refused edit of a shared dimension leaves an empty orphan *D block in the table.
    Parked: zero-length DIMENSION via entmod (AutoCAD draws 0; we refuse); OwnPicture has no effect in entmod.
  - review2/V7 582085bb DONE by the fixer 21:50 (full check green but the Remote restart flake; on main 30790d82):
    review: fit to merge (docs narrowed by the leader); full check green on 58e77cb7 (main 092152a3); main 7bf49c4d
    merged again e77851d8 (CHANGELOG union), full check green; MERGED 23:50 over V6 (docs-only overlap: build and
    the LISP, system variable and history tests on the merged tree). Left for the V10
    fixer: tests for HPLAYER/ANGBASE Set with the box unchanged; angle/point boxes still rounded.
  - fix/text-window MERGED 22:20 as 7bf49c4d (full check green; python timeout and Remote flake rerun green).
  - review2/V9 1f4bee15 DONE by the fixer 22:45 (4 of 4, full check green, on main 7bf49c4d); review: fit to merge,
    Low: tail take-back rebuilds both history views (selection lost), HistoryAdded doc -> round 2 61e56afc
    (TryRemoveTail in place, 1000-call CMDECHO 0 routine 5.0 s -> ~3.8 s), full check green on main 7bf49c4d;
    MERGED 00:30 over V6+V7+V8 (CHANGELOG-only overlap: build, Wpf history/sysvar, LISP, Remote tests green).
    Left: window sync per PromptChanged still lays out the box per (command) in a CMDECHO 0 routine.
    Decided: a Recent Input item clicked at another prompt feeds nothing.
  - V9 review DONE 16:40: Medium 1 (CMDECHO 0 echoes shown, routine lines lost, SyncHistory early return), Low 3
    (REVCLOUD lengths written back, OpenDocument doc, Recent Input by position); .claude/tmp/review2/V9.md. Fixer
    after fix/text-window lands (same SyncHistory area).
  - V10 review DONE 20:11: Medium 2 (SYSVDLG Set with unedited box changes the value = already fixed on review2/V7;
    window open slows LISP loops ~40x, full Refresh per PromptChanged), Low 1 (Remote/MCP sets stale until
    activation); .claude/tmp/review2/V10.md. Fixer after review2/V7 lands (same file).
  - V11 review DONE 20:20: Low 3 (in-place MTEXT editor not counted as typed-in, focus jumps to canvas; closing one
    app overwrites settings another app saved; CleanScreenshotFolders deletes a live pid's folder after a day);
    R11 faults all still fixed; .claude/tmp/review2/V11.md.
  - V12 review DONE 20:45: Low 4 (publish reads live drawings while Remote edits; Sheet Set palette never unhooked;
    style preview renders twice; Python install can differ from approved list); R12 faults still fixed;
    .claude/tmp/review2/V12.md.
  - V13 review DONE 21:00: Medium 1 (MCP run_command on a file splits "Room 101" at a text prompt), Low 2
    (compare_drawings relative paths vs docs; reused pid hides an app restart); .claude/tmp/review2/V13.md.
  - V14 review DONE 21:15: Medium 1 (run_many workers die when the tool calls setting() at import), Low 4 (DrawRandom
    arc comment, python.md old namespaces, member count 19 548, pool outcome seconds 0); .claude/tmp/review2/V14.md.
  - V15 review DONE 21:30: Low 6 (1e400 tests only on net48 cannot fail; fixed pipe names "dcl"/"shot"; test temp
    folders leak; installer onlyifdoesntexist keeps old samples; MCP busy test fixed 1 s wait; Ctrl+C test never
    presses Ctrl+C); R15 faults still fixed; .claude/tmp/review2/V15.md.
  - V8 rest review DONE 21:45: Medium 1 (settings file that cannot be opened at start gets defaults written over it),
    Low 3 (ResolveLink \\?\ prefix, Standards chain angle seam, IsCancelled doc); .claude/tmp/review2/V8b.md. Still
    not reached: Display/, Styles/, Fonts/, Linetypes/, CadStandardRun rest, CadSpatial.Free, CadToolRun, CadPlugin.
  - review2/V8 935edd0d DONE by the fixer 23:05 (Remote Stop waits for client threads = restart flake fixed, settings
    not overwritten when unreadable, ResolveLink, chain seam, IsCancelled doc; finding 2 skipped; full check green, on
    main 092152a3); review: link test fails on 8.3 TEMP (CI), Stop freezes UI 2 s when a client is in Dispatch,
    held file drops the session's saves silently, CHANGELOG prefix -> round 2 1520047f (Stop waits only for threads
    in a pipe call, settings read retried 4x150 ms, link test path-independent), full check green on main 7bf49c4d;
    MERGED 00:10 over V6+V7 (docs-only overlap: build, Remote/settings/plugins/Wpf tests green). Left: no user note
    when a settings save is skipped; CadLaunchChannel has the same Stop pattern.
  - Review 2 reviews V1-V15 all done. Fixers left after the running ones: V9 (after text-window), V10 (after V7),
    V11, V12, V13, V14, V15.
  - review2/V5 review 23:40: not yet (Medium regression: -PLOT Window of another space mapped through the current
    viewport; Low: second-corner base, typed-then-@ turned by twist; WIP commit, no full check) -> round 3 5e862daa
    (WIP replaced), full check green on main 71ed4368; MERGED 00:50 over V7+V8+V9 (MainViewModel/CHANGELOG merged
    clean: build, plot/layout/output and history tests green).
  - review2/V10 8924e572 DONE by the fixer 01:40 (prompt-change Refresh posted once at Background: 300-LINE loop with
    the window 2934 -> 69 ms; editor sets refresh; Moving set; Attach refusal; V7 follow-up tests; full check green on
    main 680b0958); review: fit to merge; MERGED 02:00 over V9+V5+V12 (CHANGELOG-only overlap: build and sysvar,
    xref, V9, V12 Wpf tests green). Left: app-kept variables set over Remote raise no signal; IMAGEFRAME,
    XCLIPFRAME, WIPEOUTFRAME are recorded as TableChanged so the list misses them; old STA window tests never close.
  - review2/V11 22a7c428 DONE by the fixer 00:45 (3 of 3, full check green, on main 3c309c8e); review: Medium
    regression (close re-reads a file broken in the session -> defaults written over it), docs overclaim ->
    round 2 ca04700b (DidNotParse falls back to the in-memory copy, SettingsSaveFailed writes the whole copy at close,
    docs narrowed), full check green on main 9021341b; MERGED 02:15 over V12+V10 (CHANGELOG/app.md union: build,
    placement/settings/sysvar tests green).
    Left: SaveCommandUse / SettingsChanged still write the whole settings (a second running copy can lose changes).
  - review2/V12 bc696fc3 DONE by the fixer 01:20 (4 of 4, full check green, on main 9021341b); review: fit to merge
    (wording narrowed by the leader); MERGED 01:35 (main unchanged since the check; clean build). Left: ConfirmExit /
    AskSaveBeforeExit do not hold back while IsPublishing (log-off during a publish); no test pins pip --no-deps.
  - review2/V13 259e66ff DONE by the fixer 02:05 (3 of 3, full check green, on main ac2676fe); review: fit to merge
    after docs (one-line TEXT example works on a file only) -> docs round ced8125a, main ddc8d746 merged in (clean
    build, Mcp 433 green); MERGED 02:40.
    Left: -TEXT / -MTEXT not registered (check AutoCAD 2021 before adding); app feeds a whole line at any String
    prompt, scripts/MCP only where TakesSpaces.
  - review2/V14 07701efa DONE by the fixer 02:30 (5 of 5; guide numbers test added, PyStubs tests now load
    Rendering; full check green on main eb6da877); review: Medium regression (by-path tool import now inside the
    first item's timeout) + 2 Low docs -> round 2 7ff47277 (Lazy resolved once at worker start), full check green
    on main 8ccdee71; MERGED 04:35 (CHANGELOG union; build, PyStubs 77 green).
  - review2/V15 8432adbe DONE by the fixer 03:00 (6 of 6; full check green but one flake:
    SettingsFileNotOpenedTests.ASettingsFileHeldForAMomentAtLoad... got Point, rerun 3/3 green -> fixed 03:30: the
    holder is let go by a thread of its own at Highest after 100 ms, not a pool timer);
    DECIDED: installer writes the samples as they ship (onlyifdoesntexist dropped, docs say copy a sample to change
    it); review: fit to merge; MERGED 03:20 over V13 (CHANGELOG union: build, Mcp, Plugins, data link/settings,
    sysvar/Remote host tests green).
  - review2/V13 MERGED 02:40 as 8ccdee71.
  - fix/tiled-viewports 6cbc4472 DONE by the fixer 04:00 (items 2 and 3: tile switch kept the old pixel scale ->
    FitPending per switch; selection + plain grips in every tile; label [-][Top][2D Wireframe] in every tile; full
    check green on main 8ccdee71; 100k lines: tiles 10.4 -> 16 ms with 5000 selected); review: fit to merge;
    MERGED 04:20 over V15 (CHANGELOG-only overlap: build, tile/viewport/grip tests green). Left (Low): RENAME or
    -VPORTS Delete of a saved configuration zooms back to the tile's stale view (pre-existing); tiles may draw the
    old drawing's handles for one pass after a switch; Grips() sorts the whole selection per pass.
    Left: untiled model label still [-][Model] (AutoCAD says [Top]); tile grips are plain/cold only.
  - Item 1 designed 03:50: board ViewportConfigList.dc.html in the app UI artifact (v237), twelve pictures from the
    tile list in .claude/tmp/vpicons/gen.py (AutoCAD: Four: Right = large tile left, three narrow right).
    feat/vports-list MERGED 08:30 (round 2 f99b01da: redo keeps tile 5 current, ribbon items SIngle first, dialog
    left as it was; full check green on main ca4ee3dd). Earlier: 904f74d5 committed 03:11, python timeout, then
    review. 2026-12-01 07:35 the machine restarted (a Windows restart from the Start menu, not a crash): agents
    U1/U2 fixers resumed by message.
  - UI review U1 (Home tab) DONE 05:10: H1 (Zoom Extents types into the running command), M2 (Pan/ID/QuickCalc
    cancel the command; Multiple Points stops after one), L6; .claude/tmp/review-ui/U1.md. (running) fixer ui/U1 in
    .claude/worktrees/U1: DONE faed72df (main 232a47ca merged; H1, M1, M2, L1, L3, L5 fixed; L2 not reproduced; L4
    parked; L6 AutoCAD agrees; full check green) -> review: Medium (Multiple Points greyed after opening a drawing)
    + 5 Low -> round 2 2a2f3ed9 (4 fixed, MLEADER landing-prompt Esc left), full check green; MERGED 09:50.
    Left: View tab Quick Calculator and Navigate
    buttons still end the running command.
  - UI review U2 (Insert tab) DONE 05:20: M3 (frames drop-down sets IMAGEFRAME not FRAME; no CLIP; no ADJUST), L7;
    .claude/tmp/review-ui/U2.md. ui/U2 DONE 261f9dff (main 232a47ca merged; M1-M3, L1-L5 fixed, CLIP and ADJUST new,
    L6 skipped; full check green) -> (running) review. Earlier: paused, resumed after U1
    or vports-list lands (max 2 coders since the 2026-12-01 memory crash).
  - next: merge V14 and vports-list when green and reviewed; UI review U2-U10 (2-3 at once), then fixers.
- [x] Review 2 of the whole repository (the maintainer, 2026-11-30; V1-V15 all merged by 2026-12-01 04:35, leftovers noted per area above), after the System Variables window and the Text
      Window are merged. The same areas as the first review (R1-R15, see `git show 3e44ef92:PROGRESS.md`), each a
      read-only reviewer with .claude/gk/leader/review-brief.md writing .claude/tmp/review2/Vn.md, then a fixer per
      area for the confirmed faults (test red first, review of the fix, full check, merge), at most 4 agents at once:
      V1 Core command session, input, snaps, grips, selection; V2 draw and modify commands; V3 annotation (dimensions,
      leaders, text, tables, fields); V4 blocks, attributes, hatches, xrefs; V5 layers, layouts, views, plotting, PDF,
      sheet sets; V6 AutoLISP and DCL; V7 the document, undo, saves, system variables (with the new SYSVDLG engine);
      V8 the other Core folders (display, styles, fonts, settings, plugins, Remote server, Share, security); V9 Wpf
      MainViewModel; V10 Wpf other view models (with SystemVariablesViewModel); V11 Wpf Controls A-L; V12 Wpf
      Controls M-Z, DCL, themes, tools, the app, the start-up window; V13 Mcp, Remote client, Rendering; V14 Python
      (package, stubs, tools, examples); V15 tests, workflows, installer, docs, CLAUDE.md. Areas changed most since the
      first review get the closest look: plotting/PDF, blocks, undo, Recent Input, focus and window placement, splash.
- [x] Tiled model viewports (.reports/viewport-config, the maintainer 2026-11-30): items 2 and 3 merged 2026-12-01 04:20, item 1 (list with pictures, -VPORTS 4 Right/Left, ribbon items SIngle first as AutoCAD) merged 08:30. Left to the maintainer: the Viewports DIALOG Four: Right/Left against AutoCAD's own dialog (GUI):
      1. The View tab's Viewport Configuration list shows names only; AutoCAD 2021 shows a small picture of each layout
         and also has Four: Right and Four: Left (cad.png). Draw the twelve pictures in the app UI artifact, then the
         list with them and the two missing configurations (-VPORTS 4 Right/Left as AutoCAD). -> verify: the list
         rendered offscreen against the board; -VPORTS 4 R/L tiles as AutoCAD (accoreconsole).
      2. Objects selected in one tile show selected, with grips, in every tile, as AutoCAD (cad-select.png); the app
         shows them in the active tile only (app-select.png). -> verify: a window-free test that every tile draws the
         selection and grips; a look in the run copy.
      3. Clicking from tile to tile changes their zoom (image1.png -> image2.png): the active tile's label turns
         "[Model]" and the views move between tiles. Each tile must keep its own view (centre, height, direction) and
         label ([Top]) whichever is active, as AutoCAD. -> verify: a test that switching the active tile N times keeps
         every tile's view unchanged; the label text.
- [ ] Review of the user interface against AutoCAD 2021 (the maintainer 2026-11-30), after or beside Review 2: every
      control is tried, not only read — each item of the area runs its command from the control (window-free tests
      or an offscreen render where a window is needed; a short look in AutoCAD 2021's GUI where the behaviour is in
      doubt), and checks it does what AutoCAD's does, has the right state (enabled, checked, tooltip, icon), and is
      undone as one step. Findings to .claude/tmp/review-ui/Un.md, then fixers as in Review 2:
      U1 Home tab (Draw, Modify, Annotation, Layers, Block, Properties, Groups, Utilities, Clipboard, View);
      U2 Insert tab (Block, Block Definition, Reference, Import, Data, Linking, Location);
      U3 Annotate tab (Text, Dimensions, Leaders, Tables, Markup, Annotation Scaling);
      U4 Parametric, View and Manage tabs (constraints, viewports, named views, palettes, interface, customization,
         applications, CAD standards, SYSVDLG);
      U5 Output and Settings tabs (plot, publish, export, page setups, Global settings pages);
      U6 the application menu, Quick Access toolbar, file tabs and the start screen;
      U7 the status bar (each toggle and menu: grid, snap, ortho, polar, osnap, otrack, lineweight, transparency,
         annotation scale, workspace, units, quick properties, isolate, clean screen) and the command line (history,
         F2 Text Window, Recent Input, AutoComplete, options clicked);
      U8 palettes: Properties (every kind's rows and edits), Layers, Drawings, Tool Palettes, DesignCenter, Quick
         Properties, External References, Sheet Set Manager;
      U9 the canvas: right-click menus, grips and their menus, selection preview, the UCS icon, tiled viewports, the
         layout tabs, paper space and viewports (MSPACE/PSPACE, VPMAX), drag and drop;
      U10 dialogs not reached above (Layer manager, styles managers, Drafting Settings, Options-like windows,
         Find/Replace, Attribute managers, Hatch editor, MTEXT editor), each opened, every control tried.
- [ ] The next release carries the maximise button fix (3e44ef92) with the new work (the maintainer, 2026-11-30: no
      2.2.1 of its own).

## Left to the maintainer (checks that need a real desktop or the AutoCAD GUI)

- [ ] The 2.2.0 features in the run copy: the start-up window, typing a command right after the first NEW, the window
      reopening where it was closed (checked by the maintainer 2026-11-30, the maximise button fixed after), the
      maximise button showing Restore Down when maximised.
- [ ] The AutoCAD GUI checks: LAYERP with U and the Layer manager; the guessed prompts of SPELL, ATTIPEDIT,
      MLEADERALIGN Spacing/Distribute; DIMBREAK Auto breaks; filter.nfl; Ctrl cycling of grip modes; the Properties kind
      list order and its reset to All. Xrefs, REFEDIT, managers and hatch dialogs: GUI-only checks and small wording
      differences.
- [ ] The installer on a real desktop: the icon in the Start menu, on the setup and on a `.dxf` in Explorer;
      SmartScreen's warning on the unsigned setup; an upgrade over a running app as a standard user.
- [ ] A look at the ribbon on a real 125 % and 150 % desktop; PLOT to a real paper printer and the Windows print path.
- [ ] The run copy: a shortcut to `D:\OpenCAD2D-run\OpenCAD2D.exe`, `OpenCAD2D.exe --register` once for the
      `.dxf`/`.dwg` association, deleting `D:\GeometryHelper-run` when no longer wanted.

## Parked (taken up only on the maintainer's word; details in the long version and .claude/tmp/review)

- Tests: RemoteServerRestartTests failed once in the 2.2.0 release check ("The pipe OpenCAD2D.<pid>.again could not be
  made: Windows error 5" at CadRemotePipe.CreateOwn; three reruns and CI green; again 2026-11-30 in the SYSVDLG check, "again2", two reruns green: now a
  candidate for Review 2, V13/V15). DisplaySpeed20Tests.
  ARegenOfLinesOnThreeLayersInTurn_... sits at its limit on this machine (idle, 2026-11-30: 0.08 s against 0.07-0.08 s;
  3 of 5 runs alone failed).
- Layouts: a drawing that opens with Layout1 and Layout2 in accoreconsole gave Layout1 for `R Layout2 Foo; D Layout1;
  D Foo` where the rule gives Layout2; a name deleted twice with one delete undone and redone can be counted once too
  few.
- Plot: a Window< corner typed in the dynamic-input tooltip or built by FROM/M2P/.X is mapped like a pick; -EXPORT Pdf
  offers `<monochrome.ctb>` where AutoCAD offers `<>`.
- Fields: a mistyped variable in a field that already showed words keeps them (AutoCAD shows `$(GETVAR,??)`).
- Undo: REDO after a U that undid nothing should say "REDO must immediately follow the U or UNDO command." (transcripts
  t1, t8, p5 in .claude/tmp/q2acad).
- Blocks: an annotative dimension through -BLOCK with a base point off the origin is untested.
- Editing: the cursor's ortho in an isometric snap squares the point (CHANGE follows AutoCAD's oblique rule); LENGTHEN's
  first prompt lacks "or [Undo]"; FILLET Polyline on a closed polyline starts its ring at another vertex (same shape).
- Recent Input: UCS or world storage unmeasured; INPUTHISTORYMODE bits 1 and 8 not built; a point refused by its prompt
  is still kept; the first point of a two-point distance is not kept; the implied window at the Command prompt keeps no
  corner.
- Review 2 V2 leftovers: EXTEND of a fitted old-style polyline answers with the library's words; EXTEND of a 3D
  polyline is truly 3D where AutoCAD projects to the UCS; ROTATE/SCALE Reference angles ignore AUNITS; a few V2
  tests check little (XLINE Offset length, wipeout layer, LENGTHEN Total result, a heavy arc end).
- Review 2 V3/V4 leftovers: a table copied by BLOCK Retain in the world UCS still shares its *T picture (needs a
  GeometryHelper way to copy a table's picture; COPY then ROTATE of a table the same); UNGROUP All should ask
  "Explode 2 groups? [Yes/No] <N>:" (AutoCAD probe u3); the click order of a selection is not recorded.
- Publish: Copy Selected Sheets (a missing feature).
- Start-up window: a brief flash when a start hands its file to a running app; no per-plugin line.
- DIESEL and LISP numbers: $(*,1e99,1e99) is 1.00000000E+99 in AutoCAD, E+198 here; an overflow is 0.00000000E+99
  there, the error text here; 9999999999999998 is 1.00000000E+16 there; the 16-digit fixed form; rtos with a mode
  past 5.
- Tables: rows added after a linked block are not taken into a Sum ending at the block (as Insert Row).
- Repaint pump during a save (every request that changes a drawing already waits for the save).
- With numbers, no rule found: MLEDIT CJ pairs 148 of 2000 differ from AutoCAD, oblique tees 185 of 1000, tw33 6 of
  432; MTEXT flow direction 3, the column frame outline, wrap at exactly the column width; DWG/DXF spline normals off XY
  (best rule 88-92 %), R12 gradient meshes; tables' "going up" flow (ContentUp); core writer BackgroundFill or Height
  set after the columns.

## Done

- **S. The split from GeometryHelper** (2026-11-23): the CAD app, its libraries, tests and docs moved here with their
  history; the core used as `Lib\GeometryHelper.dll` (`tools\update-lib.ps1`); names `OpenCAD2D`, `opencad2d`; settings
  in `%AppData%\OpenCAD2D`; run copy `D:\OpenCAD2D-run`; the app icon; the Inno Setup installer with .NET and Python.
- **Asked for since the split** (2026-11-23 to 2026-11-26): ribbon and palettes polish, multi-functional grips, style
  previews, Applications window, Edit Reference panel, A12/A13; parked follow-ups P1-P9 and core C1-C3.
- **Part C, scripting**: AutoLISP L1-L9; Python PW1-PW7 (render, spatial queries, data preparation, measure, standards
  checker, snapshots, labelled renders, the MCP server with 137 tools, compare, sheets, parallel workers, synthetic
  drawings); C# source plugins CS1-CS5; tools as folders TF1-TF8; N1-N8 (styles of attribute definitions, MCP style
  tools, timing tests tagged, the maintainer's reports).
- **The website and Share** (2026-11-28): opencad2d.com live (its own repository and ROADMAP), Share with Google
  sign-in and review, SHAREDOWNLOAD in the app.
- **Review 2026-11-28/29** of the whole repository, R1-R15 (about 160 faults fixed), then the parked items P1-P6 and
  the plan Q1-Q4 of 2026-11-29 (each item checked against AutoCAD 2021; Recent Input and LENGTHEN in the GUI).
- **Requests of 2026-11-29**: the start-up window, the canvas keyboard after NEW, the main window remembered; the
  maximise button's Restore Down (2026-11-30, after 2.2.0).
- **Releases**: 2.0.0 (2026-11-26), 2.1.0 (2026-11-28), 2.1.1 (2026-11-29, the pip security fix), 2.2.0 (2026-11-30,
  with GeometryHelper 13.16.1): setup, PyPI and NuGet each. Install and uninstall checked in Windows Sandbox (32 of 32).
