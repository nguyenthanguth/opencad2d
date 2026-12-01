# Changelog

Older versions, from 2.1.1 back, are in [CHANGELOG-ARCHIVE.md](CHANGELOG-ARCHIVE.md).

## Unreleased

- **FIXED.** View > Model Viewports > Restore runs `-VPORTS Toggle`, as AutoCAD 2021's `^C^C_-vports _T` does, and asks for no
  name: with Three: Right picked it goes to one viewport, and a second press brings the three back. It ran `-VPORTS Restore`,
  which waited for the name of a saved configuration and left the three tiles as they were.
- **FIXED.** On a layout tab the Viewport Configuration split, Named, Join and Restore of Model Viewports are off, as AutoCAD's
  model-space-only controls are, and on again in Model. They stayed on, and Two: Vertical on Layout1 ended at MVIEW's "Specify
  corner of viewport" and made one viewport of the sheet.
- **FIXED.** U gives the UCS icon back as AutoCAD 2021's does: each UCSICON ON, OFF, ORigin and Noorigin that changes the icon
  (and the UCS Icon toggle of View, which runs it, and the two icon boxes of UCSMAN's Settings tab at OK) is one undo step,
  and REDO puts it again, and the drawing is marked modified, as AutoCAD's. The icon state is still not kept in the file,
  as before. After the toggle U said "Everything has been undone" and the icon stayed off.
- **FIXED.** View > Named Views > New View shows the New View dialog alone, as AutoCAD's NEWVIEW does: the View Manager closes
  with it, after OK (the view is kept) or Cancel, and after the Define window too. The manager stayed open behind it and had to
  be closed by hand.
- **FIXED.** Run Script (Manage) and `'SCRIPT` run inside the command waiting at a prompt that takes no text, as AutoCAD's
  `'_script` does: LINE 0,500 then Run Script asks for the file, and the lines of the file answer LINE's next point. The button
  ended the LINE with `*Cancel*`. A SCRIPT called inside a script replaces it, as AutoCAD's does, and a chain of more than 100
  scripts, a script that calls itself among them, stops with "Script stopped: more than 100 scripts, one calling the next."
  Before, a script that called itself nested without end and closed the app with a stack overflow.
- **FIXED.** Close Selected Drawings and Close All Other Drawings of the DRAWINGS list, answered Save, no longer change the
  drawing shown. With a.dxf to d.dxf open, d.dxf shown and b.dxf and c.dxf changed, Close Selected on b and c saved them and
  showed a.dxf; each save shows its drawing and nothing brought d.dxf back. The drawing shown is shown again after the saves,
  whether they all succeeded or one failed (then none is closed, as before).
- **FIXED.** The application menu has Drawing Utilities, as AutoCAD 2021's: Drawing Properties (DWGPROPS), Units (UNITS), Audit
  (AUDIT), Status (STATUS), Purge (PURGE), Recover (RECOVER) and Open the Drawing Recovery Manager (DRAWINGRECOVERY); and New and
  Open list Sheet Set (NEWSHEETSET, OPENSHEETSET) after Drawing. They are grey with no drawing open.
- **FIXED.** New > Drawing, Open > Drawing (and the Open button of the quick access bar), Save As > Drawing Template and the keys
  Ctrl+O, Ctrl+Shift+N (and the start screen's New from template) and Ctrl+Shift+S end the command running first, as AutoCAD's
  `^C^C` macros do; with a LINE waiting at its next point, Select Template, the Open dialog and Save Drawing As each showed with the
  LINE still going.
- **FIXED.** The Redo button of the quick access bar is grey until a step has been undone, and Redo (the button or Ctrl+Y) with
  nothing to redo no longer ends a running command: a LINE at its next point was cancelled and then "Nothing to redo" said. That
  holds too after an undo once the LINE has drawn a segment: ending it would make a step that forgets the step undone, so Redo is
  grey and leaves the LINE alone.
- **FIXED.** Recent Documents lists files opened within one tick of the clock in the order they were opened, the last on top; they
  were listed by name (f11.dxf below f10.dxf after twelve files opened in a row).
- **FIXED.** The New buttons (the quick access bar's, the start screen's) say what they run: a drawing from the default template
  (QNEW), not "an empty drawing (NEW)"; the guide and the doc of Ctrl+N say that AutoCAD's own Ctrl+N is NEW, which here is
  Ctrl+Shift+N. The doc of the application menu now says that entries without a command here are left out, not shown grey.
- **FIXED.** Annotate > Annotation Scaling: the split reads and runs what was picked, as AutoCAD's does. After the second item was
  picked the button still read "Add Current Scale" while it ran AIOBJECTSCALEREMOVE, so a press meant to add took the scale off
  the objects. The item is now "Delete Current Scale", AutoCAD's word, and the button reads it and runs it until Add Current
  Scale is picked again.
- **FIXED.** Annotate > Text: after Single Line is picked from the Multiline Text split, the button reads "Single Line" and runs TEXT, as
  AutoCAD's Annotate tab does (it read "Multiline Text" and ran TEXT). Home's Text split keeps its label, as AutoCAD's does.
- **FIXED.** The text height is the drawing's `$TEXTSIZE`, for every host, as AutoCAD's is. TEXT and MTEXT offered a height the
  session kept apart from the drawing (one the Annotate > Text > Text Height box set, or Global settings gave), so the box did
  not set the drawing's TEXTSIZE, U did not take a height back, `(getvar "TEXTSIZE")` and the TEXT prompt could disagree with
  the drawing (TEXTSIZE 40 then U left both at 40 while the drawing held 2.5), and TEXTSIZE 2.5 typed in a drawing of 0.2 wrote
  nothing when 2.5 was the height TEXT had last offered. TEXT, MTEXT, ATTDEF and FIELD now offer the drawing's TEXTSIZE, a
  height typed in them sets it, and TEXTSIZE typed is compared with the drawing's own value.
- **CHANGED.** The Text Height box of Annotate > Text reads the drawing's TEXTSIZE (so it shows the drawing's height on open and
  follows TEXTSIZE typed, undone, redone and the drawing shown) and writes it as one undo step, saved with the drawing, only
  where the height differs: Enter on a box left as it was writes nothing, so 2.55555 is not rounded to the 2.5556 shown. It
  changes nothing while a command runs, as the edit would join the command's undo step. The text height of Global settings is
  now the TEXTSIZE of a new drawing made from the built-in metric template, not a height given to every drawing open.
- **FIXED.** The launchers of the Text, Dimensions, Leaders and Tables panels of Annotate and of Reference on Insert are off with no
  drawing open, as every other button of the tab is; they were on and did nothing.
- **FIXED.** DIMARC asked "Specify arc length dimension location, or or [Mtext/Text/Angle/Partial/Leader]:"; it asks "Specify arc length
  dimension location, or [Mtext/Text/Angle/Partial/Leader]:", as AutoCAD 2021 does.
- **CHANGED.** `CadDimStyleEditor.Override` with no dimension among the handles no longer refuses ("Select the dimensions to override
  first..."): it writes the variables into the drawing's dimension variables as overrides of the current style, which the dimensions
  drawn next take (the style itself is kept). With dimensions it writes into them as before.
- **FIXED.** Work sent from another program (Remote, MCP, a Python tool) while a style dialog, BATTMAN or FIND is open used to join the
  dialog's undo step. It is now refused as it is while a DCL dialog is up: "OpenCAD2D is busy: a dialog is open in the app. Close it and
  try again."
- **FIXED.** Override in the Dimension Style Manager with no dimension selected opens on the values in force, overrides included, so that
  a second Override shows DIMTXT 7 and typing the style's 2.5 back removes the override; only dimensions of the selection count (three
  lines selected is the overrides of the current style, not a refusal).
- **FIXED.** The style dialogs, BATTMAN and FIND were an undo step for each button pressed in them: the Text Style dialog's New, Apply, Set
  current and Apply were 4 steps of STYLE, the Multileader and Table Style managers 2 each, BATTMAN's Apply then OK 2, and every Replace of
  FIND a step. Each dialog is now one undo step, as AutoCAD's U takes back a dialog command whole; Apply followed by Cancel keeps what was
  applied, still as that one step. An edit refused inside a dialog is taken back alone.
- **FIXED.** New in the Multileader Style Manager and the Table Style dialog added the style before its Modify dialog was shown, and Cancel
  there kept it. The style is added when that dialog is closed with OK, with the settings made there, as one step; Cancel adds none.
- **FIXED.** Override in the Dimension Style Manager refused to work with no dimension selected. It now sets overrides of the current
  style, as AutoCAD's does: the dimension variables of the drawing take the changes (the style is kept), the dimensions drawn next take
  them, the Manager lists `<style overrides>` under the current style while the header differs from it, and making a style current says
  "Setting another style current will discard your style overrides." first. With dimensions selected, OK still writes the overrides into
  them.
- **FIXED.** Find and Replace: Replace All with nothing to replace no longer leaves an empty undo step; Replace changes one match at a time
  and goes on from after the words it put in, so that XX replaced by XXY is not replaced again in the same text.
- **FIXED.** A style name the drawing refuses (Text Style, New "a<b") no longer shows .NET's "Parameter name: value" under the message.
- **FIXED.** The Width factor of a text style takes 0.01 to 100 as AutoCAD does ("Invalid Width Factor, please enter a new value." beyond
  it; it took 0.005 and 1000). A text height of nought or less in the Enhanced Attribute Editor is refused in the dialog's foot, not on the
  command line, and in it and in the Block Attribute Manager's Edit Attribute with AutoCAD's words, "Text height must be set to a positive
  value."
- **FIXED.** An ellipse, an elliptical arc, a point, an xline, a ray, a 2D solid, a leader, a multileader and a wipeout have grips,
  as in AutoCAD 2021, and can be grip-edited in all five modes (Stretch, Move, Rotate, Scale, Mirror), each edit one undo
  step and Esc leaving the drawing as it was. An ellipse has its centre and the ends of its axes (an arc also its start and end):
  the grip at (200, 0) of the ellipse (0, 0) to (200, 0), the other axis 50, dragged to (250, 0) makes the major radius 150,
  the centre staying. A point has one grip; an xline has its base point and a grip each side of it that turns it; a ray its
  start and one that turns it; a solid a grip on each corner; a leader on each vertex; a wipeout on each corner of its
  polygon; a multileader on each leader line's vertices, its landing, the end of the landing and the words. Before, none of
  them had a grip, so a point or an xline could be changed only by MOVE and ROTATE and an ellipse's axes only by redrawing it.
  The hover menus of the multileader's landing (Lengthen Landing, Add Leader, Remove Leader) are not built.
- **FIXED.** The right-click Default menu's Convert PS to MS / Convert MS to PS is grey, "Not built yet.", as SteeringWheels is.
  It started CHSPACE and moved objects between the spaces; AutoCAD's item runs SPACETRANS, which converts a length between
  model and paper units and which is not built.
- **FIXED.** The annotation scale list of the Model tab held 1:1 alone in every new drawing (NEW, the shipped `OpenCAD2D-mm.dwt`, a
  DXF read with no ACAD_SCALELIST), and `CANNOSCALE 1:50` was refused. A drawing now always has a list, as in AutoCAD 2021: the 17
  metric scales 1:1 to 100:1 (1:1, 1:2, 1:4, 1:5, 1:8, 1:10, 1:16, 1:20, 1:30, 1:40, 1:50, 1:100, 2:1, 4:1, 8:1, 10:1, 100:1), or
  1:1 and the 16 imperial ones where the header says MEASUREMENT 0, or has none and no metric INSUNITS (AutoCAD's console lists the
  imperial ones for a DXF with no MEASUREMENT; a DXF that leaves MEASUREMENT out but says INSUNITS 4, millimetres, or any metric unit,
  gets the metric list and keeps MEASUREMENT 0), written into the file as ACAD_SCALELIST. A drawing of R2007 or later always has a
  list, whether it is a DXF or a DWG and whoever opens it (the window, the MCP server, CadRender, a plugin); a drawing of R2000 or
  R2004 cannot hold one and keeps its annotation scale 1:1. -SCALELISTEDIT Reset gives the same list. A drawing, a DXF or a
  template that has a list keeps it.
- **FIXED.** ORTHO and POLAR could both be on. F8, F10, the status bar buttons and the ORTHO command now turn the other off, as
  AutoCAD's Ctrl+O and Ctrl+U do (AUTOSNAP 63 to 55 with ORTHOMODE 1); a typed ORTHOMODE or AUTOSNAP leaves the other on, as AutoCAD.
  A typed SNAPMODE, like the other typed variables, writes no `<Snap on>` line.
- **FIXED.** F3, F7 to F12 and the status bar buttons write AutoCAD's line on the command line, `<Grid on>`, `<Snap off>`,
  `<Ortho on>`, `<Polar on>`, `<Osnap on>`, `<Object Snap Tracking on>`, `<Dynamic Input off>`, and the buttons GRID, SNAP, ORTHO,
  POLAR, OTRACK and OSNAP have tooltips naming the setting, its variable and its key ("Display grid (GRIDMODE, F7)").
- **FIXED.** A scale the drawing's list does not hold, typed for CANNOSCALE, wrote the library's exception text ("Parameter name:
  value"); it now writes `Cannot set CANNOSCALE to that value.` and `*Invalid*`, as AutoCAD does.
- **FIXED.** Properties shows and sets the rows of a point (Position X, Y and Z), a 2D solid (Current vertex, Vertex X, Y and Z), an
  xline and a ray (Basepoint, Second point, Direction vector), a leader (Dim style, Type, Arrow, Arrow size) and a table (Table
  style, Table width, Table height); a spline (Control points, Fit points, Degree, Length, Method, Closed), a wipeout (Vertices,
  Frame, Show clipped) and the Direction, Rows and Columns of a table are read only. Each was General alone before, a point's
  position the one thing the palette could not give. An attribute definition has its Tag, Prompt, Invisible and Constant, and a
  text its Style, Width factor and Obliquing, each one undo step through the palette's own commit path; a circle reads its Area, a
  line Delta X, Y and Z and an arc its Total angle and Area. A second point put on the base point, a direction of no length and a
  tag with a space are refused in words. The editing guide no longer says every kind has its rows.
- **FIXED.** With nothing selected, Properties' Annotation scale is a list of the drawing's scales that sets CANNOSCALE, and UCS icon
  On and UCS icon at origin are Yes/No lists that set the icon as UCSICON does; before, each looked editable and refused every
  value. UCS icon On and at origin now read the icon the canvas draws, in model space and in a layout alike (they read the sheet viewport's flags before, which the canvas does not use). Plot style table is read
  only.
- **FIXED.** The Layer manager acts on every chosen layer, as AutoCAD's Layer Properties Manager does: a click on the bulb, sun, lock
  or printer of a chosen row, and a change of its colour, linetype, lineweight, transparency or plot style, reach all chosen
  layers as one undo step, and Delete Layer deletes every chosen layer it can, saying why it kept the others. Before, only the row
  clicked changed and only the focused layer was deleted.
- **CHANGED.** An annotative object's scales row in Properties is "Annotative scale", as AutoCAD names it for an object ("Annotation
  scale" is the row of no selection and of a viewport), and for a text and an MTEXT it stands in the Text group beside Annotative.
  The editor's refusal of a value typed there carries the new label.

- **NEW.** The MCP tool `publish_pdf(path, sheets, overwrite)` writes several sheets to one PDF of a page each, in the order given,
  as PUBLISH to a multi-sheet PDF does. Each sheet takes what `plot_pdf` takes (`layout`, `box`, `paper`, `scale`, `fit`), and
  several sheets may be of one space: the seven frames KT-01 to KT-07 drawn side by side in one model space are one PDF of seven
  pages at 1:100 on A3, each page holding only its own frame's lines and words. It uses the sheet list and the PDF writer of the
  PUBLISH command, not a second plot path. Every sheet is checked before any file or folder is made; a sheet that is wrong
  refuses the whole call and names it (`Sheet 3: the drawing has no layout named ...`). It answers the file and, for each page,
  the layout, the sheet in millimetres, the scale and the part of the drawing on it. It is written last in a plan and refused
  with `--read-only`, as `plot_pdf` is, and an attached server plots the app's drawing as it stands in its own process.
- **NEW.** The MCP tools `render_png` and `export_svg` take `background`: `white`, the default and exactly as before (colour 7
  drawn black, as on paper), or `dark`, the app canvas's own black ground with colour 7 drawn white as the canvas shows it, so
  that colour 2 (yellow) and colour 9 (light grey) read. Any other word is refused in words. `CadRenderOptions.Background` was
  there already; the tools now reach it.
- **NEW.** The MCP tools `render_png` and `export_svg` take `text`: `canvas`, the default and as before, draws a text under 5 pixels
  high as a solid bar, as the app's canvas does; `full` draws every text in its letters however small (a note 150 mm high on a
  drawing 64 m across at 1 800 pixels, 4.2 pixels a line, is a bar by default and its letters with `full`). New
  `CadRenderOptions.EveryTextInLetters` and `CanvasOptions.EveryTextInLetters` (off by default; the app's canvas is not changed).
- **NEW.** A Copy MCP Config button in the Manage tab (Applications, after Run Script) and the command MCPCONFIG, OpenCAD2D's own: they put on
  the clipboard the `mcpServers` settings an AI client needs to drive the running app, the full path of the
  `OpenCAD2D.Mcp.exe` beside `OpenCAD2D.exe` with `--attach`, and say `MCP config copied: paste it into your MCP client's
  settings (mcpServers).` on the command line. It works with no drawing open, and says so and copies nothing where the server
  is not beside the app. Colour icon `GhIconMcpConfig` (sheet, clip, plug).
- **FIXED.** A new drawing's Model plots the display fitted to the sheet, as the Model of AutoCAD's acadiso.dwt does, not at 25.4 millimetres to the
  unit. The template gave Model the library's paper in inches and a scale of 1:1, so PLOT opened on Custom 25.4 mm = 1 unit and
  EXPORTPDF wrote a PDF with the same scale and no warning: a room 4000 by 3000 millimetres showed 16 by 11 units on the A3
  sheet. Model now has the same ISO A3 in millimetres and margins of 5 as Layout1, Display, Fit to paper, lineweights and plot styles (a scale of 287 / 3000 = 0.0957 for that
  view). It is the Model of NEW, QNEW, the sheet set template, WBLOCK and the MCP's new drawings; a drawing opened from a
  file is left as it is.
- **FIXED.** A page setup is kept to the kind of space it was made in, as AutoCAD keeps it. The Page Setup Manager, its New…
  Start with list and the Plot dialog's Page setup list showed the page setups of both kinds, and Set Current put a model
  space page setup on a layout (its plot area became Extents) or a paper space one on Model. They now list the kind of the
  space only, Set Current says `Cannot use paper space setup in model space.` or `Cannot use model tab setup in paper space.`,
  and -PLOT says the same for a name typed at `Enter a page setup name <>:` and asks again. A page setup an older version made
  in Model has no model flag and is offered in the layouts, as AutoCAD would read it. Publish's sheets are kept to it too: a sheet's
  Page Setup list and Import Page Setups for Publishing list the page setups of the sheet's kind and choosing the other kind is
  refused with the same words (`CadPublishList.ImportablePageSetups` takes the sheet).
- **FIXED.** A page setup made in Model is saved as one of model space (flag 1024 of group 70), and Import Page Setups keeps
  the kind of the page setup it copies; both were saved as paper space ones, which AutoCAD refuses in the Model tab.
  `CadPlotSettings.SaveAsPageSetup` has an overload that takes `isModel` (needs GeometryHelper's new `DxfPlotSettings.ModelType`
  setter), and `PageSetupNames(document, space)` lists the page setups of a space's kind.
- **FIXED.** Command history kept (Global settings › Canvas and cursor) refuses a number outside 50 to 100 000 with "The value
  has to be from 50 to 100000.", as the other number rows do; it showed what was typed (0, -1) and kept 50.
- **FIXED.** Autosave every (Global settings › Save and export) takes 0 to 600 minutes as SAVETIME does, not 0 to 240; SAVETIME 600
  was cut to 240.
- **CHANGED.** The Export DWF item of Output › Export is greyed with a tooltip saying there is no DWF writer yet, use Export PDF;
  it was enabled and only answered "DWF files have no writer in the presenter: nothing was exported." EXPORTDWF typed still
  answers so.
- **FIXED.** The installed `OpenCAD2D.Mcp.exe` died at its start (`initialize: EOF`, `FileNotFoundException` for
  `System.Text.Json, Version=10.0.0.0`, and in the same way for `System.Diagnostics.DiagnosticSource, Version=10.0.0.0`) when the
  setup's runtime pack held a later-built 8.0 copy of one of them: the app's self-contained publish put the 8.0 files in the
  folder, and the server's publish (which needs `System.Text.Json` and `System.Text.Encodings.Web` 10.0.13 and
  `System.Diagnostics.DiagnosticSource` 10.0.14) copies a file only if it is newer than the one there. `OpenCAD2D.App` now names
  the three packages at those versions, so its publish takes the packages' files and the one folder holds one version both
  programs run on. The publish itself now fails, with the name of the file, when a file in the folder is of a lower assembly version
  than the server's `deps.json` asks for (any library, not only these three); a test compares the packages the server needs with
  the ones the app names and the runtime holds; and a step of the build workflow publishes the app and starts the server from the
  folder, `initialize` and `tools/list`, with a time limit (`tools/installer/check-mcp-publish.py`).
- **CHANGED.** `server_status` of a server started with no arguments (file mode, no drawing open), and every tool that finds no
  drawing, now say how to work on the drawing open in the OpenCAD2D app: start the server with `--attach`. The guide lists the
  five arguments and shows the `--attach` entry for a client's config.
- **NEW.** The MCP tool `add_attribute_definition` takes `justify` (the list of `add_text`: `left`, `center`, `right`, `middle`,
  `TL` to `BR`) and `rotation` (degrees, counter-clockwise), as ATTDEF does. With `justify`, `at` is the point the words stand
  about: `MC` at the centre of a circle holds `1`, `10` and `A1'` of each insert centred on it, with no offset worked out by
  hand, and the ATTRIB of an insert keeps the justification and the turn (a DXF written and read gives them back).
- **NEW.** The MCP tool `plot_pdf` takes `box`, `[minX, minY, maxX, maxY]`, a Window plot as AutoCAD's PLOT: only that window of
  the layout is plotted, at the `scale`, `fit` and `paper` given, centred on the sheet where the setup centres the plot (a space
  never set up does). Two frames of one model space plotted with their own boxes at 1:100 on A3 are two PDFs that hold each its
  own words. The corners may be given in either order, as `export_svg` takes them; a box that is not four numbers, or not wider
  and higher than 0.001 mm, is refused in words. An overload of `CadPlot.WritePdf` takes the window; the call of 2.2.0 is as it was.
- **NEW.** `get_entity` and `query_entities` give the justification and the alignment point of a TEXT, an ATTDEF or an ATTRIB that
  is not left-justified, and the turn of an ATTDEF or ATTRIB, so what `add_text` and `add_attribute_definition` set can be read back.
- **CHANGED.** The description of `run_plan`'s step arguments and its guide say that a reference `"$id.path"` works anywhere in the
  arguments, inside a list too (`"handles": ["$c1.handle", "$att1.handle"]`, `"handles": ["$l.handle"]` of `array_rectangular`):
  a circle and an attribute drawn, made a block and inserted take one plan and one undo step.
- **NEW.** `CLIP` and `ADJUST`, which the Clip and Adjust buttons of the Insert tab's Reference panel run as AutoCAD 2021's do. CLIP
  asks `Select Object to clip:` and hands the one object to XCLIP (a block or an external reference), IMAGECLIP (an image), PDFCLIP
  (a PDF underlay) or VPCLIP (a viewport), `The object is ineligible for clipping.` for any other; before, the button ran IMAGECLIP and refused a block
  reference or an underlay with `Object selected is not an image.` ADJUST asks `Select image or underlay:` and hands the selection
  to IMAGEADJUST (its dialog) or PDFADJUST; before, the button ran PDFADJUST and refused an image.
- **FIXED.** The frames split of the Insert tab ran IMAGEFRAME only, so Hide Frames left the frames of PDF underlays and of
  clipped references shown and plotted. It runs `FRAME` as AutoCAD's does, which now sets IMAGEFRAME, PDFFRAME and XCLIPFRAME
  together (`FRAME 0` makes the three 0) and reads 3 where they differ, the button then reading "Frames vary*".
- **FIXED.** `PDFFRAME`, `PDFOSNAP` and `FRAME` are one undo step each, as AutoCAD's: U puts `PDFOSNAP 0` back to 1 (before, it
  stayed 0 and U undid the step before). PDFFRAME and PDFOSNAP keep no copy of the drawing in the step; FRAME, which writes
  the drawing's IMAGEFRAME and XCLIPFRAME, does. `FRAME`, like PDFFRAME, is not saved with the drawing (the System Variables
  window says so), and on a drawing of R12 it is refused as IMAGEFRAME is.
