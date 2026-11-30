# Progress

The work list of OpenCAD2D: the 2D CAD app that works like AutoCAD 2021, with AutoLISP, Python, plugins and Remote,
split out of the GeometryHelper repository (`D:\GitHub\GeometryHelper`) in November 2026.

- `[x]` done; `[ ]` to do; `(running)` an agent is on it now.
- The maintainer adds, removes or reorders items; the lead takes the next open item from the top, ticks it when it is
  merged, and writes here what it leaves behind.
- If work stops (a usage limit, a crash), the next session reads this file first and carries on from the first open
  item. Every step says how it is checked.
- Finished work is summarised under "Done" and then dropped. The full list, with every step, decision and number, is in
  the history: `git show cf1018c6:PROGRESS.md` is the last long version (trimmed 2026-11-26), GeometryHelper
  `ddf1ff27` the one before the split.

## Done

- **S. The split from GeometryHelper** (2026-11-23): the CAD app, its libraries, tests and docs moved here with their
  history; the core used as `Lib\GeometryHelper.dll` (`tools\update-lib.ps1`); names `OpenCAD2D`, `opencad2d`; settings
  in `%AppData%\OpenCAD2D`; run copy `D:\OpenCAD2D-run`; the app icon (concept E3). S12, the Inno Setup installer with
  .NET and Python included, done 2026-11-26.
- **Asked for since the split** (2026-11-23 to 2026-11-26): ribbon and palettes polish, multi-functional grips, the
  dimension, multileader and table style previews, Applications window, Edit Reference panel, A12/A13 and the rest.
- **Parked follow-ups** (2026-11-26, parked P1-P9 and core C1-C3): dialog polish; ribbon at 125/150 %; -PLOT printers
  and PDF glyph subsetting (554 KB -> 10 KB); 3D viewport views, typed snaps and OTRACK through a viewport,
  trans-spatial DIMASSOC, DIMREGEN; MLINE mitred cuts (57 -> 1 of 700), MTEXT spacing codes, masks and manual columns;
  one number reader in the core, tables in R2000-R2007, the R2013 AuxHeader.
- **Part C, scripting**: AutoLISP L1-L9 (2026-11-23); Python PW1-PW4 (2026-11-26, the last 7787d302); C# source
  plugins CS1-CS5 (2026-11-24); tools as folders TF1-TF8 (2026-11-25).
- **Release**: OpenCAD2D 2.0.0 (2026-11-26) with `OpenCAD2D-Setup-2.0.0.exe`, the `opencad2d` wheel on PyPI and
  `OpenCAD2D.Core`/`OpenCAD2D.Remote` on NuGet.

### Parked with numbers (no rule found; taken up only if the maintainer meets one as a real fault)

