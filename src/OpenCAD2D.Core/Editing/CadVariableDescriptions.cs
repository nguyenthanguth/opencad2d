using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// One short line on what each system variable is for, in OpenCAD2D's own words, for the System Variables window and the
    /// MCP's <c>get_variables</c>: what the value holds and what it does to the drawing, with a measured example where one
    /// helps ("at 50 a dash is fifty times longer"). Lengths are in drawing units, millimetres in a metric drawing.
    /// </summary>
    internal static class CadVariableDescriptions
    {
        private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>(
            StringComparer.Ordinal
        )
        {
            // The version, the program and what runs.
            ["ACADVER"] =
                "The version of AutoCAD whose behaviour OpenCAD2D follows, as a text. Programs read it to choose a code path.",
            ["PRODUCT"] = "The name of the program: OpenCAD2D. A routine tells OpenCAD2D from AutoCAD by it.",
            ["PROGRAM"] =
                "The name of the program's executable, as AutoCAD gives it, so that routines written for AutoCAD take their usual path.",
            ["PLATFORM"] = "The operating system the program runs on, as a text.",
            ["CMDACTIVE"] =
                "What runs now, as a sum: 1 a command, 2 a transparent command inside it, 4 a script. 0 when the command line is idle.",
            ["CMDNAMES"] =
                "The names of the commands that run now, the one inside another after a slash, as LINE'ZOOM. Empty when none runs.",
            ["ACADLSPASDOC"] =
                "Whether acad.lsp is loaded into every drawing that is opened (1) or into the first one only (0).",
            ["LISPINIT"] =
                "Whether AutoLISP starts clean for each drawing (1) or keeps its functions from one drawing to the next (0).",
            ["ERRNO"] =
                "The error number the last failing AutoLISP function left, 0 at the start. A routine reads it and may set it.",
            ["EXPERT"] =
                "Confirmation prompts skipped, 0 to 5: 1 the current layer off, 2 block redefine and file replace (SAVEAS, SAVE, -WBLOCK), 3 linetype reload or overwrite, 4 named UCS, viewport or view replace, 5 dimension style redefine.",
            ["EXPLMODE"] =
                "Whether EXPLODE and XPLODE explode non-uniformly or negatively scaled block references (1, default) or refuse them (0).",
            ["QAFLAGS"] =
                "Bit 1: EXPLODE called by a routine takes a whole selection and waits for Enter; without it, one object and no Enter.",
            ["CMDECHO"] =
                "1 echoes the prompts and answers of a command a routine runs to the command line; 0 keeps it quiet.",
            ["CMDDIA"] = "1 opens a dialog where a command has one, 0 asks on the command line.",
            ["FILEDIA"] = "1 opens a file dialog to ask for a file name, 0 asks for the name on the command line.",
            ["RE-INIT"] =
                "Re-initializes settings by bit flag (0 to 31, reads back as 0): bit 16 reloads command aliases from acad.pgp.",
            ["NOMUTT"] = "1 silences the messages commands write while a routine runs; 0 writes them.",
            ["MENUECHO"] = "What a menu macro echoes to the command line, as a sum of bits. Kept as AutoCAD keeps it.",
            ["HIGHLIGHT"] = "1 shows the objects you select highlighted, 0 shows them plain.",
            ["BLIPMODE"] =
                "1 leaves a small cross at each point picked, 0 leaves none. OpenCAD2D keeps the value without marks.",
            ["SECURELOAD"] =
                "How strictly a routine file is checked before it loads: 0 loads any, 1 only from trusted folders, 2 asks.",
            ["TRUSTEDPATHS"] = "The folders a routine file may load from without a question, parted by semicolons.",
            ["LEGACYCODESEARCH"] =
                "1 lets a routine be found in the old way, by the folder you are in; 0 searches only the trusted ones.",
            ["UNDOCTL"] =
                "The state of Undo, as a sum: 1 on, 2 one step only, 4 automatic, 8 a group open, 16 combine, 32 layer.",
            ["UNDOMARKS"] = "The number of marks currently placed in the Undo control stream by UNDO Mark.",
            ["DATE"] =
                "The date and time now, as a Julian date with the time as a fraction of a day, such as 2461374.9263.",
            ["CDATE"] = "The date and time now, as a number: 20261130.101349 is the 30th of November 2026 at 10:13:49.",
            ["MILLISECS"] = "The milliseconds since Windows started, a whole number: 60875781 is 16.9 hours.",
            ["TDCREATE"] = "When the drawing was made, as a Julian date in local time.",
            ["TDUCREATE"] = "When the drawing was made, as a Julian date in universal time.",
            ["TDUPDATE"] = "When the drawing was last saved, as a Julian date in local time.",
            ["TDUUPDATE"] = "When the drawing was last saved, as a Julian date in universal time.",
            ["TDINDWG"] = "How long the drawing has been open for editing in total, in days: 0.5 is twelve hours.",
            ["TDUSRTIMER"] = "How long the user timer has run, in days.",

            // The drawing, its place and what is open.
            ["DWGCODEPAGE"] =
                "The code page of the system's text, such as ANSI_1252, whatever the drawing says it was made with.",
            ["DBMOD"] = "What is not saved yet: 0 nothing, 4 variables of the drawing, 5 objects too.",
            ["DWGTITLED"] = "1 once the drawing has a file, 0 for a new drawing not saved yet.",
            ["SAVENAME"] = "The file the drawing was last saved to since it was opened; empty before a save.",
            ["SAVEFILE"] = "The copy autosave last wrote of the drawing; empty where it wrote none.",
            ["TEMPPREFIX"] = "The folder of temporary files, ending with a backslash.",
            ["LOGINNAME"] = "The user's name in Windows.",
            ["DWGNAME"] =
                "The file name of the drawing, such as plan.dxf. A drawing not yet saved has its working name.",
            ["FONTALT"] = "The font used for one that is not found; a big font may follow it after a comma.",
            ["FONTMAP"] = "The font mapping file, which names the font to use in place of another; empty is none.",
            ["DWGPREFIX"] = "The folder the drawing's file is in, ending with a backslash.",
            ["HYPERLINKBASE"] =
                "The folder or web address relative hyperlinks in the drawing start from, such as C:\\Plans or https://example.com/base/; empty uses the drawing's folder.",
            ["CTAB"] = "The name of the tab shown: Model, or the name of a layout.",
            ["CVPORT"] =
                "The identification number of the current viewport: 1 on paper space, or 2 and above for an active model-space or floating viewport.",
            ["LAYOUTREGENCTL"] =
                "How the display list is cached when switching tabs: 0 regenerates each switch, 1 caches Model and the last layout, 2 caches Model and all layouts. OpenCAD2D keeps the value but does not act on it: a tab is shown from what is already drawn.",
            ["LAYOUTTAB"] = "1 shows the Model and layout tabs at the foot of the drawing area, 0 hides them.",
            ["FILETABSTATE"] = "1 while the file tabs (FILETAB) are shown, 0 while they are hidden; read only.",
            ["FILETABPREVIEW"] = "1 shows pictures of a drawing's spaces over its file tab, 0 their names.",
            ["FILETABTHUMBHOVER"] = "0: hovering a preview does not show the drawing on the canvas; read only.",
            ["STARTMODE"] = "1 shows the Start tab first among the file tabs, 0 leaves it out.",
            ["TRANSPARENCYDISPLAY"] = "1 draws the transparency of objects, layers and viewports on screen.",
            ["MAXACTVP"] =
                "The maximum number of viewports that can be active at one time in a layout, 2 to 64. OpenCAD2D keeps the value but does not act on it: every viewport that is on is drawn.",
            ["TILEMODE"] = "1 shows model space, 0 shows a layout.",
            ["REFEDITNAME"] = "The name of the reference being edited in place with REFEDIT; empty when none is.",
            ["SSFOUND"] = "The sheet set file the drawing belongs to; empty when it belongs to none.",
            ["SSLOCATE"] = "1 opens the sheet set a drawing belongs to when the drawing opens, 0 does not.",
            ["SSMAUTOOPEN"] =
                "1 opens the Sheet Set Manager by itself when a drawing of a sheet set opens, 0 leaves it closed.",
            ["SSMPOLLTIME"] = "The seconds between two checks of the sheet set's status, 20 to 600.",
            ["SSMSHEETSTATUS"] = "How the Sheet Set Manager keeps the status of the sheets up to date, 0 to 2.",
            ["SSMSTATE"] = "Whether the Sheet Set Manager is open (1) or closed (0).",
            ["SHOWPAGESETUPFORNEWLAYOUTS"] =
                "1 opens the Page Setup dialog when a new layout is made, 0 makes the layout without it.",
            ["EXPORTEPLOTFORMAT"] = "The default file format of -EXPORT: 0 PDF, 1 DWF, 2 DWFx, 3 current.",
            ["EXPORTMODELSPACE"] = "What -EXPORT exports from model space by default: 0 Display, 1 Extents, 2 Window.",
            ["EXPORTPAPERSPACE"] = "What -EXPORT exports from a layout by default: 0 current layout, 1 all layouts.",

            // Units and measuring.
            ["INSUNITS"] =
                "The unit the drawing is in: 0 unitless, 1 inches, 2 feet, 4 millimetres, 5 centimetres, 6 metres. Blocks are scaled by it when inserted.",
            ["INSUNITSDEFSOURCE"] =
                "The default source content units (0 to 24, 1 inches at the start) used when inserting a unitless block or external reference.",
            ["INSUNITSDEFTARGET"] =
                "The default target drawing units (0 to 24, 1 inches at the start) used when inserting a block or external reference into a unitless drawing.",
            ["LUNITS"] =
                "How lengths are written: 1 scientific, 2 decimal, 3 engineering, 4 architectural, 5 fractional.",
            ["LUPREC"] = "The decimal places a length is written to, 0 to 8: at 2 a length of 12.5 is written 12.50.",
            ["AUNITS"] =
                "How angles are written: 0 decimal degrees, 1 degrees minutes seconds, 2 grads, 3 radians, 4 surveyor's units.",
            ["AUPREC"] = "The decimal places an angle is written to, 0 to 8.",
            ["ANGBASE"] =
                "The direction of angle 0, in the angle units of the drawing. 0 is east; 90 makes north angle 0.",
            ["ANGDIR"] = "0 counts angles anticlockwise, 1 clockwise.",
            ["UNITMODE"] =
                "1 shows fractions and feet-and-inches as they were typed, 0 spaced out. OpenCAD2D keeps the value but does not act on it.",
            ["MEASUREMENT"] = "1 uses the metric hatch patterns and linetypes, 0 the imperial ones.",
            ["DISTANCE"] = "The distance DIST measured last, in drawing units.",
            ["AREA"] = "The area AREA measured last, in square drawing units.",
            ["PERIMETER"] = "The perimeter, or length, AREA or LIST measured last, in drawing units.",
            ["LASTANGLE"] =
                "The angle the last line or arc drawn ran at, at its end, in the angle units of the drawing.",
            ["LASTPOINT"] =
                "The last point given, in the current coordinate system. A relative point such as @10,0 is measured from it.",

            // The view and the limits of the drawing.
            ["EXTMIN"] =
                "The lower-left corner of everything drawn in the current space, in world coordinates. ZOOM Extents works it out again.",
            ["EXTMAX"] = "The upper-right corner of everything drawn in the current space, in world coordinates.",
            ["LIMMIN"] = "The lower-left limit of the drawing, as x,y. A drawing of 420 by 297 millimetres has 0,0.",
            ["LIMMAX"] = "The upper-right limit of the drawing, as x,y: 420,297 for an A3 sheet in millimetres.",
            ["LIMCHECK"] = "1 refuses a point outside the limits, 0 allows it.",
            ["WSAUTOSAVE"] = "1 saves what changes in the window into the current workspace, 0 does not.",
            ["WORKSPACELABEL"] = "1 writes the workspace's name beside the gear of the status bar, 0 does not.",
            ["WSCURRENT"] = "The name of the workspace in use; setting it arranges the window as that one.",
            ["RIBBONSTATE"] = "1 while the ribbon is shown, 0 while it is hidden.",
            ["MENUBAR"] = "0 or 1, kept for routines that set it; there is no menu bar to show.",
            ["VIEWCTR"] = "The point at the centre of the view, in the current coordinate system.",
            ["VIEWSIZE"] = "The height of the view, in drawing units.",
            ["INSBASE"] =
                "The base point of the drawing, which is the point it is placed by when inserted as a block into another.",
            ["ELEVATION"] =
                "The height above the plane of the drawing that new objects take. OpenCAD2D keeps the value but does not draw by it.",
            ["THICKNESS"] = "The thickness new objects take along Z. OpenCAD2D keeps the value but does not act on it.",
            ["UCSICON"] =
                "How the UCS icon is shown, as a sum of bits: 1 shown, 2 at the origin of the current coordinate system.",
            ["UCSSELECTMODE"] = "1 allows selecting the UCS icon, 0 locks it; OpenCAD2D keeps the setting for UCSMAN.",
            ["UCSVP"] =
                "1 saves the UCS per viewport, 0 shares the active UCS; OpenCAD2D keeps the setting for UCSMAN.",
            ["UCSFOLLOW"] =
                "1 switches to the plan view whenever the UCS changes, 0 keeps the view; OpenCAD2D keeps the setting for UCSMAN.",
            ["UCSNAME"] = "The name of the current user coordinate system; empty when it is not a saved one.",
            ["UCSORG"] = "The origin of the current user coordinate system, in world coordinates.",
            ["UCSXDIR"] = "The direction of the X axis of the current user coordinate system, in world coordinates.",
            ["UCSYDIR"] = "The direction of the Y axis of the current user coordinate system, in world coordinates.",
            ["ORTHOMODE"] = "1 holds the cursor to horizontal and vertical moves, as F8 does; 0 lets it go any way.",
            ["SNAPMODE"] = "1 holds the cursor to the snap points, as F9 does; 0 lets it go freely.",
            ["GRIDMODE"] = "1 shows the grid, as F7 does; 0 hides it.",
            ["SNAPUNIT"] = "The spacing of the snap points, as x,y: 10,10 snaps to every ten units.",
            ["GRIDUNIT"] = "The spacing of the grid, as x,y. 0,0 takes the spacing of the snap.",
            ["SNAPBASE"] = "The point the snap grid and the grid start from, as x,y.",
            ["SNAPANG"] = "The angle the snap grid and the grid are turned by, in the angle units of the drawing.",
            ["SNAPSTYL"] = "0 a rectangular snap grid, 1 an isometric one.",
            ["SNAPISOPAIR"] = "The isometric plane the cursor works in: 0 left, 1 top, 2 right. F5 goes round them.",
            ["SNAPTYPE"] = "0 snaps to the grid, 1 snaps along the polar angles (PolarSnap).",
            ["SNAPGRIDLEGACY"] = "1 keeps the cursor on the snap grid at all times, 0 only while a point is asked.",
            ["GRIDMAJOR"] = "How many grid lines lie between two major lines: 5 draws a heavier line at every fifth.",
            ["GRIDDISPLAY"] =
                "What the grid shows, as a sum of bits: 1 beyond the limits, 2 adaptive, 4 subdivided, 8 follows the user coordinate system.",
            ["GRIDSTYLE"] =
                "Where the grid is drawn as dots rather than lines, as a sum of bits: 1 model space, 2 block editor, 4 sheet and layout.",
            ["POLARANG"] = "The step of the polar angles, in degrees: at 15 the cursor catches 0, 15, 30 and so on.",
            ["POLARMODE"] =
                "How polar tracking works, as a sum of bits: 1 from the last segment, 2 tracks every polar angle, 4 uses the additional angles, 8 needs Shift.",
            ["POLARADDANG"] = "Extra polar angles, up to ten, parted by semicolons, such as 22.5;37.",
            ["POLARDIST"] =
                "The step along a polar angle when the snap is polar, in drawing units. 0 uses the snap spacing.",
            ["AUTOSNAP"] =
                "What the snaps show, as a sum of bits: 1 the marker, 2 the tooltip, 4 the magnet, 8 polar, 16 object tracking, 32 the tracking tooltips.",
            ["DYNMODE"] =
                "Dynamic input: 1 at the pointer, 2 dimensions, 3 both, 0 off. A negative value is off, and F12 brings it back.",
            ["DYNPROMPT"] =
                "1 shows command prompting and command input near the crosshairs while dynamic input is on, 0 hides them.",
            ["OSMODE"] =
                "The running object snaps, as a sum of bits: 1 end, 2 mid, 4 centre, 8 node, 16 quadrant, 32 intersection, 64 insertion, 128 perpendicular, 256 tangent, 512 nearest. 16384 keeps them ticked but off.",
            ["OSNAPZ"] =
                "Whether object snaps work at the elevation of the drawing (1) or at the height of the object (0).",
            ["OSNAPCOORD"] =
                "Whether coordinates typed on the command line override running object snaps: 0 snaps override, 1 keyboard overrides, 2 keyboard overrides except scripts.",
            ["OSOPTIONS"] =
                "Object snap options, as a sum of bits: 1 ignores hatch objects, 2 ignores negative Z with Dynamic UCS, 4 ignores dimension extension line endpoints.",
            ["QPMODE"] =
                "Quick Properties: 1 shows the panel for any objects selected, 2 only for kinds with their own quick-property list; 0 and below keep it off.",
            ["QPLOCATION"] = "Where the Quick Properties panel goes: 0 by the cursor, 1 where it was left.",
            ["ZOOMFACTOR"] =
                "How far one step of the mouse wheel zooms, 3 to 100. 60 is a step of one and a half times.",
            ["ZOOMWHEEL"] = "0 zooms in when the wheel turns forward, 1 reverses it.",

            // Picking, selecting and grips.
            ["USERS1"] = "A text kept for programs while the drawing is open; it is not saved.",
            ["USERS2"] = "A text kept for programs while the drawing is open; it is not saved.",
            ["USERS3"] = "A text kept for programs while the drawing is open; it is not saved.",
            ["USERS4"] = "A text kept for programs while the drawing is open; it is not saved.",
            ["USERS5"] = "A text kept for programs while the drawing is open; it is not saved.",
            ["PICKBOX"] = "The size of the pick box, the square on the cursor that picks objects, in pixels.",
            ["PICKADD"] = "1 adds what you pick to the selection, 0 replaces the selection with it.",
            ["PICKAUTO"] =
                "A sum: 1 a click on empty space starts a selection window (implied windowing), 2 a window may start on an object, 4 a press and drag draws a lasso. 5 by default, as AutoCAD 2021.",
            ["PICKDRAG"] =
                "How a selection window is made: 0 by two clicks, 1 by pressing and dragging, 2 either, with a lasso on a press and drag (PICKAUTO's 4). 2 by default, as AutoCAD 2021; Options' Window selection method sets it.",
            ["PICKFIRST"] = "1 lets you select objects before the command, 0 asks only after it starts.",
            ["PICKSTYLE"] =
                "1 selects a whole group when one of its members is picked, 2 selects the hatch with its boundary, 3 both.",
            ["APERTURE"] = "The size of the box the object snap looks for a point in, in pixels, 1 to 50.",
            ["GRIPS"] =
                "Whether grips are shown on selected objects: 0 hides grips, 1 shows grips, 2 also shows polyline segment midpoint grips.",
            ["GRIPOBJLIMIT"] =
                "Suppresses all grips when more than this many objects are selected, 0 to 32767. 0 always shows grips.",
            ["GRIPSUBOBJMODE"] = "Whether grips become hot when subobjects are selected, as a sum of bits, 0 to 3.",
            ["GRIPSIZE"] = "The size of a grip, the small square on a selected object, in pixels.",
            ["GRIPMULTIFUNCTIONAL"] =
                "How a multi-functional grip shows its options, as a sum: 2 a menu when the cursor rests on it, 1 Ctrl to cycle. 3 is both.",
            ["GRIPCOLOR"] = "The colour index of unselected grips, 1 to 255.",
            ["GRIPHOT"] = "The colour index of selected (hot) grips, 1 to 255.",
            ["GRIPHOVER"] = "The colour index of a grip under the cursor, 1 to 255.",
            ["GRIPCONTOUR"] = "The colour index of the outline drawn round a plain grip, 1 to 255.",
            ["GRIPDYNCOLOR"] = "The colour index of a dynamic block's custom grips, 1 to 255.",
            ["GRIPTIPS"] = "1 shows grip tips when the cursor hovers over dynamic block or custom grips, 0 hides them.",
            ["CENTERMT"] =
                "Controls how grips stretch horizontally centred MTEXT: 0 moves the centre and keeps the opposite edge, 1 keeps the centre and stretches both sides.",
            ["SELECTIONCYCLING"] =
                "0 and negative off (negative keeps the list-box choice), 1 cycles through overlapping objects with Shift+Space, 2 also shows the selection list box.",
            ["SELECTIONPREVIEW"] =
                "When objects highlight under the cursor or a selection box, as a sum: 1 when no command is active, 2 when a command asks for objects, 3 both, 0 off.",
            ["DRAGMODE"] =
                "Whether the objects a command drags are drawn under the cursor: 2 drags them. 0 and 1 drag nothing: 1 is AutoCAD's only when DRAG is typed, and there is no DRAG. 2 by default; kept by the app.",
            ["DRAGP1"] =
                "Regen-drag input sampling rate, 0 to 32767, 5000 by default as AutoCAD 2021. OpenCAD2D keeps the value for a routine and draws its drag as it does.",
            ["DRAGP2"] =
                "Fast-drag input sampling rate, 0 to 32767, 10 by default as AutoCAD 2021. OpenCAD2D keeps the value for a routine and draws its drag as it does.",
            ["SELECTIONEFFECT"] =
                "1 draws what the cursor is on with a glow, 0 without it, 1 by default as AutoCAD 2021; selected objects are drawn as they were.",
            ["SELECTIONAREA"] =
                "1 fills the window and crossing selection areas, 0 leaves them unfilled. 1 by default, as AutoCAD 2021; the canvas fills them as it did.",
            ["SELECTIONAREAOPACITY"] =
                "The opacity of the selection area, 0 to 100 percent, 25 by default as AutoCAD 2021. OpenCAD2D keeps the value for a routine.",
            ["COMMANDPREVIEW"] =
                "1 previews the result of TRIM, EXTEND, BREAK, OFFSET, FILLET, CHAMFER and BLEND while they wait for the pick, 0 shows no preview. 1 by default, as AutoCAD 2021.",
            ["PREVIEWCREATIONTRANSPARENCY"] =
                "The transparency of the preview of an object about to be made, 0 to 90 percent, 60 by default as AutoCAD 2021. OpenCAD2D keeps the value for a routine.",
            ["DYNPIFORMAT"] =
                "How pointer input shows a second point: 0 polar (distance and angle), 1 Cartesian (X and Y). 0 by default, as AutoCAD 2021; kept for a routine.",
            ["DYNPICOORDS"] =
                "Whether pointer input reads a coordinate as relative (0) or absolute (1). 0 by default, as AutoCAD 2021; kept for a routine.",
            ["DYNPIVIS"] =
                "When pointer input shows: 0 only once a value is typed, 1 while a command asks for a point, 2 always. 1 by default, as AutoCAD 2021; kept for a routine.",
            ["DYNDIVIS"] =
                "How many dimensional input fields show while a grip is stretched: 0 one (the first, or the one Tab has reached; Tab goes through all that DYNDIGRIP names), 1 the first two, 2 all that DYNDIGRIP names. 1 by default, as AutoCAD 2021.",
            ["DYNDIGRIP"] =
                "Which dimensional input fields show while a grip is stretched, bits 0 to 31: 1 result length, 2 length change, 4 absolute angle, 8 angle change, 16 arc radius. 31 by default, as AutoCAD 2021.",
            ["DYNTOOLTIPS"] =
                "1 shows the tooltips of dynamic input, 0 hides them. 1 by default, as AutoCAD 2021; kept for a routine.",
            ["DYNINFOTIPS"] =
                "1 shows the extra tips of dynamic input, as the keyword list at the pointer, 0 hides them. 1 by default, as AutoCAD 2021; kept for a routine.",
            ["PREVIEWFILTER"] =
                "What selection preview and the highlight under the cursor leave out, bits 0 to 63: 1 locked layers, 2 external references, 4 tables, 8 multiline text, 16 hatches, 32 groups. 3 by default.",
            ["MATCHMODE"] =
                "The properties copied by MATCHPROP, as a sum of bits from 0 to 262143 (default 262143, all on).",
            ["SELECTSIMILARMODE"] =
                "The properties an object must share to be selected by SELECTSIMILAR, as a sum of bits.",
            ["SETBYLAYERMODE"] =
                "What SETBYLAYER changes, as a sum of bits: colour, linetype, lineweight, material, plot style, transparency.",
            ["CLIPROMPTLINES"] = "How many of the last lines stand above the floating command line, 0 to 50.",
            ["CLISTATE"] = "1 while the command line is shown, floating or docked, 0 while it is hidden.",
            ["INPUTSEARCHDELAY"] =
                "The milliseconds the command line waits before it lists what matches the text typed, 100 to 10000.",
            ["INPUTSEARCHOPTIONFLAGS"] =
                "What the command line searches as you type, as a sum of bits, 0 to 31: commands, system variables, and more.",
            ["INPUTHISTORYMODE"] =
                "What the command line lists from its history, as a sum: 2 entries of the prompt's own kind, 4 those from other input; 15 is all.",
            ["SHORTCUTMENU"] =
                "Which right-click menus show, as a sum: 1 default, 2 edit, 4 command, 8 command only where it has options, 16 only a held click.",
            ["SHORTCUTMENUDURATION"] =
                "How long, in milliseconds, the right button is held for a shortcut menu while SHORTCUTMENU's 16 is on; a shorter click is Enter. 100 to 10000, 250 by default.",
            ["TABLEINDICATOR"] =
                "1 draws the column letters and row numbers round a table while its cells are selected, 0 leaves them out.",
            ["SMALLTEXTBARS"] = "1 draws a text too small to read as a bar of its colour, 0 leaves such text out.",
            ["SAVETIME"] = "The minutes between two automatic saves, 0 to 600. 0 turns them off.",
            ["ISAVEBAK"] = "1 keeps the file a save replaces as a .bak copy, 0 does not.",
            ["LWDISPLAY"] = "1 draws the lineweights as their width on screen, 0 draws every line thin.",
            ["LWDEFAULT"] =
                "The lineweight an object takes when it is set to Default, in hundredths of a millimetre: 25 is 0.25 mm.",
            ["LWUNITS"] = "The unit lineweights are shown in: 0 inches, 1 millimetres.",
            ["FRAME"] =
                "Whether the frames of attached images, PDF underlays, clipped references and wipeouts are hidden (0), shown and plotted (1), shown but not plotted (2) or mixed (3).",
            ["FIELDDISPLAY"] = "1 shows a field with a grey background, 0 without.",
            ["FIELDEVAL"] =
                "When fields update, as a sum: 1 on opening, 2 on saving, 4 on plotting, 8 on ETRANSMIT, 16 on regeneration.",

            // New objects: the layer, colour, linetype and styles they take.
            ["CLAYER"] = "The current layer, the one new objects are drawn on.",
            ["LAYLOCKFADECTL"] =
                "How much objects on locked layers are faded on screen, -90 to 90 percent (negative turns fading off while keeping the value).",
            ["BVMODE"] =
                "1 shows in the Block Editor, greyed, the objects the visibility state hides; 0 leaves them out.",
            ["CECOLOR"] = "The colour new objects take: BYLAYER, BYBLOCK, or a colour name or number.",
            ["CELTYPE"] = "The linetype new objects take: ByLayer, ByBlock or a loaded linetype's name.",
            ["CELWEIGHT"] =
                "The lineweight new objects take, in hundredths of a millimetre: 25 is 0.25 mm; -1 BYLAYER, -2 BYBLOCK, -3 default.",
            ["CELTSCALE"] =
                "The linetype scale new objects take. At 2 a dash is twice as long as the global scale gives.",
            ["CETRANSPARENCY"] = "The transparency new objects take: ByLayer, ByBlock or a number from 0 to 90.",
            ["LTSCALE"] =
                "Scales every linetype in the drawing. At 1 a dash is as long as the linetype says; at 50 it is fifty times longer, which suits a plot at 1:50.",
            ["PSLTSCALE"] =
                "1 scales linetypes in a viewport by the paper scale, so dashes look alike on every viewport; 0 by the model's.",
            ["MSLTSCALE"] = "1 scales linetypes in model space by the annotation scale, 0 leaves them at LTSCALE.",
            ["PLINEWID"] = "The width a new polyline starts with, in drawing units. 0 draws a thin line.",
            ["PLINEGEN"] = "1 runs the linetype along the whole polyline, 0 restarts it at each vertex.",
            ["PELLIPSE"] =
                "0 makes ELLIPSE draw a true ellipse (and offers Arc); 1 draws a closed 16-vertex heavy 2D polyline of circular arcs.",
            ["PLINECONVERTMODE"] =
                "How PEDIT and SPLINEDIT convert a spline to a polyline: 0 linear segments, 1 arc segments.",
            ["PLINETYPE"] =
                "Which kind of polyline PLINE makes: 0 the old kind, 1 the lightweight kind; 2 also converts an old one when it is opened.",
            ["PEDITACCEPT"] = "1 turns an object into a polyline when PEDIT is told to without asking, 0 asks first.",
            ["POLYSIDES"] = "The number of sides POLYGON starts with, 3 to 1024.",
            ["DONUTID"] = "The default inside diameter DONUT starts with, 0 or above.",
            ["DONUTOD"] = "The default outside diameter DONUT starts with, above 0.",
            ["CIRCLERAD"] = "The radius CIRCLE offers as its default, in drawing units. 0 offers none.",
            ["CHAMFERA"] = "The first distance CHAMFER cuts back each line, in drawing units.",
            ["CHAMFERB"] = "The second distance CHAMFER cuts back, in drawing units.",
            ["CHAMFERC"] = "The chamfer length on the first line when CHAMFER uses the Angle method, in drawing units.",
            ["CHAMFERD"] =
                "The chamfer angle from the first line when CHAMFER uses the Angle method, in the drawing's angle units.",
            ["CHAMMODE"] =
                "How CHAMFER sizes a bevel: 0 two distances (CHAMFERA, CHAMFERB), 1 length and angle (CHAMFERC, CHAMFERD).",
            ["FILLETRAD"] =
                "The radius FILLET rounds a corner with, in drawing units: 10 rounds a corner with a 10 mm arc.",
            ["TRIMMODE"] = "1 trims the selected edges to the fillet arc or chamfer line, 0 leaves them as they are.",
            ["OFFSETDIST"] =
                "The distance OFFSET offers as its default, in drawing units. A negative value makes it ask for a through point.",
            ["OFFSETGAPTYPE"] =
                "How OFFSET closes gaps at polyline corners: 0 extends the segments, 1 rounds them with an arc, 2 chamfers them.",
            ["TRIMEXTENDMODE"] =
                "How TRIM and EXTEND start: 1 Quick, where every object is an edge and you just pick what to cut or lengthen; 0 Standard, where you choose the edges first.",
            ["EDGEMODE"] =
                "Whether TRIM and EXTEND in Standard mode extend cutting and boundary edges past their ends: 0 only the edge itself, 1 along its imaginary extension.",
            ["PROJMODE"] =
                "How TRIM and EXTEND project objects to find intersections: 0 None (true 3D), 1 UCS XY plane, 2 current view plane.",
            ["COPYMODE"] = "0 lets COPY repeat until you stop it, 1 copies once.",
            ["MIRRTEXT"] = "1 mirrors a text with the objects, so it reads backwards; 0 leaves it readable.",
            ["MIRRHATCH"] = "1 mirrors the pattern of a hatch with MIRROR, 0 keeps the pattern as it was.",
            ["FILLMODE"] =
                "1 fills solids, wide polylines and hatches; 0 draws solids and wide polylines as outlines and hides hatches.",
            ["FACETRES"] = "How finely STLOUT cuts curved faces into triangles, 0.01 to 10.",
            ["ISOLINES"] =
                "How many lines a curved face of a solid is drawn with, 0 to 2047; REGEN redraws the solids with them.",
            ["DISPSILH"] =
                "Kept in the drawing: whether AutoCAD draws the silhouettes of solids in wireframe. Here they are not drawn.",
            ["QTEXTMODE"] = "1 shows text as a plain box to draw quickly, 0 shows the text itself.",
            ["SKETCHINC"] = "The length of one piece of a SKETCH line, in drawing units.",
            ["SKPOLY"] = "What SKETCH makes: 0 lines, 1 a polyline, 2 a spline.",
            ["SKTOLERANCE"] = "How closely a SKETCH spline follows the lines drawn, in drawing units.",
            ["SPLINETYPE"] = "The kind of curve PEDIT Spline makes: 5 quadratic, 6 cubic.",
            ["SPLINESEGS"] = "The pieces each spline-fit polyline segment is cut into.",
            ["STANDARDSVIOLATION"] =
                "How a standards violation is told while drawing: 0 not at all, 1 an alert, 2 the status bar icon and balloon.",
            ["SPLFRAME"] =
                "1 shows the control frame of a spline-fit polyline, 0 hides it. OpenCAD2D keeps the value but does not act on it.",
            ["SPLDEGREE"] = "The degree a new spline gets, 1 to 10: 3 is a cubic curve.",
            ["SPLKNOTS"] = "How a spline fitted through points spaces its knots: 0 chord, 1 square root, 2 uniform.",
            ["SPLMETHOD"] = "Whether SPLINE makes its curve from fit points (0) or control vertices (1).",
            ["SORTENTS"] =
                "Which operations draw objects in the order they were made, as a sum of bits. 127 sorts for all of them.",
            ["DRAWORDERCTL"] =
                "The draw order of edited objects, 0 to 3. With 2 or 3, what BREAK, TRIM, OFFSET, EXPLODE, FILLET and CHAMFER make takes the place of its original, and HATCH follows HPDRAWORDER.",
            ["IMAGEFRAME"] = "Whether the frames of attached images are shown (1) or hidden (0).",
            ["IMAGEHLT"] =
                "Whether selecting a raster image highlights the entire image (1) or only its frame (0). OpenCAD2D keeps the value.",
            ["REFPATHTYPE"] =
                "The default path type when attaching external references, images and PDF underlays: 0 no path, 1 relative path, 2 full path.",
            ["UOSNAP"] =
                "Whether object snapping is enabled for attached underlays: 0 off, 1 on, 2 mixed across underlay types. OpenCAD2D keeps the value (PDF underlays follow PDFOSNAP).",
            ["WRITESTAT"] =
                "0 when the drawing is open read-only, so that QSAVE does not write over its file, 1 otherwise.",
            ["WIPEOUTFRAME"] = "Whether the frame of a wipeout is shown (1), hidden (0) or shown but not plotted (2).",
            ["XCLIPFRAME"] = "Whether the boundary of a clipped reference is shown (1) or hidden (0).",
            ["PDFFRAME"] = "Whether the frame of an attached PDF underlay is shown (1) or hidden (0).",
            ["PDFIMPORTFILTER"] =
                "What PDFIMPORT leaves out, added up: 1 vector geometry and fills, 2 TrueType text, 4 solid fills, 8 raster images.",
            ["PDFIMPORTIMAGEPATH"] =
                "The folder PDFIMPORT writes the pictures of a page into; a name with no drive is beside the drawing.",
            ["PDFIMPORTLAYERS"] =
                "The layers of what PDFIMPORT makes: 0 those of the PDF, 1 one for each kind of object, 2 the current layer.",
            ["PDFIMPORTMODE"] =
                "How PDFIMPORT makes objects, added up: 1 as a block, 2 lineweights, 4 joined, 8 fills as hatches, 16 linetypes.",
            ["PDFOSNAP"] = "1 lets object snaps find the geometry of an attached PDF underlay, 0 does not.",
            ["PDFSHX"] = "1 turns the text of a PDF you create from SHX fonts into text objects, 0 into plain shapes.",
            ["PLOTTRANSPARENCYOVERRIDE"] =
                "Controls whether object and layer transparency is plotted: 0 never, 1 uses the plot setting, 2 always (saved in app settings, matching AutoCAD's profile registry).",
            ["CPLOTSTYLE"] =
                "The plot style new objects take in a drawing of named plot styles: ByLayer, ByBlock, Normal or a style of the layout's plot style table. A drawing plotted by colour reads ByColor and cannot change it.",
            ["PSTYLEMODE"] =
                "Read only: 1 when the current drawing uses colour-dependent plot styles (CTB), 0 when it uses named plot styles (STB).",
            ["PSTYLEPOLICY"] =
                "Controls whether new drawings use colour-dependent (1) or named (0) plot styles by default: a drawing started with no template (NEW with Open with no Template, QNEW with no template) follows it.",
            ["PLOTOFFSET"] =
                "Controls whether the plot offset is relative to the printable area (0) or to the edge of the paper (1). OpenCAD2D keeps the value but does not act on it.",
            ["PLOTROTMODE"] =
                "Controls plot orientation (0, 1 or 2; 2 aligns the effective plotting area lower-left with the paper; LISP accepts signed 16-bit ints, not persisted in DXF). OpenCAD2D keeps the value but does not act on it.",
            ["BACKGROUNDPLOT"] =
                "Controls background plotting and publishing: 0 foreground for both, 1 background plot, 2 background publish, 3 background for both. OpenCAD2D keeps the value but does not act on it.",
            ["PUBLISHALLSHEETS"] =
                "Controls how PUBLISH populates the sheet list: 1 loads sheets from all open drawings, 0 loads only the current drawing.",
            ["OLEFRAME"] = "The frame of an OLE object: 0 none, 1 shown and plotted, 2 shown but not plotted.",
            ["OLEHIDE"] =
                "Which OLE objects show: 0 all, 1 only those in paper space, 2 only those in model space, 3 none.",
            ["OLEQUALITY"] =
                "The quality an OLE object is plotted at: 0 monochrome, 1 low graphics, 2 high graphics, 3 chosen by the program.",
            ["WMFBKGND"] = "1 makes the background of an exported WMF transparent, 0 gives it the background colour.",
            ["WMFFOREGND"] = "Which colour of an exported WMF is the darker: 0 the foreground, 1 the background.",
            ["XFADECTL"] = "How much the objects not being edited in place are faded, 0 to 90 percent.",
            ["OBJECTISOLATIONMODE"] =
                "1 keeps the objects you hid or isolated hidden when the drawing is closed and opened again, 0 shows them all.",
            ["USERI1"] = "A whole number for your own programs to keep in the drawing, -32768 to 32767.",
            ["USERI2"] = "A whole number for your own programs to keep in the drawing, -32768 to 32767.",
            ["USERI3"] = "A whole number for your own programs to keep in the drawing, -32768 to 32767.",
            ["USERI4"] = "A whole number for your own programs to keep in the drawing, -32768 to 32767.",
            ["USERI5"] = "A whole number for your own programs to keep in the drawing, -32768 to 32767.",
            ["USERR1"] = "A real number for your own programs to keep in the drawing.",
            ["USERR2"] = "A real number for your own programs to keep in the drawing.",
            ["USERR3"] = "A real number for your own programs to keep in the drawing.",
            ["USERR4"] = "A real number for your own programs to keep in the drawing.",
            ["USERR5"] = "A real number for your own programs to keep in the drawing.",

            // Points, text and hatches.
            ["PDMODE"] =
                "How a point is drawn: 0 a dot, 2 a plus, 3 an X, 4 a short line; add 32 for a circle, 64 for a square around it.",
            ["PDSIZE"] =
                "The size of a point as drawn: a positive number in drawing units, a negative one a percent of the screen, 0 a small dot.",
            ["TEMPOVERRIDES"] = "1 lets a temporary override key work, as Shift held turns ORTHO about, 0 does not.",
            ["TEXTSIZE"] = "The height new text takes, in drawing units: 2.5 for 2.5 mm letters.",
            ["TEXTSTYLE"] = "The text style new text takes.",
            ["TEXTJUSTIFY"] =
                "The default justification new single-line text uses; updated by Justify in TEXT and -TEXT (\".\" until set).",
            ["TEXTFILL"] =
                "1 fills TrueType fonts when plotting and rendering, 0 draws their outlines. OpenCAD2D keeps the value but does not act on it.",
            ["TEXTEVAL"] =
                "1 evaluates text starting with ( or ! as AutoLISP at command-line text prompts; 0 takes all text literally.",
            ["TSPACEFAC"] =
                "The line-spacing distance factor for multiline text (0.25 to 4.0, default 1.0), updated by -MTEXT Line spacing.",
            ["TSPACETYPE"] =
                "The line-spacing type for multiline text: 1 At least, 2 Exactly; updated by -MTEXT Line spacing.",
            ["MTEXTCOLUMN"] =
                "The default column mode for new multiline text: 0 no columns, 1 dynamic manual height, 2 dynamic auto height. OpenCAD2D keeps the value but does not act on it.",
            ["MTEXTFIXED"] =
                "How the in-place multiline text editor displays text: 0 or 1 sized to the object, 2 scaled/rotated to stay readable. OpenCAD2D keeps the value but does not act on it.",
            ["TEXTEDITMODE"] =
                "0 lets TEXTEDIT repeat for multiple annotation objects until Enter, 1 ends after editing a single object.",
            ["TEXTLAYER"] = "The layer new text goes on; \"use current\" takes the current layer.",
            ["DIMLAYER"] = "The layer new dimensions go on; \"use current\" takes the current layer.",
            ["CANNOSCALE"] = "The current annotation scale, such as 1:50, which annotative objects take when made.",
            ["CANNOSCALEVALUE"] = "The numeric paper-to-drawing ratio of the current annotation scale (read only).",
            ["ANNOALLVISIBLE"] =
                "1 shows annotative objects at every scale in the current space or layout, 0 only at scales they support.",
            ["ANNOAUTOSCALE"] =
                "Whether annotative objects gain the annotation scale you change to as one of their scales. Not saved.",
            ["SELECTIONANNODISPLAY"] =
                "1 shows faded alternate scale representations when an annotative object is selected, 0 hides them.",
            ["ATTMODE"] = "How attributes are shown: 0 hidden, 1 as the block says, 2 all shown.",
            ["ATTMULTI"] = "1 (ON) enables multiline attribute definitions, 0 (OFF) hides the Multiple lines option.",
            ["ATTDIA"] =
                "1 asks attribute values in a dialog when a block with attributes is inserted, 0 on the command line.",
            ["ATTREQ"] = "1 asks for attribute values when a block is inserted, 0 inserts it with the default ones.",
            ["HPNAME"] = "The hatch pattern the next hatch takes: a pattern's name, SOLID, or _USER for lines you set.",
            ["HPSCALE"] = "The scale of the hatch pattern the next hatch takes; at 2 the pattern is twice as wide.",
            ["HPANG"] = "The angle of the hatch pattern the next hatch takes, in the angle units of the drawing.",
            ["HPLAYER"] = "The layer the next hatch goes on; \"use current\" takes the current layer.",
            ["HPASSOC"] = "1 makes a new hatch follow its boundary when the boundary changes, 0 leaves it plain.",
            ["HPDOUBLE"] =
                "1 crosses a user-defined hatch with a second set of lines at right angles, 0 draws one set.",
            ["HPGAPTOL"] =
                "The gap, in drawing units, in an outline that a hatch still treats as closed. 0 allows none.",
            ["HPISLANDDETECTION"] =
                "How a hatch treats shapes inside its boundary: 0 hatches islands within islands, 1 only the outermost shapes, 2 fills everything inside the outline.",
            ["HPORIGINMODE"] =
                "Where the pattern of the next hatch starts from: 0 the origin you set, 1 the lower left of the boundary, 2 lower right, 3 upper right, 4 upper left, 5 the centre.",
            ["HPDLGMODE"] =
                "How HATCH asks for its settings: 0 on the command line, 1 in a dialog, 2 on the Hatch Creation tab.",
            ["HPBOUND"] = "The object type BOUNDARY and -BOUNDARY create: 1 polyline, 0 region.",
            ["HPBOUNDRETAIN"] = "1 keeps a polyline of each boundary a hatch found, 0 discards it.",
            ["HPSPACE"] = "The spacing between lines of a user-defined hatch pattern, in drawing units.",
            ["HPORIGIN"] = "The default origin point for new hatches, as x,y.",
            ["HPSEPARATE"] = "1 creates a separate hatch for each area picked, 0 combines them into one hatch.",
            ["HPMAXLINES"] = "The most lines the pattern of one hatch may make, 100 to 10000000.",
            ["HPOBJWARNING"] = "How many hatch boundary objects may be selected before a warning is shown, 1 or more.",
            ["HPINHERIT"] =
                "Where a hatch made with Inherit Properties takes its origin from: 0 the HPORIGIN set, 1 the origin of the hatch it copies.",
            ["BLOCKEDITLOCK"] = "1 stops a dynamic block definition being edited in the Block Editor, 0 allows it.",
            ["ATTIPE"] = "1 edits the text of a multiline attribute in the in-place editor, 0 in the Text Editor.",
            ["MAXSORT"] =
                "The most symbol names and block names a listing command sorts, 0 to 32767; a longer list is shown as it comes.",
            ["TRACEWID"] = "The width TRACE starts with, in drawing units; 0 or above.",
            ["INSNAME"] =
                "The name of the block -INSERT offers; an insert sets it. A period is none; a name has none of <>/\\\":;?*|,=`.",
            ["HPDRAWORDER"] =
                "The draw order of a new hatch: 0 none, 1 send to back, 2 bring to front, 3 behind boundary, 4 in front of boundary.",
            ["HPTRANSPARENCY"] =
                "The transparency of new hatches: ByLayer, ByBlock, a percentage (0-90), or a period for the current setting.",
            ["HPBACKGROUNDCOLOR"] =
                "The background colour behind a new hatch pattern: an index, colour name, RGB:r,g,b, or a period for none.",
            ["HPANNOTATIVE"] = "1 makes new hatches annotative, 0 leaves them plain.",
            ["HPCOLOR"] =
                "The colour of new hatches: ByLayer, ByBlock, an index, colour name, RGB:r,g,b, or a period for the current colour.",
            ["HPISLANDDETECTIONMODE"] = "1 detects internal islands when hatching, 0 ignores them.",
            ["GFANG"] = "The angle of a gradient fill, in the angle units of the drawing.",
            ["GFCLR1"] = "The first colour of a gradient fill, as an index, colour name or RGB:r,g,b.",
            ["GFCLR2"] = "The second colour of a gradient fill, as an index, colour name or RGB:r,g,b.",
            ["GFCLRLUM"] = "The shade or tint of a one-colour gradient fill, from 0 (black) through 0.5 to 1 (white).",
            ["GFCLRSTATE"] = "0 uses a two-colour gradient fill, 1 uses a single-colour gradient fill.",
            ["GFNAME"] = "The gradient fill pattern number, from 1 (linear) to 9 (inverse curved).",
            ["GFSHIFT"] = "0 centres the gradient fill, 1 shifts it off centre.",
            ["CENTERCROSSGAP"] =
                "The gap between a centre mark's cross and its centre lines, as a length or a factor such as 0.05x of the text height.",
            ["CENTERCROSSSIZE"] =
                "The size of the cross of a centre mark, as a length or a factor such as 0.1x of the text height.",
            ["CENTEREXE"] = "How far a centre line runs past the edge of its circle, in drawing units.",
            ["CENTERLAYER"] = "The layer new centre marks and centre lines go on; a period takes the current layer.",
            ["CENTERLTSCALE"] = "The linetype scale of a new centre line.",
            ["CENTERLTYPE"] = "The linetype of a new centre line, such as Center2.",
            ["CENTERMARKEXE"] = "1 lets a centre mark's lines run past the circle, 0 stops them at it.",
            ["REVCLOUDARCSTYLE"] = "The look of the arcs of a new revision cloud: Normal or Calligraphy.",
            ["REVCLOUDAPPROXARCLEN"] = "The approximate arc length of a new revision cloud, in drawing units.",
            ["REVCLOUDMINARCLENGTH"] = "The shortest arc of a new revision cloud, in drawing units.",
            ["REVCLOUDMAXARCLENGTH"] = "The longest arc of a new revision cloud, in drawing units.",
            ["REVCLOUDARCVARIANCE"] =
                "1 lets the arcs of a revision cloud vary in length between the shortest and longest, 0 makes them alike.",
            ["REVCLOUDCREATEMODE"] = "How REVCLOUD is drawn by default: 0 freehand, 1 rectangular, 2 polygonal.",
            ["REVCLOUDGRIPS"] = "1 shows grips at the vertices of a revision cloud, 0 on each of its arcs.",
            ["GRIPBLOCK"] =
                "0 puts one grip at a block's insertion point, 1 assigns grips to objects within the block.",
            ["CMLSTYLE"] = "The multiline style MLINE draws with.",
            ["CMLJUST"] = "How MLINE lines up to the points you pick: 0 top, 1 zero, 2 bottom.",
            ["CMLSCALE"] =
                "The width scale of a multiline: at 20 the lines are twenty times as far apart as the style says.",
            ["CMLEADERSTYLE"] = "The multileader style new multileaders take.",
            ["MLEADERSCALE"] = "The overall scale of a new multileader; 0 follows the annotation scale.",
            ["CTABLESTYLE"] = "The table style new tables take.",

            // Parametric constraints.
            ["CCONSTRAINTFORM"] =
                "The kind of dimensional constraint made next: 0 dynamic, which is not plotted and keeps its size, 1 annotational, which is drawn and plotted.",
            ["CONSTRAINTBARDISPLAY"] =
                "When the bars that show geometric constraints appear, as a sum of bits: after a constraint is applied, while objects are selected.",
            ["CONSTRAINTBARMODE"] = "Which constraint kinds show a bar, as a sum of bits.",
            ["CONSTRAINTINFER"] = "1 adds the constraints the first point of a new object implies, 0 adds none.",
            ["CONSTRAINTNAMEFORMAT"] =
                "How the label of a dimensional constraint is written: 0 name, 1 value, 2 name and expression.",
            ["CONSTRAINTRELAX"] =
                "Whether the constraint solver is relaxing constraints as an object is edited. Read only.",
            ["CONSTRAINTSOLVEMODE"] = "How the constraint solver treats the constraints while an object is edited.",
            ["DYNCONSTRAINTMODE"] = "1 shows hidden dimensional constraints while an object is selected, 0 hides them.",
            ["PARAMETERCOPYMODE"] =
                "Whether copying objects also copies their constraints and the parameters they use, 0 to 4.",
            ["PARAMETERSSTATUS"] = "1 while the Parameters Manager is open, 0 when it is closed. Read only.",
            ["ARRAYASSOCIATIVITY"] =
                "1 makes a new array one object that can be edited as a whole, 0 breaks it into single objects.",
            ["ARRAYTYPE"] = "The default type offered by ARRAY: 0 Rectangular, 1 Path, 2 Polar.",
            ["DELOBJ"] =
                "Whether REGION and SPLINE Object erase their defining source objects: 0 keeps them, non-zero (-3 to 3, default 3) erases them.",
            ["BINDTYPE"] =
                "How a reference is bound in: 0 gives its layers and blocks names of their own ($0$ in front), 1 merges them with the drawing's.",
            ["VISRETAIN"] =
                "1 keeps changes made to external reference layers across reload and reopen, 0 restores them from the referenced drawing.",
            ["XEDIT"] =
                "1 lets this drawing be edited in place with REFEDIT when attached as an external reference, 0 prevents it.",
            ["XLOADCTL"] =
                "Controls external reference demand-loading: 0 off, 1 enabled (original file locked), 2 enabled using a copy. OpenCAD2D keeps the value but does not act on it.",
            ["XREFTYPE"] = "The default reference type in the Attach External Reference dialog: 0 Attach, 1 Overlay.",
            ["LAYOUTCREATEVIEWPORT"] =
                "1, the default, makes a viewport over the printable area in a layout made with LAYOUT New, as AutoCAD does; 0 leaves the layout empty.",
            ["TOOLTIPS"] = "1 shows tool tips on the buttons and the ribbon, 0 hides them.",
            ["CURSORSIZE"] =
                "The length of the crosshair lines as a share of the canvas, 1 to 100 percent; 100 runs them across the whole canvas.",
            ["DEFLPLSTYLE"] =
                "The plot style layer 0 takes in a drawing that plots by named plot styles. Normal by default.",
            ["DEFPLSTYLE"] =
                "The plot style a new object takes in a drawing that plots by named plot styles. ByLayer by default.",
            ["PAPERUPDATE"] =
                "What the Plot dialog does with the paper when the plot device is changed: 0 keeps the layout paper size if the device has it, 1 takes the device's own.",
            ["XDWGFADECTL"] =
                "How much all of an external reference is faded, 0 to 90 percent; a negative value keeps the fade off and the size of it for when it is turned on. 50 by default, as AutoCAD 2021.",
            ["DBLCLKEDIT"] =
                "1, the default, runs the editing command of an object that is double-clicked (a polyline PEDIT, a block BEDIT, a hatch its Editor tab, a line Quick Properties); 0 does nothing on a double-click.",
            ["HYPERLINKOPTIONS"] =
                "1, the default, shows the hyperlink tip over an object that has one, follows it with Ctrl+click and offers the Hyperlink menu; 0 shows none of them.",
            ["APBOX"] =
                "1 draws the aperture box, a square the size of APERTURE, at the cursor while a point is asked and an object snap is on; 0, the default, does not.",
            ["AUTOSNAPSIZE"] = "The size of the AutoSnap marker, 1 to 20; 5, the default, draws it 9 pixels across.",
            ["TRACKPATH"] =
                "A sum: 1 an object snap tracking path only between the point acquired and the cursor, not across the canvas; 2 no polar tracking path. 0, the default, draws both full length.",
            ["PROPOBJLIMIT"] =
                "The most objects the Properties palette shows the properties of, 0 to 32767; 25000 by default. A selection of more shows none; 0 sets no limit.",

            // Dimension variables: the style of the dimensions new dimensions take.
            ["DIMSTYLE"] = "The current dimension style, the one new dimensions are drawn in. Change it with DIMSTYLE.",
            ["DIMSCALE"] =
                "The overall scale of dimension features: arrows, text and gaps are this many times their sizes. At 50 a 2.5 mm text is drawn 125 mm high.",
            ["DIMLFAC"] =
                "The factor a measured length is multiplied by before it is written, so a drawing at 1:10 can show true lengths.",
            ["DIMRND"] =
                "The value measured lengths are rounded to, in drawing units: 0.5 rounds 12.34 to 12.5. 0 does not round.",
            ["DIMDEC"] = "The decimal places of a dimension's value, 0 to 8.",
            ["DIMZIN"] =
                "Which zeros are left out of the value of a dimension, as a sum: 4 leading zeros (0.5 is written .5), 8 trailing zeros (2.50 is written 2.5); 0 to 3 are for feet and inches.",
            ["DIMDSEP"] = "The one character that separates the decimals of a dimension's value: a comma or a period.",
            ["DIMLUNIT"] =
                "The units lengths are written in on a dimension: 1 scientific, 2 decimal, 3 engineering, 4 architectural, 5 fractional.",
            ["DIMFRAC"] =
                "How the fractions of an architectural or fractional dimension are stacked: 0 horizontal, 1 diagonal, 2 not stacked.",
            ["DIMPOST"] =
                "A prefix or suffix written with every value of a dimension, such as mm; the value stands where <> is.",
            ["DIMAPOST"] = "A prefix or suffix written with the alternate units of a dimension, such as in.",
            ["DIMAUNIT"] =
                "How the angle of an angular dimension is written: 0 decimal degrees, 1 degrees minutes seconds, 2 grads, 3 radians.",
            ["DIMADEC"] = "The decimal places of an angular dimension, 0 to 8; -1 takes the current DIMDEC.",
            ["DIMAZIN"] = "Which zeros are dropped from an angular dimension: 0 none, 1 leading, 2 trailing, 3 both.",
            ["DIMTXT"] = "The height of a dimension's text, in drawing units: 2.5 for 2.5 mm text at DIMSCALE 1.",
            ["DIMTXSTY"] = "The text style a dimension's text is written in.",
            ["DIMCLRT"] = "The colour index of a dimension's text; 0 is BYBLOCK.",
            ["DIMGAP"] =
                "The gap between the dimension text and its dimension line, in drawing units. A negative value draws a box around the text.",
            ["DIMTAD"] =
                "Where the text sits against the dimension line: 0 centred in it, 1 above, 2 on the far side, 3 as the Japanese standard has it, 4 below.",
            ["DIMTVP"] =
                "How far the text is lifted off the dimension line, as a multiple of the text height, when DIMTAD is 0.",
            ["DIMJUST"] =
                "Where the text sits along the dimension line: 0 centred, 1 at the first extension line, 2 at the second, 3 over the first, 4 over the second.",
            ["DIMTIH"] = "1 writes the text inside the extension lines horizontally, 0 along the dimension line.",
            ["DIMTOH"] = "1 writes the text outside the extension lines horizontally, 0 along the dimension line.",
            ["DIMTOFL"] =
                "1 keeps a dimension line between the extension lines when the text has been moved outside them; 0 leaves that stretch empty.",
            ["DIMTFILL"] =
                "The background behind dimension text: 0 none, 1 the colour of the drawing, 2 a colour you set (DIMTFILLCLR).",
            ["DIMTFILLCLR"] = "The colour index of the background behind dimension text when DIMTFILL is 2.",
            ["DIMTXTDIRECTION"] =
                "0 writes the text of a dimension from left to right, 1 from right to left, as some scripts read.",
            ["DIMTMOVE"] =
                "What happens to dimension text you drag: 0 the dimension line moves with it, 1 a leader is added, 2 it moves freely.",
            ["DIMUPT"] =
                "1 lets you place the text and the dimension line when you pick the dimension's position, 0 places only the line.",
            ["DIMATFIT"] =
                "What gives way when text and arrows do not fit between the extension lines: 0 both outside, 1 arrows first, 2 text first, 3 whichever fits best.",
            ["DIMTIX"] =
                "1 keeps the text between the extension lines, squeezing it if it is wide; 0 lets it move outside when it does not fit.",
            ["DIMSOXD"] =
                "1 keeps the dimension line from being drawn outside the extension lines when the arrows are outside, 0 draws it.",
            ["DIMASZ"] = "The length of the arrowheads, in drawing units: 2.5 draws a 2.5 mm arrow at DIMSCALE 1.",
            ["DIMBLK"] = "The block used as the arrowhead at both ends; empty takes the closed filled arrow.",
            ["DIMBLK1"] = "The block used as the arrowhead at the first end when DIMSAH is 1.",
            ["DIMBLK2"] = "The block used as the arrowhead at the second end when DIMSAH is 1.",
            ["DIMLDRBLK"] = "The block used as the arrowhead of a leader; empty takes the closed filled arrow.",
            ["DIMSAH"] =
                "1 lets the two arrowheads of a dimension differ (DIMBLK1 and DIMBLK2), 0 uses DIMBLK for both.",
            ["DIMTSZ"] = "The size of a tick drawn in place of an arrowhead, in drawing units. 0 draws arrows.",
            ["DIMCEN"] =
                "The size of the mark a centre dimension puts at a circle's centre, in drawing units; a negative value also draws centre lines.",
            ["DIMARCSYM"] =
                "Where the arc symbol goes in an arc length dimension: 0 before the text, 1 above it, 2 not at all.",
            ["DIMJOGANG"] = "The angle of the jog in a jogged radius dimension, in degrees.",
            ["DIMCLRD"] = "The colour index of the dimension lines and arrowheads; 0 is BYBLOCK.",
            ["DIMLWD"] =
                "The lineweight of the dimension lines, in hundredths of a millimetre; -2 BYBLOCK, -1 BYLAYER.",
            ["DIMLTYPE"] = "The linetype of the dimension lines; empty takes the layer's.",
            ["DIMDLI"] =
                "The distance between the dimension lines of baseline dimensions, in drawing units: 3.75 spaces them 3.75 mm.",
            ["DIMDLE"] =
                "How far the dimension line runs past the extension line when a tick is used, in drawing units.",
            ["DIMSD1"] = "1 hides the first dimension line, 0 draws it.",
            ["DIMSD2"] = "1 hides the second dimension line, 0 draws it.",
            ["DIMCLRE"] = "The colour index of the extension lines; 0 is BYBLOCK.",
            ["DIMLWE"] =
                "The lineweight of the extension lines, in hundredths of a millimetre; -2 BYBLOCK, -1 BYLAYER.",
            ["DIMLTEX1"] = "The linetype of the first extension line; empty takes the layer's.",
            ["DIMLTEX2"] = "The linetype of the second extension line; empty takes the layer's.",
            ["DIMEXE"] = "How far an extension line runs past the dimension line, in drawing units: 1.25 for 1.25 mm.",
            ["DIMEXO"] =
                "The gap between the extension line and the point it dimensions, in drawing units: 0.625 for 0.625 mm.",
            ["DIMSE1"] = "1 hides the first extension line, 0 draws it.",
            ["DIMSE2"] = "1 hides the second extension line, 0 draws it.",
            ["DIMFXLON"] =
                "1 draws every extension line at a fixed length (DIMFXL) from the dimension line, 0 from the point dimensioned.",
            ["DIMFXL"] = "The fixed length of the extension lines when DIMFXLON is on, in drawing units.",
            ["DIMALT"] = "1 writes a second value in alternate units beside each dimension, 0 writes one.",
            ["DIMALTD"] = "The decimal places of the alternate units, 0 to 8.",
            ["DIMALTF"] = "The factor the alternate value is multiplied by: 0.0394 turns millimetres into inches.",
            ["DIMALTRND"] = "The value the alternate units are rounded to, in alternate units. 0 does not round.",
            ["DIMALTU"] =
                "The units of the alternate value: 1 scientific, 2 decimal, 3 engineering, 4 architectural stacked, 5 fractional stacked, 6 architectural, 7 fractional.",
            ["DIMALTZ"] = "Which zeros are left out of the alternate value, as DIMZIN does.",
            ["DIMALTTD"] = "The decimal places of the alternate tolerance values, 0 to 8.",
            ["DIMALTTZ"] = "Which zeros are left out of the alternate tolerance values, as DIMZIN does.",
            ["DIMTOL"] = "1 writes the tolerances beside each dimension, 0 does not.",
            ["DIMLIM"] =
                "1 writes each dimension as its two limits, the largest and the smallest it may be; 0 does not.",
            ["DIMTP"] = "The plus tolerance written beside a dimension, in drawing units.",
            ["DIMTM"] = "The minus tolerance written beside a dimension, in drawing units.",
            ["DIMTDEC"] = "The decimal places of the tolerance values, 0 to 8.",
            ["DIMTFAC"] =
                "The height of the tolerance text as a fraction of the dimension text: 0.5 makes it half as high.",
            ["DIMTOLJ"] = "How the tolerance text lines up with the dimension text: 0 bottom, 1 middle, 2 top.",
            ["DIMTZIN"] = "Which zeros are left out of the tolerance values, as DIMZIN does.",
            ["DIMASO"] =
                "Legacy switch for dimension associativity (superseded by DIMASSOC): OFF sets DIMASSOC to 0 (exploded), ON sets DIMASSOC to 1 (non-associative).",
            ["DIMASSOC"] =
                "How a new dimension is tied to what it dimensions: 0 exploded into pieces, 1 not associative, 2 associative.",
            ["DIMCONTINUEMODE"] =
                "What a row of continued or baseline dimensions is drawn in: 1 the style and layer of the dimension it goes on from, 0 the current style and layer.",
            ["WORLDUCS"] = "1 when the current UCS is the world coordinate system, 0 otherwise.",
            ["UCSVIEW"] = "1 saves the current UCS with a named view saved by -VIEW Save, 0 does not.",
            ["VIEWTWIST"] = "The view twist angle of the current viewport, in radians.",
            ["VIEWDIR"] = "The viewing direction of the current viewport in the current UCS.",
            ["SCREENSIZE"] = "The width and height of the current viewport, in pixels.",
            ["VSMIN"] =
                "The lower-left corner of the visible area of the current view in the current UCS (the presenter has no separate virtual screen).",
            ["VSMAX"] =
                "The upper-right corner of the visible area of the current view in the current UCS (the presenter has no separate virtual screen).",
        };

        /// <summary>The line for a variable; empty for one that has none.</summary>
        /// <param name="name">The name, in capitals.</param>
        /// <returns>The line.</returns>
        internal static string Of(string name) =>
            name != null && Texts.TryGetValue(name, out string text) ? text : string.Empty;
    }
}