- **FIXED.** The Attribute Display control of Insert › Block (Block ▾) follows the drawing's ATTMODE, reading Retain Attribute
  Display, Display All Attributes or Hide All Attributes, and runs `ATTDISP` with that setting; the button used to read Retain
  Attribute Display whatever ATTMODE was and, before a choice, ran a bare ATTDISP that left its prompt waiting.
- **FIXED.** The Create Block split of Insert › Block Definition reads Write Block after Write Block is chosen (it kept reading
  Create Block while running WBLOCK).
- **FIXED.** The launcher of Insert › Reference closes the External References palette where it is open, as AutoCAD's macro does
  (it only brought it forward).
- **CHANGED.** The lower line of the block gallery (Insert's and Home's) reads "Blocks from Libraries…", the words of AutoCAD 2021's ribbon
  (AcWindows resources), for "Blocks from Other Drawings…".
- **NEW.** `CadCommandSession.CanRunTransparent` tells a host whether a transparent command typed now (`'PAN`, `'ZOOM`) would run
  inside the command waiting: true at a prompt that takes no text, false at the Command prompt, at the text of TEXT and where a
  value is being set for a window. The ribbon's Zoom Extents, Pan, ID Point and Quick Calculator use it.
- **FIXED.** Zoom Extents of Home typed `ZOOM E` into the command that was running: at the `Enter text:` of TEXT it made a text
  whose words were `ZOOM E`, at ARC's second point it took E as the End option, and at the `Select objects:` of ERASE it said
  `*Invalid selection*` twice, and the view never zoomed. It now runs `'ZOOM` `E` inside the command, as AutoCAD's `'_zoom _e`
  does: the view zooms and the prompt is asked again ("Resuming ARC command."); at a prompt that takes no `'ZOOM` (the text of
  TEXT) the view zooms and the prompt stays unanswered.
