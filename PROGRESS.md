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

- 2026-12-14 batch (restart-prompt-2026-12-13; plan .claude/tmp/lead/plan-2026-12-14.md; int46 from main 49e51a25):
  - [x] fl1 flaky Wpf tests: LaunchChannel dispose race fixed in code, keyboard-state tests run alone (guard test), bounded waits, full check Wpf with --blame-hang-timeout 10m (int46).
  - [x] upd2 real install probe of the update path: all steps passed, no fix (.reports/upd2/REPORT.md).
  - [x] ghm1 GeometryHelper Mediums (GH 339feb6e): G1-13, G1-07, GH-20 (Join), GH-06, DWG-07, DWG-33 fixed; GH-29 already fixed; G1-02 kept as AutoCAD's R12 (no group 3). Parked: other GH-20 sites, R12 DIMBLK name cleaner.
  - [x] ev3 events (int46): document events + BeginQuit veto + Idle (Plugin API 1.9), variables commands change (EV-1b, 29 watched), table records and block contents in object events (EV-2b).
  - [x] om1 OpenCAD2D Mediums (int46): CMD-05/06 not real (AutoCAD measured, pinned); O7-13, O8-36 complex linetype text with the upright flag (GH ghm2), O8-22/14/21/23/24/30/32/33, update setup tidy. CMD-20 left (GUI tracking).
  - [x] ghm2 GeometryHelper: group 74 bit 8 upright kept, LIN U= (GH f9ff3808).
  - [x] doc1 the offline help works from file:// (sidebar, navbar, search, highlighting; checked in headless Edge in the installer build).
  - [x] ev7 event log with numbers: Remote GetEvents, MCP get_events (145 tools), Python App.events.
  - [x] par2 dashed objects laid out as AutoCAD 2021 (centred, ends drawn on, continuous under one pattern, closed curves squeezed, PLINEGEN, closed polyline from its second vertex).
  - [x] par3 layout viewports lay dashes and linetype texts out at their pattern length (PSLTSCALE); draw of 20 000 dashed lines 49 -> 60 ms (accuracy first).
  - [x] fl2 Share concurrent-install test timeout (test only).
  - [x] ev5 deep clone/insert/wblock/xref events and LISP reactions in AutoCAD 2021 GUI order (acad.exe probe), undo reactor, editor input events.
  - F3INT46C ALL GREEN (unit 23634, wpf 5381, plugins 174+135, remote 528, pystubs 77, mcp 922, python 1899 x2). Wpf suite now ~33 min alone: fullcheck wpf limit 60 min.
  - Parked: viewport GAS text z-order; vector plot (SVG/EPS) of viewports keeps start-at-0 dashes; dot-first and odd patterns; CMD-20; COPYCLIP/PASTECLIP events by analogy; ole2 (OLE Text Size/Convert, write-back) needs a design.
  - [x] opt5 Options leftovers vs design (int47): one Example line, colour rows with swatch + Select Color..., alias columns, choice widths tested.
  - [x] GeometryHelper 13.21.0 on NuGet; OpenCAD2D 3.3.0 from int47 (F3INT47A all green: unit 23634, wpf 5389, plugins 174+135, remote 528, pystubs 77, mcp 922, python 1899 x2).
  - [x] ghole2 + ole2a OLE write-back (GH 13.22.0 SetEmbeddedDocument; CadOleWatch, one undo step, waits while a command runs): OpenCAD2D 3.3.1 (F3INT48A green but GripStretch timing under load, alone green; pystubs count fixed). OLE Text Size/Convert parked (need the OLE server).

