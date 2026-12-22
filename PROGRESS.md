# Progress

The work list of OpenCAD2D: the 2D CAD app that works like AutoCAD 2021, with AutoLISP, Python, plugins and Remote,
split out of the GeometryHelper repository (`D:\GitHub\GeometryHelper`) in November 2026.

- `[x]` done; `[ ]` to do; `(running)` an agent is on it now.
- The maintainer adds, removes or reorders items; the lead takes the next open item from the top, ticks it when it is
  merged, and writes here what it leaves behind.
- If work stops (a usage limit, a crash), the next session reads this file first and carries on from the first open
  item. Every step says how it is checked.
- Finished work is summarised under "Done" and then dropped. The full list, with every step, decision and number, is in
  the history: `git show 77911ee4:PROGRESS.md` is the last long version (trimmed 2026-12-14), `3e44ef92` the one before, `cf1018c6` the one
  before, GeometryHelper `ddf1ff27` the one before the split.

## Open

- 2026-12-14 evening batch (restart-prompt-2026-12-14; int49 merged to main after F3INT49A all green: unit 23652, wpf 5401, plugins 174+135, remote 528, pystubs 77, mcp 922, python 1899 x2):
  - [x] hov1 mouse-hover lag on the S51 parking plan: highlight dots written straight into the picture (clip set once),
        tile path too, PREVIEWFILTER as AutoCAD 2021 (default 3); far view 23 -> 6 ms avg, closer 166 -> 16 ms (int49).
  - [x] ghm3 GeometryHelper GH-20 other sites: Merge3.Polylines/ConsecutivePolylines, solids (Extrude, Cylinder, Sweep,
        Revolve, Pipe, sweeps along arcs), Lengthen fixed; Corner2 not affected; Boolean3.Flat kept (design). GH main
        2bee3e8f (verify green), Lib in int49.
  - [x] ghm4 GeometryHelper R12 save names the arrowhead blocks of dimension styles and dimension overrides as the
        blocks are cleaned (GH main 7ecd06d0, verify green, Lib in int49).
  - [x] ghm5 GeometryHelper fb-12-13 DXF Mediums G1-05, G1-06, G1-08, G1-15, G1-19, G1-20, G1-21 fixed, G1-04 documented (GH a95bfbd5, Lib in int49).
  - [x] ghm6 (int54, GH ec2c57cf) GeometryHelper: 2D polyline elevation as AutoCAD (header 30 or 0), the remaining raw handle compares, DIMASSOC 332 path, audit report of a skipped repair.
  - [x] GripStretchPreviewSpeedTests best of 25 moves (int49).
  - [x] fl3 OleMetafileSizeTests.ManyMetafilesAskedForTogether counts busy pool threads of the whole process (red under load in F3INT50A, alone green 3x): assert the rise over a baseline (int51).
  - [x] vpd1 SVG/EPS/WMF plots of a layout leave out what viewports show (frame and model): done in int53
        (shares the viewport dash code of the canvas, to move to Core).
  - [ ] aud2 Gemini read-only audit (the maintainer, 2026-12-14; his example: PAN acts like -PAN): c1 draw/annotate,
        c2 modify/view, u1 user interface, m1 MCP/Remote -> .reports/feedback-2026-12-14, Claude verifies, FEEDBACK.md,
        then fix packages.
  - aud2 fix packages from verify/claude-commands.md (5 real Highs of 46; order by value):
    - [x] cmd1 realtime PAN and ZOOM (BUG-01 the maintainer's report, BUG-02), right-click menu per board CanvasMenuRealtime, Command menu Zoom realtime (int50; F3INT50A green but the OLE pool-thread test under load, alone 3x green).
    - [x] hi2 F-01 objects drawn during REFEDIT kept, D1-01 file commands from LISP/scripts/programs on the command line, D3-12 -INSERT finds drawing files (int51).
    - [x] hi3 BUG-25 BREAK closed polyline/spline, BUG-11/12 LAYOFF/LAYFRZ and EXPLODE in xrefs (nested too), F-03 HATCH hover, F-04 DIMBREAK (int52).
    - [x] hi4 WPF-02 Layer manager current layer, F07 MCP handle, LP-11 VPMAX clipped viewport (int52).
    - [x] hi5 LP-19 named paper size for Windows printing, LP-01 CTB/STB lineweight index 1-based as AutoCAD (int53, BREAKING index meaning).
    - [x] vpd1 viewports drawn in SVGOUT/PSOUT/WMFOUT with clips and per-viewport dashes (int53).
    - [x] crs1 save/switch/close robustness E4-02, E4-06, E4-14, E4-10, E4-07 (int53).
    - [x] hi6 F-18 DIM on polyline segments, BUG-03 TRIM self-crossing, BUG-24 FILLET non-coplanar (int54).
    - [x] cmd3 HATCH hover: boundary graph once per view (F-03 High), DIMBREAK culling (F-04): done in hi3 (e0840c290, int52).
    - [x] cmd4 layer picks in xrefs: LAYOFF/LAYFRZ (BUG-11 High), BUG-12 messages done in hi3 (int52); BUG-28 NOT REPRODUCED in cmd45 (the tile already toggles; Wpf tile test, int61).
    - [x] cmd5 DIM on polyline segments (F-18 done in hi6, int54); F-12 picked included angle 0..360 for ARC/PLINE (cmd45, int61); cmd45 also: TRIM stops a polyline (light and heavy) at its own corners as AutoCAD, straight-run vertices no boundary. Parked: AutoCAD quirks (first-half erase on straight runs, closed LW first vertex in a run left untouched), Ctrl + picked included angle (GUI).
    - [x] cmd6 (int55; OSMODE 0 with no window) prompts: BUG-26/U-09 re-ask on Enter, BUG-17, BUG-14, F-11, BUG-21.
    - [x] cmd7 (int55) blocks/attributes/tables: F-07, F-08, U-04, F-02, F-01 (U-03 dropped: stays 1 as AutoCAD).
    - [x] cmd8 (int56) hatch/boundary commands: F-06, F-19, F-22, F-24. Parked: 'HPSCALE inside -HATCH Properties sub-prompt; -BOUNDARY outer+island picks duplicate the island loop; BOUNDARY dialog form still makes each pick at once; -BOUNDARY repeat-pick wording (GUI check).
    - [x] cmd9 (int57; GH ghm8 UneraseObjects 4f7b8068) OOPS handles (BUG-13), PURGE (BUG-22).
    - [x] xrl1 (int56) -XREF/XATTACH writes the layer records of nested xrefs (b|WALL) as AutoCAD, so LAYOFF in a nested xref needs no fallback (from hi3); with the hi3 review lows: N1 fallback to the nested reference's own layer, N2 nested xref with no model box, N3 mirrored xref text prefilter, N4 DIMBREAK Multiple crossing dimensions test.
    - [x] (int65, GH 79b03d95) xrl2 (parked from xrl1): reload removes the xref-dependent layers the new file no longer has (AutoCAD removed nb|ROOFB; we keep it, also top-level); reload of a parent echoes Reload Xref "nb"/"nb" loaded for nested files; LAYOFF fallback three levels deep with layer 0 should take the inherited layer (carrier from LayerInBlock); host block records of nested xrefs (nb 70=36, nested overlay *U1); text in an xref is picked only near its insertion point (needs real text boxes).
    - [x] olet1 (int59) OleMetafileSizeTests.ManyMetafilesAskedForTogether_WaitWithoutHoldingAThreadEach failed in F3INT55A and F3INT56A (12-20 more pool threads busy, other work settling) though it sits in the speed collection; green alone 3x. Make it robust (measure the pool rise of its own work only, or wait for the pool to settle first).
    - [x] cmd10 usability (BUG-07 REJECTED by AutoCAD 2021 measurement in cmd10c: AutoCAD refuses TRIM/EXTEND of a hatch too, "Cannot TRIM this object."; parity tests in int60; USE-01 + U-01 done in int57 as cmd10a; USE-02 + U-02 done in int58 as cmd10b; only BUG-07 TRIM of hatches open): USE-01 Layer manager during commands, U-01 in-place MTEXT for MLEADER/DIM, USE-02 TRIM
          freehand/fence, U-02, BUG-07 TRIM of hatches.
    - [x] txt2 F-25 DECIDED by the maintainer 2026-12-14 (changed from (a) to AutoCAD): TEXT and MTEXT always take the text
          style's width factor, as AutoCAD 2021; the global width factor (0.8) no longer overrides it (int51; BREAKING GlobalSettings.WidthFactor removed).
  - e4 crash/data-loss packages (verify/claude-e4.md: 34 confirmed, 8 High):
    - [x] crs1 save/switch/close robustness: E4-02, E4-06, E4-14 (save half), E4-10, E4-07 (int53).
    - [x] crs2 (crs23, int54) Esc interrupts AutoLISP (E4-01 High: (while T 1) freezes the app).
    - [x] crs3 (crs23, int54) block cycles hang opening/drawing (E4-15 High).
    - [x] ghm7 (int58, GH a7d4ee7f) GeometryHelper AUDIT reports and fixes self-referencing blocks as AutoCAD 2021 ("Blocks are self referencing", "Block \"A\" references block \"A\"", deletes the reference), then RECOVER/AUDIT in the app (from crs23).
    - [x] crs4 (int55; + E4-09) isolate faults of other code: E4-04 (plugin Changed handler), E4-13, E4-40, E4-11+E4-39, E4-05.
    - [x] crs5 (int60) Remote/tool-run/OLE state: E4-37 undo groups per connection closed on disconnect (runs too), E4-12 blackboard refuses enames as AutoCAD, run open/new/activate/commit refused while a dialog is up; E4-09 was done in crs4; publish question at exit not reproduced (pin test).
    - [x] crs6 (int62) undo bookkeeping: E4-17, E4-19, E4-03, E4-16, E4-20, E4-35, E4-34 (+SKETCH), E4-32 (+REFCLOSE, -ARRAYCLOSE) fixed; E4-33 fixed by cmd9; U06/BUG-17 done in cmd6; LAYISO undo as AutoCAD.
    - [x] (int63) crs7 low input and API guards: E4-21 wildcard star collapse + 1 s timeout (no match), E4-24..27 non-finite input guards, E4-23 refusal, E4-28..31 API guards, E4-U01 trim in BEDIT; E4-22 and E4-U08 not faults (AutoCAD measured). Follow-up crs8: AutoCAD 1E100 input limit.
    - [x] (int66) crs8 AutoCAD 1E100 input limit (rewrite 9 old tests).
    - [x] (int64) mcp7 ui-mcp package 7: F08 add_insert attributes, F09 effective block name, F10 edit_text rotation and end spaces, F11, F12, F13 stretch window (C when flat), F27 attribute layer 0, F33 (F07 done hi4).
    - [x] (int66) rem8 ui-mcp package 8: F06, F02, F15, F01, F03, F16 (F05 done crs5).
    - [x] (int66) mcp9 ui-mcp package 9: U01 subset (set_current_dimension_style, edit_table, set_page_setup), U06, U02, U03, U04, U12.
    - [x] (int66) lay9 LAYISO froze the app ~25 s on a 355-layer drawing (maintainer 2026-12-15): one edit for all layers (21.3 s -> 0.54 s); lay10 -LAYER wildcard + Layer Manager multi-select in one edit, LAYISO default Vpfreeze as AutoCAD.
    - [x] (int65) xrl2 + GeometryHelper bulk layer erase (GH 79b03d95); cif1 LispCommandLineTests in LispSerial (CI race).
    - [x] rem9 F16 follow-up (int102): style/linetype names on a read object resolved on demand via GeometryHelper MissingNameResolver (no eager merge).
    - [x] rem10 F15 savepoint cost (int103): undo marks pack the drawing at mark time; run_plan 100 steps 502-535 -> 51-55 ms, no leak.
    - [x] (int67) und1 undo kept the whole drawing per command (185 MB save + pack): 100 layer edits 30-35 s -> 11.4 s.
    - [x] (int68) pfs1 speed audit: Int snap Z cache kept across edits (first snap 8.2-9.3 s -> 84-161 ms), AddApparent nearest pairs first (2.9 s -> 10-23 ms), circle-circle false point.
    - [x] (int69, GH main d7c2647f) pfa1 layer name index (GH ghli1 d163a269): SELECTALL/SELECTSIMILAR 61 s -> 0.2 s, PURGE dialog 295 -> 6.3 s.
    - [x] (int70) pfq1: undo kept-layouts leak (OOM), JOIN Space, MEASUREGEOM 60 s, ribbon PROPOBJLIMIT, layer state save rebuild.
    - [x] (int71) cif2: two installs of one tool no longer collide (the work folder is settled under the folder lock).
    - [x] (int71) pfe1: ERASE 1 000 of 309 000 23.5 s -> 0.69 s, -WBLOCK 20 -> 10 s, MVIEW layout 2.6 s -> 4 ms.
    - [x] (int72) pfn1: big block grip drag 5.6 s -> under 1 ms per step; attribute grip 160-270 -> 28-32 ms.
    - [x] (int73) pff1: HATCH/BOUNDARY pick on a large plan 23-27 s -> 0.6-1.5 s, shop drawing 22-27 s -> 1.2-1.8 s (GeometryHelper 2dedf538).
    - [ ] (parked after 3 rounds) pfr1: TRIM/EXTEND with big blocks; branches fix3/pfr1 + GH fix/ghpg1 kept (ps EXTEND hover 2.4 -> 5.8 s, memo thrash).
    - [x] int74 pse1 (main): Properties 1 000 dims 107.7 -> 4.5 s, DIMEDIT 100 12 -> 1.9 s.
    - [x] int75 pfw1 (main): LAYWALK Purge 20 layers 19.5 -> 1.17 s, one undo step as AutoCAD.
    - [x] int76 (main): pse2 per-change listeners, CHANGE 250 4.3 s -> 0.2 s, QDIM 500 20 s -> 4-6 s, SPELL 100 2.3 -> 1.0 s; pfm1 render worker frees the closed drawing (672 -> 8 MB).
    - [x] int77 (main): pfz1 HATCH/BOUNDARY read heights within the tolerance of nought as the floor (GeometryHelper f2a23bba); pfl1 lasso preview fast on heavy drawings.
    - [x] int78 (main): phd1 -HATCH separate hatches draw order 13.0 -> 0.20 s; pfs2 snap on heavy blocks (Int 30.6 s -> 0.2 ms, GCE 5-10 s -> 0.6 s cold, Insertion 0.6-1.4 s -> 40-147 ms, every MINSERT cell); pan1 CANNOSCALE autoscale per block (465 -> 72 ms synthetic).
    - [x] int79 (main): pte1 GROUP/UNGROUP/data links keep the display (S51 frame 4-6 s -> 0 ms); pvl1 VPLAYER one edit (160 changes 0.87 s -> 1 change 0.155 s).
    - [x] int81 (main): pdo1 P-E3 part 2: DRAWORDER/TEXTTOFRONT/-BLOCK keep the display + K draw order in-place patch (S51 3.5-4.6 s, AutoCAD 0.1 s).
    - [ ] (parked) pdo2 drawings with duplicate handles differ from a REGEN more often since DRAWORDER keeps its list (OOPS of a duplicated handle draws it twice); damaged drawings only.
    - [x] int80 (main): pst1 STRETCH preview moves whole objects as a ghost (ps big INSERT 563 ms -> 0.00 ms per move).
    - [x] int82 (main): pcm1 P-E5 Core part: MIRROR/ARRAY dimensions without throw-away copies, OLE copies keep the decoded picture (S42 3.9 s -> 0.12 s), ARRAY box once.
    - [x] int83 (main): und2 per-edit undo save on DWG-opened drawings: one edit on S51 81.8 -> 0.99 ms, MCP add_line x 200 18.0 s -> 0.31 s (GeometryHelper 90a0cbef).
    - [x] int84 (main): pxr1 -XREF Unload 78.8 -> 2.45 s, Bind 36.6 -> 7.07 s (one-pass renames and erases, GeometryHelper 963f8fed).
    - [x] int85 (main): pcg1 P-E5 GeometryHelper part: *D names from the last given, placed-block caches kept, OLE frames written once (COPY 1 000 dimensions 3-4 -> 1.5 s).
    - [x] int86 (main): pxr2 -XREF Bind/INSERT/WblockCloneObjects keep extension dictionaries (XCLIP), GeometryHelper 7b31d206; ppr1 Properties/QSELECT one-row reader (Color 10 000 1.4 -> 0.5 s).
    - [x] int87 (main): pfd1 FIND reads each block once (S51 2.9-3.6 s -> 0.31-0.38 s), table Replace All draws once (1.49 -> 0.09 s).
    - [x] int88 (main): pbp1 Blocks palette / INSERT gallery share one copy and keep pictures; pds1 DIMSTYLE draws again only what reads the style.
    - [x] int89 (main): pou1 OLE pictures found again after undo/redo (S42 undo 4.6 -> 0.56 s).
    - [x] int90 (main): ppd1 PDF font subset 1.85 -> 0.76 s and 1 990 -> 135 MB allocated, plot preview pan under 1 ms, printer sheets read once.
    - [x] int91 (main): prf1 REFEDIT/REFCLOSE draw again only the block's references (S51 2.8 s -> 0.01 s); pgo1 OLE read once + hex decode in one pass (S42 first display 4.9 -> 3.4 s, decode 2.31 -> 0.43 s; GeometryHelper c46fd820).
    - [x] int92 (main): pz1 IMAGEFRAME/XCLIPFRAME redraw only images and clipped references (0.9-1.1 s -> 11 ms), a PDF of several layouts builds model space once (248 -> 81 MB), DIVIDE 1 000 38-46 -> 9-12 ms, PDF cache keeps 32; pmq1 MTEXT editor arrow key 30 -> 0.5 ms at 10 000 SHX letters, DBLIST 600 195 -> 63 ms. PB-06 (history UpdateLayout) not reproduced and PB-16 (table row relayout) not identical: dropped; PD-11 -LAYOUT SAveas left (rare).
    - [x] int93 (main): gher1 the first frame after ERASE of an entity the draw order table lists is patched in place (300 000 lines 151-305 -> 7-27 ms; GeometryHelper draw order lineage); Lib GeometryHelper 7516deb0: ghbd1 -XREF Bind clone stage one pass (8.8 -> 3.1 s flat, 4.5 -> 2.6 s nested), ghge1 nested INSERT boxes without writing records (439 -> 187 ms); ghog1 OLE head rewrite already fixed by ghcm1 (7.4 -> 1.4 ms per move). Timing tests CopyAnonymousName/LayerOffXrefText/Pdo1/Pfe1 failed only under load (alone green).
    - [x] int94 (main): pst2 STRETCH of a clipped viewport as AutoCAD 2021 (viewport alone changes nothing, whole pair keeps the view, boundary moved alone keeps the view); pxr4 copied associative dimensions stay tied on -XREF Bind, -BLOCK, -WBLOCK, INSERT and PASTECLIP, same-drawing copies keep refs to uncopied originals (GeometryHelper 3a94168c). PerChangeListener timing failed under load only.
    - [x] int95 (main): pds3 entmod/RENAME of a DIMSTYLE draw again only the leaders, tolerances and blocks that read it (AutoCAD: entmod does not redraw dimensions); pcm3 a radius/diameter at its default place with a leader is laid out afresh from its points as AutoCAD (no read-back of its picture): annotative drift +34.62 mm per redraw gone, ARRAY/EXPLODE/MIRROR words right (replaces pcm2, branch kept). Full check all green.
    - [x] int96 (main): fint1 INT of two curves of one INSERT needs them at one height, as AutoCAD (APPINT otherwise), per-record curve lists with box rejection (34 000 nested refs first snap 0.12-0.14 s, dense grid moves 7-11 ms), MINSERT cells; ftilt1 Geometric Center of a polyline with arcs in a tilted plane = AutoCAD to 6 places.
    - [x] int97 (main): pxr3 not a fault (the opened DWG's ToText keeps pointers to unread objects, Save drops them; undo is Save-exact), 12 guard tests; tmu1 undo/redo keep $TILEMODE and $PSLTSCALE with the space shown (AutoCAD: TILEMODE and CTAB never disagree), read-ahead reuse kept; pds4 adding/deleting/purging a DIMSTYLE draws again only what reads it (add 207 -> 58-75 ms on 204 000 items).
    - [x] int98 (main): pds5 an arrowhead block made by DIMBLK/DIMLDRBLK, Properties arrow rows, DIMOVERRIDE, Override or QLEADER draws again an INSERT that names it (anonymous *D pictures ignored); pfz2 HATCH/BOUNDARY take boundary objects at any elevation (AutoCAD projects; a line climbs beyond 1.42E-3 of its run and 0.001), spline control points read once. Full check all green.
    - [x] int99 (main): pfz3 a refused entity in a block (climbing line, tilted circle/ellipse/polyline) is left out alone, as AutoCAD; pfz4 a spline on no plane or on one line is projected, a planar one off the floor's plane left out (AutoCAD w1-w8); phu1 HATCH/BOUNDARY results at UCS origin Z + ELEVATION, exact loops built on the floor and raised. Timing tests failed only under load (int99 vs main alternating on a quiet machine: 3/3 green both).
    - [x] int100 (main): ghfit1 (GeometryHelper closed fit right; tests only, GH 74d8e203); psp1 SPLINEDIT Close and MCP make AutoCAD's closed clamped cubic with the seam tangent; psp2 entmake of fit splines ignores group 70 and closes only by a repeated first point, all lists with >= 2 fit points refit; psp3 entmod refits only when fit groups change (file splines kept as they are). PerChangeListener flaky only.
    - [x] int101 (main): feedback-2026-12-13 leftovers: fb3a CMD-02/07/09/10/11/22/23/25 fixed as AutoCAD (05/06/15/11b not faults; CMD-20 needs a GUI probe); fb3b WPF-02/05, F-02 (pip/venv -I -X utf8, PYTHONPATH/HOME/STARTUP dropped), F-10 (ActiveX ellipse axis swap angles; AutoCAD unmeasured, needs a GUI probe); WPF-04 refuted (ShowDialog already disables). Mcp testhost crashed once in the full check, rerun 1005 green.
    - [x] int102 (main): fb3c F-01 plugins obey SECURELOAD/TRUSTEDPATHS as AutoCAD (one question per source plugin over its .csproj and .cs files); rem9 Remote names on demand; GeometryHelper 95d3efba (fb3g, MissingNameResolver). Full check green (PyStubs count fixed and rerun).
    - [x] int103 (main): rem10 undo marks packed at mark time. Full check green but the VlSort timing test under load (green alone 3/3).
    - [x] int104 (main): f10 ActiveX ellipse radius puts refuse as AutoCAD 2021 (fb3b swap removed); GeometryHelper 7296599b ghsat1 (ACIS vertedge-sys-attrib as AutoCAD). Timing tests Pdo1/PerChangeCost/Pfe1/PerChangeListener failed under load; main fails the same under the same load (A/B).
    - [x] int105 (main): cmd20 object snap tracking under ORTHO gives the crossing with the ortho axis (AutoCAD 2021 measured by window messages; object snaps still win); upd2 Check for Updates and Download from Share stay centred as they grow (the maintainer's update-window fault). Unit timing tests failed under load only (3 others green alone).
    - [x] int106 (main): pv1 (PV-01/02/04/09/10: INSERT and grip ROTATE drag under ANGBASE/UCS, no locked-layer ghosts, DRAGMODE, COMMANDPREVIEW and 13 more preview variables as AutoCAD 2021); ui1 (UI-01..05: first start maximised in the work area, palettes on the app's monitor, 22 tall dialogs fit, long questions scroll). Full check green but the PerChangeListener timing flake (green alone 2/2).
    - [x] int107 (main): sp1 SP-01..03 LISP loops: kept non-space index, narrow records for entmod in blocks/tables and ActiveX adds, tblnext snapshot kept (50 attribute entmods 1.76 s -> 84 ms, 1 000 block-line entmods 56 s -> 0.26 s, 10 000-block tblnext walk 108-230 s -> 0.8-1.3 s); Block Editor cases redrawn. Full check green but the VlSort and PerChangeListener timing flakes (green alone).
    - [x] int108 (main): ac1 (AC-01 FILLETRAD 0 + GeometryHelper f5fa283a header defaults as AutoCAD, AC-03 XLINE/OFFSET OFFSETDIST, AC-04 next-round prompts, AC-05 Last at polyline prompts, AC-07 Esc in -LAYER, AC-08 TRIM Undo, AC-09 eight variables; programs cancel whole); ac2 (AC-02 every command leaves an undo step, empty when it changed nothing). Full check all green, no flakes.
    - [x] int109 (main): sp2 SP-04/05/06 named-object edits keep the display (STYLE New 317 ms -> 0, LINETYPE Load 274 -> 0, LAYOUT Rename 271 -> 0, TABLESTYLE Modify 256 -> 4, BSAVE 254 -> 36); tsb1 TABLESTYLE/MLEADERSTYLE Modify apply inside block definitions. Full check all green.
    - [x] int110 (main): sp3 SP-07/08/09/10/12: Remove 20 000 of 50 000 12.8 s -> 0.02 s, Undo of a 50 000 window 19.7 -> 0.03 s, ssget L loop 4.3 -> 1.3 s, -PURGE All 2.19 -> 0.94 s, BLOCK dialog preview 0.42 s -> 0, user arrowhead dialogs 0.51 -> 0.08 s. Full check green but the PerChangeListener timing flake (green alone 2/2).
    - [x] int111 (main): ui2 (acad.pgp read once per session, written only to %AppData%\OpenCAD2D\acad.pgp keeping encoding/endings/comments, REINIT in every drawing; AutoCAD 2021 default Ctrl keys); pv2 (LENGTHEN DE/P/T, grip Reference, TRIM/EXTEND fence/crossing/path previews; window preview up to 100 000 objects by handle value). Speed tests Pdo1 0.40/0.35 and Sp12 1.91/1.50 fail on main too under the same load (A/B identical).
    - [x] int112 (main): ac3 (AC-06 -HATCH ?, AC-10..21 prompts broken before options, SPLINEDIT/QDIM/MEASURE/FILLET/AREA/PEDIT messages, LIST widths, RECTANG/MIRROR coincident points, XLINE/-INSERT refusals, AC-23 LEADER 72) as AutoCAD 2021; ui3 (CPLOTSTYLE, -PLOTSTYLE, Plot Style box; PLOTSTYLE dialog waits for design). Old src/OpenCAD2D.Core/plan notes deleted (maintainer). Full check green but timing tests under load (green alone; Pdo1/Sp12 as on main).
    - [x] int113 (main): GeometryHelper 2738964b (ghsp2: SPLINE planar 8 / linear 16 flags and normal as AutoCAD, slack 1E-10 measured absolute; MTEXT without 72 reads ByStyle, DWG writes 5); LEADER sets LeftToRight once. Full check ALL green, no flakes.
    - [x] int114 (main): sp4 SP-11 ssget narrow read (colour filter 252 -> 110 ms on 100 000 lines), SP-13 XREF preview off the window's thread and cached (240 -> 2.7 ms), SP-14 Remote/MCP hatch/VPLAYER new names keep the display (hatch on a new layer 260 -> 3 ms; Remote commit of 3 000 changes 14.4 -> 3.8 s); Pdo1/Sp12 guards 0.6 s / 2.5 s. Full check green but two timing tests under load (green alone).
    - [x] int115 (main): pv3 grip dimension input (stretching a line, arc or polyline grip shows the length/angle fields of DYNMODE 2 and takes typed values, Tab between them, as AutoCAD 2021). Full check green but timing tests under load (green alone; box drag 100 000 lines A/B main 169-207 ms vs int115 169-181 ms).
    - [x] int116 (main): sp5 (MLEADERSTYLE Standard narrow; DesignCenter and tool palettes take XREF's kept pictures off the window's thread, two reads at a time, unwanted reads dropped; the DesignCenter pane is told when its picture is made); GeometryHelper 04f9c3f0 ghpl1 (missing $PLIMMAX reads (12, 9) as AutoCAD; flat splines settle their flags after a non-uniform transform and InsertKnot). Full check green but 9 timing tests under load (green alone: unit 20/20, Wpf 13/13).
    - [x] int117 (main): pv4 (grip dimension input holds two values at once, a third lock releases the oldest, a length and its change replace each other; a refused Enter keeps the typed number with the caret at its end); sp6 (DesignCenter's pane reads only the row first selected). Full check green; one StartUpWindow failure came from a coder's Wpf run overlapping the check (green 4/4 alone).
    - [x] int118 (main): pv5 PV-05 drag ghosts and command previews draw their linetype and, with LWDISPLAY on, their lineweight (dash rules and width shared with the Skia renderer; at most 40 000 dashes a frame, the move's scale counted); PV-11 grip ROTATE/SCALE Reference Points previews. Full check green but 2 Wpf timing tests under load (green alone 10/10).
    - [ ] (measure) BCLOSE Discard after a style Modify made inside the Block Editor: OpenCAD2D rolls the style back with the block (undo to the BEDIT start); measure AutoCAD 2021 (BEDIT B, MLEADERSTYLE/-DIMSTYLE Modify, BCLOSE Discard, read the style back).
    - [ ] (parked) ghsp3 2026-12-21: planar 8 for flat fit splines is done (ghsp2/ghpl1). The 3107 read: AutoCAD 2021's DXF loader (accoreconsole, entget + .NET Spline) drops 2048 on a clamped record and reads it as a closed fit spline (70 1067, 5-6 fit points), honours periodic only in its own unclamped 4/5 form, and recomputes the planar bit from the points on load; even its own periodic spline saved as DXF reloads not periodic (a DWG keeps it). GeometryHelper keeps AutoCAD's in-memory semantics (IsPeriodic = 2048 + smooth seam; D17-D22 tests 'as AutoCAD read it' contradict this measurement). A one-line change broke 14 GH tests; options: A drop 2048 / settle planar at entmake/entmod/DXF open in OpenCAD2D, B change GH and rewrite D17-D22, C read/write AutoCAD's periodic form. Parked (rare: LISP entget of a periodic fit spline). Scratch: .claude/tmp/ghsp3.
    - [ ] (open) feedback triage 2026-12-21 (.claude/scratch/triage/TRIAGE.md): OpenCAD2D 85 rows still hold, ~105 fixed, 21 drop; GeometryHelper 4 hold (GH-14 parked, GH-05, GH-23, G1-10), 16 fixed, 20 drop. Packages P1 typed input+Properties (fp1), P2 plot output (fp2), P3 LISP parity, P4 layouts/viewports, P5 files/saving, P6 styles/attributes/BEDIT, P7 ribbon/Hatch tab/double-click, P8 MCP/Remote/Python, P9 hardening.
    - [x] (int131, pd1) USE-11: warn when the Layer manager or the ribbon turns off the current layer (Hidden Messages entry, question window) — new UI, design first (fp1 skipped it).
    - [x] int119 (main): bes1 (TABLESTYLE/MLEADERSTYLE Modify redraw a block's INSERTs while the Block Editor is open on it; <Current Drawing> kept); fp1 triage P1 (right-click Enter takes typed text, Select Color keeps the colour, the window changes the objects not on a locked layer while the API refuses whole, command box Ctrl keys, Paste To CmdLine blank lines). Full check green; one memory timing test under load (green alone).
    - [x] int120 (main): fp2 triage P2 plot output (OLE/metafile pictures at the sheet's 288 dpi, fine linetypes plotted as dashes on their plotted lengths, a pattern whose widest gap is under the pen plots solid, pen-wide dots, TEXT/MTEXT in unevenly scaled blocks as AutoCAD measured, hatch island styles by loop flags, Scale lineweights ratio, VP transparency in the model key). Full check ALL green.
    - [ ] (measure) fp2 leftovers: plotted dot size on paper (LP-07) and dots under a Butt-ended pen; Scale lineweights in Model space; oblique text under EXPLODE keeps a cos factor (we keep the vertical extent).
    - [x] int121 (main): fp3 triage P3 LISP (ssget "+." modes, entmake 410/67 incl. POLYLINE and attributed INSERT, layoutlist, initdia, acad_colordlg, startapp, ACADLSPASDOC, ActiveX Layouts/ActiveLayout/GetVariable/SetVariable/Regen/ZoomExtents); fp4 triage P4 (maximised locked viewports zoom, clip boundaries pick their viewport, AddViewport annotation scale, layer states keep xref layers and viewport freeze/overrides). Full check ALL green.
    - [ ] (open) fp3 leftovers: (ssget ":E:S") at a point on nothing gives nil at once in AutoCAD (a11 G6), ours starts a window; ssnamex of an interactive pick; initdia reaches file dialogs only (HATCH/TEXT/MTEXT/PLOT); acad_truecolordlg, initcommandversion; the rest of the ActiveX Document members (Documents, Preferences, Dictionaries, HandleToObject, SendCommand, PurgeAll, Save, SaveAs, Zoom*, Add*).
    - [ ] (open) fp4 leftovers: plot-style overrides in a named-plot-style drawing saved from a viewport (unmeasured); 0x20 freeze on restore vs mask bit 0x200 (unmeasured); MCP edit_viewport/set_viewport_scale leave an annotation-scale XRecord stale; VPLAYER Select of a clip boundary; paper space as viewport 1.
    - [ ] (design) D3-01 .dwl/.dwl2 lock files and read-only open (Core IsReadOnly/WRITESTAT, lock write/remove, stale locks; Wpf 'in use by' prompt and Open Read-Only) — new UI, design first; AutoCAD's .dwl format needs a GUI probe. Designed 2026-12-22 (DrawingInUse on the canvas); accoreconsole writes no .dwl (tried), so the format needs the window's AutoCAD; then code.
    - [ ] (open) fp6 leftovers: -RENAME Dimstyle renames ABC$n children where AutoCAD leaves them; MLEADERSCALE after a Modify of the current style is unmeasured (console showed it unchanged until set current again); the Annotative multileader style of acadiso.dwt not added; MCP LocalBackend.New does not pin MEASUREMENT.
    - [x] int122 (main): fp5 triage P5 (SAVE to another name writes a copy as a save, Options' Save as for QSAVE/SAVEAS without pinning, big-font DWGCODEPAGE for drawing and measuring, -XREF .dwg default, template description); fp6 triage P6 (PURGE spares the Block Editor's block, Standard multileader/table styles in new drawings as acadiso/acad.dwt and AutoCAD's no-style values, MLEADERSCALE, TEXTEDIT on a locked layer, multiline attributes). Full check ALL green.
    - [ ] (open) fp5 leftovers: the window's SAVE dialog (FILEDIA 1) still renames (AutoCAD unmeasured); WBLOCK and DXFOUT do not follow Options' Save as; a DXF-named drawing is not offered Options' type; MCP save_as/Remote still use CadCopyWriter (no save events).
    - [ ] (open) fp6 leftovers: WBLOCK's target now holds the Standard styles (AutoCAD unmeasured); add_mleader_style and Manager New without 'from' start from 2.5 defaults; GeometryHelper: (done, gh9) drop the template read-back through the internal DxfTableStyle.MakeCellStyleMap.
    - [ ] (open, from the fp7d review) the canvas draws a multileader's ByBlock words in the layer's colour, not the multileader's own; Properties writes Text color, Text style, Rotation and Defined width to the record's scale only; words mirrored with MIRRTEXT 1 are drawn above their point; FIND's replace may write the record only.
    - [ ] (open) fp9 leftovers: F-21 plugin settings all-or-nothing (Audit23 Row46 pins the partial apply; option: check every value before setting any); O8-19 linked range grown beyond the table (probe first); (done, gh9) GeometryHelper DxfField.GetChildren/ToText against cyclic input.
    - [x] int123 (main): fp8 triage P8 (Remote undoGroup cancel so a failed MCP edit is taken back, MCP changed check over every polyline vertex, attached trim/extend read near the picks with a box check of the whole layout, CadObjectFilter.DxfType and GetObjectsWithBlocks for Python entities()/get_selection, examples in a fresh process); fp9 triage P9 (cyclic FIELD cut on the ancestor path with a read limit, DIESEL call budget, hover-highlighted gradients drawn by one tile). Full check ALL green.
    - [x] int124 (main): fp7 triage P7 (WPF-04 eight dead ribbon buttons enabled; UX-01 ribbon and status-bar buttons take no keyboard, dialog buttons still do; a click on a ribbon button sets a changed value typed in a ribbon box; UX-02 focus back to the canvas from ribbon combos; WPF-06 HATCH Inherit properties (HPINHERIT) for the Hatch Creation tab Match Properties; WPF-07 Hatch tab buttons leave HATCH sub-prompts first). Three review rounds. Full check ALL green (unit 26365, wpf 5831).
    - [x] int125 (main): fp7b Hatch Editor Match Properties as a -HATCHEDIT Inherit properties step (drawing-only patterns carried from the source, HATCH too; annotative source/target); fp7c WPF-08 double click by kind from AutoCAD 2021's Double Click Actions (acad.cuix: PEDIT, SPLINEDIT, MLEDIT, TEXTEDIT, EATTEDIT, BEDIT/PROPERTIES by BLOCKEDITLOCK, REFEDIT, IMAGEADJUST, Hatch Editor tab, Quick Properties incl. arrays, center marks, multileaders); ux5 UX-05 Blocks palette Uniform Scale / Scale (X, Y, Z), a uniform-only block placed takes X on all axes. Full check ALL green (unit 26390, wpf 5873).
    - [x] int126 (main): lo1 (ssget ":E:S"/":S:E" on nothing gives nil at once, typed or clicked, echo once; plugin settings set all or none on any non-fatal setter exception) and am1 (right-click Array submenu for one associative array, rectangular/polar/path as PopMenuRoot.cui PM_0151/0155/0154; one OptionItem helper for Draw Order, Group and Array). Full check green but two timing tests under load (unit Fp9Hardening ManyGradientsHighlightedByThreads 21 s, wpf PerChangeListenerSpeedTests), both green alone (3/3, 2/2).
    - [x] int127 (main): ms1 AutoCAD 2021 measures: SELECT Multiple "0 found"; (ssget ":E") miss says "0 found" and asks again (typed or clicked); MLEADERSCALE kept on a Modify, reads 0 and takes 0 only while the current style is annotative; new drawings hold the Annotative multileader style. Full check ALL green (unit 26407, wpf 5904).
    - [x] RELEASED 2026-12-22: GeometryHelper 14.1.0 (tag v14.1.0 d3321fda, NuGet) and OpenCAD2D 4.1.0 (tag v4.1.0); release full check F3REL410 green but one flaky unit test.
    - [x] int128 (main): fl1 a save reactor keeps what it writes when another drawing loads (vl-load-all), a getstring there is refused, two flaky speed tests made ratios; ms2 new drawings have the styles of acadiso.dwt/acad.dwt, PURGE of an unused Standard dimension style, WBLOCK keeps the drawing's own layer 0, styles and variables (4.1.0 lost them); ss1 the options of (ssget ":S"); ss2 `, N total` as AutoCAD. Full check F3INT128A ALL green (unit 26552, wpf 5905, plugins 189+141, remote 581, pystubs 77, mcp 1018, python 1922 x2).
    - [x] int129 (main, 2026-12-22): me1 + ss3. Full check F3INT129A green but DisplaySpeed20Tests.ARegenOfLinesOnThreeLayersInTurn under load (1.39x, limit 1.16x; green alone 3/3).
    - [x] int130 (main, 2026-12-22): lt1 + me2 + fp7d. Full check F3INT130A: unit 26812 and 3 red, Wpf 5923 and 2 red, the rest green. Command count, the Shortcuts description of MLEADERCONTENTEDIT and the guard list of FieldCommand fixed; OleWriteBackTests and Sp11SsgetFilterSpeedTests green alone (57/57); Wpf rerun 95/95.
    - [x] int131 (main, 2026-12-22): ss4, dm1, gh9, pd1, ad1, wb1, at1, pl1, rl1, Lib of GeometryHelper 0d42f9a9. Full check F3INT131A: unit 27038, Plugins 330, Remote 581, MCP 1018, Python 1922 on both runtimes green; Wpf 6042 and 2 red, PyStubs 76 and 1 red: a wait loop in a test, the counts of python.md, and the palette's speed test under load; all three green when rerun (35 of 35, 77 of 77).
    - [ ] (in progress, 2026-12-22) int132: ls1 (entmake/entmod refit Fit and Align texts, more ActiveX, acad_truecolordlg, initcommandversion; merged), ml1 (annotative multileaders in Properties and FIND, mirrored words; with GeometryHelper ghml1), ex1 (NCOPY and Express Tools commands: FLATTEN, TCOUNT, TORIENT, EXTRIM, BLOCKREPLACE, COPYM, BCOUNT; round 2; TCASE, TCIRCLE, GETSEL, MOCORO, BSCALE not built; then the UI-12 Express Tools tab), ds1 (style leftovers: R12, $ names, acadiso.dwt's Annotative styles, MCP MEASUREMENT; in review), pr1 (audit of Properties against AutoCAD).
    - [ ] (in progress, GeometryHelper ghml1) the words of a multileader take its own colour where TextColor (92) is ByBlock or ByLayer, else 92, never context group 90 (DxfMLeader.Explode.cs:604; AutoCAD measured, .claude/tmp/ml1); ExplodeBroken leaves out the text frame, so the canvas draws none. Parked: a rotation turns the words' point too in AutoCAD ((530,120) -> (413.013,356.603) at 30 degrees).
    - [ ] (open, from at1) an annotative ATTDEF set to Fit or Align and changed through ActiveX gets a wrong factor (60.6), and annotative justified ones are placed by the default; GeometryHelper DxfDBText.Realign/GeometricExtents measure an ATTDEF by its default, not its tag (source boxes of ARRAY and COPYBASE, JSON and graph exports).
    - [ ] (open, from pl1, pd1) a layer or text style change does not redraw the open Blocks palette's pictures; a quick second pick in a ribbon box is dropped; the multileader and table style boxes are blank after Cancel; the System Variables window's place is not saved when it is left open at quit.
    - [ ] (open, from wb1) a WBLOCK of a dimension drawn in an xref gives a DXF that AutoCAD refuses.
    - [ ] (open, from ds1) centred TrueType words are drawn up to 0.25 mm off AutoCAD's place at height 10 (read from the code: Skia's width, CadSpatialIndex.cs:643, SkiaCanvasRenderer.cs:7470; the stored points are right); an R12 file with no $DIM variables reads our 2.5 where AutoCAD reads 0.18 (CadHeaderDefaults.Apply returns early); R12 refuses LEADER (GeometryHelper).
    - [ ] (measure) BCLOSE Discard cannot be measured in the console (no BEDIT there).
    - [ ] (flaky) BlocksPaletteSpeedTests, 5000 blocks: 239 ms in the full check F3INT131A against a limit of 200, 32 ms alone.
    - [ ] (measure) accoreconsole reads and writes properties by the palette's names after (arxload "AcApp.crx"): setpropertyvalue, getpropertyvalue, dumpallproperties. Go back over the Properties items called unmeasurable (pr1).
    - [x] (int131) ss4: (ssget ":E:S") on a miss, SELECT Multiple, ssnamex of interactive picks, `_secondFromZ` through a transparent command. Left open (measured, .claude/tmp/ss4, ss4-review): command-s inside a waiting command stalls; (command "_.SCRIPT") with a LISP line; _M then _AU; (command) with an argument that fails feeds the first ones in AutoCAD; PICKADD 0 total; ssnamex methods 6 and 9, polyline segment numbers, world points under a UCS, crossing points of a program's fence; LASTPOINT after a miss.
    - [x] meas1 2026-12-22: accoreconsole measures (.claude/tmp/meas1/MEASURE.md). Same as AutoCAD: SELECT/ERASE/MOVE Multiple with two points on nothing (0 found, no window), a typed point at `_>`, Scale lineweights in Model space, dot size. Not measurable in the console: a click at `_>`, BEDIT/BCLOSE. Differences are the next lines; WBLOCK's styles went to ms2.
    - [x] (int129) me1: entmod of a LAYOUT throws an internal error; VPLAYER PStyle in a named-plot-style drawing; a layer state's 0x20 viewport freeze is restored whatever the mask holds; ORTHOMODE 1 clears the polar bit of AUTOSNAP; plotting honours a viewport's plot-style override. Round 2 coded (entdel refuses what AutoCAD refuses, override lookup 125 -> 4.7 ms), reviewed and committed, goes into int129.
    - [x] (int130) me2, on int129: entmakex of a MATERIAL and other dictionary objects; entmod of a BLOCK entity gives the list (AutoCAD nil) and of a symbol TABLE nil (AutoCAD the list); -LAYER PStyle lists only the dictionary's names, not the table's; entget of a BLOCK_RECORD does not list its extension dictionary (no 102 or 360), so a routine cannot reach ACAD_SORTENTS. Committed (dabfcd97b), waits for int130. Left open: CMLSTYLE keeps the old name after dictrename of the current multiline style; one object under a second key. Left open: a new drawing has no ACAD_MLINESTYLE or ACAD_MATERIAL dictionary nor the Standard multiline style; entmakex of VISUALSTYLE, LAYOUT, TABLESTYLE, MLEADERSTYLE and the rest stays nil; vla-GetExtensionDictionary is missing; BLOCK_RECORD lists no 360 to the block begin and no BLKREFS.
    - [x] (int131) wb1: WBLOCK writes the dimension styles AutoCAD writes (measured: those in the DIMSTYLE table's own list, the current one, those the written objects use; an unused child is not written, a used one may come without its parent), the source's MEASUREMENT, and of an R12 source the current style.
    - [ ] (open, from wb1) the DIMSTYLE table's list as AutoCAD keeps it (6 entries, newest first, a parent for its child, the template's own ISO-25 and Annotative listed: changes 10 golden DWG hashes), so that WBLOCK need not keep ISO-25/Annotative always; `-PURGE Dimstyles *` counts references twice (needs an internal option of GeometryHelper's Purge); an R12 DXF opens as Metric (AutoCAD: MEASUREMENT 0); in an R12 drawing DIMLINEAR after `-DIMSTYLE Restore` says the drawing has no dimension style (check on main).
    - [x] (int131) dm1, with GeometryHelper ghdm1 (left open: -DIMSTYLE ? and the Manager hide every name with $, AutoCAD lists them): a new dimension uses the current style's child (ABC$0 for a linear one: recorded in group 3, its text height drawn; measure $2..$7), -DIMSTYLE Save takes ABC$0, -RENAME Dimstyle leaves the children alone (GeometryHelper DxfDimStyleTableRecord.cs:937, reverses F-16; decided as AutoCAD).
    - [x] (int129) ss3, on ss2: words at plain (ssget) and "Select objects:": AL is ALL, B/BO is BOX; (ssget) refuses SU/O and lists no SUbobject/Object; S asks "SIngle or SUbobject?" at a command and is taken at (ssget); U with nothing selected writes "All selections have been undone."; ERASE and MOVE leave a locked object out of the set at once ("1 found, 1 total" on the next pick; SELECT keeps it); PICKADD 0 says "0 found, 0 total" for an empty window and counts duplicates of ALL after a pick; GROUP with objects already picked, then N and a name, makes the group at once (ours asks "Select objects" again). Round 2 (S, SUbobject and Object only at ERASE, MOVE, COPY, ROTATE, SCALE and SELECT) reviewed and committed, goes into int129. Left open (measured, .claude/tmp/ss3 and ss3-review): Previous keeps locked objects that were selected before the command (AutoCAD drops them); XCLIP keeps a locked object in the total; a duplicate pick is an undo step, and U at "Remove objects:" returns to "Select objects:"; under PICKADD 0 a click on nothing at (ssget ":E") keeps the set and a Multiple miss says "1 selected, 0 found, 0 total"; SCALETEXT, JUSTIFYTEXT and DIMDISASSOCIATE drop objects of the wrong type at the pick.
    - [x] (int130) lt1, on int128: AutoCAD puts a dot of the Dot linetype at each end of a line (ours starts 2.8 in, none at the ends); acadiso.lin is not found by -LINETYPE Load; -PLOT refuses a .ctb given by full path. Committed (20edec222), waits for int130. Left open (measured, .claude/tmp/lt1): arcs and bulges (AutoCAD's plot leaves out the last dot; on arcs shorter than the pattern it dots every vertex); a closed rectangle of exactly 12.5 patterns (12 there, 13 here); a plot style table beside the drawing is not found; the Load dialog and Python linetypes.load do not know acadiso.lin.
    - [x] (ss4) `_secondFromZ` is not kept through a transparent command that itself takes a distance by two points (the outer first point's Z may be overwritten); probe first.
    - [ ] (measure) ss1 leftovers, plain (ssget) and the commands' "Select objects:": AutoCAD's (ssget) refuses SU and O and takes any unambiguous start (AL, B, BO, WPO, ...), ours lists SUbobject/Object and wants the whole capital run; measure a command (ERASE) before changing the shared matcher. A click at "ALL or AUto?" is unmeasured. At FROM's "Base point:" inside (ssget ":S"), AutoCAD asks "ALL or AUto?" for A where ours refuses it; a space in an answer typed at a clarify question ("ALL 5,0") is refused whole where AutoCAD ends the answer at the space (initget questions too).
    - [ ] (parked, fl1 review) text a callback writes is lost for events that a file handed over by vl-load-all raises itself (its setvar with a sysvar reactor): the file's own output is dropped too. The cause of the PerChangeListener slowdown in full checks is still unknown (the test is a ratio now).
    - [x] (flaky, cause fixed by fl1, nothing more to change) SessionEventsTests.TheSaveEvents_ReachTheReactorsOfAutoLispAfterTheHandlersOfCSharp missed "from-lisp" once in F3REL410 (class green alone 3/3, green in F3INT127A).
    - [ ] (open) ms1 leftovers: the Annotative text style and Annotative/Standard dimension styles of acadiso.dwt (m4a) in new drawings; (ssget ":E:S") with ALL typed; the Modify dialog effect on MLEADERSCALE unmeasurable in the console.
    - [ ] (measure) lo1 side effects: SELECT Multiple and the open LISP line (_>) no longer make a window from two clicks on nothing (a drag still does); AutoCAD 2021 unmeasured. -RENAME Dimstyle: AutoCAD leaves entmade ABC$n children (fp6 p5), the library renames them with the parent (F-16); probe a dimension drawn in ABC$0 after the rename. (ssget ":E") alone on a miss unmeasured.
    - [x] (int130) fp7d: REFEDIT by double click takes the point (a nested block in an xref); a multileader's words are edited in place.
    - [x] (int131) ad1: the Edit Attribute Definition dialog (board EditAttributeDefinition).
    - [x] (int131) at1: an attribute definition of a space is drawn by its tag, as AutoCAD (it showed its default, and nothing with none). Its Fit and Align are refitted by the new tag (AutoCAD 2.2989 and 22.9885).
    - [ ] (parked, fp7b nits) -HATCHEDIT AN Y cannot make a drawing-only custom-pattern hatch annotative (pattern-not-found fault skips MakeAnnotative; same carry fix); an annotative AutoCAD hatch saved at a non-default scale may be unscaled by the default context; the HATCH preview of carried lines with several areas and a corner HPORIGINMODE is phased from the area under the cursor; a picked hatch that is its own source is re-made annotative at CANNOSCALE.
    - [ ] (measure) pv4 grip locks in AutoCAD 2021 (our choice so far): a third lock at DYNDIVIS 2, re-typing a locked field, Length vs Length change / Angle vs Angle change / an arc's Length change vs Radius, a refused Enter's text and caret, the lock icon while a typed value is pending; text that is no number in a grip field still goes to the command line as a keyword; Tab reach at DYNDIVIS 1 and the length-change refusal wording.
    - [x] (design) the grip-dimension field list (pv3, beside the rubber band) is in the app UI Design artifact J3yNSVKeLNqd6aJnnVQMZ3, page Dynamic input (2026-12-21).
    - [x] (int131, pd1) PLOTSTYLE Current Plot Style dialog and the ribbon box's 'Select Plot Style...' item.
    - [x] pdq1: Sp12/Pdo1 slow on the machine only (int107..int112 A/B identical, same binary 1.4x slower an hour later); guards to 0.6 s and 2.5 s (int114).
    - [x] sp2+tsb1 Block Editor: TABLESTYLE/MLEADERSTYLE Modify redraw the block's INSERTs while the editor is open (bes1, int119).
    - [ ] (open) ac2: LISP routines of several commands where AutoCAD joins some empty steps (no rule fits 8 measured orders; lisp.md); REDO after a typed LISP form; Ctrl+Z at a first prompt to confirm in the app.
    - [x] PLIMMAX: a header-less DXF reads (12, 9) as the DWG writes and AutoCAD does (GeometryHelper ghpl1, int116).
    - [ ] (open) upd2 nit: a Check for Updates window that grows while the app is minimised is not re-centred on restore.
    - [ ] (open) cmd20: ORTHO+POLAR both on without tracking keeps ortho first (AutoCAD unmeasured); Extension/Parallel crossings with tracking lines dropped under ortho (unmeasured).
    - [x] GUI acad probes: F-10 measured (AutoCAD refuses the put, no swap; int104); CMD-20 measured (crossing with the ortho axis; fix3/cmd20 goes to int105).
    - [x] GeometryHelper 3107 fit spline: planar bit done; the periodic read is parked (see ghsp3 below).
    - [ ] (open) pfz2: the 0.001 absolute rise floor for a climbing line and the slight-tilt threshold for a planar spline are unmeasured in AutoCAD; the box of a fit-point-only spline in the block cull (pre-existing).
    - [ ] (flaky) PerChangeListenerSpeedTests (Wpf) fails under load in full checks (int94, int96, int126), alone always green; Fp9HardeningTests.ManyGradientsHighlightedByThreads (unit) once under load (int126, 21 s against 4 s alone).
    - [ ] (flaky, pre-existing) Audit48ModifyOffsetSpeedTests OFFSET widths ratio 1.69-1.80x vs limit 1.5x alone on main too (plain path got faster, 26 ms).
    - [x] pxr4 (fix3/pxr4): -XREF Bind, -BLOCK and every WblockCloneObjects copy keep an associative dimension tied to the copies of its objects (AutoCAD 2021 measured, BINDTYPE 0 and 1), GeometryHelper b3f71486.
    - [x] audit 5 perf-e (13) and perf-f (10) verified (third pass table in PERF-FEEDBACK.md).
    - [x] speed feedback .reports/gemini/PERF-FEEDBACK.md: every package is done (checked 2026-12-21: D ppr1, F pfz3, H pbp1, I prf1, J pfd1, K pdo1/gher1, M pgo1/pou1, O int90, P pds1, Q pmq1, S pst1, T+V pfe1, U pxr1, W pan1, X int79, pfs2, und2, pse1, P-E2 pse2, P-E4 phd1, P-E5 int85, P-E6 rem10, P-F1 pfs2, P-F2 pfl1, P-F3 pfm1, P-F4 pfw1; U, P-E6, P-F1 measured again on main by pvx1).
    - [x] speed audits perf-a..perf-f: verified and done (see the line above).
  - [ ] feedback-2026-12-13 leftovers: the 12 Highs and the Mediums of FEEDBACK.md sections 3-4 are done; the other
        downgraded rows of verify/claude-gh.md and verify/claude-opencad2d.md (about 46 Medium, 42 Low) and DWG-04,
        GH-04 are not yet taken up: sort them with the aud2 findings.
  - [ ] Audits asked by the maintainer 2026-12-19 (after the open fixes above; each a read-only audit, then fix packages
        with a red test first):
    - [ ] Audit preview: done 2026-12-20, 15 findings (3 High, 8 Medium, 4 Low) + 2 speed suspicions in .claude/scratch/audit-preview/FINDINGS.md; pv1 (PV-01, 02, 04, 09, 10) in progress; next PV-03 (measure), 05-08, 11-15, P1-P2, PV-15. PV-06 dropped: the maintainer asked on 2026-11-10 for the fields without the dimension line and arc (f7de2ae12).
    - [ ] Audit UI: done 2026-12-20, 18 findings (2 High, 10 Medium, 6 Low) + 2 plausible in .claude/scratch/audit-ui/FINDINGS.md; the Check for Updates window fix is upd2 (int105); ui1 (UI-01..05 screen placement) in progress; next UI-08/09/11/14 (pgp, CUIX layer, Ctrl keys, plot style), (done, pl1, int131) UI-06 palettes keep their place and can be resized, UI-15 the Blocks palette modeless; (done, rl1, int131) UI-13 the Layout tab, UI-18 the Interface panel; design first UI-07/09/17 and floating Properties / docked palettes of UI-06.
    - [ ] Audit speed: done 2026-12-20 (code read, not timed), 14 findings (6 High, 7 Medium, 1 Low) in .claude/scratch/audit-speed/FINDINGS.md; sp1 (SP-01..03 LISP index/table/record) in progress; next SP-04/05/06 (plain TableChanged -> narrow records), SP-07/08 (BLOCK/DIMSTYLE preview copies the drawing), SP-09 (select Remove O(k*n)), SP-10, SP-12 PURGE CountUses, SP-13, SP-11 (measure), SP-14.
    - [ ] Audit compare AutoCAD: done 2026-12-20 (accoreconsole measured), 24 differences (2 High, 7 Medium, 15 Low) in .claude/scratch/audit-acad/FINDINGS.md; ac1 (AC-01 FILLETRAD 0 + GH default, AC-03/04/05/07/08/09) in progress; next AC-02 (U steps for commands that changed nothing, undo without DBMOD), AC-06 (-HATCH ?), AC-10..24 Lows; not measurable in the console: TEXT/MTEXT editor, TABLE, BEDIT, MATCHPROP, PURGE dialog, WBLOCK, PAN.

## Parked (taken up only on the maintainer's word or when the open list is empty)

- From 2026-12-14: viewport GAS text z-order (texts drawn after the viewport's shapes); dot-first and odd linetype
  patterns not as AutoCAD; canvas draw of dashed items +21% since par2 (group by path effect safely); COPYCLIP/PASTECLIP
  events raised by analogy (not measured in the GUI); CMD-20 ORTHO+OTRACK (needs a GUI check); design boards to sync
  (RibbonSettings "Global settings" vs the app's "Options", colour box 160 vs 150); OLE Text Size and Convert (need the
  OLE server).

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

- Review 2 and UI leftovers of 2026-12-01 (Low unless said):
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
- **2026-11-30 to 2026-12-14** (the long list is in `git show 77911ee4:PROGRESS.md`): System Variables window, Text
  Window, tiled model viewports, Review 2 (V1-V15) and the user-interface review (U1-U10, F1-F8); MCP user feedback
  (M1-M5) and Plans H, N, P, B, L, E (help, MCP on large drawings, editing UX, command preview, save formats); the
  Gemini review streams and Plan FIX-1; canvas speed (R1 bands, R2 walk; GPU spike dropped); the 2026-12-13 campaign
  (TEXT justification, paste from AutoCAD, Options as AutoCAD 2021, dynamic blocks, updates, the Gemini audit of 300
  findings with all 12 real Highs and the chosen Mediums fixed); the 2026-12-14 batch (events, dashes as AutoCAD 2021,
  offline help, OLE write-back). Releases 2.3.0 (2026-12-02), 2.4.0 (2026-12-03), 2.4.1 (2026-12-04), 3.0.0 to 3.2.0
  (2026-12-12/13), 3.3.0 and 3.3.1 (2026-12-14), 4.0.0 (2026-12-15) with GeometryHelper 13.17.0 to 14.0.0.