- **FIXED.** Pan, ID Point and Quick Calculator of Home ended the command that was running (LINE's `*Cancel*`, the line lost).
  They now run inside it, as AutoCAD's `'_pan`, `'_id` and QuickCalc palette do, and LINE asks its next point again; at a prompt
  for text they still end it, as nothing runs transparent there. Layer Properties still ends the command: its Layer manager is a
  dialog, where AutoCAD's is a palette.
- **FIXED.** Multiple Points of Draw placed one point and stopped (a second point typed was `Unknown command "20,500"`);
  it now places points until Esc, as AutoCAD's `*^C^C_point` does.
- **FIXED.** The Measure button of Utilities ran Distance on a fresh window; it runs Quick, the first of its list, as AutoCAD
  2021's does, until another item is picked.
- **FIXED.** The Plot Style box of Properties said in its tooltip that it is greyed while the drawing is colour-dependent; it is
  always greyed, as the presenter keeps no plot style for new objects, and the tooltip now says so.
- **FIXED.** An MLEADER ended with Esc at its first prompt, in a drawing with no multileader style, left an undo step that made
  the Standard style (a following U answered `MLEADER` and changed nothing seen). The style is made once the first point is
  given, in the step of the leader. The multileader style box takes Standard from the style editor, as the table style box does.
- **NEW.** Four: Right and Four: Left in the View tab's Viewport Configuration list, tiled as AutoCAD 2021's ribbon tiles them
  (probed in accoreconsole with its own macro): the large tile three quarters wide on the left (Right) or the right (Left), the
  other three a quarter wide and a third high, the middle one current. `-VPORTS 4Right` and `-VPORTS 4Left` make them in one undo
  step (AutoCAD's own `-VPORTS 4` still makes four equal tiles and asks nothing more).
  The list's items now begin with `-VPORTS SI`, as AutoCAD's ribbon macro does, so each makes its configuration of the whole
  display (Two: Vertical from Four: Equal gives two tiles, not a split of the current one), the two one undo step; typed
  `-VPORTS 2`, `3` and `4` still split the current viewport.
- **NEW.** Each item of the Viewport Configuration list shows a 24-pixel picture of its tiles before its name, as AutoCAD 2021's
  list does: vector geometry, tiles filled #4A5361 with a pixel edge #C9D1DB.
- **FIXED.** Clicking from tile to tile of model space (VPORTS) changed their zooms: the canvas kept the zoom of the tile it
  left while it was laid over the next one, which has another shape, so each click scaled the height of the tile it came to
  (a tile 120 units high showed 60 after the click), and the label of the current tile turned `[Model]`. Each tile now keeps
  its own centre and height whichever is current, and every tile is labelled `[-][Top][2D Wireframe]`.
- **FIXED.** What is selected in one tile of model space (VPORTS) is now drawn selected, with its grips, in every tile, as in
  AutoCAD; the other tiles showed it in the active tile only. The other tiles take it from the canvas as it draws, with the same
  wait after a slow pass: a selection of 5 000 lines in a drawing of 100 000 costs the two other tiles 16 ms against 10 ms with
  nothing selected.
- **FIXED.** `run_many` with `workers` above 1 (or a `timeout`) from a Python tool whose module reads `setting("...")` at the top
  failed every item: the worker imports the tool again, where `setting` raised "works inside OpenCAD2D only", so the pool
  broke (`BrokenProcessPool`) or no worker became ready (`WorkerStartError`) and the real cause was only in the app's log. A worker
  now reads and sets the tool's settings over the channel it inherits (`[2.5, 5.0]` for `item * setting("textHeight")` over
  `[1, 2]`), and a tool folder imported by its path (a name with a dot, or one like a loaded module) that fails to import in a worker is the `error` of each item, with its own message and outside the `timeout` (a folder imported by name still breaks the pool on an import error).
- **FIXED.** An item of `run_many` run in a pool whose value the caller could not rebuild reported `seconds == 0.0`; it keeps
  the time it ran, as it does with a `timeout`.
- **FIXED.** The Python guide named the namespaces `GeometryHelper.Cad` and `GeometryHelper.Cad.Remote` (now `OpenCAD2D` and
  `OpenCAD2D.Remote`) and the stubs' member count was 19 547 (now 19 552); the PyStubs tests check the guide's numbers against
  the generator's report. The DrawRandom sample's arc comment said 30 to 300 degrees where the sweep is 30 to 180.
- **FIXED.** MCP `run_command` on a drawing file split every line into words, so the text of a prompt that takes spaces came in
  pieces: `Room 101` typed on its own line at the text prompt of `TEXT` made two texts, `Room` and `101` (an attribute value,
  `ATTEDIT` and `getstring` with spaces the same). The line goes in as a script takes it: the words one at a time, a prompt for
  text taking the rest of the line whole. `TEXT 0,0 2.5 0 Room 101` on one line works on a drawing file only; attached, the app
  splits the line before the command starts, so put the text on a line of its own.
- **FIXED.** MCP `compare_drawings` looked for `..\x.dxf` or `sub\x.dxf` in the debug folder, as it does for a bare file name;
  only a file name with no folder is looked for there now, and another relative path is refused with "Give a full path".
- **FIXED.** An MCP server attached to the app kept working with a new process that took the old app's process id after a
  restart: it checked only that the process had not exited. It now compares the process's start time with the one the app
  announced (as discovery does), and treats another time, or a process it cannot look at, as the app gone.
- **CHANGED.** The setup writes the sample tools (`Plugins\HelloWorld`, `Plugins\DrawingInfo`, `Plugins\DrawRandom` and the three
  in `Pythons`) as they ship on every install, as it does every other file, where it kept a sample file that was already there:
  a fix to a sample (the DrawRandom Python tool's end on Enter at the opposite corner, in 2.1.1) now reaches an installation
  that is upgraded, and a sample you edited in place comes back as it ships. To change a sample, copy its folder to one of
  your own; setup never touches a file it does not ship.
- **FIXED.** A sheet set Publish to PDF no longer shares the drawings with what is sent from another program while it runs: its
  worker reads the drawings while the progress window's thread goes on, so an `ERASE` sent through Remote, MCP or Python during
  a 20-sheet publish could fail a sheet with "Collection was modified" or leave a page half changed. The Remote channel's work
  now waits for the publish to end (as it waits for a save), and autosave writes nothing until the publish is over.
- **FIXED.** The packages a Python tool's venv gets are the ones the question listed: pip installed the requirements file again
  after the Yes, so a newer release of a package a listed one needs, made while the question was open, was installed in place
  of the version shown. The list is now installed as `name==version` with `--no-deps`.
- **FIXED.** A closed Sheet Set Manager palette stayed subscribed to its model (SHEETSET and SHEETSETHIDE ten times kept ten
  windows, and each built tabs on a change of tab); it lets the model go when it closes.
- **FIXED.** The preview of the dimension and multileader style dialogs was drawn twice for each wheel notch and each
  resize (the zoom percent it reported drew it again); it is drawn once.
- **FIXED.** The in-place editor of MTEXT, TEXT and table cells keeps the keyboard when the window is activated again (Alt+Tab
  back to it, a drawing handed over from Explorer while it is open): the canvas took the keyboard from it for a moment, so the
  next letters went to the command line and started commands.
- **FIXED.** Closing one OpenCAD2D no longer writes its start-time copy of the settings over what a second running OpenCAD2D saved
  when no command use is waiting to be saved: the close reads the settings file again and changes only the window's place
  (`mainWindow`). A file that does not read, and a run whose last save failed, get the settings in use written, as before.
- **FIXED.** A screenshot run no longer removes the `ScreenshotSettings` and Python folders of a process that still runs once
  they are a day old (a host that stays up for days); only a folder not named by a process id goes by age.
- **FIXED.** AutoLISP `entmod` and `entdel` leave an object on a locked layer alone, as AutoCAD 2021 does (checked in its console):
  both give `nil`, and `entmod` no longer makes the layer it names (a routine over `(ssget "X")` used to edit or erase what the
  user had locked; `entmake` there still works). `entmod` of a DIMENSION whose picture cannot be drawn (`14` set equal to `13`, a
  length of 0) gave `nil` but kept the changed points as an undo step; it now leaves the dimension as it was.
- **FIXED.** `entmake` of an entity with extended data (group `-3`) between BLOCK and ENDBLK kept the data nowhere: the block's
  entity now has it when ENDBLK makes the definition, in the drawing and the saved file.
- **FIXED.** `ssget` with a comparison group before a string (`(-4 . "/=") (1 . "xyz")`, `"="`, `"*"`, `"<"`, also on group 0 and
  group 8) selects nothing, as in AutoCAD 2021; it took the objects the test held for. The prompt (group 3) of an ATTDEF keeps its
  case in a filter, `(3 . "room*")` no longer takes "Room Name".
- **FIXED.** `vl-cmdf` inside a reactor callback gives `nil` and lets the callback go on, as AutoCAD 2021 does; it raised
  `AutoCAD command rejected` and skipped the rest of the callback (`command` keeps its error). `vl-catch-all-apply` takes the
  function alone, `(vl-catch-all-apply '(lambda () 5))` is `5`.
- **FIXED.** SETVAR TRUSTEDPATHS asks `Enter new value for TRUSTEDPATHS, or . for none <"...">:` as AutoCAD 2021 does (checked in
  its console), and a period clears the trusted folders; it kept the period as a folder named `.`, and the list could not be
  emptied from the command line.
- **FIXED.** Turning "Allow other programs to connect" off and on again could fail with Windows error 5 (the pipe name still taken):
  stopping the Remote server returned before the threads serving its clients had let go of their pipes, so the next server could not
  make the first instance of the name, most often on a loaded machine. Stop now cancels each client's read or write and waits for
  the threads that are in one (all together at most 2 s); a thread waiting for the drawings' thread is not waited for, so closing
  the server with a pick or a command in flight does not hold the window, and a client the listener took while it was being woken
  is counted.
- **FIXED.** A settings file that could not be opened when the app started (held by another program, on a share or OneDrive file that
  was away; it is read again up to four times, 150 ms apart, before it is given up) is no longer replaced by the defaults at the
  next save: settings.json, the tool palettes and the plugin startup list and
  trusted folders now leave such a file as it is (a warning in the log) instead of writing the defaults over it, with no copy kept.
- **FIXED.** A settings, workbook or drawing file that is a symbolic link is saved with the plain path of its target in the log and
  in the "finished one is kept as" message, not the long `\\?\` form, where it fits a plain path (under 260 characters; a longer
  one keeps the long form), and a link whose target path is longer than 1 023 characters no longer makes the save throw.
- **FIXED.** The Standards dimension-chain rule joins a dimension whose angle is a hair below 180 degrees (drawn right to left, its
  second point 1e-9 mm higher) to the row of its neighbours at 0 degrees; it was grouped alone, and a chain off by 5 mm was not reported.
- **FIXED.** The documentation of `CadRemoteException.IsCancelled`: Enter with nothing picked cancels `PickPoint` and `PickObject`;
  `PickObjects` gives an empty list.
- **NEW.** The command history is capped as AutoCAD 2021's is (checked in its window: after 6 000 numbered lines were written,
  COPYHIST gave 400 lines, the first numbered 5602, the last two being what the loop and the command themselves wrote): past the last 400 lines the oldest go, from the one history the command line, the text window and Copy
  History share, where it grew without end (10 000 lines of a long run were all kept, and a text window opened on them took
  0.4 s). AutoCAD has no setting for the number; Global settings > Canvas and cursor > Input has one, Command history kept
  (50 to 100 000, 400 by default; a settings file saved before it reads as 400), and lowering it takes the extra lines off at
  once. The text window and the history above the command line take the lines off their top in place: the reader's selection and
  place stay on the same words (a selection that reaches into the lines taken off keeps what is left), and a window at its end
  stays at its end; a thousand lines off the top of a window on 10 000 take about 5 ms, and each line written at the cap about
  4 ms. Lines a command writes together (LIST of many objects) now come into the history as one event, one change of the
  windows' text, where each was one: a WPF text box reads its whole text twice for every change while any program in the
  session listens to UI Automation (a screen reader, Narrator, a UI test driver, remote-support software), which a probe
  measured at 15 s for 1 000 one-line appends at 10 000 lines against 18 ms with none listening, so the cap and the one event
  keep that from showing at the default 400 lines or in a long answer.
- **FIXED.** Words selected in the history above the command line stay readable: they are drawn over the blue selection in the
  light text colour, as Windows draws a selection, where they vanished under a solid blue, since WPF's classic way paints the
  selection over the text. The app turns on the way Windows draws it (the .NET switch
  `Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering` set to false, before any text box is made, by
  `CadAppHost.Run`) for every text box. The history, the text window, the boxes of the dialogs and the in-place text editor keep
  the accent selection at 0.4 with the words in the light text colour, so they read whichever way WPF draws a selection; the
  white boxes of the ribbon tabs (Array, Hatch, Image, PDF) and any box with no style of its own select as Windows does, in
  its blue with white words.
- **FIXED.** The Text Window (F2, TEXTSCR) is read-only text, as AutoCAD 2021's, where it was a list that chose whole rows with
  wide gaps between them. Any run of characters is selected with the mouse or Shift and the arrow keys, Ctrl+A takes all of it,
  and Copy or Ctrl+C copies exactly what is selected, or the whole history where nothing is (the Copy tooltip says so). The
  lines are as close together as in the command line's history, and a long line has a horizontal scroll bar. A history of
  10 000 lines opens in about 0.4 s (after the first window of a session, which loads the theme; the list took 0.01 s) and
  10 000 more lines appended while it is open take about 0.6 s all told (the list, 0.11 s).
- **FIXED.** F2 shows the end of the history, not the top: the text window scrolled to the end only if its list was laid out
  by then, which it often was not. It now scrolls to the end when it opens and each time F2 brings it forward, and a line
  written while you are at the end is followed; if you have scrolled up to read, the new line is added and you stay where you
  are, with your selection. A line made longer after it was shown (the answer to a LISP get-function, a prompt line a command
  went on writing) is swapped in place in the history and in the text window: your selection and place stay, and the end is
  followed only from the end, where each answer refilled the box, dropped the selection and jumped to the end (83 ms at 10 000
  lines, 842 ms at 100 000, now about 3 ms). The history above the command line also stands at its end after its lines were
  taken out, as the text window does.
- **FIXED.** A distance typed in feet and inches, or as a fraction, is read in the drawing's units where it was asked as a plain
  number only: OFFSET and XLINE Offset (`1'6"` at LUNITS 4 refused with `Requires numeric distance, two points, or option keyword.`,
  and so were the distances Recent Input offered there, `0'-7"`), the spacing of MINSERT and the reference length of SCALE (and
  of a grip's Scale). POLYGON with a radius typed as `1'6"` laid the polygon as if a point at (0, 0) had been picked, turned
  towards the origin; it now lays the bottom side level as it does for 18.
- **FIXED.** WIPEOUT Polyline with Erase polyline Yes no longer erases a polyline on a locked layer: it says `Unable to erase
  polyline.` and makes the wipeout, as AutoCAD 2021 does (checked in its console).
- **FIXED.** EXTEND runs an open old-style 2D polyline or a 3D polyline on to its boundary, as AutoCAD 2021 does (checked in its
  console); it said `Cannot extend this object.` and left the end where it was.
- **FIXED.** LENGTHEN Percent or Total with 0 or less says `Value must be positive and nonzero.` and asks the value again, as
  AutoCAD 2021 does; it went back to "Select an object to measure".
- **FIXED.** EXPORTPDF, -EXPORT Pdf, PSOUT and PNGOUT, JPGOUT and BMPOUT with a viewport worked in (after MSPACE) take the layout shown,
  as -PLOT and PAGESETUP do: they worked on model space and the box of the layout on the canvas. In Layout1 of an A3 sheet with a
  viewport on a plan at 10 000 to 30 000, EXPORTPDF and -EXPORT Pdf asked model space's `Enter plot area [Display/Extents/Window]`
  and plotted model space from about 0 to 430, an empty patch of the plan; they now ask `[Current layout/All layouts]`, the
  dialog has the layout's options, PSOUT's View finds the views of the layout, and the image is of the layout. PNGOUT, JPGOUT
  and BMPOUT with objects picked through the viewport drew them at their model coordinates on the sheet's view, a line from
  (-50, -20) to (50, 20) in the lower left corner instead of where the viewport shows it; they are now drawn in model space
  through the canvas's view of the viewport.
- **FIXED.** -PLOT of a space other than the one shown, with the area Display, plots that space's own last view, as AutoCAD 2021
  does (checked in its console: -PLOT of Model from Layout1 plots the Model tab's last view, and of Layout1 from Model the
  layout's); it plotted the box of the sheet shown, so a plan at 10 000 to 30 000 came out as an empty corner. A space the window
  has not shown is plotted by its extents (asking for the view makes none).
- **FIXED.** The Plot dialog's Window button with a viewport maximized (VPMAX) and then zoomed took the picks to the paper through
  the zoomed viewport, while the plot is laid with the viewport as it was before VPMAX; the window now holds what was picked.
  A second corner typed relative to a picked first one (`@300,100`) was read as a paper point from the model point; it is now 300
  and 100 paper units from where the first corner stands on the paper, whatever the viewport's scale (at 1:20 the model distance
  is 15 and 5), along the UCS's axes as the viewport shows them (a viewport twisted by 30 degrees turns them by 30 degrees). That
  rule is the app's own choice: AutoCAD's console cannot be shown a picked corner. -PLOT's detailed Window and PSOUT's Window
  corners picked in a layout with a viewport worked in are taken to the paper the same way (they were stored as the model points);
  typed corners are paper points, as before. -PLOT's Window of another space than the one worked in (Layout1 worked in, -PLOT of
  Model) takes the corners as the model points they are, not through Layout1's viewport (they gave the paper numbers, (210, 260)
  for the model point (100, 200), and an empty plot); a second corner typed after a typed first one (`100,100` then `@300,0`) is
  the point typed whatever the viewport's twist (it was turned with it: (359.8, 250) for a viewport twisted by 30 degrees).
