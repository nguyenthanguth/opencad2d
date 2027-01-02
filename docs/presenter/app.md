# Settings, autosave and the window

What the presenter keeps between runs and how the window behaves: global settings in a JSON file, the copies autosave
leaves beside a drawing, how a drawing is closed, the keys and the mouse, and the standalone app with its options. The
settings are in the core and run in a test; autosave, closing and the window belong to the controls
(`OpenCAD2D.Wpf`), which the API reference does not list, so they are described here and not linked.

## Global settings

[`GlobalSettings`](xref:OpenCAD2D.GlobalSettings) is what applies to the whole app and every drawing on the
machine, kept as JSON in `%AppData%\OpenCAD2D\settings.json` (`GlobalSettings.DefaultPath`). Every setting has
its default in code, so deleting the file gives the defaults back. The values a user gives the settings of plugins and Python
tools (Settings… of [Load/Unload Applications](lisp.md#appload)) are kept in it as `pluginSettings` under `canvas`, beside
`pluginSnaps`, one entry for each setting as `Circles/textHeight=2.5` ([the manifest](plugins.md#the-manifest) says how); a
setting at its default has no entry, and the entries of a plugin not loaded stay.

```csharp
GlobalSettings settings = GlobalSettings.Load(GlobalSettings.DefaultPath);   // never throws
settings.AutosaveMinutes = 5;
settings.CrosshairPercent = 20;
settings.Save(GlobalSettings.DefaultPath);                                   // the folder made where it is missing
```

`Load` never throws: no file gives the defaults; a file that does not read gives the defaults, said once in the log; a file that
cannot be opened (another program holds it, a share is away; it is read again up to four times, 150 ms apart) gives them too, and `Save` leaves that file alone while it is there
(a warning in the log, and the app tells the user once per session on the command line that settings were not saved) instead of writing the defaults over what the user had; and a
value that is missing keeps its default while one that is not valid falls back to its default with a Warn naming it. A file
of `"autosaveMinutes": 999` gives 10, the range being 0 to 600 (SAVETIME's). A setter refuses a value out of its range, so the dialog can
say why: a wheel zoom of 0.5 would zoom out on the wheel turned in, and `WheelZoomFactor = 0.5` throws "The value has to be
from 1.01 to 4." `Clone()` makes a copy that shares nothing; `ToJson()` gives the text `Save` writes, LF line ends and two
spaces of indent.

### The tabs

OPTIONS (`OP`, `PREFERENCES`, Options… of the application menu) opens **Options**, 840 by 680, laid out as AutoCAD 2021's
Options is: a title, the line `Current profile: <<Unnamed Profile>>` and `Current drawing: Level 2 plan.dwg` (`None` with no drawing
open), ten tabs in AutoCAD's order with OpenCAD2D's own last, and OK, Cancel, Apply and Help at the foot (Help opens this
page). The tabs are Files, Display, Open and Save, Plot and Publish, System, User Preferences, Drafting, Selection, Profiles and
OpenCAD2D; AutoCAD's 3D Modeling and Online tabs are left out. A control AutoCAD has and OpenCAD2D does not use yet is drawn
grey, never hidden, with the tooltip "Not available in OpenCAD2D yet."

Options opens on the tab shown last, in this run or one before, as AutoCAD 2021 keeps its own in the profile (Files in a new
profile); it is kept as `options.lastTab` in `settings.json`.

| Tab | Holds today |
|---|---|
| Files | the tree of search paths, file names and file locations: Support File Search Path (the hatch pattern and linetype folders you add), Font File Search Path, the read-only Working Support File Search Path (yours, then the default folders beside the dll), Trusted Locations, Alternate Font File (FONTALT), Font Mapping File (FONTMAP), Plot Style Table Search Path, Automatic Save File Location (SAVEFILEPATH), Template Settings (the template folder, the default template for QNEW), Drawing Save Location, Python (the executable, the Startup Suite and the Pythons folder, read-only except the executable) and the read-only Plugins folder; the nodes of AutoCAD's tree that OpenCAD2D does not use are listed grey |
| Display | AutoCAD's Display tab (see [The Display tab](#the-display-tab)): the colour theme, tool tips, **Colors…** (Drawing Window Colors), the layout elements, the display resolution and performance, the crosshair size, the fades, draw text too small to read |
| Open and Save | AutoCAD's Open and Save tab (see [The Open and Save tab](#the-open-and-save-tab)): the type a new drawing is saved as, the automatic save and its format, the backup copy, the recent files, the title, the external references |
| Plot and Publish | AutoCAD's Plot and Publish tab (see [The Plot and Publish tab](#the-plot-and-publish-tab)): the default output device, where a plot to a file starts, background plotting, the paper, the OLE quality, the plot offset, **Plot Stamp Settings…** and **Plot Style Table Settings…** |
| System | AutoCAD's System tab (see [The System tab](#the-system-tab)): the layout regen options, **Hidden Messages Settings**, beep on error, **Security Options…** |
| User Preferences | AutoCAD's User Preferences tab (see [The User Preferences tab](#the-user-preferences-tab)): double click editing, shortcut menus and **Right-click Customization…**, the insertion scale, hyperlinks, fields and **Field Update Settings…**, the coordinate priority, associative dimensioning, undo and redo, **Lineweight Settings…**, **Default Scale List…** and **Command Aliases and Keys…** |
| Drafting | AutoCAD's Drafting tab (see [The Drafting tab](#the-drafting-tab)): the AutoSnap settings and marker size, the object snap options, the AutoTrack settings, alignment point acquisition and the aperture size |
| Selection | AutoCAD's Selection tab (see [The Selection tab](#the-selection-tab)): the pickbox size, the selection modes and the window selection method, the selection effect colour, the grips and **Grip Colors…**, the selection preview |
| Profiles | the one profile, `<<Unnamed Profile>>`, and Export…, Import…, Reset; Set Current, Add to List…, Rename… and Delete are grey |
| OpenCAD2D | the settings with no twin in AutoCAD: the [language](#the-language) of the window, the interface font, colour 7 on a dark background, the table indicator, the grid at start, the wheel zoom and its direction, whether other programs may connect, **Updates** (check at start, **Check Now**, see [Updates](#updates)), the decimals and separators of the numbers shown, F3 toggling the snaps, the command history kept, and the font substitutions |

The object snap modes, the polar angle and dynamic input, which the window had under Canvas and cursor, are in Drafting
Settings (DSETTINGS), which holds the same settings. The lines that only said what is always so (zoom about the cursor, the
middle double-click, the command line's Ctrl+9, the unit) are gone.

#### The language

**Language** is the first group of the OpenCAD2D tab: **Display language** lists the ten by their own names, in this order:
English, 简体中文, Español, Português (Brasil), Français, Deutsch, 日本語, 한국어, Русский, Tiếng Việt. In another language
the group's heading keeps the word "Language" in brackets, so that it is found by someone who chose by mistake. Apply or OK
changes the window at once, with no restart; Cancel changes nothing. Open windows, menus, tooltips, the status bar, the
prompt and the lines of the command history follow, and Copy History copies what is shown. The first start takes the
language Windows speaks (es-MX gives Spanish, pt-PT Portuguese of Brazil, Chinese in traditional characters and any other
language English); a settings file from an earlier version stays English until its user chooses.

What stays English in every language: command names, aliases, system variables and option keywords (`Specify next point
or [Undo]`), the names of layers, styles and blocks and everything written into a drawing, and what AutoLISP, scripts,
Remote, MCP, Python and plugins read: the history they read, the titles of the ribbon's tabs and panels, and menus.
Numbers keep the decimal point, and a colour is typed by its English name (Red to White). A text with no translation is shown
in English. The setup speaks the same ten languages: that of Windows, or the one given with `/LANG=`, `/LANG=vietnamese`.

**The OpenCAD2D tab.** The two colours of its Colours group, colour 7 on a dark background and the table indicator, are each one box with the swatch before the name and hex of the colour, as "White #FFFFFF" (the list: Black, Dark grey, Mid grey, Grey, Light grey, White, Blue, Green, Amber, Red, Cyan). A colour that is none of them is the first entry, as "Custom #123456", and the last entry, **Select Color...**, opens the Select Color dialog on the colour now and takes the true colour it gives back (Cancel keeps the colour). Numbers shown ends with one line of example in the units chosen, "Example: 12 345.68 mm, 30.0°", which follows the decimals and the separators as they are changed.

**Files.** The buttons at the right work on the node selected. **Add…** chooses a folder and adds it to the list of the node
(Support File Search Path, Font File Search Path, Trusted Locations); **Browse…** chooses another folder or a file for the entry
selected, or opens the folder of a read-only entry in Explorer; **Remove** takes a folder out of its list or empties the value
an entry holds; **Move Up** and **Move Down** change the order of a list; **Set Current** is grey. A double click edits an entry
in place (Enter takes it, Esc keeps the old value). The line under the tree says what the selected node is: for the Python
Executable, which Python was found and why. Adding a folder you can write in to Trusted Locations asks first, as Security
Options does.

**Profiles.** AutoCAD keeps its profiles in the registry; OpenCAD2D has one, the settings of this machine. **Export…** writes a
copy of the settings as edited to a `.json` file in the form of `settings.json`; **Import…** reads such a file into the
settings being edited, a value the file lacks or holds wrongly taking its default, and Apply or OK takes it. An import keeps
what this machine remembers (the commands used, the recent files) and what lets code load or other programs in: SECURELOAD, the
trusted folders, LEGACYCODESEARCH, the files always loaded, the Python, the startup suites, the support file search
folders (where AutoLISP files are looked for) and whether other programs may connect, so that a file passed from
another machine cannot widen what is trusted or let a program drive the app. The window layout and the panel sizes come
from the file, and the notice says so. **Reset** puts every setting back to its default, as Reset to defaults did.

**The old names.** The window had eight categories before it had tabs. Each name still opens the tab that holds what it held,
for `OPTIONS` callers, the Settings ribbon tab, DSETTINGS' Options…, CUI and ALIASEDIT, and `--dialog settings:<name>` of a
screenshot, which also takes the tab names: Appearance opens Display; Canvas and cursor, Drafting; Units and rounding and Text and
fonts, OpenCAD2D; Folder preference, Files; Save and export, Open and Save; **Security** opens System and then Security Options,
and **Shortcuts** opens User Preferences and then Command Aliases and Keys. A dialog opened that way, by name (CUI, ALIASEDIT,
the Settings tab's Security and Shortcuts buttons), applies and saves the settings and closes Options at its OK, so one OK is
enough, as it was before the tabs; opened by its button inside Options, OK only keeps the changes until Apply or OK of Options.
In a screenshot `--dialog settings:Security` draws the System tab of Options (no dialog is opened over it), `--dialog
settings-security` draws the Security Options dialog itself, and `--dialog command-aliases` draws Command Aliases and Keys.

### The Display tab

Two columns of groups, as AutoCAD's. A control AutoCAD has that OpenCAD2D does not do is grey: scroll bars, large buttons, ribbon
icon size, the seconds of the tool tips, extended and rollover tool tips, **Fonts…**, the rendered object smoothness and
contour lines, raster and OLE pan and zoom, true silhouettes. A variable of the drawing shown (the page mark of AutoCAD's Options)
shows that drawing's value and is set in it by Apply, not before, and is grey with no drawing open.

| Group | Controls |
|---|---|
| Window Elements | **Color theme** (Dark), **Show ToolTips** (TOOLTIPS; off, no tool tip opens), **Show shortcut keys in ToolTips** (off, the tip of a status bar button reads "Display grid (GRIDMODE)", not "Display grid (GRIDMODE, F7)"), **Colors…** |
| Layout elements | Display Layout and Model tabs (LAYOUTTAB), **Display printable area** (a dashed line inside the paper), **Display paper background**, **Display paper shadow**, Show Page Setup Manager for new layouts, **Create viewport in new layouts** (LAYOUTCREATEVIEWPORT: `LAYOUT New` also makes a viewport over the layout's printable area; on by default, as AutoCAD's) |
| Display resolution | Arc and circle smoothness (VIEWRES's circle zoom percent, 1 to 20 000, 100 here; kept, but arcs and circles are always drawn smooth), Segments in a polyline curve (SPLINESEGS) |
| Display performance | Highlight raster image frame only (IMAGEHLT), Apply solid fill (FILLMODE), Show text boundary frame only (QTEXTMODE), and OpenCAD2D's draw text too small to read as bars |
| Crosshair size | 1 to 100 per cent, a box and a slider (CURSORSIZE) |
| Fade control | **Xref display** (XDWGFADECTL, 0 to 90; an external reference is drawn that far towards the background, all of its content, the layer 0 content that takes the INSERT's layer included; it starts at 50, AutoCAD 2021's value, and a negative value keeps the fade off) and In-place edit and annotative representations (XFADECTL) |

#### Drawing Window Colors

**Drawing Window Colors** (Colors… of the Display tab, and Colors… of the AutoSnap settings on Drafting, which opens it on the 2d
Autosnap marker) is AutoCAD's dialog: a **Context** (2D model space, Sheet / layout, 3D parallel projection and 3D perspective
projection, grey, Block editor, Command line and Plot preview), an **Interface element** of it, its **Color** (Black, Red, Yellow,
Green, Cyan, Blue, Magenta, White, **Select Color…**), the greyed Tint for X, Y, Z, the four Restore buttons and a preview sketch of
2D model space in the colours chosen. What it changes:

| Context | Element | Setting |
|---|---|---|
| 2D model space | Uniform background | the canvas background (`canvasBackground`) |
| Sheet / layout | Paper background; Uniform background | the paper (`paper`); the area round the paper, which follows the canvas background until a colour is chosen |
| Block editor | Uniform background | the Block Editor's background (`blockEditorBackground`) |
| Plot preview | Uniform background | the ground behind the sheet of a plot preview, #5B6573 until a colour is chosen |
| the three drawing contexts | Crosshairs, Autotrack vector, 2d Autosnap marker | a colour for each, kept in `options` › `windowColors`; none chosen, they are drawn as they always were (light on a dark background, dark on a light one; the markers yellow on a dark background) |

Every other element of AutoCAD's lists (the grid lines, the dynamic dimension lines, the drafting tool tip, the control vertices
hull, the light and camera glyphs, and all of the command line) is listed grey. **Restore current element** and **Restore current
context** and **Restore all contexts** give the defaults of the settings above (nothing chosen for the crosshairs, the markers and the
layout's ground); **Restore classic colors** is a black 2D model space and a white sheet of paper with the other colours as they
always were, leaving the Block Editor's background and the plot preview's ground alone. **Apply & Close** keeps the colours until
Apply or OK of Options takes them; **Cancel** gives back everything the dialog changed. In a screenshot `--dialog window-colors`
draws the dialog, and `--dialog window-colors:Sheet / layout` opens it on another context.

### The Open and Save tab

| Group | Controls |
|---|---|
| File Save | **Save as**: the type Save As offers a drawing with no file yet (AutoCAD 2018 Drawing (*.dwg) by default; the other DWG and DXF types of Save As; a drawing that has a file is offered its own type); Maintain visual fidelity, Maintain drawing size compatibility, Thumbnail Preview Settings… and Incremental save percentage are grey |
| File Safety Precautions | **Automatic save** (the minutes being above 0; unticked, 0, and ticked again the last minutes), **Minutes between saves** (SAVETIME), OpenCAD2D's **Automatic save format** (DXF or DWG), **Create backup copy with each save** (ISAVEBAK); full-time CRC, the log file, the temporary file extension and the digital signatures are grey |
| File Open | **Number of recently-used files** (0 to 9: the start screen's list, and how many the settings keep unless the menu's is larger), **Display full path in title** (the title bar names the path of a drawing that has a file) |
| Application Menu | **Number of recently-used files** (0 to 50: the Recent Documents of the application menu; pinned files are listed besides) |
| External References (Xrefs) | **Demand load Xrefs** (XLOADCTL: Disabled, Enabled, Enabled with copy), Retain changes to Xref layers (VISRETAIN) and Allow other users to Refedit current drawing (XEDIT) of the drawing shown |
| ObjectARX Applications | all grey |

### The Plot and Publish tab

| Group | Controls |
|---|---|
| Default plot settings for new drawings | **Use as default output device** and its list (OpenCAD2D PDF, PNG, JPG, and the printers of Windows unless hidden): a layout that was never given a plotter opens the Plot dialog on it where this computer has it; **Use last successful plot settings** leaves it on the PDF writer. Add or Configure Plotters… is grey |
| Plot to file | **Default location for plot to file operations**: the folder Browse for Plot File starts in, where it exists, else the drawing's |
| Background processing options | Plotting and Publishing, the two bits of BACKGROUNDPLOT |
| Plot and publish log file, Auto publish | grey |
| General plot options | **When changing the plot device** (PAPERUPDATE: keep the layout paper size if the printer has it, or take the printer's first sheet), **OLE plot quality** (OLEQUALITY), **Hide system printers** (the Plot dialog lists the OpenCAD2D writers alone), OpenCAD2D's **Plot transparency override**; the spool alert and the OLE application are grey |
| Specify plot offset relative to | Printable area or Edge of paper (PLOTOFFSET) |
| (buttons) | **Plot Stamp Settings…** (the Plot Stamp dialog over the stamp the drawing shown plots with) and **Plot Style Table Settings…** |

#### Plot Style Table Settings

**Plot Style Table Settings** is AutoCAD's dialog: **Use color dependent plot styles** or **Use named plot styles** (PSTYLEPOLICY; a
drawing started with no template, by NEW's Open with no Template or by QNEW where no template is set, is a colour-dependent drawing
or a named-styles one accordingly), the **Default plot style table** (None, or the .ctb or .stb tables of the plot styles folder for
the behaviour chosen; the layouts of such a drawing plot with it where the folder has it), the **default plot style for layer 0** and
**for objects** (DEFLPLSTYLE and DEFPLSTYLE, enabled with named styles; kept, and not yet given to a new drawing's layer 0 and
objects), and **Add or Edit Plot Style Tables…**, which opens the Plot Styles folder (STYLESMANAGER). OK keeps the choices until Apply
or OK of Options takes them; Cancel gives them back. A drawing started from a template keeps the template's own plot styles. In a
screenshot `--dialog plot-style-table` draws it.

### The System tab

| Group | Controls |
|---|---|
| Hardware Acceleration, Current Pointing Device, Touch Experience | grey: Graphics Performance, the certification update, the pointing device and where it is taken from, the touch mode ribbon panel |
| Layout Regen Options | **Regen when switching layouts**, **Cache model tab and last layout** and **Cache model tab and all layouts**: LAYOUTREGENCTL 0, 1 and 2 of the drawing shown (2 by default); held until Apply, and grey with no drawing open. The value is kept and changes nothing here: a tab is shown from what is already drawn (MAXACTVP is kept the same way: every viewport that is on is drawn) |
| General Options | **Hidden Messages Settings** (below), **Beep on error in user input** (off by default: the window plays the system beep when the command line refuses an answer, "Invalid point." or "Requires numeric value." among them); Display OLE Text Size Dialog and Allow long symbol names (EXTNAMES, always on here) are grey |
| Help | **Access online content when available** (on by default; see [Help, online or on this machine](#help-online-or-on-this-machine)) |
| InfoCenter, dbConnect Options | grey |
| Security | **Security Options…**, [as above](#the-security-page) |

#### Help, online or on this machine

Every Help entry of the app (HELP and F1, the **?** button of the title bar, and the Help button of each dialog) opens its page
of the guide through one rule. With **Access online content when available** ticked, the page is opened on the documentation
site, `https://nguyenthanguth.github.io/opencad2d/`, in the browser, but only after the site has answered a HEAD request within
2 seconds; the request is made off the window's thread, so that the window is not held while it waits, and the answer, yes or no,
is kept for 10 minutes. Where the site does not answer (no network, a firewall, the site down), or the box is cleared, the same
page opens from the copy the setup installed in the `help` folder beside the exe, at the same heading: the address
`https://nguyenthanguth.github.io/opencad2d/guides/presenter/plot.html#the-page-setup` opens the file
`C:\Users\me\AppData\Local\Programs\OpenCAD2D\help\guides\presenter\plot.html` at `#the-page-setup`. Windows turns a `file:` address into a
plain path and drops the heading, so a page with a heading (or a query) is opened through a small redirect page, `go.html` in the
`OpenCAD2D-help` folder of the temporary folder (UTF-8, one file, written over each time), which sends the browser on to the address;
a page with no heading is opened as the file itself. Where the `help` folder has no such
file (the app run from a build folder, or from a setup made without the guides), the online address is opened whatever the box says.
The setting is `GlobalSettings.AccessOnlineContent` (`options.accessOnlineContent` of `settings.json`), on until a settings file says
otherwise. A browser keeps a page opened from the disk (`file://`) from running the scripts of the documentation site as docfx builds it,
so the setup carries a copy rewritten for it (`tools/docs/offline.py`, run by `publish-installer.yml` and checked in Edge by
`tools/docs/check-offline.mjs`): the header menu, the sidebar of the reference pages, the filter of the sidebar, the highlighting of code
and the search all work from the `help` folder, with no web server. The search is a small one run on the page, not the site's: a page
matches when it has every word typed, as part of a word, in its title or its text, and a page with a word in its title comes first.
The online site is not changed.

#### Hidden Message Settings

**Hidden Message Settings** (Hidden Messages Settings of the System tab) is AutoCAD's dialog: a search box, "Check messages to show:", a
tree of the messages the app can hide, and a preview of the message chosen. The four are Command Line › Close Window
(`askBeforeHidingCommandLine`), Fonts › Missing SHX files / Missing Fonts (`showMissingShxDialog`), Layer › Current Layer Off
(`currentLayerOff`, Ask, Yes to turn it off or No to keep it on; see
[Turning the current layer off](editing.md#turning-the-current-layer-off)) and Multiline Text › Unsaved
Changes (`mtextUnsavedChanges`, Ask, Yes or No). A message is ticked while it is asked; unticked it is hidden and the answer
kept is written beside it ("hidden: always Yes"). The boxes of the Layer and Multiline Text messages can be ticked, which asks
again, but not cleared there: a message that is shown has no answer to keep, and Yes or No is the choice of the message itself. A group is
ticked by its messages, and setting it sets them. The search keeps a message, or a group with all its messages, that has the
words in its title. **OK** keeps the choices until Apply or OK of Options takes them; **Cancel** gives back all four answers. In a
screenshot `--dialog hidden-messages` draws it with the Multiline Text message hidden.

### The User Preferences tab

| Group | Controls |
|---|---|
| Windows Standard Behavior | **Double click editing** (DBLCLKEDIT, on by default: a double click runs the editing command of the object under it, as AutoCAD 2021's Double Click Actions give it (see the mouse table above); off, it is two clicks), **Shortcut menus in drawing area** (SHORTCUTMENU other than 0; unticked sets 0 and ticked again gives back the bits it had, 11 first) and **Right-click Customization…** (grey while the box is unticked) |
| Insertion scale | **Source content units** and **Target drawing units**: INSUNITSDEFSOURCE and INSUNITSDEFTARGET, Inches by default, the units 0 to 24 of INSUNITS |
| Hyperlink | **Display hyperlink cursor, tooltip, and shortcut menu** (HYPERLINKOPTIONS, on by default): off, an object with a hyperlink shows no tip, does not follow it on Ctrl+click and adds no Hyperlink menu |
| Fields | **Display background of fields** (FIELDDISPLAY) and **Field Update Settings…** |
| Priority for Coordinate Data Entry | **Running object snap**, **Keyboard entry** and **Keyboard entry except scripts**: OSNAPCOORD 0, 1 and 2, now kept on this machine as AutoCAD keeps it |
| Associative Dimensioning | **Make new dimensions associative**: DIMASSOC 2 of the drawing shown, unticked 1; held until Apply, grey with no drawing |
| Undo/Redo | **Combine zoom and pan commands** and **Combine layer property change**: UNDO Control Combine and Layer of the drawing shown, which UNDOCTL reads as 16 and 32; held until Apply |
| (buttons) | **Block Editor Settings…** (grey), **Lineweight Settings…** (the dialog of LWEIGHT shown straight over Options, with the drawing shown), **Default Scale List…** (the dialog of SCALELISTEDIT shown straight over Options) and OpenCAD2D's **Command Aliases and Keys…**; the lineweight and scale list buttons are off with no drawing open; no command is run or typed for them, so a command that is running keeps its prompt; what their dialogs do is done when they close, not held for Apply, and where Options was opened while a command runs, that change joins the command's undo step |

#### Right-Click Customization

**Right-Click Customization** is AutoCAD's dialog over SHORTCUTMENU and SHORTCUTMENUDURATION: **Turn on time-sensitive right-click**
(bit 16: a click shorter than the duration is Enter, a longer one the shortcut menu), **Longer click duration** in milliseconds (100 to
10 000, 250 by default; grey while the box is unticked, a value outside it is refused and Apply & Close waits), Default Mode (nothing
selected: **Repeat Last Command** or **Shortcut Menu**, bit 1), Edit Mode (objects selected, bit 2) and Command Mode (**ENTER**,
**Shortcut Menu: always enabled**, bit 4, or **Shortcut Menu: enabled when command options are present**, bit 8). The duration is
the one the canvas holds a right click to, in place of a quarter of a second that was fixed: with 600, a click held 300 milliseconds is
Enter and one held 700 the menu. `SHORTCUTMENUDURATION` is a variable too, kept in the settings file (`options` ›
`shortcutMenuDuration`). **Apply & Close** keeps the choices until Apply or OK of Options; **Cancel** gives back both settings. In a
screenshot `--dialog right-click` draws it.

#### Field Update Settings

**Field Update Settings** has five boxes for the events at which the fields of the drawing update by themselves: **Open** (1),
**Save** (2), **Plot** (4), **eTransmit** (8) and **Regen** (16), the bits of FIELDEVAL, which is kept in the drawing, 31 at the start.
They are grey with no drawing open. **Apply & Close** holds the bits with the other variables of the drawing until Apply or OK of
Options gives them to it; **Cancel** drops them. In a screenshot `--dialog field-update` draws it.

### The Drafting tab

| Group | Controls |
|---|---|
| AutoSnap Settings | **Marker** (AUTOSNAP 1), **Magnet** (4), **Display AutoSnap tooltip** (2), **Display AutoSnap aperture box** (APBOX, off by default: while a point is asked and an object snap is on, a square the size of the aperture is drawn at the cursor, 10 pixels either side at the default), and **Colors…** (Drawing Window Colors on the 2d Autosnap marker) |
| AutoSnap Marker Size | a box and a slider, 1 to 20 (AUTOSNAPSIZE): 5, the default, draws the marker 9 pixels across, and 10 draws it 18 |
| Object Snap Options | **Ignore hatch objects** (OSOPTIONS 1) and **Ignore dimension extension lines** (4) of the drawing shown, held until Apply; Ignore negative Z object snaps for Dynamic UCS and Replace Z value with current elevation are grey |
| AutoTrack Settings | **Display polar tracking vector** and **Display full-screen tracking vector**: TRACKPATH, a clear bit showing the vector (an unticked polar box is bit 2, an unticked full-screen box bit 1); and **Display AutoTrack tooltip** (AUTOSNAP 32) |
| Alignment Point Acquisition | **Automatic** or **Shift to acquire** (POLARMODE 8) |
| Aperture Size | a box and a slider, 1 to 50 pixels (APERTURE) |
| (buttons) | Drafting Tooltip Settings…, Lights Glyph Settings… and Cameras Glyph Settings…, grey |

TRACKPATH is 0 by default, as AutoCAD's, and an object snap tracking path then runs across the whole canvas, both ways from the point
acquired through the cursor's: where it ran only between them before, it now runs on to the edge, as AutoCAD draws it; with the bit 1 it
is back between the point and the cursor, and with the bit 2 the polar tracking path from the base point is not drawn. These
are all variables, so a SETVAR takes effect at once, as the ones of the tab do.

With ORTHO on, object snap tracking goes on as AutoCAD 2021's does (measured in acad.exe, a LINE from 30,40 with a point acquired
at 100,100, the aperture 10 pixels): the cursor stays on the level or upright axis from the base point, and a tracking line from
a point acquired that passes within the aperture of the cursor puts the point where it crosses the axis, wherever that lies. The cursor at 100,80, on
the upright line x = 100, gives 100,40, and the cursor at 101.5,42 gives 100,40 too, where 3.1 units off the line gives only the
ortho point; the cursor at 60,98, 2 units from the level line y = 100, gives 30,100, where that line crosses the upright axis x = 30.
An object snap within the aperture of the cursor still wins over the crossing, as it does with ORTHO off. With ORTHO and POLAR both
set (by variables), AutoCAD ignores ortho, and so the tracking does. The extension and parallel lines and the extension of an
arc, taken alone, are unchanged under ortho; their crossings with tracking lines, which gave a point off the axis before, are
dropped under ortho, which is not measured in AutoCAD. A tracking line along the axis gives nothing (a
cursor 1 unit from x = 100 on the axis x = 98 stays at 98), and the crossing of two tracking lines is not taken: with one point
acquired at 100,100 and one at 250,150, the cursor at 101,149 gives 30,150, on the axis and the level line, and not 100,150 as
with ORTHO off. With POLAR on and ORTHO off, the polar rays from the base point cross the tracking lines as before: the cursor
at 101.5,42 gives 100,40.

### The Selection tab

| Group | Controls |
|---|---|
| Pickbox size | a box and a slider, 0 to 50 pixels (PICKBOX) |
| Selection modes | **Noun/verb selection** (PICKFIRST), **Use Shift to add to selection** (PICKADD 0; unticked 2), **Object grouping** and **Associative Hatch** (PICKSTYLE 1 and 2), **Implied windowing** (PICKAUTO 1, which AutoCAD's help scopes to "Select objects:": at that prompt of a command a click on nothing starts a window, and off it starts none and no window is dragged; at the Command prompt a window is started whatever it says), **Allow press and drag on object** (2: with Press and drag or Both, a window or a lasso may start on an object, where a press picks the object otherwise) and **Allow press and drag for Lasso** (4), **Window selection method** and **Object limit for Properties palette** |
| Selection effect color | the colour of the objects selected |
| Ribbon options | Contextual Tab States…, grey |
| Grip size | 1 to 20 on the slider (GRIPSIZE takes up to 255 in its box) |
| Grips | **Grip Colors…**, **Show grips** (GRIPS), **Show grips within blocks** (GRIPBLOCK), **Show grip tips** (GRIPTIPS), **Show dynamic grip menu** and **Allow Ctrl+cycling behavior** (bits 2 and 1 of GRIPMULTIFUNCTIONAL), **Object selection limit for display of grips** (GRIPOBJLIMIT, 100 by default); Show single grip on groups and Show bounding box on groups are grey |
| Preview | **When a command is active** and **When no command is active** (SELECTIONPREVIEW 2 and 1); Visual Effect Settings… (whose Exclude boxes are PREVIEWFILTER, set on the command line for now), **Command preview** (COMMANDPREVIEW: ticked for 1, which previews the result of TRIM, EXTEND, BREAK, LENGTHEN DElta, Percent and Total, OFFSET, FILLET, CHAMFER and BLEND; unticked for 0, which draws none); Property preview is grey |

**Window selection method** is PICKDRAG: **Click and click** (0), **Press and drag** (1) and **Both - Automatic detection** (2, the
default). It is one store with the old Select by dragging, which is PICKDRAG 1: a settings file from before the merge that has
`canvas` › `selectByDragging` true reads as PICKDRAG 1 where the file keeps no PICKDRAG, and the file is written with PICKDRAG in
`support` › `systemVariables` and no longer with the flag. With 0 a box is only clicked at its two corners and a press and drag on
nothing draws no lasso; with 1 a box is pressed at one corner and let go at the other, and a click on nothing
starts none; with 2 a click on nothing opens a box that the next click ends, and a button held and dragged round objects draws a
lasso.

With 2 a press on nothing begins as click and click, as in AutoCAD 2021: the box follows the pointer at once, and it becomes a
press and drag only once the button has been held. Let go within half a second, the box waits for its second click however far
the pointer went, so a hand still moving as it clicks draws no lasso. Held for half a second it is a press and drag once the
pointer is more than 30 pixels from the press, across or down; held for a second, more than 5 pixels. The box then turns into
the lasso, which begins at the corner pressed and follows the path drawn since. The same holds at "Select objects:". A press
and drag from an object, a selected object or a grip, and TRIM's freehand path, do not wait.
The lasso is also off with PICKAUTO's 4 off, and with 2 a press and drag then makes a box as the button is let go. A press on an object already selected, dragged while no command runs, is a drag of the selection and starts neither a lasso nor a box, whatever PICKAUTO's 2 says, as AutoCAD 2021's documentation has it (see [Dragging the selection](#dragging-the-selection)). PICKAUTO's 2 acts on a press on an object not selected. With Shift held the drag from a selected object draws the lasso or the box that takes away, as anywhere. A lasso drawn clockwise is a window and counter-clockwise a crossing; Space while it is drawn
turns it to the next of Window, Crossing and Fence, as in AutoCAD 2021, and the command line says which (`Fence Lasso  Press
Spacebar to cycle options`). A fence is the dashed line drawn, not closed back, and takes what it crosses. **Object limit for Properties palette** (PROPOBJLIMIT, 0 to 32 767, 25 000 by default; 0 sets no
limit): a selection of more objects shows its count in the selection box ("30 objects selected"), the limit in a line under it and
no row at all, so that no row sets the defaults of new objects through the palette, and its objects are not looked over. The ribbon's Layer, Color, Linetype, Lineweight and Transparency boxes go blank for such a selection too, and so do its text, dimension, multileader and table style boxes (no style is shown, not the drawing's current one); the objects are not read to fill them, and a style picked in one of the style boxes still restyles the selected objects of its kind, which are read at the pick.

#### Grip Colors

**Grip Colors** is AutoCAD's dialog, four colours in its order: **Unselected grip color** (GRIPCOLOR, 150), **Hover grip color**
(GRIPHOVER, 11), **Selected grip color** (GRIPHOT, 12) and **Grip contour color** (GRIPCONTOUR, 251), each an index colour from 1 to 255
chosen from Red, Yellow, Green, Cyan, Blue, Magenta and White, the colour now, or **Select Color…** (an index; a true colour cannot be a
grip variable). The swatch is the colour the canvas draws: index 150 is drawn in the `grip` colour of the settings, which the Selection tab
no longer edits (the old Unselected grip colour row is gone), and 11, 12 and 251 in the grip colours of the dark theme, #FF7F7F, #F85149
and #5A5A5A. **OK** keeps the four variables until Apply or OK of Options takes them and gives them to the canvas; **Cancel** gives
them back, a variable that was never kept staying unkept. In a screenshot `--dialog grip-colors` draws it.

### The categories

Before it had tabs, the dialog had eight categories, none of them about drawings made from a model; their rows are the rows
the tabs show, the table of the tabs above saying where. The JSON keeps the
settings of such drawings, which a host that makes model drawings reads and neither that dialog nor the presenter shows or applies: the preset,
sheet, orientation and projection of a new drawing, the model-change check and its interval, the DXF layout and opening the
folder after an export, the colour of hidden lines, the decimals of dimensions and the height of titles, and the font and height of drawing text. A file that holds them keeps them, and OK writes them back as they were.

| Category | Holds | Defaults |
|---|---|---|
| Appearance | the colours of the canvas, paper, visible lines, selection and grips; the crosshair, pickbox and grip size; the grid; line weights | canvas `#000000`, paper `#FFFFFF`, selection and grips `#3D9BFF`, crosshair 5 %, pickbox 5 pixels, grip size 5 (a square 15 pixels across; 1 to 255), grid off, line weights shown |
| Canvas and cursor | the wheel zoom and its direction, the object snaps, the aperture, the polar increment, what F3 does, the lines of command history kept | 1.5 a notch (1.01 to 4, ZOOMWHEEL turns it round; a file saved with 1.2 keeps 1.2), Endpoint, Center, Intersection and Extension (OSMODE 4133, as a new AutoCAD profile; settings already saved keep their own), 10 pixels (1 to 50), 90 degrees (0 to 360, POLARANG), F3 toggles them, 400 lines (50 to 100 000) |
| Units and rounding | decimals of coordinates and angles; the separators | 2 and 1 decimals; thousands parted by a space, decimals by a point |
| Text and fonts | the UI font, chosen from the font families installed on Windows (each shown in its own face) or typed; what Esc in the MTEXT editor with changes does (Hidden messages); the replacement font of a font not found (FONTALT), whether the Missing Fonts dialog is shown on opening a drawing, the font mapping file (FONTMAP) and the fonts drawn in others | UI font Inter, Esc asks, `opencad2d`, the dialog on, no mapping file, no substitutions |
| Folder preference | the font search folders and the support file search folders (linetypes, hatch patterns and AutoLISP files), each in order, with the default Fonts, Hatches, Linetypes, Lisps and DrawingTemplates folders next to the dll shown read-only under them (a Plugins folder is beside them too, but it holds no search path: see [Command plugins](plugins.md#where-a-plugin-lives)); the Python each Python tool and PYRUN make their environment from (a `python.exe` or its folder; see [Python commands and tools](python.md#finding-python)), with the default Pythons folder next to the dll as a read-only row (Open folder, "(default)" or "not found") and the Python Startup Suite listed under it, one tool to a line in the order they load, read-only (Load/Unload Applications changes it); the Python section is shown only where the app uses Python | none; Python found automatically |
| Security | where AutoLISP, Python and plugin code may be loaded from: SECURELOAD, the trusted folders (TRUSTEDPATHS), LEGACYCODESEARCH and the files answered Always Load (see [The Security page](#the-security-page)) | SECURELOAD 1, no trusted folder but the app's own, LEGACYCODESEARCH 0, none |
| Shortcuts | the aliases and the keys | AutoCAD's (see [Editing](editing.md#aliases-and-keys)) |
| Save and export | the save folder, autosave (how often, and its format, DXF or DWG); Template settings: the template folder and the default template for QNEW (see [Drawing templates](#drawing-templates)); Other programs: whether other programs may connect and drive the app (see [Driving the app from another program](remote.md#the-setting)) | empty, which is the user's Documents, 10 minutes, DXF; template folder empty, which is the `DrawingTemplates` folder next to the dll, no default template for QNEW, which is the built-in metric one; other programs allowed to connect |
| Drawing text (file only) | the font a style's missing font is drawn in where the replacement is not found either, the heights of drawing text: the text height is the `$TEXTSIZE` of a new drawing made from the built-in metric template (a drawing already open, or one made from a template file, keeps its own), and DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER and DIMANGULAR write their text at the text height | drawing font Arial, text 2.5, titles 5 |

The Files tab lists the folders you add under Support File Search Path and Font File Search Path, each editable, and the
Working Support File Search Path lists yours and then the default folder next to `OpenCAD2D.Core.dll` for each kind,
read-only, marked "(default)" with its full path ("(default) not found" where the folder is missing); Browse… on one opens it in
Explorer. The defaults are never saved into the settings file. A line under the tree says the order for the node selected. The default folders are
`Fonts`, `Hatches`, `Linetypes`, `Lisps`, `Plugins` and `DrawingTemplates` beside the dll (the dll's folder, not the exe's, so that an app which embeds it, such as
a host that makes model drawings, finds the same ones). Put SHX fonts and big fonts, `.ttf`, `.ttc` and `.otf` files in `Fonts`, `.pat` files
in `Hatches`, `.lin` files in `Linetypes` and AutoLISP files (`.lsp`, and the `.dcl` files they use) in `Lisps`. A font, a pattern file or a linetype file is looked for in three places, in this
order: (1) the folders you set in Options › Files › Support File Search Path (fonts: Font File Search Path), in order; (2) the default folder of its kind next to the dll and its subfolders (below); (3) the built-in
font (OpenCAD2D ISO), patterns (48) and linetypes (39). A folder that does not exist is passed over without a word. Each default folder is read with its subfolders, at any depth, in one order: depth first, a folder's own files first by name (letters of either case the same, then as written), then its subfolders in the same order, so `Fonts\Company\abc.shx` is found, a file at the top level comes before one in a subfolder, and of two files of one name (two `mine.lin`, a `sheet.dwt` in `DrawingTemplates` and in `DrawingTemplates\Old`) the first in that order wins and the other is named in one line of the debug log. A subfolder that is a junction or a symbolic link, or is hidden or a system folder, is not entered; one that cannot be read (access denied) is passed over and the walk goes on. The folders you add in Folder preference are read as they were, without their subfolders. The
folder of the drawing is looked in for fonts alone, before all three, as AutoCAD 2021 looks there first, and not for patterns
or linetypes (xrefs and images are found relative to the drawing too). TrueType fonts installed in Windows are found as before, first: a style naming a typeface is drawn by the canvas, and a
style naming a `.ttf` file finds it in the Windows Fonts folder; for a typeface Windows does not have, a `.ttf`, `.ttc` or `.otf`
file whose family name is that typeface is looked for in the folders of (1) and then in `Fonts` of (2), and drawn from it with no
installing (and it is not listed as missing); a style's Bold or Italic face is picked where a matching file is present, else the upright regular face of the family is preferred (including weighted family names such as `Roboto Light` and localized subfamilies). A replacement or substitution named without an extension looks for an `.shx` file before an installed TrueType family of the same name, and a style naming an SHX font with a dot and no `.shx` suffix (such as `my.1`) resolves and reports it as `my.1.shx`. Each folder is
listed again at each look and the family names of a file are read once, while its size and time stay as they were. `Fonts` holds
`opencad2d.shx`, the built-in font as a compiled SHX unifont file of 8 685 bytes, to use elsewhere (put it in AutoCAD's Fonts folder
and a style naming `opencad2d.shx` draws there as it does here; AutoCAD 2021 gives the same text boxes to four decimals);
`Hatches` holds
`OpenCAD2D.pat` and `Linetypes` holds `OpenCAD2D.lin`, the 48 patterns and the 39 linetypes of the built-in sets in
AutoCAD's `.pat` and `.lin` formats, as models for your own files; the name `opencad2d`, `OpenCAD2D.pat` or `OpenCAD2D.lin` always
means the built-in font or set, so editing the copy changes nothing, and a test keeps the files equal to the font and the sets. The linetypes that carry the names AutoCAD users type (BORDER, CENTER, DASHDOT, DASHED, DIVIDE, DOT, HIDDEN and PHANTOM, each with its `2` and `X2`, and GAS_LINE) have the dash lengths AutoCAD gives them, so that a drawing looks the same in both programs: the file is in millimetres (CENTER `31.75, -6.35, 6.35, -6.35`, HIDDEN `6.35, -3.175`), and loading one into a drawing whose MEASUREMENT is 0 writes it in inches (CENTER `1.25, -0.25, 0.25, -0.25`, HIDDEN `0.25, -0.125`), as AutoCAD takes `acad.lin` for such a drawing and `acadiso.lin` for a metric one. A linetype the drawing has already is never changed, and the `ACAD_ISO` types stay in millimetres in both. A routine or a script that names AutoCAD's files at -LINETYPE Load (or in `(command "_.-LINETYPE" "_Load" "Dot" "acadiso.lin" "")`) is answered: where no file of the name is found, `acadiso.lin` means these linetypes in millimetres and `acad.lin` means them in inches, whatever MEASUREMENT is, and a file of that name on the search path comes first. `Lisps` ships with one sample routine, `DrawingInfo.lsp`: every `.lsp` file in it, at any depth, is loaded into each drawing when it opens, after `acaddoc.lsp` and before the Startup Suite, in the order of the walk (the folder's own files by name, then its subfolders), and the folder itself is on the AutoLISP search path after the support folders (see [The Lisps folder](lisp.md#the-lisps-folder)); it is under the program folder, so SECURELOAD always trusts it. `Plugins` holds command plugins and no search path: every `.dll` directly in it, and every folder below it that holds `.dll` files as one plugin, is loaded once when the app starts, in the order of the walk, with no question, as [Command plugins](plugins.md#where-a-plugin-lives) says; the Plugin manager shows it first among the trusted folders. It ships with three sample plugins — `DrawingInfo` (`CSINFO`), `DrawRandom` (`CSRANDOM`) and `HelloWorld` (`HELLOWORLD`) ([the sample plugins](plugins.md#the-sample-plugin)). `DrawingTemplates` is where a drawing saved as a `.dwt` is
put to be used as a template, and ships with the sample `OpenCAD2D-mm.dwt` (see [Drawing templates](#drawing-templates)). Each folder has a
`README.txt` that says the same.

The crosshair size (`CrosshairPercent`, CURSORSIZE) is a share of the canvas: at 5 % each line is 5 % of the larger side of
the canvas long, centred on the cursor; at 100 % the lines are infinite, as AutoCAD's, and run from edge to edge of the
canvas (through a viewport, of its frame) wherever the cursor is.

In Command Aliases and Keys (the button of User Preferences) a Keys cell takes the keys pressed in it, as the shortcut key box of AutoCAD's Customize User
Interface does: Ctrl+Shift+D pressed shows `Ctrl+Shift+D` in place of the command's keys, Backspace or Delete clears them,
and Esc gives back those it had when the cell was entered. A key with Ctrl or Alt, or F1 to F24, is taken; a letter alone or
with Shift alone is typing and is not. Aliases are still typed, parted by commas; the Alias cell is 190 pixels wide and a long list, as the 39 characters of `DIMHORIZONTAL, DIMLIN, DIMVERTICAL, DLI`, is drawn over as many lines as it needs, the row growing with it, so that no alias is hidden. **Import acad.pgp…**, left of Reset to
AutoCAD defaults, reads the aliases of a `.pgp` file you pick as AutoCAD does (`ALIAS, *COMMAND`, a hyphen kept, `;` starting
a comment, external commands passed over) and merges them, the file's winning: a file of `ZZ, *ZOOM`, `L, *PLINE`,
`C, *CIRCLE`, `QQ, *NOSUCHCOMMAND` and one line of nonsense says "acad.pgp: 1 alias added, 1 changed, 1 unchanged; 1 skipped,
its command not in this app; 1 line not read." An alias of the file that is the name of another command of the app is left
out and counted ("1 alias left out, the name of a command"): a name wins over an alias where a word is typed, so it could
not be used, and the page would show it in red and keep Apply and OK off. AutoCAD 2021's acad.pgp has one, `DXFOUT, *SAVEAS`,
as DXFOUT is a command of its own here. After an import that changed something Apply and OK are on, as they are with any
edit that leaves nothing in red. No acad.pgp is shipped; nothing is taken until Apply or OK. The aliases are also kept in an `acad.pgp`, as AutoCAD keeps them (ALIAS, *COMMAND to a line). The app reads, for every drawing it opens, the first `acad.pgp` of the folders of Support File Search Path (the drawing's own folder is not looked in) and then `%AppData%\OpenCAD2D\acad.pgp` beside the settings over it, and REINIT reads them again into every drawing open, taking back an alias the files no longer hold (see [the aliases and keys](editing.md#aliases-and-keys)). Apply or OK writes the aliases changed on this page to `%AppData%\OpenCAD2D\acad.pgp`, the only file the app writes, and the command line says so; the file is made with the changed aliases alone, under a header and User Defined Command Aliases, and an existing one keeps its comments, its external commands, its encoding, its line endings and the trailing comment of a line changed. An alias cleared here is taken out of it. An alias that acad.pgp holds is shown on this page and is not kept in the settings, so that taking it out of the file takes it out of the app. One that comes from the acad.pgp of a support folder, which the app only reads, cannot be cleared here: the command line says that the alias comes from that file and can only be removed there, and it is back on the page the next time. An alias the page sets to AutoCAD's own value is not added to a file that has no line for it, so that a reset leaves the file clean. Where the file cannot be written, the command line says so and the settings keep the aliases all the same. Clearing a custom alias or key and pressing Apply or OK drops it from every open command line at once and from the saved settings (reopening the page does not bring it back), and where a user alias or key replaced one that was already in the drawing from the window, a plugin or an extension (such as moving `DS` from `DSETTINGS` to `DIST`), removing it or pressing **Reset to AutoCAD defaults** restores the alias or key it replaced in every open drawing whose target command is still present and in new ones while bringing AutoCAD's own shortcuts back to their defaults (a plugin loaded into an open drawing while a user setting already holds its alias is not restored there).
Each command of the page has a short description of what it does
(`DIVIDE`, "Points or blocks at equal parts of an object").
The defaults are AutoCAD's where it has one. Numbers show as the units say: `FormatNumber(12345.678, 2)` is `12 345.68`, and
with a comma for the thousands `12,345.68`. The thousands cannot be parted by the decimal separator: `ThousandsSeparator =
"Point"` with `DecimalSeparator = "Point"` throws. `SetShortcuts(aliases, keys)` replaces the aliases and keys, and
`ShortcutConflicts(names)` says an alias that is the name of another command ("The alias DU is the name of the command DU");
`ToShortcuts()` gives the [`CadShortcuts`](xref:OpenCAD2D.CadShortcuts) a registry takes.

### What the text settings reach

TEXT, -TEXT, DTEXT and MTEXT take the width factor and the slant of the current text style, as AutoCAD 2021 does, and no
setting gives them another: a style 0.7 wide makes text 0.7 wide, and an MTEXT opens its words with no width code, so it is
drawn at the style's width. A `widthFactor` an older settings file holds is read and dropped. The height TEXT and MTEXT offer is not a setting of the window but the drawing's `$TEXTSIZE`, for every host (the window, the MCP server, Remote, AutoLISP): a height typed in TEXT or MTEXT sets TEXTSIZE, as AutoCAD's does, and the text height of Global settings is the TEXTSIZE of a new drawing made from the built-in metric template, not a height given to the drawings already open. The dimension commands write the
words of a dimension at the DIMTXT of the current dimension style, as AutoCAD 2021 does, and write no override for it; the text
height of Global settings is the DIMTXT of the current style of a new drawing made from the built-in metric template, and of
no drawing already open. Drawings that hold the overrides of an earlier version keep them.

### In the dialog

The dialog edits a copy of the window's settings, with OK, Cancel, Apply and Help (Reset is on the Profiles tab). Apply gives them to the
window at once, OK applies and saves them to the file, and Cancel drops them. A value the settings refuse shows why and is not
taken, and a shortcut that clashes shows with whom; Apply and OK wait until every one is put right. The recent files, command uses and plugin values that Remote, MCP or a tool record while the dialog is open are kept on Apply and OK, not put back as the dialog found them. Applied at once are the
snaps, the grid, the coordinates of the status bar, and the aliases and keys of every command line open; the canvas takes
the rest.

### The Security page

Security Options, the dialog the System tab's **Security Options…** button opens (it was the Security page, marked NEW), sets where AutoLISP, Python and plugin code may be loaded from, as AutoCAD 2021's Security
Options and its Trusted Locations do, in their words. [Trusted folders and SECURELOAD](lisp.md#trusted-folders-and-secureload)
has the rule each setting feeds.

- **SECURELOAD**: three radios, `Least secure setting- Load executable files from all locations without displaying a
  warning.` (0), `Load executable files from Trusted locations, and display a warning for other locations.` (1, the
  default) and `Most secure setting-- Load executable files from Trusted locations only.  All other executable files will
  be ignored.` (2).
- **Trusted folders for executable files:** the folder of the app first, greyed and marked as always trusted with every
  folder below it, then the entries of TRUSTEDPATHS as they are kept. Add folder… shows the Windows folder picker, which can choose a folder you cannot write in, such as one of Program Files, and adds it; Remove,
  Move up and Move down work on the entry chosen, and Include subfolders adds or takes off its `\...`, so that `D:\Lisp`
  becomes `D:\Lisp\...` and trusts the folders below it too. An entry whose folder is missing, or that does not start at a
  drive or a share, is marked "(not found)" and trusts nothing.
- **When searching for executable files:** `Exclude the Start In or drawing folders (recommended)` (LEGACYCODESEARCH 0)
  and `Include the Start In and drawing folders` (1). At 0 a file of code named with no folder, at `load`, `findfile`,
  SCRIPT, NETLOAD or CUILOAD, is looked for on the support path alone, as AutoCAD 2021 looks for it: `SCRIPT zz` with
  `zz.scr` beside the drawing answers `"zz.scr": Can't find file.`
- **Files always loaded: 3** counts the files answered Always Load, and Forget empties the list, so each is asked about
  again; AutoCAD gives no way to take such an answer back.

A folder the app can write in, as most of a user's own folders are, asks first, as AutoCAD's Options does: **Trusted File
Search Path - Security Concern**, `The location specified is not read-only.  What do you want to do?`, `Specifying a
writable folder can leave your computer vulnerable to malicious code.`, with Cancel, which adds nothing, and Continue. The
app finds out by making an empty file in the folder and deleting it on the spot. SETVAR and `setvar` of TRUSTEDPATHS never
ask, nor does AutoCAD.

OK of the dialog keeps its changes until Apply or OK of Options takes them, as the tabs' do, Forget included; Cancel of the
dialog gives back what it found, and Cancel of Options leaves everything as it was; Reset, on the Profiles tab, gives SECURELOAD 1, no trusted folder and LEGACYCODESEARCH 0 back and keeps the files always loaded, which are the
user's answers. A SETVAR of the three variables at the command line, and a file answered Always Load, are saved to the
settings file at once. They are kept under `security`:

```json
"security": {
  "secureLoad": 1,
  "trustedPaths": "D:\\Lisp\\...;D:\\Python",
  "legacyCodeSearch": false,
  "alwaysLoaded": [ "<SHA-256 of the file's bytes>|C:\\Users\\you\\Downloads\\tools.lsp" ]
}
```

The warning a file outside the trusted folders brings at SECURELOAD 1 is AutoCAD's, **Security - Unsigned Executable
File**, 616 pixels wide over the main window: the file's name, `Unknown Publisher`, its folder, `None` for the issuer and
its date, then Always Load, Load Once and Do Not Load, the last the default. Its link `How do I decide what files to load?`
opens [that section](lisp.md#trusted-folders-and-secureload). The same window asks for a Python file run by PYRUN and for the `__init__.py` of a Python tool loaded by PYLOAD.

## Autosave

Every minute the window looks at the clock, and where `AutosaveMinutes` have passed (10 by default, 0 for never) it saves a
copy of each open drawing with changes not saved, and says each on the command line as AutoCAD does,
`Automatic save to D:\jobs\plan.autosave.dxf ...`. For a drawing with a file, the copy lies beside the file: `plan.autosave.dxf` for `plan.dxf` and
`plan.dwg.autosave.dxf` for `plan.dwg`, so that the two open from one folder keep copies of their own; if the drawing's folder is read-only or unavailable, autosave falls back to the autosave folder instead of failing silently. For an untitled drawing
(`Drawing1.dwg`, `Drawing2.dwg`, never saved), the copy goes to the autosave folder (`GlobalSettings.AutosaveFolder`, `%LocalAppData%\OpenCAD2D\Autosave`
by default; a relative or malformed value falls back to the default) with the drawing's title and a per-drawing tag (such as `Drawing1.dwg_a1b2c3d4.autosave.dxf`), so two untitled drawings
and two running instances of the app never clash. Each running session that autosaves holds a lock marker (`session-<guid>.lock`)
in the autosave folder recording the copies it wrote, and deletes that marker on a normal exit; on startup after a crash, entries on temporarily unreachable network shares are kept in the marker until the share can be reached again. There is one copy of
a drawing, written over at each autosave; there are no numbered copies and no setting for how many are kept (Global
settings had Backups kept, which is gone; a settings file that still has `backupsKept` is read as before and the value
dropped). `AutosaveFormat` (Options › Open and Save › File Safety Precautions, **Autosave format**) is DXF by default, or DWG: the copy
is then `plan.autosave.dwg` (`plan.dwg.autosave.dwg` for `plan.dwg`, or `Drawing1.dwg_a1b2c3d4.autosave.dwg` for an untitled drawing), written by the presenter's DWG writer in the version
the drawing was last saved as, or AutoCAD 2018 for a drawing never saved as a DWG; a drawing the DWG writer refuses gets no
copy that time, and the log says so. A DXF holds none of the objects a drawing opened from DWG keeps without reading them, such as what `vlax-ldata-put` writes, so a drawing recovered from a DXF copy is without them. The numbered copies older versions wrote (`plan.autosave1.dxf`) are not written or
deleted any more, and the Drawing Recovery Manager still lists and opens them, after the one copy of their drawing.
Each copy is written to a temporary file and put in the place of the last one when whole, so that a failed autosave leaves the last copy; an autosave never makes a `.bak`. A copy that could not be written (a file another program holds open and no fallback folder to write to) is said once on the command line, the drawing stays due, and the next autosave tries it again without another edit.
The user's file itself is never written. A command may wait for hours in a drawing that is not shown: that drawing's copy
is written as the drawing stood before the command, which goes on as it was. With `LINE` begun in `a.dxf`, one segment drawn
and `b.dxf` shown, `a.autosave.dxf` holds `a.dxf` without the segment; it is written again at each interval until the command
ends. A copy holds what a save writes from beside the
drawing too: the UCS and the tiles of model space changed since the last save, the snap and grid set in a viewport, and the
objects HIDEOBJECTS and ISOLATEOBJECTS hid, shown. A drawing with a command running in the drawing shown, with a reference edited in
place (REFEDIT: its file would hold the working set's copies, as Save refuses), or with the Block Editor open (BEDIT: its copy
would hold uncommitted block edits, as Save refuses; logged when skipped, and a crash during BEDIT likewise leaves any earlier
pre-BEDIT copy untouched rather than writing uncommitted block edits) is left for the next time, without restarting the autosave
clock so the next 1-minute check writes the copy as soon as the command, REFEDIT or BEDIT ends, and the copies are not
listed in the file list.

A copy is written only when the drawing has changed since its last copy (or since it was saved): a drawing modified once is not
written again at every interval, so a large DWG does not stop the window for nothing. A file that is not a `.dxf` keeps its
whole name in the copy's, `plan.dwt.autosave.dxf` for `plan.dwt`, so that `plan.dxf` and `plan.dwt` in one folder keep copies of their
own. A copy this run wrote is removed when the drawing is saved (Save, Save As, QSAVE) or closed, and when the window closes, as
AutoCAD removes its `.sv$` file; a copy an earlier run left, after a crash, is kept for the Drawing Recovery Manager.

Windows logging off, shutting down or restarting does not close the window by its x, so the app asks about the drawings with changes
not saved at that moment too, once for all of them, as AutoCAD does: Save, Don't save, or Cancel, which stops the logoff or shutdown.

## Opening a drawing

The app's window opens a drawing in the background (`MainViewModel.OpensInBackground`, set by the window; `OpenAsync`
opens one so whatever it says): the file is read and its display list and pick index made on a worker thread, and the
drawing is shown once they are made. Meanwhile the status bar's [progress meter](#the-progress-meter) shows how far it has
got, "Opening plan.dxf" and its bar, with a Stop button (`OpeningText` still says "Opening plan.dxf: drawing 45 %"), and
the window answers: the view shown pans and zooms, another drawing open is shown from the file
list, and Esc or Stop stops the opening, the command line saying "Opening plan.dxf stopped." A command typed or started
meanwhile is not run, so that none runs on a drawing half drawn: "LINE not run: plan.dxf is still opening. Run it again once
it is shown, or press Esc to stop opening it." One drawing opens at a time; another asked for meanwhile (several
dropped on the window, several chosen in Select File, several named on the command line) waits, the command line saying
"b.dxf will open once a.dxf is shown.", and opens when the one before it is shown, so that every one opens, in order,
and the last is the one shown. One that cannot be read is said and the rest still open, one open already is shown in its
turn, and Esc stops the one opening and those that wait. The same one asked again waits with it. The extensions are told
of the drawing, and its fonts set, on the window's thread between the reading and the drawing, as before. A drawing of 1 000 000 entities that held the window for 15 s, its first
frame included, holds it now for 0.2 s at most while it opens, then 0.8 s for its first frame. A test or a screenshot opens
the drawing before `Open` returns, as before.

Esc and Stop are answered within a few milliseconds, whatever the opening is doing. `CadDocument.Open(path, progress,
cancellationToken)` looks at its token every 4 096 records as the text of a DXF is walked, its handles scanned and its
entities of model space listed, and the display is looked at every 4 096 entities from the list of them on; a DWG is looked
at before each page of it is unpacked, before each object is read, before each entity and object is written as DXF and every
4 096 records as that DXF is walked, so that it is stopped as a DXF is (it was looked at once before it was read and not again
until its display was made: a DWG of 300 000 entities, 1.6 s to read, stopped 100, 400 and 1 000 ms in answered 1 351, 1 180 and 545 ms late,
and answers 1 ms late now, 31 ms at the very end). On a DXF of 1 000 000 entities (77 MB) the time from Esc
to the window free, asked at 20 to 2 000 ms into the opening, was up to 0.74 s, and 0.4 to 0.5 s while the file was read,
and is 59 ms at most now. Opened and drawn to the end, the drawing takes the time it took (open and display 5.3 to 5.6 s, 8.2 to 8.6 s under .NET
Framework 4.8), and the display list is the one it was, item for item.

OPEN is the Open dialog of Ctrl+O, with or without a drawing, and with FILEDIA 0 it asks on the command line, `Enter name of
drawing to open:` (as AutoCAD 2021's resources word it): a name with no extension is looked for as `.dwg` and then as `.dxf`, one
with no folder in the folder of the drawing shown and then in the folder the app runs in, and the drawing is opened as Ctrl+O opens
one once the command has ended; `Cannot find the specified drawing file.` where there is none. OPENURL and DXFIN are its aliases.
DRAWINGRECOVERY (DRM) lists on the command line the copies [autosave](#autosave) keeps, those beside the drawings of the Drawings
list (shown or not), of the drawings open, of Recent Documents and in the autosave folder (`%LocalAppData%\OpenCAD2D\Autosave` by default, or
`GlobalSettings.AutosaveFolder`, so copies of both named and untitled drawings left after a crash are found right after a restart, with no drawing
open; a folder named two ways, such as `C:\PROGRA~1\Plans` and `C:\Program Files\Plans`, or `Z:\plans` and `\\server\share\plans` for a drive mapped to that share, is scanned once and each copy is listed once; folders are scanned off the UI thread with a 3-second limit per folder, missing folders are skipped quietly, any folder that times out or fails to open is reported as `Could not read backup folder: <folder>.`, and the command-line list skips a copy deleted meanwhile),
by folder, drawing and age, the newest first (the one copy before the numbered ones of older versions), `  1  plan.autosave.dxf  12 KB  saved 2026-11-13
08:12`, and "Enter number of the backup file to open <none>:" opens the one chosen (a named drawing's copy by its file, and an untitled drawing's
copy as an untitled drawing so Save asks where to save and Recent Documents is not polluted); a number out of the list
says `Requires a number from 1 to 3.` and asks again. In the window it shows the Drawing Recovery Manager palette instead, showing ready folders right away without waiting on an offline share, adding slower folders in sorted order as they return (`DrawingRecoveryViewModel.IsScanning`), and reporting any folder that times out or fails to open in `Message` and `DrawingRecoveryViewModel.UnreadableFolders`. On the first start after the app ended without closing normally,
when a stale session marker left in the autosave folder names copies that still exist, the palette opens by itself with those copies
and removes the stale marker so later starts do not pop it again (copies held by another running instance and older backups with no stale
marker are not popped at start, though typing DRAWINGRECOVERY still lists all of them). The palette lists the
Backup Files, each with the drawing it is of, when it was saved and its size, Details of the one picked, and Open (or a
double-click) opening it while the palette stays; `No backup files were found beside the drawings listed.` where there are
none. Its thumbnails and AutoCAD's RECOVERALL, which also recovers the external references, are not built; RECOVER repairs a damaged file: a DXF as the DXF reader's repair makes it, a DWG as `DwgReader.Recover` of GeometryHelper reads it, walking over a lost header or object map, leaving out a broken object and making a lost table, space or layout anew; the report names what was left out, and a DWG of 20 lines whose object map is zeroed gives its 20 lines back. OPEN of a DWG that cannot be opened as it is asks `plan.dwg is damaged and cannot be opened as it is. Recover it?`; No leaves `Cannot open plan.dwg: ...`. Where no one is asked (a script or LISP with FILEDIA 0) it says `Drawing file is not valid.` and `Use RECOVER to open it.`. A DXF is recovered without a question. Esc stops a recovering as it stops an opening. The recovered drawing has no file, and the damaged one is never written over. Both DRAWINGRECOVERY and RECOVER work with no drawing open as well, typed on the command line, from Application menu › Drawing Utilities (where Recover and Open the Drawing Recovery Manager stay enabled while Drawing Properties, Units, Audit, Status and Purge stay greyed) and from Manage › Cleanup › Recover: with no drawing open, RECOVER opens Select File (`*.dwg;*.dxf`), repairs the chosen file and opens it as the first drawing. QVDRAWING (QVD) shows the Drawings list
and QVDRAWINGCLOSE (QVDC) hides it, QVLAYOUT (QVL) shows the Model and layout tabs at the foot of the window and QVLAYOUTCLOSE
(QVLC) hides them (as `LAYOUTTAB` `1` and `0` do, kept under `appearance` › `showLayoutTabs`, on by default; while hidden, right-clicking the status bar's `MODEL`/`PAPER` button offers **Display Layout and Model Tabs**): the presenter's own quick views, with no thumbnails of the drawings or the layouts, which AutoCAD draws.
FILETAB and FILETABCLOSE show and hide the [file tabs](#file-tabs), not the Drawings list.

### Dimensions with no picture

A dimension is shown by a block of its own (`*D7`) that holds its lines, arrowheads and words. A file written by another program may
leave it out. As AutoCAD 2021, the app draws it as the drawing opens, from the dimension's points and style, where the record
names no block or one that is not there (AutoCAD itself refuses such a DXF, and draws such a DWG), and in a DXF where the block is
empty and the record names no dimension style, or the dimension is a 3-point angular one. Any other empty block is the picture: the
dimension shows nothing, as in AutoCAD, until it is edited.

It is done in model space and in the layouts. A dimension inside a block definition or an external reference is left as it is, and
is drawn when EXPLODE puts it into a space. Opening does not mark the drawing changed and leaves nothing to undo; a save writes
the pictures. Annotative dimensions get a block each, past every number the drawing and their scale contexts name. A picture
that cannot be drawn is logged, and the drawing opens without it. A picture that came with the file, by which nothing but its
dimension is drawn (no other dimension or scale of one, no INSERT), and that lacks flag 32 of group 70 is given the flag, so
that MOVE takes it along as in AutoCAD; `entget` and a save then show the
flag, which AutoCAD leaves out. A drawing of 5 000 such linear dimensions opens in about 2.5 s on .NET Framework 4.8 and 1.2 s on .NET 10, against
0.45 s and 0.3 s with their pictures.

A network share that no longer answers is not waited for the 20 seconds or so Windows takes to give up. The server is
asked on a thread of its own: a menu or a dialog waits half a second for it, a command that reads a file 3 seconds, and
what lies on it then counts as absent, said as "The server \\\\plans\\drawings has not answered yet." This goes for QNEW's
and NEW's template, -LINETYPE Load, plot style tables, GETFILED's starting folder, files dropped on APPLOAD, external
references, sheet sets and their drawings, the list of a drawing's folder, typed SAVE, SAVEAS and QSAVE, opening a
drawing, a drawing dropped on the window and the folders of hatch patterns. It goes too for a font and a font folder
(a font not found while its server was silent is looked for again the next time), and for a file typed at -INSERT,
-IMAGE Attach, PDFIMPORT, RECOVER, PSETUPIN, LAYOUT Template, WMFIN, INSERTOBJ, -MLSTYLE Load and a startup LISP
file. While the server is silent no second question is sent, however many references lie on it: 50 are waited for once;
a server that answers, however late, is asked again after 10 seconds. AutoLISP is answered the same way: `findfile`,
`load`, `open` and the `vl-file-` functions give nil for what lies on a silent server, as for a file that is not there,
and the command line says why. So do the commands that take a file's name, DIMEX, DIMIM, WMFIN, SCRIPT, -WBLOCK and
Write Block, ATTEXT, OPENSHEETSET, data links, standards and layer states among them.

A program driving the app is told of it: the answer of a request during which a server was found silent has `warning`,
as `"The server \\\\plans\\drawings has not answered yet."`, which `CadApplication.LastWarning` and `app.last_warning`
of Python give, and a tool of the MCP server writes as `warning` of its answer.

A plot whose plot style table is not read for this says so and what it uses instead (another table of the name, the
built-in one, the one beside the drawing, or none): on the command line, in the Plot dialog, in PUBLISH's report and as
`warning` of each page a plot by Remote, MCP or Python answers. It says so too where the plot style folder has no table
of the name and the drawing's folder, where one may lie, has not answered.

## Drawings in use and read-only drawings

A drawing open in the app's window is held as AutoCAD 2021 holds one: others may read the file but not write it, and
beside `plan.dwg` lie `plan.dwl` (user, machine and time, a line each) and `plan.dwl2` (the same as XML), both hidden.
Closing the drawing removes them, and SAVEAS moves them to the new file. As in AutoCAD, a DXF that is only opened is
held without them and gets them at its first save. Where the folder cannot be written, or the file cannot be held, the
drawing opens all the same.

Opening a file that another holds (AutoCAD, another OpenCAD2D) or whose read-only attribute is set asks first:
"D:\plan.dwg is currently in use by an.tran, OTHER-PC." (or "D:\plan.dwg is currently in use or is read-only." where no
name is known), "Would you like to open the file read-only?". No opens nothing. A file that is held is asked about a
second time 100 ms later, so that a virus scanner or an indexer that had it for a moment does not make it "in use". A
drawing on a write-protected medium is in use or read-only too. The file is held before it is read, so that no other
program can take or write it while it is opened, and of two apps that open it at once one at most may write it. Select
File (Ctrl+O) also has **Open Read-Only** on the arrow of its Open button. AutoCAD finds a drawing in use by its file,
not by the notes, and so does the app: the `.dwl` an app that was killed left behind bars nobody, and is written over at
the next open.

A hold can be lost while the drawing is open: the machine sleeps, or a network share drops the connection, and another
program then opens the file and saves it. A save does not take that work away. Before it writes, the app asks for the
file's size, time and identity (the volume's number for the file, which a save that puts a new file in place changes).
Another size, or another time and identity, or, where the hold no longer answers, another time, means that another
program wrote the file: the command line says "D:\plan.dwg was changed by another program after the hold on it was
lost.", the drawing is read-only from then on, and Save As keeps your changes in another file. Reading the drawing again
from its file makes it writable. A file the app still holds is saved as ever, whatever its time says. On a volume that
gives no lasting identity (FAT, some network storage), a share that was cut can hide a change that leaves the size as it
was. A save keeps the file held while it writes the new one and lets it go only as that takes its place.

A drawing opened read-only has "- Read Only" after its name in the title bar and a lock on its row of the Drawings list.
It can be edited. QSAVE (and Ctrl+S) says `Drawing file is write protected.`, in a box as AutoCAD's that adds that Save
As keeps the changes; there is no Save As dialog. SAVEAS to another file saves it, and from then on it is a drawing like
any other. SAVE and SAVEAS over a file whose read-only attribute is set, or over the
read-only drawing's own file, are refused with the same sentence, and so is DXFOUT over that file. Closing a read-only drawing with changes asks as usual, and Save then says the
sentence and leaves the drawing open. Exit, Close All and SAVEALL save every drawing that can be saved first, and then
name those that could not ("Not saved: plan.dwg."). Cancel in the Save As that Exit or Close All asks for a drawing
with no file stops the closing there: no other drawing is saved or asked about. Its [autosave](#autosave) copy goes to the autosave folder, not beside the file.

The system variable `WRITESTAT` reads 0 for a drawing opened read-only and 1 otherwise, and so does ActiveX `ReadOnly`
in AutoLISP the other way round. A C# plugin opens one with `Documents.Open(path, readOnly: true)`; a plugin or a Remote
program that opens a file in use gets it read-only without a question, and the command line says so.

Only the app's window and the [MCP server](mcp.md#safety) hold drawings. The library's `CadDocument.Open`, the rendering
library, external references and the screenshot command write no `.dwl` files; all of them read a drawing that AutoCAD or
the app holds.

Where the app differs from AutoCAD: opening a drawing the same window has open already shows it, where AutoCAD offers a
second, read-only copy. The Sheet Set Manager's **Open Read-Only** opens a sheet's drawing read-only, and its Rename &
Renumber and Resave All Sheets refuse, before anything is written, a drawing that another program holds. A drawing you
opened read-only is opened read-only again after its sheet is renamed.

## The progress meter

The status bar has a progress meter, as AutoCAD's: left of the coordinates, what runs, a bar and the percent, and taking
no room while nothing runs. Opening a drawing in the background shows "Opening plan.dwg", the reading of the file and the
drawing of it from 0 to 100 %, with Stop; SAVE, SAVEAS and QSAVE show "Saving plan.dwg" while the DXF or DWG is written.
The window draws the status bar ten times a second at most while a save runs on its thread
(`MainViewModel.RepaintsProgress`, set by the window), the mouse and keys held back meanwhile.

A command, a plugin or the host starts a meter of its own for any long work, as AutoCAD's ProgressMeter: `Start(label)`,
then `SetLimit(n)` and `MeterProgress()` once a step, or `Report(share)` with a share of 0 to 1, and `Stop()` or a `using`
block, which stops it even where the work throws. A meter given neither is indeterminate and sweeps.

### Long work and Esc

A work that can be stopped and runs over a second is shown in a panel in the middle of the canvas, 12 pixels above its
lower edge, in the place of the status bar's meter: what runs, the percent, a bar, the count and "Press Esc to cancel".
Where the amount is not known the bar sweeps (it stands still where Windows has animations off). Esc writes "Cancelling…",
greys the bar, and the panel goes when the work has ended, after half a second at least.

| Work | Esc leaves |
|---|---|
| OVERKILL, PURGE, DATAEXTRACTION | the drawing as before; no edit |
| CHPROP, CHANGE, MATCHPROP and the other edits of a property of many objects, FIND's Find and Replace All | the drawing as before; no edit |
| COPYCLIP, CUTCLIP, COPYBASE | nothing put on the Clipboard, nothing cut; CUTCLIP stopped while it erases keeps the copy on the Clipboard and cuts nothing. The percent follows the copy of the objects, up to 70 |
| WBLOCK, -WBLOCK and EXPORT to a block | no file written, the drawing as before. The percent follows the copy of the objects, up to 50 |
| INSERT and -INSERT of a drawing file, as the block is defined | the drawing as before; no edit |
| -XREF Bind | nothing bound. The percent moves within the bind of each reference |
| REFEDIT of an external reference | nothing opened |
| EXPLODE, XPLODE, BURST, JOIN, JUSTIFYTEXT, PEDIT, TXT2MTXT | the drawing as before; no edit |
| HATCH, -HATCH, BOUNDARY and SUPERHATCH, while the boundary of a picked point is traced | nothing made |
| REGEN | the drawing drawn as before |
| AUDIT, RECOVER | the drawing, undo and redo as before; a stopped RECOVER opens nothing. Both show their percent; an AUDIT that has begun to fix is taken back once it has ended |
| PUBLISH on the window's thread | the files already written; the file being made, whose page stops part way, is not written |
| PLOT and -PLOT to a file, EXPORTPDF, EXPORT to a PDF, PNGOUT, JPGOUT, BMPOUT, SVGOUT, WMFOUT, PSOUT | nothing written: a file of the name stays as it was |
| opening a drawing | the drawing shown before |

SAVE cannot be stopped and shows no panel. STLOUT, -ETRANSMIT and PDFIMPORT show one while their work runs.

The copy of the objects that COPYCLIP, CUTCLIP, COPYBASE, WBLOCK, INSERT and REFEDIT make hears Esc while it checks
them, about the first 0.4 of it; what it writes after that runs to its end, its percent shown, and an Esc pressed
meanwhile is answered then: nothing reaches the Clipboard, the file or the drawing. So it is where an object copied is
under a 2D constraint.

A command whose long work Esc stops ends as cancelled, with one `*Cancel*`, and makes no undo step: the undo and the redo
are as they were before it. A routine of AutoLISP that called it gets `Function cancelled` there and goes no further, and a script ends at that
line (`RESUME` reads on).

While a work runs, the app takes no keys but Esc and no clicks, and the drawing is held as during SAVE: closing the window,
CLOSE and QUIT are not taken, a file dropped on the window is refused, and a request of another program (Remote, MCP) or a
drawing handed over by a second start waits for the work to end.

A plugin's work is shown the same way:

```csharp
using (CadProgressMeter meter = context.Progress.Start("Numbering", "objects", true))
{
    meter.SetLimit(things.Count);
    foreach (var thing in things) { meter.ThrowIfCancelled(); Number(thing); meter.MeterProgress(); }
}
```

```csharp
using (CadProgressMeter meter = context.Progress.Start("Checking blocks"))   // or model.Progress
{
    meter.SetLimit(blocks.Count);
    foreach (var block in blocks) { Check(block); meter.MeterProgress(); }
}
```

- The meter last started and not yet stopped is shown; one started inside another, as a plugin's during SAVE, takes its
  place, and the outer one comes back when it stops.
- Meters may be moved on any thread. They count in whole percent, and the status bar is told only when the percent
  shown changes: a meter moved 100 000 times tells it 100 times.
- `CadDocument.Open(path, progress)`, `CadDocument.SaveAs(path, progress)` and `CadDrawingFile.Open(path, progress)`
  take any `IProgress<double>`, a meter among them, and tell it a share from 0 to 1, in thousandths, never going back and
  ending at 1. A DWG of 100 000 lines tells it about a hundred times in whole percent as its objects are read or written;
  a DXF, read or written at once from its bytes, tells 0 and 1. Told or not, the files read and written are the same to
  the byte, and the times the same: that DWG saved in 0.67 s and opened in 0.6 s, before and after.

## Drawings of R12

A DXF of R12 is brought to AutoCAD 2018 as it is opened, as AutoCAD 2021 brings one: every entity keeps its handle,
layer, colour, linetype, extended data and place, a 2D polyline that is neither curve nor spline fitted becomes a
lightweight polyline, and the header values the file leaves out are AutoCAD's own (see
`DxfDatabase.ConvertR12` in the library's drawing guide). So PLINE, RECTANG, LEADER, TABLE and the other commands of
a later version work in it, and a dimension copies out of it. A file of 200 000 entities opens in about 1.5 s where it
took 0.9 s.

- The file is left as it is. The drawing is not marked changed and keeps its name.
- Save (Ctrl+S, QSAVE) asks for a name, offering the same one as a .dwg, as AutoCAD 2021 does for any DXF it opened.
  `CadDocument.Save()`, and Save from LISP or Remote, are refused: use SaveAs. Save As may name the R12 file itself,
  and then asks "Do you want to replace it?" first.
- INSERT, the Blocks palette, DesignCenter and references read an R12 file the same way.
- REFCLOSE Save keeps the draw order set while the reference was open, in a block and in an external reference, and in an
  R12 reference the layers of a polyline's vertices go with them where the polyline was reversed or edited.
- REFCLOSE Save writes into an R12 reference and leaves it of R12. An object the edit did not change stays as the file
  stores it; every change is written, a move of 0.4 in a reference scaled 1000 (0.0004 of its file) among them, and the
  text 10.0 typed over as 10.00. What is written holds what R12 holds, as SAVEAS to R12 writes it: a lineweight, a
  linetype scale, a visibility or a true colour of its own is left out, a lightweight polyline (in a new block too) is a
  POLYLINE with its bulges, widths, elevation and thickness, an MTEXT is TEXT, and a new name R12 does not hold takes the
  form it does (`New layer` is NEW_LAYER, the application `My App` is MY_APP). A linetype goes with the object or layer
  that has it, a complex one as its plain dashes. A vertex of a POLYLINE that was on another layer than the polyline
  stays on it and goes with its point where REVERSE or a vertex edit moves it in the order; a vertex moved keeps its
  layer while no vertex is added or taken out. A change of draw order is not saved, a drawing of R12 keeping none, and
  REFCLOSE says so. A file without a TABLES or BLOCKS section is given them when something is to be written.
- REFCLOSE Save is refused, the file left as it is and the edit open: for a kind R12 has not (SPLINE, ELLIPSE, HATCH,
  LEADER and the like), named; for a file whose objects cannot be matched to the drawing edited (one with objects in a
  `$MODEL_SPACE` block); for a new link from one object to another by its handle, in a file that keeps no handles; and
  for an edit of a saved drawing, taken up again after the file's content changed, where its objects can no longer be
  told by their handles. In that last case use REFCLOSE Discard and edit the reference again.
- A dimension of R12 whose picture block is its own takes the block with it when moved, turned or scaled.
- eTransmit keeps the copy of an R12 drawing of R12, its names as they are, unless a later transmittal version is set.
- A file that cannot be converted, such as an R12 one holding a LWPOLYLINE another program put there, opens of R12 as
  before, and the command line says why.
- An R12 drawing with a handle above FFFFFFFF00000000 leaves no room for the handles a later version needs, and is
  not opened; the message names the handle. RECOVER gives that object a new one and says so.

## A handle given twice

AutoCAD 2021 refuses a drawing of R13 or later that gives one handle to two objects. The presenter opens it, gives each
later object a handle of its own and says so on the command line with what it could not read.

## DWG files

The presenter opens a DWG of AutoCAD 2000 to 2018 as it opens a DXF, read by the library's own
[DWG reader](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/dwg.md), and saves one as a DWG of AutoCAD 2018, the version AutoCAD 2021 saves in.

- Ctrl+O shows Select File, its types Drawing (*.dwg) first, then DXF (*.dxf), as AutoCAD 2021's, with several files to choose (each opens as its own drawing, the last shown); several drawings dropped on the DRAWINGS list, or on the window with no drawing open, open the same way, as do several files on the command line; a DWG or DXF dropped on the DRAWINGS list opens (dropped on the drawing area it is inserted as a block, as AutoCAD 2021 inserts it: `-INSERT` of the file, then the insertion point; with no drawing open it opens);
  and other files go as on the window (a `.lsp`, `.fas` or `.vlx` loads as a typed `(LOAD "...")`, a `.scr` runs
  as SCRIPT, a `.arx`, `.dbx` or `.dvb` is refused, and any other file gets the Drag and Drop box, as
  [AutoLISP](lisp.md#dropping-a-file-on-the-window) says); the file list lists the DWG and DXF files of the folder. A file is read as a DWG where its first bytes
  say so ("AC1032" of AutoCAD 2018), whatever its name; a DWG of a version not read, R14 among them, is said on the command
  line, "Cannot open old.dwg: The DWG version AC1014 (R14) is not read yet; …", and not opened as a recovered DXF.
- Where a DWG opens with something left out (damaged objects, types that are not read yet, the data of its 3D solids), the
  command line says so after `Opened ...` (also after a reload and RECOVER), for example "2 objects of this drawing could
  not be read (damaged 2). Saving the drawing over the file loses them." Keep the file and use Save As to keep what it
  holds.
- Save As (Ctrl+Shift+S, SAVEAS) shows Save Drawing As with AutoCAD 2018 Drawing (*.dwg) first and a DXF of each version after it,
  the newest first, as AutoCAD 2021 names them: AutoCAD 2018 DXF, AutoCAD 2013/LT2013 DXF, 2010/LT2010, 2007/LT2007,
  2004/LT2004, 2000/LT2000 and R12/LT2 (*.dxf); the type of the drawing's file is chosen first, the DXF of the version it was last
  saved as or of its own version, and DWG for a drawing opened from a DWG and for a new one. A drawing opened from a DXF
  and not saved as a version since is offered the type of Options' Save as (File Save, "Save as"), a DWG or a DXF, as
  AutoCAD 2021 offers it. The type chosen is what is written:
  `CadDocument.SaveAs(path, version, progress)` turns the drawing into that version, as `DxfDatabase.Save(path, version)`
  does, and Save (Ctrl+S, QSAVE) writes it so again (`CadDocument.SaveVersion`), as AutoCAD's QSAVE keeps the format of the
  last Save As. An R12 DXF is what AutoCAD writes of the drawing as R12 (see the drawing guide): the hatches, multileaders, texts of
  several lines and the rest R12 lacks are the lines, texts and polylines they break into, and said after the save. A name ending in .dwg is written as a DWG, of AutoCAD 2018 or, where the type of 2013, 2010, 2007, 2004 or 2000 was chosen (the list holds
  a DWG type for each of those six, then the DXF types), of that version, any other name as a DXF; a DXF type chosen for a
  name ending in .dwg is refused, "Cannot save a.dwg: A DWG is written as AutoCAD 2018 (AC1032), 2013 (AC1027), 2010 (AC1024),
  2007 (AC1021), 2004 (AC1018) or 2000 (AC1015) only, not as a DXF of AC1024." (the DXF of 2018 is the DWG of 2018) QSAVE writes the DWG of the version last chosen again. Save of a
  drawing opened from a DWG writes it back as a DWG, of the DWG type of Options' Save as (File Save, "Save as") where the drawing
  was not saved as another version in this session, as AutoCAD 2021 does (measured in accoreconsole: with Save as at AutoCAD 2010,
  QSAVE of a drawing of 2018 writes AC1024, and SAVEAS offers 2010); the version a SAVEAS chose is kept over it (SAVEAS 2000 and
  QSAVE write AC1015), Options' own version is not kept as the one the drawing was saved as (QSAVE at 2010, then Save as 2018 and QSAVE, writes AC1032).
  Where the drawing's file is of the other kind than Save as (a DXF under a DWG type, a DWG under a DXF type) and no type was
  chosen for a save in this session: SAVEAS and Save Drawing As offer the type of Save as (`plan.dxf` for `plan.dwg` under
  AutoCAD 2004 DXF); a typed SAVE offers the name with that extension and gives it to a name typed with none, the DXF of the
  version Save as holds; and QSAVE with FILEDIA 0, or from a script or a routine, asks the format as SAVEAS does, `Current file format: AutoCAD 2010(LT2010) Drawing`, then
  `Enter file format [...] <R2010>:` (measured in accoreconsole). Once a type is chosen, QSAVE writes it without asking. With
  FILEDIA 1, Ctrl+S and the Save button write the drawing's own file as before. A drawing of R14, which the list has no type for, is offered "DXF (*.dxf)"
  as well, its own. With FILEDIA 0 SAVEAS asks on the command line what the dialog would, in AutoCAD 2021's words:
  "Current file format: AutoCAD 2018 Drawing" (or "AutoCAD Drawing Template (*.dwt)" for a `.dwt`, "AutoCAD Drawing
  Standards (*.dws)" for a `.dws`, or "AutoCAD 2018 DXF Format" for a DXF) and "Enter file format
  [R14(LT98&LT97)/2000(LT2000)/2004(LT2004)/2007(LT2007)/2010(LT2010)/2013(LT2013)/2018(LT2018)/Standards/DXF/Template]
  &lt;2018&gt;:" (defaulting to `<Template>`, `<Standards>` or `<2013 DXF>` for those formats). 2018, 2013, 2010,
  2007, 2004 and 2000 (or their LT names, or the listed form) are the DWG of that version; R14 is refused with a line
  ("AutoCAD R14(LT98/LT97) Drawing (*.dwg) is not written: a DWG is saved as AutoCAD 2018, 2013, 2010, 2007, 2004 or
  2000 (2018, 2013, 2010, 2007, 2004, 2000).") and the command ends; Standards writes an AutoCAD 2018 DWG standards
  file (`.dws`); Template saves a drawing template (see [Drawing templates](#drawing-templates)). DXF asks its
  settings, "Current DXF settings: Precision= 16 Format= ASCII Preview= No Version= 2018" and "Enter decimal places of
  accuracy (0 to 16) or [Binary/select Objects/Preview/Version] &lt;16&gt;:", where Version asks "Enter version
  [R12(LT2)/2000(LT2000)/2004(LT2004)/2007(LT2007)/2010(LT2010)/2013(LT2013)/2018(LT2018)] &lt;2018&gt;:" (R14
  refused, "R14 is not written: a DXF is saved as R12 or R2000 and later."), Binary writes an AutoCAD Binary DXF
  (readable by AutoCAD; OpenCAD2D's DXF reader cannot open binary DXF files yet), select Objects limits the ENTITIES
  section to the selected objects, Preview toggles thumbnail retention (`Save thumbnail preview image? [Yes/No]
  <Yes>:`), and a decimal precision under 16 rounds floating-point values (leaving only extrusion normals, CIRCLE/ARC
  radii, ELLIPSE major axis/ratio/parameters, RAY/XLINE directions, IMAGE/WIPEOUT U/V vectors, VIEWPORT UCS and
  elevation, and SPLINE, HATCH and MLINE doubles below group 1000 except thickness, linetype scale and MLINE scale 40
  unrounded, including the HATCH elevation point 10/20/30 which AutoCAD 2021 formats as rounded; MULTILEADER is
  rounded as AutoCAD 2021 rounds it, and kinds not measured in AutoCAD 2021, such as MPOLYGON, use OpenCAD2D's
  default rounding, while `$DWGCODEPAGE` bytes are preserved on R12/2000/2004), remembers the
  setting, and writes `Warning:  You have specified a lower precision for the DXF file, which may result in loss of
  drawing accuracy.`. A typed SAVE of a DXF asks the same settings, after the file and before it asks to replace one that
  is there, as AutoCAD 2021's: with 3 decimal places a line to x = 10.123456 is written as 10.123. A SAVE to a DWG asks
  nothing. Then "Save
  drawing as &lt;Drawing1.dwg&gt;:" for the file, appending the chosen format's extension whenever the typed name does
  not already end in it (for example `test.dwg` under DXF becomes `test.dwg.dxf`). QSAVE of a drawing with no file
  asks the same.
- DXFOUT writes a DXF copy of the drawing and leaves the drawing as it was (its file, its version, whether it has
  changes not saved): the window's Create DXF File dialog listing the DXF types (`CadDocument.SaveCopy(path,
  version)`), or with FILEDIA 0 "Save drawing as &lt;Drawing1.dxf&gt;:" then the settings as above, Enter taking the
  version a SAVEAS chose, else that of Options' Save as, a DWG type's or a DXF type's, as AutoCAD 2021 does (with
  "AutoCAD 2004 DXF" there, DXFOUT and WBLOCK write AC1018). WBLOCK to a `.dxf` name differs from DXFOUT under a DWG type:
  it writes a DXF of 2018 (AC1032), whatever that type, as AutoCAD does. With no window there is no such option, and the drawing's own
  version is taken (2018 for a drawing that is a DWG, template or standards file).
- A save writes the file to a temporary file beside it (`plan.dxf.<guid>.tmp`) first and puts it in the place of the old one only
  when it is whole, so that a save that fails part way (a disk that fills, a share that drops) leaves the old file as it was; every save
  of a drawing does, DXFOUT and the autosave copy too. Where the replace is refused (a file another program holds) the finished file is
  copied over it, and a drawing that is a symbolic link is written where it leads. QSAVE, SAVEAS and SAVE keep the file they replace as
  `plan.bak` beside it (for `plan.dxf` and for `plan.dwg`), as AutoCAD does with ISAVEBAK 1, its start; ISAVEBAK 0 keeps none. ISAVEBAK
  is kept in Global settings (`saveBackup` in the settings file; the dialog has no box for it yet), so every drawing and session
  follows it. A `.bak` that is read-only is cleared and replaced; one another program holds is left, and the save is made without a
  backup. A file another program holds open with delete sharing is replaced as usual, and one held open with write sharing is written by copying the finished file over it, the old one moved to `plan.bak` once the write succeeds. A read-only file is refused before writing a temporary file or touching `plan.bak`, and any other failed save puts the older `plan.bak` back unchanged (if a copy-over fails part way after changing the file, the staged copy of the previous file is kept beside it and named in the error).
  The files other commands write over what the user has made are written the same way, in one piece beside the file: a workbook
  or a CSV of a data link or a data extraction (.xlsx, .csv, .txt), a data extraction settings file (.dxe), the list of named
  selection filters (filter.nfl), the custom spelling dictionary after a word is deleted, a plot style table (.ctb, .stb), a plot
  stamp parameter file (.pss), a publish list (.dsd), a layer state export (.las), a layout template (-LAYOUT Save as), a PDF (PLOT, EXPORTPDF and PUBLISH) and the registry
  file of `vl-registry-write` (where the folder lets the file be changed but no file be made in it, the file is written over);
  a text a workbook cannot hold (a control character) fails the write and leaves the old file. The settings, the startup list of
  plugins and the tool palettes are written so too, and a file of them that does not read is copied aside as `.bad` first (`.bad2` to `.bad9`
  for other contents, the oldest written over once all nine are taken); a key of the settings that a newer version wrote stays when
  this one saves, and a trusted folder written as one `%NAME%` that holds several folders stays written so; one that could not
  even be opened at start is not written over at all while it is there.
  Remote and the MCP attached to the app save through the window's Save As and follow ISAVEBAK; `save` of the MCP's local
  backend keeps the `.bak`; only plugin code calling the public `CadDocument.SaveAs` and `Save` keeps none. A Save As sets `DxfDatabase.Filename` to the new path (a
  DXF is written through a stream, which leaves it), and it stays through U, REDO and a command cancelled, so a plugin reading `DxfBlock.XrefStatus` checks relative external references
  against the folder saved to; DXFOUT and the other copies leave it. A typed SAVEAS and QSAVE of a drawing with no
  file ask, FILEDIA 0 or no window, "A drawing with this name already exists." and "Do you want to replace it?
  &lt;N&gt;" (without a trailing colon, repeating with "Yes or No, please." on invalid input) where the file is there,
  and DXFOUT asks it after its settings; only Y writes (the dialogs ask it themselves). A SAVEAS to the drawing's own
  file does not ask, as AutoCAD 2021's does not. A save also writes the editing time and the user's timer into the
  file, which TIME then counts on from.
- What the version could not hold is said after "Saved plan.dxf.", a sentence each (`CadDocument.LeftOutOfDxf`): "Left out of
  the drawing, which AC1015 cannot hold as it is: 3DSOLID 2, VISUALSTYLE 24." or "Replaced by the block each is drawn with,
  written as AC1015 cannot write it: ACAD_TABLE 2.".
- What a DWG leaves out, because its version cannot hold it or the writer does not write it yet, is said after "Saved
  plan.dwg.": "Left out of the DWG: RASTERVARIABLES 1." (`CadDocument.LeftOutOfDwg` holds it). Saved as a DXF of the drawing's own version,
  nothing is left out.
- A DWG is attached by XATTACH, -XREF and the External References palette, and inserted by INSERT, -INSERT and the Blocks
  palette's Other drawing, as a DXF is; WBLOCK defaults to DWG (or writes a DXF where the file named ends in .dxf).
- Autosave keeps its one copy of a DWG as a DXF file beside it (or a DWG, with Autosave format DWG), the DWG's extension kept
  in its name: `plan.dwg.autosave.dxf` for `plan.dwg`, where `plan.dxf` beside it has `plan.autosave.dxf`.
- A new drawing (NEW, QNEW, Ctrl+N) is named Drawing1.dwg, then Drawing2.dwg, as AutoCAD names its own, so that Save As and
  QSAVE offer it as a DWG first. Of the presenter's own template (Open with no Template - Metric, what QNEW starts where no
  default template is set) it has the layer 0 and no other, as AutoCAD's Open with no Template - Metric has; a drawing's
  layers come from its template, not from a list in Global settings (there is none), so put the layers you want in a `.dwt`
  in the `DrawingTemplates` folder. Its Layout1 is a sheet of ISO A3 on its side, 420 by 297 mm, with the paper in
  millimetres, and its Model plots what the view shows fitted to that sheet, with lineweights and plot styles, as the Model of AutoCAD's acadiso.dwt does (the library's own new drawing
  has the paper in inches and no sheet, which reads as 25.4 millimetres to the unit: a room 4000 by 3000 plotted at 16 by 11 units
  across); the imperial template's Layout1 has no sheet yet, as that of AutoCAD's acad.dwt, and reads and opens as a
  Letter sheet on its side in inches. Python's `new_file()` makes its
  layout the same way. The current layer is 0, and a drawing opened from a file is left as it is. A new drawing has the
  styles of AutoCAD's acadiso.dwt (metric) or acad.dwt (imperial): the text styles Standard and Annotative (Arial); the
  dimension styles Standard, ISO-25 (current) and Annotative in millimetres, Standard (current) and Annotative in inches, where
  Annotative is the current style with DIMSCALE 0, made annotative; the multileader styles Standard (current) and Annotative;
  and the table style Standard. PURGE on a new drawing deletes what AutoCAD 2021 deletes: the three Annotative styles and, in
  millimetres, the dimension style Standard. So `CMLEADERSTYLE Standard` and `CTABLESTYLE Standard` in a script find them; set in a drawing that has none (one read from
  a file without them; AutoCAD gives it Standard on opening) they make the style first, in the same undo step. A new
  drawing of a template file has what the template has instead (see [Drawing templates](#drawing-templates)).

### Drawing templates

A template is a drawing whose layers, styles, blocks, layouts with their page setups and variables every new drawing takes.
AutoCAD's `.dwt` is a DWG with that extension; a `.dwg` or a `.dxf` is as good a template.

- **NEW** shows Select Template (FILEDIA 1): the templates of the template folder listed, each a `.dwt`, `.dwg` or `.dxf` by
  name with what it is, the first selected and its description (the text its Template Options kept) under the list, Open to
  start from the one selected (a double click too), Browse… for a file in another folder (Drawing Template, Drawing and DXF
  types), and Open with no Template - Metric or Imperial. The new drawing is untitled, Drawing1.dwg and on, takes the
  template as it is and is listed under Open drawings until it is
  saved. The metric one has millimetres, ISO-25 and limits of 420 by 297; the imperial one inches, the dimension style
  Standard (arrowheads and text 0.18, four places) and limits of 12 by 9. A template that cannot be read is said on the
  command line and starts nothing; Cancel starts nothing. The application menu's New › Drawing shows the same dialog; with
  no drawing open NEW needs none. With no dialog to show, NEW starts the drawing QNEW does.
- With FILEDIA 0 NEW asks "Enter template file name or [. (for none)] <acadiso.dwt>:" (the default template of Options
  where one is set): a bare name is looked for in the template folder and its subfolders first, then as typed (a
  name with a folder is looked for as typed first), with `.dwt` appended where the name does not end in `.dwt`, `.dwg` or
  `.dxf` (so dotted names such as `v1.2` find `v1.2.dwt`),
  Enter taking the default, `acadiso` and `acad` standing for the built-in metric and imperial templates where no file of
  the name is found, and a period asking "Enter measurement [English/Metric] <Metric>:" for a drawing of no template. A file
  not found is said, `"office.dwt": Can't find file.`
- **New from template** (the start screen's ▾ › Browse templates…, and Ctrl+Shift+N, with no drawing open or with one) runs NEW
  with Select Template opened in the template folder, `DrawingTemplates` where none is named. The dialog is shown with one
  template there as with many, and with none it lists nothing and says how to make one (save a drawing as `.dwt` and put it
  there). The new drawing is Drawing1.dwg, untitled, with the template's layers, styles, blocks, layouts and units.
- **QNEW** (and the New button of the quick access bar, Ctrl+N and the start screen's Blank drawing) starts the drawing
  from the default template of Options (Files › Template Settings › Default Template File Name for QNEW) without
  asking, the built-in metric template where none is set; one set but not found is said, "The default template office.dwt
  for QNEW is not found; the built-in template is used.", and the built-in one used.
- **SAVEAS to a template**: Save Drawing As lists AutoCAD Drawing Template (*.dwt) after the DWG types, and the
  application menu's Save As › Drawing Template opens it with that type chosen, in the template folder (made where it is
  missing) and the drawing's name given `.dwt`. A name ending in `.dwt` saved with the DWG type is a template too. Template
  Options asks the description and the measurement (English or Metric, the drawing's own offered; New Layer Notification
  is shown greyed, the presenter keeps no reconciled layers); OK writes a DWG of AutoCAD 2018 with the description in its
  template section and MEASUREMENT as chosen, and the drawing is then known by that file, as AutoCAD's is (Save writes it
  again, the description kept, also for a template opened with Open and saved with QSAVE, which Save As shows; `CadDocument.SaveAsTemplate`, `CadDocument.TemplateDescription`, `CadTemplate.DescriptionOf`).
  With FILEDIA 0, SAVEAS Template asks "Save drawing as <Drawing1.dwt>:" and appends `.dwt` to any name not already
  ending in `.dwt`, as AutoCAD does (`"other.dwg"` becomes `"other.dwg.dwt"`, `"tpl.v2"` becomes `"tpl.v2.dwt"`),
  then saves immediately keeping the drawing's current measurement and template description.
- The template folder is the one of Options (Files › Template Settings › Drawing Template File Location, TEMPLATEPATH).
  Where it is empty it is the `DrawingTemplates` folder beside the dll, whose subfolders are listed too (by the walk above, a template of the same file name below the top is not listed twice), which the build copies with a `README.txt` and the
  sample template `OpenCAD2D-mm.dwt` (below), and which Options › Files lists under Working Support File Search Path (Browse… opens it): the folder Select Template starts
  in, where Save As › Drawing Template saves, and where a template named with no folder (typed at NEW with FILEDIA 0, or
  the default template for QNEW) is looked for. To make a template, save a drawing as `.dwt` (SAVEAS, Files of type:
  Drawing Template, or the application menu's Save As › Drawing Template) and it is there to use. The folder
  `%AppData%\OpenCAD2D\Template`, where templates were kept before, is taken in its place only while it holds a
  template and `DrawingTemplates` holds none; the first template saved into `DrawingTemplates` ends that. A program folder
  you cannot write to (Program Files) cannot be saved into: name a folder of your own in Options › Files › Template Settings › Drawing Template File Location. The built-in
  templates need no folder.
- **The sample template**, `OpenCAD2D-mm.dwt` in `DrawingTemplates`, is listed by Select Template with its description
  ("OpenCAD2D metric sample: millimetres, layers for a Tekla Structures detail ...") and starts an untitled drawing for a
  detail drawn at 1:1 in millimetres and printed on A3: MEASUREMENT 1, INSUNITS 4, distances to two decimal places, limits of
  42 000 by 29 700 (an A3 sheet at 1:100), LTSCALE and PSLTSCALE 1, nothing drawn, the current layer 0. Its layers (AutoCAD
  colour index, lineweight in millimetres): 0; Axis 1, CENTER, 0.18; Outline 7, 0.50; Thin 8, 0.18; Hidden 6, HIDDEN, 0.25;
  Dimension 3, 0.18; Text 2, 0.25; Hatch 9, 0.13; Rebar 4, 0.35; Title block 7, 0.35; Viewport 8, not plotted; Defpoints 7,
  not plotted; the linetypes are those of `OpenCAD2D.lin`, so CENTER is `31.75, -6.35, 6.35, -6.35` and HIDDEN `6.35, -3.175`. Its text styles are Standard, Notes and Titles in `opencad2d.shx`
  (height 0, width factor 0.8) and Arial in `arial.ttf`; no font of Autodesk is named. Its dimension styles are OpenCAD2D, the
  current one (arrowheads closed and filled 2.5, text 2.5 in Standard above the line, extension lines offset 1.5 and
  extended 1.5, no decimals, DIMLUNIT 2, every colour and lineweight by layer), OpenCAD2D-Annotative (OpenCAD2D made annotative) and
  Standard, given the look of OpenCAD2D so that none is in inches. Its multileader style OpenCAD2D (text and arrowheads 2.5) is current, with the multileader and table styles Standard beside it (as every new drawing has them),
  and its layouts are Model and A3, a sheet of 420 by 297 millimetres on its side. The file is written by the library, not by
  hand: `CadTemplate.CreateSample()` makes the drawing and `SaveAsTemplate` writes it, and a test keeps the shipped file equal
  to it in every layer, style, layout and variable (handles and times are not compared). To write it again, set the
  environment variable `OPENCAD2D_WRITE_SAMPLE_TEMPLATE` to the full path of the file and run the test
  `TheSampleTemplateIsWrittenWhereTheVariableSays` of `SampleTemplateTests`. AutoCAD 2021 opens it with AUDIT finding no
  errors; where it has no `opencad2d.shx` on its path it says `Substituting [simplex.shx] for [opencad2d.shx].` and goes
  on, and with the font beside the drawing it says nothing.

A command that a routine of AutoLISP (`command`, `command-s`, `vl-cmdf`), a script, a program (Remote, a Python tool, MCP) or a file dropped on the window runs asks on the command line as FILEDIA 0 does, whatever FILEDIA is, as AutoCAD 2021 does: `(command "_.SAVEAS" "2018" "D:/out.dwg")` saves the file and opens no Save As dialog, and the strings after the command's name are its answers, not lines of the command prompt. `(getvar "FILEDIA")` still gives the value that was set, and a command typed at the prompt opens its dialog with FILEDIA 1 as before. `(initdia)` before the command is the way back to its file dialog for one command of a routine, as in AutoCAD (see [Layouts, dialogs and other programs](lisp.md#layouts-dialogs-and-other-programs)); AutoCAD's `~` at a file prompt (to show the dialog anyway) is not taken yet.

With FILEDIA 0 a command asks on the command line for the file it would show a file dialog for, as AutoCAD 2021 asks:

| Command | Asks | Then |
|---|---|---|
| QSAVE of a drawing with no file, SAVEAS | Enter file format [.../Standards/DXF/Template] &lt;2018&gt;:, for DXF its settings, then Save drawing as &lt;Drawing1.dwg&gt;: | saves there, appending the chosen format's extension (`.dwg`, `.dxf`, `.dwt` or `.dws`) where the name does not already end in it |
| NEW | Enter template file name or [. (for none)] &lt;acadiso.dwt&gt;: | starts the drawing from that template, or of none (a period) |
| DXFOUT | Save drawing as &lt;Drawing1.dxf&gt;:, then the DXF settings | writes the copy, the drawing keeps its file |
| RECOVER | Enter name of drawing to open &lt;file&gt;: (with FILEDIA 1, shows Select File dialog first) | appends `.dwg` for bare names, re-prompts after `Cannot find the specified drawing file.`, and prints OpenCAD2D's audit summary (`Auditing Header` through `Total errors found` and `Erased`; AutoCAD's console prints only `Regenerating model.`) |
| XATTACH, -XREF Attach and Overlay | Enter name of file to attach: | the Attach External Reference dialog shown with the file (XATTACH); a name typed with no extension is the `.dwg` of that name, as AutoCAD 2021 takes it (`Attach Xref "grid": grid.dwg`); a file not found said, no dialog |
| IMAGEATTACH | Enter image file name to attach: | the Attach Image dialog shown with the picture |
| INSERT, the Blocks palette's Browse… | Enter name of drawing file: | the palette shown again on Other drawing with that drawing's blocks |
| WBLOCK, the Write Block dialog's Browse… | Enter name of output file: | the dialog shown again with that file |

## A command and the other drawings

Each drawing keeps its own command, as in AutoCAD 2021. A command under way, or a routine of AutoLISP waiting for a point,
stays as it is while another drawing is shown, and goes on when its drawing is shown again: `LINE` begun in `a.dxf` and left
after its first point asks for the next point again when `a.dxf` comes back, and one `U` takes the whole line out. An object
snap typed for that point (`END`) is still on when it comes back. The other drawing is worked in meanwhile. Closing a drawing
ends its command, shown or not. `SAVEALL` ends none, as AutoCAD 2021's: what a waiting command has drawn so far is saved, as one
undo step of its own, and the command goes on; a drawing whose routine of AutoLISP waits inside an edit of its own is
said not saved.

A variable that a drawing keeps (`ORTHOMODE`, `SNAPMODE`, `GRIDMODE`, `SNAPUNIT`, `GRIDUNIT`, `GRIDDISPLAY`, `SNAPBASE`,
`SNAPANG`, `GRIDMAJOR`, `SNAPSTYL`, `SNAPISOPAIR`, `LWDISPLAY`) got or set through [Remote](remote.md) or MCP on a drawing
that is not shown is that drawing's: the drawing shown, its status bar and its canvas stay as they are.

A script goes on in the drawing its own line shows, as AutoCAD 2021's SCRIPT does: after `OPEN b.dxf`, `NEW`, `QNEW` or
`CLOSE` the lines that follow are read in the drawing then shown, so `OPEN b.dxf LINE 0,0 10,0 ` draws the line in `b.dxf`.
The script waits for the drawing it opens. Where `CLOSE` or `CLOSEALL` leaves no drawing open, the script ends there.

## Closing a drawing

A drawing is closed by CLOSE on the command line or the x on its row in the file list. A command cannot close its own
document while it runs, so CLOSE raises `CloseRequested` and the window closes the document once the command has ended.

- With changes not saved the window asks "Save changes to plan.dxf?", and Save saves it (asking where, for a drawing with no
  file), Don't save closes it, and Cancel keeps it open. A save that fails keeps it open too.
- A command running or waiting in the drawing is ended once the answer is not Cancel, as Esc would end it. Cancel, of one
  drawing or of Close All, leaves every command as it was. A save ends the command of the drawing it writes: a drawing that
  cannot be written at all (read-only) keeps its command, and one whose Save As is cancelled, or whose file the disk refuses,
  has lost it, as after Ctrl+S. Close All that stops at such a save leaves the commands of the drawings not saved yet.
- The command line of the drawing lets its plugins go, and the extensions are told it is closed.
- The file stays in the file list where it is on disk; the next drawing open is shown, or the start screen where none is left.
- Closing the window asks once, for all the drawings not saved. Where it goes on, each drawing is let go as CLOSE lets it go:
  the routines' `vlr-beginClose` reactors are raised, the files a routine left open are closed, the extensions are told the
  drawing is closed, and the drawing's autosave copy is removed. The window does not close while a drawing is being saved; QUIT,
  CLOSE and a drawing handed over by a second start wait for the save to end. While a sheet set publish to PDF runs, its progress
  window is modal over the main window (so the main window's x, file tabs, command line and ribbon are inactive, and Remote and MCP
  already wait for it); if Windows ends the session (logoff, shutdown or restart) meanwhile, OpenCAD2D asks whether to wait for the
  publish to finish, cancel it, or keep open.

CLOSEALL closes every drawing the window has open, as Close All Drawings of the file list does:
where drawings have changes not saved the window asks once for all of them (one asked alone gets its own question). Save
saves each in turn, Don't save closes them as they are, and Cancel, or a save that fails, closes none. SAVEALL saves every open
drawing that has changes, each to its file in the order of the files (a drawing with no file asks its Save As), leaves the drawing that
was shown shown, and says `Saved 3 drawings.` or `No drawing has changes to save.`; it asks nothing else. Both do their work once the
command has ended, as CLOSE does, and both are the window's own commands, so a session with no window does not know them.

## The window

The window is laid out as AutoCAD's own: a ribbon of tabs and panels with the layer box and a properties box, Properties on the
right, the command line and the status bar at the bottom, and the Model and layout tabs at the bottom left of the canvas.
A colour row of Properties and Quick Properties (Color, a dimension's Dim line color, Ext line color, Text color and Fill color, a tolerance's Dim line color and Text color, and a hatch's Background color) draws a 12 px swatch with a thin dark outline before its value, as AutoCAD 2021:
the layer's colour for ByLayer, white for ByBlock, White (7) split black and white, its own colour for an index or a true
colour such as 255,128,0, and none for *VARIES*, None or Background; the list draws one before each colour and a colour wheel before Select Color.... Dimension linetype rows (Dim line linetype, Ext line 1 linetype, Ext line 2 linetype) and lineweight rows (Dim line lineweight, Ext line lineweight) offer the drawing's linetypes and AutoCAD's lineweights in their drop-downs as well.
A tab clicked, LAYOUT Set, TILEMODE and CTAB are one undo step each, named as AutoCAD 2021's U says it (LAYOUT for a tab and LAYOUT Set, TILEMODE, CTAB): U goes back to the space shown before and REDO forward,
with the view each space had kept and no copy of the drawing (see [Editing](editing.md#model-space-through-a-viewport)). The Undo and Redo
buttons, the canvas menu and Ctrl+Z take a wheel turn made less than 80 milliseconds before as a step first.
The [Drawings list](#the-drawings-list) at the left, when shown, lists the drawing files, and has no layouts or layers. The ribbon has, among its tabs, Insert, Annotate and View, a Plugins
tab that shows only while a plugin has added a panel to it (see [Command plugins](plugins.md)), a Settings tab, and the tabs a host adds.

### The Drawings list

The **DRAWINGS** panel is closed until asked for: the [file tabs](#file-tabs) already show what is open, and the canvas
starts at the window's left edge. View › Interface › Drawings, QVDRAWING and QVDRAWINGCLOSE, and the key a user gives
`DRAWINGS` show and hide it, and the × in its title closes it, as Properties' does. It opens as it was left
(`window.drawingsPanel` in `settings.json`; after the update to this version every profile starts with it closed once), and a
workspace keeps whether it is shown, those saved before included. Closed, nothing is read for it: no folder is listed, and
`MainViewModel.FileRows` is empty; shown, the folders are listed and the rows made at once. Ctrl+Tab, View › Interface ›
Switch Windows, the Recent Documents and dropping a file on the window or the title bar work with it closed, and the folders
not listed yet are still searched by DRAWINGRECOVERY. A host that wants it shown sets `MainViewModel.IsFileListShown`.

### File tabs

A strip 28 pixels high stands over the canvas (right of the [Drawings list](#the-drawings-list) where that is shown), as AutoCAD 2021's file tabs: **Start**, then a
tab for each open drawing in the order opened, with `*` after the name while it has changes not saved and a padlock where it
is read-only. A click shows the drawing with its command, its cross or the middle button closes it (asking about changes not
saved), **+** makes a new drawing (QNEW), and a right-click gives the menu of a row of the Drawings list; on **Start**, **+**
and the empty part it gives New, Open, Save All and Close All. A tab dragged more than 4 pixels moves among the drawings,
never before Start; Esc puts it back. Tabs never shrink: those that do not fit leave whole, the one shown always stays, and
**»** at the right lists every open drawing with it ticked. Ctrl+Tab, Ctrl+Shift+Tab and Ctrl+F6 go to the next or previous
drawing in tab order, Start passed over, with the strip hidden too.

Resting on a tab for 0.4 s shows the path of the drawing and a picture of Model and of each layout, 134 by 86 pixels; a click
shows the drawing on that space. The pictures are made off the window's thread and kept until the drawing changes, and
hovering never shows the drawing on the canvas, so `FILETABTHUMBHOVER` reads 0. `FILETABPREVIEW` 0 lists the names alone.

While **Start** is shown the window is as with no drawing open: commands that need one say so, and the drawings stay open
behind it. `STARTMODE` 0 leaves the Start tab out. FILETAB and FILETABCLOSE show and hide the strip (also View › Interface ›
**File Tabs** and Options › Display › **Display File Tabs**), and the read-only variable FILETABSTATE reads 1 or 0. Hidden,
the canvas takes the 28 pixels and the start screen shows only with no drawing open. The choice is kept in the settings.

### Transparency on screen

`TRANSPARENCYDISPLAY` 1, the default, draws the transparency of objects, layers, block references and viewports on the canvas:
a line of transparency 50 % is drawn half through. 0 draws everything opaque. It is also **TPY** on the status bar (tick
**Transparency** in its ≡ menu) and a box of Options › Display. It is kept in the settings, not in the drawing; plots have
their own setting.

### The keys and the mouse

| Key | Does |
|---|---|
| Esc | closes the AutoComplete list; then cancels the command; then clears the selection |
| Space, Enter | runs the row chosen of the AutoComplete list; else ends a command or a prompt (the Space key types a space only at prompts that take spaces — `TEXT`, `-TEXT`, `-MTEXT`, descriptions, attribute values, free-text system variables and `(getstring T)` — while submitting or pasting a whole line follows AutoCAD 2021's typed-line rule shared with Remote and MCP: String prompts for text or names the block-name prompts of `-INSERT`, `-BLOCK`, `-BEDIT`, `MINSERT` and `LEADER` (`Block`) and the name prompts of `-LAYER State`, LAYDEL and LAYMRG (`Name`) and `-VIEW` keep the rest of the line whole — including one-line `TEXT 0,0 2.5 0 Room 101` and `-INSERT My Block` — while `(getstring)` without `T` splits at spaces, and double-quoted tokens such as `"My Layer"`, `"My Block"` or `"ab cd"` keep their spaces with surrounding quotes stripped); Enter alone runs the last command again; clicking any bracketed option keyword on the live prompt answers it directly (clearing any half-typed command text first; long prompts wrap up to three lines, shrinking the history box by the extra lines so the bar height stays unchanged, while history remains plain text). A click on a button of the window (quick access bar, Drawings list, Properties, layout tabs) leaves the keyboard where it was, so that Space or Enter after it repeats the last command and does not press the button again; a value being typed in Properties and a layout tab being renamed are set as the button is pressed |
| Up, Down | move the row chosen of the AutoComplete list; with the list closed, recall what was typed before (the last 500 lines; an older one is let go, so a long session of Remote or script lines does not grow the list without end); pressed with the drawing holding the keyboard, they recall the same lines into the command line, which then takes the keys |
| Ctrl+O | opens a DWG or DXF (see [DWG files](#dwg-files)) |
| Ctrl+W | switches selection cycling on and off, as AutoCAD 2021 |
| Ctrl+S, Ctrl+Shift+S | saves, saves as (on an untitled drawing, Ctrl+S ends any command running before opening Save Drawing As, as Ctrl+Shift+S does; both are refused in the Block Editor) |
| Ctrl+N | runs the new document an extension offers (`MainViewModel.NewDocumentOffer`); where none does, as in OpenCAD2D, makes a new drawing as QNEW does, from the default template Options names for QNEW (Files › Template Settings; AutoCAD's own Ctrl+N is NEW with Select Template, which is Ctrl+Shift+N here) |
| Ctrl+Shift+N | starts a new drawing from a template: Select Template opened in the `DrawingTemplates` folder (see [Drawing templates](#drawing-templates)), with or without a drawing open |
| Ctrl+Z, Ctrl+Y | undo, redo; Redo with no step to redo leaves a command running alone (a LINE that has drawn a segment since an undo has made a step that forgets the steps undone, so Redo is grey then too); on the quick access bar, the Undo button is grey while no drawing is open or there is nothing to undo (including under UNDO Control None), stays on during a command such as LINE once an edit has been drawn (clicking it ends the command and takes the edit back), and the Redo button is grey until a step has been undone. At a command's first prompt, with nothing drawn, Ctrl+Z ends the command, which leaves a step of no edits, and takes back only that step (a second Ctrl+Z takes back the change before it), and Ctrl+Y ends it and says "Nothing to redo", as AutoCAD 2021's console does for Esc and U or MREDO on one line |
| Delete | erases the selection |
| F1 | the guide (HELP): opens the page of the command running, or the list of the commands, in the browser; the command goes on (see [HELP and F1](editing.md#help-and-f1)) |
| F2 | the text window (TEXTSCR): the command history as read-only text in a resizable window, with Copy; F2 or Esc inside it closes it |
| F3, F7, F8, F9, F10, F11, F12 | OSNAP, GRID, ORTHO, SNAP, POLAR, OTRACK, DYN; each writes AutoCAD's line on the command line, `<Grid on>`, `<Ortho off>`, `<Object Snap Tracking on>`, `<Dynamic Input off>`, and ORTHO turned on turns POLAR off and POLAR turned on turns ORTHO off (AUTOSNAP 63 to 55 with ORTHOMODE 1); the status bar buttons do the same, and the ORTHO command and ORTHOMODE set to 1 turn POLAR off too (ORTHOMODE 1 with ORTHO on already as well: AUTOSNAP 63 to 55), while ORTHOMODE 0 leaves POLAR as it is and AUTOSNAP's polar bit leaves ORTHO on, as AutoCAD 2021 does; the buttons' tooltips name the setting, its variable and its key ("Display grid (GRIDMODE, F7)"). POLAR and OTRACK switched this way, or in Drafting Settings, are kept at once, so that they stay as they were left at the next start, a command run or not |
| F5, Ctrl+E | the next isometric plane, Left, Top, Right (SNAPISOPAIR), written "<Isoplane Top>"; a command running goes on |
| Ctrl+0 | the clean screen (CLEANSCREENON, CLEANSCREENOFF): the ribbon, Properties, the docked palettes (the Layer Properties Manager too) and the Drawings list hidden, the command line kept; pressed again, shown as they were |
| Ctrl+2, Ctrl+3 | DesignCenter (ADCENTER) and the tool palettes (TOOLPALETTES): shown when closed, closed when shown, as AutoCAD 2021's; the Drawings list (DRAWINGS) and the ribbon (RIBBON) have no key at first, and take one in Command Aliases and Keys |
| Ctrl+4, Ctrl+8 | the Sheet Set Manager (SHEETSET) and QuickCalc (QUICKCALC): shown when closed, closed when shown, a command running going on where the palette can be shown with one |
| Ctrl+L, Ctrl+G, Ctrl+B, Ctrl+F, Ctrl+U | ORTHO, GRID, SNAP, OSNAP and POLAR, the toggles of F8, F7, F9, F3 and F10, with the same lines on the command line (Ctrl+F toggles OSNAP whether or not F3TogglesSnaps is on) |
| Ctrl+K, Ctrl+Q | HYPERLINK (the Insert Hyperlink or Edit Hyperlink dialog) and QUIT (the window closes, asking about drawings with changes first), the second also with no drawing open |

The function keys, Delete and the Ctrl keys of [the defaults](editing.md#aliases-and-keys), which are AutoCAD 2021's (its Ctrl+I, which cycles COORDS, is left out: the presenter has no such command), are rows of Command Aliases and Keys (Options, User Preferences tab) and can be changed, a key the user set winning over the default; a settings file saved before Ctrl+2 and Ctrl+3 ran ADCENTER and TOOLPALETTES, and still holding the old DRAWINGS and RIBBON on them, takes AutoCAD's once (unless it gave DesignCenter or the tool palettes another key), and gets the new keys that are free (Ctrl+L and the like are added beside F8 and the others); outside text boxes and the MTEXT editor (where Ctrl+B, Ctrl+I and Ctrl+U format the words of an MTEXT and Ctrl+F inserts a field) and outside the command box for Delete, any shortcut assigned in Options › User Preferences › Command Aliases and Keys runs first, overriding the built-in F3, F7–F11, Delete, Ctrl+Z, Ctrl+Y, Ctrl+S, Ctrl+Shift+S, Ctrl+O, Ctrl+N and Ctrl+Shift+N keys as AutoCAD's CUI allows; only when no shortcut is set for a key, or its shortcut cannot run (for example on the start screen), does its built-in action run (and F3 bound to OSNAP or unbound still obeys `F3TogglesSnaps`). F5 and Ctrl+E turn the isoplane while no shortcut is given them. U, MREDO 1 (and legacy REDO), QSAVE and ERASE get the window's own handling only on Ctrl+Z, Ctrl+Y, Ctrl+S and Delete; given to any other key they run as typed on the command line (QSAVE then asks there, and REDO or MREDO 1 ends a running command even with nothing to redo).

| Mouse | Does |
|---|---|
| wheel | zooms about the cursor, 1.5 times a notch by default (1.01 to 4, matching ZOOMFACTOR 60; ZOOMWHEEL 1 turns the direction round); through a viewport, its view (unless its display is locked). In model space, on the paper and through a viewport alike, the rolls made before the view is still are one gesture: one entry of the ZOOM Previous list of the space or the viewport, and one undo step named ZOOM, which U and Ctrl+Z take back and REDO and Ctrl+Y put again |
| middle button dragged | pans, recorded as the wheel is, a step named PAN; it pans in real-time PAN and ZOOM too |
| left button dragged, in real-time PAN or ZOOM | PAN, 'PAN, the ribbon's Pan and the right-click Pan, and Enter at ZOOM's first prompt, ask "Press ESC or ENTER to exit, or right-click to display shortcut menu." and the cursor is a hand (PAN) or a magnifying glass (ZOOM). Held and dragged, the left button moves the view by the drag, or zooms it about the centre of the view: a drag from the centre to the top of the window doubles the scale, to the bottom halves it; let go and drag again as often as you like. Esc, Enter or Space ends it, with no `*Cancel*`; a right click shows the menu below. The whole session is one view change: one undo step named PAN or ZOOM, and one ZOOM Previous entry, however many drags, pauses, Zoom Windows and Zoom Extents it had, and also where Esc inside Zoom Window ends it; through an unlocked viewport the view of the viewport is written, one undo step for each drag once the view is still, as the wheel does it. Through an unlocked viewport a zoom drag zooms about the middle of the viewport's frame, from the frame's middle to its top edge doubling the scale |
| right click, in real-time PAN or ZOOM | Exit, a line, Pan and Zoom (the mode that runs ticked), a line, Zoom Window, Zoom Original and Zoom Extents, as AutoCAD 2021's menu without its 3D Orbit. Pan and Zoom switch the mode and keep the command; Zoom Original puts the view back as it was when the command began; Zoom Window asks its two corners and Zoom Extents zooms to the extents, each by 'ZOOM inside the command, which returns to the mode that ran; Exit ends it as Enter does |
| middle button double-clicked | zooms to the extents, the paper included in a layout; through a viewport, its view to model space's extents; one ZOOM Previous entry and one undo step, as ZOOM Extents typed |
| left double click in a layout | anywhere inside a viewport's frame (the box the first click opened ends) works through it (MSPACE); off every frame goes back to the paper (PSPACE); a click in another viewport's frame works through that one |
| left double click on an object, no command running, DBLCLKEDIT 1 | runs the command AutoCAD 2021's Double Click Actions give for its kind, on it: a polyline (lightweight, 2D or 3D) PEDIT, a spline SPLINEDIT, a block BEDIT (Properties instead where BLOCKEDITLOCK is above 0), a block with attributes EATTEDIT, an external reference REFEDIT (as a pick at the point double-clicked, so that the nested references under it are listed), a multileader has its words edited in the MTEXT editor where the double click is on them (within the pick box of them, their frame included) and gets Quick Properties on its leader lines, arrowheads and landing, an attribute definition TEXTEDIT (the Edit Attribute Definition dialog), an image IMAGEADJUST, a multiline MLEDIT, a hatch brings its Hatch Editor tab forward, a text, MTEXT, dimension or feature control frame is edited in place or in its dialog as TEXTEDIT does it, a table cell in place, and a line, circle, arc, ellipse, point, ray, xline, solid, trace, 3D face, region, leader, multileader without words, table, wipeout, associative array, center mark and centerline gets Quick Properties; a polygon mesh, a viewport on the model tab, an OLE object and a PDF underlay do nothing; the first click of the double click selected the object, so each command takes it as its pickfirst set |
| MODEL / PAPER on the status bar, Ctrl+R | in a layout a button, raised on the paper and pressed through a viewport: MSPACE or PSPACE; Ctrl+R the next viewport; on the Model tab a label. The scale beside it opens its list: in a layout the viewport's (Scale to fit, the standard scales, Custom...), grey while the padlock after it locks the viewport's display; on the Model tab the annotation scale (CANNOSCALE), ending with Custom... (SCALELISTEDIT) |
| left click, no command running | picks within the pickbox; Shift+click adds or removes; a click on nothing starts a box, the implied window: the command line asks "Specify opposite corner or [Fence/WPolygon/CPolygon]:", and DYN shows it with two fields, the X and the Y of the cursor itself. The next click, or a point typed, ends the box; F, WP or CP turns it into a fence or a polygon whose first point is the corner, asking its next points until Enter; Esc cancels it, "*Cancel*" after the prompt in the history. Its corners take no object snap |
| click / double click in DRAWINGS | selects the row / opens it; the right-click menu is AutoCAD 2021's file tab menu: New... (Select Template, NEW), Open..., Save, Save As..., Save All; Close, Close Selected Drawings (shown only with several rows chosen), Close All, Close All Other Drawings; Copy Full File Path, Open File Location. Save, Save As and Close act on the row clicked and are grey where its file is not open (Open... opens it); the last two are grey for a drawing never saved; Close All Other Drawings is grey unless two drawings are open; a right click on the empty part of the list offers New... (Select Template, NEW), Open..., Save All and Close All |
| Shift+right-click, a point or objects asked | the object snap menu (shown at "Select objects:" and at a prompt for one object as at a point, where the modifiers pick at the point they give and a snap takes the click); the snap chosen is taken for that point alone. Its snaps are named and grouped as in AutoCAD 2021's menu: Endpoint, Midpoint, Intersection, Apparent Intersect and Extension; Center, Geometric Center, Quadrant and Tangent; Perpendicular, Parallel, Node, Insert and Nearest. Each item takes AutoCAD's access key while the menu is open: F From, k Temporary track point, t Mid Between 2 Points and Point Filters (the key moves between the two), E Endpoint, M Midpoint, I Intersection, A Apparent Intersect, x Extension, C Center, Q Quadrant, g Tangent, P Perpendicular, l Parallel, d Node, s Insert, r Nearest, N None, O Osnap Settings...; Geometric Center has none, as in AutoCAD 2021's menu. Point Filters parts .X, .Y and .Z from .XY, .XZ and .YZ with a line, as AutoCAD's does. The right-click menu of a block reference takes R for Reset Block |
| left button dragged, no command running | with Window selection method on Press and drag (PICKDRAG 1; Options › Selection), a box as above; on Click and click (0), the box waits for a click at its other corner, and on Both (2, the default) a click waits for one, and the button held and dragged round objects (half a second or more) is a lasso, or a box where the lasso is off. Left to right it is a window, blue a quarter strong over the drawing with a solid edge; right to left a crossing, green with an edge dashed 4 pixels on and 2 off; both edged in the crosshair's colour, as AutoCAD 2021 draws them. While the box or a lasso is dragged the cursor is the cross alone, the pickbox coming back once it ends, and a box carries AutoCAD's cursor badge 12 pixels right of the cursor and 21 above: a square 9 pixels across filled blue for a window, dashed round a green middle for a crossing. SCALE carries its own badge, a square with a smaller one filled in its lower left corner, while it runs. The box of "Select objects:" W, C or BOX is drawn the same way and alone, with no rubber band from its first corner |
| cursor over an entity | as AutoCAD 2021 (SELECTIONEFFECT 1): its own width, its colour lifted a quarter towards white (red 255,0,0 comes out 255,61,61), and a glow about 3 pixels wide round it, grey on a dark background and dark on a light one, as wide at 150 % and 200 %. With SELECTIONEFFECT 0: no glow, 2 pixels wide in its colour taken halfway to the selection colour. A solid, a solid hatch or a gradient is ringed by its outline and not filled again, so the words over it stay (where no edge of it is in the view, it is washed with its lifted colour at half strength instead); a wipeout with its frame shown is ringed by the frame. Past 1 000 parts (a large block, a box round much of a plan) there is no glow |
| cursor over an object with a hyperlink, no command running | a tooltip beside the cursor: the link's text, then `CTRL + click to follow link`; Ctrl+click follows the link and selects nothing (see [Drawing properties, hyperlinks, GROUPEDIT, ATTREDEF and MEASUREGEOM Quick](editing.md#drawing-properties-hyperlinks-groupedit-attredef-and-measuregeom-quick)) |
| a grip clicked | makes it hot and starts the grip modes, `** STRETCH **` first (see [Grip modes](editing.md#grip-modes)); Shift+click makes several hot; dragged, stretches it where it is let go. The cursor resting 400 ms on a polyline's vertex or segment-middle grip, the end of a line or an arc, the middle of an arc, the point of a spline or the grip of a hatch opens its menu (Stretch Vertex, Add Vertex, Remove Vertex; Stretch, Add Vertex, Convert to Arc or Convert to Line; Stretch, Lengthen; Stretch, Radius; Stretch, Hatch Scale, Hatch Angle, Origin Point; see [Hover menus](editing.md#hover-menus)) |
| left click, a command running | answers its prompt: a point taken through the snaps, with a rubber band from the base point; or objects, by a click or a box. At "Select objects:" a click on nothing starts the implied window inside the command, as AutoCAD 2021 asks it there: "Select objects: Specify opposite corner or [Fence/WPolygon/CPolygon]:", the next click or a point typed ending the box, F, WP or CP turning it into a fence or a polygon from the corner; what it takes is gathered ("2 found") and "Select objects:" is asked again. Its corners take no object snap; Esc cancels the command |
| left button dragged from a selected object, no command running | moves the selection; Ctrl held as the button is let go copies it; Esc cancels ([Dragging the selection](#dragging-the-selection)) |
| right button dragged from a selected object, no command running | the menu Move Here, Copy Here, Paste as Block, Cancel, where the button is let go |
| right click, no command running | AutoCAD 2021's shortcut menus, as its SHORTCUTMENU 11 has them. With nothing selected the Default menu: Repeat and the command run last, Clipboard (Cut, Copy, Copy with Base Point, Paste, Paste as Block, Paste to Original Coordinates, greyed while the clipboard holds objects copied from the drawing shown), Undo, Redo, Pan, Zoom, Quick Select..., QuickCalc (the palette, QUICKCALC), Find... and Options.... With objects selected the Edit menu: Repeat, the object menu AutoCAD merges in for the objects selected, Clipboard, Erase, Move, Copy Selection, Scale, Rotate, Draw Order (Bring to Front, Send to Back, Bring Above Objects, Send Under Objects), Group (Group, Ungroup), Add Selected (ADDSELECTED), Select Similar (SELECTSIMILAR), Deselect All, Quick Select..., QuickCalc, Find..., Properties and Quick Properties (QUICKPROPERTIES). With cells of a table selected, the cell menu. The Group submenu's Add to Group and Remove from Group start GROUPEDIT with the option ready, and an object with a hyperlink adds a Hyperlink submenu (Open, Copy Hyperlink, Edit Hyperlink…) before Clipboard. Each item takes the access key of AutoCAD's menu file; the items AutoCAD has and the presenter does not (SteeringWheels) are grey, "Not built yet.", and AutoCAD's Action Recorder submenu is left out, as the recorder will not be built; Convert PS to MS (Convert MS to PS on the paper) runs SPACETRANS, as AutoCAD's item does, which converts a length between model and paper units through a viewport and on the Model tab says it is not allowed there. The object menu is that of AutoCAD 2021's menu file for the kind of object, OBJECT_ for one object and OBJECTS_ for several of one kind, none for objects of two kinds or of a kind with none (a line): for one text Edit... (in place), for one MTEXT Mtext Edit..., for dimensions Dimension Style (the drawing's first six styles, each set on them), Precision (0 to 0.000000, as Properties sets it) Remove Style Overrides (DIMOVERRIDE's Clear on them), Edit Constraint and Dimension Name Format (live for a dimension that shows a dimensional constraint, grey with the reason for any other: Edit Constraint starts -PARAMETERS on its name and leaves "Enter expression" to be typed, Name Format gives the words Value, Name or Name and Expression, one undo step); Dimension Style also has Save as New Style... (-DIMSTYLE Restore of the one dimension, then Save asking the name on the command line) and Other... (a menu of the styles beyond the first six), for one polyline Polyline (Edit Polyline, Close, Open, Join, Reverse, Width, Curve Fit, Spline Fit, Decurve, each PEDIT on it), for one hatch Hatch Edit..., Set Origin, Set Boundary (HATCHSETBOUNDARY) and Generate Boundary (HATCHGENERATEBOUNDARY), for one block reference Reset Block and Block Editor (and Edit Attribute... where it has attributes; an associative array, a center mark and a centerline are INSERTs of anonymous blocks and show no block items), for one xref Edit Xref In-place (REFEDIT), for xrefs Open Xref and External References..., for viewports Maximize Viewport (VPMAX), Viewport Clip (VPCLIP), Display Viewport Objects and Display Locked (Yes, No) and Remove Viewport Overrides for All Layers, for one table AutoCAD's table menu (Size Columns Equally and Size Rows Equally giving each the mean, one undo step, Remove All Property Overrides, Export... running TABLEEXPORT, Table Indicator Color...), for one spline Spline (Display Fit Points, Display Control Vertices, Add Fit Point, Add Fit Kink, Add Control Vertex, Delete Control Vertex, Elevate Order, Convert to Polyline, Join, Reverse Direction and Close, each SPLINEDIT with that option on it), for images Image (Adjust, Clip for one image, grey for several as IMAGECLIP clips one, Transparency, External References); Annotative Object Scale (Add Current Scale, Delete Current Scale and Add/Delete Scales... run AIOBJECTSCALEADD, AIOBJECTSCALEREMOVE and OBJECTSCALE on the objects selected; Synchronize Multiple-scale Positions is grey: the position each scale keeps is not read), Table Style (Save as New Table Style... and Set As Table in Current Table Style are grey: a table style keeps no starting table), Shade plot, 3D Edit Bar and the rest the presenter does not build are grey. One associative array selected has its own Array submenu, that of its kind in AutoCAD's menu file (OBJECT_ARRAY, OBJECT_PATHARRAY and OBJECT_POLARARRAY), between the object items and Clipboard: Edit Array, Reset, Edit Source Objects In-place and Replace Item, then for a rectangular array Base Point, Columns, Rows and Levels, for a polar one Angle Between Items, Fill Angle, Base Point, Items, Rows, Levels and Rotate Items, for a path one Method (Divide, Measure), Base Point, Items, Rows, Levels, Align Items and Z Direction. Each starts ARRAYEDIT on the array with the option of AutoCAD's macro (`^C^C_arrayedit _columns`) and leaves ARRAYEDIT asking what that option asks (the number of columns, say); two arrays selected, or an array with an object of another kind, show no Array, and none of its items is grey. A right click that SHORTCUTMENU gives no menu is Enter |
| right click, a command running | Enter where the prompt offers no options, as at "Specify first point:" or "Select objects:", taking a value typed in the command line and a field of dynamic input locked by Tab as the key Enter does; where it offers some, the Command menu: Enter, Cancel, Recent Input (what was given at prompts before, as AutoCAD 2021 keeps it: at a prompt for a point the points typed or picked, each written as the absolute point it gave in the drawing's units (100.0000,0.0000 at LUNITS 2 and LUPREC 4, so `@10,0` after `1,1` is `11.0000,1.0000`), the same for every command; at a prompt for a distance, an angle or a whole number the numbers the command itself was given at such a prompt, then, after a line, those of other commands and the distance of each point from the origin (a radius prompt after a centre 2,2 offers 2.8284) or its angle; newest first, a repeat listed once and moved to the top, 20 at most, each chosen as if typed again; nothing at Select objects, nothing for what a script, a LISP `(command)`, a menu macro, a Remote client, a Python tool or the MCP answered, nor for the points SKETCH and REVCLOUD Freehand follow the mouse with; the two corners of a window made at a command's Select objects (clicked, dragged or typed) are kept like any point (the implied window at the Command prompt keeps neither until AutoCAD's is measured); OFFSET's "Specify offset distance" offers distances; shown once there are any. OpenCAD2D also leaves out points refused by LIMITS with LIMCHECK 1 (`**Outside limits`) and answers whose step writes one of the refusal messages OpenCAD2D's prompts write that it detects (`Value must be ...`, `Requires ...`, `Invalid ...`, `Cannot set ...`, and similar); whether AutoCAD 2021's Recent Input drops refused answers is unmeasured. INPUTHISTORYMODE, 0 to 15 and 15 at start, kept on this machine, says what is offered: 2 the entries of the prompt's own kind, 4 those from other input in one list, 15 both with the line between, and with neither (0, 1, 8) no item; bit 1 is said to be the history of the command line and dynamic input and bit 8 markers for the recent points; neither is built, and the window's menu showed no difference for them), the prompt's options ("Close" and "Undo" at LINE's third point, each chosen as if typed), Osnap Overrides (the Shift+right-click menu's items, grey where no point or object is asked), Pan and Zoom, which run 'PAN and 'ZOOM answered with Enter, real-time pan and zoom, inside the command (grey at ZOOM's own prompt, as AutoCAD's menu greys them there), QuickCalc, which opens the QuickCalc palette beside the command and leaves its prompt as it was, and SteeringWheels, grey. While a grip edit runs, the Grips menu: Enter (the next mode), Stretch, Move, Rotate, Scale, Mirror, Base Point, Copy, Reference (in ROTATE and SCALE), Undo and Exit |

### Dragging the selection

With PICKFIRST 1 and no command running, a selected object is pressed (not one of its grips, which stretch) and dragged: once
the cursor has gone past the drag distance of Windows (4 pixels) the whole selection follows it, drawn as MOVE draws what it
moves, from the point pressed, with no object snap, ortho or polar. A shaking hand of one or two pixels moves nothing, and
a click without a drag does what it did. Let go on the drawing, the left button moves the objects by the way the cursor went,
or copies them where Ctrl is held as it is let go; Esc cancels and keeps the selection, and a release outside the drawing
moves nothing. Dragged with the right button, letting go opens a menu: **Move Here**, **Copy Here**, **Paste as Block** (the
objects stay, and a block of them, named as PASTEBLOCK names one, is inserted with the point pressed as its base point at the
point let go; the Clipboard is not touched) and **Cancel**.

A drag runs MOVE, COPY or the block paste of PASTEBLOCK, so it is one undo step (MOVE, COPY, PASTEBLOCK) and dimensions,
hatches, leaders, constraints and arrays follow as with those commands; the selection is let go as MOVE lets it go, objects
on locked layers stay where they are, and the command Enter repeats stays what it was. It works in model space, on the paper,
through a layout viewport, in a turned UCS, in the Block Editor and in REFEDIT. With PICKFIRST 0 nothing is moved. With the
tool palettes open the drag is a drag of Windows from the start, so that it can be let go on a palette (it makes tools) or on
the drawing (it moves or copies).

A drag is dropped, and nothing moves, when what it was about goes: the selection changes or a command starts while the
button is held (a script, a Remote client), or the canvas loses the mouse (Alt+Tab). A second button pressed before the drag
distance is passed gives the press up, and a release over a window, a palette or the command line laid over the drawing moves
nothing. In a viewport that is entered, a right drag that starts outside its frame takes nothing.

Real-time PAN and ZOOM need a window: where none shows the drawing (a script, AutoLISP's `command`, a program feeding the session, the Remote and MCP servers) PAN asks the two points of -PAN, "Specify base point or displacement:", as `(command "_.PAN")` does in AutoCAD 2021, and Enter at ZOOM's first prompt leaves the view as it was and says so. -PAN asks two points everywhere.

SHORTCUTMENU, set by SETVAR or typed alone and kept in the settings file as AutoCAD keeps it in the registry, chooses the
menus as AutoCAD 2021's bits do, 0 to 31 ("Requires an integer between 0 and 31."), 11 at start: 1 the Default menu, 2
the Edit menu (and the cell menu), 4 the Command menu at every prompt, 8 the Command menu where the prompt offers
options, 16 a menu only for a right click held SHORTCUTMENUDURATION milliseconds (250 at start, 100 to 10 000) or longer, a shorter one Enter. SHORTCUTMENU 15
gives "Specify first point:" the Command menu; 10 makes a right click with nothing selected Enter, running the last
command again.

PAN (`-PAN`), ZOOM, CAL, SETVAR and the settings ORTHO, ELEV, POLAR, OSNAP, GRID and SNAP run inside a command, typed with an apostrophe
at any prompt but one for text, or (Pan and Zoom) chosen from the Command menu, as AutoCAD 2021 runs 'PAN, '-PAN and 'ZOOM: their prompts are written after ">>"
(">>Specify first corner:"), and once they end "Resuming LINE command." is written and the command's prompt asked
again, what "Select objects:" gathered still gathered and the last point as it was. `'ZOOM` `Object` lets its selection run at any command prompt (including while another selection is in progress), then refuses with `** Requires a regen, cannot be transparent.` without zooming and resumes the outer command. 'ZOOM inside a transparent PAN
nests in it, each resumed in turn; 'ZOOM at ZOOM's own prompt gets ZOOM's "Requires a distance, numberX, or option
keyword."; 'SETVAR asks ">>Enter variable name or [?]:" and its value, and 'ORTHO, 'POLAR, 'GRID and 'SNAP do what they do at the Command prompt, while 'OSNAP opens Drafting Settings on the Object Snap tab and the command resumes (it does not toggle the object snaps: F3 and the status bar do); 'CAL is the third: its prompts read ">>>> Expression:", it writes no value, and once the command resumes the value is
typed at the prompt that was waiting (a point as 11,21,0, a distance as 7); another command typed with an apostrophe gets
"** That command may not be invoked transparently **", the text then going to the prompt; Esc ends the command interrupted
too. 'ZOOM at the Command prompt is ZOOM, a non-transparent built-in command typed with an apostrophe at an idle `Command:` prompt (`'LINE`, `'_.LINE`) writes `** That command may not be invoked transparently **` without changing the last command, and an unknown name (`'nosuchcmd`) strips `'` and `_`/`.` before writing `Unknown command "NOSUCHCMD".  Press F1 for help.`. DIST, ID, LAYER, COLOR, LINETYPE, LWEIGHT, UNITS, STYLE (`-STYLE`), DIMSTYLE, PTYPE, BASE, MATCHPROP, FILTER (`FI`), QUICKCALC, TOOLPALETTES, ADCENTER, DSETTINGS, INPUTSEARCHOPTIONS (`-INPUTSEARCHOPTIONS`), TEXTSCR, SCRIPT, RESUME and HELP
run inside a command the same way (`'DIST` asks `>>Specify first point:`, `'ID` `>>Specify point:`; a transparent ID, like
a transparent DIST, leaves the point the command is drawn from where it was), and the name of any system variable with an
apostrophe asks its value as SETVAR does: `'PDMODE` asks `>>Enter new value for PDMODE <0>:`. 'COLOR, 'LINETYPE and 'LWEIGHT run their command-line forms while a command waits, as AutoCAD's console does ('COLOR, 'LINETYPE and 'LWEIGHT run -COLOR, -LINETYPE and -LWEIGHT). Interactive 'LAYER and 'LAYERCLOSE open or close the modeless Layer Properties Manager palette without ending the running command (while in a script, AutoLISP, program call or with no window host, 'LAYER runs -LAYER's options `>>Enter an option [Set/New/ON/...]:`). 'UNITS opens the Drawing Units dialog over the running command when a window is attached (and runs -UNITS's typed prompts in a script, in AutoLISP, in a program call from Remote, MCP or tools, or with no dialog host). A fifth command
inside four is "Commands may not be nested more than 4 deep", the text going to the prompt. MEASUREGEOM
is not transparent, as in AutoCAD.

A point typed at "Select objects:" picks as a click does, written after the prompt: "Select objects: 50,0" then
"1 found"; one on nothing starts the window, "Select objects: 150,150" then "Specify opposite corner:", as AutoCAD 2021's console does.

While MOVE, COPY, ROTATE, SCALE or MIRROR waits for its second point, a copy of the objects follows the cursor, each in
its own colour, as AutoCAD 2021 drags them, with a rubber band dashed amber from the base point, and no square marks the
base point, as none of AutoCAD's prompts marks one; an XLINE or a RAY among
them is drawn across the view as the canvas draws it, moved, turned, scaled or mirrored with the rest. An object of a clipped block (XCLIP) is dragged without the items its clip leaves out entirely, as the canvas draws none of them; an item the clip cuts through is dragged whole. A text is dragged
as its words and not its box: a TEXT or an attribute in a SHX font as its strokes, one in a TrueType font as its filled
letters, and an MTEXT, a dimension's words and the text of a table cell the same, each run in its own colour (an MTEXT of
`AB{\C1;CD}` drags AB in its own colour and CD in red). The strokes are those of the display list and the letters are laid
out once for the objects, not at each move of the cursor. A text under 5 pixels high, and one a QTEXTMODE of 1 shows as its
box, stays its box, and so do the smaller texts of objects that hold more than 1 500 outlines of letters (about 90 texts
of a dozen letters): the biggest on the screen are given letters first, a tie going to the one met first, until the
budget is spent, so that the drag keeps up with the cursor (70 such texts among 210 objects drew a frame in 22 ms in
WPF's software renderer, boxes in 10). The size is judged on the screen, so a text 2.5 high in a block inserted at 100 is
250 high and dragged as letters (one placed with unequal X and Y scales is sized by their geometric mean). ROTATE and SCALE
move it by a Reference too, and an array shows every copy while its options are offered. Where the objects are to leave
their place, at MOVE's second point and at ROTATE's and SCALE's angle and factor without Copy, they are drawn faded where
they stand, a fifth of their colour, rather than highlighted: a white line on black shows a grey of 51 while SCALE asks
its factor, and its copy at the cursor white. On a layout, a faded viewport or object (including model objects faded
through an active viewport) fades into the paper under it, or into the canvas background off the paper, while non-faded
paper-space notes over a viewport stay drawn. COPY and MIRROR leave them as they are. SCALE's factor is the distance
from the base point to the cursor, as in AutoCAD, so with the cursor 0.5 from the base point the copy is half the size
and the box at the cursor shows 0.50 alone, not a distance and an angle.

While a prompt waits for the point that finishes an object, the canvas draws the object that point would make, as
AutoCAD 2021 drags it, in the colour of the current layer: RECTANG asking its other corner, the cursor 30 by 20 from the
first, draws the rectangle 30 by 20, not a line to the cursor. CIRCLE, ARC, ELLIPSE, POLYGON, DONUT, XLINE, RAY, PLINE
(each segment with its widths), REVCLOUD, OFFSET (the copy on the cursor's side), the frame of MTEXT (with the sample
letters "abc" at the text's height, held where the justification holds the words, and an arrow the way the lines will
follow: down from a top justification, up from a bottom one, both ways from a middle one) and the
dimensions (DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER, DIMANGULAR, DIMORDINATE, DIMCONTINUE, DIMBASELINE, the whole
dimension at the cursor) do the same. The preview is made by the code that makes the object, so it is what a click there
gives, and it is kept while the cursor and the view stand still; where AutoCAD shows a radius or an angle with it, as CIRCLE does, the rubber band is drawn too. STRETCH makes only the
objects its window cuts this way, a polyline held at one vertex drawn stretched; what it moves whole (a block reference
whose insertion point is in the window, an object selected before the command) is drawn as MOVE draws it, in its own
colours where the cursor puts it, none made anew at each mouse move: hatches, solids and wipeouts show as outlines and,
past the budget of letters, long texts as boxes.

The commands that change objects preview the change at the object under the cursor. FILLET and CHAMFER, hovering the
second object, draw both objects trimmed and the arc or line between them: two lines crossing at the origin, filleted with
a radius of 12, show the arc from (0, 12) to (12, 0). TRIM, in Quick mode and in Standard, draws the piece a pick would cut away faded
over the object, and EXTEND the object run on to its edge; while Shift is held each draws what the other would do, as a
pick with Shift does. A fence, a crossing box and, in Quick mode, a path dragged on nothing draw what they will cut as they are drawn: the pieces the picks along them take out, faded, for TRIM (a vertical fence across three rungs between two uprights fades the three pieces between them), the objects run on for EXTEND, and none of it with COMMANDPREVIEW 0. Each crossing is shown as it acts on the drawing as it stands: for EXTEND, an object that an earlier pick of the fence runs on can be a boundary for a later one in the cut, and is not in the preview. LENGTHEN DElta, Percent and Total draw the object under the cursor as the pick would leave it (DElta 20 over a line from (0, 0) to (100, 0), the cursor on its right half, draws the line to (120, 0); COMMANDPREVIEW 0 leaves them out), and DYnamic the object with its end at the cursor (a drag, which COMMANDPREVIEW 0 keeps), BREAK
the piece its second point would take out, faded as TRIM's (AutoCAD's command preview, COMMANDPREVIEW, covers BREAK
with TRIM, EXTEND and LENGTHEN). HATCH, at "Pick internal point", draws the hatch Enter would
make of the areas picked so far and the one under the cursor; the boundary graph of the drawing is traced once for the first
move and the cursor is looked up in it after that, until the drawing, the view, the tolerance or HPGAPTOL changes (a plan of
20 000 random lines over 100 m waited 0.27 s on every move over open space and 80 000 waited 4.4 s, the timing tests' runs; now
1.0 ms and 32 ms after the first move). TEXT draws a square of the height while
its height and rotation are asked, held at the point as the justification holds the text (on the baseline to the right
of it for Left, half to each side for Center, about it for Middle, below it for the Top ones, as long as the two points
are apart for Fit), and at "Enter text" the words typed so far where the line will stand. TABLE draws the outline of the table at the cursor, MLEADER the leader and its landing, QDIM
the whole row of dimensions. ROTATE and SCALE by Reference Points move the ghost at the second point, and a grip edit's ROTATE and SCALE by Reference draw the objects turned or scaled at "Specify new angle" and "Specify new length", and at the second point of their Points, as the answer will turn or scale them, -ARRAY's unit cell
shows the cell alone, a rectangle from the first corner to the cursor, as AutoCAD's corner prompt draws it, and ALIGN moves the ghost by its first pair and turns it by its second. -ARRAY shows its copies too
while the distance between columns is shown by two points, and in a Polar array while the angle to fill and the angle
between items are asked, each measured from the centre to the cursor, and while it asks whether to rotate them.
What a ghost shows is what the click makes. A ghost and a preview draw a line, a polyline or an arc with its linetype and its line weight, as the drawing shows it: a HIDDEN or DASHED line dragged by MOVE is dragged dashed, and a polyline of 0.70 mm is 2.6 pixels wide with line weights shown (LWDISPLAY) and one pixel wide with them off. The dashes start at the start of each line, where the drawing may start a pattern part way along it, and a drag or a preview of more than 64 different pens draws the lines of the rest solid and a pixel wide. A frame of a drag draws about 40 000 dashes at most, counted from the size of each line's box over the length of the pattern, times the scale of the move (about 2 000 DASHED lines 300 long at a pattern 20 pixels long; a SCALE by 30 counts 30 times as many, as a dash keeps its length on the screen): the lines are taken in the order they are drawn, and the first group that would pass the limit and all that follow are dragged solid with their width. The count is approximate for a polyline or an arc, whose box is shorter than its length. A preview of a command's own entities has no such limit. The rubber band and the other lines a command draws to help stay one pixel wide. A grip edit's ROTATE and the INSERT rotation drag turn by the angle the click answers with, counted from ANGBASE in the user coordinate system: with ANGBASE 90 and the cursor due north of the base point the ghost is not turned, as the click turns nothing. MOVE, COPY and the grip edits drag only the objects on layers that are not locked, as the command takes only those: a line on a locked layer selected with one on an open layer stays where it is in the ghost too. DRAGMODE 0 draws no ghost of the objects a command drags (nor does 1, AutoCAD's "only when DRAG is typed", as there is no DRAG keyword) and leaves the originals of ROTATE and SCALE drawn as they are; COMMANDPREVIEW 0 draws no preview of the result of TRIM, EXTEND, BREAK, OFFSET, FILLET, CHAMFER and BLEND. Both are kept in the settings file; **Command preview** in Options is COMMANDPREVIEW.
PASTECLIP and PASTEBLOCK draw the Clipboard's objects at the cursor, held by their base point, while they ask the
insertion point, and the text of another app as the MTEXT it becomes. The objects are drawn once and moved with the
cursor, a text, an MTEXT and a dimension's words moved as a line is, by adding to the numbers of their letters, and an
image alone drawn anew at each move: a Clipboard of 6 000 lines takes under 1 ms a move, and one of 5 000 TEXTs and
1 000 MTEXTs, with 300 lines and 20 dimensions, 12 ms where laying the texts out at each move took 60 to 70.

### The command line

With a drawing open and no command running, the command line lists what matches the letters typed once no key has come
for 300 milliseconds, as AutoCAD 2021's AutoComplete. LA typed lists LAYER first with "alias LA" at its right, then the
commands that begin with LA, the ones used most first and the rest by name, then the system variables that begin with LA
(each marked {x}), then, below a rule, the names with LA inside: CLAYER, PLAN, POLAR. The first row is chosen: Enter or
Space runs it, the arrows move it, a click runs another and Esc closes the list and clears what is typed, as AutoCAD's does. Typing on with the
list open updates it at once. The list shows five rows at a time, at the command line and under the box of dynamic input
alike, the rest scrolled to with the wheel, and the row the arrows choose is scrolled into sight: A typed shows ARC,
ATTDEF, ALIGN, AREA and ARRAY, the others below.

- **Most used first.** Each command run is counted, and the counts are kept in the settings file, so that a command used
  three times comes before one used once among those that begin with the same letters.
- **Synonyms.** ROUND is offered as `ROUND (FILLET)` and runs FILLET; likewise BEVEL (CHAMFER), DELETE and REMOVE (ERASE),
  DUPLICATE (COPY), FLIP (MIRROR), TURN (ROTATE), RESIZE (SCALE), SYMBOL (INSERT) and PRINT (PLOT).
- **AutoCorrect.** A name no command has, followed by a command, is noted: LIEN typed three times, each followed by LINE,
  has LINE offered first, marked AutoCorrect, the next time LIEN is typed. The corrections are kept in the settings file.
- **Search Content.** Below the commands and variables, under a rule, come the drawing's named objects, as AutoCAD
  2021's: its blocks, layers, hatch patterns, text styles and dimension styles, in that order, each kind under a header
  row with its count at the right (Blocks, Layers, Hatch Patterns, Text Styles, Dimension Styles) and its names indented
  below by name, those that begin with the letters first. WAL typed in a drawing of the block WALL_TAG and the layers
  WALLS and WALL-FINISH lists `Blocks 1` over `WALL_TAG`, and `Layers 2` over `WALL-FINISH` and `WALLS`. Every kind
  opens expanded; a click on its header, or Enter or Space with the header chosen (the arrows walk over the headers
  too), collapses it to the one row and keeps the list open, and again expands it. A kind collapsed stays collapsed in
  the lists after while the app runs. The pointer over a hatch pattern shows its thumbnail beside the list, 96 pixels
  square, drawn by the app from its own pattern lines (design CmdContentSection). A kind's keyword
  lists every name of the kind: BLOCK or INSERT, LAYER, HATCH, TEXTSTYLE or STYLE, DIMSTYLE. Choosing a layer makes it
  current through CLAYER, a block runs -INSERT with its name literally (even when it starts with `(` or `!`), which asks the insertion point, a hatch pattern starts
  HATCH with it, and a text style or a dimension style is made current. The content is searched at the command line
  only: with DYN on, the list at the cursor holds commands and variables alone, as AutoCAD's help says of the Dynamic
  Input tooltip.

AutoComplete works at the Command prompt only. AutoCAD 2021's help (Input Search Options, the command line suggestion
list, Searching for Named Objects) describes no completion at the prompts of a running command, so none is offered there.

Each drawing has a command history of its own, as in AutoCAD 2021: the command line shows that of the drawing in front,
and what is written while a drawing is opened (what could not be read, what `acad.lsp` prints) is in the history of the
drawing opened. With no drawing open it is the window's own, and a drawing opened again has those lines too. The report of `--run` holds what was written in all of them.

The command history is kept to the last 400 lines, as AutoCAD 2021 keeps it (checked in its console and window: after
6 000 numbered lines were written, COPYHIST gave 400 lines: the 398 numbered 5602 to 5999, and the two the loop's answer and
the command itself wrote after them, so the count is of lines of the history, whatever wrote them). AutoCAD has no setting for the number;
Options › OpenCAD2D › Command line and keys has one, Command history kept (`input` › `historyKept`, 50 to 100 000, 400 by
default; a file saved before it existed reads as 400; the row refuses a number outside the range with "The value has to be from 50 to 100000.", as the other number rows do, and a settings file that holds one is brought to the nearest end). It is the one history the command line, the text window and Copy
History share: as new lines come the oldest go, and where a window shows them they are taken off the top of its text in place,
so that a reader's selection and place stay on the same words (a selection that reaches into the lines taken off keeps what is
left of it), and a window at its end stays there. Lowering the number takes a run of lines off at once, in one step, and
the lines a command writes together come into the history in one step too: a text box reads all its text for each change
while a program of the session (a screen reader, a UI test driver) listens to UI Automation, so a long history changed line by
line would be slow then, and the cap and the single step keep it short. The
history a drawing's own session keeps for AutoLISP and Remote is not capped by it.

The history above the input shows three lines by default, the newest at the bottom, as AutoCAD 2021's command line does.
Drag the top edge of the command line (the pointer turns to the up-down arrow, and the edge lights blue with a short
handle) to show more or fewer lines: the history follows the pointer in whole lines, a tip beside it says "5 lines", and
the count is kept in the settings file (`input` › `historyLines`, 3 by default, 0 to 50) when the button is let go. At
0 lines the history goes and the input stands alone, the cross moved to its left; the top edge stays, so a drag up brings
the lines back. The history shows at most the lines that fit in half the height of the drawing area, the canvas and the
command line together, counted again when the window is resized: a count kept larger than fits shows as many as fit, and
the kept count is not changed. The wheel scrolls it three lines a notch and a thin bar at its right shows when there are
more lines than fit; a new line scrolls it to the end only where it was at the end, so a reader who scrolled up is not
moved. The lines are not cut with an ellipsis: a long one runs past the right edge. Drag to select across lines (Shift+click
extends, a double click takes a word, Ctrl+A takes all) and press Ctrl+C or choose Copy of the right-click menu, which is
the input's menu; Esc with lines selected lets them go. The history takes the keyboard only when clicked, and a key typed
there (a letter, Enter, Space, Esc with nothing selected) goes back to the input and is typed or run there. F2, the text
window, still shows the whole history. The input keeps Ctrl+A for its own text while it has the keyboard and holds some, Ctrl+C and Ctrl+X while some of it is selected, and Ctrl+V while it holds text or a command waits at a prompt and the clipboard holds text (a point `1250,800` is pasted into the prompt and the command is not cancelled); otherwise they are the drawing's SELECTALL, COPYCLIP, CUTCLIP and PASTECLIP.

A click on the close cross left of the history (or left of the prompt mark at 0 lines) opens **Command Line - Close Window** asking whether to close the command line, with **Do not show this message again** (`input` › `askBeforeHidingCommandLine`, `true` by default in `settings.json`): choosing **Yes** hides the command line without cancelling any command running, while **No**, Esc or the title cross keeps it open and leaves the setting untouched; `Ctrl+9`, typed `COMMANDLINEHIDE` and the ribbon's Command Line toggle hide it without asking. A click on the prompt mark (`>_` with its down arrow, left of the input) opens **Recent commands** upwards without taking focus from the input, listing the last 20 commands with the newest at the bottom nearest the input (or a disabled `No recent commands` item when none have run yet).

A right click on the command line gives its menu: **Recent Commands** (the last 20 run, the newest first, each runs again,
kept in the settings file from one session to the next),
**Input Settings** (AutoComplete, AutoCorrect, Search System Variables, Search Content and Mid-string Search, ticked when
on and kept in the settings file; Delay Time…, which asks INPUTSEARCHDELAY as AutoCAD 2021's console does, `Enter new
value for INPUTSEARCHDELAY <300>:`, 100 to 10 000; and Input Search Options…; both run transparently while a command
waits at a non-text prompt and resume it when done), **Copy** (the text selected in the
command line), **Copy History** (every line written), **Paste** (the first line of the clipboard added to what is typed),
**Paste To CmdLine** (each line of the clipboard run in turn, a blank line as Enter, the line break that ends the last line not one more) and **Options…** (Options).

**Floating, or docked at the top.** As AutoCAD 2021's, the command line can stand free over the drawing. Docked under
the drawing it looks as it always has; the margin left of its input holds a grip, which shows as stripes when the pointer
is on it. Drag the grip away and the command line floats; drag the bar back within 40 px of the top or the bottom of the
drawing area (the place it takes is shown in blue) and it docks there, unless Ctrl is held, which keeps it floating.

- **Floating**, it is one bar: the grip, the close cross, the wrench (Customize), the input and the arrow of the history.
  It is 500 px wide the first time, stays inside the drawing area when the window gets smaller and is never narrower than
  260 px, or than the drawing area where that is narrower; drag its right edge for the width. At rest it is 15 % see-through, and whole with the pointer on it or the
  caret in it. Crosshair, picks and window selection go on beside it; dynamic input and the text editors are drawn over it.
  The box says "Type a command" only while nothing is asked, floating or docked.
- The **last lines** written stand above the bar, see-through, as many as `CLIPROMPTLINES` says (3 by default, 0 to 50),
  and go 3 seconds after the last one, or at the first click in the drawing. A message of several lines counts as that
  many. Where they do not fit above the bar they stand on the side with more room, the last of them in view.
- **F2** or the arrow opens the history above the bar, up to half of the drawing area's height, with its scroll bar, and
  below the bar where there is no room above, with fewer lines where neither side holds as many; F2, Esc or the arrow
  closes it. F2 opens the text window only while the
  command line is docked; TEXTSCR typed opens it wherever the command line is. A key you gave F2 yourself keeps it.
- **Docked at the top**, under the ribbon, the history is above and the bar below it, and the edge between the history and
  the drawing drags for more or fewer lines. The arrow opens the text window, as F2 does there.
- The **wrench**, or a right click on the bar, has Input Settings, **Lines of Prompt History…** (asks `CLIPROMPTLINES`,
  with a drawing open), **Dock at Top**, **Dock at Bottom**, **Transparency…** (one slider for the bar at rest, 0 to
  80 %) and Options…. A right click on the input box itself keeps its own menu (Recent Commands, Copy, Paste and the
  rest) wherever the bar is, and a right click on the history opened still has Copy.
- The AutoComplete list and Recent Commands open upwards, and downwards where the command line is docked at the top or
  the drawing area has less room above the floating bar than they need.

Clean Screen leaves the command line as it is; Ctrl+9, COMMANDLINE, COMMANDLINEHIDE, HIDEPALETTES and SHOWPALETTES act on
a floating one as on a docked one. `CLISTATE` (read only) is 1 while it is shown, floating or docked. The place, the width,
the edge, the number of lines and the transparency are kept in the settings file (`commandLine`: `dock`, `left`, `bottom`,
`width`, `promptLines`, `transparency`); the number of lines and the transparency are written as any setting is, the other
four once the command line has been dragged.

**Input Search Options** (INPUTSEARCHOPTIONS) is AutoCAD 2021's dialog of the same name: Enable AutoComplete, with
Enable mid-string search and the order of the suggestions, According to frequency of usage or Alphabetically; Enable
AutoCorrect, with Remember corrections after 1 to 50 mistypes (3 by default), as AutoCAD 2021's dialog takes; Search
system variables, with Separate commands and system variables, which lists the variables last under a collapsed header
of their own, `System Variables` and their count, below a rule: as AutoCAD 2021's help says, "you need to press Tab to
display the list", so Tab expands the header and chooses the first variable, and each new list starts collapsed again;
the suggestion list's delay, 100 to 10 000 milliseconds; and Search content at command line, with the Content type list (Block, Layer, Hatch, Visual
Style, Text Style, Dim Style), each kind ticked or not and moved up or down to set the order Search Content lists them
in. An option under a switch that is off is greyed. OK keeps the settings in the settings file; a number out of range
keeps the dialog open with the reason under it, in AutoCAD 2021's words: `Invalid input. Mistypes value must be between 1
and 50`, `Invalid input. Delay time must be between 100 and 10000 milliseconds`. The app's drawings have no visual styles, so Visual Style finds
nothing.

-INPUTSEARCHOPTIONS asks the same on the command line, word for word as AutoCAD 2021's console: `Current settings:
AutoComplete = Y, AutoCorrect = Y, System variable = Y, Content = Y, Midstring = Y, Delay=0.30`, then `Enter an input
search Option [autoComplete/autocoRrect/System variables/conTent/Midstring/Delay]:` until Enter, each switch asked as
`Automatically complete a command as you type? [Yes/No] <Yes>:` and its kin, and Delay in seconds, `Specify the delay
time in seconds <0.30>:`, above 10 refused with `Invalid. Maximum delay is 10 seconds` and below 0.1 left as it was.
INPUTSEARCHOPTIONFLAGS holds the five switches as one number, as AutoCAD's does (checked one by one in its console): 1
AutoComplete, 2 AutoCorrect, 4 Search system variables, 8 Search content, 16 Mid-string search, 31 by default; 64 is
refused with `Requires an integer between 0 and 31.`

### The application menu and Recent Documents

The OpenCAD2D mark at the top left (the application menu button) drops the application menu, as AutoCAD's: a search box for the commands (by name, then by description), then New, Open,
Save, Save As, Import, Export, Print, Drawing Utilities and Close, and Options and Exit (with tooltip `Close the program (QUIT, Alt+F4)`) at the foot. Entries of AutoCAD 2021's menu that have no command here are left out, not shown greyed. Resting the pointer on an item with ▸
shows its list at the right; a click on the item runs the first entry of its list, except Export (which runs EXPORTPDF) and Drawing Utilities (which only shows its list and has no default command).

| Item | Entries |
|---|---|
| New | Drawing (NEW, Select Template), Sheet Set (NEWSHEETSET); the entry of the new document an extension offers, where one does |
| Open | Drawing (the Open dialog, Ctrl+O), Sheet Set (OPENSHEETSET) |
| Save As | Drawing (SAVEAS), Drawing Template (SAVEAS with the template type chosen), Other Formats (EXPORT, as Export's) |
| Import | Other Formats (IMPORT): AutoCAD 2021's PDF and DGN have no command here and are left out |
| Export | DWF and DWFx (greyed with the ribbon's reason that there is no DWF/DWFx writer yet, use Export PDF; EXPORTDWF and EXPORTDWFX remain on the command line), PDF (EXPORTPDF), PNG, JPG and BMP (PNGOUT, JPGOUT, BMPOUT), Block or objects to a DXF (WBLOCK), Other Formats (EXPORT, which writes Bitmap, Metafile, Encapsulated PS, Block and DXX Extract); AutoCAD 2021's 3D DWF, DGN and FBX have no command here and are left out |
| Print | Plot (PLOT), Batch Plot (PUBLISH), Plot Preview (PREVIEW), Page Setup (PAGESETUP), Manage Plot Styles (STYLESMANAGER) |
| Drawing Utilities | Drawing Properties (DWGPROPS), Units (UNITS), Audit (AUDIT), Status (STATUS), Purge (PURGE), Recover (RECOVER), Open the Drawing Recovery Manager (DRAWINGRECOVERY); AutoCAD 2021's Recover with Xrefs has no command here and is left out; its Drawing Standards stands under Save As in AutoCAD and is the Standards keyword of SAVEAS here |
| Close | Current Drawing (CLOSE), All Drawings |

As AutoCAD's `^C^C` macros, every entry ends the command running first, a LINE waiting at its next point included; so do New › Drawing, Open › Drawing (and the quick access bar's Open) and Save As › Drawing Template, which only show a dialog, and the keys Ctrl+O, Ctrl+Shift+N (New from template, the start screen's button too) and Ctrl+Shift+S. The six icon-only buttons of the Quick Access Toolbar beside the application menu button expose AutoCAD 2021's UI Automation names (`New`, `Open`, `Save`, `Save As`, `Undo` and `Redo`) via `AutomationProperties.Name`, and every button of the application menu carries visible text or `AutomationProperties.Name`.

With no item under the pointer, the right of the menu shows **Recent Documents**: the pinned files first in the order they
were pinned, a rule, then the others by the date they were opened, newest first, 9 in all unless more are pinned. A file
opened by any way (the Open dialog, a file dropped on the window, the app's command line, the lists themselves) goes to
the top; files opened within the same tick of the clock keep the order they were opened in. The pin at the right of a row pins or unpins it and refreshes the list in place while the menu stays open. Resting the pointer on a name shows its preview picture, path,
version, date and size: the file's modified date and size, the top of the file (for `$ACADVER`) and its end (for the THUMBNAILIMAGE section) are all read
together, once per row and cached, on a worker thread, so a list of large files, or of files on a slow share, shows at once and the details and picture
come when read; a broken preview that Windows Imaging Component cannot decode is logged and skipped so the version, date and size still appear. A file chosen that is no longer on the disk is taken off the list, the command line saying `Cannot find
D:\plans\gone.dxf: it is taken off the recent files.` The list and its pins are kept in the settings file.

The search box keeps spaces as typed (so multi-word phrases such as `draw circle` or `bevel corner` can be typed word by word, trimming only when searching) and lists, below what is typed, first the commands and system variables whose name holds it, as the command
line's AutoComplete orders them, then, under a rule, the commands whose name and description hold every word of it: "bevel
corner" finds CHAMFER (`Bevel the corner of two lines`) and "damaged" finds RECOVER (`Open a damaged drawing and repair
it`), the description being the one Command Aliases and Keys (Options › User Preferences) shows at the right of each command. A command
with no description is found by its name alone; at most 100 rows are listed, and none where no drawing is open. Enter, or
a click, runs the first row or the one clicked, and the menu closes. AUTOCOMPLETEDELAY, AutoCAD 2021's alias of the
variable INPUTSEARCHDELAY, and AUTOCOMPLETEMODE, its alias of -INPUTSEARCHOPTIONS, are typed as in AutoCAD (both checked
in its console).

The search box of the title bar ("Type a keyword or phrase") keeps spaces as typed and lists the same commands under the box as it is typed, by name and description, and Enter or a click starts the first row or the one clicked and empties the box; Esc empties it, and it lists nothing where no drawing is open. It searches the presenter's own commands only: AutoCAD's box also searches help and its community, which are not here. In code `MainViewModel.TitleSearchText`, `TitleSearchResults` and `RunTitleSearchResult`.

### The Manage tab

The Manage tab, between View and Output, has AutoCAD 2021's panels for what the presenter has. **CAD Standards**
holds Layer Translator, Check and Configure, in AutoCAD's order; Check (CHECKSTANDARDS) and Configure (STANDARDS) are parked: their buttons are greyed and the tooltip says the feature is not built yet. AutoCAD's
Action Recorder panel is not here at all: it will not be built. **Customization** has User Interface (CUI) and Edit Aliases
(ALIASEDIT), which both open Options on User Preferences with Command Aliases and Keys, where the aliases and the keys are kept, Tool Palettes
(TOOLPALETTES, see [Tool Palettes](#tool-palettes)), and a small System Variables button under Edit Aliases (SYSVDLG, see
[The System Variables window](#the-system-variables-window)). **Applications** has seven buttons, as the design draws them: Load Manager,
large, which runs APPLOAD and shows Load/Unload Applications, one table where an AutoLISP file or a plugin is loaded, unloaded
and kept for every start (see [AutoLISP](lisp.md#appload)), and is greyed where the window cannot show that dialog
(`ManageRibbonViewModel.CanLoadApplication`); From Share, large (SHAREDOWNLOAD, see [Download from Share](lisp.md#sharedownload)); then three small buttons with text, Load Lisp (LISPLOAD, the Windows Open dialog
for `.lsp` files), Load Plugin (NETLOAD, the Open dialog for a plugin `.dll` or `.csproj`, greyed where no plugin manager is attached, `ManageRibbonViewModel.CanLoadPlugin`) and Load Python (PYLOAD, the Open dialog for the `requirements.txt` of a Python
tool, greyed where Python is not in use, `ManageRibbonViewModel.CanLoadPython`); then Run Script (SCRIPT, which runs inside the command waiting at a prompt that takes no text, as AutoCAD's '_script does: the lines of the file are read at the prompt the command is back at; a SCRIPT inside a script replaces it as AutoCAD's does, the lines of the first that are left not being read, and a chain of more than 100 scripts one calling the next, as a script that calls itself, stops with "Script stopped: more than 100 scripts, one calling the next." — AutoCAD 2021 has no fixed chain limit (measured at 300 chained scripts), and 100 is kept here as a safety guard on the synchronous loop), large, and Copy MCP Config (MCPCONFIG, see [Registering it](mcp.md#registering-it)), large, the one button of the panel that works with no drawing open. **Cleanup** has Purge (PURGE) and Find Non-Purgeable Items, both large (the second starts PURGE with its
window on the named items in use, the view the window's own list calls Find Non-Purgeable Items), then Overkill
(OVERKILL), Audit (AUDIT) and Recover (RECOVER). CUI, ALIASEDIT, APPLOAD, LISPLOAD, SHAREDOWNLOAD and MCPCONFIG are commands of the window, not of
`CadCommandRegistry.CreateDefault()`: APPLOAD says `Load/Unload Applications cannot be shown here.` where the
window has no such dialog, LISPLOAD says `LISPLOAD needs a file dialog, which the window cannot show here.` where it has no Open
dialog, and a `.dll` given with no plugin manager gets `No plugin manager is in use: applications cannot be loaded.` Layer Translator, the first button of CAD Standards, runs LAYTRANS (see the layers guide).

**Variables that programs use.** `USERS1` to `USERS5` hold any words, spaces and all, for as long as the drawing is open,
and are saved in no file: `(setvar "USERS1" "A-101  issued")` reads back the same, `SETVAR` takes a period for an empty
text, and U takes a change back, as AutoCAD 2021. `PICKBOX`, `APERTURE`, `AUTOSNAP`, `CURSORSIZE`, `POLARANG`,
`POLARMODE` and `DYNMODE` are there in a session with no window too (a script run by a program, a test of a plugin), from
AutoCAD's values: PICKBOX 3, APERTURE 10, AUTOSNAP 63, CURSORSIZE 5, POLARANG 90 degrees, POLARMODE 0, DYNMODE 3. In the
app they are the settings of the window. A real variable a program sets is read back as it was set: `HPANG` 0.5 reads 0.5,
and `ANGBASE` 100 reads 100, as AutoCAD 2021, where one typed at SETVAR is kept from nought up to a whole turn.
`CENTEREXE` and `CENTERLTSCALE` are saved to six places (1/3 reads 0.333333 once the drawing is opened again), and
`INSBASE` keeps its Z. `UNITS`, `CHAMFER` and a tool that writes `Database.Angbase` take the place of what a program set.

Six variables, read only, tell a routine of the drawing and the computer. `DBMOD` is 0 while nothing is to be saved, 4 when
only variables of the drawing have changed (`LTSCALE`, the UCS), 3 where a layer's colour was changed or it was turned on
or off, 1 where layers were added or changed otherwise (those put together: a new layer made current reads 5), 5 once
objects, other tables, named views or layer states have been, and U does not take it back, as AutoCAD 2021; its bits for the window and the view (8 and 16) are not kept, so a zoom leaves it. A layer told to be as it is already (ON of a layer that is on, THAW, Unlock, its own colour, linetype or lineweight, LOck or Freeze said again) leaves it 0 and the drawing unmodified, as AutoCAD 2021, a layer of an external reference with no mark of an override; Plot of a plotted layer reads 1. `DWGTITLED` is 0 for a new
drawing not saved yet and 1 once it has a file. `SAVENAME` is the file of the last save since the drawing was opened, with
its folder, and empty before one. `SAVEFILE` is the copy autosave last wrote, empty where it wrote none. `TEMPPREFIX` is the
folder of temporary files, ending with a backslash, and `LOGINNAME` the user's name in Windows.

### The menus and ribbon of a tool's CUIX

A tool written for AutoCAD often brings a partial CUIX, a file of ribbon tabs, pull-down menus and the macros behind them.
CUILOAD (or MENULOAD) reads it and shows both in the ribbon, with no change of the tool. CUIUNLOAD (or MENUUNLOAD) takes it
off. The app has no menu bar, so:

- A file that holds menus alone is one ribbon tab, named after the menu group, after the tabs of plugins and tools. Each
  menu is one drop-down button in its panel **Menus**; submenus open to the right.
- A file that holds ribbon tabs shows them as the tool drew them (panels, rows, sub panels, split and toggle buttons,
  tooltips, the slide-out and the launcher), and one button **Menus** stands last in the first of them, its menus as
  submenus. Contextual tabs are left out.

A line on the command line says what came:

```text
Command: CUILOAD
Customization group STEELWORK loaded: 5 menus, 41 commands. 1 toolbar is not shown.
```

Toolbars, shortcut menus, keys, double click actions, workspaces and the combo boxes and galleries AutoCAD fills itself are
counted there as not shown; a button or menu item whose macro or panel the file does not hold is named after "Left out:".

- **The dialog.** With FILEDIA 1 the commands open Load/Unload Customizations: the groups loaded, **Unload**, and a file
  name with **Browse...** and **Load**. A script, AutoLISP and FILEDIA 0 are asked on the command line
  (`Enter name of customization file to load`, `Enter name of customization group to unload`), as in
  `(command "_.CUILOAD" "D:/Tools/steelwork.cuix")`. A name without a folder is looked for on the support path.
- **Kept.** What CUILOAD brought is loaded again at the next start. A file that is gone says so then, and CUIUNLOAD with its
  name forgets it. A group loaded already is not loaded twice; a newer file of the same group takes its place, and the tab
  shown stays shown. A right click on the tab offers **Unload**.
- **A click** runs the macro as AutoCAD does: `^C^C` ends the command that runs, `\` waits for the user, `;` is Enter,
  `(...)` is AutoLISP, and what follows `$M=` is DIESEL. `*^C^C` at the start repeats: "*^C^C_CIRCLE" draws circle after
  circle until Esc or another command; a macro that asks nothing runs once. A command that is not there says
  `Unknown command`.
- **Pictures.** BMP and PNG of the file (or beside it); in a BMP the grey 192,192,192 is clear, as AutoCAD has it. The
  pictures of AutoCAD's own programs (`RCDATA_...`) are not there: a button shows the first letter of its command.
- **Trust.** A CUIX is trusted as a plugin's `.dll` is: from another folder than a trusted one, SECURELOAD 1 asks first.
- The main customization of AutoCAD (group `ACAD`, as `acad.cuix`) is refused: "It is AutoCAD's own customization;
  OpenCAD2D has its own ribbon." Old `.cui` and `.mnu` files are not read.
- **Bounds.** A file of more than 64 MB, a part of more than 16 MB, of a million elements or nested 128 deep, more than
  20,000 buttons and menu items and a picture of more than 256 pixels are left out, each said in words.

### The System Variables window

SYSVDLG, or System Variables under Edit Aliases on the Manage tab, shows every system variable of the drawing in one window,
as the System Variable Editor of AutoCAD 2021's Express Tools does, but modeless: it stays open beside the drawing and its list
follows the drawing. One window opens; SYSVDLG typed again brings it to the front. It is 900 by 560 and can be made no smaller
than 640 by 400; it opens where it was closed last, its place and size kept in the settings file (`systemVariablesWindow`, beside
the main window's `mainWindow`). A session with no window has the command too, and says `The System Variables window needs the app; SETVAR
works at the command line.`

The list has a row for each variable, sorted by name: **Name**, **Value** as SETVAR shows it (`4133`, `1.0000`, `"WALLS"`,
`0.0000,0.0000,0.0000`, `ON`), **Kind** (Whole number, Real number, Text, Point or On/off), **Kept in**, and a lock for a variable
that can only be read. Kept in says where the value lives: **Drawing** (the header or a table of the file, saved with the drawing
and changed as one undo step: LTSCALE, CLAYER, and the values of the header that are only read, EXTMIN, LIMMIN, TDCREATE),
**App** (the app's settings file, Global settings: PICKBOX, SAVETIME, OSMODE, SECURELOAD, SSMPOLLTIME) and **Not saved** (this session only, which starts
again from its first value: CTAB, HPNAME, CMDECHO). The search box filters as it is typed, the names that hold the text first and
then the descriptions that do, either case: `ltscale` lists CELTSCALE, CENTERLTSCALE, LTSCALE, MSLTSCALE and PSLTSCALE, then the
variables whose description names it, and `EXTM` lists EXTMAX and EXTMIN. The chips All, Drawing, App, Not saved and Read only
filter by where a variable is kept, one at a time, and count what the search leaves in each; a search that matches nothing says
`No variable matches "text".` Ctrl+F goes to the search box, and a letter typed in the list goes there too.

The pane on the right, 292 wide, is for the variable picked: its name, where it is kept, its kind, one line on what it is for, in
OpenCAD2D's own words with lengths in drawing units (LTSCALE: *Scales every linetype in the drawing. At 1 a dash is as long as the
linetype says; at 50 it is fifty times longer, which suits a plot at 1:50.*), the value box with **Set**, the rule the variable
takes (`A whole number from 0 to 32767.`, `A real number above 0.`, `0 or 1.`, `0 or 1, or ON / OFF.`, `A point: x,y.`), and a
note on whether a set is an undo step. For a real number, an angle or a point, the box holds the value at full round-trip precision where the list shows it rounded, as SETVAR
shows it (DIMALTF is listed `0.0394` and held as `0.03937007874015748`, INSBASE `1.2346,2.5000,0.0000` is held as
`1.23456789,2.5,0`, and an angle keeps full precision in the drawing's angle units, to within a unit in its last digit), so that editing one digit, coordinate or part
keeps the rest exact. Set with the box left as it was filled changes nothing and makes no undo step. Enter in the box, or Set, gives the text to the variable's own SETVAR prompt as if it were
typed there, so the rules and the words are SETVAR's: OSMODE 40000 is refused with `Requires an integer between 0 and 32767.`,
shown in red under the box with `OSMODE stays 4133.`, the text left selected and the row unchanged, and Esc puts the value back.
The change is the one SETVAR makes: the reactors of AutoLISP hear it, and every variable AutoCAD 2021 undoes is one undo step named SETVAR (U takes it back and the row follows, and session or app variable steps leave the drawing unmodified as AutoCAD's `DBMOD = 0`; only ERRNO, ANNOAUTOSCALE, CONSTRAINTSOLVEMODE, POLARADDANG and SMALLTEXTBARS are set with no step). Nothing is written to the command line,
and SETVAR does not become the command Enter repeats; the commands of AutoLISP reactors are not told of it (as with `setvar`), though
the variable reactors are, and what a reactor prints goes to the command line. The window takes the text of the box whole: a text
with a space in it (a layer or style name) is one value here, where at the command line a Space ends the name; and a line of
AutoLISP waiting for its closing parenthesis, or a command running, turns Set off. There is no OK and no Cancel: each Set applies at once. A variable that can
only be read has its box greyed, Set off and `Read only: OpenCAD2D works this value out; it cannot be set.`, and its box can
still be selected and copied; while a command runs Set is off and an amber note says `LINE is running. Finish it, or press Esc on
the command line, to set a value here.`

The values are read again when the prompt of the command line changes, when any system variable is set through `SETVAR`, a
typed variable name, AutoLISP `setvar`, or `CadEditor.SetVariable` (raising `CadCommandSession.SystemVariableChanged`, so
app-kept and session-only variables such as `OSMODE`, `DYNMODE`, `ARRAYASSOCIATIVITY`, `REVCLOUDMINARCLENGTH`, and `CMDECHO`
set over Remote or MCP update live too), when a setting of the drawing is changed with no prompt (`IMAGEFRAME`, `XCLIPFRAME`,
`WIPEOUTFRAME`, `FRAME`, and `PDFFRAME` included), after an undo or a redo, when the drawing shown changes (the title,
`System Variables · plan.dxf`, and the list follow it), when a switch of the status bar or a setting changes, and when the
window is activated. A read for a prompt, a variable signal, or a setting waits until the app is idle and is made once however
many of them came before it, so that a routine of a thousand commands is read once and runs as fast with the window open as
with it closed; the others are made at once. A row whose value changed from outside the window, by SETVAR
typed at the command line, F8 or a call over Remote, is lit green for a second; the clock and timer variables, the view centre,
the last point, the drawing's extents and changed flag, and the variables of what runs are never lit, and a value set in the
window is not. With no drawing open the list is empty and the window says `No drawing is open`; it fills in when one opens.
The keys: Up, Down, Page Up, Page Down, Home and End move in the list, also from the search box; Enter on a row or a double
click goes to the value box with its text selected; Enter there sets; Esc puts the value back, then clears the search, then closes
the window; Ctrl+C on a row copies `LTSCALE = 1.0000`. Save All and Read of files of values, initial values, a watched list
(SYSVARMONITOR), a picker for the bits of OSMODE and setting several rows at once are not in this version.

### DesignCenter

ADCENTER (aliases ADC, DC and DCENTER), or a key given ADCENTER in
Options › User Preferences › Command Aliases and Keys shows AutoCAD 2021's DesignCenter as a palette beside the window, left open while the drawings
change; ADCCLOSE closes it. Ctrl+2, as in AutoCAD 2021, is the key given ADCENTER: it shows the palette when it is closed and closes
it when it is open.
The tabs are **Folders** (the desktop, the documents folder and the drives, each folder opened to its folders and its
`.dwg`, `.dws`, `.dwt` and `.dxf` files), **Open Drawings** (the drawings open in the presenter, by title) and **History**
(the drawings DesignCenter showed, latest first, 24 at most, kept for the session). A drawing opens in the tree to the nine
kinds of content AutoCAD lists, **Blocks, Dimstyles, Layers, Layouts, Linetypes, Multileaderstyles, Tablestyles, Textstyles**
and **Xrefs**; the list on the right shows what the row selected holds (the folders and drawings of a folder, the kinds of a
drawing, or the things of a kind), each with a picture where there is one (a block drawn, a drawing's model space) and its
description, and under it the preview and the description of the first row selected. **Load…** shows a file in the tree,
**Back**, **Forward** and **Up** walk the places visited, and the Tree, Preview and Description buttons hide the parts
(turning both Preview and Description off collapses the bottom pane so the list takes its height); Search
and Favorites are greyed.

A double click does the first of the right-click menu's items. A block: **Insert Block** starts INSERT with the block (and
the file it is in, read without opening it) chosen, the insertion point asked on the command line; **Insert Block…** shows the
Blocks palette on that file for the insertion options; **Add Block Definition** copies the definition into the drawing without
placing it. A block of a drawing open and not saved yet has the same three items: INSERT copies the definition into the
drawing itself, once the block is chosen, so that the copy and the reference are one undo step (one **U** takes both back,
as with a saved file), nothing is said about a block added, and a cancelled **Insert Block…** leaves the drawing as it was.
A layer, linetype, text, dimension, multileader or table style, or layout: **Add Layer(s)**, **Load Linetype(s)**,
**Add Textstyle(s)**, **Add Dimstyle(s)**, **Add Multileaderstyle(s)**, **Add Tablestyle(s)** and **Add Layout(s)** copy the
rows selected into the drawing shown as one undo step named ADCENTER, a thing the drawing has by the name kept as it is (the
layer WALL of the drawing keeps its colour whatever the library's WALL has) and a layout of a name it has taking `Layout3-Plan`
as the template command names it; a layer brings its linetype, a dimension style the text style, linetypes and arrowhead
blocks it draws by, a block the layers, styles and blocks its objects use. An external reference: **Attach Xref…** shows the
Attach External Reference dialog on its file. A drawing file: **Open in Application Window**, **Insert as Block…**, **Attach as
Xref…** and **Load into Content Area**. The result is said under the list (`1 layer added, 1 kept as the drawing has them.`).
A row dragged onto the canvas does the same where it is dropped: a block is placed at the drop point (scale 1, no rotation), a
drawing file inserted there as a block, and layers, styles, linetypes and layouts copied in. The content is read from the
files on disk, so a drawing open with unsaved changes is dragged as it was saved; a drawing not saved yet is browsed from its
open state but cannot be dragged. The same is done from code with
[`CadDesignCenterDrawing`](xref:OpenCAD2D.CadDesignCenterDrawing) (`Open`, `Of`, `Items`) and
[`CadDesignCenter.Add`](xref:OpenCAD2D.CadDesignCenter.Add*). A drawing open in the presenter is read as it is when
an item is listed, or copied by a double click or the menu (a drag still reads the saved file): a block redefined since the tab was
filled comes over as redefined, and an undo is followed.

The right-click menu of a drawing file, or of the **Blocks** row of a drawing, adds **Create Tool Palette of Blocks**, and that
of blocks adds **Create Tool Palette**: a tool palette named for the drawing, with a block tool for each block (every block
of the drawing, or those selected) and the drawing as their source, as described under [Tool Palettes](#tool-palettes).

### Where the palettes open

DesignCenter, External References, QuickCalc, the Sheet Set Manager and the Blocks palette open in the middle of the window the
first time, and after that where and as big as each was closed, or left open as the app quit; one left on a monitor that is gone
comes back on the screen. All five are resized by their edges, their lists taking the extra room, down to 680 by 520
(DesignCenter), 400 by 360 (External References), 280 by 360 (QuickCalc), 260 by 420 (Sheet Set Manager) and 400 by 400
(Blocks); on a work area smaller than that a palette is as big as the work area (DesignCenter is 485 high on a 1 366 by 768
screen at 150 %). Esc does not close them. All but QuickCalc also dock, as
[Palettes that float or dock](#palettes-that-float-or-dock) says.

### Tool Palettes

TOOLPALETTES (alias TP), the Tool Palettes button of the Manage tab, or a key given TOOLPALETTES in Options › User Preferences ›
Command Aliases and Keys shows AutoCAD 2021's tool palettes as a window beside the drawing (340 by 640 at the window's right edge, which
can be moved and resized), left open while the drawings change; TOOLPALETTESCLOSE closes it. Ctrl+3, as in AutoCAD 2021, is the key
given TOOLPALETTES: it shows the palettes when they are closed and closes them when they are open. The window floats or
[docks](#palettes-that-float-or-dock) and opens where and as big as it was left. AutoCAD's anchoring, auto-hide and
transparency are not offered, and neither is its CUSTOMIZE dialog for palette groups.

The window has a tab for each palette along its right edge, the name of the one shown over the list, and a **⋯** button that
opens the palette menu. A palette lists **tools**, each a block, a hatch or a command, and the **text** lines and
**separators** that part them. A click runs a tool (a click with Ctrl or Shift only selects it; Enter runs the one selected; with no drawing open it says "Open a drawing first."):

- A **command tool** runs a command line: a command's name or alias, then the answers to its first prompts, parted by
  spaces or semicolons (`CIRCLE 0,0 50` draws the circle at once; leading `_` and `.` prefixes are taken off). A macro
  that starts with `^C^C` (even before an apostrophe, as AutoCAD's `^C^C'_Layer`) or carries no prefix ends any running
  command first before starting (where AutoCAD would type a bare macro into the running prompt, OpenCAD2D intentionally
  treats a macro with no `^C^C` as cancelling). A macro with no leading `^C` that begins with an apostrophe (before or
  after optional `_`/`.` prefixes, such as `'_zoom _w` or `_'zoom _w`) runs transparently inside the running command
  with `>>` prompts when the command is transparent, writes `** That command may not be invoked transparently **` and
  leaves the running command untouched when it is not, and simply runs normally when no command is running. Both kinds
  look alike on the palette (no badge); hovering a command tool shows whether it `"Ends the running command first"`,
  `"Runs inside the running command"` (for transparent commands and system variables), or
  `"Cannot run inside a command; runs only at the Command prompt"` (for an apostrophe macro of a non-transparent
  command), followed by its macro in monospace grey. It is the command typed, so its prompts
  are the command's own.
- A **hatch tool** starts HATCH with the tool's type (pattern, lines of the user's, solid or gradient), pattern, angle, scale,
  spacing and association. HATCH asks the point inside the area as it always does, and the drawing's own hatch settings are put
  back when the command ends.
- A **block tool** starts INSERT with the block, the drawing it comes from, and the scale and rotation of the tool, asking
  the insertion point on the command line (and the scale and rotation where the tool has *Prompt for scale* or *Prompt for
  rotation*), and explodes it where *Explode* is on. A block the drawing has already is placed as it is, the question of
  redefining it never asked; otherwise the block is brought in from the tool's drawing, and a drawing that cannot be found is
  said on the command line.

Each of the three can set the **overrides** of AutoCAD's Tool Properties: a layer, a colour (ByLayer, ByBlock or 1 to 255), a
linetype and a lineweight, each **(Current)** to use the drawing's own. They are the current layer, colour, linetype and
lineweight while the tool's command runs, and the drawing's are put back when it ends, however it ends (Esc included). A layer
the drawing lacks is made, in the undo step of the command; a layer that is frozen, a colour that is not an index or a
linetype that is not loaded is said on the command line and the current one used. A block or hatch tool **dragged** out of the
palette onto the canvas places the block at the drop point (scale and rotation as the tool has them) or hatches the area
there; a command tool is not dropped, as in AutoCAD.

**Making tools.** Select objects of the drawing and drag one of them out of the canvas onto the palette (a press on a selected
object, dragged, with the palettes open and no command running; let go on the drawing it moves the objects, see [Dragging the selection](#dragging-the-selection)). A block reference
becomes a block tool (the block, the drawing's file as its source, the reference's scale), a hatch a hatch tool (its pattern
or fill, angle and scale), and a line, circle, arc, polyline, ellipse, spline, point, text, multiline text, multileader or
dimension a command tool for the command that draws it (`LINE`, `CIRCLE`, `DIMLINEAR` and the like); each takes the object's
layer, colour, linetype and lineweight as its overrides, a true colour being left unset. An object no tool draws is left out
and said on the command line (`2 tools added to Draw. 1 not drawn by any tool.`). Blocks dragged from DesignCenter onto the
palette become block tools of their drawing; a drawing file dropped is one tool that inserts the whole drawing as a block.

**The menus.** Right-click a tool for **Cut**, **Copy**, **Paste**, **Delete**, **Rename…** and **Properties…**: the Tool
Properties dialog, with the name and description, the command line, or the block with its drawing, scale and rotation, or the
hatch's type, pattern, angle and scale, and the overrides (a line of text has only its words). Delete, Ctrl+X, Ctrl+C and
Ctrl+V work on the tools selected, F2 renames one. Right-click the palette, a tab or the **⋯** button for **New Palette…**,
**Rename Palette…**, **Delete Palette** (which asks first), **Add Text…**, **Add Separator**, **Paste**, **View Options…**
(icon only, icon with text or list view; the icon size, 16 to 96 pixels; for the current palette or for all of them),
**Import Palette…**, **Export Palette…** and **Export All Palettes…**. A tool dragged within the palette is moved before the
one it is dropped on.

**The starting palettes.** With no file of its own the window starts with six palettes the presenter makes, from its own icons
and patterns: **Draw** (Line, Polyline, Circle, Arc, Rectangle, Ellipse, Spline, Point), **Modify** (Move, Copy, Rotate,
Scale, Mirror, Offset, Trim, Extend, Fillet, Chamfer, Stretch, Explode, Erase), **Annotation** (Single-line and Multiline Text,
Table, the dimensions Linear, Aligned, Angular, Radius, Diameter, Baseline and Continue, and Multileader), **Hatches** (ANSI31
to ANSI38, a solid fill, a linear gradient and ten materials), **Architectural Hatches** (AR-B816, AR-BRSTD, AR-CONC,
AR-HBONE, AR-PARQ1, AR-RROOF, AR-RSHKE and AR-SAND, at their size in millimetres) and **ISO Hatches** (ACAD_ISO02W100 to
ACAD_ISO15W100). No file, picture or icon of AutoCAD's is used, and its `.atc` files are not read.

Where two copies of the app run, each keeps what the other added: a palette or a tool added or removed in one stays so when
the other writes after it, and of a value both changed the last one written is kept.

**The file.** The palettes are kept in `ToolPalettes.json` beside the settings (`%AppData%\OpenCAD2D\`, the folder
of `MainViewModel.SettingsPath`), written after every change: UTF-8 JSON, two spaces of indent, LF. A file that is missing or does
not read gives the starter palettes, said once in the log; a value that is not valid falls back to its default with a Warn
naming it, and a tool of a kind this version does not know is left out. **Export Palette…** writes the same format (a `.ghtp`
file, one palette or all) and **Import Palette…** reads it, adding the palettes after the last with their names made unique
(`Draw (2)`, `Draw (3)`).

| Member | Meaning |
|---|---|
| `format`, `version`, `active` | `"OpenCAD2D.ToolPalettes"`, `1`, the place of the palette shown, from 0 |
| `palettes[]` | `name`, `view` (`icons`, `iconsAndText` or `list`), `iconSize` (16 to 96), `tools[]` |
| every tool | `kind` (`command`, `block`, `hatch`, `text` or `separator`), `name` (the words of a text), `description` |
| command | `command` (the command line), `icon` (a name of the presenter's icons: `Line`, `Circle`, `Dimension` and the others of the ribbon) |
| block | `file` (the drawing; none for the drawing open), `block`, `scale`, `angle` (degrees), `promptForScale`, `promptForRotation`, `explode` |
| hatch | `hatchType` (`pattern`, `userDefined`, `solid` or `gradient`), `pattern`, `angle` (degrees), `scale`, `spacing`, `gradient` (`GR_LINEAR` and the others), `associative` |
| overrides of a command, block or hatch | `layer`, `color` (`ByLayer`, `ByBlock`, `1` to `255`), `linetype`, `lineWeight` (hundredths of a millimetre; -1 ByLayer, -2 ByBlock, -3 default); a member left out is the drawing's current one |

From code, [`CadToolPalettes`](xref:OpenCAD2D.CadToolPalettes) (`CreateStarter`, `Load`, `Save`, `Add`,
`Rename`, `Remove`, `Move`, `Copy`, `Cut`, `Paste`, `Import`, `Export`, `ToJson`, `TryParse`),
[`CadToolPalette`](xref:OpenCAD2D.CadToolPalette), [`CadTool`](xref:OpenCAD2D.CadTool)
(`ForCommand`, `ForBlock`, `ForHatch`, `ForText`, `ForSeparator`, `FromObject`) and
[`CadCommandSession.StartTool`](xref:OpenCAD2D.CadCommandSession.StartTool*) do the same without the window.

### The Parametric tab

The Parametric tab, between Annotate and View, has three panels, laid out as AutoCAD 2021's (see [The ribbon
](#the-ribbon)). **Geometric** has Auto Constrain (AUTOCONSTRAIN), the twelve constraints as tiles in
three rows of four (Coincident, Collinear, Concentric, Fix; Parallel, Perpendicular, Horizontal, Vertical; Tangent, Smooth,
Symmetric, Equal), then Show/Hide (CONSTRAINTBAR), Show All and Hide All of the constraint bars, and a launcher that opens
Constraint Settings on its Geometric tab. **Dimensional** has the Linear split (Linear, Horizontal and Vertical: DCLINEAR,
DCHORIZONTAL, DCVERTICAL), Aligned (DCALIGNED), the tiles Radius, Diameter, Angular and Convert (DCCONVERT), then Show/Hide, Show All
and Hide All of the dynamic constraints (DCDISPLAY), a launcher that opens Constraint Settings on its Dimensional tab and, under
its title Dimensional ▾, the two constraint modes. **Manage** has Delete Constraints (DELCONSTRAINT) and Parameters Manager
(PARAMETERS; pressing it again while the palette is open runs PARAMETERSCLOSE, and `MainViewModel.IsParametersShown` tracks
whether it is shown, also when the palette is closed with its own Close button); Constraint Settings is no longer a button, the two launchers replace it. A button runs its command as a button of
Home does; Show All and Hide All of Geometric work on the bars of the working space directly. The constraint bars are drawn by the canvas beside each constrained object shown
(`CadCanvas`), a right click on an icon opening Delete, Hide and Hide All. The Constraint Settings dialog
(`ConstraintSettingsViewModel`) and the Parameters Manager palette (`ParametersPaletteViewModel`, which follows the document
shown) are shown through functions the workspace sets, as the other dialogs are; the screenshot mode shows them with
`--dialog constraints[:0|1|2]` and `--dialog parameters`, and the tab with `--tab Parametric`. The commands behind it are in
[Parametric constraints](editing.md#parametric-constraints).

### Python in the window

Python is a way to write commands: a tool, a folder with a `requirements.txt`, loads from the Pythons folder at start, from
APPLOAD, PYLOAD, the Python Startup Suite and by dropping it on the window, and PYRUN runs a lone `.py` once. Python does not run
inside the app: each tool runs in a `python.exe` of its own, with a venv of its own, started at its first command (0.37 s for
that command, 16 ms for the next; a venv is made in 75 to 98 ms, and the base of each Python version, 1.7 s, once). There is no
console, and a tool that asks the user asks on the command line, as a command does. A host that embeds the presenter in a
program of its own gets no Python unless it sets `CadAppHost.EnablePython`, which OpenCAD2D itself does. Where no Python can be found the command line says what to install or set, and nothing else changes. The Python
used is set in Options › Files › **Python**. [Python commands and tools](python.md) has the rest: finding
Python, the tool folder and its `plugin.json`, the venv of each tool, `@command`, the prompts, the `Drawing` API, the undo step, Esc
and the errors.

### The start screen

The Start tab (and the canvas with no drawing open) shows, at the left, the name of the app, **New** (Ctrl+N, QNEW) with a
▾ beside it that lists the templates of the template folder, QNEW's own ticked, and **Browse templates…** (NEW with Select
Template, Ctrl+Shift+N). The menu opens at once: where the folder is not read within 200 ms (a slow share; one that is gone
takes Windows some 20 s), it shows what was read last and "Reading the template folder…", and the list comes into the open
menu when the folder has answered; clicking again starts no second read. The dialogs that look into a folder on a share or a
network drive (Select Template, the plot style lists and the Plot Styles folder, STYLE's fonts, the hatch patterns,
DesignCenter and its History, the tool palettes and the file dialogs) wait half a second for its server and show nothing of
the folder while it does not answer; Select Template and the Plot Styles folder say so. A server that has answered before is
waited for half a second longer than it took then, 3 s at most. The Sheet Set Manager keeps its tree as it is while the
share of the set does not answer. Then **Open…** (Ctrl+O) and **Open a Sheet Set…** (OPENSHEETSET). At the right are the Recent
Documents with the same files and pins as the application menu, under Pinned and Recent: a search of names and folders
(Esc empties it), the sorts **By date opened**, **By name** and **By size** (the pinned ones stay first; the sort is kept
in the settings), and the two views, a list and large pictures. The picture of a drawing is the preview its file keeps; a file of 5 MB at most that
keeps none is drawn, two at a time. All of it is read off the window's thread, so a file on a share that is gone holds
nothing up; a larger file that keeps no preview, one that is gone and one that cannot be read show a page sign. Past the
first 16, rows and pictures come a few at a time. As many
pictures stand in a row as are 200 pixels wide or more (four in 811). Tab goes through New, ▾, Open, Open a Sheet Set, the
search, the sort, the views and the drawings; Enter opens one and P pins it. The right part scrolls and the left stays; on
a canvas under 260 pixels high the line under the name goes and the whole scrolls. Matching AutoCAD's Start tab, the Properties panel and the status bar's
cursor coordinates are hidden while no drawing is open (and View › Palettes › Properties, Ctrl+1 and typed `PROPERTIES` /
`PROPERTIESCLOSE` are off there); when a drawing opens, Properties returns in the state it was last left in. OpenCAD2D, which has no extension, offers New ·
Ctrl+N (QNEW) and its templates, and says "Ctrl+O opens a drawing, Ctrl+N starts a new drawing." on the command line. While drawings are open behind the
Start tab, a command or variable typed there is refused with "The Start tab takes no commands: click a drawing's tab, or
type NEW or OPEN." (NEW, OPEN, QUIT and the window's other commands still run). An extension may offer a new
document of its own, a `CadNewDocumentOffer` (its menu name, button text, tooltip, start-screen line, welcome line and what
running it does) returned by `CadWorkspaceExtension.NewDocumentOffer`: the start screen then adds its button and calls NEW
"Blank drawing", the New entry of the application menu lists it, and Ctrl+N runs it. A host that makes model drawings offers "New
drawing from a model… · Ctrl+N" this way. The window tells the two apart by `MainViewModel.NewDocumentOffer` (`HasNewDocumentOffer`).

### A panel of an extension beside the DRAWINGS list

An extension may add a panel of its own between the DRAWINGS list and the canvas: it sets
`CadWorkspaceExtension.SidePanelContent` (a WPF element, or a view model the window has a template for) and overrides
`SidePanelHeader` for the title above it. The window shows the panel of the first extension that has content
(`MainViewModel.SidePanelExtension`, `IsSidePanelShown`), 320 pixels wide, with an edge the user drags to change the width
(160 to 1 200 pixels); `IsSidePanelVisible` hides and shows it. An app with no such extension looks as it always did: the
[DRAWINGS list](#the-drawings-list) is 288 pixels wide where it is shown, and the canvas starts at 288 then, at 0 while it is closed.

### What an extension adds to the menu, Properties and the DRAWINGS header

Three more seams let an extension's own objects be edited as the presenter's are, with no window of its own. Each is a
member of `CadWorkspaceExtension` that adds nothing until it is overridden.

- **The right-click menu.** `CanvasMenuItems(document, handles)` returns `CadExtensionMenuItem`s for the objects selected:
  `new CadExtensionMenuItem("Fit to sheet", () => Fit())`, a grey one with `isEnabled: false`, a ticked one with
  `isChecked: true`, a submenu with `new CadExtensionMenuItem("Change representation", items)`, and
  `CadExtensionMenuItem.Separator()`. The items are first in the Edit menu, before the presenter's own, drawn in the presenter's
  menu style, and asked each time the menu opens with objects selected and no command running; with nothing selected, the
  Default menu is the presenter's alone. A group of bars picked, with an extension that adds "Properties..." and "Select in
  model", gives a menu that begins with those two, a separator, and goes on with Clipboard, Isolate, Erase and the rest.
- **Rows of Properties that can be changed.** A row made as `new CadPropertyRow("Scale", "1:50", text => Change(text))` is a
  box typed into, one made with the list of its choices as a third argument a drop-down, and
  `CadPropertyRow.Check("Hidden lines", true, text => Change(text))` a check box, whose setter is given "Yes" or "No". The
  palette calls the setter on Enter, on leaving the box and on a choice, as for its own rows. The setter returns null where it
  made the change, and the rows are read again; it returns the words of its refusal otherwise, which are written on the command
  line while the row goes back to its value. A setter that throws is a refusal in the exception's words and a Warn in the log.
  A setter whose action makes the extension ask for its rows again (`RefreshFromExtensions`) has the rows read once, when the
  setter is done. An extension whose `CanvasMenuItems` or `DescribeSelection` throws is passed over for that call, with a
  Warn in the log; the presenter's own items and rows, and the other extensions', are shown.
  A row made as before, with `isReadOnly`, or a check made with a null setter, is only read.
- **A button in the header of DRAWINGS.** `FileListButtons` returns `CadExtensionButton`s, each an icon (a path drawn as the
  presenter's own icons are, 2 wide on a square of 24: `Geometry.Parse("M20 11a8 8 0 1 0-2.3 5.7M20 5v6h-6")` is the refresh),
  a tooltip and an action. They stand left of the presenter's Refresh and Open, and are read as the extension is added.

A command plugin loaded at run time reaches the same places without these seams, which take WPF types: it describes its
ribbon tabs, Properties rows, DRAWINGS buttons and items, canvas items and object snaps with the types of
`OpenCAD2D.Plugins`, and the window draws them, as [command plugins](plugins.md#what-a-plugin-adds-to-the-window)
describes. A plugin's Properties provider is asked after the extensions, its canvas items come after theirs, and its
DRAWINGS buttons stand first in the header.

### The contextual tabs and the owner contract

The Hatch Editor, Image, PDF Underlay and Array tabs open for the objects selected only where their [owner](owners.md) lets
them be edited as what they are: an object with no owner, or whose owner answers `Free` or `Edit`. A hatch, an image, a PDF
underlay or an array whose owner answers `MoveOnly` or `ReadOnly`, as the cut circles of a group of bars drawn as hatches do,
opens no tab, and one that no owner is registered for, being `ReadOnly` as well, opens none. Two hatches selected, one free and
one the owner only lets move, open the Hatch Editor over the free one.

### Where the keyboard goes

As in AutoCAD, a letter typed with the canvas holding the keyboard goes to the command line, so a command can be typed with no
click on the canvas first. The canvas takes the keyboard when a drawing is made (NEW), opened or switched to (a tab or a row of
DRAWINGS), from whatever held it last, a button or the list of drawings; it does not take it from a box the user is typing in
(the command line, a value of Properties, a combo box, the in-place editor of MTEXT, TEXT and table cells). It also takes it when the window is activated again, after a dialog
closes or the user comes back from another program, and when the application menu closes, but only where nothing holds the keyboard,
so a box left half typed is left as it was. Where the keyboard has left the window for a moment but the window still remembers a
box typed in as its focused one (the command line, say), that box keeps it and the canvas does not take it, unless the box is hidden
(the command line after COMMANDLINEHIDE) or disabled and so could not take it back. With no drawing open
(the start screen) nothing is taken.

A workspace hosted in another program's window, with no window of its own around it (as in Tekla Structures), is more careful,
as the keyboard may be in that program's own controls, which WPF knows nothing of: it takes the keyboard only when a drawing is
made, opened or switched to, and only where the keyboard is already in the workspace, or is nowhere and the workspace remembers
one of its elements as focused. Activating the window and closing the application menu take nothing there.

A button, a toggle or a tab of the ribbon and a toggle of the status bar never takes the keyboard (the buttons of dialogs and of the quick access toolbar
do, as any button does): click ORTHO and press Space, and the last command repeats as AutoCAD's does, where Space used to flip ORTHO back. A
combo box of the ribbon (the layer, colour, linetype and lineweight boxes) gives the keyboard back to the canvas once its list closes
or Esc is pressed in it, unless the keyboard has gone to another box meanwhile (the command line, a value of Properties) or the Text
Editor tab is up, so that the letters typed next reach the command line and are no longer taken by the combo as a search of its list.

### Monitors of different scales

The app is aware of each monitor's own scale (PerMonitorV2): a window carried to a monitor at another scale is drawn
sharp, not stretched, and the drawing keeps showing the same part. A maximised window keeps its workspace inside the
screen by the width of its resize border, 8 units at 96 dots per inch.

### Where the window opens

The main window opens where it was closed: its size and place, and whether it was maximised. It is kept in the settings file
as `mainWindow` when the window closes, a close the user cancels at the
question about unsaved drawings keeping nothing. Every automatic settings save — closing the window (`mainWindow`), the
one-minute `SaveCommandUse` timer, `SettingsChanged` (variables, toggles, recent files, preferences), "Do not show again"
choices (including Missing SHX), and clicking Apply or OK in Options — now read-modify-writes only the keys that changed since
this copy last loaded or saved under an exclusive file lock (`settings.json.lock`, deleted on close; in a folder where files
may be changed but none created, it falls back after a short retry to a path-keyed named mutex
`Local\OpenCAD2D.Settings.<SHA-256>` so saves still serialize and write over the file via `CadSettingsFile.Replacing`),
merging `commandUses` counts additively so settings saved by another running copy of OpenCAD2D (or a hand edit made while
the app runs) are preserved per key. A list is merged entry by entry: an entry this copy added or changed is written, one it
removed goes, and the entries the file holds besides stay (the workspaces, ETRANSMIT setups and content types by their name,
plugin settings by plugin and setting, plugin snaps by keyword, corrections by the two words, files always loaded by their
path (so that one forgotten goes whichever version of it was approved, and of two approvals the later save wins),
`TRUSTEDPATHS` folder by folder, the folder, startup, status bar and palette lists by the entry, upper and lower case the
same). Two entries of TRUSTEDPATHS are one folder where they name it once their `%VARIABLES%` are expanded, `/` is read as
`\` and a `\` at the end is set aside (`%USERPROFILE%/Lisp` and the same folder written out); `D:\Lisp\...`, which trusts the
folders below too, is another entry than `D:\Lisp`. The text kept is the one written. A column width DesignCenter gave and the width it widened it from are written together. A settings file
that does not read at start, such as one half written, is read again for a moment; where it still does not, it is copied
aside under another name, the defaults are used and the command line says which copy to look at. Recent Commands, the recent sheet sets
and the custom image sizes keep the newest first: what this copy used since its last save goes to the top, and each list is
cut to its usual length. A command or sheet set used again that was already this copy's newest is not moved in the file.
Recent files are merged by path and ordered by the date opened, the pinned ones first in the order they were pinned; a file
taken off the list by hand in one copy goes, even where another opened or pinned it since, one that only dropped out of a
copy's full list stays while the file has room, and one pinned in one copy stays pinned when another opens it. Where two
copies change the same value or the same entry, the one that saves last wins. A copy does not read what the others saved
while it runs: it shows it from its next start. Options' Apply and OK also diff the dialog's values against what it opened with
(or last applied) and overlay only the keys the dialog changed onto the live window settings, so palette bounds, status bar
items, toggles and records changed by another path while the dialog is open are kept immediately without waiting for a
restart. The lock runs on the UI thread for `SettingsChanged`, DYN/OSNAP
toggles and dialog saves, waiting up to 3 seconds while another copy holds it before throwing (and throwing on access denied
to an existing `.lock` rather than writing without a lock), in which case callers log the error; that save is skipped, and
the change goes out with the next save that succeeds. Where there is no file yet or where the file does not read
(cut off, a hand edit left it broken), the settings in use are written. The rectangle is the one the window has when not maximised, so a window
closed maximised comes back maximised and, restored, to its old size; it is in pixels of the whole screen (all monitors side by
side, so a monitor left of the main one has negative values), with the system scale it stood at (1 at 96 dpi, 1.5 at 144: the app is system-DPI aware, so the one
scale holds on every monitor), which keeps its size the same in device-independent units where the Windows scale has changed since. A file with no `mainWindow`, or one
that does not read (a width of 0, a value missing), gives no placement: the window then opens as it does at the first start, maximised
on the main monitor, and with the rectangle it goes back to when restored (1 600 by 960, cut to the work area) centred in the work
area, so that its title bar is never above the top of a small or a scaled screen: on a 1 920 by 1 080 laptop at 150 % (a work area
of 1 280 by 693) the restored window is 1 280 by 693, where a window of 1 600 by 960 centred on the screen stood at left -160 and
top -134. The window is never smaller than 960 by 600, so on a work area lower than 600 (582 on 1 366 by 768 at 125 %) the restored
window is 18 too high and its bottom reaches under the taskbar; maximised it fits.

The saved rectangle is fitted to the monitors there are now. The monitor is the one the window covers most (the main one where two
cover it equally); a window that shows less than 100 pixels across or down on any monitor, as after a monitor is unplugged or the
resolution lowered, is taken as off the screen and opens centred on the main monitor's work area (the screen less the taskbar).
Otherwise the window is pushed inside its monitor's work area and cut to it where it is larger, and never made smaller than its
least size, 960 by 600. A window closed while minimised is kept as it was before (maximised or not) and the app never
starts minimised.

### Docking and sizing the panels

DRAWINGS is docked left or right of the canvas. Dragging its title shows, past 8 pixels, a band on
the side it would dock on: the left half of the window docks it left, the right half right. An extension's panel goes with
DRAWINGS, on its canvas side. Dragging a panel's inner edge makes it wider or narrower: DRAWINGS and PROPERTIES 180 to 600
pixels, an extension's panel 160 to 1 200, none growing past what leaves the canvas 400. Both are kept in the settings file
(`GlobalSettings.FileListWidth`, `PropertiesWidth`, `SidePanelWidth`, `FileListOnRight`, `PropertiesOnLeft`) when the panel
is let go, so the window opens with the panels where they were left; Reset on the Profiles tab of Options, once applied,
puts DRAWINGS back left at 288, PROPERTIES right at 312 and an extension's panel at 320.

An extension that keeps its own record of a drawing's file overrides `DocumentSaved(document, path)`: it is called after every
save that reaches the file (Save, Save As, QSAVE, Ctrl+S, Save All) with the document and the file's full path, so that
a host can stamp its record of the drawing with the time of the save. It is not called for a save that failed or was refused.

`MainViewModel.Reload(path)` opens an open document again from its file, in the same row of the list, for a host that rewrote
the file while it is open. The extensions are told the old document is closed and the new one opened; the view of each space
the user zoomed or panned and the space that was current are kept, a view still fitted to the drawing is fitted to the new one,
and the undo history and selection are gone with the old document. A document with changes not saved is kept as it is and the
command line says so, unless `discardChanges` is true; a file that cannot be read leaves the old document as it was.

A host that keeps its drawings in a folder calls `MainViewModel.ShowFolder(folder)`: the DXF and DWG files of the folder
become rows of the DRAWINGS list with none opened, and a file deleted since is taken off. While the list is closed the folder is only remembered, and listed when the list is shown (a host that wants the rows at once sets `IsFileListShown`). To name such a file before it is
opened, an extension overrides `DescribeFile(path)` as well as `DescribeFile(document)`; the list asks the second for an open
file first. It is asked often, so it answers from memory, and the host calls `RefreshFromExtensions()` when what it would say
changed. A row no extension names says what the file is: "DWG · 392 entities · 1 layout" for a `.dwg`, "DXF · …" for a
`.dxf`, under a folder headed "· DWG", "· DXF" or "· DWG/DXF".

### Palettes that float or dock

As in AutoCAD 2021, PROPERTIES, Tool Palettes, DesignCenter, External References, the Sheet Set Manager and the Blocks
palette float or dock left or right of the canvas. QuickCalc only floats, and the Layer Properties Manager keeps a column
and a menu of its own. At first Properties is docked on the right and the other five float.

- **The menu** (≡ in the title, or a right click on the title) has Allow Docking, Dock Left, Dock Right, Float and Close,
  and, while the palette floats, Move and Size above them.
- **Dragging the title** to within 40 pixels of the left or right edge of the drawing area docks the palette there; a band
  shows the room it will take. Let go anywhere else, with Ctrl held or with Allow Docking off, it floats.
- **A double click** on the title floats a docked palette, and docks a floating one at the side it had last.

A docked palette has its name in a row at the top. A floating one has a strip 22 wide with the name upright, on the side
of the nearer edge of the drawing. Two or more palettes at one side are stacked, the latest at the bottom, and the
bar between two of them drags; none becomes less than 120 high, so a palette for which a side has no more room floats (and
docks again when the window is tall enough, if it was saved as docked). The edge toward the drawing drags the width of the
column, 180 to 600: the column on the side of Properties has the width of Properties, the other one its own, 312 at first.
A floating palette dropped near the middle of the drawing has its strip on the side of the middle the pointer is, under the
pointer, until it is moved again.
A palette that floats wider is narrowed to the column, but docking DesignCenter makes its column 500 wide, or as near to
that as leaves the drawing 400: in less its list of contents has no room. When DesignCenter leaves the column (it floats,
goes to the other side or is closed) the column has the width it had before again, unless you have resized it since. A width
you give a column with DesignCenter in it is kept: DesignCenter does not widen that column again.

**Palettes of tools.** A tool of OpenCAD2D.Mgd adds palettes of its own (`PaletteSet`), which float or dock as the app's
do, with the same menu, title and double click. From the second palette of a set on, their names stand as tabs along its right
edge. The close cross hides the set until the tool shows it again. A set with a Guid opens where it was left and is part of a
saved workspace; where the tool gave it a command, the command is run at the next start if the set was left open. A box or a
list typed in, of WPF or of Windows Forms, keeps its keys; once a button of the palette has drawn or asked for a point, the
keys are the drawing's again, unless the tool keeps them in the palette (`KeepFocus`). A password box or a cell of a grid keeps
its keys too. A tool may let you drag something from its palette and drop it on the drawing, where the tool places it.

A floating palette does not take the keyboard when it opens, and letters typed after a click in it go to the command line
unless a box or a list of choices of the palette is being typed in. Ctrl+1, PROPERTIES, PROPERTIESCLOSE, a double click on
an object and the toggles of the ribbon act on a palette docked or floating. HIDEPALETTES hides all six, docked and floating,
and QuickCalc and the Layer Properties Manager with them, and SHOWPALETTES shows again those it hid; a second HIDEPALETTES
hides what was opened since. A toggle of a palette HIDEPALETTES hid (Ctrl+3, the ribbon's buttons) shows that one and
leaves the others hidden. CLEANSCREENON hides only the docked ones, those floating for lack of room among
them, and CLEANSCREENOFF shows them again; a toggle of one of them under CLEANSCREENON shows it, as after HIDEPALETTES.

Whether each floats or on which side it is docked, its place and size, its share of the height and Allow Docking are kept in
the settings file, and a place on a monitor that is gone comes back on the screen. A settings file of an older version gives
the arrangement above.

### Workspaces

A workspace is the arrangement of the window kept under a name, as AutoCAD 2021's Workspace Switching has it. It keeps:

- whether the ribbon, Properties, the Drawings list and the command line are shown;
- where the command line is (docked at the top or the bottom, or floating) and how wide it floats;
- each of the [palettes that float or dock](#palettes-that-float-or-dock) and the Layer Properties Manager: open or
  closed, floating or docked, at which side, its order, share, place, size and column widths;
- the controls the status bar shows.

It keeps nothing of the drawing, and no option, colour, shortcut key or number of command-line lines. QuickCalc, the
Parameters Manager, the block authoring palette and the palettes of plugins are not part of one, and a switch leaves them
as they are; a tool's palette set of OpenCAD2D.Mgd that has a Guid is part of one.

**Drafting & Annotation** is the window as first installed. It is always in the list and cannot be renamed or deleted;
saving over it is allowed, and Reset in Workspace Settings puts it back.

The **gear** on the status bar, between the annotation scale and Isolate Objects, opens a menu: the workspaces with the
current one ticked, Save Current As..., Workspace Settings..., Customize... (the Shortcuts page of the app) and Display
Workspace Label, which writes the name of the current workspace beside the gear. The gear can be left out in
Customization.

| Command | What it does |
|---|---|
| WORKSPACE | `Enter workspace option [setCurrent/SAveas/Edit/Rename/Delete/SEttings/?] <setCurrent>:`; `?` lists the names |
| WSSAVE | opens Save Workspace; a name picked from its list replaces that workspace |
| -WSSAVE | `Save Workspace as <...>:` at the command line, asking before it replaces a name |
| WSSETTINGS | opens Workspace Settings: My Workspace (the one WORKSPACE offers first), which workspaces the menu lists and in what order (the one in use always shows), Rename, Delete, and whether changes are saved on a switch |

| Variable | Value |
|---|---|
| `WSCURRENT` | the name of the current workspace; setting it switches to it, and an unknown name is refused |
| `WSAUTOSAVE` | 0 or 1: with 1, the current workspace follows each change of the arrangement |
| `RIBBONSTATE` | read only: 1 while the ribbon is shown, else 0 |
| `WORKSPACELABEL` | 0 or 1: Display Workspace Label |
| `MENUBAR` | 0 or 1, kept; the app has no menu bar |

With `WSAUTOSAVE` 0, moving a palette changes the window but not the workspace, and picking the workspace again brings
back what it keeps. The window still opens as it was left.

A switch happens at once: a running command goes on and the drawing is not touched. The gear leaves undo as it is. A
command typed (WORKSPACE, -WSSAVE, or a variable set with SETVAR) is a step that U names, as RIBBONCLOSE is, and REDO
has nothing left after it.

Under Clean Screen and HIDEPALETTES they stay on, and what they give back is the new workspace's; a palette that waited
for a drawing opens as hidden as the others. WSSAVE there keeps the arrangement as it was before them, with the place of
each floating palette that is hidden. With no drawing open the palettes wait and open when one is shown.

A palette whose place is on no screen comes back on one. With `WSAUTOSAVE` 1 the workspace then keeps the new place: one
made for two monitors and used on a laptop loses the places on the second. The panel of a
plugin stands beside the Drawings list; a workspace keeps its width.

A name that cannot be used is said under the box of Save Workspace and of Rename, in the words of the command line.

With more than one app running, an app writes only what it changed, and the list of workspaces is merged name by name,
upper and lower case the same: a workspace saved, changed or deleted in one app is so in the file, and those another app
saved stay. Where two apps change the same workspace, or one deletes what another changes, the one that saves last wins
for that workspace alone. An app does not read the others' workspaces again while it runs: its menu lists them at its
next start, and saving one of the same name before that replaces it without asking. A workspace saved again with nothing
changed since this app last read or saved it is not written again. Import... on the Profiles tab of
Options keeps the workspaces of the machine it is read on.

A script, AutoLISP, Remote and MCP get no dialog: there WSSAVE asks at the command line, WSSETTINGS and Edit say what to
use instead.

### Open drawings only

A button in the header of DRAWINGS, 20 by 20 pixels and left of Open (the buttons an extension adds stand left of it), turns
the list between two views. On, which is how the window starts, the button is pressed (a blue tile behind a light icon) and the list shows only the drawings open in the app, each
once, under the header of its folder: the folders in the order their first drawing was opened, the drawings of a folder in the
order they were opened, and a drawing never saved under a last header, "Not saved". Off, the list shows every DWG and DXF file of the folders it knows. Every row of the on view is open, so every row has the
cross that closes it, and the drawing in front is the selected row; the blue dot keeps its meaning of changes not saved. A drawing saved to another folder moves to that folder's header
at once, as one opened or closed joins or leaves the list at once. The chips count these rows only: with a DWG and a DXF open
and two files beside them in the folder, "All 2" and "DWG/DXF 2" rather than "All 4"; where every open drawing is of one kind
the chip names it ("DWG 2"). Search, a double click, the right-click menu and the items of plugins work as in the full list.
The Refresh button looks in the folders in the full view only; in this one it does nothing, and the full view shows what it showed
before until Refresh is pressed (`MainViewModel.Refresh()` from code looks in the folders in either view). A drawing that has a file name but no file on disk yet sits under "Not saved". Save As to another folder (or another name) leaves the row of the file the drawing came from in the full view, closed, as the file is still on the disk. A file is told from another by its path as the drawing keeps it, so the same file opened through two spellings of its path (a UNC path and a mapped drive) shows twice. The tooltip of the button says what a click does now: "Show open drawings only", or "Show
every file of the folder". The choice is kept in the settings file (`GlobalSettings.DrawingsShowOpenOnly`, `drawingsShowOpenOnly`
under `panels`), so the list opens as it was left; a settings file with no value for it reads as on, one that stores false keeps it off, and Reset on the Profiles tab of Options, once applied, turns it on.
`MainViewModel.DrawingsShowOpenOnly` sets it from code.

## The apps

The standalone app is net8.0-windows:

| App | What it is | Use it to |
|---|---|---|
| OpenCAD2D, `OpenCAD2D.exe` | the presenter alone: `OpenCAD2D` and its controls, no model drawing | open, edit and plot DXF drawings in place of AutoCAD; the program to associate with `.dxf` files |

```
OpenCAD2D.exe plan.dxf
```

opens the window on a drawing, as double-clicking a file associated with the app does. The app reads the global settings from
the user's file and loads the command plugins of the `Plugins` folder beside the app and of the startup list: OpenCAD2D keeps the startup list in
`%AppData%\OpenCAD2D`; the app gets its plugins from its own folder. The title bar and the start screen carry the app's name.

The app starts through `CadAppHost` of `OpenCAD2D.Wpf`, and its window is `CadAppWindow`. A host that makes model
drawings derives from `CadAppHost` to add its parts: the host's protected members take its options off the command line, put
the model drawing into the view model, make a drawing before the file is opened, draw its dialogs and select what its
options name. A host of its own does the same.

`CadAppHost.Run` turns on, for the whole process, the way Windows draws the words a reader selects in a text box (the .NET
switch `Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering` set to false, which WPF reads when the
first text box is made, so `Run` sets it first). A workspace hosted without `CadAppHost.Run`, as in Tekla Structures, may
set the same switch with `AppContext.SetSwitch` before it makes its first text box; the presenter has no call of its own for
it. Where the switch stays as it is, the selection is drawn WPF's classic way, a translucent blue over the words, and the words
still read in the command line's history and in the text window.

### The start-up window

OpenCAD2D.exe shows a start-up window as soon as it starts, as AutoCAD does: 600 by 340 device-independent units with no frame, the mark and the
name of the app, "Free 2D CAD for Windows", its version (`Version 8.0.0`, from the exe), the step the start is at, the copyright
and a thin bar. It is drawn on a thread of its own, so it paints while the main thread builds the window, and it is centred on
the monitor the main window opens on (the one it was closed on, see [Where the window opens](#where-the-window-opens); the middle
of the screen where no place is kept). It is not topmost, not on the taskbar and does not move, as AutoCAD's does not. It closes,
with no fade, when the main window has drawn its content for the first time. A start that hands its file to an
OpenCAD2D that is already running shows none. It also closes as soon as a question of the start is shown (the plugin outside the trusted
folders, or the NuGet packages a C# plugin asks to download), as it is on a thread of its own and would stay over the question, which has
no taskbar button to find it by; the steps that follow are then not shown. Python's pip question does not come at the start, it
comes with the first run of a tool.

The steps come in the order `CadAppHost.Run` does them, each with its place on the bar, which never goes back and moves by no
timer:

| Step | Bar |
|---|---|
| Starting OpenCAD2D… | 0 % |
| Building the ribbon and palettes… | 5 % |
| Reading settings… | 40 % |
| Loading plugins… | 50 % |
| Loading DrawRandom… (a line for each plugin, by the name of its file or folder) | 50 % |
| Preparing Python… (not where `EnablePython` is false) | 75 % |
| Opening plan.dxf… (only with a drawing on the command line; the file name, not the path) | 80 % |
| Starting Remote… (only where Options › OpenCAD2D › Other programs allows Remote) | 85 % |
| Opening the window… | 95 % |

A step the start skips is not shown and the bar goes on to the next. The fonts, the LISP files and the Python tools load after the
window is shown and are not steps. There is no start-up window for `--screenshot`, `--register` or `--unregister`, none in a
test, and none for a presenter hosted in another program: `CadAppHost` reports the steps through
`CadAppHost.StartProgress`, an `Action<CadStartStep>` that is null unless the app sets it, and `Program.Main` of OpenCAD2D gives it
the `Report` of its start-up window. The first step is "Starting " and the host's `AppName`. A host of its own that wants a window of its own for the start takes the same callback.

### The icon and the file association

OpenCAD2D has an icon of its own at 16, 24, 32, 48 and 256 pixels: on a white rounded tile, a blue O holds a C, and the
C holds the letters AD, so it reads O, C, AD. Below 24 pixels the letters are left out and the O and the C stay. The exe
carries it, and the window shows it on the taskbar and in Alt+Tab (`CadAppHost.WindowIcon`). A drawing file associated
with the app shows the same tile with its top right corner folded over like a page, the mark on it a little smaller; it is
square, so the mark stays large in Explorer at 16 pixels. Both are written from their vector drawing by
`src/OpenCAD2D.App/Icons/make-icons.ps1` into `app.ico` and `drawing-file.ico`; the second is copied beside the exe.

```
OpenCAD2D.exe --register
OpenCAD2D.exe --unregister
```

`--register` associates .dxf and .dwg files with the app for the user alone, under `HKEY_CURRENT_USER\Software\Classes`, so
no administrator is asked for:

| Key | Value |
|---|---|
| `OpenCAD2D.Drawing` | `Drawing (OpenCAD2D)`, the type Explorer shows |
| `OpenCAD2D.Drawing\DefaultIcon` | `drawing-file.ico` beside the exe (the exe's own icon where the file is missing) |
| `OpenCAD2D.Drawing\shell\open\command` | `"…\OpenCAD2D.exe" "%1"` |
| `.dxf\OpenWithProgids`, `.dwg\OpenWithProgids` | `OpenCAD2D.Drawing`, so the app is in the Open with list |
| `.dxf`, `.dwg` | `OpenCAD2D.Drawing`, only where no program has the extension |

An extension another program has (AutoCAD's `.dwg`, say) is left to it, and the app is one choice of Open with; Windows keeps
the choice "Always use this app" itself. It writes one line, `.dxf and .dwg files open with OpenCAD2D: …`, and
exits with 0, or with 1 and the reason where the registry refuses. `--unregister` takes out the ProgID and its Open with
entries, and the default of an extension only where it is the app's, and only when the ProgID's Open command names this
exe (one an OpenCAD2D in another folder registered is left, with a line saying so; after moving or deleting an install, run
`--register` then `--unregister` from the new place to clear it); what other programs wrote stays. Run it
again after moving the app, since the command names the exe where it was. A host built on `CadAppHost` takes the same two
switches and writes the same ProgID, so the app registered last is the one that opens the files.

A drawing opened from Explorer while OpenCAD2D runs opens in that window as a new drawing, as in AutoCAD 2021, and the
window comes to the front (restored first if it was minimized). The second start hands the file's full path to the running
app and exits with 0, with no window of its own: from its start to its exit it took 121 to 153 ms in six runs on the built exe. A
drawing already open is shown, not opened again. Two drawings selected in Explorer and opened at once open one after the
other, in the order Windows starts them. While a dialog is open the drawing waits and opens when the dialog closes, and
while another drawing is still opening it waits for that. A command running in the drawing
shown waits there, as when another drawing's tab is clicked ([commands and drawings](#a-command-and-the-other-drawings)). `OpenCAD2D.exe` with no file starts a window of its own, as acad.exe from its icon starts a second AutoCAD, and
so does a start with a file where the running app does not answer within 4 seconds (1 to connect, 3 to answer). The running
app is found by the app's name and the Windows session, not by its exe, so an installed copy and a copy run from another
folder share it; the "Allow other programs to connect" setting of Options › OpenCAD2D › Other programs has no part in it. `--screenshot`, `--register` and
`--unregister` never hand anything over.

### Installing with the setup

`OpenCAD2D-Setup-<version>.exe` (89.8 MB with the Python it carries, 94 125 007 bytes; 83.9 MB, 83 886 219 bytes, without it) installs the
app with the .NET 8 runtime inside it, so a machine with no .NET needs nothing else. It installs for the current user
alone: no administrator is asked for, and the app goes to `%LocalAppData%\Programs\OpenCAD2D` unless another folder is
chosen. The setup is built with `tools\installer\make-installer.ps1` (Inno Setup 6 needed; `winget install --id
JRSoftware.InnoSetup -e --scope user`), which publishes the app self-contained for win-x64 and writes
`artifacts\installer\OpenCAD2D-Setup-<version>.exe`; it fetches the Python package from nuget.org once (checked against a pinned SHA-512, kept in `artifacts\cache`), so the first build needs the network. It is not signed, so Windows SmartScreen warns on the first run.

| Item | What setup does |
|---|---|
| Start menu | an OpenCAD2D shortcut, always |
| Desktop shortcut | a task, not ticked |
| Associate .dxf and .dwg files with OpenCAD2D | a task, ticked: runs `OpenCAD2D.exe --register` once the files are copied |
| Python | included, for a machine that has none: python.org's Python 3.12.10 (64-bit, with `venv`, `pip` and its `LICENSE.txt`; the `python` package of nuget.org, pinned by version and SHA-512, 41 MB installed, 1 322 files) in `python\runtime` beside the exe. A Python tool runs on the Python set in Options › Files › Python, else the machine's, else this one, in a process and a venv of its own (see [Python in the window](#python-in-the-window)); the app has no CPython inside its own process. Uninstalling removes the folder, with the `__pycache__` folders Python wrote in it |
| Python tool support | included: the `opencad2d` package and the wheels of pythonnet 3.2.1, clr_loader 0.3.1, cffi 2.1.1 and pycparser 3.12 (Python 3.11 to 3.15; `python` beside the exe, 8 wheels, 1 273 451 bytes), from which a Python's base is installed once with no network |
| C# compiler | included, for plugins given as source: Roslyn 4.14.0 (`Microsoft.CodeAnalysis.dll` and `Microsoft.CodeAnalysis.CSharp.dll`, 9.3 MB installed) |
| NuGet client | included, for the packages a plugin's `.csproj` names: `NuGet.Protocol` 7.9.0 (Apache-2.0), its five libraries and `Newtonsoft.Json`, 7 files and 2.9 MB installed; it downloads nothing without a yes ([a plugin as C# source](plugins.md#a-plugin-as-c-source)) |
| Samples | `Plugins\HelloWorld`, `Plugins\DrawingInfo` and `Plugins\DrawRandom` (C# source) and `Pythons\HelloWorld`, `Pythons\DrawingInfo` and `Pythons\DrawRandom` (Python tools); every setup writes them as they ship, so an upgrade brings the fixes made to a sample, and a sample you edited or deleted comes back as it was (copy a sample to a folder of your own to change it: setup never touches a file it does not ship); the `__pycache__` folders Python writes in the Python samples are removed on uninstall |
| Guides | included where the build had them: the documentation site as `docfx build` writes it, rewritten by `tools/docs/offline.py` to work from the disk (the guides, the presenter pages, the .NET and Python reference), in `help` beside the exe, for Help to open where the online guide cannot be reached ([Help, online or on this machine](#help-online-or-on-this-machine)). `publish-installer.yml` builds it with the steps of `docs.yml` into `artifacts\site`, writes the copy for the disk into `artifacts\help` and opens it in Edge to check it, before the setup is compiled; a setup made by hand with no `artifacts\help` has no `help` folder, and Help opens the online page. Installed, the folder is about 68 MB (5 698 files), against about 81 MB for the site itself without its source maps; every setup deletes the folder first and writes it again, so a page the new version no longer has does not stay. Uninstalling removes the folder |
| Notices | `THIRD-PARTY-NOTICES.md` beside the exe: the fonts, the word list, NuGet, and the four Python wheels and the bundled Python |

A second setup of the same or a newer version installs over the first, after closing a running OpenCAD2D. Uninstalling
(Settings, Apps, or `unins000.exe` in the install folder) removes the files setup copied, its shortcuts and, through
`--unregister`, the file association, but only where the association names this install: an OpenCAD2D registered from
another folder keeps its own. What a user added stays: a `.lsp` in `Lisps`, a tool in `Pythons`, a plugin in
`Plugins`, a font in `Fonts` (their folders too, while they hold a file), and `%AppData%\OpenCAD2D` with the settings,
the plot styles and the plugin list, as AutoCAD leaves its user folders. What the app itself made while it ran stays too, in
`%LocalAppData%\OpenCAD2D`: the NuGet packages of plugins (`NuGet`), the builds of source plugins (`PluginCache`), and the
venv of each Python tool with the base they share (`python`); delete the folder to take them back, and the next use makes
them again, after asking. Silent installs take the same switches as any
Inno Setup: `OpenCAD2D-Setup-8.0.0.exe /VERYSILENT /SUPPRESSMSGBOXES /DIR=D:\Apps\OpenCAD2D /TASKS=""` installs with no
association and no desktop shortcut.

### ABOUT

**ABOUT**, or **About OpenCAD2D** in the Help menu of the title bar, shows the versions of the app, of GeometryHelper (with
the commit it was built from), of .NET and of Windows, the licence, and the whole text of the licence and of the third-party
notices, which the setup also installs beside `OpenCAD2D.exe` as `THIRD-PARTY-NOTICES.md`. **Copy** puts those rows, as
`Product: OpenCAD2D 8.0.0` lines, and the whole text on the clipboard. ABOUT needs no drawing open.

### Updates

OpenCAD2D can look for a newer release and, when you say so, download and install it. It asks GitHub for the latest
release (`https://api.github.com/repos/nguyenthanguth/opencad2d/releases/latest`, as `OpenCAD2D/8.0.0` and with no token);
where that fails or is rate-limited, it reads the version alone from where `https://opencad2d.com/download/windows`
leads (the file name `OpenCAD2D-Setup-8.0.0.exe` in the redirect), and then has no notes, no size and no SHA-256: the
dialog says the notes are on the website and its main button, **Open Download Page**, opens
`https://opencad2d.com/download` in the browser, since nothing is installed that has no SHA-256 to check. A tag with a
pre-release part (`v8.0.0-beta.1`) is never a newer version; versions are compared number by number, so 4.10.0 is newer
than 4.9.0.

**Check for Updates.** The **?** button at the right of the title bar, before the window's own buttons, runs HELP as F1
does (with no drawing open it opens the list of the commands); the arrow beside it opens a menu with **Help** (F1) and
**Check for Updates...**, which runs `CHECKUPDATES`. The command can be typed at the command line too, and needs no drawing
open. It opens one window, 520 wide, owned by the main window and not modal, so a drawing can be worked in while the setup
downloads; its content follows the state:

| State | Says | Buttons |
|---|---|---|
| Checking | `Checking for updates...` | Cancel |
| Up to date | `OpenCAD2D 8.0.0 is the latest version.` and `Last checked: 2026-12-13 15:52` (local time) | Close, Help |
| Update available | `A newer version of OpenCAD2D is available.`, the installed and the new version, the day it was released, the setup (`OpenCAD2D-Setup-8.1.0.exe, 92.3 MB`, a megabyte being 1 048 576 bytes) and the release notes as plain text: `#` headings in bold, `-`, `*` and `1.` items as bullets, a link as its words, no image or HTML, never rendered, at most 20 000 characters | Download and Install, Skip This Version, Remind Me Later, Help |
| Downloading | the file name, a bar, `36.1 MB of 86.4 MB` and `5.0 MB/s, about 11 s left` (over the last five seconds; `about 3 min left` above 90 s); `You can keep working while it downloads.` | Cancel (stops it and deletes the partial file) |
| Verified | `OpenCAD2D 8.0.0 is downloaded and verified.` and which drawings have unsaved changes | Install and Restart, Cancel |
| No connection | `Could not reach the update server.` and `Details: No such host is known. (api.github.com)`; `The download could not be saved.` where the folder cannot be written and `The download was refused.` where an address or size is not allowed | Retry, Close |
| Digest mismatch | `The download did not match the published file and was deleted.` with the first and last 8 digits of the two SHA-256 values; or `The release has no published SHA-256, so the download was not installed.` | Retry, Close |
| Setup failed | `The setup could not be started.` and `Details: The operation was canceled by the user. (error 1223)` | Retry, Close |
| Programs open | `Close these programs first: OpenCAD2D.Mcp.exe, python.exe (2)` | Retry, Install Anyway, Cancel |

The window is centred over the main window (over the work area of its monitor where the main window is maximised), and stays
centred as it grows: it opens at the height of **Checking** (159 px) and becomes 600 px tall when the release notes arrive,
which would leave it 220 px lower than centred, its lower edge at 980 px on a 920 px work area; it is put back in the middle each time
its size changes, and never partly off the monitor. Once you have dragged it by its title, it stays where you left it.

Esc and the x do what Cancel does, or Remind Me Later where the update is shown. **Skip This Version** keeps the version in
the settings: the notice at start is not shown for it again, and is for a later release; Check for Updates still shows it.
Chosen while a lookup or a download goes on, or with a setup downloaded and waiting, programs to close first or a setup that did not start, `CHECKUPDATES` brings that window to the
front instead of starting a second; in any other state it looks again.

**The download.** The setup goes to `%TEMP%\OpenCAD2D-update\OpenCAD2D-Setup-8.0.0.exe` (first to a `.part` file) while its
SHA-256 is worked out as it arrives, and is kept only if that is the `sha256:` digest GitHub publishes for the asset (the
case of the hex digits does not matter); a file that does not match, or a download that is cancelled, breaks off or stands
still for 60 seconds, leaves no file. A release with no digest is not downloaded at all. Before a download starts, the setups of earlier releases and tries and any
`.part` file in `OpenCAD2D-update` are deleted (one in use is left), keeping only the verified file of the same release that is used again. At the next start of the app (whether or not Global settings ask for the check at start) the setups in `OpenCAD2D-update` of the version that is running or an older one are deleted too: the 8.0.0 setup that installed 8.0.0 (about 100 MB) goes at the first start of 8.0.0, and the 8.1.0 setup of an update downloaded and not yet installed stays. A verified file left by Cancel is used
on the next try, after its SHA-256 is worked out again, and again just before the setup is started. Only HTTPS addresses on
`github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com` and `opencad2d.com` are asked, each
redirect (five at most) checked before it is followed; the asset must be called `OpenCAD2D-Setup-<version>.exe` for the
version of the tag; the setup is refused over 500 MB, or over the size the release gives, GitHub's answer over 1 MB.

**Installing.** **Install and Restart** goes through these steps, in this order, and stops at the first that says no, with the setup
not started and the app running as it was; Cancel, Esc or the x at any step stops it too (the app looks again after each wait).

1. It looks for programs other than this one that run from the app's own folder: `OpenCAD2D.Mcp.exe` started by an AI client, the
   bundled `python.exe`, another OpenCAD2D window. If there are any, the dialog says `Close these programs first:
   OpenCAD2D.Mcp.exe, python.exe (2)` (a name run more than once is followed by how many) with **Retry** (looks again),
   **Install Anyway** (goes on with them open; the setup asks you itself if files are still in use) and **Cancel**.
2. It asks about the drawings with changes as closing the app does (one question for all of them, Save, Don't save or Cancel; a
   drawing being saved, or a sheet set publish that is kept running, says no).
3. It opens the setup so that nothing may write to or delete it while it is open (`FileShare.Read`), works out its SHA-256
   through that handle and compares it with the one the release published; a file that does not match is deleted, but one that cannot be opened or read (a program has it open
   for writing) is kept and the dialog says `The update could not be read:` and the reason, with **Retry** going back to the verified state.
4. It makes the checks of closing the app once more (a save or a publish started meanwhile says no). A drawing edited while
   the setup was hashed (a box of 30 by 20 drawn during the few seconds a large setup takes) is asked about again, as in step 2,
   and Cancel there leaves the app running with the setup not started. Then it starts the setup with the handle still open, and
   lets the handle go once the setup has started.

The setup is started with `/SILENT /NORESTART /NORESTARTAPPLICATIONS /CLOSEAPPLICATIONS /RELAUNCH=1`, and with `/LANG=` and the
language of the app (`/LANG=vietnamese`), and the app closes without asking a second time. `/SUPPRESSMSGBOXES` is left out, so
that if the setup still finds files in use it shows its own Retry or Abort question instead of stopping silently. The app is gone, or going, as the setup starts, so the setup closes it if it is
still there (`/CLOSEAPPLICATIONS`: the Restart Manager waits for it to end before any file is replaced, so no file is in use)
and, since nothing is left for the setup's own restart of programs to start, starts OpenCAD2D itself once it is done:
`tools\installer\OpenCAD2D.iss` has a `[Run]` entry for `{app}\OpenCAD2D.exe`, `nowait`, taken only where the command line has
`/RELAUNCH=1` (`/NORESTARTAPPLICATIONS` keeps the Restart Manager from starting a second one). A setup run by hand does not
start the app. The setup is started through the shell, so one that asks for permission is asked for it; the setup of the
releases installs for the current user and asks for none. Where Windows does not start it the app is left as it was and the
dialog says why.

Asking GitHub, downloading, tidying the download folder and working out a file's SHA-256 all run on threads of the pool, so the
window keeps answering; the progress is posted back to the window's thread. Requests go through the system proxy and send the
Windows user's credentials to a proxy that asks for them.

**At start.** Where Options allows it, the app asks once the window has drawn, at most once in 24 hours, and puts a notice at
the bottom right of the drawing area, 12 px from its right edge and 10 px above the command line (above the status bar where the command line is hidden), when the release is newer than the running app and not
the skipped one: `OpenCAD2D 8.1.0 is available`, `You have 8.0.0.` and a **Details** button that opens the dialog at the
release with no new request. The notice takes no focus, so the command line keeps the keyboard; its x hides it until the next
start. A start-up check that fails says nothing and is tried again at the next start. Only the app's own start asks: a
screenshot, a test, the MCP server and a program driving the app (Remote) never do, and nothing is ever downloaded by itself.

**Options.** The **Updates** group of the OpenCAD2D tab has **Check for updates when OpenCAD2D starts** (on by default),
**Check Now**, which opens the dialog at once over Options and needs no OK or Apply, and `Last checked: 2026-12-13 15:52` or
`Last checked: never`. The settings file keeps them as `updates.checkAtStart`, `updates.lastChecked` (UTC, as
`2026-12-13T08:30:15.0000000Z`) and `updates.skippedVersion` (`8.1.0`); the last two are kept as the recent files are, so
Reset and Import do not change them. `--dialog updates:checking`, `up-to-date`, `available`, `downloading`, `ready`,
`no-connection`, `digest-mismatch`, `setup-failed` and `programs-open` draw the dialog in each state over a sample release, `updates:notice`
the window with the notice and `updates:help` the Help menu; none of them asks the network.

### Crashes and the crash log

An exception nobody caught does not close the app without a word. Every exception that reaches the top is written to
`%AppData%\OpenCAD2D\crash.log` (appended, UTF-8): the time, the app's name and version, the runtime and the
system, which handler caught it, the command run last (`PLOT`, say), and the exception in full, its type, message, stack and
each inner exception. The file is moved to `crash.old.log` once it passes 256 KB, so the two hold 512 KB at most. The
same text goes to `GeometryHelperLog` as a Warn. Writing the log never throws; where the file cannot be written (a read-only
folder) the message box says so.

| Where it was thrown | What happens |
|---|---|
| The window's thread (a click, a key, a command) | The entry is written and a message box says `An error occurred: <message>. Details were written to <path>. The drawing is kept; save your work.`; the app goes on and the drawings stay open |
| Another thread | The entry is written; the process ends, as .NET ends it |
| A task nobody awaited | The entry is written and the exception is marked observed, so the app goes on |
| Out of memory, an access violation or another fault of native code (directly or inside any inner or aggregate exception), on the window's thread | The entry is written (once), the box says the app cannot go on, and it closes: after these the process can no longer be trusted to hold the drawings. After out of memory (with no native fault) the app first tries to write the [autosave](#autosave) copies of the drawings with changes, whatever the autosave minutes are (0 included) and for a drawing with a command running too, as it stands (not one with REFEDIT or the Block Editor open, nor in a dry run, nor while a sheet set publishes), and the box says so when it did |

One box is up at a time: a fault that comes back while it is open (a timer raising it every minute, say) is written to the log but gets no box of its own.

A stack overflow cannot be caught by any handler: .NET ends the process at once and nothing is written, so a crash with no
entry in the log and no message is one of those. `OpenCAD2D.App` and any other host built on `CadAppHost` install the
handlers, as part of `CadAppHost.Run`.

### Screenshots

For a picture of the window in a test or a document:

```
OpenCAD2D.exe --screenshot out.png plan.dxf --size 1600 960
```

draws the window with the drawing open into a PNG, with no window shown, and exits: 0 when written, 2 for arguments or a file
it cannot read. It never reads or writes the user's files in `%AppData%\OpenCAD2D`: its settings, tool palettes, plot styles
and LISP registry are kept in a folder of the run under the temporary folder. The app takes these options:

| Option | Does |
|---|---|
| `--size 1600 960` | the size of the picture of the window, 1 600 by 960 by default; a dialog is drawn at its own size |
| `--space "Layout1"` | shows a layout |
| `--select H1,H2` | selects entities by handle |
| `--run "MOVE;0,0"` | types lines on the command line, parted by semicolons, an empty part being Enter |
| `--canvas canvas.png` | also writes the drawing canvas's own picture, the pixels under its overlays (UCS icon, grips, crosshair), as a PNG of 8-bit red, green and blue, and prints where the canvas lies in the window (`1000 by 679, at 288,170 of the window`); images are read before it is drawn. The tests of [drawing with no window](plot.md#drawing-with-no-window) compare it byte for byte |
| `--cursor x,y` | puts the cursor on a point of the drawing, to show the snap and the rubber band of the prompt waiting |
| `--toggle GRID,DYN` | switches status toggles |
| `--tab Insert` | shows a ribbon tab: Home (the default), Insert, Annotate, Parametric, View, Manage, Output, Plugins, "Express Tools", Settings, Layout (on a layout, as `--space` chooses one), or a host's; another name exits with 2, `--tab Nowhere: no such tab.` |
| `--plugin path.dll` | loads a command plugin, every file trusted, into a folder of the run under the temporary folder; given a Python tool folder (one with a `requirements.txt`) it loads that tool instead, with its venvs in a folder of the run, the question of pip answered no (a tool that needs packages exits 2 with its not-approved line, one with an empty `requirements.txt` runs), the lines its command in `--run` wrote on the output, and its process ended with the run; a command that does not end well (the tool raises or exits, no Python, the venv cannot be made) exits 2 with its lines on the error output |
| `--layers` | draws the Layer manager instead of the window, the lines of `--run` typed first: `--space Layout1 --run MS --layers` shows its VP columns |
| `--dialog name` | draws a dialog or a menu instead of the window, the lines of `--run` typed first where it needs them |
| `--recent "a.dxf\|*b.dxf"` | fills Recent Documents, the first the newest, a file written with `*` pinned |

The dialogs are `save-changes`; `mtext-unsaved` (Multiline Text - Unsaved Changes); `options` or `settings:Selection` (Options on a tab; an old category name opens its tab); `plugins` (Load/Unload Applications),
`plugin-untrusted` and `plugin-settings` (Plugin Settings of the first plugin or Python tool `--plugin` loads that declares
settings; exit 2 with `--dialog plugin-settings: needs --plugin of a plugin or a Python tool that declares settings.` where it
has none); `secureload` (the load warning), `writable-folder`, `settings-security` (Security Options), `window-colors` (Drawing Window Colors, `window-colors:Block editor` on a context), `plot-style-table` (Plot Style Table Settings), `hidden-messages` (Hidden Message Settings), `right-click` (Right-Click Customization), `field-update` (Field Update Settings), `grip-colors` (Grip Colors) and `command-aliases` (Command Aliases and
Keys); `color`, `truecolor` and `truecolor-rgb` (Select Color on index 30);
`dsettings[:Tab]`; `updates:checking`, `updates:available` and the other states of Check for Updates, `updates:notice` and `updates:help` ([Updates](#updates)); the menus `osnap-menu`, `snap-menu` (after `--run "LINE"`), `canvas-menu` (the canvas's right-click menu, after `--run "SELECTALL"` the Edit menu, after `--run "LINE;0,0;100,0"` the Command menu), `drawings-menu` and `scale-menu` (the status bar's scale list); `missing-shx` and
`missing-shx-replace`; `ptype`; `linetype`, `linetype-load`, `select-linetype`, `hatch`, `hatch-gradient`, `hatch-user`,
`hatch-solid` and `hatch-file`; `block`, `insert`, `wblock`, `attdef` and `eattedit[:Tab]`; `battman`,
`battman-edit[:Tab]`, `battman-settings` and `attdia` (on the first block with attributes); `purge` and
`purge-nonpurgeable`; `classicgroup` and `group-order` (on the first group); `style`, `style-new`,
`dimstyle`, `dimstyle-new`, `dimstyle-modify[:Tab]`, `dimstyle-override[:Tab]` and `dimstyle-compare[:Other]`;
`pastespec`; `app-menu` and `app-menu:export` (the application menu on Recent Documents, or on the list of New, Open,
Save As, Export, Print or Close); the command line's menus `cmdline-menu`, `input-settings-menu` and `recent-commands-menu`;
and `autocomplete:LA` (the AutoComplete list for LA). A popup of the running window cannot be drawn; these draw its
content alone. A name the app does not know exits with 2: `--dialog update: no such dialog.` from OpenCAD2D.

The dialogs of rounds 5 to 9 are drawn over the drawing open, each in a sample state of its own, the lines of `--run` typed first:
`mlstyle` (Multiline Style, WALL-240 added with elements 120, 0 and -120 where the drawing has only STANDARD, and chosen),
`mlstyle-new` (Create New Multiline Style, asking PARTITION), `mlstyle-new-page` (New Multiline Style), `mlstyle-modify` and
`mlstyle-load`; `mledit`; `plotstamp`, `plotstamp-advanced` (Advanced Options) and `plotstamp-fields` (User Defined Fields);
`imageadjust` (on the pictures of the space shown); `attext`; `xbind` (on the external references, one attached by
`--run "-XREF;A;grid.dxf;0,0;;;"`); `insertobject`; `recovery` (three copies written in the temporary folder); `spell` (on the
entire drawing, started, so that the first word not known is shown) and `spell-settings`; `objectscale` and `objectscale-add` (on
the annotative objects of the space shown); `insertlayout` and `templateoptions` (over a template written in the temporary
folder, the second on the first layout); `saveaspdf`, `pdf-override` and `pdf-options`; `rename` (on Layers, one name changed and
one typed); `lweight`; `boundary`; `viewports` (Three: Right, the second tile given the first named view) and `viewports-named`
(two configurations saved, the first one's name in Rename); `filter` (a layer and a kind of object listed); `find` (Find and
Replace on "plate", its result listed); `attach` (Attach External Reference on the `grid.dxf` beside the drawing, or on the drawing
itself where there is none); `layerstate-new` (New Layer State to Save with a description); and `layerfilter` (Layer Filter Properties of the Layer manager's New Property Filter, two rows of cells and the preview of the layers that pass). The picture is taken from the dialog's content with the window's
resources, so a style the window sets for a kind of control (the dark scroll bar, a list's rows) is drawn as it is in the window.
They need a drawing: with none, `--dialog rename: needs a drawing.` exits with 2. Where the drawing lacks what a dialog is made of (`imageadjust`
with no picture, `objectscale` with no annotative object, `xbind` with no reference), the dialog says so, as `--dialog imageadjust:
the space shown has no image (--run "-IMAGE;...").`, and exits with 2.

A host that makes model drawings adds its own switches by the same hooks.

Fonts are looked for in Options › Files › Font File Search Path in order, then in the `Fonts` folder next to `OpenCAD2D.Core.dll` and its subfolders (see [the categories](#the-categories)), a bare name taking `.shx` and a full path used as it is; the list is empty by default, the folder of the drawing is looked in before it, and AutoCAD's own Fonts folders are never looked in unless you add them there. A TrueType file is also looked for in the Windows Fonts folder, and a TrueType family Windows does not have is drawn from a file of that family in those folders. A style naming `romans.shx` is drawn as the single strokes of romans, read from the file: shapes, unifont and big fonts, every pen code (a big font's letters are two bytes in a double-byte code page: the page of its name for the ten big fonts AutoCAD names (gbcbig 936, whgtxt 949, chineset 950, bigfont and extfont 932), with any folder before the name taken off, and for any other the page the drawing's `$DWGCODEPAGE` names where that is 932, 936, 949, 950 or 1361, so a Korean drawing's ghs.shx draws its letters, and one of ANSI_1252 draws none); a TEXT of romans.shx `ABC123` 10 high right-aligned on x 100 is inked from 44.762 to 100, as AutoCAD puts it. A style naming Arial is drawn by the canvas, in its bold, italic or bold-italic face when the text style has Bold or Italic set (on screen, in raster images and in PDF alike, families without a separate bold or italic file such as Lucida Console, Gulim or MS Gothic draw bold/italic via Windows' synthetic bold/italic, as inline MTEXT `\f...|b1` codes do; inline MTEXT font codes override the style's bold and italic, and SHX styles are never bold or italic). A letter a TrueType font has no glyph for is drawn from a font that has it, as AutoCAD draws it through the font linking of Windows, on the screen, on a plot, in a PDF and in the outlines of TXTEXP: the Vietnamese letters of U+1EA0 to U+1EF9 in Gulim or Malgun Gothic (an MTEXT written on a Korean machine names Gulim for them, `\fGulim|b0|i0|c129|p50;ỗ`) were the font's empty box and are Arial's own letters; the fonts tried are Arial, Segoe UI, Tahoma and Times New Roman in that order, in the face's bold and italic, then the font Windows gives the letter, and a letter none has stays the font's box. A font named in the substitution table, or in the font mapping file (an `.fmp` file of `oldfont;newfont` lines, as FONTMAP), is drawn in the font given for it. A TrueType family or file the machine has not (a Korean drawing's 돋움체, DotumChe or Gulim on a machine without them) is drawn in a TrueType font, the drawing font (Arial by default), as AutoCAD draws it through the font mapping of Windows; its Korean, Chinese or Japanese letters come out of the font Windows links for them (Malgun Gothic, SimSun, MS Gothic) as the letters of any Arial text do, where the single-stroke font would have drawn each as a question mark. So is a `.ttf`, `.ttc` or `.otf` file that Windows has not installed, though it lies beside the drawing or in the search path, where there is a replacement font: AutoCAD 2021 draws none from its file, and it is listed with the missing fonts. A copy of arial.ttf named `plate.ttf` beside a drawing is listed as `plate.ttf`. The style keeps the drawing's own font name, and the command line says `Font DotumChe not found: using the drawing font.` once. A family is matched by any of its names, English or local (`Malgun Gothic` and `맑은 고딕`, `MS Gothic` and `ＭＳ ゴシック`, `SimSun` and `宋体` are one font). The Text Style dialog's Font name box always shows the font the style stores, whether or not the machine has it: a family it lacks is listed as stored and marked `(not installed)` (`DotumChe`), an SHX file or big font no folder has `(not found)`, and a family it has under another of its names (`맑은 고딕`) selects the installed entry (`Malgun Gothic`); showing a style writes nothing, so Apply after a look at every style leaves each style's font, big font, charset and file as they were, and only a change made in the dialog marks a style as changed. A TrueType family that has names in other languages in its font file shows them after its English name, in muted words: `TT  Malgun Gothic  맑은 고딕`, `TT  MS Gothic  ＭＳ ゴシック`, `TT  DotumChe  돋움체` where DotumChe is installed, and `TT  Arial` alone; a name too long for the box is trimmed with an ellipsis and the tooltip holds them all. The list stays in the order of the English names, and typing in the box finds a font by the start of any of its names (`dot` or `돋` finds DotumChe, `맑` finds Malgun Gothic). Picking a family stores its English name, as before, and a style that stores a local name keeps it stored. The same names follow the font in the style list of the dialog and in the MTEXT editor's font box; the Missing Fonts dialog lists a family the machine lacks as the drawing stores it, with nothing after it. An SHX font not found is drawn in the replacement font (as FONTALT): by default OpenCAD2D ISO (`opencad2d`), the presenter's own single-stroke font in the proportions of ISO 3098 type B, its capitals as high as the text. Write `simplex.shx,gbcbig.shx` to give a big font for big fonts not found too. A style whose font is a name with no extension, of which no SHX file is found, and that is a TrueType family of the machine (`Tahoma`, `arial`, `Times New Roman`, as old drawings of other programs write them) is drawn in that family whatever the replacement font is, and is not listed as missing, as AutoCAD 2021 draws it, and the Text Style dialog and the MTEXT editor show it as that family: `ABCDEFGHIJ` 10 high in `Tahoma` is 77.28 wide from ink to ink. The SHX fonts AutoCAD installs (`txt`, `romans`, `simplex`, ...) are never taken for the family of their name. On opening, the command line lists the missing SHX files once, each with what it is drawn in: `Missing SHX files: romans.shx drawn in OpenCAD2D ISO.` A drawing opened with SHX files not found shows the Missing SHX files dialog (not for a drawing a program opens through Remote, the MCP server or a C# plugin's `DocumentHost`, which would wait for a person: its fonts are drawn in the replacement font): the files, the styles that use them and what they are drawn in, and a replacement to pick for each or the replacement font kept. Where TrueType fonts the machine has not are named too, by a text style or by an MTEXT's font code (`{\fDotumChe|b0|i0|c129|p50;...}`; MTEXTs of model space, layouts and blocks are read, those inside dimensions, leaders and attributes are not), the dialog is titled Missing Fonts and a second, read-only list follows with each family or `.ttf`/`.ttc`/`.otf` name once, whatever its case, in the order of the names, and what it is drawn in (`DotumChe`: `Arial, letters it lacks from another font`; Arial is the last resort font (Options › Files › Last resort font)). A TrueType font has no replacement to pick. A drawing whose only missing fonts are TrueType opens the dialog with that list alone, titled Missing Fonts; with SHX files alone the title stays Missing SHX files. A family the machine has under another of its names is not listed. Do not show again turns the dialog off; Options › System › Hidden Messages Settings has the row Missing SHX files / Missing Fonts to turn it on again (saved as `showMissingShxDialog`). The Chinese, Japanese and Korean code pages of the big fonts are registered by the app at start. The font lists are read ahead once the window has drawn: the TrueType families of the machine (the name table of each file of the Fonts folders of Windows and of the user, 2 447 files on a machine with 1 324 families) and the SHX files of the font folders (1 389 in AutoCAD 2021's Fonts folder), each on a thread of its own at below normal priority, so that the first STYLE, MTEXT or dimension text opens on lists already read; one opened before they are done waits for the same reading and does not repeat it. The head of an SHX file is read once for the process and again only where the file's size or time written changes, a font folder changed in Options › Files is read as it is applied, and the lists are the same, in the same order, as when each was read at the first use. The Font name box of the Text Style dialog, the font box of the MTEXT editor and the other drop-downs of the app's own style make the rows they show and not one for every item: a drop-down of the 1 325 fonts opens in 0.1 second where it took 2.

A TrueType file of a folder of your own that Windows has not installed, named by its full path (`D:\Fonts\ghonsola.ttf`),
is drawn in the drawing font too, as AutoCAD 2021 draws its own replacement for it; one whose file name Windows has
installed (`D:\Fonts\comic.ttf`) is drawn. With no replacement font (FONTALT `.`) the file is drawn from where it is, by
the canvas and by the text editors. FONTALT is Options' Replacement font and FONTMAP its Font mapping file, as AutoCAD
2021's variables: both are kept with the settings and reach every open drawing at once; `.` sets none, a font or a file
that is not found is refused (`Cannot set FONTALT to that value.`), and U puts FONTALT back but not FONTMAP, as AutoCAD's
console does. FONTALT starts at `opencad2d` (AutoCAD's at `simplex.shx`) and may name a big font after a comma. DWGCODEPAGE
is read only and gives the system's code page, `ANSI_1252` on a Western Windows, whatever the drawing's header names.

## The ribbon

While a reference is open for editing (REFEDIT), the ribbon shows the Edit Reference panel of AutoCAD 2021 at its right end, whichever tab is shown: Save Changes, Discard Changes, a line, Add to Working Set and Remove from Working Set, four large buttons under a green title, running REFCLOSE or REFSET with the option each names. Home takes its steps earlier to leave it room; the panel itself never shrinks and goes at REFCLOSE. A host reads `MainViewModel.IsRefEditOpen`, which is raised as an edit opens and closes and as another drawing is shown.

The dialogs of the app end in one order of buttons, AutoCAD 2021's: the primary answer first (OK, Open, Save, Continue), then Cancel or Close, then Apply, then Help; the Attribute Editor and the Block Attribute Manager keep AutoCAD's own Apply, OK, Cancel. A footer button is 75 wide at least with 14 and 5 of padding, a Close that ends a dialog is the orange-red one, and every problem a dialog reports is one colour, #FF8A7A. A dialog that draws its own header is moved by dragging it (the plot preview, which covers its window — or the work area of its owner's monitor while maximised — is the one that is not). The Layer Properties Manager (`LAYER`, `LAYERCLOSE`) is a modeless palette hosted either as a borderless resizable floating window (default 860 by 480 DIP, minimum 520 by 300, kept inside its owner's monitor work area, with a 22-wide upright title bar at the left) or docked left or right of the canvas (default 560 DIP, dragged between 360 and 1 200 while keeping the canvas at least 400 wide, with a 24-high top title row and the filter tree folded behind `»`). Its dock side, docked width, floating rectangle and open state are remembered in Global settings, so leaving it open reopens it at start-up when a drawing is shown. It follows the active drawing (carrying the chosen filter name, sort column and direction, and Name column width across drawings, hiding on the start screen and returning when a drawing opens), changes layers at once while a command runs, as AutoCAD's palette does (on, freeze, lock, colour, linetype, lineweight, transparency, plot, the viewport overrides, New layer and Set current; a change joins the undo step of the command, as a transparent `'LAYER` does, one U takes both back, and freezing the current layer is refused), while a notice strip says that Delete, Rename, Layer states and the filters wait until it ends (search, scroll, sort, column widths and the title bar stay live), returns focus to the canvas on `Esc` without closing, and keeps `Alt+N`, `Alt+D`, `Alt+C`, `F2` and `Del` inside. The **Layer Properties** buttons on Home › Layers and View › Palettes are toggles lit while it is shown, ending a running command first (`^C^C'_Layer`) and opening without taking focus from the canvas; typed `'LAYER` and `'LAYERCLOSE` run transparently without ending a running command. The tall and borderline fixed-size dialogs (Load/Unload Applications, Blocks, External References, Plot, Purge, QuickCalc, Find and Replace, Layer Translator, Plot Style Table Editor and Object Selection Filters) clamp to the owner monitor's work area on small screens with their header and footer pinned, shrinking their main list to four rows (84 pixels for the Blocks tile grid) before scrolling the body and drawing a 1 px divider line along the footer's top edge while the body can scroll. So do the other dialogs designed taller than 590: Sheet Set Manager, the Dimension, Multileader and Table style editors (which now shrink to 480 high, where they could not go below 660), Global settings, Command Aliases, Data Extraction, Excel Data Link, Layer Filter Properties, Publish, Security Options, Hatch Settings, Block Definition, Design Center, Group Manager, New View, Quick Select, Sheet Set PDF Publish Options, Attach Reference, Edit Layer State and View Manager; on a work area of 1 093 by 582 (1 366 by 768 at 125 %) each opens whole, its title bar and buttons in view, and the body scrolls. The dialogs that take the height of their content stop at the work area and scroll what has no end: the list of drawings in the question about saving at exit or CLOSEALL (240 high at most), the lines of the refusal to bind unloaded xrefs (240 high at most) and the settings of a plugin in Plugin Settings (the work area less the title bar and buttons). A dialog that sizes to its content and so grows once it is shown (the rows Tool Properties adds for a hatch, the error line of the page setup name, the question about saving, the refusal to bind xrefs, Plugin Settings) is moved up or left, each time it changes size, by what it stands out of the work area of the monitor it is on; a window the user resizes (the palettes, the editors) is not moved. Tool Palettes, the Parameters palette and the Block Authoring palettes open beside the main window on the monitor it is on, whether it is maximised or not (a maximised window, and a minimised one that goes back to maximised, gives the work area of its monitor, not the rectangle it goes back to), inside that monitor's work area even where it lies left of or above the main monitor, and cut to its height where that is smaller than the palette. Disabled controls with explanatory tooltips in Export to PDF Options, Sheet Set PDF Publish Options, Purge, Edit Attribute and Template Options show their tooltip while disabled, and the main window's caption buttons expose Windows' standard UI Automation names (`Minimize`, `Maximize` / `Restore` and `Close`).

The window's ribbon has the tabs Home (Draw, Modify, Annotation, Layers, Block, Properties, Groups, Utilities, Clipboard, View, in AutoCAD 2021's order), Insert (after a host's tabs, as below), Annotate (Text, Dimensions, Centerlines, Leaders, Tables, Markup and Annotation Scaling, below), Parametric (Geometric, Dimensional and Manage, below), View (Viewport Tools, Named Views, Model Viewports, Palettes and Interface in AutoCAD 2021's order, then Navigate, Views and Drafting, below), Manage (Customization, Applications, CAD Standards and Cleanup, below), Output (Plot and Export to DWF/PDF, below), Plugins, Express Tools and Settings. Home is laid out as AutoCAD 2021's, and the sizes of its controls are those of every tab: a panel is 98 pixels high, its body 80 over a title of 18; a large button is 72 high, its icon in a slot of 32 and its label under it in at most two lines, broken between words only; a small button is 22 high, the three of a column 24 apart; one shown by its icon alone, a tile, is 24 by 22, and 35 wide with the arrow of its split; the boxes are 22 high. Draw holds Line and Polyline, the Circle split (Center Radius and Center Diameter; 2-Point and 3-Point; Tan Tan Radius and Tan Tan Tan) and the Arc split (3-Point; Start Center End, Angle and Length; Start End Angle, Direction and Radius; Center Start End, Angle and Length; Continue), each button running the item picked last under its label, which stays Circle or Arc, and in a column the tile splits Rectangle and Polygon, Ellipse (Center and Axis End; Elliptical Arc) and Hatch, Gradient and Boundary, the tile showing the one picked last. Its title, Draw ▾, drops Spline Fit and Spline CV, Construction Line, Ray, Multiple Points, Divide and Measure, then Region, Wipeout, Donut and the Revision Cloud split (Rectangular, Polygonal, Freehand), all tiles. 3D Polyline and Helix have no ribbon buttons (3DPOLY is available on the command line; the presenter has no HELIX command). Modify is three columns of Move, Copy and Stretch; Rotate, Mirror and Scale; Trim, Fillet and Array, each with an arrow that drops Trim and Extend, Fillet, Chamfer and Blend Curves, Rectangular, Path and Polar Array (the label staying Array), then the tiles Erase, Explode and Offset: no fourth row, no menu on the title. Modify ▾ drops, as tiles, Set to ByLayer (SETBYLAYER), Change Space (CHSPACE), Lengthen, Edit Polyline (PEDIT), Edit Spline (SPLINEDIT), Edit Hatch (HATCHEDIT) and Edit Array (ARRAYEDIT), then Align, Break, Break at Point, Join, Reverse (REVERSE), Delete Duplicate Objects (OVERKILL) and the Draw Order split: Bring to Front, Send to Back, Bring Above Objects and Send Under Objects run DRAWORDER and give it Front, Back, Above objects or Under objects once the objects are picked, Bring Text, Dimensions, Leaders and All Annotations to Front run TEXTTOFRONT with Text, Dimensions, Leaders or All, and Send Hatches to Back runs HATCHTOBACK. A split button shows the command last picked from its arrow, as AutoCAD's do: Extend picked once from Trim's arrow leaves the button reading Extend and running EXTEND until Trim is picked again; Circle, Arc, Text, Array, Edit Attributes and Measure keep their label and run the item picked, and Paste always pastes. The splits of every tab keep the choice until the app closes; a screen reader reads each item of an arrow's menu by its own name. Annotation holds the Text split (Multiline Text, MTEXT, or Single Line, TEXT), Dimension (DIM), the Linear split (Linear, Aligned, Angular; Arc Length, Radius, Diameter; Ordinate, Jogged; the button reads the one picked last), the Leader split (Leader; Add Leader and Remove Leader, MLEADEREDIT; Align and Collect) and Table (TABLE); Annotation ▾ drops four rows, each a tile and a box 160 wide: Text Style (STYLE), Dimension Style (DIMSTYLE), Multileader Style (MLEADERSTYLE) and Table Style (TABLESTYLE); with nothing selected (or only objects of other kinds) each box shows and sets the drawing's current style as one undo step, and with objects of its kind selected (TEXT, MTEXT or ATTDEF for Text Style; dimensions, leaders or tolerances for Dimension Style; multileaders for Multileader Style; tables for Table Style) it shows their shared style (blank when mixed) and a pick restyles only the selected objects of that kind as one undo step, leaving other selected objects and the drawing's current style untouched. Layers is laid out as AutoCAD 2021's: Layer Properties large toggle (LAYER / LAYERCLOSE, lit while the modeless Layer Properties Manager palette is shown), the layer box 208 pixels wide over two rows of tiles 24 by 22, icon only, with the tooltip naming the command: Off (LAYOFF), Isolate (LAYISO), Freeze (LAYFRZ), Lock (LAYLCK) and Make Current (LAYMCUR, with its text), then Turn All Layers On (LAYON), Unisolate (LAYUNISO), Thaw All Layers (LAYTHW), Unlock (LAYULK) and Match Layer (LAYMCH, with its text). The layer box draws each layer as three state glyphs, then its colour and name: a lit or dark bulb for on or off, a sun or a snowflake for thawed or frozen, an open or a closed padlock for unlocked or locked; the closed box shows the current layer so, and the open list draws the current layer's row selected. With objects selected the closed box shows their layer instead, blank where they are on more than one, and a layer picked moves them to it as one undo step, the current layer staying; Esc, which clears the selection, brings the current layer back. In the open list a click on a glyph toggles that state of that layer at once, leaves the list open and the current layer as it is, and is one undo step that LAYERP takes back, as the Layer manager's cells are; freezing the current layer is refused on the command line (`Cannot freeze layer "0".  It is the CURRENT layer.`), turning it off is not. A click on a name makes the layer current and closes the list. The title Layers ▾ drops the slide-out: the Layer State box, 209 wide, with the layer state icon before its name, which lists the drawing's layer states by name (Unsaved Layer State where none matches the layers) and restores the one picked as one undo step, with New Layer State... and Manage Layer States... at its end opening LAYERSTATE, over the tiles Previous (LAYERP), Change to Current Layer (LAYCUR), Copy Objects to New Layer (COPYTOLAYER), Layer Walk (LAYWALK), VP Freeze in All Viewports except Current (LAYVPI), Merge (LAYMRG) and Delete (LAYDEL). Block, new on Home, holds Insert large (INSERT, with the gallery of the drawing's blocks under its arrow, as Insert's), Create (BLOCK), Edit (BEDIT) and the Edit Attributes split (Single, EATTEDIT; Multiple, -ATTEDIT); Block ▾ drops Define Attributes (ATTDEF), Manage Attributes (BATTMAN), Synchronize Attributes (ATTSYNC), the Attribute Display split (ATTDISP: Retain Attribute Display, Display All Attributes and Hide All Attributes, following ATTMODE as Insert's does) and Set Base Point (BASE). Properties holds Match Properties (MATCHPROP) and, each after its 20-wide icon and 180 wide (160 in a medium panel), the boxes Object Color (the colour of new objects, CECOLOR, drawn with a swatch before its name as the Properties palette draws it: ByLayer in the colour of the layer, ByBlock white, White split black and white; its icon is the button of Select Color), Lineweight and Linetype (CELTYPE); the Lineweight box sets the lineweight of new objects (CELWEIGHT: ByLayer, ByBlock, Default, then 0.00 mm to 2.11 mm, each drawn as a line of its width, one undo step) and shows it as typed. With nothing selected these three boxes and the layer box show and set what new objects take; with one object selected, or several that agree, they show that object's colour, linetype and lineweight (a red ByLayer object on WALLS shows WALLS and a ByLayer swatch in the colour of WALLS), and a pick, More colors... too, is applied to the selected objects as one undo step, the settings of new objects staying as they were; with several that differ the box is blank (no swatch for the colour) and a pick applies to all of them; a pick refused (an object on a locked layer) is said on the command line and the box keeps what it showed. The boxes follow every change of the selection and of the drawing, and Esc brings the current settings back. The slide-out Properties ▾ holds Plot Style (ByLayer, ByBlock, Normal and the styles of the plot style table of the current layout, in a drawing of named plot styles: with nothing selected it shows and sets CPLOTSTYLE, a line drawn after a pick of Normal carrying that style; with objects selected it shows their shared plot style, blank when mixed, and a pick applies to the selected objects as one undo step while leaving CPLOTSTYLE untouched; in a drawing plotted by colour it stays greyed and reads ByColor), Transparency (ByLayer, ByBlock and 0, 10 to 90 per cent: with nothing selected it shows and sets CETRANSPARENCY, a line drawn after a pick of 30 carrying 30 per cent; with objects selected it shows their shared transparency, blank when mixed, and a pick applies to the selected objects as one undo step while leaving CETRANSPARENCY untouched) and List (LIST). The launcher at the right of the title, the arrow, shows the Properties palette (PROPERTIES), or hides it where it is shown (PROPERTIESCLOSE). Groups holds Group (GROUP) and the tiles Ungroup, Group Edit (GROUPEDIT) and Group Selection On/Off, drawn pressed while PICKSTYLE is 1 and switching it as Ctrl+Shift+A does; Groups ▾ drops Group Manager (CLASSICGROUP). Utilities holds the Measure split (MEASUREGEOM: Quick, Distance, Radius, Angle, Area; Volume is left out) and the tiles Quick Select (QSELECT), Select All (SELECTALL) and Quick Calculator (QUICKCALC, a toggle lit while QuickCalc is shown); Utilities ▾ drops ID Point (ID) and Point Style (PTYPE). Clipboard holds the Paste split, whose top always runs PASTECLIP and whose arrow drops Paste, Paste as Block, Paste to Original Coordinates (greyed while the clipboard holds objects copied from the drawing shown) and Paste Special, and the tiles Cut, Copy Clip (COPYCLIP) and Copy with Base Point (COPYBASE). View, which AutoCAD 2021's Home has for its model documentation and so is ours, holds Zoom Extents and Pan. A panel with a slide-out shows its name and ▾ and opens it from its title; Clipboard and View have none. Copy Nested Objects, Group Bounding Box and Paste as Hyperlink are not there, the presenter having no NCOPY, GROUPDISPLAYMODE nor PASTEASHYPERLINK (and the ribbon slider for LAYLOCKFADECTL is not built yet, though the `LAYLOCKFADECTL` system variable is available on the command line and fades locked layers on the canvas). Every button runs a command through the same path as typing it. Where AutoCAD 2021's button is transparent, so is ours: Zoom Extents, Pan, ID Point, Run Script, Text Style (`STYLE`, Home › Annotation slide-out and Annotate › Text launcher), Dimension Style (`DIMSTYLE`, Home › Annotation slide-out and Annotate › Dimensions launcher), Point Style (`PTYPE`, Home › Utilities slide-out), Set Base Point (`BASE`, Home › Block and Insert › Block Definition slide-outs), Match Properties (`MATCHPROP`, Home › Properties), Application menu › Drawing Utilities › Units (`UNITS`), and the View › Navigate buttons (Extents, Window, Previous, Pan, Zoom In, Zoom Out) pressed while a command waits at a prompt that takes no text (LINE's next point, ARC's second point, ERASE's "Select objects:") run inside it and give the prompt back, "Resuming LINE command." written, where they used to end it or be taken as its answer; Zoom Extents (both Home › View and View › Navigate) at the "Enter text:" of TEXT zooms the view and leaves the prompt unanswered; Pan, ID Point, Text Style, Dimension Style, Point Style, Set Base Point, Match Properties, Units and View › Navigate Window, Previous, Zoom In and Zoom Out at such a text prompt still end the command, as a text prompt takes no transparent command. Quick Calculator, Tool Palettes and Design Center run transparently (`'QUICKCALC`, `'TOOLPALETTES`, `'ADCENTER`) while a command waits (and toggle their palette directly at a text prompt without cancelling, and run their normal command when idle); View › Palettes › External References toggles its palette without cancelling outside the Block Editor (refused inside the Block Editor), while the Home › Properties launcher, Insert › Reference launcher and Manage › System Variables end a running command as AutoCAD 2021's macros do. Multiple Points places points until Esc, as AutoCAD's `*^C^C_point` does (it was one point), and the Measure button of a fresh window runs Quick, the first of its list. A thing that is not built yet has no button, or one that says so (greyed, with a tooltip); the comparison with AutoCAD 2021, tab by tab, is in the drawing plan, 72-autocad-gap.md.

While the names of the tabs fit the window there are 10 on each side of a name. In a narrower window the sides shrink together
down to 4, and below that the row scrolls: an arrow at each end (greyed at that end of the row) moves it by one tab and repeats
while held, and the wheel over the row scrolls it and changes no tab. The current tab is brought into view when it becomes
current and when the window is resized; the arrows and the wheel may scroll it out again. The arrows
are there only while the names do not fit, are no Tab stop, and are named "Scroll tabs left" and "Scroll tabs right".

Insert holds six panels, as AutoCAD 2021 parts them (Location, which needs Autodesk's services, is left out). Block: Insert, whose top opens the Blocks palette (INSERT) on Current drawing and whose arrow drops the gallery of the drawing's blocks, a tile for each in the palette's order (by name, letters of either case alike), "No blocks in this drawing" where it has none; a click on a tile starts INSERT placing that block at once, with the palette's options (the point asked, scale 1, no rotation), and lists it first under the palette's Recent tab. In the palette itself the scale's drop-down offers **Uniform Scale** (one box, its value on X, Y and Z) and **Scale** (three boxes, X, Y and Z, each a number that may be negative, which mirrors the block, but not nought); a door mirrored is X `-1`, Y `1`, Z `1`. The check box before it asks the scale on the command line instead, as INSERT asks it (X then Y, or one factor for a block that scales only uniformly or is exploded); the boxes are then not read. A block that scales only uniformly takes X on all three axes whichever is picked; one placed with Explode keeps its three. Under the tiles, Recent Blocks… and Blocks from Libraries… (AutoCAD 2021's words) open the palette on its Recent and Other drawing tabs; Favorite Blocks… is greyed. Beside it the Edit Attribute split of Single (EATTEDIT) and Multiple (-ATTEDIT). Its title, Block ▾, drops Attribute Display, a split that shows the drawing's ATTMODE as AutoCAD's does (Retain Attribute Display, Display All Attributes or Hide All Attributes) and runs ATTDISP with the setting shown, the other two in its menu. Block Definition: the Create Block split of Create Block (BLOCK) and Write Block (WBLOCK), the button reading the one picked last, Define Attributes (ATTDEF), Manage Attributes (BATTMAN) and Block Editor (BEDIT); Block Definition ▾ drops Set Base Point (BASE) and Synchronize (ATTSYNC). Reference: the Attach split of Attach DWG (XATTACH, attaching DWG and DXF), Attach Image (IMAGEATTACH) and Attach PDF (PDFATTACH), each with its own label and icon on the button; Clip (CLIP: the one object picked goes to XCLIP for a block or external reference, IMAGECLIP for an image, PDFCLIP for a PDF underlay, VPCLIP for a viewport) and Adjust (ADJUST: the selection goes to IMAGEADJUST for images, PDFADJUST for PDF underlays); Underlay Layers (PDFLAYERS); and two splits that show the drawing's setting: the frames of images, PDF underlays and clipped references (FRAME, which sets IMAGEFRAME, PDFFRAME and XCLIPFRAME together), "Display and Plot Frames" where FRAME is 1, with Display but Not Plot Frames (2) and Hide Frames (0) in its menu and "Frames vary*" where the three differ (FRAME 3, the button then doing nothing), and "Snap to Underlays ON" or OFF as PDFOSNAP is, with the other in its menu; the button runs the setting it shows again, and a drawing with no image yet is given its variables of images by FRAME, as AutoCAD 2021 gives them; FRAME and PDFOSNAP are each one undo step. Reference ▾ drops Edit Reference (REFEDIT), and the launcher at the right of its title opens External References (the palette, ER) and closes it where it is open, as AutoCAD 2021's macro does. Import: Import (IMPORT) and Combine Text (TXT2MTXT). Data: Field (FIELD), Update Fields (UPDATEFIELD), OLE Object (INSERTOBJ) and Hyperlink (HYPERLINK). Linking & Extraction: Data Link (the Data Link Manager, DATALINK), Download from Source and Upload to Source (DATALINKUPDATE answered Update and Write) and Extract Data (DATAEXTRACTION). Every button is off with no drawing open.

Annotate holds seven panels, as AutoCAD 2021 parts them. Text: the Multiline Text split of Multiline Text (MTEXT) and Single Line (TEXT), the button reading and running the item picked last; Check Spelling (SPELL), Text Align (TEXTALIGN) and Justify (JUSTIFYTEXT) by their icons; the text style box, the Find Text box and the text height box, 200 pixels wide each (all four style boxes on Annotate share the same selection-following behaviour as Home › Annotation ▾: showing and restyling selected objects of their kind in one undo step, blank when mixed, and falling back to the drawing's current style when none of that kind are selected). Words typed in the Find Text box and Enter start FIND with them in Find what, as AutoCAD's does, and stay in the box; the height box is the drawing's TEXTSIZE, as AutoCAD's is: it shows the drawing's height on open and follows TEXTSIZE typed, undone or redone, and a value typed and Enter sets it at once (one undo step, saved with the drawing, the height TEXT and MTEXT offer), only where it differs, so Enter on a box left alone changes nothing; while a command runs it changes nothing. Text ▾ drops Scale (SCALETEXT) and the Text Layer box, "Use Current" then the layers of the drawing: a layer picked is where the next TEXT and MTEXT go (TEXTLAYER, kept by the session; the current layer stays the current layer), and Use Current puts them back on it, each pick one undo step as typing TEXTLAYER is; the launcher opens the Text Style dialog (STYLE). Dimensions: Dimension (DIM); the dimension style box with Break (DIMBREAK), Adjust Space (DIMSPACE) and Jog Line (DIMJOGLINE); the Dim Layer box (DIMLAYER, "Use Current" or a layer, each pick one undo step as typing DIMLAYER is) with Inspect (DIMINSPECT), Update (-DIMSTYLE Apply) and Reassociate (DIMREASSOCIATE); and the Linear split (Linear, Aligned, Angular; Arc Length, Radius, Diameter; Ordinate, Jogged), Quick (QDIM) and the Continue split (Continue, Baseline). Dimensions ▾ drops Tolerance (TOLERANCE), Oblique (DIMEDIT), Text Angle and Left, Center and Right Justify (DIMTEDIT: the dimension is picked, then the text turns to an angle or goes to the left, the middle or the right) and Override (DIMOVERRIDE), all by their icons; the launcher opens the Dimension Style Manager (DIMSTYLE). Centerlines: Center Mark (CENTERMARK) and Centerline (CENTERLINE). Leaders: Multileader (MLEADER), the multileader style box, which lists Standard in a drawing with no style yet as AutoCAD's blank drawing does, Align (MLEADERALIGN) with Add Leader (MLEADEREDIT), Collect (MLEADERCOLLECT) with Remove Leader (MLEADEREDIT, Remove leaders); the launcher opens the Multileader Style Manager. Tables: Table (TABLE), the table style box, Download from Source and Upload to Source (DATALINKUPDATE) with Extract Data (DATAEXTRACTION) and Link Data (DATALINK); the launcher opens the Table Style dialog. Markup: Wipeout (WIPEOUT) and the Revision Cloud split (Rectangular, Polygonal, Freehand). Annotation Scaling: the Add Current Scale split (AIOBJECTSCALEADD; Delete Current Scale, AIOBJECTSCALEREMOVE; the button reads and runs the item picked last), Scale List (SCALELISTEDIT) and Add/Delete Scales (OBJECTSCALE). Every button is off with no drawing open, the four launchers too.


A box of the ribbon that holds a value takes it as AutoCAD 2021's do: type 10 in the Scale box of the Hatch Editor tab and press Enter, and the hatch changes at once (one undo step, the canvas redrawn), the text of the box selected and the keyboard left in it; Tab or a click elsewhere takes the value as well (so does a click on a button or a tab of the ribbon, which takes no keyboard itself: the box is set first when its text was changed (a click inside the box, for the caret, leaves a half-typed number alone), and a click on Close of the Hatch Creation tab after typing 45 in Angle makes the hatch at 45 degrees), and Esc puts the old value back. This holds for every box of the Hatch Creation and Hatch Editor tabs (Angle, Scale, Spacing, Gap tolerance), the Array tab (Columns, Rows, Levels, Between, Total, Elevation), the Image and PDF tabs (Brightness, Contrast, Fade), the Text Editor tab (height, oblique, tracking, width; Enter and Esc give the keyboard back to the words) and the Text height box of Annotate; the rows of Properties did it already. A half-typed number is never taken: nothing is written until Enter or the box is left, so typing 10 does not first make a scale of 1. A host's own ribbon box gets the same behaviour from the attached property `CommitOnEnter.Enabled` (a box bound with `UpdateSourceTrigger=LostFocus`; `CommitOnEnter.Finished` bubbles from it after Enter or Esc).

As the window narrows, the panels shrink as AutoCAD's do, in steps taken in turn until they fit and given back in reverse as the window widens. Home, 1 695 pixels wide (Draw 224, Modify 250, Annotation 183, Layers 274, Block 161, Properties 266, Groups 70, Utilities 97, Clipboard 80, View 90), has every panel full in a window 1 719 wide or wider; the width of a panel is that of its content, but for Draw, Modify, Utilities and Clipboard, which are no narrower than AutoCAD's own. Narrower, Block, Properties (its boxes 180 pixels wide go to 160), Modify, Annotation and Layers go medium (Layers drops only the text of Make Current and Match Layer, its box holding the width as AutoCAD's does), then View, Clipboard, Utilities and Groups collapse in that order, then Properties, Block, Layers and Annotation collapse; Draw never shrinks and Modify never collapses. At a ribbon 1 904 pixels wide (a window 1 920 wide, less its border) no step is taken, at 1 584 three, at 1 424 four, at 1 264 ten, at 1 084 twelve and at 884 all thirteen, which leaves Draw full, Modify medium and the other eight panels 61 pixels wide each; AutoCAD takes the same number of steps at those widths, but two at 1 584, where ours takes Modify medium a step early. At 1 600 pixels the first three steps are taken. A medium panel keeps every button and drops the labels of its small ones, the tooltip still naming the command. A collapsed panel is one big button, its icon, name and ▾: a click drops the full panel below it, with its title bar and a pin; Esc or a click elsewhere closes it unless it is pinned, a command picked in it closes it, and near the window's right edge it shifts left to stay inside. The contextual Text Editor tab fits 1 600 pixels the same way: Spell Check and Tools collapse and Insert becomes a column of small buttons; narrower, Options goes small and Paragraph collapses. Style, Formatting and Close never shrink, and Close stays the last panel. A panel with a dialog has its launcher, the small arrow at the right of its title (`RibbonPanel.Launcher`), on the title bar of its drop-down too when it is collapsed: Paragraph opens the Paragraph dialog from either. Insert, 1 053 pixels wide (Block 110, Block Definition 207, Reference 296, Import 102, Data 146, Linking & Extraction 192), is full in a window 1 077 wide or wider; narrower, Linking & Extraction goes medium, then Data below 993 and Reference below 917, which drop the labels of their small buttons, then Import collapses below 787, Data below 746 and Linking & Extraction below 737; Block and Block Definition never shrink. At a ribbon 1 904 pixels wide no step is taken, and at 1 584, 1 424, 1 264 and 1 084 none, at 884 three, where AutoCAD takes six: our Import is 102 pixels wide where AutoCAD's is 270. Annotate, 1 550 pixels wide (Text 282, Dimensions 340, Centerlines 105, Leaders 272, Tables 246, Markup 108, Annotation Scaling 197), is full in a window 1 574 wide or wider; narrower, Annotation Scaling goes medium (its labels gone), then Tables collapses below 1 479, Markup below 1 294, Annotation Scaling below 1 247, Leaders below 1 206 and Dimensions below 995; Text and Centerlines never shrink. At a ribbon 1 904 and 1 584 pixels wide no step is taken, at 1 424 two, at 1 264 three, at 1 084 five and at 884 all six, which leaves Text and Centerlines full and the other five panels 61 pixels wide each, as AutoCAD's ribbon does; AutoCAD takes one step at 1 584 and four at 1 424 and 1 264, its panels being a little wider than ours. Each tab's steps are the `Steps` of its `RibbonStrip`, as `View:Collapsed; Clipboard:Collapsed`.

Parametric, View, Manage and Output are laid out as AutoCAD 2021's, with the sizes above, and the Import panel of Output is gone (Import is on Insert). **Parametric**, 616 pixels wide (Geometric 250, Dimensional 232, Manage 134), never shrinks: it is full in a window 640 wide. Geometric holds Auto Constrain large, the twelve constraints as three rows of four tiles, a separator, then Show/Hide, Show All and Hide All. Dimensional holds the Linear split large, Aligned large, Radius, Diameter, Angular and Convert as tiles, a separator, then Show/Hide, Show All and Hide All of the dynamic constraints. Linear's arrow drops Linear, Horizontal and Vertical (DCLINEAR, DCHORIZONTAL, DCVERTICAL), and its label follows the pick. Show All and Hide All run DCDISPLAY with Showall or Hideall (ending cleanly on an empty drawing or layout), the objects selected before selected again after it. The title Dimensional ▾ drops the two constraint modes, Dynamic Constraint Mode and Annotational Constraint Mode, which are CCONSTRAINTFORM 0 and 1: the one in force is pressed, a click puts the other in force as one undo step (as typing CCONSTRAINTFORM is), and typing CCONSTRAINTFORM moves the pressed one (`ParametricRibbonViewModel.IsDynamicMode` and `IsAnnotationalMode`). The launcher of Geometric opens Constraint Settings on its Geometric tab and that of Dimensional on its Dimensional tab (CONSTRAINTSETTINGS typed opens on Geometric, as before). Parameters Manager is a large toggle lit while the Parameters Manager palette is shown, running PARAMETERS when closed and PARAMETERSCLOSE on a second press while open. **View**, 1 211 pixels wide, is full in a window 1 235 wide or wider; it has Viewport Tools (the UCS Icon large toggle, pressed while UCSICON is on, a press running UCSICON ON or OFF), Named Views (a box 200 wide listing Unsaved View, then the views of the space shown by name, letters of either case alike, and Unsaved View alone in the Block Editor; a pick restores the view as -VIEW Restore does and records a view undo step so U restores the previous view, and the box goes back to Unsaved View when a restore is refused or leaves the view unchanged, when the view moves or is undone, or where the drawing loses the view or another drawing is shown; New View opens the New View dialog alone, as AutoCAD's NEWVIEW does: the View Manager behind it closes with it, whether New View ended by OK (the view is kept) or Cancel, and its Define window comes back to New View and not to the manager (the manager's own New… button leaves the manager open, as VIEW does); View Manager runs VIEW), Model Viewports (the Viewport Configuration split large, whose top opens Viewports (VPORTS) and whose list holds the twelve layouts of AutoCAD 2021's, Single, Two: Vertical, Two: Horizontal, Three: Right, Left, Above, Below, Vertical and Horizontal, and Four: Equal, Right and Left, each a 24-pixel picture of its tiles (filled #4A5361, edged #C9D1DB a pixel wide, drawn as geometry from `ViewportConfigurationList.Items`) before its name, and each running -VPORTS with its answers after `-VPORTS SI`, as AutoCAD's ribbon does, so that it re-tiles the whole display, the two one undo step (Four: Right and Four: Left run `-VPORTS 4Right` and `-VPORTS 4Left`); Named opens Viewports on its Named Viewports tab; Join starts -VPORTS Join, which waits for the viewport, and Restore runs -VPORTS Toggle as AutoCAD's does, one viewport and then the last configuration of several again, asking for no name; the split, Named, Join and Restore are on in model space outside the Block Editor only, and off on a layout tab or in the Block Editor), Palettes (Tool Palettes, a large toggle pressed while the Tool Palettes are shown; Properties, a large toggle pressed while the Properties panel is shown, which has left Interface; the tiles Command Line, Layer Properties, Sheet Set Manager — enabled with no drawing open, running SHEETSET / SHEETSETHIDE as a toggle with its `GhIconSheetSet.Color` icon; typed SHEETSET and SHEETSETHIDE also work with no drawing open — Quick Calculator and Design Center, each pressed while its palette is shown, and External References) and Interface (**Switch Windows**, a drop-down of the open drawings in the order of the DRAWINGS list, numbered, a tick on the current one and `*` on one with changes, a click making a drawing current; and a column of three small toggles: **File Tabs** (the [file tabs](#file-tabs), as FILETAB and FILETABCLOSE), **Layout Tabs** (the Model and layout tabs, as `LAYOUTTAB`) and Drawings; and a launcher, "Options: Display", that opens Options on Display, as AutoCAD's does). Ours follow AutoCAD's: Navigate, Views (Model and Layout, off with no drawing open or in the Block Editor) and Drafting (the five drafting toggles of the status bar, off with no drawing open). View's steps are Drafting and Navigate medium, Views collapsed, Drafting and Navigate collapsed, Named Views and Model Viewports medium, then Interface collapsed; at a ribbon 1 904, 1 584, 1 424 and 1 264 pixels wide none is taken, at 1 084 two and at 884 all eight, and Viewport Tools and Palettes never shrink. **Manage** (Customization, Applications, CAD Standards, Cleanup) and **Output** (Plot 284, Export to DWF/PDF 108; 392 wide) have no steps: every panel is full. Output's Plot holds Plot, Batch Plot (PUBLISH) and Preview large, then Page Setup Manager and Plot Stamp; it has no launcher, as the presenter has no Plot and Publish page to open. Export to DWF/PDF is one large Export split: its top runs EXPORTPDF, its list holds Export PDF, Export DWF (EXPORTDWF, greyed with a tooltip saying the presenter has no DWF writer yet) and Export (EXPORT), and the top runs the item picked last under its label Export.

The **Settings** tab has two panels. **Options** holds a large button for each tab of the Options dialog, by its name and in its order: Files, Display, Open and Save, Plot and Publish, System, User Preferences, Drafting, Selection, Profiles and OpenCAD2D; a button opens Options on that tab, its tooltip "Options › Display" and so on. The buttons are made from the dialog's own list of tabs. The arrow in the panel's title opens Options on [the tab shown last](#the-tabs), as OPTIONS does. **Tools** holds Units (UNITS, the Drawing Units dialog) and Text Style (STYLE), both grey with no drawing open, then Shortcuts and Security, which open Options on User Preferences with Command Aliases and Keys over it, and on System with Security Options over it. In a window too narrow for both panels full, Tools becomes small buttons with their labels (two columns), then Options becomes three rows of small buttons with their labels, as both are in a window 700 pixels wide; then Tools becomes one button with a list, and Options last. The names of the categories before the tabs still open their tab for `OPTIONS` callers ([above](#global-settings)).

The **Express Tools** tab stands after Plugins and the tabs plugins add, before Settings, in model space, in a layout and in the block editor, as AutoCAD 2021's after a full installation; the buttons whose commands this app does not have are left out. It has seven panels; in a window too narrow for their labels, such as one 960 wide, the small buttons of Blocks, Modify, Layout and Dimension are their icons alone, and none is left out. **Blocks**: Explode Attributes (BURST), Replace Block (BLOCKREPLACE), List Properties (XLIST), Convert to Xref (BLOCKTOXREF), Copy Nested Objects (NCOPY) and Count Blocks (BCOUNT). **Text**: the Modify Text split (Explode, TXTEXP; Change Case, TCASE; Rotate, TORIENT; Fit, TEXTFIT; Justify, JUSTIFYTEXT; the one used last stays on the top half until the app closes), Convert to Mtext (TXT2MTXT), Auto Number (TCOUNT), Enclose in Object (TCIRCLE), Text Mask (TEXTMASK) and Unmask Text (TEXTUNMASK). **Modify**: Copy Multiple (COPYM), Move Copy Rotate (MOCORO), Flatten Objects (FLATTEN), Extended Clip (CLIPIT) and Extended Offset (EXOFFSET). **Layout**: Align Space (ALIGNSPACE), Merge Layouts (LAYOUTMERGE) and List Viewport Scale (VPSCALE). **Draw**: Break-line Symbol (BREAKLINE) and Super Hatch (SUPERHATCH). **Dimension**: the Attach Leader split (QLATTACH, QLATTACHSET, QLDETACHSET), Import Style (DIMIM) and Export Style (DIMEX). **Tools**: Command Aliases (ALIASEDIT, which opens Options with Command Aliases and Keys) and System Variables (SYSVDLG). Every button runs its command, so its prompts and undo are those of the command line. With no drawing open all are greyed but Command Aliases; ALIASEDIT can then be typed too.

The **Layout** tab stands at the right end of the ribbon while a layout is current, in a floating viewport (MSPACE) too, and not in model space or in the block editor. It never becomes current by itself; where it is the current tab as model space comes back, Home takes over. It has two panels. **Layout**: the New split (New Layout, `LAYOUT New`; From Template..., `LAYOUT Template`) and Page Setup (PAGESETUP). **Layout Viewports**: the Rectangular split (Rectangular, Polygonal and Object, `-VPORTS`; the one used last stays on the top half until the app closes), Named (`-VPORTS NAmed`, which asks `Enter view name to insert or [?]:` where AutoCAD opens the Viewports dialog, so the panel has no launcher), Clip (VPCLIP) and the Lock split (Lock and Unlock, `-VPORTS Lock ON` and `OFF`, which ask `Select objects:`, a selection made before not being taken, as in AutoCAD 2021).

The contextual Hatch Creation tab, shown while HATCH or GRADIENT runs (HPDLGMODE 2), and the Hatch Editor tab, shown while hatches are selected, are green as the Array tab is: Boundaries, Pattern, Properties, Origin, Options and Close, described with the hatch commands in [the commands](editing.md#the-commands). The Hatch dialog stays for HPDLGMODE 1 and for the Hatch Settings button of Options.

The contextual Image tab, shown while images alone are selected, is green as the others are: Adjust (Brightness, Contrast and Fade, sliders and boxes from 0 to 100, greyed for a bitonal picture), Clipping (Create Clipping Boundary, Remove Clipping), Options (Show Image, Transparency, and the Frame box of IMAGEFRAME) and Close Image, described with the raster types in [the commands](editing.md#the-commands).

The contextual PDF Underlay tab, shown while PDF underlays alone are selected, is green as the others are: Adjust (Fade and Contrast, sliders and boxes from 0 to 100, Monochrome and Adjust colors for background), Clipping (Create Clipping Boundary, Remove Clipping), Options (Show Underlay, the Frame box of PDFFRAME, Underlay Layers) and Close PDF Underlay, described with PDFATTACH in [the commands](editing.md#the-commands).

A contextual tab has no panels that shrink. Where it is wider than the window, as Hatch Editor is in a window 1 280 wide, a
bar appears under it: drag the bar, or turn the mouse wheel over the tab, to reach the rest.

With DYN on, dynamic input works at the cursor as AutoCAD 2021's: what is typed and what is asked show 18 pixels right of the crosshair and 14 below it, and follow it, while the command line keeps its own copy of every prompt and every key. At the Command prompt the box opens with the first key, "REC", and the AutoComplete list opens under it after the delay, ranked as the command line's, whose own list stays closed; Enter runs the row highlighted, a click on a row runs it and a click on the canvas closes it. In a command the box shows the prompt as AutoCAD words it, "Specify next point or", and a ↓ where the prompt has options: ↓ opens their menu at the cursor, one keyword a row, where the arrows move, Enter or a click picks one, Esc closes the menu alone and a key typed closes it and goes into the field. At a point prompt the box has two fields, X and Y; with a base point they are relative to it, as DYNPIFORMAT 0, so RECTANG's other corner shows 1 200.00 and 800.00 for a corner 1 200 by 800 from the first. # typed first makes a value absolute and @ relative: at a first point, where there is no base point, "@100", Tab, "50" counts from the last point, as typed "@100,50" does. At a second point the fields are dimensional input instead, the two fields alone with no dimension line, extension lines or angle arc drawn: the length beside the middle of the rubber band, 8 pixels off it on its left as it runs from the base point, and the angle 50 pixels along the band from the base point, 8 pixels off it on the other side, so that neither covers the band. The box of the prompt never hides a field: where it would, as when it stands left of a cursor by the canvas's right edge, the length moves to the band's other side or the box moves up or down clear of the fields, whichever moves less. That is the next point of LINE and PLINE, the second point of ARC, of CIRCLE's 2P, of ELLIPSE's axis, of POLYGON's edge, of XLINE and RAY, of MOVE, COPY and STRETCH, of OFFSET's distance shown by two points, and of a grip moved, and of a grip stretched where it has no dimensions of its own (see below); and, as AutoCAD 2021's pointer input takes a second or next point in polar form by default, the second and third points of CIRCLE's 3P, each from the point before, its first point X and Y as any first point, the second point of MIRROR's line, of ROTATE's and SCALE's Reference by two points, of ALIGN's destinations, of BREAK's First point, of DIST, of TEXT's Align and Fit, of DIMLINEAR's and DIMALIGNED's second extension line, of DIMCONTINUE and DIMBASELINE, the endpoints of an angle in MEASUREGEOM and DIMANGULAR, and the next points of AREA and of REVCLOUD's Polygonal. The corner of a box, as RECTANG's other corner, ZOOM's window, MTEXT's or REVCLOUD's Rectangular, and the location of a dimension line or a leader keep the X and the Y from the base point. A point that a plugin, a tool, a jig, AutoLISP's getpoint or a program's pick asks from a base point shows the length and the angle too, as AutoCAD 2021's pointer input does for a second point (from (0, 0) with the cursor at (30, 40): 50.00 and 53.1), and the other corner of getcorner or GetCorner keeps X and Y. The kind of the question goes before its words, so GetPoint or getpoint asking "Corner of the wall" from a base point shows the length and the angle, with a line to the cursor and no rectangle; a command a tool runs and pauses shows the fields it shows when typed. Tab locks the field typed into, drawn with a lock, and moves to the other; a comma moves from X to Y and a < from the length to the angle; a comma typed at a second point turns the length and angle fields into X and Y, so "100,50" shows 100 and 50 rather than an angle of 50. Enter takes the point from the locked fields and the cursor's value in the other, and a coordinate typed whole, "500,300", "400<90", "#1'2\",3'4\"" or "#10<45d30'", is relative to the base point unless # comes first; fields and whole coordinates parse lengths and angles in the drawing's LUNITS and AUNITS (feet-inch, fractions, DMS, grads, radians and bearings). A prompt for a distance from a known point shows the length field alone, as the radius of CIRCLE or POLYGON and ELLIPSE's distance to the other axis, and a prompt for an angle from one the angle field alone, as ROTATE's and that of a grip's ROTATE mode, by the grip; a number typed shows in the field and Enter gives it to the command. SCALE's factor keeps the one box, pointer input only as AutoCAD's, showing the factor alone (0.50 with the cursor 0.5 from the base point), and so does a grip's SCALE mode. A grip stretched shows the object's own dimensions rather than the distance from the grip, as AutoCAD 2021's DYNDIGRIP and DYNDIVIS set it, for the end of a line, a vertex of a polyline (light or 2D), an end of an arc and a quadrant of a circle. DYNDIGRIP is a sum of bits, 1 the resulting length, 2 the change in length, 4 the absolute angle, 8 the change in angle and 16 the radius of an arc or a circle (31 by default); DYNDIVIS says how many show, 0 the one Tab has reached, 1 that one and the next (the default) and 2 all that DYNDIGRIP names, as AutoCAD 2021 does. Tab goes through them segment by segment: the length, the angle, the change in angle and the change in length, then round again. A line starts at its change in length, a vertex, an arc and a circle at their first field. A line from (0, 0) to (100, 0) with its end grip taken to (150, 0) shows "Length change 50.00" and "Length 150.00" (with DYNDIVIS 2 "Length 150.00", "Angle 0.0°", "Angle change 0.0°" and "Length change 50.00"), where it showed the 50.00 from the grip; the angle is that of the line as it runs from its start to its end. A vertex shows the segment before it and then the one after it, each its length, change in angle and change in length ("Length (before)", "Angle change (before)", "Length change (before)", then "(after)"), with no angle of its own, as AutoCAD 2021 gives it, an arc segment measured along its arc; an arc's end shows "Length change" and "Radius", a circle's quadrant "Radius" and "Radius change". Tab goes from field to field through all that DYNDIGRIP names, and a number typed into a field is locked, drawn with a lock, and holds the grip: a length of 200 holds the end 200 from the end kept, towards the cursor; an angle holds the segment at that angle at the cursor's distance; a length and an angle the point they name; the two lengths of a vertex the point where its segments meet that lies nearest the cursor; a radius typed sets a circle's, and an arc's holds its end on the circle of that radius through the arc's other end and its middle (a length change typed runs the end round the arc as it is). A plain number typed goes into the field Tab has reached, where it was a distance along the rubber band. One number is held for each dimension, as AutoCAD 2021 holds them: a length and the change in length of one segment are one, so are an angle and the change in angle, the later number takes the earlier's place, and both fields show the lock. A change in length typed while that length is held is added to it, as in AutoCAD: a line of 100 with the change 5 held takes 7 as the change 12, 112 long; a change in angle is counted from the angle the line has. At most two numbers are held: a third, which only a vertex can be given, lets the oldest go (our choice). Enter or a click takes the point held. A radius of 0 of a circle's quadrant, typed as the radius or as its change, ends the command with the circle as it was, as AutoCAD 2021 does. Another number that names no point (a radius below 0, a change in length that leaves a line no length, an arc radius too small to pass through its other end and its middle, two lengths whose circles do not meet) is refused in AutoCAD's words, "Value must be positive and nonzero." or "*Invalid*": Tab does not lock it, it holds nothing so the grip follows the cursor, and Enter leaves the prompt waiting with the object as it was and the text still in its field, selected, so that what is typed next takes its place and the cursor moving puts the field's value back, as AutoCAD 2021 does, the field framed meanwhile 2 pixels thick in the red of problem texts with the refused text white on the accent; a click that takes the point takes the text away; a word the prompt refuses stays in its field the same way. A change in length or a length of nought, which AutoCAD takes and ends with a line of no length, is refused too. With DYNDIGRIP 0 or with no bit that the object has, and for a grip that has no dimensions of its own (a middle, a centre, two hot grips, a base point given elsewhere), the length and the angle from the grip show as before. The fields stand in one list beside the middle of the rubber band, with no dimension line drawn. The angle field counts from the X axis of the UCS turned by ANGBASE wherever it shows: ROTATE's new angle after Reference too, which AutoCAD's help calls "a new, absolute angle", and the next point of PLINE after an arc segment; Autodesk's help names no field counted from a reference line. An angle override typed, `<30` at LINE's next point, shows in the angle field locked, 30 wherever the cursor is, until the point is given; a length typed then runs along it. The fields measure to the point the rubber band ends at, not to the cursor: with an endpoint snapped, or ortho or polar holding the band, the length and the angle are those of that point and the length stands by the middle of the band to it; a distance typed alone and Enter go along that band too, as on the command line. With ortho on, LINE's next point from (1 000, 1 000) with the cursor at (1 300, 1 400) shows 400 and 90, and 300 typed ends the line at (1 000, 1 300). A field that holds a number holds the rubber band, the preview and a click with it: with 300 locked as the length of a line from (1 000, 1 000) and the cursor at (1 300, 1 400), 500 away, the preview and a click end at (1 180, 1 240), and 250 typed at CIRCLE's radius draws the preview 250 in radius wherever the cursor is. Esc at the Command prompt clears what is typed and the list at once and writes *Cancel*; in a command it cancels it. With DYN off the cursor carries nothing and the command line does all of it. With Window selection method on Both (PICKDRAG 2, the default), click at one corner and click at the other for a box, or press on nothing and drag round the objects for a lasso: drawn clockwise it is a window, counter-clockwise a crossing.

Shift held while a command asks for a point turns ORTHO about for as long (AutoCAD 2021's temporary override key): with ORTHO off, the cursor is held on the axis through the base point; with it on, the cursor is free, and POLAR is left as it is. TEMPOVERRIDES 0 switches the key off (1, on, at first).

A pan or a zoom with nothing selected writes the View rows of Properties (Center, Height, Width) and no other, where it built the whole panel again (about 40 ms a step, now under 1 ms).

F12 (DYN) shows the prompt, the cursor's coordinates or its distance and angle from the base point, and what you type beside the cursor; Drafting Settings (DSETTINGS) › Dynamic Input sets it on or off at start. Ctrl+9 hides or shows the command line; typing still reaches it while hidden. Ctrl+1 shows Properties when it is hidden and hides it when it is shown while a drawing is open, as AutoCAD's (on the start screen Properties is hidden and Ctrl+1 leaves its saved state alone), and Ctrl+2 does the same for the Drawings list and Ctrl+3 for the whole ribbon (its tabs and panels; the canvas takes the room); all three are rows of Options › User Preferences › Command Aliases and Keys (PROPERTIES, DRAWINGS and RIBBON) and can be given other keys. A settings file saved before Ctrl+2 or Ctrl+3 existed gets it once when it is read, if the key and its command are both unbound; the file lists the default keys it has seen, so a key cleared afterwards stays cleared. Typed, PROPERTIES still shows Properties and PROPERTIESCLOSE hides it when a drawing is open (both are off on the start screen, where Properties is hidden), and RIBBON shows the ribbon and RIBBONCLOSE hides it, as AutoCAD's, with or without a drawing open. COMMANDLINE (`CLI`) shows the command line and COMMANDLINEHIDE hides it, as Ctrl+9 does. HIDEPALETTES (`POFF`) hides the Drawings list, the command line and the [palettes](#palettes-that-float-or-dock), docked and floating, QuickCalc and the Layer Properties Manager among them, remembering which were shown, and SHOWPALETTES (`PON`) shows those again and closes nothing opened since; Ctrl+Shift+H does the one or the other, and the ribbon stays as it is. QUIT (`EXIT`) closes the window as its x does, asking once about the drawings with changes not saved. -OSNAP (`-OS`) writes `Current osnap modes: End,Mid` (the rarer ones as AutoCAD 2021 names them: `Near`, `Gcen`, `App Int`) and asks `Enter list of object snap modes:`; END,MID or NONe replaces the object snaps that are on (each by its first three letters or a longer start of its word), a name that is none of them says `Invalid object snap modes.` and is asked again, and whether OSNAP is on is left as it is; OSNAP itself still asks ON or OFF, and OS opens Drafting Settings. Except for Properties (`Ctrl+1`, `PROPERTIES` and `PROPERTIESCLOSE`), these work with no drawing open. `--dialog color` and `--dialog truecolor` draw Select Color in screenshot mode, `--toggle DYN` switches dynamic input, and `--type REC` types text left unsent with its AutoComplete list, `--type {Down}` the options menu of the prompt.

The status bar sits in three columns so the right-hand controls (coordinates, `MODEL`/`PAPER`, drafting toggles, scale and viewport lock) never move or clip even at the window's minimum width of 960 pixels with many layouts: each Model or layout tab caps at 160 pixels with an ellipsis and full-name tooltip, `SpaceTabsPanel` keeps `Model` and the active tab visible and shows a double-chevron overflow button (`<n> layouts: show them all`) that opens an upward scrollable list of all spaces in tab order with unshown tabs marked `hidden`, and the middle column caps status text and notes at 160 pixels (and the progress label at 120 pixels while the progress meter replaces the status text).

Right-clicking a layout tab opens the layout tab menu: **New Layout** (`LAYOUT New`), **From Template…** (`LAYOUT Template`), **Delete**, **Rename**, **Move or Copy…**, **Select All Layouts**, **Activate Previous Layout**, **Activate Model Tab**, **Page Setup Manager…**, **Plot…**, **Import Layout as Sheet…** (enabled when a writable sheet set is open in the Sheet Set Manager), **Export Layout to Model…** (greyed, `Not built yet.`), **Hide Layout and Model tabs** (`LAYOUTTAB` `0`, saved under `appearance` › `showLayoutTabs`, on by default), and **Dock above Status Bar** (or **Dock inline with Status Bar** when docked above, saved under `appearance` › `layoutTabsAbove`, off by default, moving the tabs into their own 24-pixel row above the status bar with the same overflow button). Right-clicking the **Model** tab leaves out the layout-only items (Delete, Rename, Move or Copy…, Activate Model Tab, Import Layout as Sheet…, Export Layout to Model…); while the tabs are hidden, right-clicking `MODEL`/`PAPER` on the status bar offers **Display Layout and Model Tabs** (`LAYOUTTAB` `1`). Items act on the tab right-clicked (or the chosen layout set), not the active space, and editing items end any running command first. Double-clicking a layout tab (or choosing **Rename**) swaps the tab's label for an inline monospace box (90 pixels wide at least, name selected): Enter runs `LAYOUT Rename` in one undo step, Esc or losing focus unchanged drops it, and a taken or invalid name writes AutoCAD's refusal to the command line while keeping the box open. **Select All Layouts**, Ctrl+click and Shift+click mark a chosen layout set (Model is never chosen; a plain click clears it) used by **Delete**, **Move or Copy…** and **Plot…** (multi-tab **Plot…** opens **Publish** pre-filtered to those layouts). **Delete** confirms first (`The selected layouts (Layout2, Layout3) will be permanently deleted.`, OK/Cancel) and deletes the chosen set in one undo step; deleting the last remaining layout replaces it with a new `LayoutN` (for example, deleting `Layout1` alone leaves `Layout2`) as `LAYOUT Delete` does. **Move or Copy…** opens the 300-pixel **Move or Copy** dialog listing every layout in tab order plus `(move to end)` and a **Create a copy** check (`Layout1 (2)`, `Layout1 (3)`). Dragging a layout tab 8 pixels or more along the strip shows a 2-pixel blue insertion bar and reorders the tab (or chosen set) in one `TABORDER` undo step saved in each layout's `TabOrder` (group 71); Model never moves and nothing lands before Model. A tab dragged and let go on itself moves nothing and is shown, as a click shows it.

The status bar starts as AutoCAD 2021's does, in AutoCAD's control order: Coordinates, `MODEL`/`PAPER`, `GRID`, `SNAP` ▾, `DYN`, `ORTHO`, `POLAR` ▾, `ISODRAFT` ▾, `OTRACK`, `OSNAP` ▾, `LWT` (shown by default, though AutoCAD hides it), `SC` and `QP` (hidden by default; `QP` sits with the toggles, where AutoCAD 2021 puts it after the scale), a divider, Annotation Visibility (`ANNOALLVISIBLE`, shown where the scale is), AutoScale (`ANNOAUTOSCALE` sign, shown where the scale is), the scale, a divider, Isolate Objects (lightbulb turning red `#F2584B` on `#3A1E1C` while objects are isolated or hidden), the viewport lock padlock, Clean Screen (`CLEANSCREENON`/`CLEANSCREENOFF`, lit while on with the status bar kept visible), and Customization (`≡`). SNAP and ORTHO start off (SNAPMODE 0, ORTHOMODE 0), POLAR, OTRACK and OSNAP on (AUTOSNAP 63, OSMODE without 16384), and DYN as the settings file says, on by default (DYNMODE 3). SNAP, GRID, ORTHO and the lineweights are each drawing's own, as AutoCAD keeps SNAPMODE, GRIDMODE, ORTHOMODE and LWDISPLAY in the drawing: a drawing opened shows SNAP and GRID, and their spacing, from its `*Active` viewport, ORTHO from its `$ORTHOMODE` and its lineweights from its `$LWDISPLAY`, and its tab shows them again whenever it is shown, while POLAR, OTRACK, OSNAP and DYN stay the window's, as AutoCAD keeps them in the registry. A drawing with a snap of 2.5 by 5 and a grid of 10 by 20 steps the cursor by 2.5 across and 5 up, and draws its grid lines 10 apart across and 20 up, every fifth the stronger (GRIDMAJOR 5); a grid spacing of nought takes the snap's, as GRIDUNIT 0 does. A drawing that has no such value takes the window's: SNAP and ORTHO off, GRID as Options › OpenCAD2D › Start-up says and the lineweights as the settings file says, a spacing of 10; a new drawing is given the grid of Options › OpenCAD2D › Start-up. Switched, by the status bar, F7 to F9, the commands, the variables or Drafting Settings, each is written into the drawing shown, and the snap spacing too, as AutoCAD saves them, so that a save keeps them. Right-clicking any status toggle (except `ORTHO` and `QP`, which have no menu) or clicking the 12-wide ▾ arrow on `SNAP`, `POLAR`, `ISODRAFT` and `OSNAP` opens its menu: `GRID` offers Grid Settings… (Snap and Grid), `SNAP` offers Polar Snap / Grid Snap (`SNAPTYPE` 1/0) and Snap Settings…, `POLAR` lists AutoCAD's eight increment angles (90 down to 5, plus any custom `POLARANG` as a ninth ticked row before the separator) — picking an angle sets `POLARANG` and turns `POLAR` on (with `ORTHO` exclusion) — and Tracking Settings…, `ISODRAFT` offers Isoplane Left / Top / Right (`SNAPISOPAIR` 0/1/2, setting `SNAPSTYL` 1), `OTRACK` offers Object Snap Tracking Settings… (Polar Tracking), `OSNAP` lists the fourteen snaps and Object Snap Settings… (OSNAP, OS and DDOSNAP always on the Object Snap tab; DSETTINGS, DS and SE on the tab used last) with AutoCAD's six 2D tabs: Snap and Grid, Polar Tracking, Object Snap, Dynamic Input, Quick Properties and Selection Cycling (Object Snap Tracking On (F11) among them), `DYN` offers Dynamic Input Settings…, `LWT` offers Lineweight Settings… (`LWEIGHT`), and `SC` offers Selection Cycling Settings…; every settings item opens transparently without ending a running command, and every menu pick echoes its variable line on the command line (such as `POLARANG 45`). Isolate Objects opens a menu of Isolate Objects, Hide Objects and End Object Isolation (`ISOLATEOBJECTS`, `HIDEOBJECTS`, `UNISOLATEOBJECTS`). The Customization (`≡`) menu lists 19 checkable rows that stay open across clicks and save hidden item names (sorted) in `GlobalSettings.StatusBarItems` (`panels` › `statusBarItems`, defaulting to `Quick Properties` and `Selection Cycling`). When the window is too narrow for the least layout tab set (`Model`, active tab, overflow and `+`), the status bar hides `Clean Screen`, `AutoScale`, `Annotation Visibility`, `Isolate Objects` and `LineWeight` right to left and marks them `no room` in Customization without ever hiding the drafting toggles. OTRACK on the status bar, before OSNAP and on as in AutoCAD, switches object snap tracking: at a point prompt, a rest of half a second on a snap point acquires it, marked by a small cross, and the cursor is then held on the level and upright lines through it (every polar angle while POLAR is on) and where two of them cross, the lines drawn dotted. EXT, PAR, APP (or APPINT) and INS typed at a point prompt take Extension, Parallel, Apparent Intersection and Insertion for that point alone. A POINT is a node. `ObjectSnap.Override` takes snaps for the next point alone, whether OSNAP is on or not, as END typed at a prompt does; `CadSnapMarker` gives each kind's marker as strokes in pixels, 9 across.

The snap and the grid are laid from SNAPBASE and turned by SNAPANG, each drawing's own from its `*Active` viewport, as AutoCAD 2021 keeps them, and set by SETVAR or typed alone: SNAPBASE a point, SNAPANG an angle in the drawing's angle units, kept from nought up to a whole turn (400 is kept as 40, -30 as 330), GRIDMAJOR 1 to 100 ("Requires an integer between 1 and 100."), SNAPSTYL 0 or 1 ("Requires 0 or 1 only.") and SNAPISOPAIR 0 to 2. A snap of 10 turned by 30 degrees puts the cursor at (9, 4) on (8.6603, 5); ortho holds the cursor along the turned axes, the polar angles are counted from SNAPANG, the crosshair is drawn along it, and the grid is drawn through SNAPBASE along it, a major line every GRIDMAJOR; zoomed out until its lines come within 6 pixels, the grid shows its major lines alone, then 2, 5, 2 and on times them. SNAPSTYL 1 makes the snap isometric: its points lie where the 30, 90 and 150 degree lines cross, as far apart along each as the vertical spacing, which the drawing keeps halved, as AutoCAD does (SNAP Style Isometric 5 in AutoCAD keeps 8.6603 by 2.5); SNAP typed then asks the vertical spacing, and 3 keeps 5.1962 by 1.5. Ortho, the crosshair and the grid follow the plane SNAPISOPAIR names: Left on the 90 and 150 degree axes, Top on 30 and 150, Right on 30 and 90. ISOPLANE says "Current isoplane: Left", asks "Enter isometric plane setting [Left/Top/Right] <Top>:", Enter taking the next, and F5 or Ctrl+E turns to the next at any time, a command running going on, writing "<Isoplane Top>". A point typed is taken as typed, neither snapped nor held by ortho, as in AutoCAD.

The Snap and Grid tab of Drafting Settings is AutoCAD 2021's, the dialog 680 by 540 on every tab with `Options…` at the left of the footer (opening Options on the Drafting tab while Drafting Settings stays open underneath). On the left: Snap On (F9); Snap X and Y spacing (SNAPUNIT) with Equal X and Y spacing, ticked as the dialog opens where the snap and the grid are each as wide as high, which copies a spacing typed in an X box to its Y box and back; Polar distance (POLARDIST); Grid snap or PolarSnap (SNAPTYPE), and Rectangular or Isometric snap (SNAPSTYL). On the right: Grid On (F7); the dotted grid in 2D model space, the Block editor and Sheet/Layout (GRIDSTYLE 1, 2 and 4); Grid X and Y spacing (GRIDUNIT, nought taking the snap's) and Major line every (GRIDMAJOR); Adaptive grid, Allow subdivision below grid spacing, Display grid beyond Limits and Follow Dynamic UCS (GRIDDISPLAY 2, 4, 1 and 8). PolarSnap greys the snap spacing, Equal X and Y spacing and the snap style and opens Polar distance; the isometric snap greys the X boxes and Equal X and Y spacing, and the Y boxes show the full vertical spacing, twice what the drawing keeps: a snap of 8.6603 by 2.5 shows 5, and 10 typed there writes 17.3205 by 5, as SNAP Style Isometric 10 does, the grid the same way, nought kept nought. Allow subdivision is greyed, and kept, while Adaptive grid is off. Apply and OK write the values changed, the drawing's into its `*Active` viewport and SNAPTYPE, POLARDIST and GRIDSTYLE into the settings file, as AutoCAD keeps them in the registry. A box refused is edged in red, the caret put in it and the reason said at the foot, nothing written: "The snap spacing must be a number above nought.", "The polar distance must be a number.", "The grid spacing must be a number, nought or above.", AutoCAD's "Requires an integer between 1 and 100." for Major line every, "The distance must be a whole number from 0 to 400." for Quick Properties and Selection Cycling distances, and "The rows must be a whole number from 1 to 30." for Quick Properties minimum rows; a grid spacing typed below nought is taken as its size, as AutoCAD's GRIDUNIT takes -1,1 as 1,1, and a polar distance below nought is kept, as SETVAR POLARDIST keeps -1, so that the dialog opened over it OKs as it is. The Dynamic Input tab toggles Pointer Input (DYNMODE bit 1) and Dimension Input where possible (DYNMODE bit 2) while keeping DYNMODE's sign, and Dynamic Prompts (DYNPROMPT, 0 or 1, default 1, saved in `canvas.dynamicPrompt`), with static preview pictures and greyed Pointer/Dimension `Settings…`, `Show additional tips with command prompting` and `Drafting Tooltip Appearance…` controls ("Not built yet"). The Quick Properties tab controls QPMODE's sign and 1 (all objects) / 2 (only kinds with their own list), QPLOCATION 0 (cursor-dependent quadrant and 0–400 px distance, default Top-Right and 50) / 1 (static), and collapse automatically with minimum rows 1–30 (default on, 3). The Selection Cycling tab controls SELECTIONCYCLING's sign and 2 (list box) / 1 (Shift+Space only), cursor-dependent (quadrant and 0–400 px distance, default Top-Right and 25) or static placement, and the "Selection" title bar (default on). With SNAP on and PolarSnap chosen, a point held on a polar angle from the base point is taken a whole number of POLARDIST from it, or of the snap X spacing where POLARDIST is nought: with 250, a line from (1 000.3, 1 000.6) to a cursor at (1 620, 1 000.9) ends at (1 500.3, 1 000.6); off a polar angle the cursor goes free and the grid is not snapped to. PolarSnap steps along the lines of object snap tracking too, from the point acquired: with 25, a cursor 37 along the level line from a point acquired is taken 25 along it.

The grid is drawn by GRIDSTYLE and GRIDDISPLAY, as AutoCAD 2021's help describes them. GRIDSTYLE 1 draws it in model space as dots where its lines would cross, 2 in the Block Editor, 4 in the layouts; the grid is drawn in model space, the Block Editor and a layout's paper space. A layout's paper space has a snap and a grid of its own, as AutoCAD 2021's: GRID, SNAP, F7, F9 and every snap and grid variable typed there (GRIDMODE, GRIDUNIT, GRIDDISPLAY, GRIDMAJOR, SNAPMODE, SNAPUNIT, SNAPBASE, SNAPANG, SNAPSTYL, SNAPISOPAIR) set the sheet's, kept in the viewport 1 of the layout, and model space's is left as it was, each shown again with its space: GRIDUNIT 3,3 typed in Layout1 writes 3 by 3 into its viewport 1, model space's GRIDUNIT still reading 4,6 there. The sheet's grid is drawn on the paper 8 and 18 per cent darker than it, by the spacing, major lines, GRIDDISPLAY bits, base point, angle and isometric plane of that viewport (10 by 10, every 5 and 3 from the paper's origin where the layout has none yet), within the layout's limits without 1, and the snap on the paper steps by its spacing. Through a viewport (MSPACE) the snap and grid are that viewport's own, set and switched there as AutoCAD 2021 keeps them, the sheet's and model space's left as they were: GRID 9 through Layout1's viewport writes 9 by 9 into it. Its grid is drawn inside its frame alone, laid in model space as the viewport shows it, turned with a twisted view, within LIMMIN and LIMMAX without 1, and no paper grid is drawn then; a viewport of the room at 1:500 with a grid of 1 000 draws a line every 2 units of paper. A viewport whose grid is on draws it in its frame whether it is worked through or not, on the paper and through another viewport, as AutoCAD 2021 keeps a grid by viewport, F7 and GRID switching that of the space shown alone. Through a viewport the grid is model space's, in dots by GRIDSTYLE 1 (2D model space) and not by 4 (layouts). A twisted viewport keeps its grid within LIMMIN and LIMMAX as they are turned on the sheet: through a viewport at 1:500 twisted by 30 degrees, with limits 2 000 by 2 000 about the middle of its frame, the line 900 above the middle is drawn, 0.9 of paper across from it, and the line 1 400 above it is not. U and REDO show the snap and grid the drawing holds again, of model space and of each viewport, as AutoCAD's UNDO takes back a snap or grid set, GRID and SNAP being a step each and F7 and F9 joining the step of the command before them (see [the command line](editing.md)): after a line drawn and GRID 50 typed through a viewport, U takes GRID 50 back and shows that viewport's grid off and of the spacing it had, the line staying until the next U. GRIDDISPLAY without 1 keeps the grid of model space within LIMMIN and LIMMAX; without 2 it is not thinned out as the view zooms out, and not drawn at all where its lines would come within 6 pixels, as AutoCAD shows no grid too dense, and the command line says "Grid too dense to display" once as the grid comes on, or the view or the spacing goes to where it is too dense, not again at each redraw; 4 with 2 adds lines between as the view zooms in, a fifth of the spacing apart with GRIDMAJOR 5, so that a grid of lines 60 pixels apart is drawn every 12; 8, following the dynamic UCS, is kept and written into the drawing but not drawn by, as AutoCAD 2021 writes GRIDDISPLAY 8 into its `*Active` viewport (group 60) and has no dynamic UCS in a plan. Object snap tracking follows the snap: its level and upright lines from a point acquired run along the axes turned by SNAPANG (with 30 degrees at 30, 120, 210 and 300), or along those of the isoplane (on the top plane at 30, 150, 210 and 330), and the polar lines from the base point are turned by SNAPANG too, as the polar angles are.

SNAP and GRID typed ask as AutoCAD 2021 does, checked in its console. SNAP: "Specify snap spacing or [ON/OFF/Aspect/Legacy/Style/Type] <10.0000>:", Aspect left out while the snap is isometric; the spacing offered is A where the X and Y spacings differ, and Enter then takes Aspect. A spacing, Enter, Aspect ("Specify horizontal spacing <10.0000>:", "Specify vertical spacing <10.0000>:"), Legacy ("Maintain legacy behavior of always snapping to the grid? [Yes/No] <No>:", SNAPGRIDLEGACY, kept in the settings file as AutoCAD keeps it in the registry: Yes holds the cursor on the snap grid with no point asked too, so that with SNAP on the crosshair, the coordinates of the status bar, the object under the cursor and a click or a box corner go from one grid point to the next, a click at (1 130, 70) over a snap of 500 picking the line through (1 000, 0); No, as by default, holds it only while a point is asked), Style and Type all turn SNAP on, OFF alone off; nought or less is refused with "Value must be positive and nonzero." and text with "Requires numeric distance, two points, or option keyword.", both asked again. Style asks "Enter snap grid style [Standard/Isometric] <S>:": Isometric then "Specify vertical spacing <10.0000>:", a snap of 10 by 10 with a grid of 4 by 6 turning into a snap of 8.6603 by 2.5 for 5 and a grid of 10.3923 by 3, as AutoCAD keeps them; Standard then "Specify snap spacing or [Aspect] <5.0000>:", the grid taking twice its kept Y spacing, 6 by 6. Type asks "Enter snap type [Polar/Grid] <Grid>:", and Polar "Enter polar snap tracking distance <0.0000>:" (SNAPTYPE, POLARDIST). GRID: "Specify grid spacing(X) or [ON/OFF/Snap/Major/aDaptive/Limits/Follow/Aspect] <10.0000>:", Aspect left out while the snap is isometric, where the spacing typed is the vertical one (1 keeps 1.7321 by 0.5); 2x is twice the snap spacing, 0 or Snap takes the snap's; below nought is refused with "Value must be positive.", other text with "Requires a distance, numberX, or option keyword.". Major asks "Enter the number of grid divisions per major grid line <5>:", aDaptive "Turn adaptive behavior on [Yes/No] <Yes>:" and, where Yes, "Allow subdivision below grid spacing [Yes/No] <No>:", Limits "Display grid beyond Limits [Yes/No] <Yes>:", Follow "Follow dynamic UCS [Yes/No] <No>:", Aspect "Specify the horizontal spacing(X) <10.0000>:" and "Specify the vertical spacing(Y) <10.0000>:"; every answer but OFF turns GRID on.

The variables of the snap and the grid are set by SETVAR or typed alone, refused in AutoCAD's words. SNAPUNIT takes a point of two spacings above nought, 0,5 and -1,1 getting "Cannot set SNAPUNIT to that value." and ending; with an isometric snap it reads the Y doubled and keeps what is typed, so that 4,6 reads 4,12, as AutoCAD does. GRIDUNIT takes nought and drops a sign, -2,3 kept as 2,3. Text where a point is asked gets "Invalid 2D point.", asked again; a number alone is a distance from the last point towards the cursor, as AutoCAD 2021 takes GRIDUNIT 5, SNAPUNIT 5 and SNAPBASE 5: with the last point at (10, 20) and the cursor at (13, 24), GRIDUNIT 5 is 13,24. A point typed at SETVAR is the variable's value, not a point given, and leaves the last point where it was, as AutoCAD 2021 leaves LASTPOINT: after ID 10,20, SNAPBASE 3,4 and GRIDUNIT 6,7, SNAPUNIT @2,3 is 12,23. POLARDIST takes a distance of either sign, -1 kept as -1 and stepping by the snap X spacing, or two points, "Enter new value for POLARDIST <0.0000>: 0,0" then "Specify second point: 3,4" keeping 5; text gets "Requires numeric distance or two points.". SNAPGRIDLEGACY takes 0 or 1 ("Requires 0 or 1 only."), as SNAP Legacy sets it. SNAPTYPE takes 0 or 1 ("Requires 0 or 1 only."), GRIDSTYLE 0 to 7, GRIDDISPLAY 0 to 15 and SNAPMODE 0 to 2 ("Requires an integer between 0 and 7.", text and 2.5 refused the same way): SNAPMODE 2, which AutoCAD takes and reads back though its help lists only 0 and 1, turns SNAP on and reads 2 until SNAP is switched, each space keeping its own as AutoCAD 2021 keeps it by viewport (model space, a layout's paper and each viewport worked through): SNAPMODE 2 set in model space reads 2 there again after SNAPMODE 1 set on the paper of Layout1; AutoCAD 2021 saves it as SNAP on (group 75 of the `*Active` viewport written 1), and so does the window, no other setting changing with it. LWDISPLAY is shown as OFF or ON, "Enter new value for LWDISPLAY <OFF>:", and takes 0, 1, ON or OFF, anything else getting "Requires 0 or 1 only, or option keyword.".

### The ribbon icons

The icons of the ribbon are drawn in colour, one drawing for each command, in the look of AutoCAD 2021's dark ribbon (light lines, blue and teal accents, yellow for the new or selected part, red for delete) and never copied from it: each was drawn here from the program's own line icons. Every icon is a `RibbonIcon` with two drawings on a 32 by 32 grid: the large one for a button 32 pixels wide (the big buttons, the collapsed panels), its lines 2 units thick, and the small one for a button 16 pixels wide (the small buttons, the tiles, the rows of a slide-out and the Quick Access Toolbar), drawn at half scale so that its lines are 1 pixel thick. Lines run on whole pixels, with square ends and mitred corners; a drawing is clipped to its 32 by 32 grid, so a sharp corner never reaches the next button.

An `IconView` given an `Icon` picks the drawing by the pixels the slot has on the screen: the small one while the slot is under 24 pixels (16 at 100 % and 125 %), the large one from 24 up (a slot of 16 at 150 % is 24 pixels, so it shows the large drawing at 0.75, its lines 1.5 pixels). At 100 % every line is therefore exact. A disabled button draws its icon at 45 % opacity, so the colours stay readable. There is no light theme; the seven colours are brushes of the theme (`GhIconInk`, `GhIconGrey`, `GhIconBlue`, `GhIconTeal`, `GhIconYellow`, `GhIconRed`, `GhIconGreen`, with the matching `...Color` values in `Themes/Dark.xaml`), so one could swap them.

| Colour | Hex | What it draws |
|---|---|---|
| Ink | `#E6EBF0` | the object the command makes or acts on: lines, frames, letters |
| Grey | `#8E99A8` | the original or reference geometry: what a Move leaves behind, extension lines |
| Blue | `#4DA3FF` | points and grips, arrows of motion, boundaries and cutting edges, the base point |
| Teal | `#2BC4B4` | windows, palettes, documents, viewports and constraints |
| Yellow | `#F5C242` | the new or resulting part, the selection, the copy, the hatch, the pencil |
| Red | `#F2584B` | delete, erase, cut, remove, markup (a revision cloud), close |
| Green | `#45C45A` | add, new, check, make current, insert a row or column |

The same colour means the same on every tab. The icons are in `Themes/RibbonIcons.xaml`, keyed as the monochrome icon of the command with `.Color` after it (`GhIconLine.Color` beside `GhIconLine`, which stays a `Geometry` for the command line, the palettes and the dialogs). A button carries its icon in `Tag`, a panel in `RibbonIcon`, an `IconView` in `Icon`; the three are `RibbonIcon`s, and `IconView.Data` and `RibbonPanel.Icon` remain the monochrome path of a plugin. The text buttons of the Text Editor (B, I, S, U, O, aA, Clear and Background mask) have no icon, as AutoCAD's have none. A test reads the XAML and fails for a button, a split choice or a panel of the ribbon with no icon in the file.

The file is written, not edited. `tools/ribbon-icons` holds the drawings (`svg/<key>-32.svg` and `-16.svg`, one pair for each icon) and the Python that makes them: `python tools/ribbon-icons/make_svgs.py` writes the SVG files from `icons_home.py` and `icons_tabs.py` (a part is a role, a style and path data, on the kit in `lib.py`), and `python tools/ribbon-icons/build.py` writes `RibbonIcons.xaml` from them. To change an icon, change its drawing there and run both; `dotnet csharpier check .` passes on the result as it is written.

## See also

- [Editing as AutoCAD does](editing.md): the shortcuts these settings replace.
- [Command plugins](plugins.md): the plugin folder and the trusted folders.
- [Opening, drawing and picking](display.md): the settings' colours and pickbox are what the canvas draws and picks with.
