# Changelog

Older versions, from 2.2.0 back, are in [CHANGELOG-ARCHIVE.md](CHANGELOG-ARCHIVE.md).

## Unreleased

- **FIXED.** Changing `UCSICON` in model space on a minimal DXF that had no `*Active` `VPORT` record (or no `TABLES` section at all) now creates the `VPORT` table (and `TABLES` section when absent) with a default `*Active` record on save and writes group `74`, so saving as DXF or DWG and reopening keeps the new `UCSICON` value instead of reopening at `3`; saving such a tables-less DXF as DWG now also synthesises the required symbol tables (including referenced layers and text styles) and `*Active` `VPORT` (and `DwgReader` accepts a DWG missing its `VPORT` control object) instead of producing a DWG refused on reopen.

- **FIXED.** `PUBLISH`, `-PUBLISH`, Sheet Set Publish, `PLOT`/`-PLOT` and `-EXPORT`/`EXPORTPDF` now share one `Display` view lookup so that publishing a `Display` layout (or `Display` Model) of the open drawing plots its live view first (the canvas's view for the active space or the window's kept view for another space panned/zoomed after the last save), falling back to paper-space viewport 1's saved view (via `CadViewports.FromView`) for a never-shown layout or a closed drawing read from disk, matching AutoCAD 2021.