- **NEW.** The System Variables window, SYSVDLG (also System Variables under Edit Aliases on the Manage tab, and found by "System
  Variables", "variables" and "SYSVDLG" in the app menu's search): every system variable of the drawing in one modeless window,
  900 by 560, with its value as SETVAR shows it, what it holds (Whole number, Real number, Text, Point, On/off), where it is kept
  (Drawing, App or Not saved: LTSCALE is kept in the drawing, PICKBOX by the app, CTAB for the session only) and a lock where it
  can only be read. A search over names and then descriptions, and chips by where a variable is kept with their counts, find
  one: `ltscale` lists the names that hold it, then the variables whose description does. The pane shows what the variable is for
  (every one has a line of its own, in OpenCAD2D's words, such as *Scales every linetype in the drawing. At 1 a dash is as long
  as the linetype says; at 50 it is fifty times longer*) and the rule it takes; a value typed and set with Enter goes through
  SETVAR's own prompt, so OSMODE 40000 is refused with `Requires an integer between 0 and 32767.` and the row stays as it was,
  LTSCALE 100 is one undo step named SETVAR that U takes back, and a variable of the app is set with no step, nothing written to
  the command line. The list follows the drawing: it reads the values again when the prompt changes or a setting of the drawing is set over
  Remote, MCP or by a tool (once when the app is idle, so a loop of 300 LINE commands takes 69 ms with the window open and 66 ms
  with it closed), after an undo, when the drawing or a status bar switch changes and when the window is activated, and lights
  a row that changed from outside for a second. The window opens where it was closed last (its place and size
  are kept in the settings file).
  The `get_variables` tool of the MCP server gives the same line on what a variable means (the 38 it documents were moved to
  the engine and are now whole sentences).
- **FIXED.** A data link that grew past the end of its table wrote its data over the rows below its block: a schedule of 6 rows
  with a link on rows 2 and 3 and a Total in row 6, updated from a source of 6 lines, lost its Total row (and the formula in
  it). It now puts the rows in after the block as it does for a smaller growth (10 rows, the Total in row 10, `=Sum(B3:B5)`
  become `=Sum(B3:B9)`); columns the same. Where the table cannot take rows in after the block (a table whose record holds no row
  heights), the update is refused with a message and the table is left as it is.
- **FIXED.** BLOCK and -BLOCK from the base point 0,0 in the world axes (the dialog's default) left the dimension in the new
  block drawn by the same picture as the original, so a MOVE of the original, or a DIMTEDIT of it, moved the block's picture
  too. Each dimension in a new block now has a picture of its own, base point or none, and the dimension commands see a
  picture shared with a dimension inside a block definition.
- **FIXED.** A TABLE blocked in a UCS turned from the world's (BLOCK, -BLOCK, Convert to block or Retain) was drawn turned twice: its
  copy shared the original's picture, which the turn back left alone, and the reference turned it again. A table 3 rows by 2
  columns at 100,50, blocked in UCS Z 30, stood 30 degrees round its corner. A table the block turns back is now drawn anew in a picture of its own (its rows as they are); one that is only moved keeps its picture as it was.
- **FIXED.** BLOCK and WBLOCK of an OLE object in a UCS turned from the world's failed ("An OLE frame stands along x and y ..." and no
  block, or "Cannot write" and no file). The frame is kept upright in the block, its centre where the turn puts it, as MOVE and
  ROTATE keep it.
- **FIXED.** UNGROUP and GROUPEDIT offer the groups of an object as AutoCAD does: the group made last first (a line c in GA made first
  and in GZ made second is offered GZ, whatever the names), where they were offered by name. UNGROUP of a selection made before
  the command goes through the objects newest first, so that four lines a, b in G1 and c, d in G2 all selected offer G2, the group of
  the newest line d (an app selection keeps no order of its own; AutoCAD's own `ssget "X"` gave d first).
- **FIXED.** `$(edtime,5373485,YYYY)`, a date at the very end of what a date can hold, threw an error (failing the FIELD
  command, or a TEXT with a field); it gives `$(EDTIME,??)` as any date out of range does.
- **FIXED.** A number written past a double (`1e400`) in a field formula (`\AcExpr (1/1e400)`) or a table formula
  (`=1/1e400`) gave 0 on .NET 8 (the app, and a program using `OpenCAD2D.Core` there) and `####` on .NET Framework; it gives `####` on both, as AutoCAD 2021 shows it.
- **FIXED.** The maximise button of the app's title bar shows Restore Down (two squares, tooltip "Restore Down") while the
  window is maximised, as Windows' own caption does; it showed the one square of Maximise in both states, and since 2.2.0
  puts the window back maximised as it was closed, a maximised window looked as if it could be maximised again.
- **FIXED.** What the Remote `command` operation types (the `command` calls of the Python package and the .NET client, and the MCP
  server's `run_command`) is no longer kept in Recent Input: the points and numbers it answered at a command's prompts, such
  as `10,10` and `60,10` for LINE, were listed as if the user had typed them, against what the Command menu's guide says; only
  what the tool run feeds was left out. What the user types after it is kept as before.
- **FIXED.** FILTER's Add Selected Object on a text whose words hold a wild-card character (`ROOM #1`, `A,B`, `[X]`, `E@1`) or a
  space at either end (`ROOM 1 `) built a Text Value line that did not pass that text: the words were read as a pattern only,
  and the spaces were trimmed. AutoCAD 2021's selection by filter (probed with `ssget "X"`) takes a text's words as written as
  well as a pattern, so the line passes the text itself and, as before, any text the pattern matches (`ROOM #1` takes
  `ROOM 51` too); the spaces are kept, in the list and in `filter.nfl`. The match keeps the case, as AutoCAD's does:
  `room*` takes `room 2` and not `ROOM 1` (FILTER ignored the case). AutoLISP's `ssget` with a group 1 filter does the same
  (`(ssget "X" '((1 . "ROOM #1")))` took only the text `ROOM 51`). A layer, linetype, block or style name stays a pattern
  only, its case ignored, as AutoCAD's: `FLOOR#2` takes the objects on FLOOR32, not those on FLOOR#2, in both.
- **FIXED.** With CMDECHO 0 the command line kept the echo lines the setting hides and lost the lines a routine wrote after
  them: the window copied the echo of `(command "_.LINE" ...)` while the command started, then the session took it back and
  the window never caught up (a routine that set CMDECHO 0, drew a line and a circle and printed "A" and "B" showed
  `Command: T2`, `_.LINE`, `A`, `_.CIRCLE` where the session had `Command: T2`, a blank line, `A`, `B`; a lone
  `(command "_.LINE" ...)` showed `_.LINE` in place of its `nil`). The window now takes back the lines the session takes
  back, so what it shows and what COPYHIST copies are the session's own lines. The text window and the history above the
  command line take them off the end of their text in place, keeping the reader's selection and place, and a routine that
  hides the echo of a thousand LINE commands, with the text window open on 400 lines, took 3.8 s where it took 5.0 s.
- **FIXED.** REVCLOUD's arc lengths no longer go back to an old value: a drawing opened before the lengths were changed in
  another kept its own and wrote them over the settings at its next prompt (open C at 10 and 20, set 30 and 40 in A, switch
  to C and run LINE: the settings were back at 10 and 20, and the next start lost the 30). One value is kept for every
  open drawing, as AutoCAD keeps it in the profile.
- **FIXED.** An entry of the Recent Input menu answers with the text it shows. It was chosen by its place in the list as it
  stood at the click, so a request run while the menu was open (Remote, Python, MCP) or a change of INPUTHISTORYMODE gave
  another entry's text; an entry of a menu made at another prompt is not answered at all.

## 2.2.0 (2026-11-30)

- **CHANGED.** A block made by BLOCK, -BLOCK, WBLOCK with Convert to block and ATTREDEF holds its base point as AutoCAD 2021 stores it
  (checked in its console): the block's own base point is (0, 0, 0) and its objects are moved by minus the point chosen, where the
  presenter kept the point chosen as the block's base point and the objects where they stood. -BLOCK BB at 105,50 of a line from
  (105, 50) to (115, 50) and a circle of radius 5 about (110, 60) now stores the line from (0, 0) to (10, 0) and the circle about
  (5, 10), and the reference Convert to block leaves stands at (105, 50), so the drawing looks as it did; in a UCS that is turned the
  objects are turned back to its axes as before, from the base point. A file WBLOCK writes was already so (its INSBASE is nought). A
  selection holding an object the library cannot move (a 3DSOLID and the like) keeps the old way, the objects as they stand and
  the point chosen as the block's base point. Blocks already in a drawing are not changed; the DXF of a block made now differs from
  what an earlier version wrote, and draws the same. A dimension in the selection is copied into the block with a picture block of its
  own, moved with it (as COPY does); its copy shared the original's picture, which the move left where it was, so a dimension
  blocked from a base point off the origin (or in a turned UCS) was drawn shifted by the base point.
- **CHANGED.** -PLOT, -PAGESETUP and -EXPORT write `<>` where AutoCAD does while nothing is chosen (checked in its console): -PLOT's
  `Enter a page setup name <>:`, and `Enter view name <>:` and `Enter plot style table name or [?] (enter . for none) <>:` in -PLOT
  and -PAGESETUP (-EXPORT's Pdf asks the second after its detailed configuration; -PAGESETUP asks no page setup name). The style table
  prompt read `<.>` and the other two had no brackets; Enter still takes nothing. A table the layout has, or a view the page setup
  names, stands in the brackets as before.
- **NEW.** OpenCAD2D.exe shows a start-up window while it loads, as AutoCAD does: a 600 by 340 window with the mark, the name, the
  version and the copyright, the step the start is at (Building the ribbon and palettes…, Reading settings…, Loading plugins…,
  Preparing Python…, Opening plan.dxf…, Starting Remote…, Opening the window…) and a bar that moves by the step, never back. It is drawn
  on a thread of its own, centred on the monitor the main window opens on, and closes when the main window has drawn, or at once when the
  start hands its file to an OpenCAD2D that is already running, or as soon as a question of the start is shown (an untrusted plugin, the
  packages of a C# plugin), which it would otherwise hide. A start with `--screenshot`, `--register` or `--unregister`, a test and
  a presenter hosted in another program show none (`CadAppHost.StartProgress` is null unless the app sets it). It does not slow the
  start (time to the main window's first draw, median of 6 runs: 2.00 s without, 1.91 s with, within noise).
- **NEW.** The main window opens where it was closed: the same size, place and monitor, maximised if it was. Kept in the
  settings file as `mainWindow`; a file with none opens the window as before. If that place is on no
  monitor now (a monitor unplugged, a lower resolution) or shows less than 100 pixels of the window, the window opens centred on the
  main monitor's work area; one half off the screen is pushed inside it. It is never started minimised.
- **FIXED.** The canvas has the keyboard after a drawing is made, opened or switched to, and after a dialog closes: a command typed
  after the first NEW reaches the command line with no click on the canvas first, as in AutoCAD. A box the user is typing in
  (the command line, a value of Properties) keeps the keyboard, also when the keyboard has left the window for a moment. A workspace
  hosted in another program, with no window of its own, takes the keyboard only for a drawing shown and only from within itself.
- **CHANGED.** Recent Input of the Command menu follows AutoCAD 2021 as measured in its window: it keeps 20 entries (it kept 10),
  stores a point as the absolute point it gave in the drawing's units however it was given (`@10,0` after `1,1` is `11.0000,1.0000`
  where it showed `@10.0000,0.0000`), keeps the points picked on the canvas too (it kept none), and offers nothing at Select
  objects (it offered "Selection set (2 items)"). A radius, offset or other distance prompt lists the distances typed at that
  command first, then, after a line, those typed at other commands and the distance of each point from the origin (CIRCLE 2,2 then
  the radius prompt offers 2.8284), and an angle prompt the same with the angles of the points. Input from a script, a LISP
  `(command)` and a menu macro is not kept, as in AutoCAD, nor what a Remote client, a tool of Python or the MCP feeds, nor the
  points SKETCH and REVCLOUD Freehand take from each move of the mouse. OFFSET's distance prompt keeps and offers the distances
  typed at it, as AutoCAD does (it offered points). The two corners of a window made at a command's Select objects (clicked, dragged or typed) are kept like any point; the implied
  window at the Command prompt keeps none.
- **NEW.** The INPUTHISTORYMODE variable, 0 to 15 and 15 as AutoCAD 2021 starts, kept in the settings of this machine: 2 offers the
  entries of the prompt's own kind, 4 those from other input in one list, 15 both with a line between, and 0, 1 or 8 hide Recent
  Input. Bit 1 is said to be the history of the command line and dynamic input and bit 8 markers for the recent points; neither is
  built, and AutoCAD 2021's menu shows no difference for them.
- **FIXED.** LENGTHEN Dynamic refuses an open lightweight polyline, an old-style 2D polyline, a 3D polyline and a spline with
  `Cannot LENGTHEN this object by dynamic point.` and asks the next object, as AutoCAD 2021 does (checked in its window); it ran the
  end on of a polyline. A closed polyline, a circle, a whole ellipse, a ray, a construction line and a text say `Cannot LENGTHEN this
  object.` in capitals (they said `Cannot lengthen this object.`), and so does a spline that Delta,
  Percent or Total would run on, where it said `Cannot lengthen this object: a spline is shortened, not run on.`
- **FIXED.** The Plot dialog (PLOT), PREVIEW, the Page Setup Manager (PAGESETUP) and the layout name -PLOT offers as its default take
  the current layout while a viewport of it is worked through (after MSPACE), as AutoCAD does with its current tab; they took
  Model, whose page setup they then showed and changed. -PAGESETUP already did. The corners the Window< button of the Plot dialog picks
  through that viewport are model points and are taken to where they stand on the paper (AutoCAD's -PLOT takes a window's corners as
  paper coordinates, checked in its console); they were kept as model coordinates, a window of the layout in the wrong place.
- **FIXED.** A save from the window or from QSAVE, SAVEAS or SAVE works out the fields of the drawing again with the session's system
  variables, as FIELDEVAL's save bit asks and AutoCAD does: a DIESEL field of `$(getvar,cdate)` or `$(getvar,expert)`, which the DXF
  header does not hold, kept the words it showed at the last edit and was written so. A variable neither the session nor the header
  holds (USERS1 to USERS5) cannot be worked out, and its field keeps the words it showed, at save and at REGEN, where it was written as
  `$(GETVAR,??)` once a session was asked.
- **FIXED.** BLOCK, -BLOCK and WBLOCK in a UCS that is turned make the block in the world axes, saying so, where the selection holds a
  REGION whose ACIS data the library cannot read (a spline-bounded one) or an MLINE whose style the drawing has not, as they do for a
  3DSOLID; they counted every REGION and MLINE as movable, and the edit failed with "not supported", taken back, no block.
- **FIXED.** -WBLOCK and WBLOCK of a 3DSOLID or another object the library cannot move (an unreadable REGION, an MLINE without its
  style), with a base point off the origin, or of a block with such an object whose base point is off the origin, write the file with
  the objects as they stand and the base point as the file's INSBASE; they said the block was defined in the world axes (in a turned
  UCS) and then failed with "Cannot write ...", in the world UCS and for a block as well. Convert to block says the world axes once,
  not twice.
- **FIXED.** A PDF of several sheets gives each page its own exact size where two sheets round to the same whole points: ISO A3 on
  its side (1190.5512 by 841.8898 points) and a sheet of 420.1 by 297 mm (1190.8346 by 841.8898) both come out of SkiaSharp as
  1191 by 842, and the second page took the first's size; each page's box is now set in its own page object.
- **FIXED.** A PDF (PLOT, EXPORTPDF, PUBLISH) is written in one piece, a temporary file beside it and the file replaced when whole,
  as the other files a user saves are; a write that failed halfway (a full disk) left a broken or empty PDF where the old one was.
- **FIXED.** -LAYOUT Delete of the layout that holds `*Paper_Space` leaves the layout that follows everything it had, as AutoCAD 2021
  does (checked in its console: with Layout1, handle 59, deleted from Layout1 and Layout2, handle 5E, viewport 166 and entity 16B,
  Layout2 is listed with the handle 5E, tab 2, the block `*Paper_Space`, its own sheet viewport 166, its own last active viewport and
  the entity on 16B). The layout that took the block got the deleted layout's sheet viewport (its grid, snap and paper view, and
  the window a plot of area Display uses) and new handles for its own viewports and entities, and kept the deleted layout's
  handle, so a sheet of a sheet set that named Layout1 found Layout2 for it without a word, and a publish of the set printed Layout2
  twice and never said Layout1's sheet was missing. Now Layout1's sheet is reported "Layout not found", Layout2 is published once,
  and Layout2's viewports and entities are on their own handles, also saved and read again. The layout also keeps its draw order (DRAWORDER), which went with the old block, and the deleted layout's
  draw order no longer stays on `*Paper_Space` naming erased entities; a layout that had no sheet viewport of its own gets a new one made
  from its own sheet, as AutoCAD does, where it kept the deleted layout's. Needs the core library 13.16.1.
- **FIXED.** -LAYOUT Delete of the only sheet leaves a new empty layout on the tab after the deleted one, named as AutoCAD 2021 names
  it (checked in its console): the first LayoutN that no layout has and none deleted in the session had, by the names they had when
  they went. Deleting Layout1 leaves Layout2 on tab 2 and deleting that one Layout3 on tab 3; a Layout1 renamed Plan and deleted
  leaves Layout1 on tab 2; it was always Layout1, on tab 1. The names deleted are kept for the session by the document, not saved in
  the file, and an Undo of the delete takes its name back out (checked in the console: Layout1 deleted and the delete undone, a
  later replacement may be named Layout1 again) and a Redo does not give it again (also checked there). The MCP tool delete_layout does the same.
- **FIXED.** The recall list of the command line (Up and Down) keeps the last 500 lines typed; it grew by every line of a session,
  those of Remote, the MCP and scripts among them, and kept them all.
- **FIXED.** Save As to another folder leaves the row of the file the drawing came from in the Drawings list (the full view), as the
  file is still on the disk; the row came back only at Refresh.
- **FIXED.** OK in Drafting Settings no longer rounds the polar increment angle to four places when the box was not touched: a
  POLARANG of 22.123456 was written back as 22.1235 by every OK. An OK that touches nothing writes back the very degrees
  the settings hold, so POLARANG 30 stays exactly 30.0.
- **FIXED.** An Attach dialog (external reference, image, PDF) whose scale box holds no number ("2,5x", an empty box), or 0,
  refuses OK and stays open, where it read the box as 1 without a word. It says it in the words of AutoCAD 2021's own dialogs,
  read from its resource files: "Invalid scale factor. Please enter non-zero numbers." for an external reference and "Invalid
  scale factor." for an image or a PDF. The insertion point boxes and the angle box do the same ("Invalid insertion point.",
  "Invalid rotation setting."), where they read as 0.
- **FIXED.** The Sheet Set Manager's Publish, Publish Dialog Box and eTransmit on a row the set's file no longer has say "The part
  ... is no longer in the sheet set: refresh the palette." and do nothing; with every row of the selection gone the selection was
  empty, which stands for the whole set, and the whole set was published or sent. The Open in drawing editor of New Sheet says "The sheet is
  no longer in the sheet set." where the sheet is not in the tree, adding "refresh the palette" only where the set still has it.
- **FIXED.** The other tiles of model space (-VPORTS 2 to 4) are drawn a quarter of a second after the last edit once drawing them
  took 50 ms or more, keeping their old pictures meanwhile; three tiles over 100 000 lines took about 0.4 s on the window's thread
  after every edit, so Undo held down or a script of edits was that much slower for each.
- **FIXED.** -LAYOUT Delete of the layout that holds `*Paper_Space` leaves the named views saved in it in no layout, and keeps the views
  of the layout moved into its place in that layout, as AutoCAD 2021 treats the views of a deleted layout (checked in its console:
  they stay in the VIEW table); the views of the deleted layout showed as the next layout's, and the next layout's as no one's.
- **FIXED.** OFFSET Through a point past an end of an open arc, ellipse, polyline or spline measures to the line tangent at that end,
  as AutoCAD 2021 does, where it measured to the end (or, for an arc, to the circle through the point): on the arc of radius 10
  about (0, 0) from 30 to 100 degrees, Through (12, -6) gives the arc of radius 7.3923 (it gave 21.4958), and Through (6, -12)
  makes nothing, as AutoCAD makes nothing; on the polyline (0, 0), (10, 0), (10, 10), Through (12, 14) gives (0, -2), (12, -2),
  (12, 10) (it gave y = -4.4721). A point whose nearest place is inside the curve gives the same as before. A polyline
  whose end vertex is given twice (FILLET Polyline leaves one after an arc) gives the same copy as without the repeat, on the
  side of the point, where the copy of a polyline (0, 0), (10, 0), (10, 10), (10, 10) went to the left whatever side the point
  stood. A vertex given twice in the middle does the same: on (0, 0), (10, 0), (10, 0), (2, 9), Through (12, 1) puts the
  copy on the side of the point as it does without the repeat, where it went to the other side.
- **FIXED.** CHANGE with ORTHOMODE on squares the line to the axes of the UCS, as AutoCAD does, not to the world's: with the UCS
  turned 30 degrees, LINE (0, 0) to (10, 0) given the point (9, -4) of the UCS ends at (9, 0) of the UCS (7.794, 4.5), where the end
  went level in the world. SNAPANG turns those axes, as AutoCAD 2021 does: with SNAPANG 20 and ORTHOMODE on, the same line given
  (9, -4) ends at (6.6616, 2.4246), along the snap's turned X axis from (0, 0). With an isometric snap (SNAPSTYL 1) the line is
  held along an axis of the isoplane (SNAPISOPAIR), as AutoCAD 2021 does, where it was held to the rectangular axes: LINE (0, 0)
  to (10, 0) given (9, -4) ends at (9, -5.1962) on the Left plane, (7.9641, -4.5981) on the Top and (0, -9.1962) on the Right,
  on the axis the way to the point lies nearer (an upright axis counted 1 and a slanted one the cosine of 30 degrees), at the
  place the line along the plane's other axis through the point meets it. SNAPANG turns the axes.
- **FIXED.** U says "Nothing to undo" once "Everything has been undone" has been said, until REDO puts a step again, as AutoCAD
  2021 does (checked in its console): LINE, LINE, U, U, U, U writes "LINE", "LINE", "Everything has been undone", "Nothing to
  undo"; under UNDO Control One, LINE, U, REDO, U, U writes "LINE" and "Everything has been undone", "LINE" and "Everything has
  been redone", "LINE" and "Everything has been undone", "Nothing to undo". It said "Everything has been undone" every time.
  UNDO Control One or None, which throw the list away, make the next U say "Nothing to undo" at once. UNDO Back follows the same
  rule: after "Everything has been undone" it asks "This will undo everything. OK?" again and says "Nothing to undo".
- **FIXED.** A request another program sends (Remote, the MCP, a Python tool) while a DCL dialog is up is refused at once, "OpenCAD2D
  is busy: a dialog is open in the app. Close it and try again.", as one is while the app waits for a pick: the dialog is modal to
  the whole app, and the work could open a window over it. A command already running keeps its own time limit; a save is still
  waited for.
- **FIXED.** WIPEOUT Polyline takes a closed old-style 2D POLYLINE of straight segments (it asked again with no word), puts the
  wipeout of a polyline with an elevation at that elevation (a LWPOLYLINE at 10 made a wipeout at Z 0), and says `Invalid polyline
  type selected.` and ends for a 3D polyline, a polyface mesh or a polygon mesh, as AutoCAD 2021 does.
- **FIXED.** TRIM and BREAK of a circle keep its handle: the ARC they leave is the circle's object (AutoCAD 2021: CIRCLE:181
  becomes ARC:181), so a group, an associative dimension or a Remote client that held the handle still holds it.
- **NEW.** LENGTHEN works on an old-style 2D POLYLINE and a 3D polyline (it said `Cannot lengthen this object.`): lengthening keeps
  the handle, shortening makes a new object, both as AutoCAD 2021 does; the end of (0, 0, 0), (10, 0, 0), (10, 10, 5) given
  Delta 3 goes to (10, 12.6833, 6.3416).
- **FIXED.** EXTEND of a polyline whose last segment has no length (a vertex given twice, as FILLET Polyline leaves one) no longer
  fails with `Cannot normalize a zero-length vector.` and undoes the objects extended before it: it says `Object does not intersect
  an edge.` and asks the next object, as AutoCAD 2021 does.
- **FIXED.** `entmod` of a CIRCLE with a negative radius writes `Invalid circle radius (-5.0000) defaulted to 1.0000.` and sets the
  radius to 1, and an ARC, with `entmake` too, the same with `arc`, as AutoCAD 2021 does (the radius stayed -5).
- **FIXED.** DIESEL (a DieselExpression field, `(menucmd "M=...")`) writes AutoCAD's words where a call cannot be worked out, each with
  a space either side: `$(foo)` is ` $(FOO)?? ` (it was empty), a call with too few or too many arguments ` $(STRLEN,??) `, a word where a
  number is needed ` $(+,??) ` or ` $(FIX,??) `, and `$(getvar,nosuch)` ` $(GETVAR,??) `. The comparisons take two numbers (`$(=,a,b)` is
  an error, not a text comparison), `and`, `or` and `xor` work bit by bit (`$(and,6,3)` is 2, it was 1), a number is the longest one at the
  start of the text (`1abc` is 1, an exponent has two digits so `1e400` is 1e40), and a name is taken as typed (` strlen` is no function);
  `$(fix,1e20)` is -2147483648 as AutoCAD's. A result from 1E16 up is written with eight places and an exponent (`$(*,1e9,1e9)` is
  `1.00000000E+18`) and one beyond a double is the error text (AutoCAD writes `0.00000000E+99`). A DIESEL field of a variable the drawing's header lacks (`$(getvar,cdate)`)
  keeps its words at open and save, and REGEN, plotting, ATTDEF, the attribute editors and Insert Field in a table cell read the session's variables
  (a new field shows the date, as AutoCAD does); `loginname` is the login.
