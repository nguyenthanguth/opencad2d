# Python commands and tools

OpenCAD2D runs Python as tools. A **tool** is a folder: a `requirements.txt` (it names the packages the tool needs, and may be
empty), an `__init__.py` that defines commands, and a `plugin.json` that names them and the ribbon buttons the tool adds. A
function marked `@command("C1")` becomes a command of the command line, talks to the user through the `get_*` prompts and edits
the drawing as one undo step. Python does not run inside the app: each tool runs in a `python.exe` of its own, with a venv of
its own, that the app starts at the tool's first command, so two tools may use two versions of one library, and a tool that
raises, loops for ever or exits takes nothing of the app with it. A program outside the app drives the running app and any drawing
in its list of open drawings with the same names ([Driving the app from another program](remote.md)). Python here is a way to
write commands: the app has no Python console.

The app needs a CPython 3.11 to 3.15, 64-bit, with pip, and finds one as [Finding Python](#finding-python) says: the Python of
Options › Files › Python, else the one installed on the machine, else the Python 3.12 the setup carries in `python\runtime` beside the
exe, so that a machine with neither .NET nor Python runs the tools of the setup as it is. Where the app is run from a build
folder with none of the three, it works as it did, and says what to install where a tool is used. This page is about Python
tools in the app; a script that runs outside it, on the library alone or against a running app, is on [Python](../python.md) and [Driving the app from another program](remote.md).

```text
Pythons\Stairs\
    requirements.txt     (required, may be empty: one package to a line, as pip reads it)
    __init__.py          (required: runs when the tool's process starts; defines the commands)
    plugin.json          (the commands and the ribbon the app shows with no Python running)
    steps.py             (anything else the tool imports)
```

```python
from opencad2d.cad import active_drawing, command, get_distance, get_point

@command("RING", alias="RG", description="Draws a circle of the radius asked")
def ring() -> None:
    centre = get_point("Specify centre")          # picked with the object snaps, or typed
    radius = get_distance("Specify radius", base=centre)
    drawing = active_drawing()
    drawing.add_circle(centre, radius)
    drawing.commit()
```

with the `plugin.json` of that tool:

```json
{
    "name": "Ring",
    "commands": [{ "name": "RING", "alias": "RG", "description": "Draws a circle of the radius asked" }]
}
```

Units are the drawing's, millimetres in a drawing made in them; nothing is converted. No tolerance is chosen for you: a tool
passes a [`Tolerance`](xref:GeometryHelper.Tolerance) where the C# would. The presenter is 2D, so a point asked is a
[`GeoPoint2`](xref:GeometryHelper.Geometry.GeoPoint2). Every public name of `opencad2d.cad` has a docstring with an
`Example:` block and is typed inline (the package carries `py.typed`, so an editor and pyright read the types from the code).

## Where tools load from

| How | What happens |
|---|---|
| The **Pythons** folder, beside `OpenCAD2D.Core.dll` as Lisps is | the folders directly in it that hold a `requirements.txt` load at start, by name ignoring case then ordinal; a folder with no `requirements.txt` is a package the tools import (the Pythons folder is on every tool's `sys.path`, after the packages of the tool's own venv). A `.py` directly in it is not loaded: see [A lone `.py`](#a-lone-py) |
| The **Python Startup Suite** of Load/Unload Applications (APPLOAD), saved in the settings as `support.pythonStartupSuite` | its folders load after the Pythons folder, in the order of the list |
| **APPLOAD**, Load… | a row of kind Python for a tool, with the commands its `plugin.json` names; choose the tool's `requirements.txt`. Reload loads it again, Unload takes its commands out of every drawing and ends its process |
| **PYLOAD** | the multi-select picker for the `requirements.txt` of tools, loading them as APPLOAD does so that they show in its list |
| **Drag and drop** of a tool's folder (or its `requirements.txt`) onto the window | loads it as APPLOAD's Load does; passed over while a command or a routine waits, and with no drawing open |
| **PYRUN** | runs a lone `.py` once, as `python file.py` does ([PYRUN](#pyrun)) |

Loading a tool starts no Python and installs nothing. The app reads the tool's `plugin.json` and shows its commands and ribbon
buttons at once; the tool's process starts the first time one of its commands is typed or one of its buttons pressed. The
start loads once per process, at the first drawing opened or made and after that drawing's AutoLISP start, because the
commands of a tool belong to the whole process. A tool that fails to load writes one line and the next one loads. The Pythons
folder lies under the program folder, which [the security gate](#trusted-folders) trusts with all its subfolders, so its
tools load with no question; a tool elsewhere goes through the gate as PYLOAD does.

Three samples ship in the Pythons folder, and in `examples\Pythons` of the repository:

- `DrawingInfo`: its command `PYINFO` writes the drawing's name and folder, the current layer, the objects of model space
  counted by type, the number of layers and blocks, and the extents, and changes nothing. For a drawing of two circles and a line:

  ```text
  Drawing: Plan.dwg in C:\Projects
  Current layer: Steel
  Model space: 3 objects
    CIRCLE   2
    LINE     1
  Layers: 2, blocks: 1
  Extents: (-10.00,-10.00) to (120.00,80.00)
  ```

  Its extents are read from the header of the drawing over the channel of the tools (`drawing.net.Extents`).
- `HelloWorld`: its command `PYHELLOWORLD` writes `Hello, World!`, the smallest tool there is.
- `DrawRandom`: its command `PYRANDOM` fills an area with objects of random kinds, layers and colours, as the plugin `CSRANDOM` does
  ([the sample plugin](plugins.md#the-sample-plugin)). It asks `Number of objects <50>:` (1 to 10000), `Specify first corner <view>:`
  (Enter takes the view shown, or the extents of the drawing where the app has no window) and `Specify opposite corner:`, makes
  the layers `RANDOM-1` to `RANDOM-5` where they are missing, each of a random colour, draws the objects inside the area with
  `add_line`, `add_circle`, `add_arc`, `add_polyline` and `add_text` on a random one of the layers, ByLayer half the time and else of a
  random colour, and writes `Drew 50 objects on 5 layers.` The whole run is one undo step. The environment variable
  `OPENCAD2D_RANDOM_SEED`, a whole number, makes the same drawing every time.

Delete the folder of a sample if you do not want it; the app starts as one with an empty folder does.

Load/Unload Applications lists a tool with a Python chip beside Lisp and Plugins, an amber kind colour, and its commands. A tool
that loads says `Stairs loaded: STAIRSPY.` on the command line and `Stairs successfully loaded.` in the footer; one that does
not says `Stairs failed to load: <the reason>` and defines no command. A tool whose `plugin.json` declares no command loads and
says `Stairs declares no command in plugin.json.`

### A lone `.py`

A `.py` file directly in Pythons, in the Startup Suite, given to APPLOAD or PYLOAD, or dropped on the window is not a tool, and is refused with
the line that says how to make it one:

```text
Rings.py is a lone Python file: a Python tool is a folder with requirements.txt. Put it in Pythons\Rings\ as __init__.py (see the Python guide).
```

To convert one, make the folder, move the file in as `__init__.py`, add an empty `requirements.txt` and a `plugin.json` that
names the commands its `@command` functions define. A `.py` entry left in the Startup Suite of the settings is refused at each
start with the same line until it is replaced by the folder. PYRUN still runs a lone `.py` once.

### `plugin.json`

```json
{
    "name": "Stairs",
    "version": "1.0.0",
    "commands": [
        "STAIRSPY",
        { "name": "STEPS", "alias": "ST", "description": "Counts the steps", "usesSelection": true }
    ],
    "ribbon": [
        {
            "id": "stairs",
            "title": "Stairs",
            "panels": [
                {
                    "title": "Draw",
                    "buttons": [
                        { "text": "Stairs", "command": "STAIRSPY", "icon": "stairs.png", "size": "large", "tooltip": "Draws stairs" }
                    ]
                }
            ]
        }
    ]
}
```

A command is a name or an object (`name`, `alias`, `description`, `usesSelection`). The ribbon is tabs of panels of buttons; a
button is `text`, the `command` it starts, an `icon` (an image file of the tool's folder), a `size` (`standard` or `large`)
and a `tooltip`, and starts a command and nothing else. `snaps` and `settings` are [Snaps](#snaps) and [Settings](#settings).
Only `name` is needed. When the tool's process is ready the app
compares what it bound with `@command` against the names of the file: a name with no `@command` fails its run with
`GHOST is declared by the tool, but it has no @command of that name.`, and an `@command` the file does not name is a warning in
the log. A `plugin.json` that cannot be read keeps the tool from loading, with the line `Stairs was not loaded: plugin.json: <why>`.
A tool shows no WPF content of its own in the window; a tool that needs a window of its own is an outside app (`connect()`).

## Finding Python

The app looks for Python when a tool's environment is made, at the tool's first command, in this order, and takes the first that
is set:

1. The Python set in Options › Files › **Python** › Python Executable (`GlobalSettings.PythonPath`): a `python.exe`, of a
   virtual environment or of an install, or the folder that holds it. Empty is automatic. A setting that does not work is
   a problem to show, never replaced silently by another Python.
2. The Python launcher's registry entries (PEP 514), `HKCU` then `HKLM`, under `Software\Python\PythonCore\<tag>`: the newest
   64-bit 3.11 to 3.15 whose files are there, `HKCU` before `HKLM` at one version.
3. The Python the setup installs, `python\runtime\python.exe` beside the app's exe (python.org's Python 3.12.10, 64-bit, with
   `venv`, `pip` and its licence, 41 MB installed), taken where steps 1 and 2 found none, or where the
   `python.exe` of the registry entry chosen does not run (that one is then run once in a session to see, and named in the
   "Passed over" lines). It is run once to ask its version,
   as a setting is. The help line of Options › Files › Python Executable shows it as the source **Bundled with OpenCAD2D**; where it does not run, its reason is in
   the "Passed over" lines (`Bundled: <path> did not run as Python.`) and the sentence of an empty search below is the one shown.

A process needs the `python.exe` alone, so nothing else of an install is checked. The registry holds more than what is installed: it may list 3.10 with no install path, 3.13 whose
`python.exe` is gone from the disk, and 3.14 (3.14.4, 64-bit). The finder checks the files, so it takes 3.14 and keeps the
others, each with its reason: `3.10: no InstallPath`, `3.13: ...\Python313\python.exe is missing`. The reasons are what
the help line of Options › Files › Python Executable lists as "Passed over". Where both hives register the same tag, each line names its hive: `3.10 (HKCU): no InstallPath`,
`3.10 (HKLM): no InstallPath`. What is wrong is written where a tool is used, on the command line, in one of these
sentences:

| When | The sentence |
|---|---|
| nothing found automatically | `No Python 3.11 to 3.15 (64-bit) was found. Install one from python.org, or set its python.exe in Options > Files > Python.` |
| the setting names nothing | `The Python set in Options (<path>) was not found.` |
| a file that is no Python | `<path> did not run: it is not a Python program.` or `<path> did not run as Python.` |
| another version | `<path> is Python 3.<n>: OpenCAD2D needs 3.11 to 3.15.` |
| a 32-bit Python | `<path> is a 32-bit Python: OpenCAD2D needs a 64-bit one.` |
| a Python without pip | `The Python at <path> has no pip: install Python from python.org with pip, or set another in Options > Files > Python.` |

A tool never uses your own Python environment: its packages go in a venv of its own ([A venv for each tool](#a-venv-for-each-tool)).
A path set in Options › Files › Python takes effect when a tool's process starts next: where a process is running already, the setting
waits until the tool is unloaded or the app starts again, and the help line of Python Executable says so.

## PYRUN

PYRUN runs a lone `.py` once. It asks for the file as SCRIPT does: the open dialog, filtered to `*.py`, where the window shows
dialogs, else `Enter Python file name:` on the command line (FILEDIA 0). A name with no extension gets `.py`, and a name that
is not a full path is taken from the folder of the drawing where the drawing has a file.

The file runs in a new `python.exe` of the default venv (`envs\_default-<8 hex>`, no packages of its own, made at the first PYRUN from `%LocalAppData%\OpenCAD2D\python\_default`), as `python file.py`
runs it: fresh globals with `__name__` equal to `"__main__"` and `__file__` the full path, `sys.argv` equal to `[path]`, and the
file's folder first on `sys.path`, so a file beside it can be imported. The process ends with the file, about 0.3 s more than a
command of a tool that is running. The run is a command named `PYRUN`: one undo step, Esc takes everything back, and
`sys.exit()` and `sys.exit(0)` end it well.

PYRUN ends the command first, and the run starts when the command line is at the Command prompt again. A file that raises writes
`PYRUN: ValueError: boom` and the drawing is as it was.

## `@command`

A tool's `__init__.py` is imported when its process starts, as the package `<folder name>`, with the folder above it on
`sys.path`, and each function decorated with `command` is bound to the command of its name in `plugin.json`:

```python
@command(name, *, alias=None, description=None, uses_selection=False)
```

The command is typed by its name or alias (the ones `plugin.json` declares), Enter repeats it, AutoComplete offers it as it
offers a plugin's commands, and the function runs with no arguments as a run of its own whose undo step carries the command's
name; what it returns is ignored. An `alias` is taken when no command or alias has it. `uses_selection` makes `get_selection()`
return the objects selected before the command started, without asking, as MOVE does, and ask only when none were. The
module-level code of `__init__.py` runs when the process starts, before the first command, outside any run; a function marked
`@on_unload` is the twin of a plugin's `Terminate` and runs when the tool is unloaded or the app closes (an error in it is a
traceback in the log and the unload goes on; what it prints goes to the log, and `write` and the prompts do not work in it, for no
command is running; when the app closes it waits for the unloaders for 5 seconds at most, and a tool in the middle of a command, or still ending one that Esc cancelled, is
ended at once and its unloader does not run; keep an unloader to the tool's own state and its settings, for what needs the app's window, `documents` or `connect()`, may wait until that time is up). A prompt asked at module level (`get_point` and the others) raises
`RuntimeError: get_point works only while a command of the tool runs.` and the tool is not loaded: its first command writes
`STAIRSPY: the tool could not be loaded: RuntimeError: get_point works only while a command of the tool runs.` AutoLISP
answers such a prompt from the command line, since a routine loads in the session itself; a tool's process has no run to ask in
until a command begins one, and loading a tool in APPLOAD starts no Python at all.

Loading a tool again replaces its commands, the old ones taken out first. A name that is a command already, and not this tool's,
is refused and the rest of the tool's commands are kept: `PYLOAD: LINE is a command already; Stairs did not define it.`

`command` is the Python twin of the `[CadCommand]` attribute of a [command plugin](plugins.md).

### A command with a selection

`selection_lengths` asks `Select objects:` as a command does, adds up the length and the closed area, and writes the total.
On a line from 0,0 to 300,400, a circle of radius 120, a closed polyline rectangle 100 by 50 and a text, all selected, it writes
`4 objects: length 1553.982, closed area 50238.934, 1 skipped`.

[!code-python[](../../src/python/examples/tools/selection_lengths/__init__.py)]

### A command that draws

`drawing_tools` defines RECTC (alias RC), a rectangle about a centre, and LAYERCOUNT. RECTC with the centre 500,300, a width
of 200 and a height of 100 draws one closed polyline of 20 000 square units, one undo step named RECTC; the width and the height
default to 1 000 and 500 on Enter.

[!code-python[](../../src/python/examples/tools/drawing_tools/__init__.py)]

### An edit that numbers

`number_points` defines NUMBERPOINTS: it asks for the first number and then for points until Enter, and adds a text of height
2.5 with the next number at each point. With a first number of 5 and the points 100,200, 300,200 and 500,200 it adds the texts
5, 6 and 7 and writes `3 points numbered, 5 to 7.`; one U takes all three away.

[!code-python[](../../src/python/examples/tools/number_points/__init__.py)]

The three run as they are in the repository, in tests that type the commands in a window's model (`PythonToolExampleTests`).

## The prompts

| Function | What it does |
|---|---|
| `get_point(message, base, keywords, default)` | a [`GeoPoint2`](xref:GeometryHelper.Geometry.GeoPoint2), picked with the object snaps or typed |
| `get_distance(message, base, keywords, default)` | a distance, typed or as two points |
| `get_angle(message, base, keywords, default)` | an angle in radians, typed in degrees or as a direction |
| `get_integer(message, keywords, default)` | a whole number |
| `get_real(message, keywords, default)` | a number |
| `get_string(message, default, spaces)` | a text; with `spaces` false it ends at the first space |
| `get_keyword(message, keywords, default)` | one of the keywords |
| `get_entity(message, keywords)` | one object, as an `Entity` of the run's drawing, or `None` on Enter |
| `get_selection()` | the objects selected at "Select objects:", until Enter, as a list of `Entity`, read from the app 500 to a request (a selection of 2 000 objects is four requests, not 4 000 calls) |
| `write(text)` | writes one line or more on the command line |
| `Cancelled` | the exception of Esc at a prompt |

A prompt behaves as a command's own prompt does: the object snaps, typed coordinates, the rubber band from `base`, and Esc.
The message is written with a colon after it, `Specify centre:`, and a default is shown in angle brackets. The answer is a
point, a number or an `Entity` as it was given, or a keyword as the prompt writes it (a `str`). Enter with no default gives
`None`, as `getpoint` of AutoLISP gives `nil`, and Enter with a default gives the default. The default of an angle is in
degrees, as the prompt shows it, while the answer is in radians. A prompt is a request of the tool's run on the channel of the
tools: it waits for the user without holding up any other program connected to the app.

## `cmd` and `PAUSE`

`cmd(*answers)` runs a presenter command to its end, inside the run's undo step, at the Command prompt, as AutoLISP's `command`
does: it joins the run's step and writes no "Resuming" line. The first answer is the name of the command (`"CIRCLE"`,
`"_LINE"`, an alias), and each answer after it is fed in order:

| Answer | Fed as |
|---|---|
| `""` | Enter |
| a `str` | typed |
| an `int` or a `float` | typed, in the invariant culture |
| a `GeoPoint2` or `(x, y)` | a point picked |
| a `GeoPoint3` or `(x, y, z)` | typed as `x,y` |
| a `list` of handles or of entities | the answer to "Select objects:", then Enter |
| `PAUSE` | hands that one prompt to the user (the string `"\"`, as AutoLISP's `pause`); Esc there raises `Cancelled` |

`cmd("_LINE", (0, 100), (100, 100), "")` draws a line of 100 and ends; `cmd("CIRCLE", PAUSE, 50)` lets the user pick the centre
and gives the radius 50. After the last answer the command must have ended; one that still asks is cancelled and raises
`RuntimeError`: `CIRCLE still asked 'Specify radius of circle or [Diameter]:' after the last answer.` A name that is not a
command, an answer the prompt refuses and an answer given after the command ended also raise `RuntimeError` (with the app's
refusal text), the command cancelled
first. A tool's own command is not run with `cmd`. A command that opens a window of its own shows it, modal, as typed by hand;
use the `-` form of such a command (`-LAYER`) in a tool.

## The drawing

`active_drawing()` is the drawing the command was typed in (not the one shown later) and gives a `Drawing`; `documents()` lists
the drawings of the window in its order, `open_drawing(path)` opens one as OPEN does and `new_drawing()` makes one. The same
`Drawing` works on a running app from outside (`connect()`) and on a file with no app (`open_file`, `new_file`), so a script
written for one runs on the others with only that line changed ([Python](../python.md#the-drawing-api)).

A drawing is read as copies and changed by queueing (on a drawing made by `new_file()` the commit gives `['101', '102']`):

```python
drawing = active_drawing()
drawing.layers.add("Steel", color=1)
drawing.add_line((0, 0), (100, 0), layer="Steel")
drawing.add_circle((50, 50), 25)
handles = drawing.commit()          # the handles of the circle and the line, in the order added
```

| Member | What it does |
|---|---|
| `name`, `path`, `is_active`, `is_modified` | what the tab shows; `path` is `None` for a drawing never saved |
| `entities(type, layer, layout)`, `entity(handle)`, `selection()`, `select(items)` | read objects as `Entity` copies; `type` is the DXF name, `"LINE"`, ignoring case, or a class: `entities(DxfCircle)` gives the circles and the classes under it, as `Entity[DxfCircle]`. From outside the app the app does the filtering: `entities("CIRCLE")` is sent the circles alone, not the whole drawing to be sorted in Python (an app of an older version sends every object, and the list is the same) |
| `add(dxf_entity, layout)` | queue a copy of any `GeometryHelper.Dxf` entity; gives an `Entity` of its class |
| `add_line`, `add_circle`, `add_arc`, `add_polyline`, `add_text`, `add_mtext` | queue the common objects; angles are **radians**; `**props` takes `layer`, `color`, `linetype`; `add_text` takes `text_style` and keyword-only `justify` (`"left"`, `"center"`, `"right"`, `"middle"` or `"TL"`..`"BR"`), and `add_mtext` takes `text_style` and keyword-only `rotation` (radians) and `justify` (`"TL"`..`"BR"`); each gives an `Entity` of its class (`Entity[DxfLine]`...); a justified text of a drawing file is saved with the start of its baseline as its first point, as the app saves it, so that AutoCAD draws it where the app does |
| `add_linear_dim`, `add_aligned_dim`, `add_radial_dim`, `add_diameter_dim`, `add_angular_dim` | queue a dimension as the DIM commands make it, in `dim_style` or the current one; the app draws its picture when `commit()` adds it |
| `add_hatch(boundary, pattern, scale, angle)`, `add_insert(name, insert, scale, rotation, layout, attributes)` | queue a hatch of a pattern of the built-in set (`"SOLID"` too) over points, a closed polyline or a circle, and an INSERT of a block the drawing has or `blocks.add` makes in the same commit (in model space or `layout`, with optional block `attributes` by tag) |
| `modify(entity)`, `erase(entity_or_handle)` | queue a change made to `entity.net`, or an erase |
| `move`, `copy`, `rotate`, `scale`, `mirror`, `offset` | the commands of the same names as calls, on `Entity` objects; they flush what is queued and edit in one undo step ([below](#edits-move-copy-rotate-scale-mirror-offset)) |
| `commit()` | apply everything queued as one undo step; the handles of the objects added |
| `layers`, `current_layer`, `layouts`, `current_layout` | the layers, with `layers.add`, and the layouts |
| `text_styles`, `dimension_styles`, `linetypes`, `blocks` | the tables, read as copies (`blocks` lists `grid|TAG` for each block of a loaded external reference's drawing, as AutoCAD does) and made with `text_styles.add(name, font, x_scale, height)`, `dimension_styles.add(name, text_style, scale, text_height, arrow_size, **variables)`, `linetypes.load(name, file)` and `blocks.add(name, entities, base_point)`, all queued with the objects that use them and written first in the commit |
| `current_text_style`, `current_dim_style` | the style new text and new dimensions take; set at once, not at `commit()` |
| `zoom_extents`, `zoom_window`, `zoom_objects`, `zoom_center`, `zoom_scaled`, `zoom_previous`, `pan`, `view` | move and read the view, as ZOOM and -PAN do ([below](#the-view-selection-and-variables)); `RuntimeError` on a file |
| `regen`, `has_window` | run REGEN and report whether the drawing is shown in a window (`False` on a file; both work on a file) |
| `named_views`, `save_view`, `restore_view`, `delete_view` | the named views, as -VIEW does |
| `select_all`, `select_window`, `select_crossing` | objects by an area as `Entity` copies; the selection of `select` stays |
| `get_variable`, `set_variable` | system variables, as `getvar` and `setvar` |
| `pick_point`, `pick_object`, `pick_objects` | ask the user (Enter gives `None` / `[]` and Esc raises `Cancelled`, both in a tool and over `connect()`; `RuntimeError` on a file) |
| `save()`, `save_as(path, version)`, `close(discard)` | as from outside; a modified drawing is refused by `close` unless `discard` is true. A save inside a run writes what the run has made so far and the run goes on, still one undo step: a line, a `save()` and a circle are one `U`, and the file holds the line only. A run that fails or is ended with Esc after a save takes back only what followed it, as the file cannot be taken back |
| `net` | the `CadRemoteDocument` in a tool (a `CadDocument` for a file); its `Extents` gives the header's extents |

A point is a `GeoPoint2`, a `GeoPoint3` or a tuple of two or three numbers. An `Entity` has `handle`, `dxf_type` (the `DxfName` of its `net`) and a `net`, a
**copy** of the `DxfEntity` that is never the live object, so nothing bypasses undo; `layer`, `color` (256 ByLayer, 0 ByBlock)
and `linetype` are set on the `Entity` and committed with the drawing; after changing `net`, call `drawing.modify(entity)`. A
type checker knows the class of `net` of an `Entity` that `entities(DxfCircle)` or an `add_*` gave (`Entity[DxfCircle]`); one
from `entity(handle)`, `selection()` or a pick has a `DxfEntity` for `net`, narrowed the way C# narrows it: `if isinstance(e.net, DxfLine):`
or `match e.net:` with `case DxfCircle() as c:` ([typed entities](../python.md#typed-entities)). A
`Layer` has `name` (read only) and settable `color`, `linetype`, `description`, `is_on`, `is_frozen`, `is_locked` and
`is_plottable`. A dimension added or modified from Python is drawn by the app, so its picture holds the lines, arrows and words
of its measurement ([`CadDimensionPicture.Redraw`](xref:OpenCAD2D.CadDimensionPicture)): a rotated dimension from
0,0 to 100,0 comes with the words `100`, and one moved to 150 with `150`. A justified text, attribute definition or attribute
added or modified from Python is given the first point AutoCAD draws it from, the start of its baseline
([`CadTextStart`](xref:OpenCAD2D.CadTextStart)), on a drawing file as in the app.

A read sees the drawing as the last commit left it, not what is still queued: in a command, `add_line(...)` followed by
`entities()` lists the drawing as it was (10 objects, where the line makes 11), and `entities()` after `commit()` lists the
line. Call `commit()` between a write and the read that must see it. A command that never commits has the line when it ends.
Queueing is the same on a drawing of the app, of a running app and of a file, on both runtimes; the tool's edit calls
(`move`, `copy` and the others) are the exception, as they apply what is queued first.

An object added from a tool has the handle `~1`, `~2`... until `commit()` returns the real ones. A command commits what is still
queued when it ends, inside its own step; `save()` commits first in every backend; anything left queued when a script ends
outside the app is lost, without a warning. A round trip to the app costs about 17 ms for one call and 0.15 s for 1 000
inserts queued and committed: a tool that makes many calls batches them (queue, then one `commit()`; the array API of
[Python](../python.md#numpy-in-blocks)).

### The view, selection and variables

A `Drawing` moves the view, keeps named views, takes objects by an area and reads and sets system variables as a command of the
same name would, through the code the commands run ([`CadEditor`](plugins.md#the-editor-the-view-selection-and-variables) in a
plugin, [the same calls](remote.md#the-view-selection-and-variables) from C# outside the app). The view calls need the view of a
drawing of the app: in a tool they are the run's own and join its undo step, from outside they work on the drawing the app shows
(`CadRemoteException` for another one: `The drawing B.dxf is not the drawing shown: activate it first.`).

```python
drawing.zoom_extents()                              # ZOOM Extents: what the space draws, with a margin of 1/180 on each side
drawing.zoom_window((0, 0), (10, 10))               # ZOOM Window, no margin; points of any kind, either order
drawing.zoom_center((50, 50), 20)                   # ZOOM Center, a height of 20
drawing.zoom_scaled(2)                              # ZOOM 2X: half the width and the height about the same centre
drawing.zoom_objects([circle])                      # ZOOM Object: entities or handles of committed objects
drawing.pan((10, 0))                                # -PAN: the drawing moves 10 to the right
went_back = drawing.zoom_previous()                 # False, and nothing written, where none is saved
drawing.regen()                                     # REGEN: fields evaluated, temporary graphics cleared

box = drawing.view                                  # a Box(min_x, min_y, max_x, max_y): the part the canvas shows
drawing.view = Box(0.0, 0.0, 10.0, 10.0)            # fits the box with no margin, as zoom_window does

drawing.save_view("Plan")                           # -VIEW Save
drawing.restore_view("plan")                        # -VIEW Restore, letters of either case alike
drawing.named_views                                 # ['Plan'], in -VIEW ?'s order
drawing.delete_view("Plan")                         # -VIEW Delete

inside = drawing.select_window((-1, 5), (101, 35))  # Select objects: Window
across = drawing.select_crossing((50, 15), (60, 25))  # Select objects: Crossing
everything = drawing.select_all()                   # every object of the working space, frozen layers included (unlike ALL at Select objects:); copies, as entities() gives them

drawing.set_variable("LTSCALE", 2.5)                # setvar; one undo step, SETVAR, for every undoable variable (drawing, session or app)
drawing.get_variable("LTSCALE")                     # getvar: an int, a float, a str or a tuple of 2 or 3 numbers
```

In a drawing with a line from (0, 0) to (100, 0) and a circle about (50, 50) of radius 25, shown by an app with no window (942 by
534 pixels, 10 units high about the origin: the remote test server), `zoom_extents()` makes `view` `Box(-16.89496, -0.42135,
116.89496, 75.42135)`, `zoom_window((0, 0), (10, 10))` `Box(-3.82022, 0, 13.82022, 10)`, `zoom_center((50, 50), 20)` `Box(32.35955,
40, 67.64045, 60)`, and `pan((10, 0))` after the window `Box(-13.82022, 0, 3.82022, 10)`. `has_window` says whether the app shows
the drawing in a window: False there, True in the app, where the canvas has a shape of its own. `view` is the whole canvas, so
wider or taller than a box given to it where the shape differs.

- **Selection** leaves the user's selection as it was (`select(items)` changes that one). `select_all` returns every object of
  the working space, frozen and locked layers included (unlike `ALL` at `Select objects:`, which leaves frozen layers out);
  with a window, `select_window` and `select_crossing` keep only what the view shows, as the command does, and with none
  everything in the area. Narrow `select_all` by layer or type with `entities(...)`.
- **A drawing of a file** (`open_file`, `new_file`) has no view: `zoom_*`, `pan`, `view` and the named views raise
  `RuntimeError("zoom_extents works on a drawing of the app: a drawing file has no view.")`, with the name of the call, and
  `has_window` is False. The selections by area (no view holds them), the variables and `regen` work. A refusal of the editor
  on a file is a `ValueError` (`The system variable NOSUCH is not known.`); from outside it is the `CadRemoteException` the app
  raised.
- **What is queued** is not flushed by these calls: `zoom_objects` and the selections see what `commit()` applied. A variable
  is set to an `int`, a `float`, a `str` or a tuple of 2 or 3 numbers; a `bool` is a `TypeError`.

### Edits: move, copy, rotate, scale, mirror, offset

`move`, `copy`, `rotate`, `scale`, `mirror` and `offset` of a `Drawing` do what the commands MOVE, COPY, ROTATE, SCALE, MIRROR
and OFFSET do, through the code the commands run ([`CadEditor`](plugins.md#the-editor-edits) in a plugin,
[the same calls](remote.md#edits-in-one-call) from C# outside the app). They take the `Entity` objects a script read and give
back `Entity` objects of the same class, so a type checker follows them: `drawing.copy([circle], (0, 50))` is a
`list[Entity[DxfCircle]]`, and `offset` gives `list[Entity[DxfCurve]]`.

```python
# each call below is made on the drawing as it was first read: a line from (0, 0) to (100, 0), a circle of radius 10 about (200, 0)
line = drawing.entities(DxfLine)[0]
circle = drawing.entities(DxfCircle)[0]

drawing.move([line, circle], (10, 5))               # the line now runs from (10, 5) to (110, 5); [line, circle]
drawing.rotate([line], (0, 0), math.pi / 2)         # radians, counter-clockwise, about the world Z
drawing.scale([circle], (0, 0), 2.0)                # the circle: radius 20 about (400, 0)
copies = drawing.copy([line, circle], (0, 50))      # two new Entity objects, 50 above their sources
mirrored = drawing.mirror([line], (0, 0), (10, 0))  # across the x axis; erase_source=True mirrors the line itself
curves = drawing.offset(line, 5.0, (50, 10))        # a line from (0, 5) to (100, 5), on the layer of the source
```

- **In place or new.** `move`, `rotate`, `scale` and `mirror(..., erase_source=True)` change the objects themselves: the
  `Entity` objects given come back, in the order given, with their `net` read again from the drawing (the same handle, the new
  coordinates). `copy`, `mirror` and `offset` leave the objects given alone and give new `Entity` objects, in the order given,
  with handles of their own; an object given twice is taken once.
- **What is queued goes with the edit.** `add_*`, `modify`, `erase` and a layer or colour set on an `Entity` are applied first
  and the edit after them, in one undo step: `REMOTE` from outside the app, `PYTHON` for a file, and the run's own in a tool,
  so one U takes a run that copies, moves and zooms back whole. An object added in the same step has its real handle when the
  call returns. A `modify` queued before a `scale` is scaled: the circle set to radius 30 and scaled by 2 has radius 60.
- **A refused edit applies nothing.** An object that is locked, erased, inside a block, read from another drawing or not
  committed yet, a factor of nought, a mirror line shorter than the tolerance, an offset distance of nought: the whole call is
  refused, and what was queued with it is not applied and not kept. The words are the editor's (`The object 2F is on the locked
  layer Steel.`). What Python sees is a `ValueError` whichever way the drawing is reached: a number that is not finite, a factor
  or distance of nought or below, a displacement of three numbers, an `offset` of a text (`Cannot offset that object.`), an
  object read from another drawing or not committed yet. What the drawing refuses is a `RuntimeError` on a file and a
  `CadRemoteException` from outside the app and in a tool: a locked, erased or block object, an owner that will not allow the
  change, an offset that makes no curve; a mirror line or an offset distance under the tolerance is a `ValueError` on a file
  and a `CadRemoteException` from the app. On a file, inside an `undo_group` of the script, a refusal does not end the group and
  leaves the edits before it in it. On a file the edit is checked before anything queued is applied, by the editor's own dry
  run (`CadEditor.Check`: the numbers, the objects, the plan and the owner's gate), so that an `offset` that makes no curve
  (`Cannot offset that object.`), one whose side point is on the curve, or one of a distance under the tolerance applies none of
  what was queued with it, inside an `undo_group` of the script as outside one.
- **The numbers are the world's.** A displacement is a `GeoVector2` or a tuple of two numbers (three are a `ValueError`); a
  point is a `GeoPoint2`, a `GeoPoint3` or a tuple, a z dropped; angles are in radians, whatever ANGDIR and ANGBASE say. A mirror
  keeps a text readable under MIRRTEXT 0, as MIRROR does. The user's selection stays as it was.
- **One call is one commit.** A call costs one request in a tool or from outside the app (about 17 ms) whatever the number of
  objects, and no more for the objects added in the same step, whose handles come in the commit's answer: a thousand
  `add_line` and a `copy` take about 0.07 s from outside the app (0.7 s when each handle was asked for). Move a thousand objects
  in one call, not a call for each.

### A drawing made and saved in code

`make_drawing.py OUT` makes a blank drawing with `new_file()`, adds a layer `Outline`, makes it current, adds a rectangle 4 000
by 3 000 and a circle of radius 500 on it, and saves the drawing as `OUT`, DXF or DWG by its extension. It prints `objects 2`,
`layers 0, Outline` and `saved plan.dwg`, and the file holds a polyline of area 12 000 000 and the circle on `Outline`.

[!code-python[](../../src/python/examples/library/make_drawing.py)]

## One undo step

A run is one undo step, whatever it draws, through the Drawing API, through `cmd` or both. The step is named `PYRUN` for a
file and the command's name for a command of a tool. A run that ends well ends every group it left open. A run that fails or is
cancelled is taken back whole, and what is still queued is dropped, so the drawing is as it was before the run and nothing is
left open that would make the next `SaveAs` throw.

A tool that draws a circle with `cmd("CIRCLE", (0, 0), 25)` and then divides by zero fails the run: the drawing has 0 objects,
not 1, and no undo step of edits. A run that only asks and writes makes no step that edits and does not mark the drawing modified; a tool command the user types leaves a step of no edits, as any command does (see [Commands that change nothing](editing.md#commands-that-change-nothing)). (`opencad2d.undo_group`
is for a local `CadDocument` opened as a file, not a tool's `CadRemoteDocument`: a tool run is already wrapped in a single undo
step by the app.) While the tool works the drawing is busy with the
command: `STAIRSPY is working... (Esc to stop)`, and no other command runs in it.

## Snaps

A tool adds an object snap as a C# plugin does ([`CadCustomSnap`](plugins.md)): a name, a keyword typed as an override, a marker,
the types of entity it applies to, and whether it is on by default. The snap is declared in `plugin.json`, and its code is
bound by `@snap`, as a command is declared there and bound by `@command`:

```json
{
    "name": "Circles",
    "commands": ["MARKTOPS"],
    "snaps": [
        { "keyword": "CTOP", "name": "Circle top", "entityTypes": ["CIRCLE"], "glyph": "quadrant", "onByDefault": true }
    ]
}
```

```python
from opencad2d.cad import SnapRequest, snap
from GeometryHelper.Geometry import GeoPoint2

@snap("CTOP")
def circle_top(request: SnapRequest) -> list[GeoPoint2]:
    c = request.entity                    # a DxfCircle: plugin.json says "entityTypes": ["CIRCLE"]
    return [GeoPoint2(c.Center.X, c.Center.Y + c.Radius)]   # a circle r=25 at (100, 50) gives (100, 75)
```

The snap is listed in Drafting Settings under Plugin snaps, in the OSNAP menu and in Shift+right-click, under the tool's name,
with no Python running: the tool's process starts only when the snap first needs an answer. It works through viewports, inside
blocks and for a point typed after its keyword (`CTOP` at a "Specify point:" prompt), as a C# plugin's snap does.

A **keyword** is one word, kept in capitals (`snap("ctop")` is `CTOP`); the host's rules for a plugin snap's keyword are the same
(a keyword a loaded plugin or an earlier tool has, or one the host refuses, is left out with the line
`Circles: the snap CTOP was left out: <reason>.`, and the rest of the tool loads). `entityTypes` are DXF names (`"CIRCLE"`,
`"ARC"`, `"LWPOLYLINE"`); none means every entity. `glyph` is a marker name, one of the object snap kinds in any case
(`"quadrant"`), or strokes in pixels about the point, Y down: `[ { "points": [[-4.5, 4.5], [4.5, 4.5], [0, -4.5]],
"closed": true, "dotted": false, "filled": false } ]`; none gives the default square with a dot. An unknown name or a broken
stroke keeps the tool from loading.

### What the finder is given and gives

A `SnapRequest` has `entity` (the `GeometryHelper.Dxf` entity: inside a block the copy placed where the references draw it, so
a circle of radius 10 in a block inserted at scale 2 comes as radius 20), `handle` (its own, in its block for an entity in a
block) and `block_references` (the handles of the references it is in, outermost first; empty for an entity of the space). It has
no cursor, no aperture and no base point: **a Python snap depends on the entity alone**, because a point that does not move with
the cursor is what lets the app keep the answer for the entity. The app drops the points outside the aperture, as it does for a
C# snap. A snap that needs the cursor (a perpendicular from the base point) stays a C# plugin's.

It returns a list of points, or None for none: `GeoPoint2`, `GeoPoint3` (Z dropped) or `(x, y)`, in world coordinates of the space
shown (model coordinates through a viewport, as the C# finder gives them). More than 1 000 points for one entity, or a point that
is not finite, is an error of that entity.

### When it is asked, and what it costs

The tool is not on the path of the mouse: the app never waits for it on the window thread. The first move over an entity finds no
answer, asks the tool and shows nothing; the answer arrives, the app tracks again at the last cursor position and the point shows
with no other move. The answer is kept, so each later move over that entity is a lookup. The kept answers of a drawing go on every
change of it (an edit, an undo, a regen, a table change), and all of a tool's on its process ending, its unload and its reload (unloading also detaches the tool's change listeners from open drawings and ignores late control lines from its exiting process);
more than 10 000 kept answers of one tool clear them all. The misses of one snap pass, every keyword of the tool together, go
in one question.

A point typed after the snap's keyword is one deliberate act that needs its answer at once: it asks and waits **at most 1 second**
on the window thread, then says `No Circle top found for specified point.` as for no point.

What the answer costs was measured on the headless test server of the repository with a tool of Python 3.14, two runs of 2 000
questions (500 where noted), the time from the app sending the question to reading its answer:

| Question | Median | 99th percentile |
|---|---|---|
| 1 entity, the tool idle | 0.03 ms | 0.06 to 0.14 ms |
| 20 entities in one question | 0.10 ms | 0.18 to 0.28 ms |
| 1 entity, the tool's main thread waiting at a prompt (500) | 0.08 ms | 0.16 to 0.27 ms |
| 1 entity, the tool's main thread in a loop of Python that computes (500) | 0.13 and 47 ms | 42 and 64 ms |
| a circle packed in the app and read in the tool (500) | 0.7 ms | |
| a polyline of 200 vertices, the same (500) | 1.1 to 1.2 ms | |

Through the finished tool (the DXF text of the entities read there and the finder of the guide run, from the question sent to the
answer read, on the same server): 1 entity 0.29 ms at the median and 0.50 ms at the 99th percentile (1 000 questions), 20 entities
0.85 ms and 2.6 ms (500), and with the main thread in the loop 32 ms at the median, 80 ms at the 99th percentile and 94 ms at
most (300).

The row of the loop is the Python lock: a tool whose command is computing answers a finder in up to 65 ms. A tool whose process
has not started costs 0.3 to 0.4 s once. The tests of the repository ask while a command waits at `get_point` and while it spins
in a loop, and want the answer within a second.

A snap **starts the tool's process only quietly**: a tool with no process whose environment is ready, or can be made with no
question and no download (an empty `requirements.txt`), is started by the first snap that needs it. A tool whose packages are not
yet approved or installed is not started by a snap, and its snaps give nothing until a command of it has made it ready. A mouse
move never shows a dialog, runs pip or asks on the command line.

### Where the finder runs, and what goes wrong

The finder runs on a thread of the tool's own (`opencad2d.tool snaps`), never on the main thread, which runs commands, nor on the
thread that listens for Esc. It may run while a command runs, and it must only read what it is given: `get_point`, `write`,
`active_drawing` and the other functions that need a run raise `RuntimeError` in it, as they do outside any run. What it
prints goes to the tool's log before any command has run (or after unload), and to the command line of the tool's last run once
a command of the tool has run ([`print` and the process](#print-and-the-process)). A finder that never returns leaves its snap silent (and a typed
point "not found" after 1 second) until the tool is loaded again.

A finder that raises makes an error of that entity: the app keeps it and the snap is off for the session with the line a C#
snap's failure gives, `The snap CTOP of Circles failed and is off: ValueError: no circle`; choosing the snap on again asks again. A
snap declared in `plugin.json` with no `@snap` of its keyword fails the same way at its first ask, `CTOP has no @snap in the
tool.`, and an `@snap` that the file does not declare is a warning in the log when the tool is ready, as an undeclared `@command` is.

## Settings

A tool declares settings in `plugin.json`, as a C# plugin does with `[CadSetting]`: a label, a kind, a default, a range, choices
and a description. They are shown in one window and kept in the settings file; the tool reads and writes them.

```json
{
    "name": "Circles",
    "settings": [
        { "name": "textHeight", "label": "Text height", "kind": "number", "default": 2.5, "minimum": 0.1, "maximum": 1000,
          "description": "How high the marks are written." },
        { "name": "side", "label": "Side", "kind": "choice", "choices": ["Left", "Right"], "default": "Left" }
    ]
}
```

The kinds are `number`, `integer`, `boolean`, `text` and `choice` (which has `choices`, and a default that is one of them).
`name` is a Python identifier, once in the file; `label` is the name where none is given; `default` is required, of the kind and
inside the range. A setting that breaks one of these rules keeps the tool from loading, with the rule in the line
`Circles was not loaded: plugin.json: ...`.

```python
from opencad2d.cad import set_setting, setting

height = setting("textHeight")            # 2.5 until changed in Load/Unload Applications > Settings...
set_setting("textHeight", 4.0)            # kept in the settings file; setting("textHeight") now gives 4.0
set_setting("textHeight", 0.05)           # ValueError: The setting Text height lies from 0.1 to 1000.
```

`setting(name)` gives the value kept, else the default, as a `float`, `int`, `bool` or `str` of the kind. `set_setting(name, value)`
checks the value by the setting's own rules, the words a C# property of the plugin is refused in. Both work at import, in a command
and in a snap finder, in a run or out of one, and answer on the channel of the tools with no help of the window thread, so a finder
can read a setting while the window waits for it. A name the tool does not declare, and a value the setting refuses, raise
`ValueError` with the app's words and change nothing; both raise `RuntimeError` in a process that is no tool and was not started by one (a worker of `run_many` is).

A value is kept in the settings file by the tool's name and the setting's, `Circles/textHeight=4` among the `pluginSettings`
lines, in the invariant culture; a value equal to the default takes its line away. A tool never set keeps its defaults. Load/Unload
Applications has a **Settings...** button for a loaded row that declares settings (a C# plugin's or a tool's), which opens a window
of one row for each setting with its range and description; OK applies every value at once.

## Adding to the window

A tool adds to the window through its `plugin.json` (see [`plugin.json`](#pluginjson)): ribbon tabs, panels and buttons that
start its commands, and [snaps](#snaps) and [settings](#settings). The app shows them when the tool loads, with no Python running, and takes them away when the tool is
unloaded. What a command plugin written in C# can add and a tool cannot:

| C# | A Python tool |
|---|---|
| `[CadCommand(Name, Alias, Description, UsesSelection)]` | `@command(name, alias=, description=, uses_selection=)` and the same in `plugin.json` |
| `ICadPluginApplication.Terminate()` | `@on_unload` |
| `AddRibbonTab`, `AddRibbonPanel`, `CadRibbonButton` | the `"ribbon"` of `plugin.json`; a button starts a command and has no callback |
| `AddDrawingsButton`, `AddDrawingsMenu`, `AddCanvasMenu`, `AddProperties` | **not there**: they ran code of the tool at the window's thread |
| `AddObjectSnap` | `@snap(keyword)` and a `"snaps"` entry of `plugin.json` ([Snaps](#snaps)): a finder of the entity alone, asked once for each entity |
| `[CadSetting]` | a `"settings"` entry of `plugin.json`, read with `setting(name)` and written with `set_setting(name, value)` ([Settings](#settings)) |
| the side panel (`CadWorkspaceExtension.SidePanelContent`) | **not there**: a tool shows no WPF content; one that needs its own window is an outside app (`connect()`) |

A tool that needs one of those is a [command plugin](plugins.md) in C#.

## Esc

Esc ends a run in either of two places. At a prompt Esc is the command line's own: the question ends, the prompt function
raises `opencad2d.cad.Cancelled`, and every prompt the same run asks after it raises at once without asking, so a tool that
catches the first cannot go on asking. `Cancelled` is a `KeyboardInterrupt`, so `except Exception` does not swallow it, and
every change of the run is taken back: the command line writes `*Cancel*`. A tool that catches `BaseException` or a bare
`except` swallows each Esc once.

While the tool works Esc is read by the window, which tells the tool: its main thread gets `KeyboardInterrupt`, so a
`while True: pass` stops at once (Esc to the next command done: 0.03 s in the test). Code Python cannot interrupt
(`threading.Event().wait()`, a long call of a C library) is ended by the app after 5 seconds, with the line
`STAIRSPY: the tool Stairs did not stop within 5 s and was ended.`, and the process starts again at the next command.

## Errors and refusals

An error ends the run and never closes the app. The command line gets one line, `STAIRSPY: ValueError: no stairs here`, the
traceback goes to the log, and the changes are taken back. A tool that exits during a run writes
`STAIRSPY: the tool Stairs ended unexpectedly (exit code 3).` and the last five lines of its standard error, and the run is
cancelled. In both the drawing is as it was and the next command works. `sys.exit(3)` in a command is a failed run; `exit()`,
`quit()` and `sys.exit(0)` end it well.

An edit that fails inside a run (a delete of an object the same commit erased already, say) takes
back what the run changed so far, as an error of the tool does, and the command line says so at once:
`STAIRSPY: an edit failed, and what this command changed so far was taken back: <why>`. The call that made the edit raises, and
every later edit of the run is refused with `The command was taken back after an edit of it failed.`, so a tool that catches the
error and goes on is not left to find out from the drawing.

These are written, and the run does not start:

| When | The line |
|---|---|
| a command runs in that drawing | `A command is running: finish it or press Esc first.` |
| a tool outside the trusted folders, refused ([Trusted folders](#trusted-folders)) | `File load canceled: <full path of __init__.py>` |
| a lone `.py` | the line of [A lone `.py`](#a-lone-py) |
| PYRUN of a file that is not there | `Cannot find Python file "<name>".` |
| a folder with no `__init__.py` | `Stairs has no __init__.py: a Python tool is a folder with requirements.txt and __init__.py.` |
| no usable Python | one of the sentences of [Finding Python](#finding-python) |
| packages not approved or not installed | the lines of [A venv for each tool](#a-venv-for-each-tool) |

The ways a tool can end badly were each run, and each leaves the app running, no undo group open, the drawing as it was where the
run failed, and the next command working: a tool that raises, one that exits (`os._exit(3)`), one that loops for ever (Esc, then
5 seconds at most), and one that `print`s a great deal. The process of a tool is put in a job object that ends it, and the
launcher of its venv, whenever the app lets it go, even when the app is killed.

## Trusted folders

PYLOAD, APPLOAD, PYRUN and the Startup Suite go through the gate AutoLISP's `load` goes through, with the same trusted folders
and the same answers: SECURELOAD, TRUSTEDPATHS and the files answered Always Load, set with SETVAR or on
[the Security page](app.md#the-security-page) (Options › System › Security Options), as
[Trusted folders and SECURELOAD](lisp.md#trusted-folders-and-secureload) describes. The file asked about is the tool's
`__init__.py` (a PYRUN file is the file). At SECURELOAD 1, the app's default, one outside the trusted folders brings AutoCAD's
warning, **Security - Unsigned Executable File**: Load Once runs it and does not ask about that file again until the app
restarts, Always Load also keeps the answer for that file and its content, and Do Not Load writes
`File load canceled: <full path>` on the command line. At SECURELOAD 2 such a file is refused with no question. The folder of the
app, with the Pythons folder in it, is always trusted; a trusted path that names a folder and everything below it ends in `\...`.

The gate is in front of the files the app is asked to run. The modules a tool imports are Python's own business, found on
`sys.path`, and are not checked. A script outside the app, on the `opencad2d` package alone, meets no gate: a session made
by the library starts at SECURELOAD 0.

## `print` and the process

What a tool prints goes to the command line of its run in whole lines, in order with `write`. What the tool writes on its
standard error goes to the log. A line it writes on its standard output outside a run (or from a thread after one) goes to the
command line of its last run. `input(prompt)` is not a prompt of the app: ask with `get_string`.

The process is
`python -I -X utf8 -u -m opencad2d.tool <folder> <control in> <control out>`, with `PYTHONUTF8=1`, `PYTHONUNBUFFERED=1`,
`OPENCAD2D_RUNTIME=auto` (.NET 8 or
later where it is installed, else the .NET Framework 4.8 of Windows, so a machine needs no .NET installed),
`OPENCAD2D_LIB` (the folder the app's own `OpenCAD2D.Core.dll`, `OpenCAD2D.Remote.dll` and `GeometryHelper.dll` are in, with
`Fonts`, `Hatches` and `Linetypes`), `OPENCAD2D_PYTHONS` (when set, the `Pythons` folder), and `OPENCAD2D_TOOL_PIPE` and
`OPENCAD2D_TOOL_TOKEN` (the pipe and token of the private channel of the tools,
([Driving the app from another program](remote.md#the-channel-of-the-tools-and-runs)). It stays until the tool is unloaded or
the app closes.

- **Cost.** The first command of a tool took 0.37 s (the process started, `opencad2d` imported, the connection made, one run;
  0.37 s again with numpy); the next, in the same process, 16 ms. A kept process is about 66 MB, and numpy commits about 810 MB
  of address space on its own (the library's reservation; the app sets nothing). Ten tools kept alive are about 0.7 GB.
- **One library, two versions.** A process holds one version of numpy, so each tool has its own process and venv: one tool with
  `numpy==1.26.4` and another with `numpy==2.3.5` both run.
- **Threads.** A tool may start threads; one that is left running when the tool is unloaded is ended with the process.

### A venv for each tool

A tool has a venv of its own, `%LocalAppData%\OpenCAD2D\python\envs\<name>-<8 hex>` (the hex is the start of the SHA-256 of the
tool folder's full path, so two tools of one name in two places have two), made from the Python of Options > Files > Python, else
the newest 64-bit 3.11 to 3.15 the registry lists, else the Python the setup carries, and never from your own Python environment. It holds the packages of the
tool's `requirements.txt`, so a tool that pins `numpy==1.26.4` and another that pins `numpy==2.3.5` both install and both run.
The venv is made at the tool's first command, off the window's thread, while the drawing waits at `STAIRSPY is working...`.

- **pip and venv run isolated.** Every `python -m pip` and `python -m venv` the app starts passes `-I -X utf8`, so a `pip.py` in
  the folder the app was started from, or a `PYTHONPATH` or `PYTHONSTARTUP`, is never read by them (`-I` drops `PYTHONUTF8`, which
  `-X utf8` says again, so a path with a letter outside the ANSI page works). The app also removes `PYTHONPATH`, `PYTHONHOME` and
  `PYTHONSTARTUP` from the environment of the pip and venv runs (a tool's own run keeps them), since the venv's Python that pip is pointed at runs without `-I`.
- **Nothing is installed without a yes.** The app asks `pip install --dry-run --report` what would be installed and writes the
  list (the packages the file names first, then the ones they need, each with its version), then asks in a dialog, `Packages
  for Python tool Stairs` (Package, Version, Asked as: `shapely>=2.0`, or `for shapely`), or on the command line with FILEDIA 0
  (`Install with pip [Yes/No] <No>:`), before anything is installed. The list is made from wheels only (`--only-binary :all:`):
  pip reads a wheel's list of needs without running any code, and a package with only a source archive would have to be built,
  which runs its own code, so it is not taken, before the question or after it (the tool is then refused with pip's
  own lines and `A tool's packages come as wheels only`). While pip installs, the tool's row in Load/Unload
  Applications shows **installing…**; after a No it shows **needs packages** and the next command asks again; a failed install
  shows **install failed** and a red line with pip's first `ERROR:` line (a change that failed and left the tool on its old
  venv gives the red line and no badge). The venv is changed only after the Yes, and asked again when
  `requirements.txt` or the Python changes. What is installed is the list that was shown, each package as
  `name==version` with no dependency chosen again (`pip install --no-deps`): a release that appears while the question
  is open is not installed. Esc or No ends the run with `Stairs was not installed: its packages were not
  approved. To install them yourself, run: ...`. A tool with no packages asks nothing.
- **A lower bound is a version.** `numpy>=1.26` is installed as `numpy==1.26`: quick, and the same on every computer. Where pip
  has no wheel of `1.26` for the Python in use (it has only a source archive, or no such version), or `1.26` clashes with
  another line, the line is taken as written and pip picks. Neither says anything. Every try takes wheels only
  (`--only-binary :all:`), so a version that would have to be built from source is not taken: `numpy>=2.0` on
  Python 3.14 has no `2.0.0` wheel, the pinned try fails in 1.2 s, and the line as written takes the `cp314` wheel (about 3 s
  for the list); pinned without that, pip built numpy 2.0.0 for 150 s and the import failed. Any other form (`~=`, `<`, `*`, `>=1.26,<2`) goes to pip as written. `requirements.txt`
  names packages only, and a line is kept only where all of it is one, in plain ASCII: a name (`zope.interface`), optional
  `[extras]`, optional version clauses (`>=1.26,<2`, `==1.0.*`, `~=1.4`, `===1.0`) and an optional `; marker` of letters, digits, spaces,
  quotes, dots, brackets and comparison signs (`; python_version >= "3.11" and sys_platform == "win32"`), then a comment (`#` at the
  start or after a space) that may say anything. Anything else is refused with its line number, because pip reads a line in more
  ways than one: a word that starts with `-` makes the rest of the line pip's options, so `evil --no-binary evil` would let pip
  build (`requirements.txt line 3: options are not taken`); `${NAME}` is replaced by a variable's value (`a ${variable} is not
  taken`); a link or a path (`name @ https://host/pkg.tar.gz`, `git+https://...`, a URL, `./pkg`, `C:\pkg`, a name that ends as an
  archive does, `.whl`, `.zip`, `.tar.gz`, `.tar.xz`, with or without `[extras]`) is fetched and built (`a link or a path is not
  taken, only the names of packages`); a character that is not ASCII (a byte order mark is dropped only as the first character of the
  file), a control character, a line break pip splits at (a form feed, U+2028) or a line that ends in a backslash makes a second line
  for pip (`a control character is not taken`, `only ASCII characters are taken`). Code that is not on the index as a wheel goes in the
  tool's own folder, or the author is asked for a wheel. A marker is at most 1000 characters with at most 32 brackets nested. The
  needs of a wheel come from its own metadata, which the package index checks (PyPI refuses a direct reference at upload), so a
  tool should take its packages from a trusted index.
- **Errors say what to do.** A version that does not exist, two lines that clash, or no network give pip's own `ERROR:` lines,
  then `Stairs was not installed. If this computer is offline, connect and try again, or run: "<python>" -m pip --python
  "<venv>\Scripts\python.exe" install -r "<folder>\requirements.txt"`; where the venv is not made yet, the command that makes it
  comes first: `"<python>" -m venv --without-pip "<venv>", then "<python>" -m pip ...`. The venv that was there is left as it was.
  A pip run that takes over 10 minutes is ended with every program it started and counts as a failed install; it does not hold up
  the first command of another tool.
- **The app's own package is not installed.** A tool has the app's copy of `opencad2d` on its path, so a line that names
  it, at any version, and a package that asks for it install nothing of that name; the command that makes the venv says
  `opencad2d was not installed from the Python Package Index: a tool has the app's own copy.`
- **A change is built beside and swapped in.** When `requirements.txt` changes, the new venv is built next to the old one and
  replaces it once it works, with the tool's process stopped first; a failed install keeps the old venv working: the tool
  goes on running on it, ready as it was, and the failure lines (pip's own, a no to the question, an option line in the new
  file, a venv in use) come beside it, and the app writes them on the command line, after the first command of the tool, and in the log. A tool that has no venv yet is not started when its install fails: its run ends with the lines.
- **`opencad2d` is not installed in each venv.** A `.pth` file in the venv puts the app's own copy of the package and a base
  on the path, after the venv's own packages, so a tool may pin its own versions. The base, `python\base\cp314` for Python 3.14,
  holds pythonnet, clr_loader, cffi and pycparser, installed once for each Python version from the wheels the app ships in
  `python\wheels`, with no network and no question.

Measured on Python 3.14 (net48 test host, local wheels): the base 1.7 s once and 2.7 MB in 138 files; a venv with its `.pth`
75 to 98 ms and 0.54 MB in 19 files (`python -m venv` with pip: 4.0 s and 12 MB in 887 files); a tool with one package 2.1 s
(0.9 s for the list, the rest for the install); a tool already installed 0 ms; `import pythonnet, clr_loader` in a venv 0.1 s.

## What is not there yet

- A side panel, Properties rows and menus for a tool (the **not there** rows above), and a snap that depends on the cursor.
- A script editor, completion (Ctrl+Space) and a debugger; a console for typing Python an entry at a time.
- Systems other than Windows: the app is Windows only.

## See also

- [Python](../python.md): the library and the presenter from outside the app, the stubs, numpy in blocks and undo groups.
- [Python examples](../python-examples.md): four tools for the app, with what each prints, and fifteen more scripts for outside it.
- [AutoLISP](lisp.md): the other language of the command line; its prompts and Esc as Python does them.
- [Command plugins](plugins.md): a command written in a .NET assembly.
- [Driving the app from another program](remote.md): the same `Drawing` from outside the app.
- [Settings, autosave and the window](app.md#python-in-the-window): the Python setting.