- MLEDIT: CJ pairs 148 of 2000 differ from AutoCAD; oblique tees 185 of 1000; tw33 6 of 432.
- MTEXT: flow direction 3; the column frame outline; wrap at exactly the column width.
- DWG/DXF: spline normals off XY (best rule 88-92 %); R12 gradient meshes (AutoCAD's adaptive mesher).
- Tables: the "going up" flow (ContentUp). Core writer: BackgroundFill or Height set after the columns.

## Left to the maintainer (checks that need a real desktop or the AutoCAD GUI)

- [ ] The AutoCAD GUI checks: LAYERP with U and the Layer manager; the guessed prompts of SPELL, ATTIPEDIT,
      MLEADERALIGN Spacing/Distribute; DIMBREAK Auto breaks; filter.nfl; Ctrl cycling of grip modes; the Properties kind
      list order and its reset to All. Xrefs, REFEDIT, managers and hatch dialogs: GUI-only checks and small wording
      differences.
- [ ] The installer on a real desktop: the icon in the Start menu, on the setup and on a `.dxf` in Explorer;
      SmartScreen's warning on the unsigned setup; an upgrade over a running app as a standard user.
- [ ] A look at the ribbon on a real 125 % and 150 % desktop; PLOT to a real paper printer and the Windows print path.
- [ ] The run copy: a shortcut to `D:\OpenCAD2D-run\OpenCAD2D.exe`, `OpenCAD2D.exe --register` once for the
      `.dxf`/`.dwg` association, deleting `D:\GeometryHelper-run` when no longer wanted.

## Python

- [x] PW5. The maintainer's Python review (.reports/python-opencad2d.md, 2026-11-26), on v2.0.0. DONE 2026-11-26,
      merged a7b08dd1 (branch d763efbd, e60467df):
      1. FIXED: drawing.add() of a DxfDBText/DxfMText/DxfDimension using a custom text or dimension style failed at
         commit() ("The text style X is not in the file's text style table"): the batch database lacked the styles.
         -> verify: a test per kind (text, mtext, dimension with a custom style; a linetype) red then green, one undo
         step kept, the same on every backend (local, in the app, remote).
      2. Drawing API: text_styles.add, current_text_style; dimension_styles.add, current_dim_style; linetypes.load
         from the shipped Linetypes; add_text/add_mtext(text_style=); add_linear_dim, add_aligned_dim, add_radial_dim,
         add_diameter_dim, add_angular_dim; add_hatch from the shipped Hatches; blocks.add and add_insert. Every table
         (layers, text_styles, dimension_styles, linetypes, blocks) is used the same way: an index or a name.
         -> verify: tests on every backend, docstrings with an example each (test_g1), stubs.
      3. Docs: using opencad2d.cad with GeometryHelper.Dxf for styles, dimensions, hatches, blocks and linetypes, and
         keeping direct .NET edits inside one undo step -> verify: the examples in the guide run as tests.

- [x] PW6. Python for AI drawing layout (.reports/python-ai.md, the maintainer 2026-11-26; after PW5): opencad2d as the
      core of an AI that lays out drawings (generate -> render -> evaluate -> refine; datasets; reward functions).
      Built in C# in the core (and a netstandard rendering assembly); Python is the thin wrapper it is today, giving
      bulk results as NumPy arrays through opencad2d.arrays (decided 2026-11-26).
      1. Headless render from Python: drawing.render_png(path, box=, dpi=), render_svg, render_pdf, no window. Spec and
         rulings in `.claude/scratch/pw6/render-spec.md`, in four parts:
         P1 (done, 2ce58ef5) the `OpenCAD2D.Rendering` netstandard2.0 assembly, the nine Skia/PDF files moved, types forwarded
         from `OpenCAD2D.Wpf`; P2 (done, 5ee2b298) the `CadRender` facade (PNG, SVG, PDF) and `--screenshot --canvas`;
         P3 and P4 (done, c32811ac) Python and the guide.
         -> verify: the same pixels as the app's --screenshot for 10 drawings; SVG and PDF read back; time per page.
      2. DONE 2026-11-26 (d7dc6b09). Spatial queries: entity.bounds as drawn (SHX/TTF words, dimension and block pictures, MTEXT columns), and
         overlaps (text or dimension over lines, over each other) with a spatial index, fast enough for a reward
         function. -> verify: bounds equal the display list's within 1E-6; an overlap test of 100 000 objects timed.
      3. DONE 2026-11-26 (3cdbe6bd). Preparing real DWG data: walk nested blocks with their transforms (flattened entities in world
         coordinates), normalise units (INSUNITS -> mm), export the drawing as JSON and as a graph (nodes = entities,
         edges = touching/containing/dimensioning) for GNN, Transformer or LLM input. -> verify: JSON schema tests,
         round trip of a block tree, the graph of a sample drawing.
      4. DONE 2026-11-26 (380d4a73). Docs and examples for batch and AI pipelines (opencad2d.cad +
         GeometryHelper.Dxf + opencad2d.arrays over a
         folder of DWG), each example run by a test.

- [x] PW7. More for AI drawing layout (proposed by the lead 2026-11-26, the maintainer: "kế hoạch em đưa ra tốt đó";
      after PW6; heavy work in C#, Python wraps it):
      1. DONE 2026-11-26 (8e049b3e). Measure before placing: measure_text, measure_dimension, measure_leader (the box a thing would take, not
         added), and free_space(box) (the empty regions of a frame). -> verify: equal to the box once added.
      2. DONE 2026-11-26 (a71a7c43). A standards checker as reward terms: words on paper at the plotted scale, minimum gaps between words and
         lines, dimension chains in line, layers/linetypes/styles per a company standard file; a score per rule and
         the violations with their places. -> verify: a rule test each; a drawing scored before/after a fix.
      3. DONE 2026-11-26 (97b765a3). Fast snapshot and reset of a drawing in memory (thousands of RL episodes without reading the file again).
         -> verify: reset time for a 10 000-entity drawing; state equal after reset.
      4. DONE 2026-11-26 (2a0b634f). Labelled renders: the world-to-pixel matrix, class masks (words, dimensions, lines, hatches), COCO boxes.
         -> verify: a box drawn back from the matrix covers the entity's pixels.
      5. DONE 2026-11-26 (fabc8d7c, 6961615e): 33 tools, file and attach modes, an attached render of the app's
         drawing as it is (the Remote database request). An MCP server so an LLM agent drives OpenCAD2D (open, read, place, render, check), in C# (decided
         2026-11-26): a project of its own, `src/OpenCAD2D.Mcp`, a net8.0 console exe `OpenCAD2D.Mcp.exe` installed
         beside the app (the SDK's packages stay out of Core, its NuGet and the wheel; no WPF loaded, no window);
         headless on a file, or `--attach` to a running app through Remote; the official .NET MCP SDK; stdio only,
         `--read-only`, no free LISP/Python unless a flag allows it; every installed copy has it without Python.
         -> verify: `tests/OpenCAD2D.Mcp.UnitTest`, a scripted MCP client session in both modes.
      6. DONE 2026-11-26 (41f292c0). Compare two drawings (added, removed, moved). 7. DONE 2026-11-26 (41f292c0).
         Sheets from code (layout, title block, viewport at scale, PDF). 8. DONE 2026-11-27: Parallel workers with deterministic results (seeded). 9. DONE 2026-11-27: A
         synthetic drawing generator for data (opencad2d.parallel, opencad2d.synth). Found: an INSERT of a block whose
         ATTDEF uses a user text style fails at commit (the style is not provided for the block's attribute definitions).
      Most valuable: 1, 2 and 5.
      10. DONE 2026-11-27 (main 209b3573; 131 tools, acceptance green in file and app mode, three reviews). MCP phase 2 (the maintainer 2026-11-26: "MCP còn cần thêm tool nào nữa"): the tools an AutoCAD-like MCP
         server is expected to have, from five public CAD MCP servers compared (Autodesk's AutoCAD MCP, autocad-mcp,
         best-cad-mcp, CAD-MCP on ezdxf, FreeCAD MCP): read and query (get_entity, count/aggregate, layouts, sysvars,
         texts, dimensions, blocks, measure, select), create (rectangle, polygon, ellipse, spline, mleader, table,
         define_block, styles), modify (copy, mirror, offset, arrays, explode, join, trim, extend, fillet, chamfer,
         stretch, edit_text, draw order, match properties, redo), layers and layouts (viewports at a scale), output
         (plot_pdf, save_as, purge, audit, zoom), run_plan (many steps validated, dry run, one undo step) and debug
         (app_screenshot, command_history, last_errors, dump_drawing, audit, compare_drawings, timings). Spec in
         `.claude/scratch/pw7/mcp-phase2-spec.md`; after the AI tools (feat/mcp-ai-tools) land.
         Goal (the maintainer): enough for an LLM to replace a drafter, from nothing to a plotted PDF, and to debug the
         user's app (attach --read-only). -> verify: one scripted MCP session, MCP tools only, in both modes: new
         drawing, layers and styles, a plate detail (polylines, holes, hatch, a block with attributes twice, a mirror,
         an array), dimensions and a multileader placed with measure/free_space/fits (overlaps 0, check_standard 1),
         an A3 layout in mm with a filled title block and viewports at 1:10 and 1:5, plot_pdf, save as DWG; the PDF
         reads back with its words; the tool calls counted with and without run_plan.
         2026-11-26 night: all groups merged (129 tools, integrate/next2); the acceptance test (feat/mcp-acceptance)
         runs end to end in both modes (83 calls, 10 with run_plan) but is red: DWG viewports reopen off, MLEADER left
         out of DWG, app attribute words cut at a space, --read-only attached allows new/open_drawing, descriptions,
         overlaps of attribute words, argument errors, measure frame into fits, describe_kinds, gaps. List in
         `.claude/scratch/pw7/mcp-acceptance-findings.md`.

## Next (open, 2026-11-27; carry on from here, whichever account)

- [x] N1 DONE 2026-11-27 (feat/attdef-mcp-styles). An INSERT of a block whose ATTDEF uses a user text style
      fails at commit ("The text style X is not in the file's text style table", DxfBlockReference.Appending via
      CheckTextStyle): the needs/provide step of src/python/opencad2d/cad/_drawing.py (and the MCP/Remote insert paths)
      does not provide the styles of the block's attribute definitions. -> verify: a Python and an MCP test, red first.
- [x] N2 DONE 2026-11-27 (same branch; 6 tools, 137 in all). MCP tools that create and edit multileader styles and table styles (today
      list_multileader_styles and list_table_styles only read); add_mleader/add_table can then use a style with a text
      height fit for the sheet scale. -> verify: tests in both modes, the acceptance test still green.
- [x] N3 DONE 2026-11-28 (the last two pieces: the Remote annotationStyles request on 2026-11-27 (N5), and the synth
      labels for the A3 layout, generate(layout=, masks=, classes=), on 2026-11-28 by Gemini, reviewed; the list tools
      also stopped copying the drawing through layoutDetails, linetypeDetails and blockSummaries). Left by the reviews and the acceptance (small): describe_kinds is a hand-written table (guarded by a test);
      add_hatch handles take closed polylines and circles only (no chained lines/arcs, no ellipses); the OFFSET Erase
      option stays remembered in an app; run_many has no timeout per item; the synth labels cover model space only;
      get_entity of a MULTILEADER or table gives a null style attached (the app copy does not resolve the name); nested
      INSERTs with attributes in a user style inside blocks.add have no test of their own.
      measure_leader(style=) attached reads a copy of the whole drawing to find the style's scale (no Remote request
      lists multileader or table styles; list_multileader_styles does the same).
      N3 done: add_hatch handles (chains of lines, arcs, open polylines, ellipses, elliptic arcs), OFFSET Erase put back,
      run_many timeout=, get_entity style attached, nested INSERT test, describe_kinds kept by hand (a test now holds its
      arguments to the tools; 5 drifts fixed). The attached style lookup no longer copies the
      drawing (annotationStyles, ed152002, 2026-11-27); McpAnnotationStyleCopyTests counts the app's requests on a
      relay pipe and holds it (2026-11-28: 5 copies on d18986b8, 0 now). The synth labels for the A3 layout came in
      02573bed. Nothing of N3 is open.
- [x] N6 DONE 2026-11-28 (Gemini, reviewed; 51 timing cases tagged, TimingTraitTests guards it in all six test
      projects, CI and publish-nuget filter Category!=Timing). Timing tests are spread over many files (names with Speed, Timed, Milliseconds, Seconds, UnderTwoSeconds...);
      CI leaves them out by name, which misses some (VlSort_..._WithinAHundredMilliseconds failed on the hosted runner on
      039bf014). Give every timing test a [Trait("Category", "Timing")] (the SpeedGuard users and the Stopwatch asserts),
      put them in ViewerSpeedCollection, and let CI filter Category!=Timing.
- [x] N7 DONE 2026-11-28. The maintainer's reports in .reports (each reviewed, full check green): Esc after a
      LISP routine's DCL dialog (his E1); Korean MTEXT/TEXT picked over all they draw; double-click = Set Current in
      the style dialogs and no white line on frameless style windows; the DRAWINGS panel's open-only toggle; the
      Modify Dimension Style tabs in group boxes as AutoCAD; small text as bars when zoomed out (SMALLTEXTBARS).
      The maintainer to look at in the real app: E1 + Esc, the Korean MTEXT, the dimension style window's preview.
- [x] N8 DONE 2026-11-28 (7d4f0646; 10 speed tests marked, a guard with a 10 s hang-guard rule, CI and publish-python set OPENCAD2D_SKIP_TIMING=1). The Python timing tests have no marker, so CI runs them: test_q1_snapshot_headless's "reset in a fraction
      of the time to open" failed on the hosted runner on 94651cb4 (reset 16.6 ms against open 29.7 ms / 2; green on
      rerun). Give them a pytest marker (timing), register it, and let the CI python job deselect it (-m "not timing"),
      as N6 did for the C# suites. -> verify: a guard test that every test asserting on perf_counter carries it.
- [x] N4 DONE 2026-11-28. The maintainer's checks (see "Left to the maintainer") and the review of everything; the website W1-W3
      (plan in opencad2d-website/ROADMAP.md). State 2026-11-28 evening: W1.1-W2.5, W2.4b (MCP at /mcp) and the
      redesign v2 live at opencad2d.com (website main caae27e); W3 SHAREDOWNLOAD in the app (199e919d, input fix
      633d7a36). The maintainer checked the app items (2026-11-28) and pushed the Google OAuth app to production.
      Released 2.1.0 on 2026-11-28 (setup, PyPI, NuGet; GeometryHelper 13.15.0 on NuGet first). The website's tool
      Delete (author, reviewer, admin; a hard delete, no restore) goes on beside it.

State at the end of 2026-11-27 morning: main a778e0e4 pushed, GitHub Actions green (OpenCAD2D, Docs), GeometryHelper
13.15.0 at cf1db73e pushed and in Lib. The full check of CLAUDE.md (incl. the Mcp suite) is green; the timing test classes
run alone after the rest (ViewerSpeedCollection, 2026-11-27), so they no longer fail under the suite's own load.
CHANGELOG.md keeps Unreleased; released versions are in CHANGELOG-ARCHIVE.md. Every finished piece of work gets an independent review before it lands on main.

## Review 2026-11-28 (the whole repository, area by area, after 2.1.0)

The maintainer asked for a review of all of OpenCAD2D, split small and taken one area after another, fixing what is
found. Each area: a reviewer (read-only, verified findings ranked by severity, `.claude/tmp/review/Rn.md`), then a
fixer in a worktree for every confirmed fault (a test red first, then the fix; full check; review of the fix; merge).
A fault too large for the round is parked here with its numbers. The next area's review may run while the previous
area is being fixed.

- [x] R1 DONE 2026-11-28 (R1 + R1b: 9 faults fixed, 30 tests). Core: the command session and input (CadCommandSession.*, CadCommand, CadCommandContext, CadPrompt,
      ObjectSnap*, CadSnapMarker, CadGrips.*, CadGripMenu, selection: CadDocument.Selecting, CadSelectionFilter*,
      CadQuickSelect, CadSelectSimilar, CadFilter*, Select* commands).
- [x] R2 DONE 2026-11-29 (R2 + R2b: 10 faults fixed; review follow-ups: handles kept through HandOverTo, linear again). Core: draw and modify commands (Draw*, Modify*, Edit, Offset, Fillet, Blend, Stretch, Mirror*, Array*,
      PathArray, Pedit*, Spline*, Rectangle, Revcloud*, Sketch, Trace, Mline*, Wipeout, Reverse, Overkill, Construction,
      XLineOffset, Copy modes, Oops, Multiple).
- [x] R3 DONE 2026-11-29 (R3 + R3b: 15 faults fixed, 64 tests; table formula references move as AutoCAD's, checked
      in accoreconsole). Core: annotation (Dimension*, Dim*, Leader, MLeader*, Text*, DrawText, Txt2Mtxt, ScaleText, JustifyText,
      Table*, CadTable*, Tolerance, Annotative/CadAnnotationScale, CenterMarks, Fields/, Text/).
- [x] R4 DONE 2026-11-29 (R4 + R4b: 20 faults fixed, 27 tests; MINSERT with attributes, xref self-attach, XREF
      undo, UNGROUP Accept/Next checked in accoreconsole; hatch boundary search on a 200 000-vertex polyline 15.4 s -> 0.6 s).
      Core: blocks, attributes, hatches (Blocks, BlockAuthoring, BlockEditor, Att*, AttributeManager, MInsert,
      Burst, RefEdit, Groups*, DesignCenter, CadDynamicBlocks, Hatch*, Boundary*, Regions, RegionBooleans,
      Hatching/, Xrefs/, XClip).
- [x] R5 DONE 2026-11-29 (R5 + R5b: 16 faults fixed in three review rounds; a maximized viewport never reaches a
      file, plot, publish or Remote copy; CTB pens by colour index). Core: layers, layouts, views and output (Layer*, CadLayerEditor*, LayoutTemplates, Viewports*, Views,
      ViewUtility, CadNamedViews, CadZoom, Plotting/, Pdf/, Export/, ImageOut, Wmf, SheetSets/, Ucs/, Raster/).
- [x] R6 DONE 2026-11-29 (R6 + R6b: 22 faults fixed in two review rounds; entmod/entmakex never corrupt a record,
      ANSI files on .NET 8, linear wcmatch; checked in accoreconsole). Core: AutoLISP and DCL (Lisp/, Dcl/, CadCommandSession.Lisp*).
- [x] R7 DONE 2026-11-29 (10 faults in three review rounds: atomic saves with .bak by ISAVEBAK that never fail
      where the old write worked, the replace question as AutoCAD, RECOVER of DWG, undo marks, the solver far from the
      origin, TDINDWG saved). Core: the document and the rest of Editing (CadDocument.*, CadEditor*, CadEdits, undo, Recover, SaveAs,
      Purge*, Rename, SystemVariables, MoreVariables, Clipboard, Inquiry, MassProp, Status, Time, Units, Limits,
      Constraints/, Pgp*, Spell, Hyperlinks, Ole).
- [x] R8 DONE 2026-11-29 (5 faults + 2 found on the way: JSON depth cap, Remote frames in chunks, settings/plugin
      list/palettes written through a temp file with symlinks and held files handled, .bad copies). Core: the other folders (Display/, Styles/, Fonts/, Linetypes/, Settings/, Plugins/, Remote/, Share/,
      Security/, DataLinks/, Standards/, ToolPalettes/, Spatial/, Owners/).
- [x] R9 DONE 2026-11-29 (9 faults: a recovered drawing never replaces another, a save writes the drawing asked
      for, settings written once a minute, autosave only when changed). Wpf: MainViewModel and its partial files.
- [x] R10 DONE 2026-11-29 (5 faults: exact PDF/xref scale and BLOCK base point, Find and Replace, Global settings,
      sheet set dialogs; numbers parse in the invariant culture throughout). Wpf: the other view models.
- [x] R11 DONE 2026-11-29 (11 faults: logoff asks once, hand-over at start-up, pan capture, one crash box). Wpf: Controls A-L (dialogs and panels).
- [x] R12 DONE 2026-11-29 (security: requirements allow-list and wheels-only pip, re-attacked twice; DCL modal to the
      app; released in 2.1.1). Wpf: Controls M-Z, Controls/Dcl, Themes, Tools, Plugins, Rendering, the App.
- [x] R13 DONE 2026-11-29 (MCP save guard, attach re-find, exact numbers on .NET Framework, picture cache).
      Mcp, Remote (client), Rendering (headless).
- [x] R14 DONE 2026-11-29 (11 faults: tool channel for snap settings, on_unload at close, connect() in a tool).
      Python: src/python, tools/OpenCAD2D.PyStubs, tools/python, examples.
- Parked from the review (each with its finding file under .claude/tmp/review):
  - R1: Recent Input feeds back the rounded value (AutoCAD check needed).
  - R2: OFFSET Through on an arc, FILLET Polyline duplicate vertices, CHANGE with ORTHOMODE in a UCS, WIPEOUT from a
    heavy or elevated polyline (AutoCAD checks); in-place TRIM for old-style POLYLINE, 3D polyline, circle to arc.
  - R3: the other DIESEL error strings (unknown function, too few or non-numeric arguments: AutoCAD gives $(NAME,??),
    ours empty); Encoding.Default in LispTextEncoding.Ansi and CadCsvFile (UTF-8 on .NET 8); CadDataLinks row and
    column edits do not move formula references; DeleteCellStyle leaves cells on a reused style id; exponent literals
    (3e9) in AcExpr and table formulas.
  - R4: BLOCK, -BLOCK and WBLOCK in a non-World UCS define the block in world axes; AutoCAD 2021 defines it in the
    UCS (confirmed in accoreconsole, .claude/tmp/r4probe/a7.out); BATTMAN Apply with sync off then Sync loses renamed
    values; hatch origin on a pattern that is not built in; DesignCenter stale copy; Block Editor grip count needs a
    GeometryHelper API; GROUPEDIT with an object in several groups.
  - R5: the plot dialog and preview now lay the minimized layout under a hold (3-7 ms when maximized); named views,
    sheet-set layout references and ActiveViewport after a layout delete not checked; LAYWALK group-taken-back
    fallback untested; the publish window's copy path untested in a window.
  - R5b: the bitonal TIFF check on display reads the whole file (needs a streaming TIFF directory reader); the PDF
    writer (fonts, subsetting, images), the PLOT/PAGESETUP prompts, CCITT and TiffPixels not reviewed.
  - R6: angtos mode 4 at precision 0 near the axes (AutoCAD is irregular there); entmod of a circle with a negative
    radius and the ARC radius message not checked; cvunit has no temperature table; done_dialog targets the newest
    dialog; write-char splits a surrogate pair; selection-set vla-Item still resolves every handle per call.
  - R8: a UTF-16 settings file without a BOM can be taken for cut off; CadWorkbook.Write (a new workbook) and
    CadExtraction still write in place; other File.WriteAllText writers of user data (per-tool plugin settings, known
    applications, recent files) to check.
  - R9: Repaint still pumps Normal-priority work during a save (Remote, close, quit and handed-over files now wait);
    _inputs growth; the Save As list row for another folder.
  - R10: the polar increment is rounded to 4 places on every Drafting Settings OK; an unparseable Attach scale falls
    back to 1 silently; sheet set manager operations on a stale id are silent no-ops.
  - R7: memory per step under UNDO Control None/One (and REDO under None); a viewport-configuration setting not taken
    back with a shared undo step; hyperlinks run through the shell with no warning (AutoCAD check needed);
    DxfDatabase.Filename keeps the old path after a DXF Save As (needs a GeometryHelper Save overload).
- [x] R15 DONE 2026-11-29 (uninstall association, release tag check, timing filters, pinned actions). The rest: tests (quality, flakiness, leaks into %AppData%), .github workflows, installer, docs against the
      code, CLAUDE.md and README.
  - R11: tiled model viewports redraw every other tile on the UI thread after each edit (L7, not measured).
  - R12: a window shown while a DCL dialog is up stays enabled; a wheel's own direct-reference dependency relies on the
    index refusing it (PyPI does); the print writer renders the whole space once per band.
  - R13: a pass per caller for the picture cache (a preview between canvas frames can unpin a scene over the cap); the
    exact number reader covers 1E-290..1E290 on .NET Framework.
  - R14: run_many from a tool imported by path runs inline only; Esc then close within 5 s can lengthen the close.
  - R15: the CadRemoteServer.Stop race (Join(2000)) unproven; a real install/uninstall on a VM for the association and
    samples; the clipboard test uses the real Win32 clipboard.

## Parked items 2026-11-29 (after 2.1.1)

The maintainer asked to work through the items parked by the review above. Six batches, each a fixer in a worktree
(tests red first, AutoCAD 2021 checked in accoreconsole where behaviour is in doubt), then a reviewer, then merge.

- [x] P1 Core editing against AutoCAD: Recent Input value (R1); OFFSET Through on an arc, FILLET Polyline duplicate
      vertices, CHANGE with ORTHOMODE in a UCS, WIPEOUT from heavy/elevated polylines, in-place TRIM of old-style and 3D
      polylines and circle to arc (R2); entmod circle negative radius and the ARC radius message (R6); hyperlink shell
      warning (R7).
      DONE 2026-11-29 (parked/P1, three review rounds; also LENGTHEN on old-style polylines, OFFSET side at a zero-length
      end, WIPEOUT of meshes refused, CHANGE ortho follows SNAPANG). Parked: Recent Input (cannot be checked headless);
      FILLET Polyline on a closed polyline starts its ring at another vertex than AutoCAD (same shape); CHANGE ortho
      ignores the isometric snap (SNAPSTYL 1); AutoCAD 2021's console refuses LENGTHEN DYnamic on every polyline ("Cannot
      LENGTHEN this object by dynamic point.") where the presenter runs it: check in the GUI; OFFSET `Way` steps only
      past zero-length end segments, not an interior vertex given twice.
- [x] P2 Blocks: BLOCK/-BLOCK/WBLOCK define the block in the current UCS as AutoCAD 2021 (R4); BATTMAN Apply then Sync;
      GROUPEDIT with an object in several groups; hatch origin on a pattern that is not built in; DesignCenter stale copy.
      DONE 2026-11-29 (parked/P2, two review rounds). Parked: the block base point stored at (0,0,0) as AutoCAD does
      (the presenter keeps the world base point; same look, other DXF); a REGION whose ACIS the core cannot read (or an
      MLINE with a missing style) still fails BLOCK in a turned UCS; -WBLOCK of an object that cannot be turned with a
      base point off the origin says "world axes" then fails as on main, and WBLOCK Convert prints that line twice.
- [x] P3 LISP, fields and tables: DIESEL error strings $(NAME,??) (R3); CadDataLinks row/column edits move formula
      references; DeleteCellStyle and a reused style id; exponent literals in AcExpr and table formulas; cvunit
      temperature, done_dialog target, write-char surrogate pairs, selection-set vla-Item, angtos precision 0 (R6).
      DONE 2026-11-29 (parked/P3, three review rounds). Parked: DIESEL edges against AutoCAD 2021 ($(*,1e99,1e99) is
      1.00000000E+99 there, E+198 here; an overflow is 0.00000000E+99 there, the error text here; 9999999999999998 is
      1.00000000E+16 there); rtos mode past 5 (AutoCAD: 1e20 mode 9 gives 1.00E+20, modes 6/7/10 odd); DIESEL fixed form
      of 16 significant digits; attribute and sheet set field paths with no session lookup; ReleaseCells without the edit
      gate; data link growth not taken into a Sum ending at the block (as Insert Row; AutoCAD not compared).
- [x] P4 Files and undo: UTF-16 settings without a BOM; CadWorkbook.Write and CadExtraction atomic; other
      File.WriteAllText writers of user data (R8); streaming TIFF directory read for the bitonal check (R5b);
      DxfDatabase.Filename after Save As (GeometryHelper Save overload) and UNDO Control None/One memory, VPORTS undo (R7).
      DONE 2026-11-29 (parked/P4, three review rounds; GeometryHelper 13.16.0 with a DxfDatabase.Filename setter).
      Parked: the second U after a REDO under UNDO Control One writes "Everything has been undone" where AutoCAD says
      "Nothing to undo" (AutoCAD not consistent in the transcript); the .las import path has no whole-file check.
- [ ] P5 Wpf: Repaint pump during a save, _inputs growth, Save As list row (R9); polar increment, unparseable Attach
      scale, sheet set manager stale ids (R10); tiled viewports redraw (R11); windows shown during a DCL dialog (R12);
      plot dialog/preview cost, references after a layout delete, LAYWALK fallback and publish copy tests (R5).
      DONE 2026-11-29 (parked/P5, two review rounds). Left: the repaint pump during a save (every request that changes
      a drawing already waits); a window a Remote/MCP/Python request opens while a DCL dialog is up is not switched off;
      plot dialog cost already 3-7 ms; the publish window's copy path needs a real window. Parked: after deleting the
      layout that holds *Paper_Space, a sheet set sheet of the deleted layout resolves by handle to the surviving
      layout, so publishing the set prints that layout twice (needs the core to keep the survivor's own handle).
- [x] P6 Remote, rendering, Python, tests: picture cache pass per caller and the exact reader's full range (R13);
      run_many from a tool imported by path, Esc then close (R14); CadRemoteServer.Stop race, the clipboard test (R15);
      print writer per band (R12); review of the PDF writer, PLOT/PAGESETUP prompts, CCITT and TiffPixels (R5b).
      DONE 2026-11-29 (parked/P6, two review rounds; -PAGESETUP added; the print writer's bands differ from the old
      ones in a few antialiased pixels, 2.4 s to 1.0 s for A3 of 60 000 objects). Parked: the PAGESETUP/PREVIEW dialog
      and -PLOT's default layout use the working space (Model) with a layout viewport active; RemoteServerRestartTests
      swaps the global log writer outside a collection (move to ViewerSpeedCollection); CadImageCache.Pin makes a weak
      reference per fetch (reuse it); "Enter a page setup name" and the no-table default show no `<>` as AutoCAD; two PDF
      sheets rounding to the same points share a MediaBox; PDF output written in place; Attach point/angle wording and
      "The scale must be a number." not checked against AutoCAD's words.
- [x] Leftovers from the parked batches (2026-11-29): each batch's "Parked" line above; the WPF items left in P5.
      Planned 2026-11-29 as Q1-Q4 below; DONE 2026-11-30 (Q1-Q4 merged, released in 2.2.0).
- [x] Install and uninstall in Windows Sandbox DONE 2026-11-29 (a clean Windows with no .NET 8; script and logs in
      .claude/tmp/sandbox): A, a first install of 2.1.1 (version, six samples, bundled Python, .dxf associated to this
      exe, a DXF opened and drawn by --screenshot), then uninstall (folder and association gone: the R15 fix holds);
      B, 2.1.0, a sample edited and one deleted, settings written, upgrade to 2.1.1 (edited sample kept, deleted one
      restored as documented, settings kept, association names the exe), then uninstall (folder and association gone,
      settings kept). 32 of 32 checks passed.

## Plan 2026-11-29 (leftovers and three app requests; start only on the maintainer's word)

What is left after P1-P6, with the fix proposed for each, plus three requests from the maintainer (Q4). Numbers are kept
as in the list shown to the maintainer on 2026-11-29. Sources: the review notes in .claude/tmp/review (P1b, P2, P2b, P3,
P3b, P4, P4b, P5, P6, P6b, R5b, R13).

How each batch runs: a fixer in a worktree writes the test first and shows it red, then the fix; AutoCAD 2021 is checked in
accoreconsole where the behaviour is in doubt; a reviewer reads `main...branch`; main is merged in, a full check runs, then
`git merge --no-ff` into main, push, Telegram. A core change is made, tested and committed in GeometryHelper first, then
`pwsh tools\update-lib.ps1`, and Lib is committed with the batch. Order: Q1, Q2, Q4, Q3 (Q3 needs acad.exe, best run
while the maintainer is away). Release 2.2.0 after the four batches.

### Q1. Wrong results (fix first)

- [x] 1. Sheet set: deleting the layout that holds *Paper_Space makes its sheet point at the next layout.
      DONE 2026-11-30 (plan/Q1a, five review rounds; GeometryHelper 13.16.1 at 00ad225c). As AutoCAD 2021: the next
      layout takes *Paper_Space and keeps its handle, tab, sheet viewport, last active viewport, entity handles and draw
      order; the deleted layout's sheet is reported missing in a publish; deleting the only sheet makes the first LayoutN
      neither live nor deleted in the session (Undo gives the name back, Redo does not take it again) on the next tab.
      Parked: a drawing that opens with Layout1 and Layout2 in accoreconsole gave Layout1 for `R Layout2 Foo; D Layout1;
      D Foo` where the rule gives Layout2 (transcripts in the Q1a fixer's scratchpad probe t1.out/s1.out, not kept);
      the same name deleted twice with one delete undone and redone can be counted once too few.
      - Now: `-LAYOUT D Layout1` moves Layout2's content into *Paper_Space, and the deleted Layout1's handle stays on the
        layout that now carries Layout2's name. `CadSheetSetDrawings.Find` looks up the handle first, the name second, so
        the sheet of Layout1 resolves to Layout2 without a word. PUBLISH of the set prints Layout2 twice and never says
        Layout1's sheet is missing.
      - Fix (core, GeometryHelper): when the paper-space layout is deleted, the layout that takes *Paper_Space keeps its
        own handle (swap the block records' contents, or re-point the layout objects so handles follow layouts, not
        blocks). Then update Lib. If the core change turns out too wide, fall back here: Find refuses a handle whose
        layout name differs from the sheet's stored name and reports the sheet missing.
      - Test: a set with sheets of Layout1 and Layout2, delete Layout1, publish: Layout2 once, Layout1 reported missing.
        A core test that the surviving layout's handle is unchanged.
- [x] 2. The PAGESETUP dialog, PREVIEW and -PLOT's default layout take Model while a layout viewport is active.
      DONE 2026-11-30 (plan/Q1b): the dialogs and -PLOT's default take CurrentSpace; Window< corners picked
        in a viewport are taken to the paper, typed ones are paper points (AutoCAD -PLOT probe). Parked: a corner typed in
        the dynamic-input tooltip or built by FROM/M2P/.X is mapped like a pick.
      - Now: they use `c.Space` (`Document.WorkingSpace`), which is Model space after MSPACE in a layout. AutoCAD uses
        the current layout (CTAB). -PAGESETUP was fixed in P6 with `Document.CurrentSpace`; the others were not.
      - Fix: use `Document.CurrentSpace` in the PAGESETUP dialog's start, PREVIEW and the default of -PLOT's "Enter a
        layout name" prompt (CadCommands.Plot.cs).
      - Test: Layout1 current, a viewport entered (assert WorkingSpace is Model), then each command: the layout's
        settings are the ones used or changed, Model's untouched.
- [x] 3. Fields in attributes and sheet set fields lose session-only variables.
      DONE 2026-11-30 (plan/Q1b): already right since P3 for the named paths; QSAVE/SAVEAS/typed save now pass
        the session's lookup; a variable neither the session nor the header holds keeps the field's words. Parked: a
        mistyped variable in a field that already showed words keeps them (AutoCAD shows $(GETVAR,??)).
      - Now: `%<\AcDiesel $(getvar,cdate)>%` in an attribute or attdef shows the date after UPDATEFIELD but the error
        words after REGEN, open, save or plot, because those paths (`CadFields.Set(attribute, words, new
        CadFieldContext(document))` from ATTDEF, EATTEDIT, the sheet set field paths) pass no session variable lookup.
        CDATE, USERS1-5 and other variables not in the DXF header are affected.
      - Fix: pass `CadCommands.VariableLookup(session)` wherever a session exists (as UPDATEFIELD already does); where
        none exists, a missing variable means "cannot be evaluated" and the field keeps its last text.
      - Test: ATTDEF with that value, REGEN, then save and open: the text is a date both times, never "$(GETVAR,??)".
- [x] 4. PDF: two sheets whose sizes round to the same whole points get the same exact MediaBox.
      DONE 2026-11-30 (plan/Q1b): ExactPages patches each page object by the page tree.
      - Now: CadPdfWriter (about line 777) replaces "/MediaBox [0 0 1191 842]" with the exact size by text; two pages that
        round alike but differ in their exact size (A3 and a custom 420.1 x 297 mm) both take the first one's size.
      - Fix: patch each page's own dictionary (by its object number in the xref), not by matching the text.
      - Test: a PUBLISH of two such sheets; read the PDF and check each page's MediaBox against its own paper.
- [x] 5. PDF written in place.
      DONE 2026-11-30 (plan/Q1b): written through CadSettingsFile.ReplacingBytes.
      - Now: `File.WriteAllBytes(path, pdf)` (CadPdfWriter lines 64 and 244) writes over the old file; a failure halfway
        (disk full, the file open in a viewer) leaves a broken or empty PDF.
      - Fix: write through the same "temporary file, then replace" helper the settings writers use since P4
        (CadSettingsFile.ReplacingBytes or its Rendering twin).
      - Test: as the P4 writers' AssertReplacedWhole tests: a write that throws partway leaves the old file whole.
- [x] 6. Whole-file tests missing for two writers.
      DONE before (P4 review fixes 4d8ebd06); checked 2026-11-30.
      - Now: the layer state export (.las, CadCommands.LayerStates.cs:649) is in CHANGELOG as written whole but has no
        AssertReplacedWhole test; the layout template write (CadCommands.LayoutTemplates.cs:508, ReplacingBytes) is in
        neither CHANGELOG/app.md nor a test.
      - Fix: add both tests; add the layout template writer to CHANGELOG and app.md.
- [x] 7. Table: ReleaseCells changes cell style ids without the edit gate.
      DONE 2026-11-30 (plan/Q1b): AutoCAD refuses to delete a cell style a table uses (probe, open and
        locked layer); DeleteCellStyle now refuses with the number of tables, ReleaseCells removed.
      - Now: deleting a cell style (CadTableEditor.CellStyles.cs:240, ReleaseCells) rewrites the cells of every table that
        used it, also on a locked layer or outside the REFEDIT working set.
      - Fix: check each table through the same gate other table edits use; a table that cannot be edited keeps its ids
        and the command says how many tables were skipped (check AutoCAD's behaviour first in accoreconsole).
      - Test: a table on a locked layer using the style; delete the style; the table is unchanged.
- [x] 8. BLOCK in a turned UCS fails on a REGION the core cannot read or an MLINE with a missing style.
      DONE 2026-11-30 (plan/Q1b): CanBeTurned; unreadable REGION or MLINE without style use world axes.
      - Now: `PlacingFor` (CadCommands.Blocks.cs:496) treats every REGION and MLINE as movable. A REGION bounded by a spline
        (ACIS the core cannot read) throws NotSupportedException in TransformRegion, the edit is taken back, no block.
      - Fix: count a REGION movable only when `GetRegionShape() != null`, an MLINE only when its style exists; otherwise
        use the world-axes fallback with its message, as for other unknown entities.
      - Test: a REGION with junk SAT parsed from DXF text, UCS Z 90, -BLOCK with a line: the block is made in world axes.
- [x] 9. -WBLOCK of an object that cannot be turned, with a base point off the origin.
      DONE 2026-11-30 (plan/Q1b): no shift and INSBASE = base point (objects) or record origin (a block),
        also in the world UCS with no message as AutoCAD; Convert prints the world-axes line once.
      - Now: it says "the block is defined in the world axes." and then fails with "Cannot write ..."; WBLOCK with the
        Convert option prints the world-axes line twice (WBLOCK and MakeBlock both call PlacingFor).
      - Fix: in that case write the file with Insbase = the base point and no shift; pass WBLOCK's decided placing to
        MakeBlock so the line is printed once.
      - Test: UCS Z 90, -WBLOCK f.dxf, base 5,5, a line and a 3DSOLID: the file is written, read back with Insbase 5,5;
        Convert prints the line once.

### Q2. AutoCAD wording, small parity, clean-up

- [x] 10. UNDO Control One: the second U after a REDO says "Everything has been undone".
      - Now: UndoSteps (CadCommands.Edit.cs:1406) writes it whenever no step is left; AutoCAD's transcript says "Nothing
        to undo" in that case, but "Everything has been undone" right after UNDO C O.
      - Fix: first find AutoCAD's rule with more accoreconsole transcripts (LINE, U, REDO, U, U; and UNDO C O, U, U), then
        match it. If no clear rule shows, leave it and note the transcripts.
      DONE 2026-11-30 (plan/Q2; transcripts .claude/tmp/q2acad): "Everything has been undone" once, then
      "Nothing to undo"; Control One/None throws the list away; UNDO Back follows. Parked: REDO after a U that undid
      nothing should say "REDO must immediately follow the U or UNDO command." (t1, t8, p5).
- [x] 11. `<>` defaults missing.
      - Now: "Enter a page setup name" (CadCommands.Plot.cs:169) and the plot style table prompt with no table show no
        `<>`; AutoCAD writes `<>` (`Enter plot style table name or [?] (enter . for none) <>:`).
      - Fix: add the empty default as AutoCAD shows it, checked in accoreconsole for each prompt.
      DONE 2026-11-30 (plan/Q2b; probes .claude/tmp/q2b): -PLOT, -PAGESETUP and -EXPORT write `<>` on the
      page setup name, view name and plot style table prompts as AutoCAD. Parked: -EXPORT Pdf offers <monochrome.ctb>
      (a new CadPlotSettings' default table) where AutoCAD offers <>.
- [x] 12. Attach (XATTACH and friends) wording not checked.
      - Now: the Attach dialog refuses a non-numeric point, angle or scale with our own words ("The scale must be a
        number." in AttachReferenceViewModel).
      - Fix: take AutoCAD's words from the GUI or the help pages (acad.exe probe) and use them.
      DONE 2026-11-30 (plan/Q2): "Invalid insertion point.", "Invalid rotation setting.", the xref
      dialog's "Invalid scale factor. Please enter non-zero numbers." and the image/PDF dialogs' "Invalid scale factor.".
- [x] 13. Block base point stored as AutoCAD does.
      - Now: MakeBlock stores the block's Origin = the base point and the objects at their world places; AutoCAD stores
        (0,0,0) and the objects moved by minus the base point. Same look, other DXF.
      - Fix: move the clones by minus the base point and store (0,0,0) in BLOCK, -BLOCK, WBLOCK+Convert and ATTREDEF;
        the INSERT goes at the base point. Check against AutoCAD's DXF of the same BLOCK.
      - Test: BLOCK at base 105,50: record origin 0,0,0, a line's start moved by -105,-50, the drawing looks the same.
      DONE 2026-11-30 (plan/Q2b): record origin (0,0,0), objects moved by minus the base point in
      BLOCK, -BLOCK, WBLOCK+Convert and ATTREDEF; a dimension copy gets a picture of its own; an object the library
      cannot move keeps the old storage. Blocks made before keep their origin. Parked: an annotative dimension through
      -BLOCK off the origin is untested.
- [x] 18. CHANGE with ORTHOMODE ignores the isometric snap (SNAPSTYL 1).
      - Fix: read SNAPSTYL/SNAPISOPAIR as SNAPANG is read and snap to the isoplane's axes. Test per isoplane.
      DONE 2026-11-30 (plan/Q2): AutoCAD's oblique rule per isoplane, 16 transcript cases. Parked: the
      cursor's ortho in an isometric snap still squares the point.
- [x] 19. OFFSET's side test (`Way`, Offset.cs:404-441) steps only past zero-length end segments.
      - Fix: also skip an interior vertex given twice. Test: a polyline with a repeated middle vertex, offset through a
        point near it: the copy goes to the point's side.
      DONE 2026-11-30 (plan/Q2): Way scans from the point's parameter; AutoCAD's corners asserted.
- [x] 22. A window opened by a Remote, MCP or Python request while a DCL dialog is up stays usable.
      - Now: `CadAppRemoteHost.Invoke` checks only `IsSaving`, so a request dispatched into the DCL dialog's frame that
        opens a palette or dialog leaves it enabled.
      - Fix: while a DCL dialog is up, switch off windows the request opens (or have Invoke wait for the dialog as it waits
        for a save). Test without a window: the host's state says the request waits until the dialog closes.
      DONE 2026-11-30 (plan/Q2): while a DCL dialog is up a new or waiting Remote/MCP/Python
      request is refused at once ("OpenCAD2D is busy: a dialog is open in the app. Close it and try again."); a save is
      still waited for; a running tool's own feeds are not refused.
- [x] 25. RemoteServerRestartTests swaps the global log writer outside a collection.
      - Fix: put the class in `[Collection(ViewerSpeedCollection.Name)]`.
      DONE 2026-11-30 (plan/Q2).
- [x] 26. CadImageCache `Entry.Pin` makes a new `WeakReference<Scene>` on every fetch (CadImageCache.cs:354-360).
      - Fix: reuse the entry's WeakReference when the scene already has one; allocate only for a new scene.
      - Check: results unchanged; a count of allocations per frame in a test.
      DONE 2026-11-30 (plan/Q2): the scene's WeakReference is reused; timings unchanged.

### Q3. AutoCAD GUI checks (acad.exe, our PID only, never the maintainer's AutoCAD)

- [x] 20. Recent Input (the right-click list of recent values): check its order, its length and which prompts it shows
      on in AutoCAD 2021, then match.
      DONE 2026-11-30 (plan/Q3; GUI evidence .claude/tmp/review/Q3.md): 20 entries newest first, repeats
      collapse, resolved points and picks (window corners too) kept, own entries then a separator, derived distances and
      angles, OFFSET's distance prompt counts as a distance, nothing at Select objects, input from scripts, LISP, macros,
      Remote/MCP/Python and tracking prompts not kept, INPUTHISTORYMODE (setting canvas.inputHistoryMode). Parked: UCS or
      world storage unmeasured; bits 1 and 8 not built; a point refused by its prompt is still kept; the first point of a
      two-point distance is not kept; the implied window at the Command prompt keeps no corner.
- [x] 21. LENGTHEN DYnamic on polylines: AutoCAD 2021's console refuses it on every polyline ("Cannot LENGTHEN this
      object by dynamic point."); check in the GUI and do the same if the GUI refuses too.
      DONE 2026-11-30 (plan/Q3): refused on open polylines and splines ("...by dynamic point."), other
      refusals in AutoCAD's capitals, a spline that would run on refused. Parked: LENGTHEN's first prompt lacks "or [Undo]".
- [x] 24. The Publish window's copy path: needs a real window; drive the app in a test desktop session, or leave it to
      the maintainer's checks.
      DONE 2026-11-30 (plan/Q3): window-free tests of the copies box and the options clone. Parked: Copy
      Selected Sheets (a missing feature).

### Q4. Requests from the maintainer, 2026-11-29 (design first in the app UI Design artifact J3yNSVKeLNqd6aJnnVQMZ3)

- [x] a. Start-up window while OpenCAD2D.exe loads, as AutoCAD's.
      - Want: a small window (logo, version, a line naming the step and a progress bar) shown at once when the exe starts:
        settings, fonts and resources, the ribbon, plugins (Plugins folder), Lisps, Python tools, then the first drawing;
        it closes when the main window is shown.
      - Plan: design it in the artifact; show it from Program.cs on its own UI thread (so it paints while the main thread
        loads) or as the first window on the main thread with each step reported through a small IProgress; measure the
        start time before and after (it must not slow the start). No window for --screenshot, Remote-only or test runs.
      - Test: the step list and their order through the progress reporter, without a window.
      DONE 2026-11-30 (plan/Q4a; design: artifact board Splash, v234): 600x340, the steps CadAppHost.Run really
      does with fixed bar values, own STA thread, closes on the main window's first draw or as soon as a start question is
      shown, placed on the main window's monitor; start time unchanged (median of 6: 2.00 s without, 1.91 s with).
      Parked: a brief flash when a start hands its file to a running app; no per-plugin line.
- [x] b. The canvas has no keyboard focus after start-up and the first new drawing.
      - Now: after starting OpenCAD2D.exe and the first NEW, typing a command does nothing until the canvas is clicked.
      - Plan: find who keeps focus (probably the ribbon or the start tab); when a drawing is opened, made or switched to,
        give keyboard focus to the canvas (Keyboard.Focus after the tab is loaded, at Loaded priority) so typed keys go to
        the command line as AutoCAD.
      - Test: a Wpf test (no window shown) that the canvas is the focus target after NEW; and a look in the run copy.
      DONE 2026-11-30 (plan/Q4): the canvas takes the keyboard when a drawing is shown, the window is
      activated or the app menu closes, never from a box in use (a hidden command line does not count). Look in the run
      copy: first NEW then typing a command.
- [x] c. Remember the main window on close and restore it.
      - Now: nothing is saved; the window always starts at its default size.
      - Plan: on close save in settings.json: maximised or not, the restored bounds (RestoreBounds when maximised), the
        monitor. On start: put the window back; if that place is no longer on any monitor (a screen removed, a lower
        resolution), fall back to the main screen's work area; never start minimised. Per-monitor DPI respected.
      - Test: the clamp (a rectangle off every monitor comes back on screen) and the read/write of the settings, without a
        window and without touching %AppData%\OpenCAD2D.
      DONE 2026-11-30 (plan/Q4): settings group "mainWindow" (maximised, restored bounds), fitted to the
      monitors on start (960x600 least, centred on the main screen when off-screen). Look in the run copy.

### Left as they are (rare; numbers in the P1, P3 and P5 lines above)

- 14. DIESEL number edges: $(*,1e99,1e99) is 1.00000000E+99 in AutoCAD, E+198 here; an overflow is 0.00000000E+99
  there, the error text here; 9999999999999998 is 1.00000000E+16 there; the 16-digit fixed form.
- 15. rtos with a mode past 5 (AutoCAD: 1e20 in mode 9 gives 1.00E+20; modes 6, 7 and 10 give odd results).
- 16. Data link growth: rows added after the linked block are not taken into a Sum ending at the block (as Insert Row).
- 17. FILLET Polyline on a closed polyline starts its vertex ring at another vertex than AutoCAD; same shape.
- 23. Repaint pump during a save: every request that changes a drawing already waits for the save.

## The website and Share (planned 2026-11-23)

The opencad2d.com website is designed, not built: the Design artifact https://claude.ai/artifact/HzsdochEhENoSD3nzTRxMJ,
page "Website (C, Atelier)" (Home, Share, a tool's page, Upload a tool, Download, Share admin, and the app's Download
from Share window). Decided by the maintainer: the tool library is called Share; uploading needs sign-in with Google and
a reviewer's approval before a tool is visible; Share shows tools large, small or as a list; an admin page reviews
uploads and edits users' roles and the rules of each role. The uploader gives no version, command or licence: the
commands are read from the file, Share numbers each approved version (1.0, 1.1, ...), every tool is MIT, Share takes
source only (.lsp, .py, .cs or a .zip of them; no .dll or .fas, which a reviewer cannot read), and Share records each
file's SHA-256 (shown on the tool's page and in its versions; an upload equal to the live one is turned back; the app
compares it with the copy it has).

- [ ] W1. Choose the stack: hosting, the database of tools and users, file storage, Google sign-in, the malware scan.
- [ ] W2. Build the site from the design.
- [ ] W3. The app: a Download from Share window (design in the artifact, page "Website", board "App: Download from
      Share"). Paste a tool's link from its page, see its picture and details, download it into a Plugins or Lisps
      folder and load it; it waits on W2 for the links to resolve. The app asks the server only when the user presses
      Find or Download: no update checks, no background calls.

## Release

- [x] 2.2.0 (2026-11-30): the Plan 2026-11-29 (Q1-Q4) with GeometryHelper 13.16.1, released on the maintainer's word
      given before the night's work.
      Seen in the release's full check, not yet explained: RemoteServerRestartTests failed once (both tests: "The pipe
      OpenCAD2D.<pid>.again could not be made: Windows error 5" at CadRemotePipe.CreateOwn); three reruns of the suite and CI
      were green.
      DisplaySpeed20Tests.ARegenOfLinesOnThreeLayersInTurn_... sits at its limit on this machine (2026-11-30, idle: three
      layers 0.08 s against one layer x 1.12 = 0.07-0.08 s; failed 3 of 5 runs alone, passed in the 2.2.0 release check).
- [ ] Review by the maintainer of everything above