- **FIXED.** A data link that grows or shrinks its table (Update, Link Cell) moves the references of the table's formulas with the
  rows and columns it adds or takes out, as inserting and deleting a row or column does (a formula that read A6 reads A8 after two rows
  are added above it).
- **FIXED.** A cell style a table uses is not deleted (Manage Cell Styles, Delete): "The cell style "Heavy" is used by 1 table and cannot
  be deleted." The table is left as it was, on an open layer or a locked one, as AutoCAD 2021 refuses it (checked in its console:
  `AcDbTableStyle::deleteCellStyle` answers eCannotBeErasedByCaller and `isCellStyleInUse` is true once a cell names the style, whatever
  the layer); give the cells another cell style (or By Row/Column) first. Deleting a cell style used to rewrite the cells of every table
  that named it, on locked layers and outside the working set of a reference edited in place as well, and gave them back to their row.
- **FIXED.** A number in scientific form (`3e9`, `1.5E-3*2`, `2E+2`) is read in a field's `\AcExpr` and in a table formula; it was "not a
  number" (`####`).
- **FIXED.** `cvunit` converts temperatures (kelvin, celsius or centigrade, rankine, fahrenheit) with AutoCAD's own factors and offsets:
  `(cvunit 100 "celsius" "fahrenheit")` is 212.0 (it was `nil`).