- **FIXED.** `-EXPORT` `Pdf` `Window` on Model now remembers the last valid export window in the session (without altering Model's saved `PlotWindowArea`) and also honours an existing valid saved `PlotWindowArea`: once a valid window exists, a subsequent invalid window (zero-width such as `20,20`–`20,60`, zero-height `20,20`–`60,20`, or coinciding corners `20,20`–`20,20`) prints `Invalid window specification.` right after `Specify opposite corner:`, continues through `Detailed plot configuration?` and `Enter file name`, and plots the earlier valid window, matching AutoCAD 2021.

- **FIXED.** `EXTEND` (and Shift-select in `TRIM`) now writes AutoCAD 2021's `Cannot EXTEND this object.` in capitals for non-curve objects (`TEXT`, `MTEXT`, block reference `INSERT`, `HATCH`, `POINT`, `SOLID`, `LEADER`, `WIPEOUT`, `ATTDEF`, radial/diameter `DIMENSION`, and similar) and any fallback curve refusal instead of `This <kind> cannot be extended.` or lowercase `Cannot extend this object.`, keeping `Object is on a locked layer.` on locked layers and `Cannot extend a closed polyline.` for closed old-style 2D and 3D polylines.

- **FIXED.** Opening a drawing that carries the legacy `ACAD_PDFUNDERLAYS` dictionary (alone or alongside AutoCAD 2021's `ACAD_PDFDEFINITIONS`) now moves its `PDFDEFINITION` entries into `ACAD_PDFDEFINITIONS` on read (suffixing clashing keys as `DxfPdfDefinition.SuggestName` does, preserving extended data, updating every `PDFUNDERLAY` reference, and dropping `ACAD_PDFUNDERLAYS`), so the External References palette lists both legacy and AutoCAD-attached PDFs, the migrated older PDF can be unloaded and reloaded, and saving to DXF or DWG writes only `ACAD_PDFDEFINITIONS` (verified to reopen in AutoCAD 2021 with both PDFs and 0 audit errors).

- **FIXED.** Unloading a PDF underlay (`-PDFUNDERLAY` `Unload` or the External References palette's **Unload**) now writes AutoCAD 2021's `ACAD` / `NOLOAD` extended data on its `PDFDEFINITION` via `DxfPdfDefinition.IsLoaded` (and `Reload` clears it), and PDF definitions are now read and written in AutoCAD 2021's `ACAD_PDFDEFINITIONS` dictionary (while still reading legacy `ACAD_PDFUNDERLAYS` from older drawings), so AutoCAD-authored unloaded PDF underlays open as Unloaded, can be listed/reloaded/undone, and stay unloaded after saving and reopening in both DXF and DWG with single-step `U`/`REDO` support; raster image unloading (`-IMAGE` `Unload`/`Reload`) now likewise uses `DxfRasterImageDef.IsLoaded` directly instead of duplicating GeometryHelper's IMAGEDEF group order, and both unloaded raster images and unloaded PDF underlays inside an attached xref now stay hidden in the host drawing (matching AutoCAD 2021, measured headless via `accoreconsole.exe` plotting to PDF).

- **FIXED.** `ROTATE` Reference and `SCALE` Reference now remember both the last reference angle/length and the last new angle/length per drawing across commands (matching AutoCAD 2021): defaults are formatted in the current `AUNITS`/`AUPREC`/`ANGBASE`/`ANGDIR` or `LUNITS`/`LUPREC` (such as `<50.00g>` / `<66.67g>` in grads and `<0'-2">` / `<0'-4">` in architectural units), reused on Enter, updated by typed values, two-point / `Points` picks and single-point picks (with the reference value already kept if cancelled before the new value), left unchanged by non-Reference `ROTATE`/`SCALE` runs, and in `SCALE` Reference, grip-edit Scale Reference, and AutoLISP `(initget 6)` `getdist` non-positive reference or new lengths (`0`, `-5`, or picking the base point) and coinciding two-point picks now write `Value must be positive and nonzero.` immediately at the prompt without overwriting the remembered default, re-asking ` Specify second point:` (now printed with AutoCAD 2021's leading space across two-point `getdist`/`getangle` prompts — `SCALE`/`ROTATE` Reference and `Points`, `FILLETRAD`, `POLARDIST`, `SNAPANG`, `OFFSET` distance, `CIRCLE` TTR radius, and AutoLISP `getdist`/`getangle`/`getorient`, while plain two-point prompts such as `RECTANG` `Rotation` `Pick points` keep `Specify second point:` with no leading space — and clearing the first point on refusal so a following point starts a new pair — e.g. `R 1,0 1,0 4,0 4,4 12` takes reference length 4 and `(initget 6)` `(getdist "TestDist: ")` with `1,0`, `1,0`, `4,0`, `4,4` returns `4.0` — while a positive number or Enter answers the prompt directly); `Points`'s `Specify first point:` also accepts a typed positive length in `SCALE` (or typed angle in `ROTATE`), and `ROTATE` Reference continues to accept coinciding points as 0° without error.

- **FIXED.** Changing `UCSICON` (via `UCSICON`, `SETVAR`, AutoLISP `setvar`, Properties, or `UCSMAN`) on a layout that has no paper-space viewport 1 yet now creates viewport 1 inside the same undo step and updates the display, so `U` removes the new viewport 1 and `REDO` brings it back; checking whether a drawing is modified is also faster on multi-layout drawings (200 checks on a 50-layout, 2 000-entity-per-layout drawing take 96 ms instead of 2 171 ms while the drawing's handle index is built, and about 750 ms instead of about 1 200 ms while it is not; 0.01 ms instead of 1 479 ms when no layout has a viewport 1 yet).

- **FIXED.** `DIMRADIUS`, `DIMDIAMETER` and `DIMANGULAR` now match AutoCAD 2021's one-line location prompts and options: `DIMRADIUS` and `DIMDIAMETER` ask `Specify dimension line location or [Mtext/Text/Angle]:` (adding `Mtext` and `Angle` text rotation alongside `Text`) and `DIMANGULAR` asks `Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:` (adding `Mtext`, `Angle` text rotation, and `Quadrant` — `Specify quadrant:`, silently re-asking on invalid text or Enter — which locks the measured sector across two-line, arc, circle and vertex angular dimensions, offers that sector's angle at `Enter dimension text <...>:`, and places the dimension text at the chosen location); both refuse unrecognised text with `Invalid point input.`.

- **FIXED.** `EXPLODE`, `BURST` and `-INSERT` with Explode now treat block references whose Z scale differs from X/Y (`|sx| == |sy| != |sz|`, such as `(2, 2, 1, R30)`, `(-2, 2, 1, R30)`, `(1, 1, 2, R30)` or nested `(1, 2, 1)` inside `(2, 1, 1)` -> `(2, 2, 1)`) as 3D non-uniform (delegating group 51 clearing/transformation to GeometryHelper's `DxfOcsTransform.ScaleUniform3D` instead of resetting group 51 by 2D XY scale equality), so exploded dimensions write AutoCAD 2021's transformed horizontal direction (`330°`/`150°`/`330°` from `51 = 0°`, `310°`/`170°`/`310°`/`340°` from `51 = 340°`) and draw explicit text rotation at `53 - 51` while 3D-uniform inserts (`(2, 2, 2, R30)`, `(-2, 2, 2, R30)`, nested mirrored uniform inserts) still clear group 51 to `0°`; and `MIRROR` now preserves horizontal direction (group 51) on `DIMORDINATE` dimensions across vertical, horizontal and diagonal mirror lines under both `MIRRTEXT 0` and `1` (matching AutoCAD 2021, keeping `51 = 0°` / `340°`, `53 = 25°`, MTEXT at `25°` / `45°`, and the projected ordinate measurement).

- **FIXED.** `EXTEND` (and Shift-select in `TRIM`, including preview and `Edge=Extend`) now extends an open `SPLINE` past its picked end to the nearest boundary as AutoCAD 2021 does (keeping its handle and every existing control point bit-for-bit, elevating a curved quadratic to cubic, and appending or prepending a C2 curvature-decay cubic span and/or straight tangent span via `GeometryHelper`'s updated `DxfSpline.Extend` and `TryExtensionPath`; fit-point splines clear fit points, tangents and group 44 and write group 70 `1288`, e.g. `(0,0)-(10,10)-(20,0)` extended to `x = 25` goes from 5 to 8 control points ending at `(25, -7.5)`, and degree-3 CV `(0,0)-(5,10)-(15,10)-(20,0)` over `[0, 1]` extended to `x = 22` goes from 4 to 7 control points ending at `(22, -5.5044)` with end knot `1.15841`), writing `Object does not intersect an edge.` when the path misses every boundary or on a multi-span degree-1 spline (3+ control points) at its end and keeping `Cannot EXTEND this object.` for closed splines.

- **FIXED.** `EXTEND` (and Shift-select in `TRIM`) now extends a `RAY` back from its start end (`BasePoint`) to the nearest boundary behind it (keeping its handle and direction, working regardless of where along the ray it is picked and with `Edge=Extend`, or writing `Object does not intersect an edge.` when no boundary lies behind its start), and matches AutoCAD 2021's refusal wording per curve kind: `Cannot EXTEND this object.` in capitals for `CIRCLE`, `XLINE`, closed `LWPOLYLINE`, closed `ELLIPSE` and closed `SPLINE`, and `Cannot extend a closed polyline.` for closed old-style 2D `POLYLINE` and closed `3DPOLY`.

- **FIXED.** Dimension commands (`DIMLINEAR`, `DIMALIGNED`, `DIMRADIUS`, `DIMDIAMETER`, `DIMANGULAR`, `DIMARC`, `DIMORDINATE`, `DIMJOGGED`, and `DIM`) now show the formatted measurement as the default of `Enter dimension text <...>:` instead of `<<>>`, matching AutoCAD 2021 (for example `<100.0000>` for a 100-unit `DIMLINEAR` at `DIMLUNIT 2`/`DIMDEC 4`, `<60.0000>` after `Vertical` and `<116.6025>` after `Rotated 30` on `(0,0)`–`(100,60)`, `<50.0000>`/`<100.0000>` for radius/diameter without `R`/`%%c`, `<45>`/`<45d30'>`/`<50.00g>`/`<0.785r>` for `DIMANGULAR` without `°`): lengths reuse `DxfDimFormat.ScaleLength` and `DxfDimFormat.Length` with `DIMLFAC` (negative values applying only in paper space), `DIMLUNIT` (`6` as decimal), `DIMDEC` and `DIMZIN` (ignoring `LUNITS`/`LUPREC`, `DIMPOST`, `DIMDSEP`, `DIMRND`, `DIMALT` and MTEXT fraction stacking); angles reuse `DxfDimFormat.Angle` with `DIMAUNIT`, `DIMADEC` (`DIMDEC` when `-1`) and `DIMZIN` (ignoring `AUNITS`/`AUPREC` and `DIMAZIN`, with `d` in DMS and no `°`); pressing Enter at the prompt restores the associative measurement; `DIMEDIT` `New` keeps `<<>>` before selection and `QDIM` has no Text option.

- **FIXED.** `PUBLISH`, `-PUBLISH`, Sheet Set Publish and `CadOutputJobs.PublishPdf` now plot a layout whose page setup area is `Display` by its paper-space viewport 1 saved view (reusing `SavedLayoutView`, whose centre now reuses `CadViewports.FromView` and respects viewport twist, and matching AutoCAD 2021's `-PUBLISH` and `-EXPORT` `All layouts`) rather than its paper-space extents (so a `Display` layout with a valid viewport 1 is no longer skipped when paper space has no entities, and entities outside viewport 1 are clipped out); windowless `-PLOT` and `-EXPORT` of a `Display` layout likewise use viewport 1's saved view.

- **FIXED.** `-EXPORT` `Pdf` `All layouts` now offers `<drawing>-<CurrentLayout>.pdf` (for example `site-Layout1.pdf` on `Layout1` and `site-Sheet 2.pdf` on `Sheet 2`) instead of `<drawing>.pdf`, matching AutoCAD 2021.

- **FIXED.** `-EXPORT` `Pdf` (and `EXPORTPDF`) on Model with a non-coinciding zero-width or zero-height `Window` (such as `20,20` to `20,60`, or `20,20` to `60,20`) now asks detailed configuration and the file name, then prints `Invalid Window Area` and writes no file, matching AutoCAD 2021's first such window; a window narrower or lower than the session's `Tolerance` (0.001 by default, on layouts too) is refused the same way, where AutoCAD 2021 still plots a window 0.0005 wide and refuses one 1e-7 wide; while coinciding corners still exit immediately after the second corner and an empty Model `Extents`/`Display` area continues to be refused with `Nothing to export: the plot area is empty.` (where AutoCAD 2021 writes a blank page).

- **FIXED.** `EXPORTPDF`'s **Current layout** with **Page setup** set to **Current** (no override) now follows the layout's own saved page setup plot area (`Display`, `Extents`, valid `Window`, or refusing an empty `Window` with `Invalid Window Area`) instead of forcing `Layout`, matching the measured `-EXPORT` `Current layout` (`Detailed = No`) and `EXPORTPDF`'s **All layouts** (while **Page setup** **Override** still forces `Layout`; AutoCAD's `EXPORTPDF` dialog cannot be run in `accoreconsole`, so it was not measured directly).

- **FIXED.** Autosave now skips any drawing whose Block Editor is open (logging the skip and leaving any earlier `.autosave` copy untouched, including on a crash during `BEDIT`) instead of writing uncommitted Block Editor edits to its `.autosave` copy, while other open modified drawings continue to autosave normally; whenever a due drawing is skipped (for `BEDIT`, `REFEDIT`, a running command, an open undo group, or sheet set publish), the autosave clock is no longer restarted so the next 1-minute check writes the copy as soon as that state ends instead of waiting another `SAVETIME` interval.

- **FIXED.** Page setups saved as `Window` with an empty or zero-area window now match AutoCAD 2021 across plotting and the Page Setup Manager: `-PLOT` refuses to plot an empty or zero-area window (including `(0, 0)` to `(0, 0)` or `(0, 0)` to `(0, 100)` from a layout or named page setup in Model or a layout) with `Invalid Window` instead of falling back to extents or writing an empty plot; `-PAGESETUP` and detailed `-PLOT` keep `<Window>` and cancel without saving or plotting when `(0, 0)` and `(0, 0)` are given; `CadPlotPage.Compute` marks any empty or zero-area window empty whether fitted or at 1:1; and in the Page Setup Manager's dialog, where `Window <` cannot pick on the canvas, an unpickable empty or zero-area window now falls back to `Layout` on a layout (AutoCAD's layout default) while keeping `Extents` in Model.

- **FIXED.** The Plot dialog's **Paper size** list no longer shows a duplicate `"ISO A3 (420.00 x 297.00 MM)"` entry beside the standard one when a layout or page setup carries non-standard margins (such as AutoCAD 2021 `DWG To PDF.pc3`'s 5 and 17 mm margins or a metric layout's 7.5 and 20 mm margins): both the Plot dialog and `EXPORTPDF`'s Page Setup Override now build the list the same way, replacing the matching label in place while preserving the layout's margins.

- **FIXED.** `VPLAYER` on a layout tab now offers AutoCAD 2021's full option prompt `[?/Color/Ltype/LWeight/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]` and implements `Color` (ACI 1–255, standard color names and `Truecolor` RGB), `Ltype` (loaded linetypes, loading from the built-in `acad.lin` set when absent from the drawing, and `?` listing), `LWeight` (standard widths, `Default`, and rounding non-standard positive widths to the nearest valid width), `TRansparency` (0–90), and `reMoveoverrides` (`[Color/Ltype/LWeight/PStyle/TRansparency/All]`), asking `Enter layer name(s) to receive VP property override or <specify layers by object selection>:` and `Specify viewport(s) [All/Select/Current/eXcept current] <Current>:`; overrides reuse `CadViewportLayerEditor` (one undo step per `VPLAYER` run, saved and reopened in DXF and DWG via `ADSK_XREC_LAYER_*_OVR` XRECORDs, with `reMoveoverrides` leaving VP Freeze untouched), while the Model tab keeps `[Newfrz/Vpvisdflt]`.

- **FIXED.** `ARRAYEDIT` count prompts (`Columns`, `Rows`, `Levels`, and polar or path `Items`, direct integers and `Expression` alike) now refuse counts that would push total array items past 100 000 immediately at the prompt with no message (re-asking `Enter expression<n>:` for `Rows`, `Levels` and polar `Items` expressions and the count prompt for `Columns`, path `Items` and direct integers, reusing the count guard of `ARRAYRECT`, `ARRAYPOLAR` and `ARRAYPATH`), matching AutoCAD 2021, instead of accepting the count and failing with `An array of more than 100000 items is too large.` at commit.

- **FIXED.** `ARRAYPATH` and `ARRAYEDIT` path `Measure` now store and read AutoCAD 2021's `FillPath` parameter (`1.0` for `Fill entire path` or an `Expression` with a whole count above the path fit on an already-filled array, such as `7` or `32767` on `Maximum items = 6`, in both `ARRAYPATH` and `ARRAYEDIT`; `0.0` for a typed integer, an `Expression` whose whole count is at or below the fit such as `6` or `6.5`, `Divide`, or editing path `Items`/`Between`/`Total` on the contextual Array ribbon tab — surviving DXF save and reopen), print the actual number of items that fit along the path as `Maximum items = N` (instead of capping it by `rows x levels`), clamp a typed count larger than `N` (up to 32 767) to `N` when `N x rows x levels <= 100 000`, re-ask invalid (`<= 0`, `> 32 767`) or `> 100 000`-total counts (with `Expression` matching AutoCAD 2021 on `0` and `> 32 767` via `The parameter cannot be set to 0.  Enter a non-zero number or expression.` and truncating fractional values `>= 1` such as `2.5` to `2`, while intentionally clamping expressions above the fit on non-filled arrays, applying repeated expressions in `ARRAYEDIT`, and refusing negative/sub-1 expressions), keep the previous count or spacing when `Fill entire path` would exceed 100 000 items, and keep the current item count when switching `Method` to `Divide` (and clamp safely when switching back to `Measure`).

- **FIXED.** `DIMALIGNED` now puts `[Mtext/Text/Angle]` on a second line at its dimension line location prompt (`Specify dimension line location or\n[Mtext/Text/Angle]:`), both after two origins and after `<select object>`, matching AutoCAD 2021 (while `DIMLINEAR` continues to drop the line break after `Horizontal` or `Vertical`).

- **FIXED.** `DIM`'s two-origin linear branch now matches AutoCAD 2021's prompts and options: it asks `Specify second extension line origin or [Undo]:` (with `Undo` stepping back to `DIM`'s first prompt) and `Specify dimension line location or second line for angle [Mtext/Text/text aNgle/Undo]:` (never offering `Horizontal`/`Vertical`/`Rotated` or `Angle`, refusing unrecognised text silently by re-asking with no message, accepting `Mtext`/`Text`, `text aNgle` (`N`), and `Undo` back to the second origin while keeping entered text/angle, exiting `DIM` on Enter, and printing `Non-associative dimension created.` when placed from unsnapped points under `DIMASSOC 2`).

- **FIXED.** `-EXPORT` `Pdf` on a layout (`Current layout` with `Detailed plot configuration?` answered `No`, and `All layouts`, which no longer asks `Detailed plot configuration?` and goes straight to the file) and `EXPORTPDF`'s `All layouts` with no page setup override now keep each layout's saved page setup plot area instead of forcing `Layout`: a layout saved with an empty or zero-width/zero-height `Window` prints `Invalid Window Area` and writes nothing, a layout saved with a valid `Window` exports that window, and a non-current layout set to `Display` under `All layouts` plots its own saved view (the window's view of that layout, or its paper-space viewport 1's centre and height) rather than its extents; on Model, `-EXPORT` `Pdf` `Window` with two coinciding corners now ends immediately after the second corner with no message and no file (while answering `Yes` to detailed configuration on `Current layout` still overrides the area to `Layout`), matching AutoCAD 2021.

- **FIXED.** `ARRAYRECT`, `ARRAYPOLAR`, `ARRAYPATH` and `ARRAYEDIT` now offer `Enter expression<default>:` for row and level spacing expressions (while keeping `Enter expression:` without a default for column spacing in `ARRAYRECT` and `ARRAYEDIT`, and `[Expresson]` at row elevation, matching AutoCAD 2021); `ARRAYRECT` and `ARRAYPOLAR` also offer the current numeric row elevation as `<default>` when `Rows` is re-entered within the same command (e.g. `<5.0000>` after entering `5` instead of resetting to `<0.0000>`; typed expression text such as `<2+3>` is not retained).

- **FIXED.** DIESEL arithmetic and `$(rtos,...)` now share the `LispUnits.Rtos` number formatter with AutoLISP `rtos`, matching AutoCAD 2021 at extreme values: scientific exponents clamp to `E+99` / `E-99` (`$(*,1e99,1e99)` writes `"1.00000000E+99"`, `(rtos (* 1e99 1e99) 2 2)` writes `"1.00E+99"` and `(rtos 1e-100 1 2)` writes `"1.00E-99"`), DIESEL floating-point overflows write `"0.00000000E+99"` (`NaN` writes `"0"`, division by zero keeps `" $(/,??) "`), `9999999999999998` (`1E+16 - 2`) switches to scientific (`"1.00000000E+16"` in DIESEL, `"1.00E+16"` in `(rtos ... 2 2)`) while smaller 16-digit values stay fixed (`"1234567890123456"`), and DIESEL `$(rtos,...)` now uses drawing `LUNITS`/`LUPREC`/`DIMZIN` defaults, maps modes past 5 (`6`, `7`) to architectural (`4`), negates negative modes (`-1` to `-5`) with `DIMZIN` ignored, clamps negative precisions to `0` and accepts precisions past `8`.

- **FIXED.** `ROTATE` Reference (and grip-edit Rotate Reference) now read typed reference and new angles in the drawing's `AUNITS` (degrees/minutes/seconds, grads, radians and surveyor's units, with `ANGBASE`/`ANGDIR` and invalid-input re-asking `Requires valid numeric angle or two points.`), format `ROTATE`'s `ANGBASE=` header and `<...>` / `( ... )` angle defaults in `AUNITS`/`AUPREC` across `ROTATE`, grip-edit Rotate, `TEXT`/`-TEXT`/`ATTDEF` rotation, `XLINE` Angle, `INSERT` and `CHANGE` rotation, `-HATCH` angle, `RECTANG` (`Rotation=`) and `PLINE` arc chord direction, and `SCALE` Reference (and grip-edit Scale Reference) now format `<...>` length defaults in `LUNITS`/`LUPREC` (such as `<0'-1">` in architectural units), matching AutoCAD 2021.

- **FIXED.** `EXTEND` on a curve-fit or spline-fit old-style 2D polyline now extends it as AutoCAD 2021 does (moving the end vertex and updating the end bulge along the end arc/segment for curve-fit polylines, or appending/prepending a control vertex along the end control-frame segment and refitting by the drawing's `SPLINETYPE` and `SPLINESEGS` for spline-fit polylines) instead of refusing with GeometryHelper's internal message; any remaining curve extension refusal now writes `Cannot EXTEND this object.` without exposing library exception wording; and when an extension path misses every bounding edge, `EXTEND` now writes `Path does not intersect with the bounding edge.` for `LINE`, `ARC`, `LWPOLYLINE`, old-style 2D polylines and 3D polylines (keeping `Object does not intersect an edge.` for elliptical arcs, rays and zero-length end segments).

- **FIXED.** `UNGROUP` now accepts the hidden `All` option (`All`, `A`, `_ALL`) at `Select group or [Name]:`, reporting objects on locked layers (`N was/were on a locked layer.` followed by `The object is on a locked layer.` for each locked object), skipping empty, unselectable, locked-layer-only and other-space groups, writing `No groups found.` when no eligible groups remain, and otherwise asking `Explode N groups? [Yes/No] <N>:` (defaulting to `No` and leaving groups intact on `No` or Enter, or exploding them in one undo step and writing `N groups exploded.` on `Yes`), matching AutoCAD 2021.

- **FIXED.** Recent Input (`CadCommandSession.RecentInput`) no longer keeps points refused by `LIMITS` with `LIMCHECK 1` (`**Outside limits`) or answers whose command step writes one of the refusal messages OpenCAD2D's prompts write that it detects (`Value must be ...`, `Requires ...`, `Invalid ...`, `Cannot set ...`, and similar — for example `CIRCLE` radius `0` or the centre point, `OFFSET` distance `0`, a coincident two-point distance in `getdist`, collinear `RECTANG` corners, `POLYGON` sides `2`, or an out-of-range `SETVAR` value), while still recording accepted points in the UCS and drawing units current when they were given.

- **FIXED.** `-TEXT` is now registered as AutoCAD 2021's command-line single-line text command, reusing `TEXT`'s banner, start-point options (`Justify`, `Style`, hidden justification keywords, and `Enter` to continue below the previous text), height and rotation prompts, and ending immediately after one `Enter text:` line (an empty line creates no entity and clears the continue-below state so the next `-TEXT` Enter refuses with `Point or option keyword required.`, while an intervening command such as `LINE` keeps it); `-TEXT` and `-MTEXT` also enforce `LIMCHECK` (`**Outside limits`).

- **FIXED.** `UCSICON` is now kept per space and per layout viewport and saved in the drawing across DXF and DWG as in AutoCAD 2021: model space reads and writes group `74` of the `*Active` VPORT record (bit `1` shown, bit `2` at the UCS origin), each layout reads and writes its paper-space viewport's (id 1) group `90` bits `0x20` (shown) and `0x40` (at origin), each floating layout viewport keeps its own group `90` bits while active in `MSPACE` (inheriting model space's setting when created by `MVIEW`), layout and viewport changes write directly to their `VIEWPORT` entities so `LAYOUT Copy` and `LAYOUT SAveas` carry the live value, and switching tabs or entering/leaving a viewport shows its own setting; `SYSVDLG` and the variable tables now report `UCSICON` as kept in the drawing (`Drawing`) instead of `Not saved`.

- **FIXED.** `-IMAGE` Attach and `IMAGEATTACH` now write the picture's pixel size in millimetres (IMAGEDEF groups 11/21) and resolution unit (group 281: `Inch` (5) for inch-based JPEG, TIFF and PCX headers, `Centimeter` (2) for metric JPEG, TIFF, PNG and BMP/DIB/RLE headers, `None` (0) with `1/width` pixel size when no resolution is recorded), matching AutoCAD 2021 across DXF and DWG save/reopen and keeping the Properties palette's `Scale` at `1.0000` right after attach.

- **FIXED.** `DCDISPLAY` now also accepts AutoCAD 2021's hidden `Showall` and `Hideall` options (and their underscored forms and prefixes) at `Enter an option [Show/Hide]<Show>:`, ending the command and showing or hiding all dynamic dimensional constraints across every space of the drawing (leaving annotational constraints untouched), rather than refusing them with `Invalid option keyword.`.

- **FIXED.** `VPLAYER`'s layer-name prompt for `Vpvisdflt` (and `Freeze`/`Reset`) now asks AutoCAD 2021's `Enter layer name(s) to change viewport visibility or <specify layers by object selection>:` instead of `... or <select objects>:`.

- **FIXED.** Global settings, Shortcuts: removing a user alias or shortcut key that replaced one already in the drawing from the window, a plugin or an extension (such as moving `DS` from `DSETTINGS` to `DIST` and then clearing `DS` or pressing **Reset to AutoCAD defaults**) now restores the alias or key it replaced in every open drawing whose target command is still present and in new ones instead of deleting it from open drawings (a plugin loaded into an open drawing while a user setting already holds its alias is not covered).

- **FIXED.** `EXPLODE`, `BURST`, and `-INSERT` with `Explode` of a mirrored block reference (such as X scale `-1` or Y scale `-1`, rotated or not) holding plan dimensions now restore each flipped dimension's normal from `(0, 0, -1)` back to `(0, 0, 1)`, reflect any oblique slant, clear group 12, and redraw a fresh `*D` picture block so the exploded dimension sits where the inserted one was drawn; stored rotation / horizontal direction angles are kept in `[0, 360°)` for every exploded plan dimension (mirrored or not) and for new rotated-UCS ordinates, explicit text rotation (`DIMTEDIT` angle, group 53) is kept unchanged across `EXPLODE`, `MIRROR`, `ROTATE`, `SCALE`, arrays and rotated-UCS blocks (for example, `25°` stays `25°`), non-uniformly scaled inserts write the transformed horizontal direction (group 51, for example `150°` for `(-1, 2, R30)`, `180°` for `(-2, 1)` and `330°` for `(2, 1, R30)`) while uniform `EXPLODE` / `BURST` / `-INSERT` with `Explode` resets group 51 to `0°` and `MIRROR`, `ROTATE` and `SCALE` leave group 51 unchanged on non-ordinate dimensions, redrawn dimension pictures draw an explicit text rotation at `53 - 51` wrapped into `[0, 360°)` (for example `55°` for `(2, 1, R30)`, `235°` for `(-1, 2, R30)`, `45°` for `51 = 340°` with `53 = 25°`, and `205°` for a mirrored ordinate at `51 = 180°`), commands that set a dimension text angle (`DIMTEDIT` `Angle`, `DIMEDIT` `Rotate`, `DIMORDINATE` `Angle`, and other creation `Angle` options) treat a typed UCS `0` as the style default (a creation `Angle` of `0` leaves group 53 at `0` and draws the default text direction — for example, a vertical `DIMLINEAR` with `A 0` draws its text at `90°`, not `0°`, matching AutoCAD 2021) and otherwise store `53 = (world angle + 51) mod 360°` so a dimension carrying a non-zero group 51 draws at the world angle typed in the current UCS (for example, an ordinate in `UCS Z 20°` with text angle `25°` stores `51 = 340°`, `53 = 25°` and draws at `45°`, and with text angle `340°` stores `53 = 340°` and draws at `0°` world instead of resetting to the default; a dimension with no horizontal direction (`51 = 0`) cannot hold a text angle that comes to world `0°`, since `53 = 0` is the default, so its text returns to the default), `ROTATE` (including `Copy`), non-associative `ARRAYPOLAR` / `ARRAYPATH`, and associative path-array source rebuilds / `ARRAYEDIT` `Base point` turns redraw turned plan dimensions carrying an explicit text rotation while `-BLOCK` and `WBLOCK` in a rotated UCS record the UCS turn in group 51 so each `*D` picture agrees with group 53, and `-INSERT` with a negative X scale factor now defaults the Z scale factor to `|X|` (for example `(41 -1, 42 1, 43 1)` instead of `43 -1`), matching AutoCAD 2021.

- **FIXED.** Creating an associative array (`ARRAYRECT`, `ARRAYPOLAR`, `ARRAYPATH`) or replacing its source objects with `ARRAYEDIT` `REPlace` now redraws every copied plan dimension (not only turned ones carrying group 53) so its `*D` picture sits in place in the source block rather than leaving the MTEXT at the original world location (for example, a polar associative array of a plain `DIMLINEAR` `(0,0)-(100,0)-(50,20)` about `(-100,0)` places the source `*D` MTEXT at `(0, 10.938)` instead of `(50, 21.875)`, and `ARRAYEDIT` `REPlace` with `(200,200)-(300,200)` places it at `(50, 20)` instead of `(250, 220)`).

- **FIXED.** `MIRROR` of a slanted (oblique) dimension under `MIRRTEXT 0` now reflects its extension lines and text position (and normalizes its stored rotation / horizontal direction to `[0, 360°)`), matching AutoCAD 2021 (for example, a horizontal `DIMLINEAR` `(0,0)-(100,0)` slanted by `DIMEDIT O 15` mirrored about `x = 200` now places its text at `(275.359, 20)` with extension lines at `165°` instead of `(424.641, 20)` at `15°`).

- **FIXED.** `DCLINEAR` now chooses horizontal or vertical using `DIMLINEAR`'s span rule (`CadCommands.LinearAngle`), matching AutoCAD 2021: for `(0, 0)` to `(100, 50)`, placing the dimension line in a corner such as `(200, 60)` or on a Y-span edge `(150, 50)` now makes a horizontal constraint of `100`, while placing it beside the span at `(150, 25)` or on an X-span edge such as `(100, 25)` or `(0, 25)` makes a vertical constraint of `50`, and plumb or level pairs within `1e-6` stay along the non-zero axis.

- **FIXED.** After `Horizontal` or `Vertical` is chosen in `DIMLINEAR`, the location prompt now drops `Horizontal/Vertical/Rotated` and asks `Specify dimension line location or [Mtext/Text/Angle]:` on one line (refusing `H`, `V`, `R` and other non-options with `Invalid point input.`), matching AutoCAD 2021; `Rotated` keeps all six options until `Horizontal` or `Vertical` is chosen.

- **FIXED.** `QDIM` now stores upright dimensions at `270` degrees in the UCS (normalised to `[0, 360)` in world space, e.g. `300` degrees in a UCS turned `30` degrees) instead of `90` degrees, matching AutoCAD 2021 with an unchanged dimension picture while stepping upright `Baseline` and `Staggered` rows outward away from the dimensioned points.

- **FIXED.** `DCDISPLAY` now asks AutoCAD 2021's `Enter an option [Show/Hide]<Show>:` after `Select objects:` (defaulting to `Show` on Enter and refusing `Display`/`D` with `Invalid option keyword.`), while keeping the hidden `Showall` and `Hideall` options at `Select objects:`.

- **FIXED.** `VPLAYER` on the Model tab now offers only AutoCAD 2021's `Enter an option [Newfrz/Vpvisdflt]:` (refusing `?`, `Freeze`, `Thaw` and `Reset` with `Invalid option keyword.`), while layout tabs continue to offer `[?/Freeze/Thaw/Reset/Newfrz/Vpvisdflt]`.

- **NEW.** `CadPropertyEditor.Set` now accepts `"Transparency"` (`ByLayer`, `ByBlock`, or `0` to `90` per cent) for selected entities, applying it in one undo step without changing `CETRANSPARENCY` (and refusing locked layers and out-of-range values).

- **FIXED.** Home › Properties › Transparency (`MainViewModel.CurrentTransparency`) now follows the selection: with objects selected it shows their shared transparency (blank when mixed, and custom values such as `35` listed in `CurrentTransparencyOptions`), and picking a value applies it to the selected objects in one undo step through `CadPropertyEditor.Set(..., "Transparency", ...)` without changing `CETRANSPARENCY` (refusing locked layers on the command line); with nothing selected it continues to read and set `CETRANSPARENCY`.

- **FIXED.** The four annotation style boxes on Home › Annotation and Annotate (Text Style, Dimension Style, Multileader Style and Table Style: `CurrentTextStyle`, `CurrentDimStyle`, `CurrentMLeaderStyle` and `CurrentTableStyle`) now follow the selection: with objects of their kind selected (TEXT/MTEXT/ATTDEF, dimensions/leaders/tolerances, multileaders, or tables) each box shows their shared style (blank when mixed) and picking a style restyles only the selected objects of that kind in one undo step through `CadPropertyEditor.Set` while leaving other selected kinds and the drawing's current style untouched; with no objects of that kind selected each box falls back to reading and setting the drawing's current style.

- **FIXED.** Status bar cursor coordinates (`CursorText`) are now hidden when no drawing is open, matching the other drawing-only status bar items.

- **FIXED.** The Properties panel is now hidden on the start screen while no drawing is open (matching AutoCAD's Start tab), with its View › Palettes toggle off and unlit and `Ctrl+1`, `PROPERTIES` and `PROPERTIESCLOSE` off there; when a drawing opens, the panel returns in the state it was last left in.

- **FIXED.** Dimension colour, linetype and lineweight rows (`Dim line color`, `Ext line color`, `Text color`, `Fill color`, `Dim line linetype`, `Ext line 1 linetype`, `Ext line 2 linetype`, `Dim line lineweight`, `Ext line lineweight`), tolerance colour rows and hatch `Background color` in the Properties palette now show drop-downs with colour swatches (`None` / `Background` included where applicable) and support `Select Color...`.

- **FIXED.** The Quick Properties panel is now clamped inside the work area of the monitor the window is on so it no longer opens partly off-screen or behind the taskbar near monitor edges.

- **FIXED.** External References palette: `Select New Path…` is now disabled when a nested reference (or the current drawing) is selected; `Make Absolute`, `Make Relative` and `Remove Path` now act on every selected own reference in one undo step; and `Reload All References` now groups `-XREF`, `-IMAGE` and `-PDFUNDERLAY` reloads into a single undo step so one `U` restores all previously unloaded references.

- **FIXED.** Updated stale DXF-only wording in the shell to reflect DWG and DXF support: the Drawings panel header button tooltip now reads `Open a drawing (Ctrl+O)`, the start screen button reads `Open…  ·  Ctrl+O`, the no-drawing command line message reads `No drawing is open: Ctrl+O opens a drawing.`, and `MainViewModel.NewDrawingWelcomeText` reads `Welcome. Ctrl+O opens a drawing, Ctrl+N starts a new drawing.`.

- **FIXED.** Annotate › Dimensions › Text Angle now runs `DIMTEDIT \ A` (asking for the dimension first and then the text angle, with tooltip `Text Angle (DIMTEDIT, Angle)`), matching AutoCAD 2021, instead of `DIMEDIT R`.

- **FIXED.** View › Model Viewports (`Viewport Configuration`, its split arrow, `Named`, `Join`, `Restore`) and View › Views (`Model` and `Layout`, together with `ViewRibbonViewModel.ModelSpaceCommand` and `LayoutCommand`) are now disabled inside the Block Editor (and with no drawing open), and View › Drafting toggles (`Grid`, `Snap`, `Ortho`, `Polar`, `Osnap`) are now disabled with no drawing open.

- **FIXED.** Annotate and View ribbon input boxes (`StyleBoxCombo`, `PropertyCombo`, `NamedViewBox`, and `RibbonBox` for Find Text and Text Height) now set `ToolTipService.ShowOnDisabled="True"` so their tooltips still show when disabled.

- **FIXED.** Parametric › Manage › Parameters Manager is now a large toggle button (`BigToggle`) lit while the Parameters Manager palette is open (`MainViewModel.IsParametersShown`), matching Tool Palettes and Quick Calculator.

- **FIXED.** Manage › Applications › Load Plugin and Load Python are now enabled only when a drawing is open and plugins (`ManageRibbonViewModel.CanLoadPlugin`) or Python (`ManageRibbonViewModel.CanLoadPython`) are attached.

- **CHANGED.** Arrays created by `ARRAYRECT`, `ARRAYPOLAR`, `ARRAYPATH` and `ARRAY` now follow `ARRAYASSOCIATIVITY` (1 by default, making associative arrays by default in drawings of R2010 or later as in AutoCAD 2021, or separate objects when set to 0). `ARRAYASSOCIATIVITY` is kept in Global settings (`GlobalSettings.ArrayAssociativity`, `support.arrayAssociativity` in `settings.json`), shared across open drawings and persisted between sessions like AutoCAD's user profile. The header line (`Type = ...  Associative = Yes/No`) and the `ASsociative` prompt default reflect the current setting, answering `ASsociative` `Yes` or `No` updates `ARRAYASSOCIATIVITY` immediately, counts that would exceed 100 000 total items are refused at the count prompt by re-asking as in AutoCAD 2021 (for both associative and non-associative arrays), associative path arrays still require a line, arc, circle or polyline path (ellipse and spline paths fall back to separate objects with a message), and the classic `-ARRAY` command remains unaffected and always creates separate objects.

- **FIXED.** Typing a space in the title bar search box, the application menu search box, or the Publish dialog's **Output folder** and **File name** boxes no longer drops the space on every keystroke (`draw circle` now stays `draw circle` and finds `CIRCLE`, and paths or names such as `D:\My Drawings` and `Floor Plan` keep their spaces); leading and trailing spaces are trimmed where the text is used, and the Publish dialog's **File name** tooltip (`FileNameHint`) now updates live when either **Output folder** or **File name** changes.

- **FIXED.** Clicking the pin button on a file in the application menu's **Recent Documents** now refreshes the open menu immediately instead of leaving stale rows until the menu is reopened, so a second click unpins the file.

- **FIXED.** Application menu and Publish polish: **Export › DWF** and **Export › DWFx** are now disabled in the application menu with the ribbon's reason (there is no DWF writer yet, use Export PDF), clicking the **Drawing Utilities** header now only opens its list instead of running a default command (`RECOVER` with no drawing or `DWGPROPS` with one), the application menu's **Exit** button now carries a tooltip (`Close the program (QUIT, Alt+F4)`), and the Publish dialog's **Number of copies** box now shows its tooltip even when disabled for PDF.

- **FIXED.** Global settings, Shortcuts: removing a custom command alias or shortcut key (such as `MYLINE` or `Ctrl+Shift+L` on `LINE`) and pressing Apply or OK now drops it from every open command registry at once (typing `MYLINE` reports an unknown command) and does not resurrect it when the dialog is reopened; **Reset to AutoCAD defaults** now clears user-added aliases and keys back to AutoCAD's defaults while still preserving aliases added directly by plugins and extensions.

- **FIXED.** Global settings, Appearance: editing a colour row's hex value (such as changing Canvas background from `#000000` to `#FFFFFF`) now notifies `NamedColour` so the named-colour combo box updates immediately to match the typed hex colour (or clears for a custom hex).

- **FIXED.** Global settings, Canvas and cursor: the `Snap to` check boxes now hold their snap names as the `CheckBox` content rather than in a separate `TextBlock`, so clicking a snap's label toggles it and UI automation sees each check box's snap name.

- **FIXED.** `DCDISPLAY` and `CONSTRAINTBAR` now accept AutoCAD 2021's hidden `Showall` and `Hideall` keywords at `Select objects:`, and the Parametric › Dimensional Show All and Hide All buttons run `DCDISPLAY` with `Showall` or `Hideall` instead of feeding `ALL` and `Display`/`Hide`, so pressing them on an empty drawing or an empty layout finishes cleanly without leaving `Unknown command "DISPLAY"` or `"HIDE"`.

- **FIXED.** Pressing Parametric › Manage › Parameters Manager while the Parameters Manager palette is already open now closes the palette through `PARAMETERSCLOSE`, matching AutoCAD 2021's macro, and `MainViewModel.IsParametersShown` / `NoteParametersShown` track the open state across open drawings and when the palette is closed with its own Close button, so the next press opens it again.

- **FIXED.** DesignCenter's right-click menu for a block in an unsaved open drawing (under the `Open Drawings` tab) now offers `Insert Block`, `Insert Block…` and `Add Block Definition`, instead of a mislabelled `Add Textstyle(s)` item. `Insert Block` and `Insert Block…` work as they do for a saved file: INSERT copies the definition into the drawing itself, so the copy and the reference are one undo step (one `U` removes both, no "1 block added." line), and cancelling the Blocks palette of `Insert Block…` leaves the drawing unchanged with nothing to undo. Where the current drawing already has a block of that name, its own definition is placed without asking to redefine it.

- **FIXED.** DesignCenter now collapses its 64-DIP bottom description bar when both `Preview` and `Description` are toggled off, giving that height back to the content list instead of leaving an empty strip at the bottom of the palette.

- **FIXED.** Layer Properties Manager: changing any of the seven VP columns (`VP Freeze`, `New VP Freeze`, `VP Color`, `VP Linetype`, `VP Lineweight`, `VP Transparency`, `VP Plot Style`) with several layers chosen now updates every chosen layer in one undo step instead of only the clicked row; `New VP Freeze` stays enabled on a layout even when no viewport is active or selected; and the right-click items `VP Freeze Layer in All Viewports`, `VP Thaw Layer in All Viewports`, `Isolate Selected Layers`, and the `Selected Layers` items of `Remove Viewport Overrides for` now disable when no layer is chosen (and `Current Viewport Only` disables when no viewport is current or selected).

- **FIXED.** The Properties palette now shows AutoCAD 2021's groups and rows for raster images (`Image Adjust`, `Geometry`, `Misc`), PDF underlays (now labelled `PDF Underlay` instead of `PdfUnderlay` in both Properties and `DATAEXTRACTION`, with `Underlay Adjust`, `Geometry` and `Misc`), 2D polylines (`Geometry` with `Current vertex` and `Misc` with `Fit/Smooth`), 3D polylines (`Geometry` with 3D `Current vertex` and `Misc` with `Fit/Smooth`) and 3D faces (`Geometry` with `Current vertex` and `Misc` with `Edge 1` to `Edge 4`), with each editable row committing as one undo step and coordinate rows supporting pick-point.

- **FIXED.** Choosing **Delay Time…** or **Input Search Options…** from the command line's Input Settings menu while a command waits at a non-text prompt now runs `INPUTSEARCHDELAY` or `INPUTSEARCHOPTIONS` transparently and resumes the running command instead of cancelling it, and `'INPUTSEARCHOPTIONS` / `'-INPUTSEARCHOPTIONS` (including the aliases `'AUTOCOMPLETE` and `'AUTOCOMPLETEMODE`) typed at a prompt are now accepted transparently, matching AutoCAD 2021.

- **FIXED.** The Model tab's status bar annotation scale menu now ends with a separator and **Custom...**, running `SCALELISTEDIT` to edit the drawing's scale list just as the layout viewport scale menu does.

- **FIXED.** In the Sheet Set Manager's Sheet List set menu, **Manage Page Setups…** and **Plot Stamp Settings…** are now disabled when no drawing is open instead of failing silently.

- **FIXED.** In the Sheet Set Manager's Model Views tab, **eTransmit…** on a drawing or model view is now disabled with a tooltip explaining that eTransmit acts on sheets from the Sheet List tab, instead of writing an unbuilt package message to the command line.

- **FIXED.** Running a tool from Tool Palettes when no drawing is open now reports `Open a drawing first.` in the palette instead of `<tool> did not start: see the command line.` against an empty command history.

- **NEW.** Untitled drawings (`Drawing1.dwg`, `Drawing2.dwg`, never saved) are now autosaved every `SAVETIME` minutes to `%LocalAppData%\OpenCAD2D\Autosave` (`GlobalSettings.AutosaveFolder`, `saveAndExport.autosaveFolder` in `settings.json`). Each copy carries the drawing's title and a per-drawing tag so separate drawings and running instances never clash, and is removed on a normal close or Save As. On the first start after the app ended without closing normally, OpenCAD2D opens the Drawing Recovery Manager automatically with the copies left by that session, matching AutoCAD 2021; opening an untitled recovery copy opens it as an untitled drawing so Save asks where to save.

- **FIXED.** ARRAYEDIT now evaluates arithmetic expressions and drawing parameters at its row-elevation prompt (`Specify the incrementing elevation between rows or [Expresson] <...>:`, keeping AutoCAD 2021's `[Expresson]` prompt text in ARRAYEDIT and ARRAYRECT while also accepting `Expression` typed in full), and implements `Key point` at `Base point` (`Specify base point or [Key point] :` -> `Specify a key point on a source object as the base point:`, rebasing to the nearest constraint point — end, middle or centre — on the source objects); both ARRAY* and ARRAYEDIT now refuse a key-point pick on another object with `A key point on the source object of the array must be specified.` and a pick on nothing with `No valid constraint point found.`, matching AutoCAD 2021.

- **FIXED.** DIMREASSOCIATE `Select object` now accepts a light polyline segment (straight or arc, tied directly to the picked segment's marker and ends), an arc (chord ends) and a circle (tied as `Quadrant`: horizontal quadrants for a rotated dimension at 0 degrees, vertical quadrants for any other rotation, and along the existing direction for an aligned dimension), refusing unsupported objects with `Object selected is not a line, arc or circle` and asking `Select object:` again, as AutoCAD 2021 does; it previously accepted only a LINE.

- **FIXED.** TEXT now refuses non-numeric text such as `abc` at `Specify height` with AutoCAD 2021's `Requires numeric distance or second point.` (instead of mentioning option keywords) and remembers the last chosen justification across runs (showing `Justify:  MC` and `Specify middle point of text or [Justify/Style]:` on the next run after `MC`, or `Specify first endpoint of text baseline or [Justify/Style]:` after `Align` or `Fit`).

- **FIXED.** PURGE dialog's Find Non-Purgeable Items now lists non-purgeable registered applications (`Registered Applications`) with the reasons they cannot be purged (`Registered application ACAD cannot be purged: AutoCAD keeps it in every drawing.`, external-reference origin, entity/attribute XDATA counts in model space and layouts, layer XDATA, block XDATA, or `It is referenced by another named object.`) and supports `Select Objects` for entities in the current space carrying that application's XDATA.

- **FIXED.** A hatch whose pattern puts no line inside its boundary (such as a 325 mm loop hatched with `ANGLE` at scale 100, whose lines lie 698.5 mm apart, or a degenerate two-vertex zero-area loop) is no longer drawn by its boundary, and a pick, window or crossing selection no longer takes it, as in AutoCAD 2021; the hatch remains in the drawing for `SELECT` `ALL`, Quick Select, the Properties palette, `ZOOM` Extents and `ZOOM` Object, and keeps its row, with the box of its loops, in `CadSpatial.Bounds`, the Remote `bounds` and `find` boxes and the MCP `bounds` tool (a drawing of 2 000 model entities and 200 inserts, 333 of the entities such hatches, still answers 2 200 rows), and a block reference that holds one keeps it in its own box. A pattern the drawing holds no lines of (or with zero line spacing at offset (0, 0), or a zero dash period) likewise draws nothing; a pattern past OpenCAD2D's 250 000-line limit (AutoCAD's `HPMAXLINES` defaults to 100 000) is filled solid when `FILLMODE` is 1 and draws nothing when `FILLMODE` is 0, as in AutoCAD 2021.

- **FIXED.** `CIRCLE Ttr` and `CIRCLE 3P` with the `_tan` snap now accept old-style 2D polylines (`DxfPolyline2d`), straight and arc segments alike, just as they accept lightweight polylines (`LWPOLYLINE`).

- **FIXED.** AutoLISP forms typed at `"Select objects:"` or a single-object prompt (such as `OFFSET`) that return a selection set or entity name (such as `(ssget)`, `(ssget "_L")` or `(entlast)`) now feed those objects back to the prompt instead of dropping them (taking the last object of a selection set at a single-object prompt), without duplicating the prompt line, matching AutoCAD 2021 (`MOVE`, pick A, `(ssget)`, pick B, Enter moves both A and B while keeping `(ssget)`'s own set isolated to B).

- **FIXED.** The Block Authoring Palettes window now closes automatically when the Block Editor closes (`BCLOSE`) or when the last drawing closes, and closing a drawing with table cells selected while another drawing stays open now hides the Table Cell contextual tab.

- **FIXED.** AutoLISP `(entmake)` of a complex entity (`POLYLINE` head and its `VERTEX` records, or an attributed `INSERT` with `(66 . 1)` and its `ATTRIB` records) with `-3` extended data now keeps the XDATA on the head and each part (and drops the pending entity on an unregistered application, matching AutoCAD 2021), and `(entmakex)` / `(entmake)` of an `XRECORD` or `DICTIONARY` now accepts and stores `-3` extended data instead of failing with `bad DXF group`.

- **FIXED.** Dimensions inside a block made with a base point away from the origin (as AutoCAD's `-BLOCK` and `PASTEBLOCK` make one, keeping the dimension picture at its old coordinates and shifting it back with group 12) are now read from DWG and drawn where they belong instead of kilometres away. A block made with a base point roughly 30 km from the origin and inserted at scale 1.2 had its dimensions drawn 33 km off on both DWG and DXF; they now sit on the drawing where AutoCAD 2021 draws them, XCLIP culling keeps them inside their clip, redrawing a dimension clears its old group 12 offset, associative moves no longer translate the picture twice, and `nentsel`/`nentselp`, nested picks, grips, `DIMJOGLINE`, and `DIMBREAK` (auto and manual) all place dimension pictures through `PicturePlacing`.

- **FIXED.** `EXPLODE` of a block reference holding dimensions (both ordinary dimensions without group 12 and dimensions with group 12) now redraws each flat dimension in a fresh `*D` block at the transformed coordinates with group 12 cleared and its block definition's picture left untouched. Previously, exploding a block holding an ordinary 100 mm dimension inserted at (10 000, 2 000) left the picture at the block's own coordinates (-100, 0) to (0, 20); it now places it at (9 900, 2 000) to (10 000, 2 020.2) at scale 1 and scales it accordingly at scale 1.2. Shared picture blocks are scanned once per `EXPLODE`; redrawing each dimension makes the command slower than before (an INSERT of 1 000 dimensions explodes in 320 ms instead of 35 ms).

- **FIXED.** Redrawing or creating a dimension (including after `EXPLODE`) now writes its recorded measurement (group 42) multiplied by `DIMLFAC` for lengths (a negative factor applied by its magnitude in paper space and treated as 1 in model space, unrounded by `DIMRND`, and unchanged on angular dimensions), matching AutoCAD 2021: a 6 960 mm dimension with `DIMLFAC` 0.5 now writes 3 480 instead of 6 960.

- **FIXED.** Dimensions with a tilted normal are now drawn through their normal rather than flat in the XY plane: a dimension with normal (0, 0.6, 0.8) and elevation 50 whose picture runs from (0, 0) to (-100, -20.18) previously drew at (-100, -20.18) to (0, 0) and now draws at (0, 30) to (100, 46.14), matching AutoCAD 2021.

- **CHANGED.** Saving a drawing as a DWG (`.dwg`, `.dwt` or `.dws`) no longer turns the whole drawing into a single DXF text string first; the DWG writer now reads records straight from the drawing's bytes, including when saving to older DWG versions (2013 back to 2000). This removes the ~1.07 billion-character .NET string limit that kept very large drawings from saving as DWG (a 1.15 billion-character drawing now saves as AC1032 DWG in 491 ms where it previously threw `OutOfMemoryException`). On a 200 MB drawing (344 021 polylines, median of 3 runs), saving after an edit drops from 7.37 s and 10.8 GB of allocations (4.5 GB peak heap) to 4.38 s and 7.0 GB (2.9 GB peak heap); an unedited save drops from 6.38 s and 10.2 GB (4.5 GB peak heap) to 5.93 s and 7.0 GB (2.8 GB peak heap). The saved DWG bytes are identical.

- **FIXED.** Picking a layer state whose name contains a space (such as `"Floor Plan"`) in Home › Layers ▾ › Layer State now feeds the name whole so it restores the state in one undo step and finishes `-LAYER` cleanly instead of splitting the name at the space and leaving `-LAYER` running.

- **FIXED.** `PDFATTACH` and `-PDFATTACH` are now refused inside the Block Editor (`BEDIT`) with `Not allowed in the Block Editor.`, matching `XATTACH` and `IMAGEATTACH`.

- **FIXED.** `EXPORTPDF`, `PUBLISH` and `-PUBLISH` (typed, through AutoLISP `(command)` and from the Output ribbon tab and application menu) are now refused inside the Block Editor (`BEDIT`) with `Not allowed in the Block Editor.`, matching `PLOT`, `PREVIEW` and `PAGESETUP`.

- **FIXED.** `VPORTS`, `VIEWPORTS` and `-VPORTS` (typed, through AutoLISP `(command)` and from the View ribbon's Model Viewports buttons) are now refused inside the Block Editor (`BEDIT`) with `Not allowed in the Block Editor.`, matching `MSPACE`, `PSPACE` and `MVIEW`, so model space is no longer tiled behind the Block Editor.

- **FIXED.** The Insert block gallery on Home › Block and Insert › Block no longer shares one `IsGalleryOpen` flag across both tabs: each tab now has its own open state (`InsertRibbonViewModel.IsHomeGalleryOpen` and `IsGalleryOpen`) and the hidden Home gallery popup is unloaded while another tab is active, so opening the gallery on Insert no longer opens a second popup on Home.

- **CHANGED.** Insert › Reference › Attach now labels `XATTACH` as `Attach DWG` (with `Attach DWG/DXF (XATTACH)` in its tooltip) and gives `Attach DWG`, `Attach Image` and `Attach PDF` their own labels and icons on the split button so the top button always shows which attachment command it will run; the External References palette's Attach menu now labels `XATTACH` as `Attach DWG…` and removes the stale greyed `Attach DWG…   not offered` item.

- **CHANGED.** Home › Block › Attribute Display now shares Insert › Block's `ATTMODE`-following binding and AutoCAD 2021 menu choices (`Retain Attribute Display`, `Display All Attributes`, `Hide All Attributes`) instead of showing static `Normal` / `On` / `Off` items and running bare `ATTDISP`.

- **CHANGED.** Home › Utilities › Quick Calculator and View › Palettes › Quick Calculator, Tool Palettes and Design Center are now toggle buttons that light up while their palette is open (`MainViewModel.IsQuickCalcShown` is now public and notifies changes), matching AutoCAD 2021.

- **CHANGED.** Home › Clipboard › Paste, the canvas right-click Clipboard submenu and `MainViewModel.PasteMenu()` now grey out `Paste to Original Coordinates` (`PASTEORIG`) when the clipboard holds objects copied from the current drawing, matching AutoCAD 2021.

- **FIXED.** `-IMAGE` `Unload` and `Reload` and `-PDFUNDERLAY` `Unload` and `Reload` now record an undo step (`U` restores the previous loaded state instead of undoing the preceding attach and erasing the image or PDF underlay, and `REDO` reapplies it). `-IMAGE` `Unload` and `Reload` also write `IMAGEDEF` group `280` directly, matching AutoCAD 2021 so an unloaded raster image stays unloaded across saving and reopening (DXF and DWG).

- **FIXED.** Changing `UCS icon On` or `UCS icon at origin` in the Properties panel (with nothing selected) now records an undo step through `CadUcsManager`'s `UCSICON` record, so `U` restores the previous icon state without undoing earlier edits and interoperates with `UCSICON` and `(setvar "UCSICON" ...)`.

- **FIXED.** Restoring a named view in the same space (`-VIEW R`, View Manager, or picking a view in the View tab's Named Views box) now records a view undo step, matching AutoCAD 2021 so `U` restores the previous view (and the view's layer snapshot in the same step when present) and `REDO` reapplies it. The Named Views box now also lists no views (`Unsaved View` alone) in the Block Editor and returns to `Unsaved View` whenever a restore is refused or leaves the view unchanged.

- **FIXED.** In the Block Editor, View › Model Viewports › Named and the twelve layouts of the Viewport Configuration list are now off, so they no longer tile model space behind the Block Editor.

- **NEW.** Added the `UCSICON` system variable (integer `0` to `3`, bit `1` for shown and bit `2` for at the UCS origin, default `3` in model space and `1` in a layout) over `CadUcsManager.IconOn` and `IconAtOrigin`, sharing the same undo record as the `UCSICON` command so `SETVAR`, `(getvar "UCSICON")`, `(setvar "UCSICON" ...)`, `SYSVDLG` and `UCSICON` interoperate and undo together as in AutoCAD 2021, saved per space and per layout viewport in group `74` of the `*Active` VPORT (model space) and group `90` bits `0x20`/`0x40` of each layout's paper-space viewport (id 1) and floating layout viewports.

- **FIXED.** `DIMLINEAR` (with `Rotated` angle R or unfixed with R = 0), its drag preview, MCP `add_linear_dim` / `measure_dimension`, the Python `add_linear_dim` / `measure_dimension` (when `angle` is omitted), and `QDIM` now choose between R and R + 90 degrees (mod 360) by where the dimension line goes, matching AutoCAD 2021: in the UCS frame turned by R, `DIMLINEAR` and unfixed `add_linear_dim` flip to R + 90 when the location lies outside (or on the edge of) the origins' span along R and strictly inside their span across R, or when the projection along R is at most 1e-6, and otherwise keep R; `QDIM` follows the same rule with R = 0 except that it stays level on the X-span edge (flips only strictly outside the X span). For example, (0, 0) to (100, 0) with `R 60` placed at (50, 30) now measures 86.6025 at 150 degrees (while at (50, 5) it keeps 50 at 60 degrees), (0, 0) to (10, 0) with `R 89` at (5, 5) measures 9.9985 at 179 degrees, (0, 0) to (10, 0.0001) with `R 90` at (5, 5) measures 10 at 180 degrees (and at (20, 5) keeps 0.0001 at 90 degrees), unfixed `DIMLINEAR`, `add_linear_dim` and `QDIM` on (0, 0) to (100, 50) placed in a corner such as (200, 60) measure 100 at 0 degrees rather than 50 at 90 degrees, and `QDIM` on the edge at (100, 25) stays level at 100; explicit `Horizontal` and `Vertical` stay fixed.

- **FIXED.** `DIMLINEAR` with `Rotated` perpendicular to the two extension origins (such as `R 90` on two level points 10 mm apart, `R 0` on two plumb points, or `R 30` on points along 120 degrees) no longer refuses with `*Invalid* The dimension measures nothing.`; it turns the dimension line by +90 degrees (mod 360, e.g. 180 degrees for `R 90` on level points, 90 degrees for `R 0` on plumb points, and 210 degrees in a UCS turned 30 degrees) and measures the full span, matching AutoCAD 2021. Explicit `Vertical` on level points or `Horizontal` on plumb points creates a `0` dimension instead of refusing, and unfixed `DIMLINEAR` on level or plumb points stays along the non-zero axis.

- **FIXED.** Setting `FILLMODE` to `0` (`FILL` `OFF`) now draws nothing for `SOLID`, gradient and patterned hatches instead of drawing a `SOLID` or gradient hatch's outline, so pick, window, crossing and object snap ignore them while `SELECT` `ALL` and Quick Select still find them, matching AutoCAD 2021 (OpenCAD2D also keeps their extents for `ZOOM` Extents and `ZOOM` Object, where AutoCAD 2021 is not consistent); `SOLID` entities and wide polylines still draw their outlines at `FILLMODE` `0`, and `FILLMODE` `1` is unchanged.

- **FIXED.** Saving from the window while the Block Editor is open (Quick Access Save, Ctrl+S, Ctrl+Shift+S, application menu Save and Save As › Drawing Template, file-list Save, Save All, and closing a drawing answered Save) is now refused with `Not allowed in the Block Editor.`, matching typed `QSAVE` and `SAVEAS`; uncommitted block edits are no longer written to disk, and a close answered Save keeps the drawing and Block Editor open.

- **CHANGED.** Remote `save` and `saveAs` on an attached app (Python `drawing.save()` / `drawing.save_as()`, MCP `save` with or without `path`) are now also refused with `Not allowed in the Block Editor.` while the Block Editor is open; `saveCopy` (MCP `save_as`) still writes a copy.

- **FIXED.** Saving an untitled drawing while a command such as `LINE` is running now ends the running command before opening Save Drawing As (outside a tool run), matching Save As (`Ctrl+Shift+S`).

- **FIXED.** `New...` in the DRAWINGS list right-click menus now runs `NEW` (opening Select Template), matching the other New buttons and its ellipsis.

- **FIXED.** The Page Setup dialog (PAGESETUP) now enables OK even on an empty drawing so page setups can be created or modified on a new drawing or template, hides plot-only controls (Apply to Layout, Plot to file, Number of copies, Plot in background, Plot stamp on, and Save changes to layout) while keeping Preview…, and omits Window from What to plot when opened from the Page Setup Manager with no saved window.

- **FIXED.** Plot preview (PREVIEW and the Plot dialog's Preview…) now shows the actual output device name in its toolbar summary and uses `px` instead of `mm` in its paper status line for raster devices (for OpenCAD2D PNG, `OpenCAD2D PNG · 1920 x 1080 Pixels landscape · …` and `Paper 1920 × 1080 px · printable area dashed`).

- **FIXED.** Save As PDF's Page Setup Override now lists None and the plot style tables of the drawing's plot style folder (keeping the current table when missing from the folder, such as `company.ctb`) and writes `StyleSheet` by name instead of clearing custom tables to None with `PlotWithPlotStyles` off; it also preserves any non-standard paper size already set on the layout.

- **FIXED.** Plotting from PREVIEW now writes the normalized settings shown in the preview (for example, when a layout's page setup names a deleted view and the preview falls back to Display, Plot writes Display instead of the raw page setup's Extents fallback).

- **FIXED.** Disabled controls with explanatory tooltips in the Plot dialog (Number of copies when plotting to a file) and Save As PDF (`Window <` when Export is not Window) now set `ToolTipService.ShowOnDisabled="True"` so their tooltips appear while disabled.

## 2.4.1 (2026-12-04)

- **FIXED.** The Insertion (`INS`) object snap now still finds the base point of a clipped block reference (`XCLIP`) when the aperture is on its clip boundary with `XCLIPFRAME` set to `0`, matching AutoCAD 2021; all other object snap modes (`END`, `MID`, `NEA`, `INT`, `GCE`, `PER`, and the rest) continue to ignore the hidden frame.

- **CHANGED.** Saving a drawing after moving, copying, rotating or otherwise editing an INSERT no longer places the whole block again just to check the drawing extents when the INSERT still lies inside them (GeometryHelper 13.17.3). Saving after moving an INSERT of a block of 100 000 lines that stays inside the extents took 518 ms and now takes 36 ms; $EXTMIN and $EXTMAX are written exactly as before.

- **CHANGED.** The Intersection object snap stays fast under many long parallel lines, such as hatch-like level lines or a long contour polyline, at any angle; before, it compared nearly every pair of them. It finds the same point as before. With 6 000 parallel lines 0.2 mm apart across a 700 mm aperture, a snap took 72 ms at 0 degrees and 317 ms at 45 degrees and now takes about 4 ms and 2 ms; a vertical polyline of 6 000 vertices went from 89 ms to 2 ms, and 6 000 vertical dashes in a row from 62 ms to 1.5 ms. Other drawings snap in about the same time as before (a dense 45-degree lattice of short dashes can take up to 0.7 ms more).

- **CHANGED.** A clipped block or XREF (XCLIP) is built faster and with far less memory: the parts its clip hides entirely are no longer built or kept, and the clipped parts share their drawing settings instead of each holding its own. When `XCLIPFRAME` is 0 the clip boundary is still not drawn, but it can still be picked or caught by a window or crossing, so an XREF whose content is all hidden stays selectable, as in AutoCAD 2021. On a 7.9 MB drawing of ten clipped XREF sheets (2.45 million display items, of which 2.18 million are hidden): opening it takes 3.3 s and 0.86 GB of allocation instead of 5.7 s and 4.1 GB, REGEN 0.8 s instead of 3.6 s, the first pick 20 ms instead of 150 ms, and moving one XREF 0.23 s instead of 0.45 s. The picture is the same pixel for pixel for rectangular clips; for a concave or inverted clip it can differ along the clip edge, one pixel wide (9 pixels on an inverted four-sided clip at 400 x 300), because hidden parts no longer leak their antialiasing across the edge.

- **FIXED.** Object snaps and picks near the edge of an XCLIP no longer latch onto geometry wholly hidden outside the clip boundary. Before, hidden items kept in the display list could answer a snap whose aperture met the clip box or a pick within one pickbox of a cut edge (on `ps001.dwg`, snapping near clipped XREF item `16164F` returned the hidden corner `(26887409.79, -4422652.42)` outside its clip box starting at `x = 26887517.52`; it now returns the visible endpoint `(26887944.61, -4422456.76)`).

- **CHANGED.** Moving, copying or otherwise editing one INSERT of a block (or a bound XREF) that holds dimensions draws only that INSERT again, not every other INSERT of the same block. A dimension that is edited still redraws every block that shows it. Measured on a drawing of 2.45 million display items with ten XREF INSERTs: the display patch after moving one XREF INSERT now takes 513 ms and 609 MB of allocation instead of 4 104 ms and 3 883 MB (second move 455 ms / 610 MB instead of 3 692 ms / 3 886 MB; undo patch 724 ms / 872 MB instead of 4 054 ms / 4 145 MB; redo patch 683 ms / 639 MB instead of 3 905 ms / 3 912 MB); the patched list equals a full REGEN item for item.

- **NEW.** `User Arrow...` at the end of the arrowhead lists of the Dimension Style dialog (First, Second and Leader of Symbols and arrows) and of the Multileader Style dialog (Symbol of Leader Format), as in AutoCAD 2021. It opens Select Custom Arrow Block, the one Leader Settings already has, over the dialog: pick or type a block of the drawing and press OK, and the block is the arrow, listed in the arrowhead lists with its picture and written into the style (DIMBLK, DIMBLK1, DIMBLK2, DIMLDRBLK, or the multileader style's arrow block); Cancel leaves the arrow as it was, and a drawing with no block says so. A dimension drawn in a style whose arrow is a user block now draws the block at each arrow's tip, as big as the arrow size and turned to point the way (before, it drew a closed filled arrow instead), and the sample of the style dialogs draws it too.

- **FIXED.** Object snaps on a clipped block reference (`XCLIP`), and on a clipped PDF underlay, now match AutoCAD 2021. A line whose visible part does not reach the aperture gives no endpoint, midpoint, nearest, intersection, node, quadrant or centre, even when the aperture overlaps the clip edge; the clip frame gives none either. A line whose visible part does reach the aperture still snaps to its true points, even one outside the clip: with the cursor 1 mm inside the edge, a line ending 2 mm past the edge snaps to that hidden end, as in AutoCAD. Insertion (`INS`) is unchanged: it comes from a hidden line when the aperture also meets the clip, and from the frame when `XCLIPFRAME` is 1 or 2.

- **CHANGED.** A PDF with hyperlinks (EXPORTPDF's Include hyperlinks, which is on by default, and PUBLISH) reads the address of each object once for the whole file instead of again on every page, and asks for it only after the object is found to lie inside the viewport's frame. For a layout whose viewport shows 1 000 000 lines, each page after the first now takes 99 ms and 53 MB of allocation in this step instead of 740 ms and 652 MB (the first page still reads every address that its viewport shows: 0.95 s and 0.8 GB); at 100 000 lines 11 ms and 5 MB instead of 47 ms and 66 MB. The PDF written is the same, byte for byte, apart from its creation date and file ID.

- **CHANGED.** The boxes of a space (`CadSpatial.Bounds`, and the remote `bounds` request that `drawing.bounds()` of the Python package sends) are made in arrays of their own size, counted first, and not in lists that grow and are copied: a drawing of 500 000 entities allocates 19 MB per call, the table itself, instead of 38 MB, and takes 8.5 ms instead of 10.1 ms. The remote reply builds its list of numbers at its size (61 MB instead of 78 MB for 500 000 rows), and a page of rows (`skip` and `take`) is copied out directly. The rows and their order are the same.

- **FIXED.** `DRAWINGRECOVERY` (`DRM`, both the Drawing Recovery Manager palette and the command-line list) now also scans the folders of Recent Documents (`RecentFiles`) in a fixed order, each folder once, skipping missing or unreadable folders quietly and without listing any copy twice, so `.autosave` copies left after a crash are found on restart before any drawing is opened; the command-line list also skips a copy deleted or unreadable meanwhile instead of stopping with an error.

- **FIXED.** A large drawing that is closed now frees its memory at once. Before, its undo buffer (up to about 800 MB) stayed in memory for up to 30 seconds after the close. An open drawing still keeps the buffer between edits, as before.

- **FIXED.** DXFOUT (and the save-as-a-copy of the MCP server and Remote) writes the file straight to disk instead of building it in memory first. The file is the same byte for byte. Measured on an 80 000-entity drawing (5.9 MB DXF): 11.9 MB allocated before, 3.6 KB after; 23.7 MB before, 7.8 KB after once the drawing has been edited.

- **CHANGED.** Display: a dots-only hatch (such as `DOTS` or `AR-SAND`) whose mean dot spacing falls under 2 pixels on screen is now filled with an even tint matching what its stroked 1 by 1 dots cover (about 3 square pixels a dot at width 1 and `(1 + w)^2` above it, so `DOTS` at 1.9 pixels apart fills at about 83 per cent, keeping brightness steady across the 2-pixel threshold) instead of drawing every dot as its own rectangle; patterns that mix dots and dashes keep their line-direction spacing, plots never tint, and, where pictures are labelled by item, the whole area of the hatch is its. Filled rings (`DisplayFill2`, block clips, dense hatch tints, and clipped viewports) now reuse the renderer's per-thread `SKPath` instead of allocating a new `SKPathBuilder` and `SKPath` per item, with byte-for-byte identical pixels. On a drawing of ten clipped XREF sheets with 6.94 million pattern dots (net8.0, median of 5): hovering one sheet drops from 553–877 ms to 141–284 ms at one sheet to the screen (and from 598–772 ms to 19–22 ms at the whole extents), selecting everything at the whole extents drops from 3.43–4.23 s to 125–200 ms, and rendering one sheet uses 14–15 per cent less memory (8.1 MB, down from 9.4–9.5 MB).

- **CHANGED.** Display: a clipped block (XCLIP) is drawn and highlighted faster. The canvas set the clip of every item again, 52 120 times for one sheet of a drawing of ten clipped XREF sheets; it now sets a clip once for each run of items that share it, and the picture is the same, pixel for pixel. A highlight (a hover or a selection) kept every item of a block whose box met the view, even one whose part inside the clip was off it; it now leaves such an item out. On that drawing (net8.0, median of 5): the hover of one sheet takes 470 ms at the whole extents (it was 1 030) and 530 ms at one sheet to the screen (600), selecting everything at the whole extents 3.8 s (9.0), and one sheet draws in 180 to 270 ms with half the memory (11 MB, it was 22).

- **CHANGED.** Display: every highlight (the hover and the selection laid over a drawing, clipped block or not) draws an item under half a pixel across as one pixel of the highlight's colour, none where its middle is outside its clip, and a wipeout or a text that small draws nothing, where it drew a short stroke 2 pixels wide. A selected or hovered item drawn by `Render` through `CanvasOptions.Selected` and `Hover` is still drawn whole.

- **FIXED.** A C# source plugin whose `plugin.json` gives a name such as `..`, `.` or `...` is refused with `Plugin .. was not loaded: its name cannot be used as a cache folder.` before anything is built; it used to write its .dll and .pdb beside the plugin cache and delete the other files there.

- **FIXED.** A folder in the trusted folders is trusted itself, not only what lies inside it, so loading that folder as a plugin no longer asks or is refused as untrusted.

- **CHANGED.** Picking where two large objects overlap (external references, big blocks) is faster on the first pick after opening or editing a drawing: across two objects of 200 000 items each, from about 8.6 ms to about 2.6 ms. Which object is picked first is unchanged, with `SORTENTS` on and off.

- **FIXED.** A PNG whose first chunk claims a length that, added to its offset, passes `int.MaxValue` (such as 2 147 483 627 bytes in a file of a few dozen bytes) no longer throws `IndexOutOfRangeException` (a crash dialog on the Image tab) from the size and resolution read: the walk through the chunks stops at a chunk that runs past the end of the file, and the size from the header is given.

- **FIXED.** The lock file of a sheet set (`.DBL`) is written and read in UTF-8, so a user named `Thắng` no longer leaves `UserName=Th?ng` that closing the set cannot recognise as their own (the set stayed locked and every later open was read-only); a lock an older version wrote with `?` in place of those letters is still recognised as that user's own (only where the whole file is ASCII and the stored name has a `?`, so another user's `Th?ng` is not taken for `Thắng` when the file holds other letters), the names are compared in normalization form C (a letter stored as base and marks is the composed one), a `.DBL` that starts with a UTF-8 mark and has a bad byte after it is read with the byte replaced instead of stopping the set from opening, and an ASCII name is written byte for byte as before.

- **FIXED.** An external reference or image on another server or share than the drawing's (`\\serverB\share\x.dwg` from a drawing in `\\serverA\share\plans`, or `\\serverA\shareB\x.dwg`) keeps its full path with Relative path, instead of a `..\..\..\serverB\share\x.dwg` that was not found on reopening; a relative path is written only within the same drive, or the same server and share. The same holds for the workbook path of a data link written as Relative path (`..\..\shB\x.xlsx` for a file on another share of the server is now the full path), and a drawing's link to its sheet set is no longer taken from the drawing's folder to a set on another share of the same server.

- **FIXED.** `UNDO Back` with no mark set now asks `This will undo everything. OK? <Y>` with hidden `Yes`/`No` keywords (`Yes or No, please.` to anything else, asking again) instead of treating every non-`N` text such as `"cancel"` or `"0"` as `Yes` and undoing the whole drawing, matching AutoCAD 2021.

- **FIXED.** `ZOOM` through an unlocked viewport (`MSPACE`) now shares the model-space `ZOOM` prompt and option handlers, adding `Center` (including `nXP` paper scale and twisted views), `Scale`, `Object` (keeping the transparent `'ZOOM Object` refusal `** Requires a regen, cannot be transparent.`) and `Dynamic`; both `ZOOM` paths now re-ask on invalid input instead of ending the command, answering `Value must be positive and nonzero.` to non-positive numbers (`0`, `-2`, `-2X`, `0XP`, `-1/2`) and `Requires a distance, numberX, or option keyword.` (or `Requires a distance (or numberX).` in `Scale`/`Center`) to non-numeric text or fractions with a non-positive denominator (also refusing `-1/-50XP` through a viewport, which `TryFactor` previously accepted as `+1/50`). In model space, `ZOOM`, `ZOOM Scale` and `ZOOM Center` now also accept fractions (`1/2`, `1/2X`), and invalid `nXP` at `ZOOM Scale` (`fooXP`, `0XP`) now re-asks instead of ending with the paper-scale note, matching AutoCAD 2021.

- **FIXED.** OFFSET Multiple: `Undo` now takes back the last offset and returns to `Select object to offset or [Exit/Undo] <Exit>:`, as AutoCAD 2021 does, instead of staying in the Multiple loop with the erased handle as the source where every later pick failed with `Cannot offset that object.`.

- **FIXED.** PEDIT Multiple: `Undo` after `Join` now brings the joined polylines back into the active editing set instead of dropping their handles permanently, so a following option such as `Width` (`5`) updates every restored polyline rather than only the surviving one (matching AutoCAD 2021).

- **FIXED.** STRETCH: a `Window` (or left-to-right implied window) box now moves the objects it encloses whole without stretching vertices of other objects selected by a `Crossing` box (a line `(0, 0)-(100, 0)` crossed at `(100, 0)` and a circle windowed at `(0, 5)` moved by `(10, 0)` now leaves the line at `(0, 0)-(110, 0)` as in AutoCAD 2021 instead of `(10, 0)-(110, 0)`), and an object hit by both a `Crossing` and a `Window` box keeps how it was first selected (`C` then `W` stretches; `W` then `C` moves whole); `STRETCH` now records its selection as `Previous` (so `MOVE` `P` finds the stretched objects); objects on locked layers are reported right after each pick or box's `N found` line with their joined count (`2 were on a locked layer.`) rather than one line per object after Enter; and `CPolygon` now selects with `CrossingPolygon` instead of the polygon's bounding box so `N found` excludes objects outside a concave polygon.

- **FIXED.** LENGTHEN `Total` -> `Angle` now requires an angle strictly between 0 and 360 degrees, refusing values outside `(0, 360)` (such as `-10`, `0`, `360`, or a positive turn when `ANGDIR=1`) with `Value must be greater than 0 and less than 360.` and asking `Specify total angle` again, as AutoCAD 2021 does.

- **FIXED.** XCLIP: a clip on a block whose base point is not (0, 0, 0) was drawn shifted by that base point from where AutoCAD 2021 draws it, and items too small to see were drawn outside the clip. The clip is now read by the whole placing of the block, base point included, as AutoCAD writes it: a block of base point (1000, 500) inserted at (5000, 2000) and clipped to the world (5020, 2020) to (5080, 2080) is shown there (OpenCAD2D put it at 6020 to 6080), and so is a drawing bound with -XREF Bind, whose block keeps the base point of the xref, and a clip made in a tilted system on such a block cuts the block where its prism meets it. XCLIP in OpenCAD2D now writes the same matrix AutoCAD does (the shift by -4000 and -1500 for that block, where it wrote -5000 and -2000). A clip OpenCAD2D wrote earlier on a block of non-zero base point has the old matrix, which AutoCAD draws shifted by the base point too, so such a drawing now shows the same shift in OpenCAD2D: re-clip it (XCLIP, Delete, then New boundary) to put the clip where it was meant. A clip on a block of base point (0, 0, 0), and the clip of an attached external reference, are as before. An item under half a pixel (a drawing zoomed far out) that the clip hides, outside a rectangle, a polygon or an inverted clip, is no longer drawn as a one-pixel dot on the canvas and in a rendered image, and a clipped item whose clip is off the view is skipped: a block of 100 000 lines clipped to 500 by 400, seen whole, draws in 6 to 7 ms where it took 172 to 189 ms (.NET Framework 4.8); an unclipped drawing of 100 000 lines draws in the same 111 to 125 ms. Brings in GeometryHelper 13.17.2. Tests: `XClipDisplayTests`, `XClipPrismTests`, `RenderTests`.

- **CHANGED.** Grips show faster when many objects are selected on a large drawing: with 100 000 objects selected (`SELECTALL`), finding the grips after a zoom, a pan or a change of selection takes 2.5 ms instead of 18.9 ms (16.8 ms instead of 209.8 ms with 1 000 000), on the canvas and in tiled model viewports; the grips and layout viewport tags shown are the same.

- **CHANGED.** Drawings with many dashed lines pan and zoom faster: a view of 100 000 dashed lines draws in 116.7 ms instead of 159.6 ms and allocates 1.0 MB instead of 14.0 MB; the picture is the same, plot-style linetypes included.

- **CHANGED.** Highlighting a large selection is faster: with 100 000 dashed lines selected the highlight draws in 51.9 ms instead of 175.9 ms; with 1 000 000 objects selected, finding what to highlight takes 43.4 ms instead of 105.7 ms zoomed to extents (7.6 MB instead of 46.1 MB) and 0.97 ms zoomed in 20 times; the highlight is the same.

- **CHANGED.** Panning and zooming with the grid on no longer allocates 7.3 MB a redraw at 1600 × 1200 (14.6 MB with grid limits or through a viewport); a grid redraw takes 2.2 ms instead of 3.1 ms (3.8 ms instead of 5.4 ms with limits), and the grid looks the same.

- **FIXED.** DIMLINEAR and DIMALIGNED `<select object>` now accept a segment of a light polyline (line or arc segment, such as a RECTANG side of 50 mm, tied directly to the picked segment's marker and ends rather than through a vertex snap), a circle (measuring its diameter of 20 mm along the chosen horizontal, vertical or rotated direction for DIMLINEAR and through the pick point for DIMALIGNED, tied as `Quadrant` at each end's angle) and an arc (measuring its chord ends, 10 mm horizontally for a quarter circle of radius 10), refusing unsupported objects with `Object selected is not a line, arc or circle.` and asking `Select object to dimension:` again, as AutoCAD 2021 does; they previously accepted only a LINE and exited.

- **FIXED.** ARRAYRECT, ARRAYPOLAR and ARRAYPATH (and ARRAY) no longer repeat `"or or"` in their `Base point` and `Tangent direction` prompts (`Specify base point or [Key point] <centroid>:`, `Specify base point or [Key point] <end of path curve>:`, `Specify first point of tangent direction vector or [Normal]:`), use `[EXpression]` at ARRAYPOLAR's `Angle between` prompt as AutoCAD 2021 does, and implement `Key point` (`Specify a key point on a source object as the base point:`, taking the nearest constraint point — end, middle or centre — on the picked source object and refusing picks off the source objects with `No valid constraint point found.`) and `Expression` (`Enter expression<default>:` / `Enter expression:`, evaluating arithmetic expressions and drawing parameters and refusing invalid syntax, out-of-range/non-integer counts with `Requires an integer between 1 an 32767, or option keyword.`, or disallowed zero values with AutoCAD 2021's messages) instead of silently ignoring them.

- **FIXED.** TEXT now accepts its justification keywords (`Left`, `Center`, `Right`, `Align`, `Middle`, `Fit`, `TL` to `BR`) directly at `Specify start point of text or [Justify/Style]:` and asks `Specify height <...>:` again after `Value must be positive and nonzero.` on a height of nought or less, as AutoCAD 2021 does; it previously refused `MC` there and ended the command on height 0.

- **FIXED.** -OVERKILL: the Ignore keywords `Ltype`, `ltScale` and `LWeight` now map to `CadOverkillIgnore.Linetype`, `LinetypeScale` and `Lineweight` (replacing the previous choice, as AutoCAD 2021 does) instead of leaving Ignore unchanged.

- **FIXED.** -PURGE `Regapps` and the `PURGE` dialog's Registered Applications category now find and delete registered applications (`APPID` records) that no extended data (group `1001`) in the drawing references across entities (including follower records such as `VERTEX` and `ATTRIB`), blocks, tables and `OBJECTS` (including layouts, dictionaries and xrecords), keeping `ACAD` and xref-dependent applications, and writing AutoCAD 2021's `Deleting registered application "...".` and `N registered application(s) deleted.` lines.

- **FIXED.** -LAYER `?` now prompts `Enter layer name(s) to list <*>:`, matches comma-separated wildcard patterns, and prints AutoCAD 2021's five-column layer table (`Layer name`, `State`, `Color`, `Linetype`, `Lineweight`) sorted alphabetically followed by `Current layer: "..."` (or `No matching layer names found.`), instead of reporting that `-LAYER ?` is not available. `LAYMRG ?` and `-COPYTOLAYER ?` now list in the same order.

- **FIXED.** Display: a `CadDocument.PrepareDisplay` cancelled while it draws a block, or after its last progress report, keeps nothing it drew: a drawing of 4 096 lines and an INSERT of a 5 000-line block, cancelled at 4 096, gave a `GetDisplay` of 4 096 items afterwards, and now gives all 9 096.

- **FIXED.** Display: the lists of the entities of the blocks drawn are no longer held after a display is made (19 MB at 50 000 blocks of 20 entities).

- **FIXED.** Closing the last drawing while in the Block Editor (`BEDIT`) now hides and unselects the contextual Block Editor tab (and any open Table Cell tab) on the start screen, detaches the Parameters Manager palette (`PARAMETERS`) so it no longer shows or edits the closed drawing, and refreshes the ribbon's colour, linetype and lineweight boxes.

- **FIXED.** Closing a drawing now clears cached references held by tiled model viewports (`CadTilesView`), Tool Palettes block previews (`ToolPalettesViewModel`), an abandoned Hatch origin pick (`Click to set new origin`), and the View tab's picked named view so the closed drawing can be collected immediately.

- **FIXED.** Remote: stopping the remote server (turning "Allow other programs to connect" off, or closing the app) no longer waits a full second for a wake-up connection to its listener when the machine is busy. `Stop` tried to connect once and waited up to 1000 ms for a pipe that the listener had not made yet or never would, so on a busy machine it took about 1000 ms every time (20 of 20 stops in the test); it now tries for 50 ms at a time while the listener is still there, and the same stops take 72 to 88 ms. The restart tests that allow `Stop` under a second no longer fail by chance.

- **FIXED.** MCP: `set_properties` with a blank or unknown `linetype` (`"   "`, `"NOPE"`) is now refused with the drawing's own message (`The drawing has no linetype ...`) in both file mode and attached mode — whether or not `lineweight`, `linetype_scale` or `transparency` is also given — instead of setting `ByLayer`, masking the refusal behind `No group of edits is open.`, or committing an invalid name, while `ByLayer` and `ByBlock` remain accepted on R12 DXF drawings whose `LTYPE` table omits them.

- **FIXED.** MCP: the tool descriptions of `open_drawing` and `new_drawing` now explain that when attached to a running OpenCAD2D, `open_drawing` opens in a new tab or the tab that already has the file, `new_drawing` opens a new tab, and `discard` is not used.

- **FIXED.** MCP: `set_draw_order` with `above` or `under` now compares `reference` against `handles` ignoring case, so a reference differing only in hex case is refused instead of failing `DRAWORDER` silently.

- **FIXED.** MCP: `describe_kinds` now lists every argument of every entity `add_*` tool (`LWPOLYLINE`, `DIMENSION`, `INSERT`, `MULTILEADER`, `ACAD_TABLE`, `ATTDEF`).

- **FIXED.** Core / MCP: `OpenCAD2D.Core` now registers `CodePagesEncodingProvider` once through its module initializer (`CadCodePages`), so every .NET 8 host and Core entry point — including `OpenCAD2D.Mcp.exe`, `CadDrawingFile.Open`, `CadDocument.Open(Stream)`, `CadDocument.Open(string)`, `CadFonts` and the Python wheel — reads and saves R2000-R2004 DXF and DWG drawings with non-UTF-8 `$DWGCODEPAGE` (such as `ANSI_949` Korean, `ANSI_1258` Vietnamese, `ANSI_936`, `ANSI_950` or `ANSI_932`) without mojibake (for example, `"도면"` previously came back as `"\u00B5\u00B5\u00B8\u00E9"` from `get_texts`).

- **FIXED.** Saving over a read-only drawing now refuses before writing a temporary file or touching the `.bak`, and any other failed save (such as a file held open by another program with `FileShare.Read`) restores the older `.bak` unchanged instead of overwriting it with the current drawing (while files held with delete or write sharing still save as before, and a copy-over that fails part way after changing the target keeps the staged copy of the previous file on disk and names it in the error).

- **FIXED.** PLINE: an arc segment whose end lies straight back along the way the polyline came (Close to a start behind the last vertex, a point there, or Direction pointing the other way from the chord) now says `*Invalid*` and asks the end again, as AutoCAD 2021 does; it wrote a bulge of 1.6E16, an arc of 360 degrees of a radius of 8E16 mm, which broke the extents, the display and the DXF. The Polygonal of VPCLIP and MVIEW and the draW boundary of HATCH share the code and ask the same (AutoCAD's own words there were not measured). A point off the way by less than the point tolerance counts as on it; one 1 mm off over 20 mm is still an arc.

- **FIXED.** U puts the last point (LASTPOINT) back at the vertex left in LINE, PLINE, the Polygonal of VPCLIP and MVIEW, the draW boundary of HATCH, 3DPOLY, MLINE, LEADER, WIPEOUT and the Polygonal of XCLIP, so `@5,0` after `0,0`, `10,0`, `10,20`, U in LINE or PLINE goes to (15, 0), not (15, 20) (measured in AutoCAD 2021 for LINE and PLINE; the others follow them). Enter at LINE's first point goes on from the end of the line or arc drawn last, as AutoCAD 2021 does, and asks `Length of line:` after an arc, leaving along the way the arc ended; it used to end the command. Not measured in AutoCAD: Enter at LINE after a PLINE (an arc segment asks the length here too), a point typed at `Length of line:` (a distance from the arc's end here), a negative length (draws backwards here) and a length of nought (a line of no length here). After U the next LINE goes on from the line left last, and from the line or arc drawn before the command where U took back every segment (a line of no length leaves nothing to go on from, so U brings back what stood before it).

- **FIXED.** MVIEW, VPORTS and -VPORTS worked through a viewport (MSPACE) test the layout, not the model space they work in: they write `Switching to Paper space.`, ask MVIEW's prompt on the paper and write `Switching to Model space.` into the same viewport where they end, as AutoCAD 2021 does; MVIEW refused with `** Command not allowed in Model Tab **` there, and VPORTS and -VPORTS asked the tiled-viewport options of the Model tab on a layout.

- **FIXED.** VPCLIP of a viewport on a locked layer says `The object is on a locked layer.` and `No object found.` and asks `Select viewport to clip:` again, as AutoCAD 2021 does; it clipped it, or deleted its clip.

- **FIXED.** CIRCLE Ttr touches the sides of a polyline (the four sides of a RECTANG, the line and arc segments of a PLINE) as it touches lines and arcs: in the corner of a RECTANG 50 by 30 it makes the circle of radius 5 about (5, 5). CIRCLE 3P with `_tan` before each pick takes the sides of a polyline the same way (`_tan` at (25, 0), (0, 15) and (25, 30) of that RECTANG makes the circle of radius 15 about (15, 15)); only a light polyline (LWPOLYLINE) is taken, not an old-style POLYLINE. Picked at a vertex it takes the side that arrives there (at the first vertex the one that leaves), and steps over a side of no length (a vertex given twice). The radius prompt of Ttr has no base point, as AutoCAD 2021's: a point typed or picked there asks `Specify second point:` and the distance between the two is the radius, and a radius of nought or less says `Value must be positive and nonzero.` and asks again, where it ended the command.

- **CHANGED.** CIRCLE Ttr no longer previews the circle at the cursor at its radius prompt. That follows from the prompt having no base point (a point there starts two points instead of giving the radius); AutoCAD 2021's own window was not checked for a preview.

- **FIXED.** Buttons and menu items bound to `DelegateCommand` that stayed grey after their state changed (UI-01): DesignCenter **Back**, **Forward** and **Up** after navigating (`ADCENTER`), Visibility States **New** (for a block with no states yet, as well as **Rename**, **Delete**, **Move Up**, **Move Down** and **Set Current** on name, selection or order changes, `BVSTATE`), MTEXT Paragraph **Add**, **Modify** and **Remove** (`Paragraph` dialog), External References toolbar and **Change Path** menu items (`XREF`/`ER`), Parametric **Geometric** settings launcher, Home **Properties** launcher, Parameters Manager **New User Parameter** and **Delete** (`PARAMETERS`), and Modify Table Style **Format** (`…` button) now raise `CanExecuteChanged` directly when their state changes instead of calling `CommandManager.InvalidateRequerySuggested()` or leaving commands unraised. `ParametersPaletteViewModel` also ignores **New** when no document is set.

- **FIXED.** Selection: `ALL` at `Select objects:` (for example `ERASE ALL`) now leaves out objects on frozen layers (as AutoCAD 2021 does) and on layers frozen in the active viewport; objects on layers turned off or hidden with `HIDEOBJECTS`/`ISOLATEOBJECTS` are still taken, objects on locked layers are found then left out with `"N was/were on a locked layer."`, and `(ssget "X")` is unchanged. `SELECTALL` (Ctrl+A) now also leaves out layers frozen in the active viewport.

- **FIXED.** Transparent commands and AutoLISP at a prompt: every transparent command and every AutoLISP form typed at a command prompt (such as `(ssget)` during `MOVE`) now saves and restores the outer command's gathered selection (including its selection undo steps), clearing the gathering at the first selection or entity prompt rather than leaking or emptying the outer command's set; `'ZOOM` `Object` invoked transparently now answers `** Requires a regen, cannot be transparent.` without zooming and resumes the outer command, as AutoCAD 2021 does.

- **FIXED.** MCP: `add_*` tools (`add_line`, `add_circle`, `add_polyline`, `add_arc`, `add_text`, `add_mtext`, `add_hatch`, `add_insert`, the five `add_*_dim` tools, `add_rectangle`, `add_polygon`, `add_ellipse`, `add_spline`, `add_point`, `add_donut`, `add_xline`, `add_ray`, `add_leader`, `add_attribute_definition`, and `hatchFromHandles` when attached to an app) now draw on the drawing's current layer (`CLAYER`, set by `set_current_layer` or `set_variable`) when `layer` is left out, instead of always landing on layer `"0"`. Explicit `layer` arguments (including explicit `"0"` while another layer is current) are preserved, and colour and linetype remain `BYLAYER` when left out as the tool descriptions promise.

- **CHANGED.** Core / Remote: `CadMake.Run(document, "hatchFromHandles", args)` (and the Remote `make` kind `hatchFromHandles`) with no `layer` now places the hatch on the drawing's current layer (`CLAYER`) for any caller, where it previously used `"0"`.

- **CHANGED.** The Intersection object snap no longer crosses every pair of the curves under the cursor, only those whose boxes meet; it gives the same point, kind and handle as before. One mouse move under a command that asks a point, on the 10-sheet view of a drawing of ten clipped external-reference sheets, took 132 to 172 ms and now takes 2.6 to 3.4 ms (the worst move fell from about 1 s to under 30 ms, and the memory it allocated from about 700 MB to 2 MB).

- **CHANGED.** MOVE, COPY, ROTATE and the other commands that drag a copy of the objects find those objects' outlines through the drawing's pick index (once the canvas has drawn them selected or under the cursor) instead of going over every item of the drawing: the drag of 5 lines in a drawing of 2 450 000 items (ten clipped XREFs of 240 000 items each) starts in 0.1 ms, where it took 55 ms. Where the index is not there yet it goes over the list as before, so that a drag never pays for making it. The drag of a clipped XREF no longer outlines what the clip leaves out entirely, as the canvas draws none of it: one XREF of 240 000 items clipped to a window of a thousandth of its area is dragged as 268 637 outlines instead of 1 144 923 (an outline is one line, polyline, arc or ring of a fill, one for each segment of a hatch, counted with arcs flattened to 0.01 mm; at another zoom the counts differ a little, by the texts drawn as letters or boxes), made in 110 to 175 ms and 127 MB instead of 205 to 260 ms and 236 MB. An item the clip cuts through is still dragged whole.

- **CHANGED.** A drag (MOVE, COPY, ROTATE, SCALE, MIRROR, INSERT and command previews) now draws only the part of the copy in view, in groups of about 256 outlines that lie near one another (fewer for drags under about 65 000 outlines; the rings of a letter stay in one group); nothing in view is dropped, and edges where lines of the same colour overlap across groups may look slightly stronger. Drawing in groups of about 256 cuts one clipped XREF of 268 637 outlines (1600 × 900, software renderer) with the whole clip in view from 32.6 s a move to 846 ms; culling what lies off screen cuts it further to 383 ms zoomed 5×, 171 ms zoomed 10× and 25.5 ms dragged off screen (against 24.6 ms idle), and cuts 15 000 off-screen polylines with 10 visible lines from 2.83 s to 8.9 ms.

## 2.4.0 (2026-12-03)

- **FIXED.** `NEW`, `QNEW`, `RIBBON` and `RIBBONCLOSE` typed with AutoCAD's leading `_` (international) and `.` (built-in) prefixes (such as `_NEW`, `.QNEW`, `_.NEW`, `._NEW`, `_RIBBON` and `_RIBBONCLOSE`) now run with no drawing open instead of printing `No drawing is open: Ctrl+O opens a DXF.`, matching the other zero-document commands and AutoCAD 2021 while keeping the typed prefix in the echoed `Command:` line.

- **FIXED.** AutoLISP: `entmod` of a `LAYER` record named or renamed `Defpoints` (any case) whose plot flag `290` would be on now returns
  `nil` and changes nothing, as AutoCAD 2021; it set the flag, giving a drawing AutoCAD refuses.

- **FIXED.** Layer `Defpoints` (any case) is never plotted (GeometryHelper at e4895598): `add_layer "Defpoints"`, the Layer Properties
  Manager, `-LAYER Plot`, and a DXF or DWG saved from a drawing whose `Defpoints` had plotting on now produce a file AutoCAD 2021 opens
  (it discarded such a DXF with `"Invalid AcDbLayerTableRecord plot flag for DEFPOINTS layer"`).

- **NEW.** Remote: undo, redo and groups of undo steps without typing. `drawing.Undo(count)`, `Redo()`, `BeginUndoGroup()` and
  `EndUndoGroup()` (the requests `undo`, `redo` and `undoGroup`, announced as the features of those names) use the app's undo list as
  U, REDO and `UNDO BEgin` and `End` do and write nothing on its command line or in its history; `Undo` and `Redo` answer a
  `CadRemoteUndoResult` (`Done`, and the `Name` of the steps) from the drawing's own answer, so a redo with nothing taken back says
  `Done` is false. While the user has a command running they are refused, naming it (`The app is busy with a command of the user: LINE. ...`),
  and nothing is cancelled or typed; `EndUndoGroup` is never refused, so a group is always closed. `drawing.Offset(curve, through,
  eraseSource)` is OFFSET with its Through and Erase options (the `offset` operation of `commit` takes `through` and `eraseSource`,
  announced as `offsetThrough`; an app without the word is refused with a sentence that says to update it, before anything is sent),
  made without typing: the user's remembered OFFSET settings are not touched. In the core, `CadEdits.OffsetBy(CadCommandSession,
  DxfCurve, double?, GeoPoint2, bool)` plans it (no distance is through the point). An `Undo` that found no step to take tells the
  end of the list as U does, so a U the user types next says `Nothing to undo`.

- **FIXED.** MCP, attached to an app: `undo`, `redo`, `run_plan` (and every tool that groups its steps, as `create_layout` does) and
  `offset` no longer type `U`, `REDO`, `UNDO BEgin`, `UNDO End` and `OFFSET` on the user's command line. They filled the history
  (14 to 20 lines for one `offset`, 6 for a three-step plan, 2 for each undo, 3 for each redo), and their words could land in a
  command of the user's. On a 58 MB drawing with a million entities (headless app, 12 GB heap) the first `offset` took 12.2 s and now
  takes 0.95 s, the second 1.6 s and now 1.8 s, with 0 lines written; undo and redo take 1.3 to 2.5 s as before. Where the user has a
  command running, these tools and every tool that still types are refused in one sentence that names the command.
  Against an app of an older version they type as before.

- **FIXED.** MCP, attached: `redo` could say `The step was done again.` when nothing was done (and `undo` that a step was taken back
  when U said `Nothing to undo`). The tool read the command line's words for the answer, and an app short of memory writes `*Error*
  Exception of type 'System.OutOfMemoryException' was thrown.` there, which counted as a step done: on the 58 MB drawing under an
  8 GB heap cap the app's undo and redo of a three-circle plan left the circles as they were and said they were done. An app of this
  version is asked by its own operation, whose answer is whether the step was done, and an out-of-memory failure is the tool's error;
  for an older app the error line is told as the error, and `Nothing to undo` is no step.

- **FIXED.** MCP: `trim` and `extend` work with `TRIMEXTENDMODE` 0 (Standard), where the command asks its edges first and the tool's first
  pick point was taken as an edge: they answer that prompt with the edges given, or with Enter (every object), as AutoCAD 2021 does.

- **FIXED.** Moving, recolouring or otherwise editing an INSERT of a large drawing no longer re-reads the whole BLOCKS section: after the
  first INSERT edit of a session the save for undo takes under a second where it took 3 to 7 s on a drawing of 50 000 blocks
  (GeometryHelper at 04b967a2). The first INSERT edit after opening, undo or redo, and an edit of a layer, still read the blocks once.

- **FIXED.** MCP, attached to an app: `add_hatch` given `handles` no longer asks the app for every entity of the layout with every
  block they insert (a minute, then an out-of-memory answer or a message over the pipe's 512 MiB, on a drawing of 10 699 model
  entities and 50 951 blocks). The app makes the hatch itself from those objects alone, through the new `make` kind
  `hatchFromHandles` (announced as the feature `hatchFromHandles`; arguments `handles`, `layout`, `pattern`, `scale`, `angle`,
  `layer`, `color`, `linetype`), in one undo step, and answers the handle of the hatch. The reading of the outlines (closed
  polylines, circles and ellipses, and lines, arcs, open polylines and elliptic arcs joined end to end) moved from the MCP
  server into the core, so the hatch is the one the server makes from a file. A hatch that also has corners or a circle reads only the
  objects of the handles and asks the app which are in the layout, a page of 500 at a time; an app of an older version is worked as
  before.

- **CHANGED.** MCP: `list_layers` and `list_blocks` answer a page, not a bare list: `{total, page, pageSize, pages, layers: [...]}` and
  `{..., blocks: [...]}`, 500 rows a page unless `page_size` (1 to 500) says fewer, and take `page`, `filter` (an AutoCAD wild-card
  pattern on the name, either case: `1F*`) and `sort` (`name`, or `entities` for blocks: the most first, equal counts by name). An
  agent that read the list itself reads `layers` or `blocks`, and a plan that named `$ll[0].name` names `$ll.layers[0].name`. On a
  drawing of 40 670 blocks `list_blocks` was a 3.5 MB reply; a page of 50 is about 4 KB, with `total` giving the 40 670.

- **FIXED.** `RECOVER`, `DRAWINGRECOVERY`, `NEWSHEETSET` and `OPENSHEETSET` now work with no drawing open, both typed on the command line and from the application menu (Drawing Utilities › Recover and Open the Drawing Recovery Manager, New › Sheet Set, Open › Sheet Set, and Manage › Cleanup › Recover), matching AutoCAD 2021: `RECOVER` opens Select File and opens the recovered drawing as the first document, `DRAWINGRECOVERY` shows the Drawing Recovery Manager palette, `NEWSHEETSET` runs the Create Sheet Set wizard, and `OPENSHEETSET` opens the chosen `.dst` in the Sheet Set Manager. With a drawing open, a drawing `RECOVER` opens is now handed to plugins (`CadWorkspaceExtension.DocumentOpened`) and noted at the top of Recent Documents, as one opened with OPEN is.

- **NEW.** Remote: entities are found, counted, grouped and paged in the app. `drawing.Find(request)` (the request `find`, announced as
  the feature `find`) takes a `CadRemoteFindRequest`: the filters of the MCP query tools (`Kinds`, `Layers`, `Colors`, `Linetypes`, a `Box`,
  `Handles`, `Like` with `Match`), `Rows` as `entities`, `texts` or `dimensions` (with `Styles`, `Contains`, `Types`), `GroupBy` kind,
  layer, block or color, `Measure` length or area, and a page (`Skip`, `Take` up to 500) with the page's objects (the blocks of an
  INSERT left out) and boxes if asked; it answers a `CadRemoteFindResult` with the number of rows that passed, the groups in order of key,
  the page and the extents of the layout. The answer is as long for a drawing of 4 000 blocks as for one of 2 000. The rules are in the
  new `CadEntityQuery`, which the MCP server's file backend runs too. `drawing.GetBounds(layout, skip, take)` reads one page of the
  boxes of a layout, with `CadRemoteBounds.Total`; an older app that sends every row has the page cut by the call.

- **FIXED.** MCP, attached to an app: `info`, `count_entities`, `aggregate`, `query_entities`, `get_texts`, `get_dimensions`, `select`,
  `select_similar`, the counts of `snapshot`, `reset` and `timings` and the `bounds` page no longer ask the app for every entity of the
  layout with every block they insert. On a drawing with about 10 000 entities in model space and nearly a million in its blocks they
  failed after a minute with an out-of-memory answer (`bounds` page 5 took 15 seconds); they now answer in 10 to 190 milliseconds with
  a reply of 834 to 3 258 bytes for a page of 5, once the app has drawn the layout (the first call that needs the boxes builds the
  display list: 12 seconds on a headless app, done already by the app's window), and the app's window is not held while they do.
  Against an app of an older version they work as before, by the same rules.

- **FIXED.** Text Style (`STYLE`, Home › Annotation slide-out and Annotate › Text launcher), Dimension Style (`DIMSTYLE`, Home › Annotation slide-out and Annotate › Dimensions launcher), Point Style (`PTYPE`, Home › Utilities slide-out), Set Base Point (`BASE`, Home › Block and Insert › Block Definition slide-outs) and Match Properties (`MATCHPROP`, Home › Properties) now run transparently while a command waits at a non-text prompt (resuming the running command with its prompt and gathered selection intact), and start their command normally when idle, matching AutoCAD 2021's macros.

- **FIXED.** `'UNITS` typed during a running command and Application menu › Drawing Utilities › Units now open the Drawing Units dialog over the running command when a window is attached and resume the command afterwards, while scripts, AutoLISP, program calls (Remote, MCP, tools) and hosts with no Units dialog keep `-UNITS`'s typed prompts.

- **FIXED.** If Windows ends the session (logoff, shutdown or restart) — or the app or a drawing being published is closed programmatically — while a sheet set publish to PDF is running, OpenCAD2D now asks (after any "Save changes?" prompt) whether to wait for the publish to finish, cancel it, or keep open, instead of closing mid-publish. New public members: `CadPublishExitChoice`, `CadPublishInProgress`, `MainViewModel.AskPublishInProgress`, `CadQuestionWindow.AskPublishInProgress` and `CadQuestionWindow.ForPublishInProgress`.

- **FIXED.** When `settings.json` could not be opened at startup (for example held by another program) and `GlobalSettings.Save` leaves the file alone so defaults do not overwrite it, the app now tells the user once per session on the command line that the settings were not saved instead of skipping silently. New public members: `GlobalSettings.UnreadPath`, `GlobalSettings.LastSaveSkipped` and `GlobalSettings.SaveSkipped`.

- **FIXED.** A layer added draws nothing again: the Layer manager's New, the MCP `add_layer` and a `commit` that adds a layer keep
  every display list, the display builder and the handle index, where each dropped them and the next redraw read model space
  whole. On a 58 MB drawing of 10 699 model entities and 50 951 blocks the redraw after `add_layer` took 7.8 to 10.2 s and
  5.7 GB of allocation, and takes 0.02 s. An entity put on the new layer in the same commit is drawn as the layer says
  (colour, off); where a list was drawn from an entity that already named a layer of that name, which the table had no record
  of, every space is drawn again as before. A layer's colour, on/off, freeze and plot changes still draw what they change.

- **FIXED.** An edit keeps the drawing for undo into a buffer made as long as the last one was and a thirty-second more, where
  it grew by doubling and copied the 800 MB text of the drawing above at each doubling: `add_line` on that drawing takes 0.10
  to 0.14 s on the UI thread where it took 0.17 to 0.32 s, `add_rectangle` 0.21 s where it took 0.31 to 0.41 s. The bytes kept
  are the same.

- **FIXED.** The work an edit leaves behind on a large drawing (more than 256 MB as DXF text; the 58 MB DWG of 10 699 model entities
  and 50 951 blocks is 801 MB) is bounded: the state kept for undo is packed one at a time in the whole process, on a quarter
  of the processors at below-normal priority, and the drawing read ahead for the next undo is read at below-normal priority; no
  redo is read ahead; and each state is saved into the buffer an earlier state was packed from (let go of 30 s after the last
  state was packed, and not used for a drawing that shrank to less than half of it). Ten `add_line` in a row on that drawing,
  on the same build with and without the one-at-a-time rule, ran 86 threads (66 above idle), 33.7 CPU-seconds and settled
  after 18 s, and run 28 threads (5 above idle), 13.1 CPU-seconds and settle after 9 s. A plain `add_line` allocated 1.9 to 3.7
  GB in the runs before this change and allocates 2.9 GB in the runs after it; the buffer reused is 0.8 GB of that, measured in
  a run with no undo read-ahead, where an edit allocated 1.0 GB with a new buffer and 0.22 GB with the one reused. The undo after an edit still
  takes 0.01 s once its drawing is read; a redo reads its drawing when asked, 1.2 to 4 s on that drawing (it was 0.00 s once the
  readings were done, and 1 to 3.6 s straight after an undo). A drawing of 1 000 000 entities (77 MB as text) is below the size
  and is as before.

- **CHANGED.** The undo list holds at most 1 GB of drawings, each counted as an eighth of its text (what packing makes of the 801 MB
  text above: about 100 MB), so that where the list is cut does not depend on which states are packed yet: past it the oldest steps are
  let go of, about ten edits of that drawing, about eight hundred of one of 10 MB as text, the step just made and a group of
  steps never cut in two. `U` then says "Everything has been undone" at the beginning of what is left, and "Nothing to undo"
  after it, as UNDO Control One does; UNDO Mark and Back marks below the cut are forgotten. A long session no longer keeps every
  step: before, 100 edits of that drawing held 10 GB of undo states.

- **FIXED.** The boxes of the entities of a space (MCP `bounds`, `CadSpatial.Bounds`) are made from the display list without
  the leaves and the R-tree, which only the overlap and free-space queries read and which are made when one asks: the
  `bounds` after an edit of the drawing above takes 0.10 to 0.17 s where it took 0.30 to 0.67 s (the R-tree was 60 percent
  of the index). The answers are the same, byte for byte.

- **FIXED.** The picture of an OLE frame is read out of the frame once, where it was read again for every INSERT of a block that
  holds the frame and by every display builder: the first display of the drawing above takes 9.1 to 10.1 s where it took 11.3
  to 13.1 s, and a whole redraw after a layer's colour changed no longer reads them again.

- **NEW.** MCP `render_png` and `export_svg` take `plot_preview` (default false, the picture as before) and `plot_style`: the picture
  of what a plot draws, with no layer whose plot is off and no viewport frame on one, the plot style table of the page setup (or
  `plot_style`: `monochrome.ctb`, `grayscale.ctb`, another table, `none`) and white paper. A sheet whose viewport frames are on
  Defpoints shows the frames by default and not with `plot_preview`, and a preview with `monochrome.ctb` has no coloured pixel.
  New public members: `CadRenderOptions.PlotPreview` and `CadRenderOptions.PlotStyle`.

- **FIXED.** A plot leaves out what a layer's Plot flag leaves out, as AutoCAD 2021's does (probed with accoreconsole and -PLOT to a
  PDF): PLOT, EXPORTPDF, PUBLISH and the MCP `plot_pdf` drew the line of a layer set to plot nothing, and a grey frame round every
  viewport placed on such a layer. An INSERT on a layer whose Plot is off plots nothing of its block, the entities of the block on
  a plottable layer too (a block of three lines on layers 0, PL and NP inserted on NP: none plotted; inserted on PL: those on 0 and
  PL, not the one on NP); Defpoints never plots, whatever its flag (AutoCAD refuses a drawing that gives it one of on); a layer of
  an external reference is read from the reference's own drawing where the drawing showing it has no record of it. A viewport on
  such a layer still shows its model space, only its frame is left out (new public member `DisplayViewport2.IsFrameNotPlotted`).

- **NEW.** MCP `edit_viewport(handle, frame=, center=, scale=, freeze_layers=, thaw_layers=, locked=, layout=)` changes a viewport
  of a layout in place, in one undo step, where the only way was to erase the viewport and add it again. A `frame` stretches it as
  the grips and AutoCAD's STRETCH do: the scale kept and the model standing still on the sheet, so that trimming the right edge
  of a viewport 200 wide at 1:10 from 210 to 190 leaves model x 500 at sheet x 110 and stops the neighbour showing; `center` and
  `scale` given in the same call win. A locked viewport keeps its view (`center` and `scale` are refused unless `locked` is false
  in the same call) while its frame and layers may change, as AutoCAD 2021 lets a locked viewport be stretched with its scale kept
  (the app's own grips refuse a locked viewport). Refused with `--read-only`.

- **NEW.** MCP `plot_pdf` and `publish_pdf` take `plot_style`: `monochrome.ctb`, `grayscale.ctb`, another table of the drawing's
  plot style folder, or `none`, for that output only (the page setups and the drawing are not changed, nothing to undo,
  lineweights kept). A drawing with a red layer (colour 1) and a line of a direct colour 3 plotted with `monochrome.ctb` has
  every stroke black, with `grayscale.ctb` greys of 76 and 150 out of 255, where a black and white set took `set_layer` to
  every layer and still missed the direct colours. `publish_pdf` takes it for the whole call and for a sheet of its own; a
  name the drawing has not is refused with the names there are. New public member: the overload of `CadPlot.WritePdf` with
  `plotStyle`.

- **FIXED.** Ribbon buttons that AutoCAD 2021 runs transparently no longer cancel the running command: View › Navigate (Extents, Window, Previous, Pan, Zoom In, Zoom Out) now run transparently inside the active command (or answer ZOOM's own prompt; Window, Previous, Zoom In and Zoom Out still end a text prompt such as TEXT's "Enter text:"), Quick Calculator, Tool Palettes and Design Center run transparently (`'QUICKCALC`, `'TOOLPALETTES`, `'ADCENTER`) while a command waits (toggling directly at a text prompt and running their normal command when idle), and View › Palettes › External References toggles without cancelling outside the Block Editor (refused inside the Block Editor).

- **FIXED.** `IMAGEFRAME`, `XCLIPFRAME` and `WIPEOUTFRAME` now update live in the System Variables window when set with no prompt (through `Editor.SetVariable`, as Remote, MCP and plugins set them); the window kept the old value until another refresh, as their edits record a table change. Typed, by command and by undo they already updated.

- **FIXED.** Angle and point system variables (`ANGBASE`, `SNAPANG`, `INSBASE`, `LIMMIN`, `LIMMAX`, `SNAPBASE`, `SNAPUNIT`, `GRIDUNIT`, and others) now fill the System Variables value box with full round-trip precision while keeping SETVAR's rounded text in the list column, so editing one coordinate or angle part no longer rounds the untouched parts.

- **FIXED.** Ctrl+C, Ctrl+X and Ctrl+V in the MTEXT editor and Ctrl+C in the System Variables window now tell the user "The clipboard is in use by another program: try again." (on the command line and in the System Variables status line, respectively) when another program keeps the Windows clipboard, and a failed Ctrl+X in the MTEXT editor keeps the selected text instead of deleting it.

- **FIXED.** `MLINE` cancelled before making a multiline (Esc at the start or next-point prompt, or Enter after one point) in a drawing with no multiline style leaves the drawing unchanged and adds no undo step, and a finished `MLINE` adds `STANDARD` and the multiline in one undo step; it added `STANDARD` at the start of the command.

- **FIXED.** `MLSTYLE` cancelled or closed with no change (Cancel or unchanged OK in the Multiline Style dialog, or Esc or `<exit>` in typed `MLSTYLE`) in a drawing with no multiline style leaves the drawing unchanged and adds no undo step; it added `STANDARD` before showing the dialog or prompt.

- **FIXED.** AutoLISP `entmod` of a linear, aligned, radius, diameter or jogged radius `DIMENSION` to a zero measurement (`14` equal to `13`, or chord point `15` on the centre `10`) returns the list, writes `0.0` to group `42` and draws the dimension reading `0` (`R0`, `%%c0`), as AutoCAD 2021 does; it gave `nil` and restored the old groups. An associative radius or diameter dimension put on its centre is let go of its circle so that it keeps reading 0 (AutoCAD 2021 keeps it tied); a SCALE of such a dimension alone, or an `entmod` to another radius, leaves it tied and fitted back to its circle, as before.

- **FIXED.** AutoLISP `entmod` of a `DIMENSION` that shares its `*D` picture block with another dimension no longer leaves an empty orphan `*D` block in the block table when the edit is refused, and gives the edited dimension a populated `*D` block of its own without overwriting the shared picture when the edit succeeds.

- **FIXED.** MOVE, COPY, ROTATE, SCALE, MIRROR, ALIGN, ARRAY, the Move, Rotate, Scale and Mirror modes of a grip and
  the block INSERT drag texts as their words, as AutoCAD 2021 does: a TEXT or an attribute in a SHX font as its
  strokes, one in a TrueType font as its filled letters, an MTEXT with each run in its own colour, and the words of a
  dimension or a table the same. They dragged a text as the rectangle of its box. A text under 5 pixels high on the
  screen (a text 2.5 high in a block inserted at 100 is 250 high) is still dragged as its box, and so are the smaller
  texts of objects that hold more than 1 500 outlines of letters (about 90 texts of a dozen letters): the biggest get
  the letters first, so that the drag keeps up with the cursor. Texts laid over one another stay filled, and a block
  far from the origin is no longer collapsed, nor does a drag drift off the cursor when the view is panned. The copies
  are now made into geometry once and each move of the cursor draws that under the move, a line still one pixel wide
  however far it is scaled.

- **NEW.** HELP and F1, as AutoCAD 2021's: HELP opens the guide in the browser, at the index of
  `https://nguyenthanguth.github.io/opencad2d/guides/presenter/`, and F1 does the same. While a command runs, F1 and the
  transparent `'HELP` open the page that tells about that command, and the command goes on with its prompt as it was: with
  MATCHPROP running F1 opens `editing.html#matchprop`, with LINE waiting at `Specify next point or [Undo]:` it opens the
  table of the commands and the prompt is the same after. F1 works at a prompt for text too. A command the guides have no page
  for opens the index. The page of each command comes from the guides, not from a list kept by hand: the first heading of
  `editing.md`, `plot.md`, `sheet-sets.md` or `sheet-sets-dialogs.md` that names the command (40 of the 397 commands have a
  heading of their own, 326 open the table of the commands and 31, HELP among them, the index), and a test fails when a
  heading is renamed. HELP is the 397th command, and F1 the 26th default key; a settings file
  that lists the default keys it has seen gets F1 once, if no key of its own is bound to HELP.

- **NEW.** Remote: the app lists what it can do. The `hello` answer carries `features`, one word for each ability added since
  the first words of the protocol, and `CadApplication.Features` gives them as a read-only list of words, empty for an app of an
  older version that sends none. A program or the MCP server that wants a newer operation looks for its word and uses the older
  requests where it is not there; the protocol stays at version 1, so an old client and a new app, or a new client and an old app,
  go on working for what they share. The words so far are `objectsShallow` and `block` (below) and `ignoreSelection` (the flag of
  the `command` request below); the operations that follow add theirs. The MCP server keeps the list on its session.

- **NEW.** Remote: objects and blocks are read without the blocks they place. `drawing.GetObjectsByHandle(handles)` (the request
  `objectsShallow`, 500 handles to a request, the call asks as many as the handles need) reads objects by handle with each named
  block an INSERT places held to its attribute definitions, and reads a viewport as any other object; the answer for one INSERT is
  6 724 bytes whether its block holds 20 lines, 2 000 or 20 000, where `GetObject` answered 9 085, 254 467 and 2 540 635. Still
  carried whole: an anonymous block an INSERT places (the `*U` of an associative array or a dynamic block) and a dynamic block's
  definition, so that a dynamic INSERT written back stays dynamic, with the named blocks they insert held to their attribute
  definitions in turn (an array of an INSERT of a block of 2 000 lines is as long as one of 20), and more than 100 000 objects in them
  refuse the read; what other objects bring (a multileader's or a table's blocks, a dimension's arrowheads) comes as always. An INSERT read
  this way goes back only into a drawing that has its block: a commit that puts it into one that has not is refused in words, with
  nothing applied (read it with `GetObject`, which brings the whole block). `drawing.GetBlock(name, skip, take)` (the request
  `block`) reads a block a page of up to 500 entities at a time, with all its attribute definitions and the number of the others in
  `CadRemoteBlockPage.Total`. The edit request `commit` takes a `shallow` member that leaves the blocks out of the objects it
  answers with, which the MCP server sets, and `stubs`, the blocks the client read as attribute definitions alone. The app announces
  the words `objectsShallow` and `block` in `Features`.

- **FIXED.** MCP, attached to an app: `get_entity`, `list_properties`, `get_attributes`, `move`, `rotate`, `scale` and
  `set_properties` of an INSERT, and the answer of an edit, no longer carry the whole definition of its block and of the blocks it
  inserts, so a drawing whose INSERTs place large nested blocks no longer fails with an out-of-memory answer or one over the
  channel's 512 MiB; a viewport is read by its handle and no longer by a copy of the whole database; `get_block` reads one page of
  500 from the app, and `get_attributes`, `insert_block_with_attributes` and `define_block` read the one block they name, no longer
  every block of the drawing with its objects. Against an app of an older version the tools read as before, and where that fails
  for the size of the answer they say that the app is older than the server and to update OpenCAD2D.

- **NEW.** Remote: the app draws, plots and copies its own drawing for a program outside it, so the drawing no longer has to
  cross the pipe for it. `CadRemoteDocument` gains `RenderPng`, `ExportSvg`, `PlotPdf`, `PublishPdf`, `SaveCopy`, `Audit`,
  `Timings` and `ExportToFile`, announced as the features `renderPng`, `exportSvg`, `plotPdf`, `publishPdf`, `saveCopy`, `audit`,
  `timings` and `exportPath` (the requests of the same names, and `path` on `export`). `PlotStyle` on the plot requests and `PlotPreview` and `PlotStyle` on the picture request carry the MCP `plot_style` and `plot_preview` to the app (the feature `plotStyle`), which finds a table name in its own plot style folder and refuses one it has not. The drawing is read as it stands, the changes
  not saved included, and nothing in it changes: no undo step, not modified, the file never written. A host with a window (the app, the
  test server) draws through the new `ICadRemoteOutput`, and a host that leaves it out refuses a picture, an SVG or a plot with
  "This OpenCAD2D cannot draw from outside". The pictures are made by one new class, `CadOutputJobs`, which the MCP server uses
  for a drawing file too, so the app's picture of a 200 by 100 mm plate and the file's are the same pixels. `export` with a `path` writes the text to a
  `.json` file in the app, and the answer is the path and the bytes. A request that writes a file refuses the file of the drawing, in any
  spelling of its name (a short 8.3 name too), and the file of another drawing open in the app.

- **CHANGED.** Remote: an `export` with no `path` answers a text of 64 MiB or less, counted in UTF-8 bytes; over that it is refused in
  words that name `path` (and `export_to_file` for the MCP server), where it was sent whatever its size up to the 512 MiB of the pipe.
  A reply with a picture is held to 64 MiB too.

- **FIXED.** `audit` of a drawing no longer erases an entity: `DxfDatabase.Audit(false)` of GeometryHelper erased an entity with a
  coordinate that is not a number (`NaN`) from the drawing it audited, with no undo step, though it fixes nothing. It does so only with
  fix true now (GeometryHelper `0642bbec`), so the MCP `audit` and the Remote `Audit()`, which check the app's own drawing, leave it as it is.

- **NEW.** MCP: `render_png`, `plot_pdf`, `publish_pdf`, `export_svg`, `save_as`, `dump_drawing`, `compare_drawings`, `audit`,
  `export_to_file` and the `render` and `regen` of `timings` work on the app's own drawing and send no copy of it, where they asked the
  app for the whole drawing before (the `database` request, 765 to 892 MB on the 55 MB DWG of the large-drawing report, over what the
  pipe takes). On that drawing, attached to an app with no window, `render_png` at 800 pixels answers in 9.9 s the first time
  (the model's display is built then; the file backend takes 10.1 s) and in 0.3 s after, `export_svg` in 4.2 s, `audit` in 3.3 s,
  `dump_drawing` of an 801 MB DXF in 1.7 s; `render_png` failed with an out-of-memory error at an 8 GB cap before. An app of an older
  version, or a host that cannot draw, is asked for the copy as before, and a copy too large for the pipe now ends with "This app is
  older than the MCP server: update OpenCAD2D to use this tool on a large drawing." The app's window does not answer for as long as the
  app takes to draw. `timings` in an app times `regen` and `render` in the app, the request and the picture not in the time.

- **FIXED.** MCP: `copy` works on a drawing attached to the app, where it failed with `The command did not take the objects.
  The command line said: Command: COPY | 1 found | ...` whether it was given one handle or three. The typed COPY took the object the
  user had selected in the app (PICKFIRST) as its objects, waited at the base point and refused the handles; with `COPYMODE` 1 it
  also ended before its last Enter. `copy` no longer types COPY: it makes the copies with the drawing's own edit, one undo step for
  all the displacements, writes nothing on the command line, leaves the user's selection selected, and gives the handles of the
  copies (those of the first displacement first). `COPYMODE` does not apply to it; the tool says so. It is the same on a file.
  The tools whose command takes the objects selected before it (`mirror`, `explode`, `join`, `stretch`, `trim` and `extend` in
  Standard mode, the arrays, `set_draw_order`) had the same fault with something selected in the app: `stretch` moved the user's
  object whole and ended before its window, `trim` and `extend` took it as the cutting or boundary edges. Every command a tool types
  now starts with no selection implied and leaves the selection as it was. With an app of an older version, which cannot be asked
  that, those tools refuse while something is selected (`Deselect the objects selected in the app (Esc), or update the app.`);
  `offset`, `fillet`, `chamfer`, `break_at` and `lengthen` never took the selection and are typed as before. `copy` also works
  on a viewport and on an object of a layout that is not the one shown.

- **NEW.** Remote: `drawing.Copy(objects, displacements)` copies objects once for each displacement in one commit (one undo step,
  `REMOTE`) and gives the copies, those of the first displacement first. The `command` request takes `ignoreSelection: true`, which
  starts the command typed with none of the user's selection implied and leaves that selection as it was; the app announces it as
  the feature `ignoreSelection`.

- **FIXED.** A copy while another program holds the Windows clipboard says so, where it used to be given up without a word
  (CUTCLIP even erased the objects). Copy in the text window (F2), Copy and Copy History of the command line menu, Copy Full File Path and Copy Hyperlink of the shortcut menus, Copy
  MCP Config (MCPCONFIG) and Copy of the character map try again 5 times, 20 ms apart (under a quarter of a second), and where the
  clipboard stays in use write "The clipboard is in use by another program: try again." on the command line (the character map
  in its own message line) and copy nothing; MCPCONFIG no longer says "MCP config copied" then, and the character map no longer
  says "Copied". CUTCLIP and COPYCLIP, which went on to erase the objects after a copy the clipboard had refused, now stop with
  "The objects could not be copied to the Clipboard: The clipboard is in use by another program: try again." and keep them.

- **NEW.** MCP: an agent reads the guide through the server itself, with no network. The guide (`docs/presenter/mcp.md`) is
  built into `OpenCAD2D.Mcp.exe`, so it is the guide of the version installed. The tool `help` with no topic lists the topics
  (`overview` and one for each of the 10 `##` headings: 11 topics), `help(topic="registering-it")` gives that section and no other, and an
  unknown topic is refused with the list of ids. It needs no drawing and a `--read-only` server runs it. The same text is the
  resource `opencad2d://guide` and one `opencad2d://guide/<id>` for each topic, and the server's instructions point at both.

- **NEW.** `MCP_README.md` beside `OpenCAD2D.Mcp.exe`, in the setup and in the build output of the server: what the server is,
  its five arguments, two `mcpServers` blocks (`--attach` for the running app, `--file` for a drawing), the Copy MCP Config
  button, the `help` tool and the link to the guide on the web. `check-mcp-publish.py` fails a publish folder without it.

- **FIXED.** Explorer could show two `plan.bak` rows and no `plan.dwg` after a second save, until it was refreshed with F5; the
  files on the disk were right. A save still puts the new file in place in one step and keeps the old one as the .bak, and
  now tells the Windows shell that the folder changed, so an Explorer window beside the drawing shows `plan.dwg` and
  `plan.bak` at once. A machine where the shell cannot be told saves as before.

- **FIXED.** Esc during MLEADER in a drawing with no multileader style no longer adds Standard or leaves an undo step.