- 2026-12-13 campaign (the maintainer: "do everything", .reports/AcDbText, .reports/NewTasks; plan
  .claude/tmp/lead/plan-2026-12-13.md; int44 from main d4ff75f7):
  - [x] txt1: justified TEXT/ATTDEF/ATTRIB saved with group 10 = 11, so AutoCAD showed them shifted (the field report's
        "72/73 dropped" was wrong); baseline start worked out on every make/edit path, ATTDEF by its tag (int44).
  - [x] clip1: paste objects copied in AutoCAD (AutoCAD.r22 record + temp DWG), checked on the real clipboard of
        AutoCAD 2021 with the maintainer's leave (int44).
  - [x] opt1: OPTIONS as AutoCAD 2021's tabbed Options, package 1 of 4 (frame, Files, Profiles, Security Options,
        Command Aliases and Keys) (int44); design boards "Options (AutoCAD 2021 style)", audit .reports/options/AUDIT.md.
  - [x] r2 canvas speed (dots into the pixels, float-box band prefilter, pictures weigh in bands) (int44, after the
        first main merge).
  - [x] opt2: Display, Open and Save, Plot and Publish tabs + Drawing Window Colors, Plot Style Table Settings
        (LAYOUTCREATEVIEWPORT 1, XDWGFADECTL 50 as AutoCAD 2021) (int44).
  - [x] opt3: System, User Preferences, Drafting, Selection tabs + Hidden Messages, Right-Click, Field Update, Grip
        Colors; opt4: OpenCAD2D tab leftovers, docs sweep (int44).
  - [x] par1: REDO after a U that took nothing, FILLET/CHAMFER closed ring start (int44); UNGROUP All, DIESEL numbers,
        Reference angles already matched AutoCAD; LENGTHEN prompt same headless; -EXPORT monochrome default and the
        mistyped-field variable left (a PDF default decision; needs AutoCAD's variable list); layout delete order needs
        the GUI.
  - [x] db3: dynamic blocks kept in attached mode (G4), AutoLISP dynamic block properties (G6), AutoCAD 2021 GUI check
        (G9) (int44).
  - [x] upd: check for updates, download, verify SHA-256, install and relaunch (the maintainer's request); design
        boards "Updates" (int44). [x] real install probe passed 2026-12-14 (upd2).
  - [x] Gemini audit of GeometryHelper and OpenCAD2D (the maintainer's request): 300 findings, Claude verified the
        Highs -> .reports/feedback-2026-12-13/FEEDBACK.md. All 12 real Highs fixed: GH ghfix1 (GeometryHelper 13.20.0,
        released), fb1 and fb2 (int44); Mediums CMD-16, WPF-11, O7-12 in fb3 (int44). Other Mediums parked.
  - [x] H4 offline help in the installer, F1 falls back to it (int44); MCP page renamed OpenCAD2D.Mcp.Readme.md.
  - [x] release 3.2.0 (GeometryHelper 13.20.0 first, on NuGet 2026-12-13; OpenCAD2D 3.2.0 from int45).
  - [x] events rows EV-1b/2b/3/5/6/7 and the Medium audit rows done 2026-12-14 (batch above); OLE rows parked.
  - Flaky under load (passed alone 5/5, test unchanged): LaunchChannelTests.DisposeWithAnIdleClientAndReclaimRepeatedly
    (a thread still alive at the check) and RibbonAnnotatePanelsTests FIND (27/27 alone); one wpf full run hung silent
    after 4 min (F3INT45A, exit 124), the rerun with --blame-hang finished in 24 min with no hang.
  - Fixed on the side: AutoCAD 2021 crashed at start because Gemini sandbox runs had written nested .agy-parallel paths
    into 8 profile values (memory acad-profile-sandbox-paths).
  - Parked from this campaign: normal -Z TEXT with no fonts measured in world, annotative ATTDEF tag alignment per scale
    (needs a core API), mipmap-nearest pictures (19-41% pixels change: quality call for the maintainer), opt1 dead public
    flags (IsSecurityPage, IsShortcutsPage, IsTextAndFontsPage, IsFolderPreferencePage, Intro, CategoryCommand).

- Canvas speed (the maintainer, 2026-12-06: full authority to the lead). The GPU spike (.reports/gpu1/REPORT.md) showed
  Skia GPU slower than the CPU (the time is the managed walk over the items, not raster), so the GPU plan was dropped
  at the maintainer's word; the spike branch spike/gpu1 is kept for reference only. Speed work instead:
  - [x] R1 banded multi-threaded scene drawing + R3 BigDrawing hatches (merged int25).
  - [x] R2 cut the per-frame managed walk (fix3/r2, int44, 2026-12-13; .reports/r2/REPORT.md).

- REVIEW BY GEMINI (the maintainer, 2026-12-03): five review streams (speed, commands, ui, api, robustness), reports in
  .reports/gemini/review-<area>/REPORT.md, each verified by a Claude reviewer (VERIFY.md) before any fix.
  - [x] commands: DONE (audit1 2026-12-05: every item fixed and pinned by a test; CMD-12 MATCHPROP and CMD-19 BREAK wait on the AutoCAD GUI) VERIFIED (12 real, 8 partly, 1 needs a GUI check; AutoCAD probed in accoreconsole). Fix packages, no
    shared source file: P-A draw/viewports (CMD-02 PLINE arc bulge 1.6e16 on CLose, 05 LASTPOINT after U and LINE Enter
    continue, 08 MVIEW/VPORTS in MSPACE, 17 VPCLIP locked layer, 20 CIRCLE Ttr polylines); P-B selection (CMD-01 ALL
    takes objects on frozen layers, 04 'ZOOM Object empties the outer selection); P-C edit/zoom (CMD-14 UNDO Back
    "cancel" undoes all, 13 ZOOM in a viewport options, 12 MATCHPROP after a GUI check); P-D modify (CMD-03 OFFSET M after
    U, 09 PEDIT M Join U, 10 STRETCH W box, 15 LENGTHEN angle range); P-E annotation/arrays (CMD-11 DIMLINEAR select
    polyline/circle/arc, 16 "or or" prompts and Key point, 18 TEXT MC and height 0); P-F named objects (CMD-06
    -OVERKILL Ignore keywords, 07 -PURGE Regapps, 21 LAYOUT names with spaces and -LAYER ?). Decision for the
    maintainer: arrays following ARRAYASSOCIATIVITY.
  - [x] robustness: DONE (audit1 2026-12-05: every item fixed and pinned by a test; R12 installer the maintainer's) VERIFIED (R2 HIGH: Mcp.exe registers no code pages, Korean/Vietnamese text of an R2000-R2004 DXF/DWG
    read and saved garbled; R1 a failed save over a read-only or held file loses the older .bak; R6 sheet set lock with a
    non-ASCII user name; R7 xref relative path between UNC servers/shares; R4 DRAWINGRECOVERY finds nothing after a crash
    (4A untitled drawings not autosaved: maintainer's decision); R3 PNG chunk length overflow; R5 cancelled
    PrepareDisplay keeps a partial display list; R8-R13 partly real, low). Packages P1 CadDrawingFile, P2 Mcp Program,
    P3 image/sheet-set lock/xref paths, P4 DisplayBuilder, P5 recovery, P6-P8 optional; installer (R12) maintainer's.
  - [x] api: DONE (audit1 2026-12-05: every item fixed and pinned by a test) VERIFIED, nothing serious (all LOW; Gemini's PLUG-1 "path traversal" runs only after the plugin is trusted;
    LISP-1 autoload and LISP-2 match AutoCAD 2021, no fix). Packages: P-plugins (PLUG-1 cache folder containment check,
    PLUG-2 a trusted folder itself counts as trusted), P-mcp (MCP-1 set_properties blank linetype, MCP-2 open/new_drawing
    descriptions when attached, MCP-3 set_draw_order reference case, MCP-4 describe_kinds lists complete + test),
    P-python optional (PY-1 add_text/add_mtext justify and rotation, keyword only).
  - [x] ui: DONE (audit1 2026-12-05: every item fixed and pinned by a test) VERIFIED (UI-01 HIGH: DelegateCommand ignores InvalidateRequerySuggested, so DesignCenter Back, the first
    Visibility State and Paragraph Add/Modify/Remove stay grey; UI-02 closing the last drawing during BEDIT leaves the
    Block Editor tab and the Parameters palette on the closed drawing; UI-03 caches keep the last closed drawing (not
    growing); UI-04 status bar clipped with many layouts; UI-05 six NoResize dialogs taller than 1080p at 150 %; UI-08
    user shortcuts for F3/F7-F11/Ctrl+Z/Y/S/O/N/Delete ignored; UI-09 QAT Undo always on; UI-10 Plot Preview monitor;
    UI-12 tooltips on disabled combos/checkboxes; UI-14 automation names; UI-06/11/13 not real; UI-07 known U7 L5).
    Packages UI-A CanExecute (decide: RaiseCanExecuteChanged per view model vs RequerySuggested in DelegateCommand),
    UI-B closing the last drawing, UI-C workspace shell (design first for UI-04), UI-D dialogs (design first for UI-05).
  - [x] speed: DONE (audit1 2026-12-05: every item fixed and pinned by a test; SPD-06 kept as decided, not worth it) VERIFIED (none HIGH: SPD-02 FindGrips copies+sorts the whole selection, 192 ms at 1M after every
    redraw; SPD-03 a dash effect per item per render, 45-80 ms per 100k; SPD-05 highlight VisibleItems 177 ms / 46 MB at
    1M; SPD-08 PDF hyperlinks 0.38 s and 568 MB per page with a viewport over 1M items; SPD-09 DWG save holds ~2.4 GB for
    an 801 MB-as-text drawing; SPD-11 the 30 s spare keeps a closed document; SPD-04 DisplayBuilder keeps 19 MB; SPD-01,
    06, 07, 10, 12 low). Packages F1 canvas/renderer, F2 PDF+spatial, F3 CadDocument.Editing, F4 into robustness P4,
    F5 DWG save (GeometryHelper, L).
- PLAN FIX-1 (from the five verified reviews; Gemini codes, a reviewer reviews each branch, full check, merge).
  DECIDED (the maintainer, 2026-12-03): UI-01 fixed per view model (RaiseCanExecuteChanged) with a guard test, not in
  DelegateCommand; untitled drawings get autosave as AutoCAD (wave 3); ARRAYASSOCIATIVITY later. Wave 1 STARTED.
  - FIX-1 leftovers (C-A): ClipPolygon (Viewports.cs:278-486) and HATCH draW (HatchKeywords.cs:96-310) are near-copies (arc/line mode, Undo, Close, Length, PlineArc, NoArc): make one routine; Ttr/_tan do not take old-style DxfPolyline2d; unmeasured in AutoCAD: LINE Enter after a PLINE arc, a point/negative/zero at "Length of line:".
  - FIX-1 leftovers to do later: C-B (1) probe AutoCAD: MOVE, pick A, type (ssget), pick B, Enter - does MOVE take A+B? (our LispAnswer drops a selection set; SelectionSessionFixTests.cs:215 pins A only); (2) CadCommands.cs:408 comment on the !IsNested guard is wrong and untested; (3) app.md:504-512 transparent section lacks the 'ZOOM Object refusal; (4) no test for Esc during (ssget) at MOVE's prompt.
  - FIX-1 leftovers (C-E review): ARRAYEDIT ignores Key point and misspells its keyword Expresson (CadCommands.ArrayEdit.cs:244, 282); DIMREASSOCIATE Select object takes only a line (CadCommands.DimensionAssociate.cs:106); TEXT height `abc` refusal worded unlike AutoCAD; TEXT does not remember the last justification as AutoCAD does.
  - FIX-1 leftovers (C-F review): CMD-21 LAYOUT names with spaces CLOSED as not real (AutoCAD .scr ends the name at the space; the n_lay result was a stdin artefact; StringPromptSpacesTests.cs:84 pins it); PURGE dialog Find Non-Purgeable Items has no Regapps reasons (CadCommands.PurgeDialog.cs); LISP entmake of a VERTEX drops its -3 XDATA and entmakex of an XRECORD with -3 says bad DXF group (check AutoCAD first).
  - FIX-1 leftover (C-F round 3): -PURGE Regapps in AutoCAD lists `A-B` before `A B` (Windows CompareString), unlike -LAYER ?; ours uses the -LAYER ? order for both (NamedObjectsFixTests notes it). C-F reviewed MERGE at 2eb92d00.
  - Wave 2 status 2026-12-03: MERGED fix2/int (R-B, C-C, C-D), fix2/int2 (XCLIP + GeometryHelper 13.17.2, S-A, C-E, C-F), fix2/int3 (R-C, U-B, remote Stop, S-B, R-D, S-C), fix2/int4 (XCLIP highlight speed, A-B, perf P1 OSnap, P6 ghost), fix2/int5 (perf P3 one-XREF MOVE, P5 first pick), fix2/int6 (User Arrow...; perf P2 dense dot hatches), fix2/int7 (GeometryHelper 3ace15e3 with perf P4 save after an INSERT edit 518 -> 36 ms; perf P8 ghost culled to the view; perf P9 snaps on a clipped XREF match AutoCAD) and fix2/int8 (perf P7 what an XCLIP hides is not built: ps001 REGEN 3.5 s -> 0.6 s, open 5.5 s / 4.1 GB -> 3.0 s / 0.87 GB; perf P10 Intersection snap on many parallel lines 315 -> 3 ms at 45 degrees; perf P11 INS on the hidden clip frame at XCLIPFRAME 0 as AutoCAD; F2INT8B green). Wave 2 and the PS-001 perf packages complete. fix2/int9 merged: perf P12 ghost ring groups no longer span two strips (tallest group 17 041 -> 3 040 mm; F2INT9 green). GeometryHelper version bump + NuGet at the next release. Flaky under load only (green alone): SystemVariableAndGripWindowTests.AGripClicked_AsksStretch_AClickStretchesIt_AndSpaceGoesOnToMoveWhoseGhostFollows, CanvasRoundTwoTests.ASelectedViewportShowsItsFourCornersAndMiddleAndDraggingACornerResizesItsFrame, StylePreviewViewModelTests.ARedrawPerKeystroke_IsTimedAndStaysFast (89.9 ms under load, 4.6 ms alone, limit 60), GeometryHelper DxfSpeed30Tests.ADwgOfSixteenThousandBlocks (ratio 7.0 vs 6 under load). Leftovers (parked): R-D one folder by two spellings (8.3/UNC) listed twice, offline share waits on the UI thread; P9: AutoCAD (osnap) answers points far outside the aperture, an exact endpoint tie picks the other end, clipped PDF underlay snaps not probed; P10: a dense 45-degree dash lattice snaps up to 0.7 ms slower; drag ghost of a clipped XREF: AutoCAD cuts crossing items (unverified).
  - PERF PS-001 (Gemini REPORT.md, VERIFIED in .reports/gemini/perf-ps001/VERIFY.md with packages P1-P7; P1 OSnap and P6 ghost RUNNING; P2 dot tint after xclip-speed, P3 one-XREF patch after r-c, P4 GeometryHelper GrowNow after xclip, P5 PickIndex, P7 clip culling last): P1 OSnap Intersection O(N^2) with a yield allocation per pair (246 ms-86 s per mouse move; ObjectSnap.cs:1874-1963); P2 renderer: VisibleItems cull, highlight tiny path, clip grouping (fix2/xclip-speed RUNNING), dash effect cache, RingsPath reuse, DrawCircle for circles, single-threaded RenderScene; P3 DOTS/AR-SAND hatch Spacings draws 0.69-6.96 M dots a frame; P4 build keeps 91% of XREF items outside their XCLIP (6.0 s / 4.1 GB open+regen) and breaks DisplayLook sharing; P5 MOVE/UNDO of one XREF rebuilds all 10 (4.5 s / 3.9 GB, DisplayBuilder.Read dirty spread); P6 undo snapshot after one INSERT edit 1.17 s / 1.43 GB (GeometryHelper DxfFile.GrowNow); P7 drag ghost 1.15 M paths for one XREF; P8 PickIndex first ByHandle 64-160 ms, rebuild 150-195 ms after small edits, bins by Bounds.
  - FIX-1 leftovers (U-B review): the Block Authoring Palettes window stays open on the start screen and after BCLOSE (only BAUTHORPALETTECLOSE closes it); Show() skips SyncTableCell when a closed drawing hands over to another open one (untested).
  - Wave 1 (parallel, disjoint files): C-A draw/viewports (CMD-02, 05, 08, 17, 20); C-B selection (CMD-01, 04);
    R-A MCP code pages + .bak on a failed save (R2, R1); U-A CanExecute (UI-01); S-A canvas/renderer (SPD-02, 03, 05,
    01, grid buffer); A-A MCP tools (MCP-1..4).
  - Wave 2: C-C edit/zoom (CMD-14, 13); C-D modify (CMD-03, 09, 10, 15); C-E annotation/arrays (CMD-11, 16, 18 TEXT);
    C-F named objects (CMD-06, 07, 21); R-B image/sheet-set lock/UNC xref (R3, R6, R7); R-C DisplayBuilder (R5, SPD-04);
    R-D recovery after a crash (R4B); U-B closing the last drawing (UI-02, 03); S-B PDF links + spatial pages (SPD-08,
    07); S-C undo spare/snapshot + SaveCopy (SPD-11, 09 SaveCopy); A-B plugins (PLUG-1, 2).
  - Wave 3, after a design or a decision: U-C workspace shell and U-D dialogs (design first: UI-04, 05, 07, 08, 09, 10,
    12, 14); R4A autosave of untitled drawings; ARRAYASSOCIATIVITY; DWG save memory (SPD-09, GeometryHelper); installer
    (R12); MATCHPROP and BREAK after a GUI check of AutoCAD (CMD-12, 19); optional R6-R13 leftovers, PY-1, tests (SPD-12).
  - Wave 3 STARTED 2026-12-04 (the maintainer: decide everything left myself and finish it): fix3/r4a (R4A autosave of
    untitled drawings + recovery at start, Gemini other1) and fix3/l1 (ARRAYEDIT Key point/Expression, DIMREASSOCIATE
    objects, TEXT height wording + last justification, PURGE dialog Regapps reasons, Gemini G4) RUNNING; fix3/l2
    (C-A ClipPolygon/HATCH draW one routine, C-B leftovers, U-B palette, LISP -3 XDATA; Gemini 1997flowersshopp) RUNNING; next fix3/spd09 (GeometryHelper DWG
    save without the text copy), ARRAYASSOCIATIVITY, U-C/U-D after a design, the UI review U1-U10, H4.
  - Wave 3 MERGED fix3/int (r4a autosave of untitled drawings + recovery at start; l1 ARRAYEDIT Key point/Expression,
    DIMREASSOCIATE objects, TEXT, PURGE Regapps; F3INT green: unit 17522, wpf 4257, python 1783 x2). Reviewed MERGE,
    for the next integration: hatch0, l2, dim12 (GH fix3/dim12), arrassoc. Rounds 2 running: u12ad, u12b; spd09 in review.
  - Wave 3 MERGED fix3/int7: misc10 (EXTEND of a RAY; closed polyline/XLINE/CIRCLE refusals in AutoCAD's words; a RAY
    miss says `Object does not intersect an edge.`), misc11 (PUBLISH plots a Display layout by its saved view, -EXPORT
    All layouts default `<drawing-Layout.pdf>`, `Invalid Window Area` on Model), misc12 (dimension text prompts default
    to the measurement; DIM two origins measures at the cursor), misc13 (DIMLINEAR Rotated tests). F3INT7 green: unit
    17977 (3 timing tests green alone), wpf 4385, mcp 692, remote 400, python 1789 x2; misc13 after: ~Dim 1363.
  - Wave 3 MERGED fix3/int8 (GeometryHelper 70f69307): ghload (PDF definitions under AutoCAD's ACAD_PDFDEFINITIONS,
    unloaded PDF/image state saved, unloaded xref images hidden), ghpdf2 (old ACAD_PDFUNDERLAYS moved on read), misc14
    (UCSICON viewport 1 in one undo step, index-free IsModified), misc18 (IsModified with reused handles), misc15 and
    misc17 (ROTATE/SCALE Reference remember and restart as AutoCAD, grip Scale), misc16 (DIMANGULAR Quadrant arc
    point, dimension options lines), ghdimt (dimension 51/53 under MIRROR/EXPLODE), ghspl (EXTEND open SPLINE),
    misc19 (PUBLISH/-EXPORT/PLOT Display by the live view). F3INT8B green: unit 18078 + wpf 4385 (2 timing tests
    green alone), mcp 692, remote 400, plugins 149, python 1789 x2. Parked: ghvp.
  - Wave 3 MERGED fix3/int9 (GeometryHelper 6f38469a): arrpe (associative ARRAYPATH along an ELLIPSE or SPLINE;
    a closed path runs against its own direction when picked past half its length, as AutoCAD; DxfNurbs caches
    per-span lengths: Divide 1000 on a 41-fit-point spline 0.87 s, was > 5 min). F3INT9 green: unit 18088, wpf
    4386, mcp 692, remote 400, plugins 149, python 1789 x2. DisplaySpeed20Tests.ARegenOfLinesOnThreeLayersInTurn
    failed under load in F3INT8A, F3INT8B and F3INT9 (1.17-1.18x, limit 1.16x) and passed alone each time.
    Running: ghload (round 2, GeometryHelper ACAD_PDFDEFINITIONS), misc14 (UCSICON bookkeeping).
  - Wave 3 MERGED fix3/int6: bedas (autosave skips a drawing in the Block Editor), psw (empty Window
    page setups), vpl2 (VPLAYER layout options Color/Ltype/LWeight/TRansparency/reMoveoverrides), arr2 (ARRAYEDIT/
    ARRAYPATH count limits, FillPath by Expression), dimp (DIM/DIMALIGNED prompts, -EXPORT windows and All layouts),
    misc5 (array Expression prompt defaults), misc7 (DIESEL/LISP numbers at the extremes), misc6 (ROTATE/SCALE
    Reference AUNITS, EXTEND fitted polylines, UNGROUP All), misc8 (Recent Input drops refused answers), misc9 (-TEXT),
    gh74 (UCSICON saved per space and viewport), ghdim (dimension 53/51 under transforms), Lib GeometryHelper afde7435.
    F3INT6B green: unit 17961, wpf 4383 (StylePreview timing 72.8 ms under load, green alone), mcp 692, plugins 149,
    remote 400, python 1789 x2.
  - Wave 3 MERGED fix3/int5: img0 (IMAGEDEF 11/21/281 written as AutoCAD), prm2 (DCDISPLAY Showall at Show/Hide,
    VPLAYER Vpvisdflt prompt), alias (a removed settings alias gives back the one it replaced), expl (EXPLODE/BURST of a
    mirrored INSERT holding dimensions; MIRROR of an oblique dimension), fill0 (tests), l4x (DCLINEAR rule, DIMLINEAR
    prompt after H/V, QDIM 270); F3INT5 green: unit 17735, wpf 4370, mcp 692, python green. Next fix3/int6: bedas, psw
    (MERGE); arr2 round 2; ghdim (GeometryHelper 53/51) and vpl2 (VPLAYER layout options) running.
  - Wave 3 MERGED fix3/int4: prm1 (DCDISPLAY [Show/Hide]<Show>, VPLAYER on Model), u12c (Properties transparency and
    the style boxes follow the selection), u78f (shell XAML, External References, Properties hidden on the start screen);
    F3INT4 green: unit 17686, wpf 4365, mcp 692, python green.
  - Wave 3 MERGED fix3/int3: tsf (WPF test hosts load no TSF: taskhostw leak gone, Wpf 15m13s -> ~12-14m), spd09
    (GH 6cd221c7 DWG save without the text copy), u12ad, u12b, u34ae, u34b, u34c, u34d, l3, l4 (DIMLINEAR/QDIM/MCP/Python
    span rule), u56a-d, u78a-e (UI review U1-U8 fixes); F3INT3B green: unit 17681, wpf 4349, mcp 692, python 1789 x2.
  - Wave 3 MERGED fix3/int2 (hatch0 empty-pattern hatches draw nothing as AutoCAD, l2 leftovers, dim12 group 12 +
    PicturePlacing (GH c0808f19), arrassoc ARRAYASSOCIATIVITY; bounds keep a row for a hatch that draws nothing;
    F3INT2B green: wpf 4266, mcp 691, python 1783 x2). Leftover: CadDrawingDiff.BoxBefore/BoxAfter and CadFlatten.BoxOf
    docs still say null for one that draws nothing: check what they give for a hatch that draws nothing.
  - Wave 3 leftovers (l1 review 2): ARRAYPOLAR elevation prompt shows `[Expresson]` like ARRAYRECT but AutoCAD was not
    measured there; DIMLINEAR `R 90` on two level points (DONE in fix3/misc12, pinned by misc13) refused while AutoCAD
    makes a 10-long dimension at 180 degrees. hatch0 review 2: a SOLID hatch at FILLMODE 0 draws nothing in AutoCAD
    (SOLID_103_FILL0), main draws its outline; zero spacing with an offset along the lines not measured.
  - Wave 3 leftovers (dim12 review 2): EXPLODE of a mirrored INSERT (scale -1,1,1) holding dimensions skips the redraw
    (normal 0,0,-1) and the picture lands ~10 km off (also on main): check against AutoCAD, fix.
  - UI review U1-U2 (.reports/gemini/uireview-u12/VERIFY.md): U12-A+D (fix3/u12ad, G1) and U12-B (fix3/u12b, G2)
    RUNNING; U12-C ribbon boxes follow the selection (U12-05/06, M-L) with the U3 review; U12-04 modeless Layer
    Properties Manager needs a design; U12-07 AutoCAD undoes PICKSTYLE/PICKADD (our ~40 no-undo variables: decide per
    AutoCAD measurement); External References palette greys "Attach DWG" while the guide says DWG attaches (unprobed).
  - UI review U3-U4 (.reports/gemini/uireview-u34/VERIFY.md): 6 new (U34-03 MEDIUM: VPORTS in the Block Editor splits
    model space after BCLOSE; U34-01/04/08/10/12 LOW), 5 already known, U34-02 not real. Packages u34a (named view
    undo), u34d (empty-drawing constraint toggles), u34e (UCSICON) can start; u34b after u12ad; u34c (ribbon XAML)
    after u12b+u34d; U34-05 decided with U12-07; U34-11 needs AutoCAD's window.
  - UI review U5-U6 (.reports/gemini/uireview-u56/VERIFY.md): 15 real (6 MEDIUM: saves in the Block Editor write the
    file, a removed alias stays, Page Setup OK off on an empty drawing, spaces lost in search/Publish, start screen Open
    cut at 150 %, Save As PDF drops a custom ctb). u56a (saves, G 1997) and u56b (plot, other1) RUNNING; u56c text boxes
    and u56d Global Settings next; u56e Block Editor output refusals after u12ad (decision: refuse EXPORTPDF/PUBLISH as
    PLOT); u56f start screen scroll needs a design (S1StartDxf board).
  - UI review U7-U8 (.reports/gemini/uireview-u78/VERIFY.md): 14 real + 4 partly, 3 known, 3 not real. HIGH U78-17: U
    after -IMAGE Unload erases the image (AutoCAD reloads it; -PDFUNDERLAY too). Packages (queued while the machine is
    loaded): u78a image/PDF unload undo + UCS icon rows (after u34ae), u78b command line + palettes with no drawing,
    u78c Layer manager VP columns, u78d Properties rows for image/underlay/2D-3D polyline/3D face (M-L, other1),
    u78e DesignCenter, u78f shell XAML + External References (after u12b). Design/decision: U78-06 Sheet Set tile icon,
    U78-07 Properties on the start screen, U78-10 Quick Properties per kind, U78-05 ^C^C on palette buttons. Stale
    "Open DXF…" / "Ctrl+O opens a DXF." wording on the start screen.
  - UCSICON is not saved in the drawing (AutoCAD keeps it in the *Active VPORT group 74; ours KeptIn NotSaved since
    fix3/u34ae): needs GeometryHelper to read/write group 74.
  - Autosave writes the .autosave copy of a drawing open in the Block Editor with the block edits not yet saved
    (u56a review): check what AutoCAD autosaves there.
  - DIMLINEAR placement rule (l3 review finding 3, .reports/gemini/fix3-l3/REVIEW.md): AutoCAD uses R+90 when the
    dimension line lies outside the two points span along R but inside it across R (40 measured cases), also with no
    H/V/R; ours only flips an exact zero projection. Package l4 next.
  - psw leftovers (fix3/psw MERGE): -EXPORT Pdf of a layout saved as an empty Window: AutoCAD prints `Invalid Window
    Area` and writes nothing, ours forces Layout (CadCommands.Export.cs:284; a real window unmeasured); the Page Setup
    Manager's listing of such a setup needs a GUI look; the paper list is ours (10 sheets), AutoCAD's DWG To PDF.pc3
    lists about 94.
  - prm1 (DCDISPLAY [Show/Hide]<Show>, VPLAYER on Model [Newfrz/Vpvisdflt]) reviewed MERGE; leftovers: AutoCAD also
    takes Showall at DCDISPLAY's Show/Hide prompt (ours refuses); VPLAYER Vpvisdflt asks `<select objects>` where AutoCAD
    asks `<specify layers by object selection>`; VPLAYER on a layout lacks Color/Ltype/LWeight/TRansparency/reMoveoverrides.
  - Image at INSUNITS 0: fix3/img0 (MERGE) found AutoCAD gives base 1 x 0.75 Unitless there, as ours; the earlier 0.416667
    ran at INSUNITS 1. img0 writes IMAGEDEF 11/21/281 as AutoCAD.
  - DONE (fix3/ghdimt): GeometryHelper (expl review): DxfDimension.TurnAngles turns text rotation 53 (AutoCAD keeps it: 25 deg stays 25
    for X -1, X -1 R30, Y -1; ours 155/185/335, unmirrored R30 55), and a non-uniform transform writes no 51 (AutoCAD:
    150 for (-1,2,R30), 180 for (-2,1), 330 for (2,1,R30)); nested mirrored inserts exploded by GH unprobed.
  - FILL ON/OFF (fill0 review): AutoCAD 2021 needs a REGEN before a SOLID hatch hides or shows again; ours redraws
    at once (documented in editing.md). Kept as a deliberate difference unless the maintainer wants AutoCAD's.
  - DONE (fix3/ghload): u78a review: CadXrefManager copies GeometryHelper's private DxfRasterImageDef.Order and calls SetValues (add an
    IsLoaded setter in GeometryHelper); a PDF underlay's unloaded state is not saved (AutoCAD unmeasured headless).
  - Standalone ETRANSMIT (u78b review 2): AutoCAD 2021's Sheet Set Manager Model Views > eTransmit packages the chosen
    drawing; ours greys it, as CadTransmittal works on a sheet set only (.dst, sheets by id, private Visit).
  - u12c GUI check (AutoCAD 2021 ribbon, unmeasured headless): select a TEXT, pick a style in Annotate > Text Style,
    read TEXTSTYLE (ours leaves the current style alone); with nothing of that kind selected the box shows the current style.
  - Removing a settings alias that overrode a plugin or window alias (DS -> DSETTINGS moved to DIST) deletes it instead
    of restoring it in open drawings (u56d review finding 1, MainViewModel.Settings.cs ~1116-1180): record the replaced value.
  - DONE (already on main, checked by fix3/misc16): l4x leftovers (fix3/l4x review): AutoCAD's DIMALIGNED puts `[Mtext/Text/Angle]` on a second line (ours one line,
    pinned in DimensionPictureFollowUpTests.cs:346; measure first); AutoCAD's DIM asks `Specify dimension line location
    or second line for angle [Mtext/Text/text aNgle/Undo]:` after two origins (ours shows DIMLINEAR's prompt); DIM's
    linear direction unmeasured headless (accoreconsole's DIM made nothing).
  - DONE (already on main, checked by fix3/misc16): ARRAYEDIT count prompts do not re-ask past 100 000 items (ARRAYRECT/POLAR/PATH do since fix3/arrassoc): accepted, then
    "too large" at the end (CadCommands.ArrayEdit.cs:271..463); probe AutoCAD's ARRAYEDIT first. ARRAYPATH Measure caps a
    typed count by rows x levels silently (unprobed).
  - gh74 review: a DXF with no tables at all has no *Active VPORT, so UCSICON OFF marks it modified but is not saved
    (reopens at 3); saving that drawing as DWG gives a file our DwgReader refuses ("no table of the kind VPORT",
    DwgTranscoder.cs:1381). dimp review: every dimension command asks `Enter dimension text <<>>:` where AutoCAD shows
    the measurement (`<100.0000>`).
  - dimp review 2 (MERGE): PUBLISH (CadPublisher.cs:183, CadOutputJobs.cs:262, CadPublishList.cs:795) still plots a
    Display layout by its extents while -EXPORT All layouts uses viewport 1's view (AutoCAD's PUBLISH unmeasured);
    EXPORTPDF Current layout still forces Layout (OutputBatch.cs:140); All layouts offers `<drawing.pdf>` where AutoCAD
    offers `<drawing-CurrentLayout.pdf>`; a zero-width Model window prints our own words where AutoCAD says `There were
    no plottable sheets in the current operation.`; SavedLayoutView (Plot.cs:528) could reuse CadViewports.FromView.
  - DONE (fix3/misc15): misc6 review: AutoCAD remembers the last ROTATE/SCALE reference angle and length (`<50.00g>`, `<0'-2">`); ours
    always offers 0 and 1.
  - misc7 review (MERGE): LispUnits rounds at the 16th digit unlike AutoCAD ($(+,1e15,0.5) gives ...001, AutoCAD
    ...000; 9999999999999996 stays, AutoCAD prints ...998); rtos fractions at precision 31+ (AutoCAD wraps: 0.3 -> 77/256)
    and modes 4/5 of 1e15 at precision 8+ (AutoCAD 1.00000000E+15); rtos modes at the int extremes.
  - misc6 review 2 (MERGE): EXTEND refuses an open SPLINE and a RAY (`Cannot extend this object.`, Modify.cs:696-709)
    where AutoCAD extends a SPLINE (`Object does not intersect an edge.` on a miss); for a CIRCLE AutoCAD writes
    `Cannot EXTEND this object.` (capitals).
  - DONE (fix3/misc14): gh74 review 3 (MERGE): IsIconModified (CadUcsManager.cs:899-928) walks every paper block twice per layout on
    each IsModified (check only the saved viewport handles); SetIconBits adds a missing viewport 1 outside the undo
    record (harmless, not drawn); CopySheet's filter tests Number == 1 alone (an erased viewport 1); AutoCAD's DWG
    read-back of our UCSICON files not run (accoreconsole /i refused files with ErrorStatus 76 this evening).
  - DONE (fix3/ghspl): EXTEND of an open SPLINE (misc10 review): AutoCAD 2021 extends it keeping every old control point and adding a
    straight span (fit spline (0,0),(10,10),(20,0) to x=25: flag 70 1064 -> 1288, fit points 3 -> 0, control points
    5 -> 8, end tangent kept; CV spline degree 3 to x=22: 4 -> 7 control points, end (22,194.496), end knot 1.15841);
    GeometryHelper's DxfSpline.Extend changes the old span instead. Needs a GeometryHelper extend that matches.
  - DONE (fix3/misc19): misc11 review: PUBLISH plots a Display layout by viewport 1's saved view (CadPublishList.cs:798) while -EXPORT All
    layouts uses the window's kept view first (AutoCAD plots the live view for both); AutoCAD's `Invalid window
    specification.` for a degenerate window after an earlier valid one (it plots the earlier window) and its blank page
    for an empty Model by Extents are not matched.
  - misc12 review 2 (MERGE): DIMARC placed exactly on the arc's centre (CEN) no longer flips to the complement (old
    code flipped a 45-135 arc, not a 0-90 one, from Atan2(0,0)); AutoCAD unprobed for that degenerate pick.
  - misc11 review 2 (MERGE): AutoCAD's limit for a plot window's width lies between 1e-7 and 5e-4 (it plots 0.0005);
    ours refuses under EqualPoint (0.001 by default), on layouts too; EXPORTPDF dialog with two coinciding picks on
    Model now says Invalid Window Area (AutoCAD's dialog unmeasured).
  - misc13 review: AutoCAD's DIM on two diagonal origins may not follow DIMLINEAR's placement rule (Gemini probe: DIM
    0,0 100,50 at (200,60) gives 50 at 90 degrees, ours 100 at 0; 0,0 -10,10 gives an aligned one); headless DIM ignored
    the location in the reviewer's run: needs a GUI probe.
  - misc15 review (MERGE): SCALE Reference with coinciding points: AutoCAD writes `Value must be positive and nonzero.`
    and re-asks only ` Specify second point:` keeping the first; ours re-asks the whole reference-length prompt. The
    remembered ROTATE/SCALE reference values are kept per drawing (CadCommandSession.Remembered); AutoCAD's scope
    (per drawing or session) needs a two-drawing GUI probe.
  - misc14 review 2 (MERGE): after U past a save frees a floating viewport's handle and UCSICON on another layout makes
    viewport 1 with that handle, CadUcsManager.IsModified answers false where the old walk gave true
    (CadUcsManager.cs ~226-233, ~1073: compare SavedIcon.LayoutKey); CadDocument.IsModified is true anyway, so the title
    and save prompt are unaffected.
  - misc17 review: AutoCAD 2021 EXTENDs a DIMLINEAR (ours refuses); on a locked layer AutoCAD says `1 was on a locked
    layer.` where ours says `Object is on a locked layer.`
  - misc17 review 2: AutoCAD 2021 EXTENDs a spline-fit 3D polyline (adds the control vertex and refits; 17 spline
    vertices in the probe); ours refuses it with `Cannot EXTEND this object.`
  - misc19 review (MERGE): after one -EXPORT AutoCAD offers `<Window>` as the default plot area (ours `<Display>`);
    CadOutputJobs.PlotPdf plots a Display layout to its extents while PublishPdf uses viewport 1 (neither the live
    view); Sheet Set Publish's Plan reads the session view inside Task.Run (modal window, no race found).
  - misc17 review 3 (MERGE): CadCommandSession.SecondPoint.cs:77 copies AcceptsText only onto the restarted second-point
    prompt (initget 134 text accepted there, refused at the first); (initget 2) or (initget 4) alone still re-ask the
    outer prompt after coinciding points (AutoCAD unprobed).
  - misc18 review 2 (MERGE): fuzz seed 119 (EXTRA=2) differs from the 9807379f oracle after LAYOUT Copy reuses an
    undone layout's handle: an oracle artefact (CadDocument.IsModified is true there); LayoutKeysByBlockHandle()
    (CadUcsManager.cs:1070) might reuse CadDocument.FindSpace.
  - Wave 3 leftovers RUNNING 2026-12-05 (new account, from main d2b2d31e): misc20 (EXTEND of a DIMLINEAR and a
    spline-fit 3D polyline, `1 was on a locked layer.`; G1), misc21 (-EXPORT `<Window>` default, PlotPdf Display,
    zero-width Model window and AutoCAD's width limit, EXPORTPDF Current layout; G2), misc22 (LispUnits 16th digit,
    rtos fractions at precision 31+, modes 4/5 of 1e15, int extremes; G4), misc23 (DIMARC on the centre, ARRAYPOLAR
    prompts, -PURGE Regapps order, ARRAYPATH Measure count; G5), ghvp round 4 (fresh session: BLOCK_RECORD per block;
    other1), misc24 (initget 134/2/4 restarts (misc17 r3), IsModified LayoutKey (misc14 r2), SOLID at FILLMODE 0,
    box docs; 1997flowersshopp). The start screen "Open DXF" wording was already fixed. Parked for a GUI: DIM on two
    diagonal origins, misc15 remembered-value scope.
  - Five review streams checked 2026-12-05 against main d2b2d31e: everything FIXED except (headless, queued as
    packages, prompts in .claude/tmp/lead/): revui1 (UI-09 QAT Undo canExecute, UI-08 user shortcuts win over the
    built-in keys (DECIDED: as AutoCAD's CUI), UI-12 Plot Style combo), revui2 (UI-10 owner's monitor, UI-12
    ShowOnDisabled, UI-14 caption automation names), revrb (R10, R11b, R9, R8), revtp (R13 tests, PY-1 keyword-only
    justify/rotation). Not headless: UI-04, UI-05, UI-07 (design first), CMD-12, CMD-19 (GUI check), R12
    (maintainer's installer), SPD-06 (not worth it).
  - MERGED fix3/int10 into main 2026-12-05: misc20, misc22, misc23, misc24, ghvp (round 4, GH 4a9268ad, Lib), revrb,
    revui2. Full check F3INT10 green: unit 18308, wpf 4407, plugins 149, remote 400, pystubs 77, mcp 692, python 1789 x2.
    The ghvp PARKED note below is done.
  - MERGED fix3/int11 into main 2026-12-05: misc21, revtp, misc26, revui1, misc27, big1 (BREAKING `*VARIES*`: the
    next release is 3.0.0), misc28. Full check F3INT11 green: unit 18486, wpf 4421, plugins 149, remote 400, pystubs
    77, mcp 692, python 1814 x2.
  - MERGED fix3/int12 into main 2026-12-05: uicd (UI-04/05/07), uic2e3, uic2f (with uic2b1), big2, plus the lead fix
    1a88fe0b (Layer Translator test laid out at its window size). Full check F3INT12: unit 18503, wpf 4518 + 2 failures
    (LayerToolsWindowTests Layer Translator: a test artefact, fixed in 1a88fe0b, class 33/33;
    AutoCadReferencePicturesTests.TheMenuMadeOfTheItems_MarksEachAccessKeyInItsWords: flaky across threads, passes
    alone), plugins 149 + 122, remote 400, pystubs 77, mcp 692, python 1814 x2, csharpier clean.
  - MERGED fix3/int13 into main 2026-12-05: misc25, uic2bc, uic2d, uic2a, misc29, uic2e1 (round 2) with the lead fix
    a8b81d4b (status bar fit counts no tab width when the tabs are docked above; test red without it) and main merged
    back (1a88fe0b). Design part 2 (uic2 spec) is all coded: uic2a, uic2b1, uic2bc, uic2d, uic2e1, uic2e3, uic2f.
    Full check F3INT13: unit 18623 + 7 failed, wpf 4599 + 2 failed, plugins 149 + 122, remote 400, pystubs 77, mcp 693,
    python 1815 x2, csharpier clean. Wpf: LayerToolsWindowTests Layer Translator (1a88fe0b was not yet in int13; 7/7
    after merging main) and StylePreviewViewModelTests.ARedrawPerKeystroke (timing, passes alone). Unit: TextTests
    AnMText* width tests (7) failed in the check, and DimensionFollowUps9Tests.WordsOfALetterArialLacks (2) in a
    rerun of the whole suite, which otherwise passed 18628; each set passes alone (109/109): FLAKY under load
    (the machine ran four Gemini Wpf suites then), a font-measure race to look at if it comes back.
  - Integration fix3/int14 (from main 2e10b7ae): misc34 (test-only; the U1 transparent ribbon buttons were already
    fixed by d32b2eea and 4b544724), misc31 (Paper/Model text height rows of annotative text), misc33 (TEXTJUSTIFY,
    TEXT height refusal, DIMREASSOCIATE objects, MOVE with (ssget)), each with its review nits. Filtered UnitTest
    6769/6769, Wpf 192/192, PyStubs 77/77, csharpier clean. misc30 to join after its review.
  - PARKED (misc31 review): GetContexts always lists the default scale first through GeometryHelper's API, so the
    "default not first" path of CadProperties.DefaultScaleHandle is reached only by a DXF read (untested).
  - Running (Gemini): misc30 (G3, from int13): the five parked notes below (UCSVP/UCSFOLLOW per viewport, ribbon
    Dimension Style box and overrides, Global Settings OK keeps keys saved elsewhere, transparent 'PICKADD then one U,
    DBMOD after U back to the saved point); misc32 (G3, from int13): AutoCAD's DWG To PDF.pc3 media after our ten
    sheets; misc35 (G5, from int13): hatch lines of zero spacing, CIRCLE Ttr and `_tan` on old-style 2D polylines;
    audit1 (G1, read-only): which "## Open" leftovers are still open; misc36 (G2, from int14): the race behind the
    font-measure test flakes of F3INT13; misc37 (G4, from int14): one polygon-boundary routine for VPCLIP/MVIEW
    Polygonal and HATCH draW (C-A leftover); misc38 (other1, from int14, GeometryHelper fix3/misc38): annotative objects
    at a scale they lack drawn at their default scale (misc31 review parked note). misc32 MERGED into int14 (1f87a95b)
    with its review nits (size-less layouts read as before, sheet names listed once, one subclass group walk).
  - AUDIT 2026-12-05 (audit1, read-only, .reports/gemini/fix3-audit1/HANDBACK.md): of the leftover notes in this
    section 174 are fixed and pinned by tests (the five review streams, the wave 1-3 leftovers, U1-U10, MCP M1-M5,
    V6/V9/V11, ghvp, misc27/misc29), 11 need the AutoCAD GUI (CMD-12, CMD-19, the XREF drag ghost, U34-11, Page Setup
    Manager empty Window, u12c, DIM on two diagonal origins, EXPORTPDF on two equal points, ROTATE/SCALE Reference
    between drawings, ribbon DimStyle overrides, Viewports dialog Four: Right/Left), 8 are decisions kept (R12, SPD-06,
    the exact endpoint tie, the 45-degree dash lattice, FILL redraw, block library and .ctb editor, the script limit
    100, the paper list now 99 by misc32). Open and headless, with their packages: P2 circles, M3 text threshold,
    misc19 live view when attached (misc39); misc11 empty Model blank page, Sheet Set Publish view read off the worker
    (misc40); P9 (osnap) aperture and clipped PDF underlay snaps (misc41); R-D 8.3/UNC duplicates and offline share
    wait (misc42); P8 PickIndex VisibleBounds and in-place update (misc43); misc26 Greek tonos order, V8
    CadLaunchChannel stop, V12 pip --no-deps test (misc44); E3 busy wording and add_table off the command line
    (misc45); entmod-dim to the centre stays tied, standalone ETRANSMIT (misc46); tile grips shapes/hot, V7/V10 old
    window tests left open (misc47); V8 read-only review of Display/Styles/Fonts/Linetypes (audit2). After misc30
    merges (shared files): E4 burst raw arrays and few-core packing, misc18 r2 FindSpace reuse, U34-05 ribbon
    TEXTLAYER/DIMLAYER/CCONSTRAINTFORM undo, V13 String prompt spaces in the app. PARKED: P2 multi-threaded
    RenderScene (L, risky; tiles already split the work); H4 stays later.
  - Running (Gemini, from int14 1f87a95b): misc39 (other1), misc40 (G3), misc41 (G3), misc42 (1997flowersshopp),
    misc43 (other1), misc44 (G1), misc45 (G3), misc46 (other1), audit2 (G5, read-only); misc48 (G3, from int14
    c01328cd): CIRCLE Ttr on a polyline at an elevation (misc35 review); misc47 (other1, from int14 1f87a95b).
  - AUDIT2 2026-12-05 (Gemini G5, read-only, .reports/gemini/fix3-audit2/HANDBACK.md; unverified): 107 rows in
    Display/Styles/Fonts/Linetypes/CadStandardRun/CadSpatial.Free/CadToolRun/CadPlugin (24 HIGH, 39 MEDIUM, 39 LOW,
    plus duplicated helpers). Packages written from int14 50d4c570, each row proved by a red test before any fix or
    listed NOT REAL: misc49 (DisplayBuilder, ClipCull, MText, Ole, DisplayList2), misc50 (Depth, Section, Shapes,
    DisplayItems, DisplayClip2, DisplayClipRegion), misc51 (Styles), misc52 (Linetypes, Fonts except CadTextInk,
    CadStandardRun, CadSpatial.Free, CadToolRun, CadPlugin incl. the HIGH ApiVersion "1.5.0" refusal). Held until
    running jobs finish (CPU 100 %, commit 51.5/67.8 GB). After misc41/misc36 merge: the DisplayBuilder.Pdf rows (8,
    9, 38, 73) and the CadTextInk/CadDimensionWords/CadTrueTypeFonts rows (45, 46, 56, 80, 90, 93, 101, 107).
  - fix3/int15 (worktree .claude/worktrees/fix3-int15, from main 8316f8a5): misc47 (test windows closed in finally),
    misc48 (CIRCLE Ttr/3P _tan elevation; plain CIRCLE on UCS Z + ELEVATION, nits bdb5896a: CHANGED line, 2 tests red
    first), misc41 (osnap aperture, clipped PDF underlay snaps, window-less view from the saved active view; nits
    e59345b7), misc42 (DRAWINGRECOVERY 8.3/UNC duplicates and offline shares; nit: 5 s palette wait), misc44 (Greek
    -PURGE order, launch channel stop, pip --no-deps; nits aec8a686), misc45 (busy wording, add_table/add_mleader by
    the engine; nits 449dc121), misc50 (audit2 display geometry; nits c10744b1: curved clips ask Meets about 1.4x
    slower, 200 000 asks on a circle clip 181-230 ms against 125-145 ms, straight clips the same), misc40 (empty Model
    plots a blank page, Sheet Set Publish views read off the worker; nits f9fdab4a). Built clean; PyStubs 77/77;
    filtered UnitTest 1962/1962 and 699/699, Wpf 414/414, Remote 403/403. F3INT15 full check green at 770fce15 (unit 18727,
    plugins, remote 403, pystubs 77, mcp 700, python 1815 coreclr+netfx, csharpier; Wpf 4627/4630 with 2 skipped, the
    1 failure the AutoCadReferencePicturesTests menu load flake, 9/9 alone). MERGED to main.
  - fix3/int16 (worktree .claude/worktrees/fix3-int16, from main 19c76120): misc30, misc46, misc49, misc52, misc53,
    misc54, misc55 (elevation threaded through the shared BuildTable/BuildMLeader at the merge), misc56, misc68, then
    misc43, misc51, misc57, misc60 (their nits by the lead, 26eb03e0), misc63 (Attext nit 634f92a3; TABLE merge keeps
    misc55's elevation), misc64. The other reviewers' nits in fix3/nits16 (G3; build clean, filtered UnitTest 269, Wpf
    50, PyStubs 77, csharpier). F3INT16 full check at 2a7b3d3d: build, unit 19051, plugins 155, remote 421, pystubs 77,
    mcp 700, python 1815/1814 (coreclr/netfx), csharpier green; Wpf 4642/4648 with 4 failures: the menu load flake and
    3 tests on old assumptions (refused style name now AutoCAD's "Invalid text style name."; DotumChe is installed via
    gulim.ttc now that .ttc faces are indexed), fixed in 608f4eb1, 70/70 alone. MERGED to main.
  - fix3/int17 (worktree .claude/worktrees/fix3-int17, from main 5ff4b0b6): misc58, misc65 (lead fix 198c8fab),
    misc69, misc73 (one Julian helper with misc64, one CHANGELOG line), misc75 (misc75's LayerFilters whole, both calls
    in ReplaySettings; CHANGELOG nit d9105c04). F3INT17 full check at d9105c04: build, plugins 155, remote 421,
    pystubs 77, mcp 700, python 1815 (both), csharpier green; Wpf 4647/4648 (the menu flake, 9/9 alone); unit 19157/19172
    with 14 failures: misc68 and misc69 each detached blackboard/vl-propagate values, so merged they were detached twice
    and refused; one Detach kept (db26afb8), Lisp 4723/4723, the load-sensitive FontWarmUp/LimitsTimeStatus/R5Speed
    164/164 alone. MERGED to main.
  - fix3/int18 (worktree .claude/worktrees/fix3-int18, from main 7f8f8f3b): misc77, misc62 (DimensionPictures redone
    with merge-file 53117e9b), misc71, misc59, misc80, misc70, misc72, misc66, misc78, misc79, misc76, misc67 (r5; kept
    int18's removal of the centred-radial ReleaseDimAssoc), misc74 and misc61 (each rebased onto int18 by Gemini, the
    merges reviewed), nits18 (G3), lead nits 2acd58ce, 074c1180. F3INT18 at 074c1180: build, plugins, remote, pystubs,
    python 1815 (both), csharpier green; Wpf 4662/4668 (4 load failures, 42/42 alone); unit 1 failure (misc69's Valid
    refused (-2 . T) before misc67's check; AutoCAD probe-high.txt says bad DXF group: fixed e7c8c86e); Mcp 2 failures
    (misc66 now hatches a 359.9997-degree arc as a circle, the old N3 test's "hair" was that arc: test fixed b54fd420).
    Then merged fix3/dbg-int18, misc82 (layout rename flag, cross-space -VIEW undo/ZOOM P, one first-view helper) and
    misc81 (typed block names keep spaces at -INSERT/-BLOCK/-BEDIT/MINSERT/LEADER, scripts keep AutoLISP there, UCSVP
    alone leaves DBMOD 0). F3INT18B at 3e43a290 green: build, unit 19565, Wpf 4669 (menu flake 9/9 alone), plugins,
    remote 432, pystubs 77, mcp 706, python 1815 (both), csharpier. MERGED to main.
  - FOLLOW-UPS (after int18): typed block-name prompts (-INSERT, -BLOCK, -BEDIT) still split at a space, AutoCAD typed
    takes the rest as the name; -LAYOUT Rename after MVIEW loses the first-read flag (9.9 vs 10.0); headless and window
    layout views built two ways; cross-space -VIEW Restore not in undo/ZOOM Previous; layout view 10.0 vs AutoCAD 8.993;
    UCSVP set alone marks the drawing modified, AutoCAD leaves DBMOD 0 (misc61 measure2.out); entnext list vs handle
    order when the other space is empty (unmeasured); -LAYOUT Delete then U loses the first-read flag; AutoCAD clears the
    paper-space ZOOM Previous list on a space change; after the -INSERT ? list AutoCAD ends the command (we ask again);
    block names fed by the app (Search Content, Block Definition, MCP script) starting with ( or ! run as AutoLISP.
  - fix3/int19 (from main 4638eba5): misc83 (r3), a11ctl, a13ed (editing.md merged word by word), a10out, a11rem (r2),
    a9drw (r2), a11etc (r2), misc84 (rebased onto int19 by Gemini, r4), lead fixes (CHANGELOG -LAYOUT Rename line,
    plugins.md NuGet timeout wording, CHANGELOG blank lines; two a11etc Stopwatch tests listed as not timing assertions
    b8f779ac). F3INT19 at 8b3359fb: build, unit 19591, plugins (net48 156), remote 448, pystubs 77, mcp 708, python 1815
    (both), csharpier green; Wpf 4725/4726 and Plugins net8 129/130, both TimingTraitTests only (fixed b8f779ac, green in
    Wpf and Plugins net48 + net8). MERGED to main.
  - FOLLOW-UPS (after int19): ConsoleViewOf shares a space's ShownView between two sessions of one document (latent);
    U of -LAYOUT Rename loses the paper ZOOM Previous list (AutoCAD unmeasured); viewport 2 that AutoCAD creates on a
    layout's first visit is not created by us; Quick TRIM header prints Edge=Extend (AutoCAD Edge=None, a9mod nit).
  - fix3/int20 (from main 4c714f79): a12plug, a9mod, a12view, a10mcpb, a9hat, a9crv, a11vm, a10mcpa; lead fix: CMLSTYLE
    takes Standard back before the style is made (bb206623). F3INT20: build, unit 19733/19734 (that test, fixed), wpf
    4766/4767 (AutoCadReferencePicturesTests flake, 9/9 alone), plugins, remote 448, pystubs 77, mcp 757, python 1815
    (both), csharpier green. MERGED to main.
  - fix3/int21 (from main acbb81f5): a13rest, a17data, a9blk, a13code, a9etc, a17sel, a17ent, a17core; lead fix:
    PDFCLIP and IMAGECLIP keep the proper-crossing self-intersection test (f68e55af). F3INT21: build, unit 19942/19943
    (Medium41, fixed; Pdf 139/139 after), wpf 4766/4768 (AutoCadReferencePicturesTests flake and a ToolHostTests NRE
    at CadToolHost.cs:307, both 32/32 alone), plugins 165, remote 448, pystubs 77, mcp 757, python 1821 (both),
    csharpier green. MERGED to main.
  - fix3/int22 (from main 2f55d540): a19txt, a19fld, a18rest, a18snap, a18ses, a22srv, a22cli, a20pdf, a20plt; lead
    fixes: remote.md conflicts kept both sides; a20pdf timing tests into the speed collection, a20plt limits test writes
    $PLIMMIN/$PLIMMAX (df98a3e3). F3INT22: build, unit 20095/20097 (those two, fixed; 29/29 after), wpf 4766/4769
    (AutoCadReferencePicturesTests flake + 2 ToolHostTests NRE, the race fixed by fixtoolhost; 32/32 alone), plugins
    165+130, remote 481, pystubs 77, mcp 758, python 1821 (both), csharpier green. MERGED to main.
  - fix3/int23 (from main f3a2a952): ghlib (GeometryHelper 22058768 into Lib; ATTSYNC keeps file-read XData),
    fixtoolhost, a19xh, a20ss, a21dcl, a24plan, a18doc, a20rex, a22set. F3INT23: build, unit 20231/20242 (9 from
    the new Lib: DWG goldens re-pinned after AUDIT 0 errors on all 9 files, AppInfo one page; a wide-polyline test
    and a real grip Add Vertex constant-width fault, fixed 17b197d1; ShareAuditFixes watchdog race widened
    26c254b4; 419/419 after), wpf 4771/4774 (AutoCadReferencePicturesTests flake, 9/9 alone), plugins 165+130,
    remote 481, pystubs 77, mcp 777, python 1821 (both), csharpier green. MERGED to main.
  - fix3/int24 (from main 0888a06e): a12py, a23main, a24pdf, a21dsp; lead fixes: Modify(handle, entity) on main's
    CopyLocked under _stateGate (d042aaad), CHANGELOG NEW entry + JPEG wording (7290ce71), a NaN plot view plots
    nothing after a21dsp's IsEmpty change and the stub count 19 720 (f418ed07). F3INT24: build, unit 20272/20277
    (2 timing tests under lag and the Share stalled-body test, green alone; PlottingAudit4 fixed f418ed07, 235/235
    after), wpf 4801/4805 (AutoCadReferencePictures flake, DragGhost speed under lag, 11/11 alone), plugins 165+130,
    remote 482, pystubs 77/77 after the count fix, mcp 777, python 1848 (both), csharpier green. MERGED to main.
    FOLLOW-UP: the Share stalled-body test once took 2 m 13 s with a 30 s watchdog: the ShareClient timeout may not
    fire under load (debugger). Waiting: approved a23vm, a26plug; re-review a26py r2, a25af r2; rounds written not
    launched a21sty r3, a24tool r2, a23ui r2, a26core r2, a25go r2, a25pz r2; R1 r4 small changes; audit27 (flaky
    tests) and audit28 (docs vs code) DONE, to turn into packages.
  - fix3/int25 (from main e6f656aa): a23vm, a26plug (+ lead nits: plugins.md escaped names, CHANGELOG % note), R1
    perf/r1-bands (canvas drawn in bands, round 4 committed by the lead 0822a212), a24tool (round 3, main merged in
    as the review said), a28mcp (+ lead nits: dump_drawing/compare_drawings relative paths, add_mleader missing
    style, plot octal). F3INT25: build, unit 20296/20298 (the Share stalled-body test, 6/6 alone), wpf 4849/4852
    (AutoCadReferencePictures menu flake, 9/9 three times alone; a27wpfa fixes it), plugins 170+131, remote 482,
    pystubs 77, mcp 810, python 1848 (both), csharpier green. MERGED to main.
  - fix3/int26 (from main 7f598185): a26core, a21sty, a25pz, a25go, a25af (editing.md word-merged), a27wpfa (WPF
    statics per STA thread: the menu flake gone), a27wpfb, a27unit, a27rem, fu2, a28ed, a23ui, fu1 (row 6, a viewport
    2 on a layout's first visit, LEFT: needs the maintainer's decision vs MCP/API sheets), fu3, a26py; lead fixes
    a96057ac (CHANGELOG lines, xref-layer refusal removed in the Python local backend, never-failing APPDATA assert
    dropped, a23ui #8 test without a window and 29b race, fu3 row 5 dropped). F3INT26: build, unit 20469/20470, wpf
    4891/4894 (TextWindowSpeedTests under load, 2/2 alone), plugins 170+135, remote 482, pystubs 77, mcp 810, python
    1862 (both), csharpier green. MERGED to main.
  - fix3/int27 (from main 587fb9a6): fu4 (duplicated path/bounds/undo helpers), acan (canvas rows of audit10 and
    audit24 after R1; CHANGELOG softened b07df17a: a faded viewport can keep a faint trace of thin lines, fixed by
    fadefix next). F3INT27: build, unit 20476/20477, wpf first run cut at its 40 min limit while the machine was out of
    memory (a taskhostw at 14 GB, stopped at the maintainer's word), rerun 4909/4912 (StylePreview speed under load,
    26/26 twice alone; GrRead 15/15 three times alone), plugins 170+135, remote 482, pystubs 77, mcp 810, python 1862
    (both), csharpier green. MERGED to main.
  - fix3/int28 (from main 90793e77): a31mod, a31draw, fu6, fadefix, Lib 13.17.3 from GeometryHelper 080d12cd (ghint2:
    audit29 DXF and audit30 DWG/2D geometry fixes; the R11 layer-name escape cut reverted after measuring AutoCAD),
    dbg28 (tests on the new Lib's overflow inputs, REGION skips zero-length lines), lead fixes 1778bd4e. F3INT28:
    build, unit 20521/20527 (5 fixed by dbg28), wpf 4917/4919, plugins 170+135, remote 482, pystubs 77, mcp 821; the
    machine crashed (BSOD 0x3B, NVIDIA container crash loop before it) during python; after dbg28: build, unit
    20523/20527 (3 timing tests under load, each 2/2 alone), wpf Region 3/3, python 1862 (both), csharpier green.
    MERGED to main.
  - fix3/int29 (from main 3db23fc7): a32var, p33lisp (with a34lisp), fu7, fu5, a37mcp, lead fixes 39acc1c4 (shared
    drawing-variable readers back to round 2 with only EXPORT* reading stored values, trans between near-equal
    extrusion vectors, short CHANGELOG lines, test timeouts) and a PageSetupDesign test reading the new ON/OFF switch.
    F3INT29: build; unit 20695/20698 (Row51 and the XClip ratio under load, each 2/2 alone); wpf cut at 40 min under
    load, rerun alone 4922/4926 (PageSetupDesign fixed, StylePreview timing), both classes 41/41 alone; plugins
    170+135; remote 481/482 (Row16_Pick 30 s under load, 2/2 alone); pystubs 77; mcp 847; python 1863 (both);
    csharpier green. MERGED to main.
  - fix3/int30 (from main 76878a11): p33core, p33ren, a35io, a36py, plot40a, plot40b, a39txt, dim41a, dim41b, fu8,
    flk1, lead fixes (a36py plugin API 1.6, a35io Discard keeps a kept temp, DWG golden hashes for plot40a's
    templates, inch sheets rounded to 6 places, the synth A3 border placed from the sheet's corner). F3INT30: build;
    unit 20899/20912 (11 fixed after, Row57 file in use, 45/45 alone); wpf 4968/4971 (StylePreview timing, 47/47
    alone); plugins 170+135; remote 483; pystubs 77; mcp 858; csharpier green; python synth/sheet reruns green on
    both runtimes. Stays on Lib 13.17.3 (GH main 1190d4cb breaks 93 Dim tests: ghfu3 first). MERGED to main.
  - fix3/int31 (from main 144af4a4): fld1, fu10, fu11, fu12, lay43a, lay43b, hat42b, hat42c, Lib from GeometryHelper
    b7cd51cf (ghfu3), lead fixes (a session's field reader held weakly: closed sessions leaked through
    Document.FieldVariable; csharpier; review nits). F3INT31B: build; unit 21000/21001; wpf over its 40 min under load
    twice, rerun alone 4972/4974 (NewFromTemplate CtrlShiftN reads the real keyboard state, 11/11 alone); plugins
    170+135; remote 483; pystubs 77; mcp 859; python 1879 (both); csharpier green. MERGED to main.
  - fix3/int32 (from main 82220b0c): fu9, fld2, b44a, b44b, b44c (row parked by the three-rounds rule), b44d, m45c,
    m45b, s47b, sel49, i48, m45a, l46a, hat42a, dr49a, lib32 (Lib from GH main 081f5abb, ghfu6-ghfu10, four fixes),
    lead fixes (-ATTDEF Multiple lines on an R12/R14 drawing asks as AC1015; CadRender's letter measure restored
    after the l46a fade test; Shortcuts page descriptions for -LAYMCH and AIMLEADEREDITADD/REMOVE). F3INT32: build;
    unit 21158/21162 (3 from the measure leak, fixed, rerun 21161/21162); wpf over its 40 min, rerun alone
    4974/4977 (Shortcut descriptions, fixed, 118/118); plugins 170; remote 484; pystubs 77; mcp 862; python 1880
    (both); csharpier green. MERGED to main.
  - (done, 2026-12-09) int33: l46b, s47a, md48a, md48c, dr49b, in50a, in50b, in50c, un51a, un51b, vw52a, vw52b,
    tx54a, tx54b, nit33 (review nits, MEASUREGEOM Volume eXit total); Lib stays 081f5abb (GH 4564f8fd comes with
    ghint7). Fixes: Shortcuts descriptions for VIEWRES, DBLIST, -SETBYLAYER; tests and docs follow vw52a's 1/180
    ZOOM Extents margin (CadRender keeps 5 %). F3INT33: build; unit 21467/21468; wpf 4983/4987 (2 fixed, reruns
    102/102); plugins 170; remote 483/484 (fixed, 484/484); pystubs 77; mcp 862; python 1876/1880 (4 fixed, 1880
    both runtimes); csharpier green. MERGED to main.
  - (done, 2026-12-09) int34: dm55a, dm55b, dm55c (+ DIMSPACE all-locked nit), im53a, im53b, md48b, gr58b, vw56a,
    md57b. Fixes: STRETCH of a spline takes vw56a's 3D displacement (md48b x vw56a build break); the DIMCONTINUE/
    DIMBASELINE dynamic input test follows dm55b's AutoCAD prompt. F3INT34: build; unit 21570/21571; wpf 4984/4988
    (2 fixed, rerun 27/27); plugins 170 + 135; remote 484; pystubs 77; mcp 862; python 1880 both runtimes; csharpier
    green. MERGED to main. GH ghint7 (ghfu14-25, ghnit7) green 20653/20656, GH main 136f59b4.
  - (done, 2026-12-09) int35: Lib bump to GH 136f59b4 (ghint7) with lib35 follow-ups, im57a, nit34, ar58a, rg58b,
    dv58c (+ spline-only closed fallback), mp59a, im58a, nit35, ok58a, pe58a, ps59c (+ review nits at merge).
    F3INT35B: build; unit 21728/21729; wpf 4988/4990; plugins 170 + 135; remote 484; pystubs 77; mcp 862; python
    1880 both runtimes; csharpier green. MERGED to main. Moved to int36: ml58b, ch59b, fq59d. Parked: hatch follow
    cost grows with drawing size (50 ms a hatch at 300 000 LINEs). Waiting on the maintainer: a viewport on a
    layout's first visit (LAYOUTCREATEVIEWPORT, audit43 row 12) vs MCP/API-built sheets.
  - (done, 2026-12-09) int36: Lib bump to GH 2aeb421e (ghint8: ghfu26-29), ch59b, fq59d, nit36, fd62a, pl63a, pl63b,
    pl63c, le64a, le64c, ex61a, ex61b, ml58b, tx58a (+ review nits at merge; help-pages, Shortcuts descriptions and
    python.md count mended after F3INT36A). F3INT36B: build; unit 21888/21889; wpf 4989/4992 (1 description length,
    fixed, ShortcutDescriptionTests 3/3); plugins 170 + 135; remote 484; pystubs 77; mcp 862; python 1880 both
    runtimes; csharpier green. MERGED to main. GH main 2aeb421e. Next (int37): cs62b (lead fix), gp60i r2, ca65 r2,
    ex61c r3, le64b r3, nit37, li66a-c (audit66).
  - (done, 2026-12-09) int37: cs62b (incl. cs62a; lead fix after r3), gp60i, le64b, nit37, ex61c, li66a, li66b, li66c,
    ca65 (lead nit: rounding within 1e-16 of the operand) (+ review nits at merge; Shortcuts descriptions for GRIP_*,
    python.md 19 785). F3INT37A: unit 2 constraint failures, fixed (GCHORIZONTAL tie margin scaled to the coordinates
    far from the origin; GCFIX arc test makes one Fix as audit62 H5). F3INT37C: build; unit 22408/22409; wpf
    4998/5000; plugins 170 + 135; remote 484; pystubs 77; mcp 862; python 1880 both runtimes; csharpier green. MERGED
    to main. Next (int38): nit38, dz68 (-Z dimensions), da67b, da67c (audit67); GH rows 1, 14, 15 of audit67 later.
  - (done, 2026-12-09) int38: Lib bump to GH f22cd708 (ghint9: ghda67, DIMASSOC DWG/DXF serialisation and reactors,
    audit67 rows 1, 14, 15), nit38, dz68 (-Z dimensions DIMEDIT Oblique, DIMJOGLINE, TRIM/EXTEND), da67c (audit67
    commands, snaps, properties; -DIMDISASSOCIATE removed, DIMASO added; 421 commands), nit39, da67b (audit67 rows 2,
    3, 4, 5, 8, 13) (+ review nits at merge). F3INT38A: build; unit 22443/22444; wpf 4998/5000; plugins 170 + 135;
    remote 484; pystubs 77; mcp 862; python 1880 both runtimes; csharpier green. MERGED to main. GH main f22cd708.
    Next: nit40 (angular dim under -DIMSTYLE Apply probe, entmod notice timing, xref handles lost in
    CadDimAssociation.Copy/Renumbered, getpoint LASTPOINT Z). Gemini weekly quota nearly spent (G3 resets 12-16).
  - (done, 2026-12-09) int39: nit40 (DIMASSOC xref handles kept through copy and renumber; direct distance Z from the
    last or base point; trans-spatial DIMANGULAR/DIMARC under -DIMSTYLE Apply) (+ review nit at merge). F3INT39A:
    build; unit 22447/22448; wpf 4998/5000; plugins 170 + 135; remote 484; pystubs 77; mcp 862; python 1880 both
    runtimes; csharpier green. MERGED to main. Parked with numbers: (a) DIMARC text fit on a short arc with DIMTXT 5
    (r 15): AutoCAD moves group 10 from 60 to 120 deg and 11 to (+37.6, -0.18) from the centre, OpenCAD2D keeps 10 at
    60 deg; (b) FROM then a direct distance at <Offset> loses Z (LINE 10,20,7, FROM 0,0,3, 5: AutoCAD Z 1.04406,
    OpenCAD2D 0). Gemini weekly quota spent (G3 resets 2026-12-16); new packages wait for it.
  - (done, 2026-12-09) int40: fz41 (FROM offsets keep Z as AutoCAD 2021: a direct distance from the base point, and
    typed @x,y / @x,y,z / x,y,z / @d<a offsets; parked item (b) of int39) (+ review nits at merge: polar offset test).
    F3INT40A: build; unit 22448/22449; wpf 4998/5000; plugins 170 + 135; remote 484; pystubs 77; mcp 862; python 1880
    both runtimes; csharpier green. MERGED to main. Left: DIMARC text fit (int39 item (a)). Gemini weekly quota spent.
  - (done, 2026-12-12) int41: da68 DIMARC text fit on a short arc, nit41 entmod notice timing + TT probe, audit68
    annotative scaling and audit69 Visual LISP ActiveX/vlax turned into packages. Merged: da68, vx69a, nit41 (R5 parked:
    PEDIT Open then Close in one command leaves the hatch disassociated; AutoCAD keeps it, ("R5-AFTER" 1 1)), vx69b,
    an68b, vx69c, vx70m, an68a (r3), an68c (+ merge fix: ATTRIB paper orientation read from the original), ht70 (picked
    vs Select-objects loops by the Derived flag only, as AutoCAD 2021), ghac69 (GeometryHelper 78339b6b: DWG read/write
    of the 13 annotation scale context classes; Lib f010b2b7), System.Text.Json 10.0.16 (NU1903: CVE-2026-128145,
    CVE-2026-136570), int41 seam fix (paper-orientation INSERT turns about its context position). Parked rows: a
    model-space ATTDEF draws its default value where AutoCAD 2021 shows the tag (ANNORESET 10 = 312.5 vs 120.833,
    .claude/tmp/an68bc-review-acad/p1.out.txt); Align/Fit TEXT made annotative where AutoCAD makes them non-annotative;
    ANNOAUTOSCALE per space and frozen-in-viewport layers; LISP SUBR print names (lower case, separate aliases);
    GeometryHelper: a hooked LEADER written to DWG keeps the DXF hook vertex so AutoCAD drops the hook (74/75) and
    rebuilds its default context, and a multiline attribute context in R2018 comes back 2.45 higher (699.95 vs 697.5)
    (.claude/tmp/ghac69-rv/r2/); AttributeAt scales a non-context attribute about the INSERT's position, not its context
    position (unmeasured); THIRD-PARTY-NOTICES does not list System.Text.Json / Encodings.Web (MIT).
  - (done, 2026-12-12) int42 -> OpenCAD2D 3.0.0 + GeometryHelper 13.18.0: audit70 script/command-line (12 rows) -> a70a
    (dispatcher, SCRIPT, UNDEFINE/REDEFINE, RSCRIPT full path, REINIT, Repeat label), a70b (EXPERT 1-5 incl. DXFOUT at
    2, '-PAN, -INSERT in scripts, MULTIPLE; row 7 OOPS reverted to the copy-based OOPS); audit71 hyperlink/DWGPROPS/XDATA
    (15 rows) -> a71oc (HYPERLINKBASE, -HYPERLINK, XDATA checks), gha71a (GH drawing properties). CI: ci42 (two tests
    used the txt TrueType font AutoCAD installs), ci43 (canvas bands never on 2-4 processors: product bug), CI runs every
    suite (main green from 0e83e039, first since int32). GeometryHelper feedback (.reports/feedback/geometryhelper.md,
    report geometryhelper-report.md): items 1-11 done (ghfb, ghifc; live Tekla 2025 probes) and in 13.18.0. Gemini
    paused 2026-12-12 (Claude coders since). Parked: OOPS as a GeometryHelper unerase API (handles, entlast, reactors,
    purged tables: AutoCAD restores nothing); -HYPERLINK Remove on an Area (unmeasured); multi-line Comments in the
    Drawing Properties request (GH now allows them); SummaryInfo getter prefers DWGPROPS when both exist; xBIM temp
    database left by a cancelled open (documented); DXFOUT/PDF replace prompt text vs AutoCAD's PDF wording; hooked
    LEADER DWG write and multiline attribute Y in R2018 (from int41).
  - (done, 2026-12-12) int43 -> OpenCAD2D 3.1.0 + GeometryHelper 13.19.0 (restart prompt
    .claude/tmp/lead/restart-prompt-2026-12-12.md): Lib to GH (gha71b, then 13.19.0); DWGPROPS multi-line Comments;
    THIRD-PARTY-NOTICES System.Text.Json; MCP dynamic blocks (audit .reports/dynblock: DB-1 get/set/reset +
    get_block dynamic, DB-2 define_dynamic_block / make_dynamic; GH ghdb1 lookup-table reader, ghdb2 node ids above
    those INSERTs hold; AutoCAD accoreconsole AUDIT 0 on 8 files); events (audit .reports/events/REPORT.md for the
    maintainer; EV-1+EV-4 command/LISP/sysvar/save events, EV-2 object events, Plugin API 1.8); OLE (the maintainer's
    S42 drawing: OLE-1 Excel presentations drawn, OLEOPEN/OLERESET, OLE menu, GH ghole1; OLE-2A played at the size
    shown, extents 3.4 -> 0.9 s, peak 5.5 -> 3.6 GB); SUBR print names (vx69c L5); test isolation fixes (tmc,
    Row57). F3INT43A/B green but for test-only fixes rechecked on 2497b89e (unit 23004+1). Parked: OLE write-back
    from Excel, Text Size and Convert of the OLE menu; attached get_block dynamic section (G4); vla-getdynamicblock-
    properties and GUI event checks (acad.exe did not start this session); events EV-1b (variables commands change),
    EV-2b (tables, block contents), EV-3 (documents), EV-5, EV-6, EV-7 (Remote/MCP event log); REFCLOSE take-back
    not told; OOPS/2nd entdel new handle (GH); vl-load-com prints VL-LOAD-COM (AutoCAD VL-LOAD-REACTORS); ldata
    history node ids (GH HighestSavedNode); still parked from int41/42 as listed there.
  - (running) Read-only audits 2026-12-06 (from main 4638eba5), each turned into fix packages after: audit9 draw/modify
    commands in Editing/Commands (other1), audit10 Rendering + Mcp (G3; G1 quota), audit11 Wpf + Remote client (G3; G2, G4 quota), audit12 Core top-level files, Plugins/Pythons/Lisps/Spatial/Standards/
    ToolPalettes/Owners/DrawingTemplates/Hatches and src/python (other1); audit13 docs/ guides and CHANGELOG against
    the code, audit14 GeometryHelper Dxf, audit15 GeometryHelper Dwg (all G3).
    audit9 DONE (120 rows, 43 HIGH): fix packages from main on G3: a9mod (Modify/Stretch/Offset/Blend/Overkill/
    Fillet), a9hat (Hatch*/Array*/PgpBasics), a9crv (Revcloud/Spline*/Sketch/Mline*), a9drw (Draw*/Construction/
    Rectangle/Trace/Pedit*), a9blk (Blocks*/XClip/Wipeout/Clipboard/MInsert), a9etc (the rest).
    audit12 DONE (84 rows, 21 HIGH): fix packages from main on G3: a12py (src/python), a12view (CadDocument.*
    viewports/handles, clips, CadPaths, CadProperties, PickIndex; CadDocument.cs rows wait for misc83/84), a12plug
    (Plugins/Owners/ToolPalettes/Spatial/Standards/SheetSetExamples).
    audit11 DONE (68 rows): fix packages from main on G3: a11rem (Remote client), a11ctl (Wpf Controls), a11vm (Wpf
    ViewModels), a11etc (Wpf Plugins/Tools/Rendering).
    audit10 DONE (82 rows): fix packages from main on G3: a10out (Rendering PDF/raster/plot), a10mcpa (MCP plans,
    session, backends), a10mcpb (MCP drawing tools); queued after R1: a10skia (SkiaCanvasRenderer, CadImageCache rows).
    audit14 DONE (111 rows, GeometryHelper Dxf): GH-only fix packages from GH main 9309bed9 on G3, GH worktrees
    D:/GitHub/GeometryHelper/.claude/worktrees/ghdx*: ghdxa (version converter), ghdxb (Engine rest + Reader), ghdxc
    (Database), ghdxd (Entities + Acis); the lead merges to GH main, runs update-lib and brings Lib over.
    audit13 DONE (91 rows, guides vs code): doc-fix packages from main on G3: a13ed (editing.md), a13rest (other
    guides, CHANGELOG); code faults they find come back as CODE FAULT rows for a later fix package.
    audit15 DONE (62 rows, GeometryHelper Dwg): GH-only fix packages on G3: ghdwr (DWG reading), ghdww (DWG writing).
    audit16 DONE (41 rows, GeometryHelper 2D geometry + Tolerance): GH-only fix packages on G3: ghgeoa (Tolerance, arcs,
    edges, circles, splines), ghgeob (polylines, polygons, faces), ghgeoc (transforms, lines, rays, triangles, rectangles).
    audit17 DONE (72 rows + 23 duplicated helpers, AutoLISP second pass): a17ent, a17core, a17sel, a17data running.
    audit18 DONE (104 rows, Editing second pass): a18ses, a18doc, a18snap, a18rest; audit19 DONE (74 rows: Text, Fields,
    DataLinks, Xrefs, Hatching, Fonts): a19txt, a19fld, a19xh. a19txt, a19fld, a18rest, a18ses, a18snap done (review queue);
    a18doc, a19xh done; a17ent r3 in int21, a17core r3 done. audit20 DONE (64 rows + 6 duplicated helpers): a20plt,
    a20rex (G3), a20pdf, a20ss (other1). audit21
    (Display/Styles/Linetypes/Ucs/Dcl) DONE (73 rows): a21dsp, a21dcl (G3), a21sty (other1); audit22 DONE (44 rows, Remote/Settings/Security/Share): a22srv
    (G3), a22cli, a22set (other1).
    audit23 DONE (70 rows, Wpf second pass): a23main, a23vm (G3), a23ui (other1). audit24 DONE (72 rows, Rendering + MCP
    second pass): a24pdf, a24plan (G3), a24tool (other1); canvas rows held for after R1 (a24can). audit25 DONE (122 rows,
    draw/modify commands second pass): a25af, a25go (G3), a25pz queued. audit26 DONE (85 rows, Core top level, Python,
    Plugins): a26core, a26py (G3), a26plug (other1). fixtoolhost (G3): CadToolHost._tools race behind the recurring
    ToolHostTests NRE in Dispose (F3INT21, F3INT22). FOLLOW-UP: dynamic BSAVEAS ~4x base on 50 000 entities (a18doc, accepted); needs a GeometryHelper block-copy API without a drawing scan.
  - PARKED (misc60 review): the row-15 Remote stop test waits a fixed 200 ms before asserting.
  - PARKED (misc50 review): open curves whose depth split fails are shown whole; the midpoint check closed curves use
    could serve them too (DisplayGeometryAuditTests.Row05 pins the old behaviour).
  - NOTE (int15 merge): Liang-Barsky ClipAxis is now in DisplayClipRegion (misc41, ClipLine/SegmentMeets) and in
    DisplayItems (misc50, SegmentTouchesBox, NaN-safe); share one later.
  - PARKED (misc42 review): the reported folder spelling keeps the case of whichever spelling claims first when a recent
    entry differs in case outside the expanded 8.3 part (MainViewModel.PgpR32.cs:1027-1055); no test pins that the
    3 s folder limit starts inside the work item.
  - Running (Gemini, launched by the leader 2026-12-05 16:40-17:30): misc52 (G4, audit2 linetypes/fonts/standards/
    plugins incl. HIGH ApiVersion), misc51 (G3, audit2 Styles), misc53 (G3, audit2 font rows 45,46,56,80,90,93,101,107),
    misc54 (G3, tiles draw grips as the canvas, from fix3/misc47), misc55 (G3, every draw command on UCS Z + ELEVATION,
    PELEVATION, from fix3/misc48), misc56 (G3, VIEWSIZE with no window, from fix3/misc41). Done awaiting review:
    misc49 (1997flowersshopp), misc50 (G2).
  - fix3/int14 MERGED into main (misc31-39, F3INT14 full check 17:37): UnitTest 18682 passed 1 skipped, Wpf 4608
    passed 2 skipped 2 failed (AutoCadReferencePictures menu: known load flake, passed alone; PrintWriterBands: misc39's
    native circles widen band-edge antialiasing, bounds raised in 623c890e, 11/11 alone), Plugins 149, Remote 400,
    PyStubs 77, Mcp 696, pytest 1815 passed 1 skipped on coreclr and on netfx, csharpier 3082 files clean. The font
    measuring flakes of F3INT13 did not show.
  - OPEN (misc48 review): LINE, ARC, PLINE and the other draw commands draw at Z 0; AutoCAD 2021 puts typed points on
    the UCS origin's Z plus ELEVATION as plain CIRCLE now does. Fold in: DrawingElevation (CadCommands.DrawCircle.cs:422)
    reads model space's $ELEVATION in paper space too, where AutoCAD keeps $PELEVATION. Package when room.
  - OPEN (misc41 review): headless (getvar "VIEWSIZE") returns nil, VIEWSIZE is not registered in Core; AutoCAD 2021
    returns 1000.0 on the saved-view drawing. Package later.
  - NOTE (misc42 review): the GetLongPathNameW P/Invoke in MainViewModel.PgpR32.cs repeats a private one in Core
    (CadRemoteServer.Output.cs:357); share it later.
  - misc37 MERGED into int14 (55abbe9a): VPCLIP/MVIEW Polygonal and -HATCH draW share one boundary loop that behaves
    as AutoCAD 2021 (probes in .claude/tmp/misc37-acad). Review nits applied (-HATCH draW Close on the start point pins
    one hatch of area 800, line and arc mode; editing.md says the two differences below). UnitTest
    (PolylineBoundary|PlineArc|Viewport|Hatch|Mview) 796/796, Wpf (Viewport|Hatch|Polygon|Vpclip|Mview) 282/282.
  - PARKED (misc37 review): two vertices, Arc, then CLose on a chord straight back: AutoCAD 2021 writes `Clip polyline
    must have at least 3 vertices.` and `*Invalid*` and ends; ours writes `*Invalid*` and asks again
    (PlineArcOppositeChordTests pins ours). Two vertices, Arc, Enter: AutoCAD adds `*Invalid*` after the refusal, ours
    writes only the refusal (CadCommands.DrawPolyline.cs:555-562).
  - misc39 MERGED into int14 (60603285): circles and arcs drawn as true curves (100 000 circles 496 -> 242 ms, pixels
    the same within 0.5 %), MCP render text takes a pixel-height threshold, Display plots from the attached app and the
    tab menu take the live view. Review nits applied (unused RenderOptions.EveryText removed, docs, CHANGELOG NEW and
    CHANGED, a red-first test for the tab-menu Plot live view, MeasureWidth restored). Lead fix: PlotPrinterTests
    expected 10 sheets, now 99 (misc32). Wpf (PublishWindow|PlotPrinter|LayoutTabMenu) green, PyStubs 77/77.
  - misc36 MERGED into int14 (4f8d9de8): the font-measure flakes of F3INT13 came from a UnitTest calling
    CadRender.Prepare, which set CadTrueTypeFonts.MeasureWidth process-wide; the test moved to the Wpf suite, Core keeps
    measurements per measure and per CadFonts, races fixed. Review nits applied (fresh-scan compare, MeasureWidth
    restored in a finally, LongRunning workers, CHANGELOG line). Filtered UnitTest (Text|Dimension|FontWarmUp) 3011/3011.
  - misc38 MERGED into int14 (50d4c570; GeometryHelper fix3/misc38 9309bed9 fast-forwarded onto GH main, Lib from it):
    annotative objects at a scale they lack draw their default scale (ANNOALLVISIBLE 1) as AutoCAD 2021; an annotative
    INSERT at a supported scale now uses that scale's factor. Filtered UnitTest (Annot|Scale|Text) 2551/2551, Wpf
    (Annot) 123/123. PARKED (review nit, speed): DxfDBObject.AnnotationScales.cs:656 TryInsertFactorAt calls
    ContextsOfType uncached per annotative INSERT per display build; DxfBlockReference.Shown already caches it.
  - misc35 MERGED into int14 (c01328cd, tests only): zero-spacing hatches and CIRCLE Ttr/_tan on old-style 2D
    polylines pinned; review nit: the 90-degree DXF row and spacings within 1e-12 of the offset draw nothing where
    AutoCAD 2021 fills a DXF hatch solid (deliberate, said in the test, docs and CHANGELOG). Filtered UnitTest
    (Hatch|Circle|Polyline) 1052/1052.
  - PARKED (misc35 review, needs both repositories): a pattern line of dash period 0 next to a valid line: AutoCAD
    draws the valid line, ours draws nothing (DisplayBuilder.cs:4772 returns Empty for the whole hatch; GeometryHelper
    DxfHatch.Explode.cs:753/834 would draw the zero-period line continuous). Skip that line in ReadPattern and in
    GetHatchLinesData.
  - PARKED (big2 review): UCSVP and UCSFOLLOW are kept per viewport in the drawing by AutoCAD; ours are app-wide "Not saved".
  - PARKED (big2 review): measure whether AutoCAD 2021's ribbon Dimension Style box asks before discarding overrides.
  - PARKED (misc27 review): TRIM Fence/Crossing over a linear dimension writes nothing; AutoCAD writes `Cannot TRIM this object.`; Quick mode erases vs trims unmeasured.
  - PARKED (big1 review): Add Vertex / Remove Vertex on multileader grips (acdb24res lists them).
  - PARKED (misc26 review): Ș/Ț, decomposed accents, ΆA, fullwidth forms in -PURGE Regapps order.
  - PARKED fix3/ghvp (three rounds; branches kept: GH fix3/ghvp 842ebb4a, OpenCAD2D fix3/ghvp 7b10769c; reviews in
    .reports/gemini/fix3-ghvp/REVIEW*.md): DWG writer fills missing tables (VPORT/*Active, LAYER/STYLE by name),
    handles for ownerless entities, 72 = 1000, corpus byte-equal. Blocker left: a DXF with user blocks but no
    BLOCK_RECORD table (any R12 DXF with a block) writes a DWG whose block entities land in model space and INSERTs
    point at no block (accoreconsole: BTR Id invalid); fix = a BLOCK_RECORD per block without one, owners set before
    the orphan pass, R12 INSERT test, AUDIT 0. Then UCSICON on a tables-less drawing saves.
  - DONE (fix3/arrpe): ARRAYPATH along an ellipse or spline makes separate objects even at ARRAYASSOCIATIVITY 1 (an associative path array
    takes a line, arc, circle or polyline only): full support later.
  - Investigations 2026-12-04 (PS-001 as installed 2.4.1): dimensions in block zw$DF47 drawn off place (right after
    EXPLODE), 8 HATCH shown that AutoCAD does not show; DONE (.reports/gemini/dim-block-ps001,
    hatch-ghost-ps001): hatch = a pattern with no line inside the boundary drawn by its boundary (fix3/hatch0, MERGED
    int2); dimension = group 12 (DimBlockPosition) lost by the DWG reader and ignored by DisplayBuilder, EXPLODE keeps
    the 1.0 picture (fix3/dim12, GeometryHelper + OpenCAD2D, MERGED int2).

- RELEASED 2.4.0 2026-12-03 (Plans H, N, P, B, L, E merged). RESUMED 2026-12-03 (the maintainer): HOLD lifted. Coder work goes to Gemini (gemini-4-neon-high) through agyp (agy-parallel, profiles nguyenthanguth1/2, one job each), every Gemini branch is reviewed by a reviewer agent before merge; when the Gemini quota runs low, Claude coder agents as before. Then release 2.4.0 when Plans H, N, P, B, L, E are all merged.
- PLAN H + N (the maintainer, 2026-12-02; reviewed against this list). H: help for people and for AI agents, instead of
  a .chm (decided: no .chm; AI clients cannot read it, Windows blocks a downloaded one, AutoCAD 2021 itself uses HTML
  help). N: .reports/opencad2d-mcp-feedback-v2.3.md (2.3.0 tested in Antigravity, --attach). Agents: coder H1 + H5,
  coder H2 + H3, coder N1-N3; each a worktree, a reviewer pass, full check, merge. Every public change updates its
  guide and CHANGELOG (## Unreleased).
  - [x] (MERGED ui/H1, review fixed 564ee69b, full check green but one keyboard-state test that passed alone) H1 HELP command and F1, as AutoCAD 2021: HELP (also 'HELP transparent, and F1) opens the guide in the browser
        (https://nguyenthanguth.github.io/opencad2d/guides/presenter/index.html); F1 or 'HELP while a command runs
        opens the guide page that documents that command when one is known (a map command -> page#anchor built from
        docs/presenter/*.md headings, else the index). No new button (a "?" button is new UI: design first, later).
        Check: Core tests (HELP asks the host to open the address; the map gives editing.html#... for LINE, the index
        for an unknown command), a Wpf test that F1 runs HELP without ending the running command; no browser opens in
        tests (the host's opener is faked).
  - [x] (MERGED eb2b4b08) H2 MCP help for agents: a `help(topic)` tool (no topic: the list of topics, one line each; a topic: that
        section of docs/presenter/mcp.md as Markdown) and MCP resources opencad2d://guide (the whole guide) and
        opencad2d://guide/<topic>; the guide is embedded in OpenCAD2D.Mcp.exe at build from docs/presenter/mcp.md
        (one source, no copy to keep in sync); the server Instructions name `help`. Check: Mcp tests (topics list
        equals the guide's ## headings in order; help("registering-it") returns that section; an unknown topic says
        so and lists the topics; resources list and read), read-only allows help.
  - [x] (MERGED eb2b4b08) H3 MCP_README.md beside OpenCAD2D.Mcp.exe (installer + publish output): what the server is, the five
        arguments, two mcpServers blocks (--attach, --file), Copy MCP Config, the help tool, the link to the full
        guide; short (under 80 lines). Check: the installer script lists it; tools/installer/check-mcp-publish.py
        asserts it is in the publish folder.
  - [ ] H4 (later, not now) offline HTML help folder in the installer, F1 falls back to it with no network.
  - [x] (MERGED website 5ed1244, pushed) H5 opencad2d.com/llms.txt (the website repo): what OpenCAD2D is, links to the guides as Markdown sources
        (GitHub raw docs/*.md), the MCP guide first. Check: website vitest for /llms.txt (200, text/plain), layout
        test unaffected.
  - [x] (MERGED mcp/N: review fixed, frame keeps the model still, AutoCAD probe: Defpoints never plots, a no-plot insert hides its whole block) N1 plot_pdf and publish_pdf take `plot_style`: "monochrome.ctb", "grayscale.ctb", the name of a table in the
        drawing's plot style folder, or "none"; for this output only (the page setups and the drawing are not
        changed, nothing to undo); lineweights kept. Uses the core's CadPlotStyles (as PLOT's plot style table).
        Check: a red layer and an object with a direct colour both come out black in the PDF with monochrome.ctb,
        grey levels with grayscale.ctb; layer colours unchanged after; an unknown name is refused with the list.
  - [x] (MERGED mcp/N) N2 edit_viewport(handle, frame?, center?, scale?, freeze_layers?, thaw_layers?, locked?): changes a viewport
        of a layout in place, one undo step, as Properties / grips do in AutoCAD; set_viewport_scale kept as it is.
        Check: frame moved and resized with the view centre kept (unless center given), scale kept; VP freeze and thaw;
        a locked viewport's view refused unless locked:false given; refused under --read-only; works attached.
  - [x] (MERGED mcp/N; PLOT, EXPORTPDF, PUBLISH now leave out Plot-off layers as AutoCAD) N3 render_png `plot_preview: true` (a layout or model): draws what a plot draws: no layer with Plot off
        (Defpoints), no non-plotting objects, the plot style (the page setup's, or `plot_style` as in N1), paper
        white; default false keeps today's picture. Check: a viewport frame on Defpoints is in the picture without it
        and not with it; a monochrome preview has no coloured pixel.
  - [x] (GeometryHelper e4895598 merged after review (Gemini), Lib updated. FOLLOW-UP (Gemini job gemini/lisp-defpoints-entmod): LispDrawing.RecordMod.cs ~253 `(entmod ... (290 . 1))` on Defpoints returns the list though nothing changes; AutoCAD returns nil) (found by N, GeometryHelper writer) add_layer "Defpoints" with plot on writes no group 290 = 0; AutoCAD 2021 discards such a DXF ("Invalid AcDbLayerTableRecord plot flag for DEFPOINTS"): the writer (and the layer table) must keep Defpoints' plot flag off.
  - [x] (DONE 2026-12-03, Gemini, two reviews: 16 interleaved pairs, median <= 1.16x, up to 3 batches; 10/10 under load, a 1.19x slowdown fails 5/5) Flaky under load: DisplaySpeed20Tests.ARegenOfLinesOnThreeLayersInTurn_TakesAboutAsLongAsOfLinesOnOne fails on main too at ~70 % CPU (limit 0.08-0.10 s against 0.09-0.12 s runs); make it compare ratios or move it into the Timing trait.
  - Not taken: the block library (the maintainer: later); a .ctb editor.
- PLAN L + E (the maintainer, 2026-12-02: .reports/opencad2d-mcp-feedback-v2.3-large-dwg.md and -editing-ux.md; a user's
  55 MB DWG, 10 699 model entities, 367 layers, 40 670 blocks holding 961 305 entities, MCP --attach). Root cause found
  by the lead: attached, several tools copy the WHOLE drawing over the Remote pipe: CadRemoteDocument.GetDatabase()
  sends the drawing as DXF text (McpKit.Snapshot: render_png, plot_pdf, publish_pdf, export_*, timings, dump...;
  RemoteBackend.ViewportsOf / FindAll for viewports; add_hatch by handles), and GetObjects of a layout (info,
  count_entities, query_entities, get_texts, get_dimensions, bounds) carries what the entities need: 765-892 MB,
  over the pipe's 512 MiB cap, 60-90 s each, and the session runs one call at a time so light calls queue behind.
  Release (the maintainer, 2026-12-02): only when ALL of Plans H, N, P, B, L, E are done (one release).
  Measure on the real drawing D:\OpenCAD2D-test-mcp\261113 ...REP.dwg (the file of the feedback; the maintainer allows
  editing and saving it in place; never copied into the repository); unit tests in the repo use small drawings built in code. Order: L0 first (spec), then L1-L3 and E1-E3 in parallel.
  - [x] (DONE: .claude/tmp/plan-L/spec.md, packages P0-P12 in its section 7, decisions D1-D6 in section 10) L0 Spec (leader): which tools take the whole drawing attached and what each really needs; the new Remote
        operations (query with filter + paging + count, info/statistics, bounds of a page or of handles, objects by
        handle including viewports, render/plot/export done in the app writing a file or returning PNG bytes, timings
        in the app) with their wire format, compatibility (Remote is a public NuGet package: add, never break), and a
        test drawing generator. Check: the spec lists every McpKit.Snapshot / GetDatabase / GetObjects(layout) caller
        with its replacement; numbers on a generated 10k + 40k-block drawing before any code.
  - [x] (MERGED: spec package P1, remote/L-features: hello features, CadApplication.Features, McpSession.HasFeature, tests/Shared/BigDrawing.cs) L-P1 groundwork.
  - [x] (MERGED remote/L3-objects 464601b2: review fixed (anonymous/dynamic, stub commit refused, dynamic Width kept); real DWG get_entity 0.02-0.42 s, get_block 0.04-0.74 s a page) L-P3 objectsShallow, commit.shallow, paged block op (spec 3.3).
  - [x] (MERGED b5512a7d: remote/L1-find 403396ae done, full check green but one font test under load; real DWG info/count/query/get_texts/get_dimensions OOM -> 0.01-0.19 s warm (first call 17 s cold = display list); review fit to merge, 7 small fixes being made) L1 Queries in the app: info, count_entities, query_entities, get_texts, get_dimensions, bounds filter, count and
        page in OpenCAD2D.exe; only the page crosses the pipe; bounds computes only the page (or uses the display
        list's boxes). Check: on the generated drawing attached, each answers in under 2 s with page_size 5 and the
        message stays small (a test asserts the bytes); results equal the file backend's on a small drawing.
  - [x] (MERGED remote/L2-output d2a1165a: review fixed incl. GeometryHelper 0642bbec (Audit(false) no longer erases), plot_style/plot_preview threaded to the app; render_png real DWG 9.9 s first, 0.3 s after) L2 Output in the app: render_png, plot_pdf, publish_pdf, export_svg/json/graph, timings, dump_drawing run in
        the app's process (the app already renders: app_screenshot 4 s); the PNG bytes or the written file's path come
        back. Check: render_png attached on the generated drawing under 10 s, no GetDatabase call (a test counts the
        Remote operations used); pictures equal the file backend's on a small drawing.
  - [x] (DONE 2026-12-03: P3, P4, P6, P7, P8 merged; P12 guard merged (Gemini, two reviews): every MCP tool attached asks no database op) L3 No whole-drawing copy left: viewports and any handle read by handle (a Remote op that returns objects by
        handle, viewports included); add_hatch(handles) builds the hatch in the app from those handles. Check: a test
        that fails when any MCP tool calls GetDatabase attached (except an explicit export of the whole drawing),
        add_hatch by handle on the generated drawing under 2 s.
  - [x] (MERGED, P8: 3.5 MB list -> pages; a slow filter refused after 1 s) L4 list_blocks and list_layers take page, page_size, filter (wildcard on the name), sort ("name" | "entities"),
        and say the total. Check: 40 670 blocks listed 50 at a time; filter "1F*"; sort stable with a full tie-break.
  - [x] (MERGED f5ac0aff: fix/E1-copy, copy 12.0 s -> 0.96 s on the real DWG; stretch/trim/extend ignore the user's selection) E1 copy attached fails ("The command did not take the objects... Copy mode = Multiple", "1 found" for 3
        handles): fix the tool (prefer the Remote edit API, as move/rotate/scale, over typing COPY). Check: copy of 1
        and 3 handles attached and on a file, with COPYMODE 0 and 1; one undo step. (Candidate for 2.4.0.)
  - [x] (DONE in P5: Standard mode answers the edge prompt) (found by P2, for P5) the trim and extend tools cannot work in TRIMEXTENDMODE 0 (Standard): the command asks its edges first and the tool's first point is taken as an edge ("changed nothing"); type mOde Quick or an Enter for edges.
  - [x] (DONE 2026-12-03 with P10, the GeometryHelper placer fix e698aaf3 and P11 8597f708: add_layer redraw 0.00-0.02 s, add_rectangle 0.31 s, erase of 5 0.65 s, set_properties 1.44 s; LEFT: move of an INSERT 5-7.5 s; P9 DONE: .claude/tmp/plan-L/P9-report.md; P10 MERGED perf/E2-fixes 3cc7f11e+14fdd354 (add_layer redraw 7.8-10.2 s -> 0.02 s, redraw after an edit 0.3-0.8 -> 0.1 s, bounds 0.3-0.67 -> 0.1-0.17 s); GeometryHelper placer fix running (perf/placer-keep + perf/gh-placer); P11 D4(a) + undo cap after P10 merges) E2 Edit speed attached on a large drawing: add_layer 11 s, add_rectangle 13 s, erase of 5 objects 35 s,
        undo/redo 5 s, 248 s of CPU for 15 small edits; the UI thread blocked 1-3 s at a time. Profile on the generated
        drawing (dotnet-trace or Stopwatch probes, in a test host, no window) where the time goes (display list
        rebuild, extents, spatial index, undo snapshot, the pipe); make an edit of a few objects update only what
        changed. Check: timings before/after per tool on the generated drawing (target: each under 1 s), results
        unchanged, the existing speed tests green.
  - [x] (MERGED P5 after review: undo, redo, undoGroup and offset ops, history unchanged; first offset 12.2 -> 0.95 s; LEFT: commit-based tools (copy, move) keep their own busy wording; add_table and other tools typing their own command still write on the command line) E3 No typing on the user's command line for the tool's own steps: run_plan's group (UNDO BEgin/End), undo,
        redo, offset and copy go through Remote operations that do not echo on the command line or the history; while
        the user has a command running, a tool that would type refuses with "The app is busy with a command of the
        user: ..." instead of cancelling it (check what RunFixed does today). Check: command_history after a run_plan,
        undo, redo, offset holds none of those lines; a tool call during the user's LINE leaves LINE running.
  - [x] (P11 MERGED e7168425 after two reviews: GC pause per edit 0.4-2.5 s -> 0.55-0.72 s, add_line 0.11-0.24 -> 0.10 s, burst threads +66 -> +12, spare buffer let go after 30 s, undo budget 1 GB of text/8 (deterministic); undo kept read ahead (0.00-0.02 s), redo of a large drawing 1.2-4 s. LEFT: a burst still reaches the heap cap (queued raw arrays); move of an INSERT 5-7.5 s; few-core machines pack on one thread (ProcessorCount/4)) E4 Memory: 17-21 GB working set for the 55 MB DWG. Measure on the generated drawing (40k blocks, 1M block
        entities) what holds the memory (display lists of every block definition built up front, tessellation,
        undo copies, the DXF text of GetDatabase); build block display lists lazily (only blocks inserted or shown).
        Check: working set before/after on the generated drawing, open time, regen time, pictures unchanged.
  - [x] (MERGED fix/C1-clipboard 4ef7a93d: the crash was already fixed in Nov 2025; now a held clipboard is told, CUTCLIP no longer erases after a refused copy) C1 TextWindow.CopyLines: COMException 0x800401D0 OpenClipboard Failed reached crash.log when another program
        held the clipboard: retry briefly, then tell the user, never crash (find every Clipboard call in Wpf and treat
        them the same). Check: a test with a clipboard seam that throws COMException. (Candidate for 2.4.0.)
- GEMINI tasks (the maintainer, 2026-12-02: Gemini in Antigravity works beside the lead). Protocol: the lead makes a
  worktree .claude/worktrees/gemini-<task> on branch gemini/<task> and a prompt .reports/gemini/<task>/PROMPT.md that the
  maintainer pastes into Antigravity; Gemini commits on its branch only and writes .reports/gemini/<task>/HANDBACK.md
  last; the lead watches for it, reviews, merges main in, runs the full check and merges (fixes asked in REVIEW.md).
  - [x] (MERGED, Gemini 4adc44cb, lead review, full check green; one timing test green alone) gemini/mleader-esc: MLEADER Esc at the landing prompt leaves a style-only undo step (U1 leftover).
  - [x] (MERGED; round 2 reviewed fit; leftover: _NEW, _QNEW, _RIBBON, _RIBBONCLOSE with no drawing do not strip the _ prefix, MainViewModel.cs ~1377-1390) gemini/no-drawing-commands: RECOVER, DRAWINGRECOVERY, NEWSHEETSET, OPENSHEETSET with no drawing open (U6 follow-up).
  - [x] (Gemini c986008f; review: core sound, but 2 doc lines deleted by mistake, 'UNITS over Remote opens a modal dialog; sent back in REVIEW.md; round 2 fad9e8bf, full check green but DisplaySpeed20 (flaky on main too under load); MERGED) gemini/transparent-settings: STYLE, DIMSTYLE, PTYPE, BASE, MATCHPROP buttons transparent as AutoCAD's macros (U1 L4); 'UNITS shows the Units dialog over the running command.
  - [x] (Gemini bb4fb9de; review: PyStubs count, Cancel deletes a finished PDF, docs claim unreachable paths; sent back in REVIEW.md; round 2 1b9d77c6, full check green; MERGED) gemini/exit-publish: closing the app during a background PUBLISH (V12); a skipped settings save told to the user (V8).
  - [x] (Gemini 2ed2bb7e; review: fit to merge; lead narrowed the refresh + wording; full check green but 2 timing tests under load (DisplaySpeed20 passes and fails alone at 69% CPU, branch touches no regen code); MERGED) gemini/sysvdlg-leftovers: V7/V10 leftovers: IMAGEFRAME/XCLIPFRAME/WIPEOUTFRAME not live in SYSVDLG; angle/point box rounded; old STA window tests not closed.
  - [x] (Gemini ee1e33cf; review: Properties launcher, Insert Reference launcher and SYSVDLG cancel in AutoCAD (acad.CUIX); idle case lost the command echo; sent back in REVIEW.md; round 2 70950ec7, full check green; MERGED) gemini/transparent-buttons: Pan, ID Point, Quick Calculator (and the audit of other buttons) no longer cancel the running command (U1 M1).
  - [x] (MERGED: Gemini c331188d, lead review, full check green but one unformatted line fixed by the lead) gemini/clipboard-quiet: MTEXT editor and SYSVDLG tell a busy clipboard; tests off the real clipboard.
  - [x] (MERGED: Gemini 9f5c2367 + lead coder f51d0f17, AutoCAD probe: SCALE keeps the tie; entmod to the centre unties here where AutoCAD keeps it tied reading 0 (parked); full check green) gemini/entmod-dim: entmod of a DIMENSION draws a zero dimension as AutoCAD 2021; a refused entmod leaves no orphan *D block (V6 leftovers).
  - [x] (MERGED: Gemini 2241880a + lead coder round 2 90982c72..218c59a0, full check green) gemini/esc-audit: MLINE/MLSTYLE make Standard before the first prompt; audit of the draw commands for steps left on Esc/Cancel.
- PLAN P + B (the maintainer, 2026-12-02: .reports/command-preview, .reports/save-format-file). Queued: started when a
  coder slot of Plan H + N frees (cap 3 working agents).
  - [x] (MERGED 2026-12-03 after two reviews: real text in drag ghosts, far-from-origin and pan exact, outlines released) P1 Command previews as AutoCAD 2021 (branch ui/P1, coder). Cause found: the drag ghost (src/OpenCAD2D.Wpf/
        Controls/CadGhost.cs ~442) draws a TEXT/MTEXT as its bounding box, so MOVE and COPY drag magenta boxes where
        AutoCAD drags the words (app.png vs cad.png). Audit every preview against AutoCAD 2021 (accoreconsole cannot
        show drags: AutoCAD's help for DRAGMODE / COMMANDPREVIEW / DRAGP1, the GUI with our PID only if needed):
        MOVE, COPY, ROTATE, SCALE, MIRROR, STRETCH, ARRAY*, ALIGN, grips (move/rotate/scale/mirror/stretch), INSERT,
        PASTECLIP, and what each kind looks like dragged (text and mtext as strokes, attributes, dimensions, hatch,
        solid fills, images, blocks, viewports). Fix what differs; keep drag speed (time the ghost of a 900-entity
        selection with many texts before and after; text strokes from the display list already built, not re-laid
        out per mouse move). Check: tests that the ghost of a TEXT is its strokes (not 5 points of a box), per kind
        found; timings before/after; self-check screenshots offscreen.
  - [x] (MERGED, fix/B1 fcc5a3af, lead review) B1 Two "x.bak" rows in Explorer after a second save (image2.png). Checked 2026-12-02: the folder holds one
        .dwg and one .bak; Explorer's view is stale. Save puts the file in place with File.Replace (ReplaceFile,
        CadDrawingFile.PutInPlace): Explorer misses its change notices (the .dwg row is renamed to .bak, the old
        .bak row stays, the new .dwg never shows) until F5. Fix: after a save (the replace and every fallback path),
        tell the shell the folder changed (SHChangeNotify SHCNE_UPDATEDIR on the folder, or SHCNE_RENAMEITEM +
        SHCNE_CREATE), keeping the atomic File.Replace; harmless where shell32 is missing. Check: a test through a
        seam that a save with ISAVEBAK 1 notifies the folder once; the maintainer confirms in Explorer from the
        installed app (left to the maintainer).
- [x] System Variables window (SYSVDLG), the maintainer's request of 2026-11-30: DONE (feat/sysvdlg, two review rounds;
      design board SYSVDLG v235). Every variable with value, kind, kept in (Drawing / App / Not saved), read only and a
      description of our own; search, chips, Set through SETVAR's rules silently (sysvar reactors, no command reactors,
      one undo step for a drawing variable); live update; Manage tab button. Open 35-45 ms for 310 variables.
- [x] Text Window and command history selection (.reports/text-window): merged 2026-11-30 22:20.
- HAND-OVER 2026-12-01 ~10:00 (weekly usage 98%, the maintainer switches accounts). Main 9c08b864, pushed; the run
  copy D:\OpenCAD2D-run is published from it. Merged since 2026-11-30: Review 2 V1-V15, Text Window, tiled viewports
  (items 1-3), UI review U1 fixes. Open, in order:
  0. 2026-12-01 (new account): U2 MERGED (round 2 + review fix 490c7875: PDFOSNAP in MoveUcs; full check green;
     the run wrote settings.json maximized true->false once, restored by fullcheck, source not found: watch M1's check); U3 review DONE (.claude/tmp/review-ui/U3.md: M1
     Annotation Scaling split label, M2 Text Height box not TEXTSIZE, L1-L7; fixer queued for a coder slot);
     U4 review DONE (U4.md: M1 Restore runs -VPORTS Restore not Toggle, M2 Model Viewports on a layout; L1-L6);
     U5 review DONE (U5.md: H1 Model of a new drawing plots 25.4 mm/unit not Fit; M1/M2 page setups and their
     space); U5 fixer DONE 66835aee (+ GeometryHelper fix/plotsettings-modeltype bb164030 in Lib, to merge into GH main first);
     U5 round 2 DONE d8042513 + 5c5882a8 (2.2.0 overload kept); GeometryHelper 13.17.0 = 3a087e4b on its main, NOT pushed
     or on NuGet yet (push + publish before the next OpenCAD2D release); U5 MERGED 2026-12-01; U6 review DONE (U6.md: M1 closing several drawings switches the shown one, M2 Drawing Utilities and Sheet Set
     entries missing from the application menu; L1-L7); U7 review DONE (U7.md: H1 Model annotation scale list holds only 1:1 in new drawings, M1 ORTHO/POLAR both on,
     M2 prompt options not clickable, M3 toggle menus, M4 missing status buttons; L1-L7); U8 review DONE (U8.md: H1 eight kinds show only General in Properties, M1-M4 rows missing, Layer manager acts on
     one of several chosen layers; L1-L7); U9 review DONE (U9.md: H1 eight kinds have no grips, M1 layout tab menu, M2 SPACETRANS item runs CHSPACE, M3 no
     selection preview, M4 image/PDF drop; L1-L7); U10 review DONE (U10.md: M1 DIMSTYLE Override, M2 dialogs not one undo step, M3 New
     style kept on Cancel, M4 Drafting Settings tabs; L1-L7). All ten UI areas reviewed: fix queue F1-F8 below. Brief for UI reviewers: .claude/gk/leader/ui-review-brief.md.
  1. ui/U2 (worktree .claude/worktrees/U2): Insert tab fixes 261f9dff reviewed "fit to merge"; round 2 is the WIP
     commit 7d6cc797 (main 9c08b864 merged in, CHANGELOG union, Home gallery label "Blocks from Libraries"), all six
     items EDITED BUT NOT BUILT OR RUN: (a) CLIP hands a viewport to VPCLIP (test
     Clip_SendsAViewportToVpclip_WithTheViewportPicked); (b) editing.md says 396 commands; (c) FRAME KeptIn(NotSaved)
     (rows in SystemVariableSetFromTextTests); (d) FRAME takes ImageFrameRefused on R12 (test assumes
     new DxfDatabase("AC1009") has no named object dictionary); (e) PDFFRAME/PDFOSNAP one replayed SettingChanged record
     each via AlsoRecording(..., alone: true), no drawing copy; MoveUcs keeps a replay only for FRAME's mixed step;
     (f) ImageFrameOption removed, firmer frames test. To do: build -warnaserror --no-incremental (a `using
     System.Globalization` in MainViewModel.RibbonBoxes.cs may be unused), run ClipAdjustFrameTests,
     SystemVariableSetFromTextTests, InsertRibbonTests, RibbonInsertPanelsTests, HatchTabLoopTests, csharpier format,
     optionally mention viewports in app.md:1295's Clip sentence, reword the WIP commit, full check
     (fullcheck.sh U2 on a fresh detached worktree), a short review of round 2, merge into main.
  2. UI review U3-U10 (item below), findings to .claude/tmp/review-ui/Un.md (U1.md and U2.md are the model), a fixer
     per area, a review of each fix, full check, merge.
  3. Leftovers (Low, parked unless cheap): see "Review 2 and UI leftovers" just below.
  Rules in force: at most 2 coder agents with builds at once (machine ran out of commit memory 2026-12-01 04:33:
  apps crashed; .claude/memory/commit-exhaustion-2026-12-01.md); fullcheck.sh now kills the whole process tree on a
  step timeout, python step 60 min; every python call names a script file (never `python -`, never `python3`: the
  Store alias); TEMP=TMP=D:/GitHub/opencad2d/.claude/tmp; Bash not PowerShell; no real clipboard, no desktop
  capture, no windows; review before merge; merge main into a branch and run the full check before merging;
  stash PROGRESS.md only when dirty; PROGRESS.md at the start and end of each task, never committed alone.
- Review 2 and UI leftovers (Low unless said):
  - V6: a refused entmod of a shared dimension leaves an empty orphan *D block; zero-length DIMENSION via entmod
    (AutoCAD draws 0, we refuse).
  - V7/V10: angle and point boxes of SYSVDLG still rounded; app-kept variables set over Remote raise no signal;
    IMAGEFRAME/XCLIPFRAME/WIPEOUTFRAME recorded as TableChanged so the window misses them; old STA window tests
    never close their window.
  - V8: no user note when a settings save is skipped; CadLaunchChannel has the Stop pattern V8 fixed in Remote;
    not reviewed yet: Display/, Styles/, Fonts/, Linetypes/, CadStandardRun rest, CadSpatial.Free, CadToolRun,
    CadPlugin.
  - V9: the window's history sync still lays out the box per (command) in a CMDECHO 0 routine.
  - V11: SaveCommandUse / SettingsChanged still write the whole settings (a second running copy can lose changes).
  - V12: ConfirmExit / AskSaveBeforeExit do not hold back while IsPublishing; no test pins pip --no-deps.
  - V13: -TEXT / -MTEXT not registered (check AutoCAD 2021 first); the app feeds a whole line at any String prompt,
    scripts and MCP only where TakesSpaces.
  - Tiled viewports: RENAME or -VPORTS Delete of a saved configuration zooms back to the tile's stale view; tiles
    may draw the old drawing's handles for one pass after a switch; Grips() sorts the whole selection per pass;
    untiled model label still [-][Model] (AutoCAD [Top]); tile grips plain/cold only; the Viewports DIALOG's Four:
    Right/Left await a look at AutoCAD's own dialog.
  - U1: DONE (d32b2eea, 4b544724; pinned by misc34) View tab Quick Calculator and Navigate buttons still end the running command; MLEADER Esc at the landing
    prompt leaves a style-only undo step; transparent STYLE/PTYPE/BASE/MATCHPROP absent in the core.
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
- [x] (DONE, audit1 2026-12-05: M1-M5 merged) MCP feedback of a user (.reports/opencad2d-mcp-feedback.md, the maintainer 2026-12-01; tested 2.2.0 attached
      from Antigravity). Checked against main 9c08b864: 1.1, 1.2, 2, 3.1, 3.3, 3.5 and 3.6 are real; 3.2 and 3.7 are
      already done (run_plan fills $id.path inside arrays since 2.2.0: PlanRunner.Fill walks JsonArray), only the tool
      text does not say so; 3.4 is a new feature. Plan, each item a test red first, a review, a full check, a merge:
      M1 packaging and connection (branch mcp/M1, coder; DONE 7f16db2d, full check green but one Wpf flake
      GripCtrlCycleCanvasTests passing alone; review fixes 73938eef; MERGED into main 2026-12-01; flaky under load, green alone: AutoCadReferencePictures2Tests,
      RemoteServerRestartTests pipe 'Windows error 5'):
        1. 1.1 The setup's MCP server dies at initialize: the self-contained publish of the app puts the runtime pack's
           System.Text.Json and System.Text.Encodings.Web 8.0.0.0 in the folder the server's deps.json wants 10.0.0.0
           of (ModelContextProtocol.Core 2.4.0). Make the folder hold one version both programs run on (lead: the app
           references System.Text.Json 10.0.13 too, so the publish keeps 10; or the server publishes to its own folder,
           which breaks configs that point beside OpenCAD2D.exe). -> verify: make-installer.ps1's publish step into a
           scratch folder, file versions of both DLLs 10.x, OpenCAD2D.Mcp.exe answers initialize + tools/list over
           stdio (script file), the app starts headless check unchanged; build.yml or a test guards it.
        2. 2 server_status in file mode with no drawing: the problem text also says "to work on the drawing open in
           OpenCAD2D, start the server with --attach"; docs/presenter/mcp.md opens with a config example naming
           --attach, --pid, --allow-scripts, --read-only. -> verify: Mcp test of the text; docs build.
        (1.2, the run copy missing OpenCAD2D.Mcp.dll and its packages, was publish-run.sh copying the app's bin only:
        fixed in the leader script 2026-12-01, not in the product.)
      M2 tools (branch mcp/M2, coder; DONE 5f198b23, full check green; review fixes 08cd3e2a; MERGED into main 2026-12-01):
        3. 3.1 add_attribute_definition takes justify (add_text's list and meaning: at is the point the words stand
           about) and rotation, as ATTDEF does. -> verify: a MC attribute of 1, 2 and 3 letters centred on its point
           (measure the inserted ATTRIB's box); round trip through DXF.
        4. 3.5 plot_pdf takes box [minX, minY, maxX, maxY], a Window plot as PLOT's Window, with scale or fit as now.
           -> verify: two boxes of one model space plotted to two PDFs at 1:100 on A3, each holding only its part (read
           back the PDF text); accoreconsole -PLOT Window for AutoCAD's placement.
        5. 3.2/3.7 run_plan's text and mcp.md say a reference also works inside an array, with the example
           "handles": ["$c1.handle", "$att1.handle"]. -> verify: a plan add_circle + add_attribute_definition +
           define_block + insert_block_with_attributes, and one add_line + array_rectangular, each one undo step.
      Order (the maintainer 2026-12-01): finish M3, M5, M4 next, before F4-F8; then build the setup
      (make-installer.ps1) and tell him: he installs it and tests the MCP work on the installed app. No run copy
      any more (publish-run.sh retired; he deletes D:\OpenCAD2D-run).
      M3 pictures (branch mcp/M3; MERGED 2026-12-01; text values "canvas" (default) and "full"; a numeric threshold not done):
        6. 3.3 render_png and export_svg take background "white" (default, as now) or "dark" (the canvas's ground,
           colour 7 white), so yellow (2) and light grey (9) read. -> verify: pixel test of a colour-2 line on each.
        7. 3.6 render_png and export_svg take a text detail option that draws small text as its strokes instead of a
           solid bar (the canvas's greeking under 5 pixels stays the default). -> verify: a 150 mm text in a 64 m
           view at 1800 px is drawn as strokes with the option (pixel count differs from a bar), unchanged without.
      M4 multi-sheet PDF (branch mcp/M4; DONE e528ff18, full check green on the merged tree; review fixes bde4b371; MERGED 2026-12-01; MCP M1-M5 all merged):
        8. publish_pdf(path, sheets, overwrite): one PDF, a page per sheet, as PUBLISH to a multi-sheet PDF (reuse
           Core/Plotting CadPublishList/CadCommands.Publish, not a second plot path); each sheet takes plot_pdf's
           layout, box, paper, scale, fit. Written last in a plan, refused with --read-only, attached server plots the
           app's drawing in its own process as plot_pdf does. -> verify: model space with KT-01..KT-03 frames, three
           box sheets at 1:100 on A3 give one PDF of 3 pages, each page only its frame's words (read back); two layouts
           give 2 pages; a bad sheet refuses the whole call and writes no file.
      M5 "Copy MCP Config" in the app (the maintainer 2026-12-01; design first):
        9. Design: one button "Copy MCP Config" in the Manage tab's Applications panel of the app UI artifact
           (J3yNSVKeLNqd6aJnnVQMZ3), icon + tooltip, and the command-line message. DONE 2026-12-01 (artifact v239; spec .claude/tmp/design-M5/spec.md)
        10. Code (branch ui/M5; MERGED 2026-12-01; left: a clipboard write refused by another program still says "copied"): the button runs a command (MCPCONFIG, OpenCAD2D's own)
           that copies {"mcpServers": {"opencad2d": {"command": "<full path of OpenCAD2D.Mcp.exe beside the exe>",
           "args": ["--attach"]}}} to the clipboard and writes "MCP config copied: paste it into your MCP client's
           settings (mcpServers)." on the command line; mcp.md tells it. -> verify: window-free test with the app's
           clipboard seam (never the real clipboard): the JSON parses, the path ends OpenCAD2D.Mcp.exe and is the
           exe's folder; the button's state with and without a drawing (works with none).
      For the maintainer (not started): 3.4 a block library tool (the maintainer 2026-12-01: later) (a Blocks folder beside the app, list + insert from
      it): which blocks ship, and where; (Copy MCP config and multi-page PDF became M5 and M4.)
      RELEASE 2.3.0 DONE 2026-12-02 04:30 (tag v2.3.0 on 12fab65a; setup, PyPI, NuGet green; opencad2d.com Download serves it):
      GeometryHelper 13.17.0 pushed + tagged + NuGet first, then the OpenCAD2D version, CHANGELOG, tag, release,
      installer/NuGet/PyPI workflows; check opencad2d.com's Download; Telegram him what to test.
      UI review fix queue (2026-12-01, all ten areas reviewed; a coder per item, then a review, a full check, a
      merge; Lows only where small; findings files .claude/tmp/review-ui/Un.md):
        F1 U5 round 2 (.claude/tmp/u5-round2-brief.txt: GeometryHelper 13.17.0 on its main, Lib, H1 flags, Publish).
        F2 (MERGED 2026-12-01; DECIDED: a DXF with no $MEASUREMENT and metric INSUNITS gets
           the metric list) U7 H1 the Model annotation scale list holds only 1:1 (a new drawing gets AutoCAD's 17 scales); M1 ORTHO
           and POLAR exclude each other from the toggles; L1 "<Ortho on>" messages, L2 CANNOSCALE refusal words, L7.
        F3 (MERGED 2026-12-01; left for later: General rows M1, Text Justify, viewport/multileader rows; AutoCAD shows *VARIES* — needs a major version) U8 H1 Properties rows for Point, Spline, Xline, Ray, 2D Solid, Wipeout, Leader, Table and ATTDEF Tag/Prompt;
           M3 rows that refuse every value; M4 Layer manager acts on every chosen layer; M1/M2 rows as far as small.
        F4 (MERGED 2026-12-02; multileader hover menu Lengthen Landing/Add/Remove Leader parked) U9 H1 grips for ellipse, point, xline, ray, 2D solid, leader, multileader, wipeout (stretch/move at least);
           M2 Convert PS to MS runs SPACETRANS; L5.
        F5 (MERGED 2026-12-02; DECIDED: a height typed in TEXT then Esc keeps TEXTSIZE, as AutoCAD) U3 M1 Annotation Scaling split label follows the pick, M2 Text Height box is TEXTSIZE (undone, saved); L1,
           L4, L6 (the "or or" prompt).
        F6 (MERGED 2026-12-02; later: UCSMAN selectable/save-with-viewport/follow boxes not undoable; script chain cap 100) U4 M1 Restore runs -VPORTS Toggle, M2 Model Viewports controls model space only; L1, L3.
        F7 (MERGED 2026-12-02; follow-up: RECOVER, DRAWINGRECOVERY, NEWSHEETSET, OPENSHEETSET with no drawing open, as AutoCAD) U6 M1 closing several drawings keeps the shown one; M2 Drawing Utilities and Sheet Set entries; L3-L6.
        F8 (MERGED 2026-12-02; later: CadFind.Replace public still replaces all; ribbon Set Current of a dim style discards overrides silently) U10 M2 style dialogs, BATTMAN and Find one undo step each, M3 New in Multileader/Table Style kept only on
           OK, M1 DIMSTYLE Override as AutoCAD's <style overrides>; L2-L4.
        Larger, for later (the maintainer's word): U7 M2 clickable prompt options, M3 toggle menus, M4 status
        buttons; U9 M1 layout tab menu, M3 selection preview; U10 M4 Drafting Settings tabs; U8 M1 General rows.
- [x] (DONE, audit1 2026-12-05: U1-U10 reviewed, F1-F8 and the larger items merged) Review of the user interface against AutoCAD 2021 (the maintainer 2026-11-30), after or beside Review 2: every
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
- [x] (DONE: released in 2.3.0) The next release carries the maximise button fix (3e44ef92) with the new work (the maintainer, 2026-11-30: no
      2.2.1 of its own).

## Left to the maintainer (checks that need a real desktop or the AutoCAD GUI)

DROPPED 2026-12-04 (the maintainer: not needed); kept for the record.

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
- [ ] The run copy is retired (2026-12-01): delete `D:\OpenCAD2D-run` (the agent's delete was refused by the safety
      check) and `D:\GeometryHelper-run`; the app is tested from the setup.

## Parked (taken up only on the maintainer's word; details in the long version and .claude/tmp/review)

- Canvas: own retained GPU renderer (Direct3D 11 + D3DImage, geometry kept on the card) PARKED by the maintainer on
  2026-12-06 as "for later"; he may take it up when he has time, or never. Plan with six stages (about 4-7 months) in
  .claude/plans/gpu-renderer-deferred.md; spike numbers in .reports/gpu1/REPORT.md. Not started without his word.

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
  checker, snapshots, labelled renders, the MCP server with 138 tools, compare, sheets, parallel workers, synthetic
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