- **FIXED.** `done_dialog` called by an action that made another dialog with `new_dialog` ends the dialog of the action, not the new
  one (which it left alone, so that the dialog stayed open and the call gave `(0 0)`).
- **FIXED.** `write-char` of the two halves of a character beyond plane 0 writes the one character (it wrote each half alone, U+FFFD in
  UTF-8); a first half that nothing follows is written alone when the file is closed.
- **FIXED.** `angtos` in surveyor's units at precision 0 writes AutoCAD's letters: only a bearing of 89d30' to 89d31' from north or south is
  `E` or `W` (`(angtos 0.0087 4 0)` is `"E"`, it was `"N 90d E"`), and the quarters are `"N 90d E"`, `"N 0d W"`, `"S 90d W"` and `"S 0d E"`
  (they were `"E"`, `"N"`, `"W"` and `"S"`). The side is that of the angle as given: `(angtos 3.14159265358979 4 0)`, a hair under pi, is
  `"N 90d W"`.
- **FIXED.** `vla-Item` of a selection set no longer reads every member for each call: 1000 calls over a set of 20 000 lines took 2.4 s
  and take 22 ms (the list of members is kept until the set or the drawing's entities change, and after an undo it is made again).
- **FIXED.** BLOCK, -BLOCK and WBLOCK in a UCS other than the world's define the block in the axes of the UCS, as AutoCAD 2021 does
  (checked in its console): in UCS Z 90 a line drawn from 0,0 to 10,0 is stored from (0, 0) to (10, 0) in the block, where it was stored
  along the world's X as (0, 10), and an INSERT put later in that UCS at rotation 0 shows the block as it was drawn. The reference that
  Convert to block leaves is turned by the UCS (rotation 90) so that the drawing looks unchanged, and a file WBLOCK writes holds its
  objects in the UCS axes with the base point at its origin. ATTREDEF defines its new block the same way and puts each reference at the
  rotation of the old one, as AutoCAD's routine does. A UCS that only moves the origin changes nothing.
  A selection holding a 3DSOLID, a BODY, a surface, a mesh or a proxy, which the library cannot move, makes its block in the world axes and says
  so (`A 3DSOLID cannot be turned to the axes of the UCS: the block is defined in the world axes.`) rather than failing.
- **FIXED.** BATTMAN keeps the values of a renamed tag when the rename is applied first and synchronized after: Apply with "Apply
  changes to existing references" off, then Sync in the same dialog (or after Select block), gives each INSERT the value of the tag it
  had, where it gave the new tag its default and dropped the old attribute.
- **FIXED.** GROUPEDIT on an object in more than one group asks `Object is a member of more than one group [Accept/Next] <Accept>` as
  UNGROUP does (checked in AutoCAD 2021's console), the groups offered by name, and edits the one reached; it took the first group in
  the dictionary's order without asking.
- **FIXED.** HATCHSETORIGIN and the Origin option of -HATCHEDIT and the Hatch Editor on a hatch whose pattern is a user's (a file of its
  own name on the support path, ZIGLINE in ZIGLINE.pat) lay its lines from the real origin: the pattern is read from its file, where
  it was taken to have been laid from (0, 0), so a hatch laid from (10, 5) and set to (0, 0) did not move.
- **FIXED.** DesignCenter's Open Drawings tab copies a block out of the drawing as it is when the item is copied: a block redefined
  (or an edit undone) after the tab was filled came over as the old definition, from a copy read once.
- **FIXED.** Turning "Allow other programs to connect" off and on again quickly, or restarting the Remote server of a process, no
  longer fails with `The pipe OpenCAD2D.<pid> could not be made: Windows error 5`: a client's connection waited in a read that closing
  its handle does not end, and kept the name of the pipe for as long as the client stayed, so a server started in its place could not
  take it (2 of 3 runs of a loop of 100 stops and starts with a client connected failed, 8 of 8 pass now). `Stop` cancels the reads first,
  and a client's read that it cancels is the end of that connection in the log, no longer a warning with a stack.
- **FIXED.** The Remote client reads a number exactly over the whole range of a double on .NET Framework (it had left everything
  beyond 1E290 and under 1E-290, and every subnormal, to the runtime's parser, which read 2.4703282292062327E-324 as 4.94E-324):
  300 000 random numbers of 1E-345 to 1E311 read to the bits .NET 8 gives, and only a number past 1.8E308 is left to the runtime.
- **FIXED.** A picture of a plot, a preview or a render between two frames of the canvas no longer lets go of the pictures of the
  canvas's scene (over the cache's cap they were decoded again at the next frame): each renderer has a scene of its own in the cache of
  decoded pictures, and the scene of a renderer that is disposed, or that nobody disposes and is collected, is let go like any picture
  (the plot preview disposes its renderer when it closes: its pictures stayed over the cap for good).
- **FIXED.** `run_many` runs a function of a tool folder the app imports by its path (a folder named `json`, or `Stairs.v2`) in worker
  processes, with a `timeout` too, instead of refusing it: the function is pickled as the place of its folder, and the worker imports
  the folder there.
- **FIXED.** Closing the app within 5 s of Esc on a tool command that does not stop no longer waits the 5 s for the tool: the tool is
  still in the command, and cannot hear of the unload before it is out of it, so it is ended at once as one in the middle of a command is.
- **FIXED.** Printing no longer draws the sheet once for each band of the page: it is drawn once and played into each band, and each band
  goes to Windows as its pixels, not as a PNG written and read again (an A3 of 60 000 objects took 2.4 s, now 1.0 s; the pixels are the
  same but for the antialiasing of 93 edge pixels in a band of 4 million, a level or two apart).
- **FIXED.** -PLOT's prompts and refusals are AutoCAD 2021's words, checked in its console: a layout, paper size, plot style table or
  page setup that is not there is `<x> not found.`, a scale or an offset that is not one `<x> not a valid scale.` or `<x> not a valid
  offset.`, the plot style prompt is `Enter plot style table name or [?] (enter . for none)`, the last two prompts are `Save changes to
  page setup [Yes/No]? <N>` and `Proceed with plot [Yes/No] <Y>:`, `?` lists under `Layout(s) in drawing:`, `Available plot devices.`,
  `Available media sizes.` and `Available plot style tables.` (each name in quotes, as AutoCAD writes them), and the plot area Layout
  offers no Center for the offset.
- **NEW.** -PAGESETUP, the command-line page setup of AutoCAD 2021: the questions of -PLOT's detailed configuration from the output
  device on, for the current layout (the Model tab or the layout shown, even with a viewport worked through), kept in it as one undo
  step; nothing is plotted.
- **FIXED.** The test of the Windows clipboard (a watcher asking for the text while a copy is made) runs only where `OPENCAD2D_CLIPBOARD_TEST=1`
  (the GitHub build sets it): it wrote the real clipboard of whoever ran the suite, and lost a picture or files they had copied. The
  test that counts the folders `--screenshot` leaves under the temporary folder looks only at those of its own runs, which have a
  temporary folder of their own; it failed when another check's screenshot ran at the same time.
- **FIXED.** A settings file (and the plugin startup list) in UTF-16, with or without a byte order mark, that holds an escaped quote
  (`"Fancy\"Sans"`) is read, not taken for cut off: the check that tells a file cut short by a crash looked at bytes, so the byte
  after a backslash was half of the quote it escapes, and the file was copied aside as `.bad` and replaced by the defaults.
- **FIXED.** The files a user saves or exports that hold work of their own are written in one piece, a temporary file beside them and
  the file replaced when whole, as the settings are: a new workbook and a data extraction (.xlsx, .csv, .txt), the CSV of a data link,
  a data extraction settings file (.dxe), the list of named selection filters, the custom spelling dictionary after a word is deleted,
  a plot style table (.ctb, .stb), a plot stamp parameter file (.pss), a publish list (.dsd), a layer state export (.las), a layout
  template (-LAYOUT Save as, .dwt and .dwg) and the registry file of `vl-registry-write`. A text no XML holds (a control character) in a cell used to leave the user's workbook cut off
  once the write had begun; it now fails the write and leaves the old file. Where the folder lets the file be changed but no file be
  made in it (a share's access list), the file is written in the system's temporary folder and its bytes copied over the file, as a
  plain write would, so a text no XML holds leaves the old file there too. Exports that make a new file of a drawing (pictures,
  reports) are written as before.
- **CHANGED.** Whether a TIFF is bitonal, which building the display asks for every IMAGE, is read from the file's header and its first
  directory (4 KiB pages, a seek to the directory at the end of a scan) and not from the whole file: for a scan of 200 MB the answer takes
  under 1 ms, where reading it took 87 ms with the file cached and the file's size from the disk without (up to 1 GB held in memory).
  The result is the same.
- **CHANGED.** UNDO Control None and One keep no copy of the drawing for steps that can no longer be undone, so 40 edits under None hold
  one drawing in memory and under One two (under All 41). REDO is off under None as AutoCAD 2021 has it (`REDO command disabled. Use
  UNDO C to turn it on.`); under One it puts the step just undone back, as AutoCAD 2021 does, and says `Nothing to redo` for a step
  undone before One was set, which setting One forgets. Under One a REDO leaves only the step redone to undo.
- **FIXED.** A viewport configuration changed (-VPORTS Save, Restore, Delete, a split, RENAME) in the same step as an edit of the drawing
  (a RENAME that renames a configuration and a layer, a routine's command) is taken back by U and put again by REDO with it, and by a
  command that is cancelled or fails; the configuration kept its new value before.
- **FIXED.** `DxfDatabase.Filename` follows a Save As, DXF or DWG (a DXF is written through a stream, which left the path of the file
  the drawing was opened from), so a relative path of an external reference is checked against the folder saved to, and it stays on the
  drawing after U, REDO and a command that is cancelled, which read the drawing back from bytes (it was lost there, after Open too), and a REDO after a Save As keeps the new path, not the one the drawing had when the undo left it; it takes
  GeometryHelper 13.16.1.
