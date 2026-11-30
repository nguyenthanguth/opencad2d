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
- [ ] (running) Text Window and command history selection (.reports/text-window): fix/text-window, round 3.
- [ ] Review 2 of the whole repository (the maintainer, 2026-11-30), after the System Variables window and the Text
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
