# Command plugins

A command written in C#, loaded into the presenter while it runs, as AutoCAD's NETLOAD loads one, and unloaded or loaded
again without a restart where the runtime allows. A plugin is a class whose methods are marked as commands; it asks its
prompts as the presenter's own commands do, edits through the document, and is held to the same gate and the same undo
steps. It is given as a .dll, or as a folder of source with a `.csproj` that the app compiles itself ([a plugin as C#
source](#a-plugin-as-c-source), which may name NuGet packages). Put it in the app's `Plugins` folder and it is loaded at
every start, as [below](#where-a-plugin-lives) says. Three samples are there already, `HelloWorld`, `DrawingInfo` and
`DrawRandom` ([the sample plugins](#the-sample-plugin)).

## A command

The sample below numbers the circles selected: it takes them (those selected before are taken, else it asks "Select
objects:"), asks for the number to start at, and writes a TEXT of each number at the circle's centre.

```csharp
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using OpenCAD2D;
using OpenCAD2D.Plugins;

[assembly: CadPluginApi("1.0")]

public sealed class CircleTools
{
    [CadSetting("Text height", Minimum = 0.1, Maximum = 1000)]
    public double TextHeight { get; set; } = 2.5;

    [CadCommand("NUMCIRCLES", Alias = "NC", Description = "Number the selected circles", UsesSelection = true)]
    public IEnumerable<CadPrompt> NumberCircles(CadCommandContext c)
    {
        foreach (CadPrompt prompt in c.SelectObjects())
        {
            yield return prompt;
        }

        var circles = new List<DxfCircle>();

        foreach (string handle in c.Selected)
        {
            if (c.Document.FindEntity(handle) is DxfCircle circle)
            {
                circles.Add(circle);
            }
        }

        if (circles.Count == 0)
        {
            c.Write("No circle was selected.");
            yield break;
        }

        yield return CadPrompt.ForInteger("Start at", null, "1");
        int number = c.Input.Kind == CadInputKind.Number ? (int)c.Input.Number : 1;
        double height = TextHeight;

        // One call is one undo step; a refusal is written on the command line by Apply itself.
        c.Apply(null, scope =>
        {
            foreach (DxfCircle circle in circles)
            {
                var text = new DxfDBText();
                text.SetDatabaseDefaults(c.Database);
                text.Height = height;
                text.TextString = (number++).ToString(CultureInfo.InvariantCulture);
                text.Justify = DxfAttachmentPoint.MiddleCenter;
                text.AlignmentPoint = circle.Center;
                scope.Append(c.Space, text);
            }
        });

        c.Write("Numbered " + circles.Count + " circles.");
    }
}
```

The method is an iterator, like the presenter's own commands: it yields each [`CadPrompt`](xref:OpenCAD2D.CadPrompt)
and reads the answer from `c.Input` when it is resumed, so it runs inside the command line with no thread of its own. That
is the one difference from AutoCAD's `[CommandMethod]`, which blocks on its prompts: a method that returns `void` and blocks
is refused, because it would have to run on a thread while the window waits and then reach the canvas from that thread,
which WPF does not allow.

| The attribute | Says |
|---|---|
| [`[CadCommand("NAME")]`](xref:OpenCAD2D.Plugins.CadCommandAttribute) | the method is a command; `Alias`, `Description`, and `UsesSelection` for a command that takes the objects selected before it, as MOVE does |
| [`[CadSetting("Label")]`](xref:OpenCAD2D.Plugins.CadSettingAttribute) | a public property is a setting the presenter shows; `Description`, `Minimum`, `Maximum` |
| [`[assembly: CadPluginApi("1.0")]`](xref:OpenCAD2D.Plugins.CadPluginApiAttribute) | the least version of the plugin API the assembly needs; none is taken as 1.0 |

A command method may be static, or an instance method of a public class that is not generic and has a public constructor
that takes nothing, of which the plugin makes one when it is loaded. A setting is a property with a public get and set of
type `double`, `int`, `bool`, `string` or an enumeration, which the presenter draws a box for itself, so a plugin never
touches the window. A method or a class that cannot be one is left out, and each is a line in [`CadPlugin`](xref:OpenCAD2D.Plugins.CadPlugin)`.Problems`.

What the plugin can use is the public API of [`CadCommandContext`](xref:OpenCAD2D.CadCommandContext) and
[`CadDocument`](xref:OpenCAD2D.CadDocument): `SelectObjects()`, `Selected`, `Input`, `Write`, `Apply`,
`OpenUndoStep()`, `Remembered`, the document's entities, layers and selection, the `CadPrompt.For...` methods for a point, a
distance, an angle, an object, a keyword, a string or an integer, and the [`CadLayerEditor`](xref:OpenCAD2D.CadLayerEditor), [`CadGrips`](xref:OpenCAD2D.CadGrips) and [`CadPropertyEditor`](xref:OpenCAD2D.CadPropertyEditor)
calls. It reaches no internals.

## Running it

```csharp
CadPlugin plugin = CadPlugin.FromAssemblies("Circle tools", new[] { typeof(CircleTools).Assembly }, "1.0.0");
var registry = CadCommandRegistry.CreateDefault();
plugin.AddTo(registry);                          // NUMCIRCLES, and NC as its alias
var session = new CadCommandSession(document, registry);    // a document of three circles

session.Feed("NC");      // Select objects:
session.Feed("ALL");
session.Enter();         // Start at <1>:
session.Feed("7");       // three circles: TEXTs 7, 8 and 9, "Numbered 3 circles."
```

The three circles are numbered 7, 8 and 9 in one undo step, `NUMCIRCLES (3)`. This is also how a plugin's own tests run it:
`FromAssemblies` makes the plugin from assemblies already loaded, and a [`CadCommandSession`](xref:OpenCAD2D.CadCommandSession) runs its commands with no window.

Every run is one undo step whatever it edits through the document. A run that throws has every change of it taken back, the
error is written on the command line with the plugin's name and logged as a Warn, and the document is as it was.
Entities that have an [owner](owners.md) are refused by the owner's rule, not by the plugin: the gate is the document's.

A setting is read from and written to the plugin's property through [`CadPluginSetting`](xref:OpenCAD2D.Plugins.CadPluginSetting)`.Value`, and a value out of its range
is refused, the plugin keeping the one it had: setting the text height to 0.05 throws `The setting Text height lies from 0.1
to 1000.`

## The manifest

A plugin says what it is in a `plugin.json`, read without loading any code:

```json
{ "id": "circle-tools", "name": "Circle tools", "version": "1.0.0", "author": "Nguyen Thang",
  "kind": "command", "minimumApiVersion": "1.0", "commands": [ "NUMCIRCLES" ], "icon": "icon.png" }
```

Only the name is needed: the id is the name where none is given, the kind "command", the API version 1.0.
A command is a name or an object, `{ "name": "NUMCIRCLES", "alias": "NC", "description": "Numbers the circles", "usesSelection": true }`
(`CommandEntries`; `Commands` is the names), and a `"ribbon"` of tabs of panels of buttons that start a command (`Ribbon`) is
what a [Python tool](python.md#pluginjson) declares for the window; a C# plugin adds to the window in code, as
[below](#what-a-plugin-adds-to-the-window).
[`CadPluginManifest.Parse(json)`](xref:OpenCAD2D.Plugins.CadPluginManifest) reads it, and `Refusal()` says
why the presenter will not load it: a kind other than "command", or a newer plugin API than this build's, which is 1.9
(`CadPlugin.ApiVersion`, compared with missing build/revision parts treated as `0`, so `"1.9"`, `"1.9.0"` and `"1.9.0.0"`
all match): `The plugin Future needs version 2.0 of the plugin API, and this presenter has 1.9: it needs a newer
presenter.` A plugin that adds to the window, as [below](#what-a-plugin-adds-to-the-window), states 1.1; one that uses
slide-outs, dialog launchers, macro buttons or `CadSnapRequest.BlockReferences` states 1.2; one that uses the
[editor](#the-editor-the-view-selection-and-variables) states 1.3; one that uses the
[open drawings](#the-open-drawings-open-add-show-and-close) states 1.4; one that uses the
[dry run of an edit](#the-editor-edits) (`CadEditor.Check`) states 1.5; one that leaves locked layers out of that dry
run (`CadEditor.Check(edit, ignoreLockedLayers)`) states 1.6; one that hears the [events](#events) of the command line and of saving states 1.7, and one that hears the [object events](#object-events) (`ObjectAppended`, `ObjectModified`, `ObjectErased`) or reads `CadDocumentChangedEventArgs.Records` states 1.8, and one that reads `CadPluginHost.Documents` and hears the [events of the drawings](#drawing-events) (`DocumentCreated`, `DocumentActivated`, `DocumentToBeDestroyed`, `BeginQuit`, `Idle` and the others), or the table records and block contents the object events tell of (`CadObjectEventArgs.Table`, `Name`, `Block`), or the [copy events](#copy-events) of a document (`BeginDeepClone`, `BeginInsert`, `BeginWblockBlock`, `XrefSubCommandStart` and the others) or the [events of the command line's input](#input-events) (`PromptingForPoint`, `PromptedForPoint`, `EnteringQuiescentState` and the others), states 1.9.

A [Python tool](python.md#pluginjson) declares two more things the app shows with no Python running, a C# plugin declaring them in
code instead (`CadCustomSnap` through the host, `[CadSetting]` on a property): `"snaps"` and `"settings"`.

```json
{ "name": "Circles",
  "snaps": [ { "keyword": "CTOP", "name": "Circle top", "entityTypes": [ "CIRCLE" ], "glyph": "quadrant", "onByDefault": true } ],
  "settings": [
    { "name": "textHeight", "label": "Text height", "kind": "number", "default": 2.5, "minimum": 0.1, "maximum": 1000,
      "description": "How high the marks are written." },
    { "name": "side", "kind": "choice", "choices": [ "Left", "Right" ], "default": "Left" } ] }
```

- **A snap** (`CadPluginManifest.Snaps`, a `CadPluginSnapEntry` each) needs a `keyword`, in capitals however written, and a `name`;
  one without either is passed over, as a ribbon button without text is. `entityTypes` are DXF names (`CIRCLE`, `ARC`, `LWPOLYLINE`),
  none for every entity. The `glyph` is the name of a built-in marker, `quadrant` or `endpoint` or any other of `CadSnapKind` that
  has one, in any case; or strokes in pixels about the point, Y down, as `CadMarkerStroke` has them,
  `[ { "points": [[-4.5, 4.5], [4.5, 4.5], [0, -4.5]], "closed": true, "dotted": false, "filled": false } ]`; none is the default
  square with a dot. A name no marker has, or a stroke with fewer than two points, is not passed over: the manifest does not read.
- **A setting** (`CadPluginManifest.Settings`, a `CadPluginSettingEntry` each) has a `name` (letters, digits and underscores, not
  starting with a digit, once in the file), a `kind` of `number`, `integer`, `boolean`, `text` or `choice` (with its `choices`),
  and a `default` of that kind, in the range for a number, one of the choices for a choice. The `label` is the name where not
  given; `minimum`, `maximum` and `description` are optional. A setting that breaks a rule makes the manifest unreadable, with the
  rule in the message: `The setting textHeight: the default 0.05 lies outside 0.1 to 1000.` A C# plugin's `"settings"` and `"snaps"` are not read
  at all, so that a mistake in them does not keep it from loading (`CadPluginManifest.Snaps` and `Settings` are empty for it).
- **The values** a user gives settings are kept in the settings file, `pluginSettings`, one entry per setting as
  `Circles/textHeight=2.5`: the plugin's name as Load/Unload Applications shows it (a `%` in it written `%25` and a `/`
  written `%2F`), a slash, the setting's name and the value in the
  invariant culture (`True` or `False` for yes or no, the name of a choice). A setting at its default has no entry; the entries of
  a plugin that is not loaded stay; a value the setting no longer takes (a range a new version narrowed) is dropped with a line
  in the log and the default kept. A C# plugin's properties are given their kept values when the plugin loads.

A plugin targets netstandard2.0 and references `OpenCAD2D.Core` (and `GeometryHelper` when using DXF or geometry types) without copying them: the presenter gives a
plugin its own, so that the `CadCommandContext` it is handed is of the type it was built against.

## Where a plugin lives

The app has a `Plugins` folder beside `OpenCAD2D.exe`, as it has `Fonts`, `Hatches`, `Linetypes` and `Lisps`
([`CadSupportKind.Plugins`](xref:OpenCAD2D.CadSupportKind)). The build copies it, with a `README.txt`, to the
output of every project that uses the presenter. To install a plugin, put it there:

- **A .dll** directly in `Plugins`: one plugin, named as the file without its extension (`NumberCircles.dll` is the plugin
  `NumberCircles`). A `plugin.json` beside it is not read here, since one file could not name every .dll of the folder.
- **A folder** in `Plugins`, at any depth, that holds .dll files directly: one plugin made of those .dll files, its own and
  the libraries it needs, and the walk does not go below it. Where the folder has a `plugin.json`, that gives the plugin its
  name, version and API, as above; where it has none, the plugin is named after the folder.
- **A folder with a `.csproj`** is one plugin given as C# source ([below](#a-plugin-as-c-source)), the walk not going below
  it either; a folder that holds only `.cs` files is refused, and says it needs a `.csproj`.
- **A folder with no .dll, no `.csproj`, no `.cs` and no `plugin.json`** is walked into: `Plugins\Company\ToolA\ToolA.dll` is the plugin `ToolA`,
  and `Plugins\Company\ToolB\ToolB.dll` the plugin `ToolB`. A folder that directly contains any `.cs` file stops the walk there
  (and is refused if it has no `.csproj`), so subfolders beneath it are not visited. A subfolder of a plugin's own folder is not looked at, since the
  plugin is the folder above it. A subfolder that is a junction or a symbolic link, or is hidden or a system folder, is not
  entered, and one that cannot be read is passed over.

Everything there is loaded once, when the app starts, in the order of the walk: the `.dll` files directly in `Plugins` first,
by the order of their names (either case the same), then any lone `.cs` files directly in `Plugins` (each refused with the lone-source message),
then the folders, depth first, the folders of each level in the same
name order; then the plugins of the startup list below. Loading goes through the manager
described next, so a plugin of `Plugins` is copied to the shadow folder, loaded into its own load context on .NET 8, added
to the command line of every drawing, written in the load log and given the plugin API's window extensions. The folder
lies under the program folder, so it is a trusted folder, and no question is asked. A file that is not a plugin (a library
with no command, say) or that cannot be loaded is one line of the log, and the next file loads; a plugin loaded already is
not loaded twice. A .ghplugin put there is not read: a plugin is no longer a package.

A .dll or a folder at a place of your own, such as a build output, loads for the session with `PLUGINLOAD` (a `plugin.json`
beside a .dll is read there, and where there is none the plugin is named after the `.dll` file without its extension), and at every start from
the startup list below. A place of your own is outside the trusted folders, so at SECURELOAD 1 the first load asks Always Load, Load Once or Do Not Load, and at 2 it is refused; put the build folder in TRUSTEDPATHS (`C:\Dev\Labels\bin\...`) to build and `PLUGINRELOAD` with no question ([Trusted folders and SECURELOAD](#loading-and-unloading)).

## What a plugin brings with it

A library beside the `.dll` is found, and each plugin has its own, so two plugins may run two versions of one. A library
under `runtimes\win-x64` or `runtimes\win` (`lib\net8.0`, or `native`) is taken ahead of a file of the same name beside
the plugin, which in a NuGet package built for several systems is a stub. The `.pdb` beside the `.dll` goes with it, so an
exception names the source file and line, and the file you built is not held.

A plugin that calls `Assembly.LoadFrom` on a tool built over OpenCAD2D.Mgd has that tool's commands and LISP functions when
the call returns, as in AutoCAD 2021. That is the plugin's own code loading a file, so SECURELOAD and the trusted folders
are not asked: trust a plugin only as far as you trust what it loads. .NET frees nothing loaded this way: `PLUGINUNLOAD`
takes its commands away, and `PLUGINRELOAD` gives back the same build until the app restarts. A call on a thread of the
plugin's own registers nothing. `OpenCAD2D.Runtime.ExtensionLoader.Load(path)` loads as `NETLOAD` does, behind the trusted
folders. A tool still built against AutoCAD's libraries is refused, and told to use [the converter](converter.md).

For the folder of a plugin, a library under `runtimes` that runs in the place of one beside the plugin is asked about too,
so TRUSTEDPATHS needs `D:\Tools\Stairs\...`, not `D:\Tools\Stairs`, to load it without a question.

A command run by a program (Remote, the MCP server, the Python package) takes its answers from what is sent with it
(`SendCommand("STAIRS\n3000\n")`); one that waits for more returns at the timeout with its prompt, and a tool's dialog is
refused there, with words the program gets back.

## `.bundle` folders

A folder `Stairs.bundle` with a `PackageContents.xml`, as AutoCAD's autoloader reads it, is loaded at start when it lies in
one of three `ApplicationPlugins` folders: beside `OpenCAD2D.exe`, `%ProgramData%\OpenCAD2D\ApplicationPlugins` (every
user) and `%AppData%\OpenCAD2D\ApplicationPlugins`. AutoCAD's own folders are not read.

```xml
<ApplicationPackage SchemaVersion="1.0" Name="Stairs" AppVersion="1.0">
  <Components>
    <RuntimeRequirements OS="Win64" Platform="AutoCAD*" SeriesMin="R24.0" SeriesMax="R24.0"/>
    <ComponentEntry ModuleName="./Contents/Stairs.dll" LoadOnCommandInvocation="True">
      <Commands><Command Global="STAIRS" Local="STAIRS"/></Commands>
    </ComponentEntry>
    <ComponentEntry ModuleName="./Contents/stairs.lsp"/>
  </Components>
</ApplicationPackage>
```

- A `Components` block is taken where its `RuntimeRequirements` allow Windows (`Win64`), AutoCAD (or `OpenCAD2D`) and the
  series R24.0, AutoCAD 2021's; what a file does not say, it does not ask for.
- A `.dll` loads as a plugin; with `LoadOnCommandInvocation` and no `LoadOnAutoCADStartup`, at the first start of one of
  the commands it lists. Those names are known from the start, and a name the app has already is left to the app.
- A `.lsp` loads into every drawing opened, after the `Lisps` folder.
- A `.cuix` [shows its ribbon tabs and menus](app.md#the-menus-and-ribbon-of-a-tools-cuix) as long as the bundle is loaded:
  it is not kept by itself, and CUIUNLOAD leaves it. One that cannot be read is left out with why.
- `.cui` and `.mnu` menus, `.mnl`, `.arx` and `.dbx` modules, `.fas` and `.vlx` are left out, each named on the command line.
- A bundle is trusted no more than any other folder: only one beside `OpenCAD2D.exe` loads without SECURELOAD's question.
  Where the answer is no, a command that waits writes why, runs nothing and asks again the next time.
- A `ModuleName` that leads out of the bundle's folder is not looked for. A `PackageContents.xml` with a DTD, or larger
  than 4 MB, is not read.
- [Load/Unload Applications](lisp.md#appload) names each part's bundle and state: `Stairs: loaded`,
  `Stairs: loads with its command`, `Stairs: not loaded` or `Stairs: left out`.
- The trusted folders and SECURELOAD hold as for any plugin: unlike AutoCAD, which trusts its own `ApplicationPlugins`
  folders, only the one beside the app is trusted without a question, unless `TRUSTEDPATHS` lists the others.

## A plugin as C# source

A command plugin can be given as a folder of C# source with a `.csproj`, and no build: the app reads the `.csproj`, compiles
the `.cs` files when it loads the folder, and the plugin then goes the way a .dll goes. This is the app on .NET 8 only;
hosted in Tekla on .NET Framework, such a folder is refused with `C# source plugins need the .NET 8 app; ...\Stairs was not loaded.`

```
Plugins\Stairs\
    Stairs.csproj
    StairsCommands.cs
    Geometry\Steps.cs          (any depth)
    plugin.json                (optional, as for a .dll)
```

- **The folder** holds exactly one `.csproj` directly in it, and the plugin is named after the folder (or its `plugin.json`).
  Two `.csproj` files are refused with `<folder> holds 2 .csproj files: a plugin folder holds one.` Whatever `.dll` files lie
  in the folder, it is a source plugin: they are only the libraries the `.csproj` names.
- **The sources** are every `.cs` below the folder, as the SDK takes them: but `bin\` and `obj\` of the folder, and what
  `<Compile Remove="...">` takes out (`*`, `**` and `?` globs, relative to the folder).
- **A lone `.cs`** (in `Plugins`, or given to `PLUGINLOAD`) is not a plugin: it is refused with
  `Stairs.cs is a lone source file: a C# plugin is a folder with a .csproj. Put it in Plugins\Stairs\ with Stairs.csproj (see the plugin guide).`
  A folder of `.cs` files with no `.csproj` is refused the same way.

They load as a .dll does: from the `Plugins` folder at every start (the folders with a `.csproj`, a .dll or a `plugin.json`,
after the .dll files), with `PLUGINLOAD` (a folder, or its `.csproj`), from the startup list, and again with
`PLUGINRELOAD`, which compiles the edited source. The trusted folders and the question about a folder that is not trusted
are the same, and the question comes before anything is compiled.

```csharp
using System.Collections.Generic;
using OpenCAD2D;
using OpenCAD2D.Plugins;

namespace Stairs
{
    public sealed class StairsCommands
    {
        [CadCommand("STAIRS")]
        public IEnumerable<CadPrompt> Draw(CadCommandContext c)
        {
            c.Write("Steps: " + (int)System.Math.Ceiling(3000.0 / 175.0)); // Steps: 18
            yield break;
        }
    }
}
```

The `.csproj` is the smallest a Visual Studio user writes, and Visual Studio builds the same folder:

```xml
<Project Sdk="Microsoft.NET.Sdk">
    <PropertyGroup>
        <TargetFramework>net8.0-windows</TargetFramework>
        <UseWPF>false</UseWPF>
    </PropertyGroup>

    <ItemGroup>
        <PackageReference Include="OpenCAD2D.Core" Version="1.0.0" />
    </ItemGroup>
</Project>
```

Saved as `Plugins\Stairs\Stairs.csproj` and `Plugins\Stairs\StairsCommands.cs`, it loads at the next start with
`Loaded Stairs 1.0.0: STAIRS.`, and `STAIRS` writes `Steps: 18`. (The app does not ship this one; the folders it does ship
are [the sample plugins](#the-sample-plugin).) The version is the `.csproj`'s `Version` (1.0.0 where it has
none), written into the assembly as the SDK writes it.

**What the `.csproj` says.** It is read with no MSBuild, and these are honoured:

| In the `.csproj` | What the app does |
|---|---|
| `AssemblyName` | the assembly's name; the name of the `.csproj` without its extension where there is none |
| `Version` | the assembly version, file version and informational version (`1.2.3-beta.1` gives `1.2.3.0` and `1.2.3-beta.1`); `GenerateAssemblyInfo` false leaves them out, and a source with its own `[assembly: AssemblyVersion]` then does not clash |
| `LangVersion` | `latest` (the default), `default`, `preview`, `13.0`, `7.3`...; one the compiler does not know is an error of its line |
| `Nullable` | `enable`, `disable` (the default), `warnings` or `annotations` |
| `ImplicitUsings`, `UseWPF`, `UseWindowsForms` | the SDK's global usings: `System`, `System.Collections.Generic`, `System.IO`, `System.Linq`, `System.Net.Http`, `System.Threading` and `System.Threading.Tasks`, less `System.IO` and `System.Net.Http` for `UseWPF`, plus `System.Drawing` and `System.Windows.Forms` for `UseWindowsForms` |
| `<Using Include="...">`, `<Using Remove="...">` | a global using; `Static="true"` and `Alias="..."` as in the SDK; `Remove` takes out an implicit using (`System.Net.Http`) and an `Include` of the same name before it |
| `DefineConstants`, `AllowUnsafeBlocks` | as in the SDK |
| a `.xaml` file in the folder | not compiled: `Stairs.csproj: XAML is not compiled (View.xaml): build the views in code.` is said, and the sources are built without it |
| `<PackageReference>` to `OpenCAD2D.Core`, `OpenCAD2D.Remote`, `OpenCAD2D.Rendering`, `OpenCAD2D.Wpf` or `GeometryHelper` | the app's own: the plugin is built against the app's copy and nothing is downloaded, never asked of nuget.org. A version above the app's gives a line and the compile goes on against the app's: `Stairs was written for OpenCAD2D.Core 1.2.0; this app has 1.0.0.` |
| `<PackageReference>` or `<Reference>` to `OpenCAD2D.Mgd` | the app's own library of tools written for AutoCAD: the plugin is built against it only where the project names it |
| any other `<PackageReference>` | a NuGet package, restored from nuget.org after asking (see *NuGet packages* below); one with `PrivateAssets="all"`, or an `IncludeAssets` with none of `compile`, `runtime` and `all` (an analyzer, `CSharpier.MsBuild`), is for the build alone and is skipped |
| `<Reference Include="...">` | a name of the app's own (the five above, or an assembly of .NET or WPF) is the app's, and its `HintPath` is ignored, so a project that points at `C:\Program Files\OpenCAD2D\OpenCAD2D.Core.dll` loads unchanged; any other needs a `HintPath` to a .dll inside the plugin's folder |
| `<Compile Remove="...">` | takes files out of the sources |

The preprocessor symbols are the SDK's for `net8.0-windows` in Release (`TRACE`, `RELEASE`, `NET`, `NET8_0`, `NETCOREAPP`,
`WINDOWS`, `WINDOWS7_0`, and every `NETx_OR_GREATER`, `NETCOREAPPx_OR_GREATER` and `WINDOWS7_0_OR_GREATER` up to .NET 8),
then the project's own `DefineConstants`. Warnings of the compiler are not shown.

**What it does not say.** Each of these is a line of the load log, and the plugin loads:

- an element with a `Condition` (a property, an item, or a whole group) is skipped:
  `Stairs.csproj: <PropertyGroup Condition="'$(Configuration)' == 'Debug'"> was not read (conditions are not evaluated).`
  (only where it holds something above; one that holds only a `Description` is passed over without a word);
- `Directory.Build.props`, `Directory.Build.targets` and `Directory.Packages.props` in the plugin's folder are not read:
  `Stairs.csproj: Directory.Build.props is not read.`;
- a value with `$(...)` in it is taken as written: `Stairs.csproj: <AssemblyName> holds $(...), which is not expanded; '$(MSBuildProjectName)Tool' is taken as written.`;
- a `TargetFramework` that is not `net8.0`, `net8.0-windows...` or `netstandard2.x`: `Stairs.csproj: TargetFramework net6.0 is not net8.0 or netstandard2.x; the app compiles for its own .NET 8.`

**What it cannot take.** The plugin is not loaded, and each is one error line in the form of a compiler's,
`Stairs.csproj(7,10): error OC0002: ...`: `EnableDefaultCompileItems` false, a `<Compile Include>` naming a file outside the
folder, a `<ProjectReference>`, a `<PackageReference>` with no version, a `<Reference>` with no `HintPath`, and a
`<Reference>` whose `HintPath` is outside the folder or not a .dll (`error OC0001: <Reference> takes a .dll inside the tool's folder: '..\x.dll'`);
one whose .dll is missing is `error CS0006: Metadata file 'libs\x.dll' could not be found`. A file that is not an
SDK-style project (`<Project Sdk="...">`) is refused too.

**What the source can use.** The .NET 8 runtime the app runs on, WPF, `GeometryHelper`, `OpenCAD2D.Core`, `OpenCAD2D.Remote`,
`OpenCAD2D.Rendering` and `OpenCAD2D.Wpf`, as a .dll plugin can, the libraries the `.csproj` names and the NuGet packages it asks for.

**NuGet packages.** A `<PackageReference Include="Foo" Version="1.2.0" />` that is not the app's own is a package of nuget.org. The app restores
it with no .NET SDK, as `dotnet restore` does, and compiles and runs the plugin against it.

- **The version** is the lowest the source has that meets the reference, never the newest: `Version="13.0.3"` means 13.0.3 or
  higher, so it is 13.0.3 where nuget.org has it, on every computer. The dependencies of the version chosen are taken for
  `net8.0-windows` the same way, and a package met twice (two packages that both need `Foo`) is taken at the higher of the
  two lowest versions. Then every range is checked, and what no version meets is refused with a line of the
  `.csproj`'s, in the form of a compiler's:
  `Stairs.csproj(6,10): error NU1107: Stairs needs Foo [2.0.0, 3.0.0); Bar 1.0.0 needs Foo [1.0.0, 2.0.0); no version meets both.`
  A reference lower than what another package needs is refused as the SDK refuses it (NU1605):
  `Stairs asks Foo 1.0.0, and Bar 2.0.0 needs Foo 1.2.0 or higher.` A version or package the source lacks is NU1102 or
  NU1101. A floating range, `Version="1.*"`, takes the highest 1.x, once: the line
  `Stairs.csproj: Foo 1.* is a range: Foo 1.4.2 was chosen and stays until the .csproj changes.` says which, and the choice is
  kept (PLUGINRELOAD does not choose again) until the `.csproj` changes.
- **The assets** are the nearest framework's, as Visual Studio picks them: `Newtonsoft.Json` 13.0.3 gives `lib/net6.0`, not
  `lib/netstandard2.0`; a package with only `lib/net48` is refused (`Foo 1.0.0 has nothing for net8.0-windows7.0 (it has net48).`).
  The plugin compiles against `ref/` where a package has it, else `lib/`.
- **Asking.** Nothing is downloaded without a yes. Before the first download of a plugin's packages, and again when its
  list changes, the app lists them (the plugin's own references first, then the rest, each in order of the id, those
  already in the cache marked) and asks to download them from nuget.org. The app asks with a window, **Packages for
  Stairs**, over the main window: one sentence that names the plugin and its `.csproj` and counts the packages still to
  download, a table (Package, Version, State) with the plugin's own packages first, in bold, then what they need, each State
  `download` (blue) or `in the cache`, the sentence that loading runs the plugin's code and its packages' code with your
  rights and that the packages are kept in `%LocalAppData%\OpenCAD2D\NuGet`, and at the foot `From nuget.org` with the
  buttons **Don't load** and **Download and load**. Esc and the close button are Don't load. The restore itself runs on the
  window's thread, as the compile does, so the window waits for it as it waits for a compile. With `FILEDIA` 0 (as AutoCAD's
  commands fall back to the command line) a typed `PLUGINLOAD`, which then asks its path on the command line, and `PLUGINRELOAD`
  ask on the command line instead of with the window: the load stops before anything is downloaded, the packages still to
  download are written, one to a line (`Stairs needs these packages from nuget.org:`, then `  Newtonsoft.Json 13.0.3`, and
  `  Foo 1.0.0 (needed by another)` for one the `.csproj` does not name), and `Download these packages? [Yes/No] <No>:` is
  asked. Yes downloads them and loads the plugin; No or Enter leave it not loaded, with the same badge **needs packages**
  in Load/Unload Applications as the window's Don't load; Esc cancels the command and leaves the plugin as it was. A load with
  `FILEDIA` 1 asks the window, as before. A no leaves the plugin not loaded
  (`Stairs was not loaded: its packages were not downloaded.`), and so does a host that has no way to ask. No question is put
  where every package is in the cache already.
- **Offline.** A source that cannot be reached, or a download that fails, leaves the plugin not loaded:
  `Stairs was not loaded: nuget.org could not be reached (<why>). Connect and run PLUGINRELOAD Stairs.` A package cut short
  does not count: a package is in the cache once its `.sha512` file is written, after everything else.
  A connection to the source is given up after 5 s, so the line comes after about 5 s even where a firewall drops the
  packets and nothing answers (5 s in two runs, to an address no router carries; Windows alone waits 42.8 s over its two tries),
  and a request whose server sends nothing for 30 s is given up; NuGet tries such a request again, so the line (`The request timed out.`) can come after about 90 s.
- **Where.** The packages are extracted into `%LocalAppData%\OpenCAD2D\NuGet\packages` in the layout of NuGet's global-packages
  folder (`<id>\<version>\`), shared by every plugin, and their signatures are checked as `dotnet restore` checks them. The
  source is nuget.org only: no `nuget.config` is read. The list a plugin resolved to (ids, versions, the SHA-512 of each
  package, the files used) is kept in `%LocalAppData%\OpenCAD2D\PluginCache\<plugin>\packages.<key>.json`, the key the
  SHA-256 of the `.csproj`: a start with an unchanged `.csproj` and every package in the cache reads it and asks nothing of
  nuget.org, so the 1 to 3 s of version lists are not spent again. The packages' ids, versions and SHA-512 are part of the
  build's cache key.
- **Two versions of one package.** Each plugin has a load context of its own and loads a package's assembly from the
  cache folder in place, after its own folder, so a plugin with `Foo 1.0.0` and another with `Foo 2.0.0` both run, each with
  its own. This holds for a library the app does not carry itself. A name the app has (the .NET runtime and its libraries,
  WPF, SkiaSharp, Roslyn's and NuGet's own, `Newtonsoft.Json` among them) is **shared**: the app's copy is compiled against and
  runs (also where the app's copy lies in the app's folder and in no .NET folder: a plugin that asks `Newtonsoft.Json` 13.0.3
  compiles `JsonConvert.SerializeObject(5)` against the app's own `Newtonsoft.Json.dll`), and a package that asks a higher assembly version gets a line: `Stairs asks System.Text.Json 11.0.0; the app runs 10.0.0.`
- **Native files.** A package's `runtimes\win-x64\native\*.dll` (or `runtimes\win\native`) is loaded by its full path in the
  cache folder when the plugin's code asks for it by name. .NET cannot unload a native library, so it stays loaded until the
  app exits, also after the plugin is unloaded. Two plugins with two different native files of one name (`foo.dll`) load
  side by side and each calls its own: the second plugin's call reaches its own file, not the first's (tested with two files
  of Windows given the one name). So PLUGINRELOAD with a new native version loads the new file beside the old one, which
  stays in memory until the app is closed.
- **Size.** The NuGet client in the app is `NuGet.Protocol` 7.9.0 (Apache-2.0), the last that targets `net8.0`, with its
  libraries and `Newtonsoft.Json` (the runtime of the app carries `System.Security.Cryptography.Pkcs` already): 7 files and
  3 060 832 bytes (2.9 MB) more in the app's folder ([Installing with the setup](app.md#installing-with-the-setup) has
  the whole setup). Its notice is in `THIRD-PARTY-NOTICES.md`, which the setup installs beside the app.

**The cache.** The build is kept in `%LocalAppData%\OpenCAD2D\PluginCache\<plugin>`, named by the SHA-256 of the `.csproj`,
each source's path from the folder and bytes, the referenced libraries, each package's id, version and SHA-512, the app's version and the runtime's version. A
start with unchanged files takes it from there and does not load the compiler at all; a change of one byte, even in the
`.csproj`, compiles again, and the build it replaces is deleted. The first compile of a session takes about 0.9 s (the
compiler's own start: a plugin of two files, 220 lines, measured on .NET 8.0.28), a compile after that about 20 ms. The PDB
holds the sources, so a stack trace names the file and the line.

**Errors.** A source that does not compile is not loaded, and the command line says why, a line per error, the first 20
by file, line and column, a file below the folder by its path from it (`Geometry\Steps.cs(5,81)`); warnings of the compiler
are not shown:

```
Plugin Stairs was not loaded: 1 error
Stairs.cs(12,9): error CS0103: The name 'x' does not exist in the current context
```

There is no file watcher: after saving a change, `PLUGINRELOAD` takes it.

**In the window.** [Load/Unload Applications](lisp.md#appload) lists a source plugin with the Kind `C# source`, in light
purple, and counts it in a chip of its own, `C# source 1`, after `Plugins`, which counts the .dll plugins only. A
`.csproj` loaded with Load… or dropped on the table loads its folder, and so does **Load folder…**, which asks for the
folder with a folder dialog (a folder with a `requirements.txt` is a [Python tool](python.md#where-tools-load-from) and
loads as one). The Open dialog of Load… and of NETLOAD offers `C# plugin (*.csproj)`; a lone `.cs` has no file type of its
own, and one chosen with All files is refused with the line that says how to make it a folder. A source that does not compile is not loaded (a
reload leaves its row unticked), and the red line under the table reads
**Stairs.csproj** `did not compile: 2 errors. Stairs.cs(12,9): error CS0103: ...` with `Every error is on the command line`
on the right; its tooltip holds the whole message.

A plugin held back by its packages keeps its row, unticked, with a badge after its name. **needs packages** (amber) is a
plugin whose question was answered No: ticking its row asks again, and Yes loads it. **install failed** (red) is a plugin
whose packages could not be restored (nuget.org could not be reached, or NU1101, NU1102, NU1107 and the like): the red line
reads **Stairs** `was not installed: ` and the first error, with `Every line is on the command line` on the right, and the
tooltip holds the whole message; ticking the row tries again. A plugin that loads has no badge, and Remove takes the row
out. The badge is kept for the session; a row remembered from an earlier session has none, and ticking it asks as ever.

## Loading and unloading

[`CadPluginManager`](xref:OpenCAD2D.Plugins.CadPluginManager) keeps the plugins of a presenter. Its commands
are the ones AutoCAD users know:

| Command | Alias | Does |
|---|---|---|
| `PLUGINLOAD` | `NETLOAD` | loads a .dll, a .csproj or the folder of a plugin, for this session |
| `PLUGINUNLOAD` | | unloads a plugin by name: its commands go from every drawing |
| `PLUGINRELOAD` | | loads it again from its file: change the code, build, reload, without restarting |

`OpenCAD2D.exe --plugin C:\tools\Posts\bin\Posts.dll plan.dwg` starts the app with the drawing and loads the plugin once
it is shown, asking as `PLUGINLOAD` does where the folder is not trusted; `--plugin` may be given more than once. Such a
start opens a window of its own even where the app runs, which is what a debugger needs
([Coming from AutoCAD](from-autocad.md#debugging)).

The window's PLUGINLOAD shows a file dialog; the manager's own, which `Attach(registry)` adds to a command line, asks for a
path on the line. `SetLoadAtStartup(name, true)` puts a plugin on the startup list, which a plugin of the `Plugins` folder
needs not, as it loads at every start anyway; `LoadAtStart()` loads each .dll and each folder of the plugin folder, in the
order [above](#where-a-plugin-lives), then the startup list. `Remove(name)` forgets a plugin that is not of the `Plugins` folder:
it is unloaded, taken out of `Plugins` and off the startup list, and Remove of Load/Unload Applications calls it. A plugin of the
`Plugins` folder is taken out of the app by deleting its file or folder: there is no install or uninstall command.

**Trusted folders and SECURELOAD.** Loading a plugin runs its code with the user's rights, so, as AutoCAD 2021 does for
NETLOAD (measured in accoreconsole), the app's plugins stand behind the same gate as AutoLISP, set by the system variables
[SECURELOAD and TRUSTEDPATHS](lisp.md#trusted-folders-and-secureload) and Options › System › Security Options. The
`CadPluginManager.LoadSecurity` property, which the app sets to its gate, makes it so; the `Plugins` folder beside the app, and
every folder under the program folder, is always trusted:

| SECURELOAD | A plugin outside the trusted folders |
|---|---|
| 0 | loads, and nothing is asked |
| 1 (the app's start value) | asks with the warning **Security - Unsigned Executable File** (Always Load, Load Once, Do Not Load); with nothing to ask, refused |
| 2 | refused, with `...CircleTools.dll is outside the trusted folders, and SECURELOAD 2 loads from them only. Add its folder to TRUSTEDPATHS.` |

A TRUSTEDPATHS entry is read as in AutoLISP: `D:\Dev\Labels\bin` trusts the plugins in that folder only, `D:\Dev\Labels\...`
the folder and every folder below it, with the spaces, `%VARIABLE%` and wildcard rules given there. What is asked
about is the file the load runs: the one `.dll`; for a plugin given as source its `.csproj`, once, with the `.cs` files of its folder and the folders below it, but `bin` and `obj`, standing behind that one question (a file named by an explicit `<Compile Include>` outside that walk is not among them), so an edit to any of them is asked about again, once, after Always Load or Load Once;
and for the folder of a plugin each `.dll` directly in it, one question after another until one is refused. Load Once holds
for the file in this run of the app, so `PLUGINRELOAD` of a build made again asks nothing; Always Load is kept with the
file's bytes, so a build made again is asked about once more. A plugin author puts the build folder in TRUSTEDPATHS
(`C:\Dev\Labels\bin\...`) and builds and reloads with no question. A refusal is a line of `Log`, and a no is asked again at the
next load. Without a gate (`LoadSecurity` null, as a library host leaves it) a file outside `TrustedFolders` is loaded only
when `ConfirmUntrusted` says yes, and never where it is not set; there, a yes to a folder holds for that folder for the life of
the manager. The manager's own folders (`AddTrustedFolder`, `RemoveTrustedFolder`, `IsTrusted`, kept in `plugins.json`) are
trusted in either case. Without a confirmation, `Load` gives `...CircleTools.dll is outside the trusted folders, and loading
it was not confirmed.`; with one, `Loaded Circle tools 1.0.0: NUMCIRCLES.` Every load is a line of `Log`, with the full path
of the file and whether it was trusted. Load/Unload Applications has no page for the trusted folders: Security Options holds them.

**A plugin loaded twice.** `Load` of a plugin already loaded is refused: `The plugin Circle tools is loaded already, from
...; PLUGINRELOAD loads it again.`

**The shadow copy.** The manager copies a plugin's files to a folder of its own, `ShadowFolder` (under the temporary
folder, one for each manager instance keyed by process id, those of processes that have ended deleted at the next start), and loads the copies, so the
.dll its author builds is never locked: build again, and PLUGINRELOAD picks it up.

**What unloading can do** depends on the runtime, and the loader given to the manager is what differs. The window gives
[`CadPluginLoader`](xref:OpenCAD2D.Plugins.CadPluginLoader)s of its own (`CadPluginAssemblyLoader`):

| Runtime | Loading | `PLUGINUNLOAD` |
|---|---|---|
| .NET 8, the standalone app | each plugin into a collectible load context of its own, so two plugins' dependencies do not clash | frees the code; a new build is taken without a restart |
| .NET Framework, hosted in Tekla | every plugin into the one AppDomain | only switches it off: `Switched Circle tools off: its commands are gone, and its code stays loaded until the presenter restarts.` A reload says the build loaded first runs |

The presenter's core assemblies (`GeometryHelper`, `OpenCAD2D.Core` and `OpenCAD2D.Wpf`) are never loaded from a
plugin's folder on either runtime. On .NET 8, any other assembly the default load context holds or can load (such as
`OpenCAD2D.Remote` and `OpenCAD2D.Rendering` beside the app) is also shared from the app; on .NET Framework, other host
assemblies are shared once already loaded into the AppDomain. The manager's files are `plugins.json`, the startup list and the trusted folders; the
app keeps them in a folder of its own, OpenCAD2D in `%AppData%\OpenCAD2D`; the `Plugins` folder is not
there but beside the app, so that every user of an install has the same plugins. A plugin that earlier versions installed
into `%AppData%\OpenCAD2D\Plugins` is not loaded now: move its folder to `Plugins` beside the app.

## The sample plugin

Three sample plugins ship in the `Plugins` folder, each the C# source of a plugin, a folder with a `.csproj` and one `.cs` file
(see [a plugin as C# source](#a-plugin-as-c-source)): `Plugins\HelloWorld`, the smallest plugin there can be;
`Plugins\DrawingInfo`, which reads the drawing; and `Plugins\DrawRandom`, which draws. They are the folders
`examples/HelloWorld`, `examples/DrawingInfo` and `examples/DrawRandom` of the repository, which the build of
`OpenCAD2D.App` copies beside the exe, and each opens in Visual Studio as a project of its own: its `.csproj` asks for the
`OpenCAD2D.Core` package, which builds it there, and the app builds it by itself. Each is one plugin, named after its folder,
with one command, and each can be removed by deleting its folder; to start a plugin of your own, copy one under another
name.

**HelloWorld.** The command `HELLOWORLD` writes one line on the command line and changes nothing:

```
Command: HELLOWORLD
Hello, World!
```

Its `HelloWorldCommands.cs` is a class with one method marked `[CadCommand("HELLOWORLD")]` that calls
`c.Write("Hello, World!")` and returns no prompt.

**DrawingInfo.** The command `CSINFO` reads the drawing and writes what it holds on the command line, and changes nothing.
It is the smallest plugin that does something useful, one class with one command that takes no prompt, in the one file
`DrawingInfoCommands.cs`. The app loads it at every start with no question, and its command is typed at the command line,
as every command is. A drawing of three circles and a line in model space, with one layer and no block, gives

```
Command: CSINFO
Drawing: circles.dxf
Model space: 4 objects
  Circle   3
  Line     1
Layers: 1, blocks: 0
Extents: (-10.00,-40.00) to (110.00,30.00)
```

The folder holds `DrawingInfo.csproj` and `DrawingInfoCommands.cs`: it has no `plugin.json`, so the folder gives the plugin
its name, DrawingInfo, and the `.csproj` its version, 1.0.0. It once shipped as a built .dll,
`OpenCAD2D.Plugins.DrawingInfo.dll`; the command is the same, and a .dll left in the folder is not read once a `.csproj` is
there.

**DrawRandom.** The command `CSRANDOM` fills an area with objects of random kinds, layers and colours. It asks
`Number of objects <50>:` (a whole number from 1 to 10000), then `Specify first corner <view>:` and `Specify opposite corner:`;
Enter at the first corner takes the view shown, or the extents of the drawing where the app has no window (a square of 1000
for a drawing with nothing in it). It makes the layers `RANDOM-1` to `RANDOM-5` where they are missing, each of a random colour
from 1 to 255 (a layer that is there is kept as it is), and draws the objects inside the area: a LINE, a CIRCLE, an ARC, an
LWPOLYLINE of 3 to 6 vertices (closed or open), a TEXT of a short word, or a rectangle, each of 3 to 15 per cent of the shorter
side of the area, on a random one of the five layers, ByLayer half the time and else of a random colour from 1 to 255. The layers
and the objects are one undo step, `CSRANDOM`, and the last line is `Drew 50 objects on 5 layers.` Set the environment variable
`OPENCAD2D_RANDOM_SEED` to a whole number and the same drawing comes every time. It is the plugin to read for a command that
asks several prompts, makes a layer through `CadLayerEditor` and adds objects through `c.Apply`; its Python twin is `PYRANDOM`
([Python commands and tools](python.md#where-tools-load-from)).

**What the first start costs.** The app compiles the three samples at the first start after an install or an upgrade, and
keeps the builds in [the cache](#a-plugin-as-c-source), so later starts compile nothing: the cache key holds the app's version,
which an upgrade changes.

## What the window adds

The window has no ribbon tab of its own for plugins and no button per command: a plugin's commands are typed at the command
line, or started by name. A plugin is loaded from the Applications panel of the Manage tab: Load Plugin runs NETLOAD, the
Open dialog for a `.dll` or a `.csproj`, and Load Manager opens [Load/Unload Applications](lisp.md#appload) (APPLOAD: a table of the
plugins, Python tools and AutoLISP files, with six columns — On, Name, Kind, Commands, File and At start — and Load… (.lsp, .dll), Load folder…, Reload, Unload, Remove and Settings…), with a dialog before a load
outside the trusted folders. The plugin's load
lines go to the command history, and a plugin that fails to load is also told by the red [load-result line](lisp.md#the-load-result-line) of that window.

**Settings.** A plugin's `[CadSetting]` properties, and the `"settings"` of a [Python tool](python.md#pluginjson), are shown by
**Settings…**, the button after Remove in Load/Unload Applications. It is live for one row chosen that is loaded and
declares settings, and greyed for no row, several rows, a row not loaded, an AutoLISP file, and a plugin or tool that declares none;
its tooltip says which (`Layer tools.lsp has no settings`, `Circle marks is not loaded: load it to change its settings`). A small
slider mark after the name of a loaded row says it declares settings. The button opens **Plugin Settings – Circle marks**, a
dialog 540 wide with a line under its title that names what the row is and where (`Python tool · D:\Tools\circle_marks · kept in the
settings file`) and one row for each setting, in the order the plugin declares them: the label, a box by kind (a box for a number
or a whole number, a check box, a text box, a drop-down of the choices) and, in grey under it, the description and the range,
`How high the numbers are written. From 0.1 to 1000.` A value the setting refuses is said in red under its row in the
setting's own words, `The setting Text height lies from 0.1 to 1000.`, the frame of its box turns red, and OK is greyed until every
row is right. **OK** applies every value at once and writes the settings file once (nothing is written where no value differs); a
value that the plugin itself refuses when it is written to its property (a setter that throws) sets none of the others: the
values already given are put back, the dialog stays open, and the row that was refused turns red with the words
`The setting Text height refused its value: ...`;
**Cancel**, the close box and Esc change nothing. A box the user has not touched reads the value again when the tool sets it
meanwhile over its channel. It is not a tab of Options, whose tabs are the app's own, and it is no command: AutoCAD
has no settings of plugins to take a name from.

The values are kept in the settings file by name (`pluginSettings`, see [The manifest](#the-manifest)), so that a plugin not
loaded keeps its values. A C# plugin is given its kept values as it loads (at start, by NETLOAD, by Reload), written to its
properties through `CadPluginSetting.Value`: one never set keeps the defaults of its code, and a value its setting now refuses
is dropped with a line in the log. A Python tool reads its own with `setting("textHeight")` at its next call, in or out of a
run; see [Python commands and tools](python.md#settings).

A command that works long shows it on the status bar's progress meter through `c.Progress`:
`using (var meter = c.Progress.Start("Checking blocks")) { meter.SetLimit(n); ... meter.MeterProgress(); }`, as
[the app](app.md#the-progress-meter) describes.

## What a plugin adds to the window

A plugin may add to the window what AutoCAD's plugins add to theirs: ribbon tabs and panels, rows of PROPERTIES, buttons
and items of the DRAWINGS list, items of the canvas's right-click menu, and object snaps of its own. It describes them
with the types of `OpenCAD2D.Plugins`, none of them WPF's, so the same .dll runs on .NET 8 and .NET Framework;
the window draws them in its own look and takes them away when the plugin is unloaded.

A plugin tab's panels shrink as the window narrows, as the built-in ones do: right-most first, each panel to its standard
items' icons alone (large items keep their text), then each collapsed to one button with its title and the icon of its
first item, whose drop-down runs its buttons and closes after a click unless pinned. A panel may hold
`SlideOutItems` (laid out as its `Items`, opened by its title "Number ▾"), a `DialogLauncher` (the small arrow at the
right of its title; its tooltip is the button's, grey when `CanRun` is false) and macro buttons made with
`CadRibbonButton.FromMacro("Circle R10", @"^C^C_CIRCLE;\10;")`, which run as AutoCAD's CUI macros: `^C` cancels, `;`, a
space, a tab (`\t`) and `^M` are Enter, `^P` is accepted and ignored, `\` waits for the user, `_` and `.` as typed, `(...)` is
AutoLISP; a leading `*` (repeat macro), `$M=` and any other
`^` pair are refused with a line saying so (`*` inside a macro body, such as `^C^C-LAYER;?;*;;`, is accepted). The coordinate rows of a point made with `CadPropertyRow.Point` and a setter
show a pick button on the row being edited: `Pick a point in the drawing:`, a rubber band from the point, the setter
called once with the point picked and the row's Z.

A public class that implements [`ICadPluginApplication`](xref:OpenCAD2D.Plugins.ICadPluginApplication), as
AutoCAD's `IExtensionApplication`, is made once when the plugin is loaded and given a
[`CadPluginHost`](xref:OpenCAD2D.Plugins.CadPluginHost) in `Initialize`; `Terminate` is called when the plugin
is unloaded or reloaded, and when the manager is disposed. What `Initialize` adds is all the plugin adds: an `Add...`
call after it has returned throws. A class that also holds commands uses the same object for both, and a plugin with no
command but such a class is loaded. The sample below, cut short from the test plugin `OpenCAD2D.SampleUiPlugin`,
adds a tab, a group of Properties, a DRAWINGS button and a snap:

```csharp
[assembly: CadPluginApi("1.1")]

public sealed class CircleUi : ICadPluginApplication
{
    public void Initialize(CadPluginHost host)
    {
        var number = new CadRibbonPanel("Number");
        number.Items.Add(new CadRibbonButton("Number circles", "NUMCIRCLES2")
        {
            Size = CadRibbonItemSize.Large,
            Icon = CadPluginIcon.FromPathData("M4 6h16M4 12h16M4 18h10"),
            Description = "Writes a number at the centre of each circle selected.",
        });
        number.Items.Add(new CadRibbonButton("Count", c => c.Write(Count(c.Document) + " circles."))
        {
            CanRun = c => c.Document != null,
        });
        var tab = new CadRibbonTab("Circles", "Circles");
        tab.Panels.Add(number);
        host.AddRibbonTab(tab);

        host.AddProperties(Describe);
        host.AddDrawingsButton(new CadPluginButton(CadPluginIcon.FromPathData("M4 12H20M12 4V20"), "Count the circles", Count));

        var top = new CadCustomSnap("Circle top", "CTOP", r =>
            r.Entity is DxfCircle circle
                ? new[] { new GeoPoint2(circle.Center.X, circle.Center.Y + circle.Radius) }
                : null);
        top.EntityTypes.Add(typeof(DxfCircle));
        host.AddObjectSnap(top);
    }

    public void Terminate() { }
}
```

An `Initialize` that throws leaves the plugin's commands loaded and everything it added out, with a line in
`CadPlugin.Problems` and a Warn in the log.

**Ribbon.** [`CadRibbonTab`](xref:OpenCAD2D.Plugins.CadRibbonTab)s come after the Plugins tab, in the order the
plugins were loaded; `AddRibbonPanel` puts a panel on the Plugins tab instead, which shows only while a plugin has added a
panel and holds nothing but those panels, plugin by plugin. The presenter has no "Command plugins" or "Manage" panel any more,
so `ShowsCommandButtons` changes nothing. A panel's items are buttons and split
buttons. A `Large` item has its icon in a slot of 32 pixels over its text, alone in its column; `Standard` items have a
slot of 16 beside their text, or the icon alone where `ShowText` is false, and stand three to a column, as AutoCAD's row
panels do. An icon is a path on a square of 24 drawn 1.6 wide for large items and 1.8 wide for standard items like the presenter's own (`FromPathData`), or a PNG, BMP,
JPEG, GIF or ICO from bytes, an embedded resource or a file by its full path (`FromImage`, `FromResource`, `FromFile`,
`Path.Combine(host.Folder, "icons", "count.png")`): its bytes are copied when it is made, so no file stays locked. An icon
the window cannot draw shows the plugin icon. A button runs a command, started as the presenter's ribbon buttons start
theirs, or a callback given a [`CadPluginContext`](xref:OpenCAD2D.Plugins.CadPluginContext) (the document, the
handles selected, `Write`, `RunCommand`); `CanRun` greys it, asked as the selection, the drawing and the command change.
A callback that throws writes its message on the command line after the plugin's name. A split button shows and runs the
one used last, as AutoCAD's Circle button does. A tab with `ShowWhen` is contextual: shown in green after the presenter's
contextual tabs while it says true, as "Circle" while only circles are selected, and taken up when it shows.

**Properties.** A [`CadPropertyProvider`](xref:OpenCAD2D.Plugins.CadPropertyProvider) is asked, after the
extensions, with the document, the handles shown and what Properties shows, and returns what it shows, usually the same
groups and one of its own. Its rows are the extension's: a setter returns null where it made the change and the words of
the refusal otherwise. `CadPropertyRow` makes rows of a kind: `Number`, `Length` and `Angle` (written and read in the
drawing's units), `Point` (three rows, "Center X", "Center Y" and "Center Z"), `Color`, `Layer`, `Linetype` and
`Lineweight`, the last four drop-downs of the window's own lists. Text that is not one is refused in the presenter's words
before the setter is called: "Diameter is a number." A setter edits the drawing through `CadDocument.ApplyEdit`, one undo
step a change.

**DRAWINGS and the canvas.** `AddDrawingsButton` puts an icon button first in the header of the list;
`AddDrawingsMenu` adds items after a separator at the end of a file row's right-click menu, given the row's path, its
document where it is open and the rows selected, the row of the menu among them (where it is not, as on a file tab while the list is closed, the row's own path alone); `AddCanvasMenu` adds items to the canvas's menu for the objects
selected, after the extensions' and before the presenter's own. [`CadPluginMenuItem`](xref:OpenCAD2D.Plugins.CadPluginMenuItem)
makes an item, a grey or ticked one, a submenu and a separator.

**Object snaps.** A [`CadCustomSnap`](xref:OpenCAD2D.Plugins.CadCustomSnap), as AutoCAD's
`CustomObjectSnapMode`, has a name, a keyword, the entity types it applies to (all where none is given), a glyph drawn
as a snap marker (a square with a dot where none is given) and a finder that gives its points for an entity under the
aperture. It is listed in the Object Snap tab of Drafting Settings under "Plugin snaps", in the OSNAP menu and in the
Shift+right-click menu, and is on while OSNAP is, as the built-in snaps are; the choice is kept in the settings by its
keyword (`GlobalSettings.PluginSnaps`), and a snap never chosen starts as its `IsOnByDefault`, off unless set. Its keyword
typed at a point prompt, `CTOP` or `_ctop`, takes it for the next point alone: "Specify next point: _ctop of". A keyword is
2 to 16 letters and digits, and one that is or starts with one of AutoCAD's snap keywords (END, MID, CEN and the rest), or
is FROM, FRO, TT, TK, TRACK, TRACKING, M2P or MTP, is refused. A point of a plugin's snap competes with the built-in snaps by distance, the built-in
one taken at a tie: "Circle top" is the circle's 90 degree quadrant, so it shows with Quadrant off, or typed. The snaps of a
[Python tool](python.md#snaps) are listed the same way, under the tool's name, and a keyword a plugin loaded has is left out
of the tool with one line. A finder that
throws switches its snap off with one line, `The snap CTOP of Circle tools failed and is off: ...`, until it is chosen on
again. A snap is asked about model space seen through a viewport of a layout (in model coordinates, layers frozen in the
viewport left out), about the entities inside blocks under the aperture (each as a copy placed where the references draw
it, up to eight levels, `CadSnapRequest.BlockReferences` naming the references outermost first; external references and
arrays are not gone into), and about a point typed after its keyword (the entities within the aperture of the typed
point, the nearest point taken however far; `No Circle top found for specified point.` where there is none).

Two plugins that add a tab of the same id, or snaps of the same keyword, keep the first loaded; the second's is left out
with a line in its `Problems`. After PLUGINUNLOAD the window shows Home where the plugin's tab was shown, and its panels,
rows, buttons, items and snaps are gone; on .NET 8 the plugin's code is freed with them.

## The ribbon of a tool written for AutoCAD

A tool built over OpenCAD2D.Mgd makes its ribbon with the objects it used in AutoCAD, `Autodesk.Windows` renamed to
`OpenCAD2D.UI` and `Autodesk.AutoCAD.Ribbon` to `OpenCAD2D.Ribbon`:

```csharp
public void Initialize()
{
    if (ComponentManager.Ribbon == null)
    {
        ComponentManager.ItemInitialized += OnItemInitialized;   // at the app's start, before the window has its ribbon
    }
    else
    {
        MakeTab();                                               // NETLOAD while the app runs
    }
}

private void MakeTab()
{
    var source = new RibbonPanelSource { Title = "Draw" };
    source.Items.Add(new RibbonButton
    {
        Text = "Holes", ShowText = true, Size = RibbonItemSize.Large, Orientation = Orientation.Vertical,
        CommandHandler = new SendCommand(), CommandParameter = "HOLES ",
    });
    var tab = new RibbonTab { Title = "My tools", Id = "MYTOOLS" };
    tab.Panels.Add(new RibbonPanel { Source = source });
    ComponentManager.Ribbon.Tabs.Add(tab);
}
```

`SendCommand` is the tool's `ICommand`: its `Execute` is given the button, reads `CommandParameter` and calls
`SendStringToExecute`, as in AutoCAD. Start the text with `\x03\x03` to cancel a command that runs first.

- `Ribbon.Tabs` lists the app's own tabs first, as `ID_TabHome`, `ID_TabInsert`, `ID_TabAnnotate`, `ID_TabParametric`,
  `ID_TabView`, `ID_TabManage`, `ID_TabOutput`, `ID_TabExpressTools`, `ID_TabSettings` and `ID_TabLayout`. A tool may add a
  panel to one: `ComponentManager.Ribbon.FindTab("ID_TabHome").Panels.Add(panel)` puts it after View, and in a narrow
  window it gives way before the app's panels do. What the app made is read only, and an attempt to change it throws.
  AutoCAD's Add-ins tab is not there (`FindTab("ID_ADDINSTAB")` is null): make a tab of your own.
- A button shows no words until `ShowText` is true, as in AutoCAD. Items of a panel stand side by side; put them in a
  `RibbonRowPanel` with `RibbonRowBreak`s to stack them, and after a `RibbonPanelBreak` they go into the panel's slide-out.
- In a narrow window the panels shrink from the right: small buttons with a picture lose their words, then a panel becomes
  one button, which shows the picture of its first item that has one, a bitmap or a `DrawingImage`.
- A `RibbonSplitButton`, `RibbonMenuButton`, `RibbonRadioButtonGroup`, `RibbonCombo` or `RibbonGallery` works as in
  AutoCAD. A click on the upper part of a split button runs the current item's `CommandHandler`, or the button's where the
  item has none. A pick in a combo box runs nothing: handle `CurrentChanged`. `Current` takes the first item when the
  window draws the list, and the events start from then. `Clear()` on a drawn list leaves no current item, and filling it
  again picks none. An editable combo box takes the words of what is made current. An item cannot be put into its own
  list, nor into the list of an item under it.
- A tab with `IsContextualTab` is drawn in green after the others, from when it is added until
  `HideContextualTab`; `ShowContextualTab(tab, false, true)` shows it and switches to it. Show it from the drawing's
  `ImpliedSelectionChanged` for a selection.
- `ComponentManager.QuickAccessToolBar.AddStandardItem(button)` puts a button in the title bar, after Redo; give it an
  `Image`. The app's own New, Open, Save, Undo and Redo are not in `Items`.
- Two tools may share a tab by its `Id` (`FindTab`). Unloading a tool takes away what it added and leaves what the other did.
- What is not there, or is otherwise, is in `Differences/UI.md` and `Differences/Ribbon.md` of the library.


## The menus of a CUIX

A tool that ships a partial CUIX needs no change: the user loads it with CUILOAD, or the tool's `.bundle` names it, or the
tool calls `Application.LoadPartialMenu(path)` (and `UnloadPartialMenu`), which keeps it for the next start as CUILOAD does.
See [the menus and ribbon of a tool's CUIX](app.md#the-menus-and-ribbon-of-a-tools-cuix). The classes that build or edit a
CUIX (`Autodesk.AutoCAD.Customization`) are not there.

## What a tool written for AutoCAD draws

`Autodesk.AutoCAD.GraphicsInterface` is `OpenCAD2D.GraphicsInterface`. An overrule draws objects otherwise than they draw
themselves; this one draws a circle of radius 6 at the start of every line, and the line itself by the base:

```csharp
public class Ends : DrawableOverrule
{
    public override bool WorldDraw(Drawable drawable, WorldDraw wd)
    {
        wd.Geometry.Circle(((Line)drawable).StartPoint, 6, Vector3d.ZAxis);
        return base.WorldDraw(drawable, wd);
    }
}

Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), new Ends(), false);
```

- What it draws is looked at, plotted and put in pictures, in model space, layouts and viewports, for objects inside blocks
  and external references too. Picking, snaps and extents stay the object's own.
- It is asked when the object's drawing is made: when the overrule is added or removed, when the object changes, at REGEN.
  It is not asked at a zoom.
- It cannot write to the drawing or regenerate it while it draws (eWasNotifying). Esc stops one that draws without end, and
  one that throws is told once on the command line, the object then drawn as it is.
- `TransientManager.CurrentTransientManager` shows entities and drawables of the tool over the drawing: never saved,
  picked, snapped or plotted. It is shown until `EraseTransient`, the drawing is closed or the tool is unloaded.
- The pixels of an `ImageBGRA32` are read row by row from the bottom one up, as AutoCAD plots them.
- `Editor.DrawVector` and `DrawVectors`, `Entity.Highlight` and `Group.SetHighlight` mark the screen until REDRAW or REGEN.

Where it differs from AutoCAD is listed name by name in `src/OpenCAD2D.Mgd/Differences`.

## Layer filters and clips of a tool written for AutoCAD

`Database.LayerFilters` of OpenCAD2D.Mgd gives the tree of the Layer Properties palette: All, the property and group filters
nested in it, and those AutoCAD makes (All Used Layers, Unreconciled New Layers, Viewport Overrides, and with external
references Xref, All non-Xref Layers and Xref Overrides). As in AutoCAD it is a copy: add a `LayerFilter` with
`FilterExpression` `NAME=="S-*"`, or a `LayerGroup` with `LayerIds`, to `Root.NestedFilters` and set the tree back. The
palette shows it at once (a filter made `Current` is the one it then lists), it is one step U takes back, and AutoCAD 2021
reads the same tree from the DWG or DXF.

A tool clips a block reference as XCLIP does by putting a `SpatialFilter` under `SPATIAL` in a dictionary `ACAD_FILTER` of the
reference's extension dictionary. The points of its `SpatialFilterDefinition` are in the block's coordinates (a point of the
drawing is taken there with `BlockTransform.Inverse()`), two for a rectangle or three and more for a polygon. The screen,
plots, picking and snaps show what the boundary holds at once, and XCLIP sees it. `DeepCloneObjects` gives a copy its
clip, and `Inverted` on an external reference shows all of the drawing referenced that lies outside the boundary. Unlike AutoCAD 2021, which passes over
`Inverted` set on a filter a tool has just added until the drawing is opened again, it takes effect at once here. Where the
two differ besides, the files of `src/OpenCAD2D.Mgd/Differences` say so.

## The other overrules of a tool written for AutoCAD, and what follows the cursor

The commands of the app ask a tool's overrules where AutoCAD 2021's do. This one keeps lines from being erased:

```csharp
public class Keep : ObjectOverrule
{
    public override void Erase(DBObject dbObject, bool erasing)
    {
        if (erasing)
        {
            throw new OpenCAD2D.Runtime.Exception(ErrorStatus.NotApplicable);
        }

        base.Erase(dbObject, erasing);
    }
}

Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), new Keep(), false);
```

| Overrule | Asked by |
|---|---|
| `ObjectOverrule` | opening an object, ERASE and OOPS, COPY, MIRROR and ARRAY (`DeepClone`), WBLOCK |
| `TransformOverrule` | MOVE, COPY, ROTATE, SCALE, MIRROR, ALIGN, ARRAY (`TransformBy`), EXPLODE |
| `GripOverrule` | the grips of a selected object, their drags, STRETCH |
| `OsnapOverrule` | object snaps of an entity under the aperture |
| `PropertiesOverrule` | LIST and DBLIST |
| `GeometryOverrule` | `Entity.GeometricExtents` and `IntersectWith` alone, as in AutoCAD: not ZOOM Extents or TRIM |
| `HighlightOverrule`, `VisibilityOverrule` | `Entity.Highlight`; `Entity.Visible` and the drawing of the screen and plots |

- A throw refuses: the command leaves that object as it is and goes on. A `Runtime.Exception` is silent, as in AutoCAD;
  anything else is told once on the command line.
- A `TransformOverrule` whose `TransformBy` does not call the base leaves the object where it was. ERASE erases though
  `Erase` does not call the base.
- What a tool writes beside, in an overrule, is part of the command's one undo step.
- A grip is given by `GetGripPoints` with points and indices, or with `GripData`, which can draw itself, have a tooltip,
  answer a click and have a menu; `MultiModesGripPE`, given a class by `AddX`, adds modes to that menu. What
  `OnRightClick` gives stands in the right-click menu while the grip is hot, as in AutoCAD.
- An object snap asks the overrule of the object under the aperture. An entity inside a block is not asked of its own.
- `Editor.PointMonitor` is raised as the cursor moves and as a point is taken: append words to show beside the cursor,
  draw with `Context.DrawContext` what stands until the next move, or ask `GetPickedEntities`. `PointFilter` may put
  another point in place of the one picked or typed (`Result.NewPoint`), or have it asked again (`Result.Retry`).

## Plot styles, preview pictures and shade plots of a tool written for AutoCAD

In a drawing of named plot styles a tool names a plot style by its object (`PlotStyleDescriptor`), as in AutoCAD 2021:
`entity.PlotStyleNameId = new PlotStyleDescriptor(normal, PlotStyleNameType.PlotStyleNameById)`, where `normal` is
`Normal` of the dictionary `db.PlotStyleNameDictionaryId`; the drawing's current one is `db.PlotStyleNameId` and a
layer's `LayerTableRecord.PlotStyleNameId`. A drawing whose plot styles go by colour takes none on an entity
(`ePlotStyleInColorDependentMode`). `db.ThumbnailBitmap = picture` gives the drawing its preview picture, kept with
8 bits a pixel, and `SetShadePlot` of a layout or a viewport takes a visual style or a render preset of the drawing.

## Dialogs, menus and the status bar of a tool written for AutoCAD

A tool of OpenCAD2D.Mgd shows the app's own windows by AutoCAD's names: `ColorDialog`, `LinetypeDialog`, `LineWeightDialog`,
`OpenFileDialog` and `SaveFileDialog`; `TaskDialog` is Windows' own. `ContextMenuExtension` adds items above Options in the right-click
menu, for nothing selected or for a class of object, and `StatusBar.Panes` and `TrayItems` put panes and icons on the status bar. All
of it goes when the tool is unloaded. With no window, or while a program drives the app, a dialog is refused in words. A pane with no
greatest width stops at 300 pixels, and a text too long for its pane ends in dots.
## The editor: the view, selection and variables

A command, a ribbon callback and a plugin test reach the drawing's [`CadEditor`](xref:OpenCAD2D.CadEditor) the way an AutoCAD
plugin reaches `Editor`: `c.Editor` in a command (`CadCommandContext.Editor`), `context.Editor` in a callback
(`CadPluginContext.Editor`, null where no drawing is open) and `session.Editor` for a `CadCommandSession` of your own. A
plugin that uses it states `[assembly: CadPluginApi("1.3")]`. Each call does what the command of its name does, through the
code the command runs, so what it shows is what the typed command shows and U takes it back the same way.

| AutoCAD | `CadEditor` | The command it is |
|---|---|---|
| COM `ZoomExtents()`, `ZoomAll()` | `ZoomExtents()` | ZOOM Extents (ZOOM All is the same here) |
| COM `ZoomWindow(ll, ur)` | `ZoomWindow(GeoPoint2, GeoPoint2)` | ZOOM Window |
| `ZoomObjects(handles)` (no AutoCAD call) | `ZoomObjects(IEnumerable<string>)` | ZOOM Object |
| COM `ZoomCenter(center, magnify)` | `ZoomCenter(GeoPoint2, double height)` | ZOOM Center |
| COM `ZoomScaled(scale, relative)` | `ZoomScaled(double)` | ZOOM nX |
| COM `ZoomPrevious()` | `bool ZoomPrevious()` | ZOOM Previous |
| -PAN | `Pan(GeoVector2)` | -PAN, the drawing moves by the displacement |
| `Editor.Regen()` | `Regen()` | REGEN without its line |
| `Editor.GetCurrentView()`, `SetCurrentView` | `DisplayBox GetCurrentView()`, `SetCurrentView(DisplayBox)` | the box the canvas shows; ZOOM Window with no margin |
| `ViewTable`, -VIEW | `NamedViews`, `SaveView`, `RestoreView`, `DeleteView` | -VIEW ?, Save, Restore, Delete |
| `Editor.SelectAll` | `SelectAll(Func<DxfEntity, bool> filter = null)` | every object of the working space, frozen layers included (unlike "Select objects:" All) |
| `Editor.SelectWindow`, `SelectCrossingWindow` | `SelectWindow(p1, p2)`, `SelectCrossingWindow(p1, p2)` | "Select objects:" Window, Crossing |
| `GetSystemVariable`, `SetSystemVariable` | `GetVariable(name)`, `SetVariable(name, value)` | getvar, setvar |

Points are of the world (WCS), not of the UCS, as AutoCAD's .NET API takes them, and in the units of the drawing. A drawing
shown in the window is zoomed on the canvas; a session with no window (a test of your plugin) has a view of its own, 942
by 534 pixels starting from the drawing's saved `*Active` VPORT centre and height (falling back to 10 units of height about
the origin when the drawing has none), which the view calls work on, and `HasWindow` says false. On a
drawing with a line from (0, 0) to (100, 0) and a circle about (50, 50) of radius 25, that view after `ZoomExtents()` shows
(-23.502, -4.167) to (123.502, 79.167); after `ZoomWindow(new GeoPoint2(0, 0), new GeoPoint2(10, 10))`, (-3.820, 0) to
(13.820, 10); then `Pan(new GeoVector2(10, 0))` shows (-13.820, 0) to (3.820, 10); `ZoomCenter(new GeoPoint2(50, 50), 20)`
shows (32.360, 40) to (67.640, 60).

```csharp
[CadCommand("ZOOMTOPLAN", Description = "Zoom to the plan and save the view")]
public IEnumerable<CadPrompt> ZoomToPlan(CadCommandContext c)
{
    c.Editor.ZoomWindow(new GeoPoint2(0, 0), new GeoPoint2(4000, 3000));
    c.Editor.SaveView("Plan");
    c.Editor.SetVariable("LTSCALE", 20.0);
    yield break;
}
```

- **Undo.** Inside a running command the call joins the command's undo step (the command above is one step, `ZOOMTOPLAN`);
  at rest each call is a step of its own named as the command is: `ZOOM`, `PAN`, `VIEW` (`SaveView`, `RestoreView`,
  `DeleteView`) or `SETVAR` (every undoable variable — drawing, session or app — except the five non-undoable variables `CONSTRAINTSOLVEMODE`, `ERRNO`, `ANNOAUTOSCALE`, `POLARADDANG` and `SMALLTEXTBARS`). `ZoomPrevious()` goes back through the same list ZOOM Previous
  does, 20 deep, and says false, writing nothing, where there is none.
- **Through a viewport** (MSPACE on a layout) `ZoomExtents`, `ZoomWindow`, `ZoomScaled`, `ZoomPrevious` and `Pan` change the
  viewport's view, as ZOOM and -PAN do there; `ZoomCenter` and `ZoomObjects` throw `InvalidOperationException`, as ZOOM does
  not offer them there. `ZoomObjects` is ZOOM Object (a margin of 1/180 on each side, the space shown only), not the Find dialog's zoom.
- **Selection** gives handles in the order the space lists its objects and leaves the pickfirst selection as it was:
  `c.Document.Selection.Set(handles)` makes the result the selection. `SelectAll` takes every object of the working space
  (frozen and locked layers included, unlike `ALL` at `Select objects:` which leaves frozen layers out), the first viewport
  of a layout left out; `SelectWindow` the objects wholly inside and `SelectCrossingWindow` those it crosses, held to the
  view where the session has a window, as the same options are. Objects on locked layers are included. Five lines
  at y 0, 10, 20, 30 and 40 give 10, 20 and 30 for the window (-1, 5) to (101, 35), and 20 for the crossing (50, 15) to (60, 25).
- **Variables** are `getvar` and `setvar`: an `int`, a `double` (an angle in radians), a `string` or a `double[]` of two or
  three coordinates. An unknown name, a read only variable or a value the variable refuses throws `ArgumentException`:
  `The system variable NOSUCH is not known.`, `The system variable EXTMIN is read only.`, `The value 7 is refused for LUNITS.`
- **Named views** are the views of the drawing as -VIEW ? lists them; `SaveView` saves the view on screen with no layer
  snapshot, a name that is a view's already redefines it, and `RestoreView` and `DeleteView` of a name the drawing has not
  throw `ArgumentException`.
- **The window** shows a view the editor moved at once, and a new canvas size no longer refits it, as it does not one moved by
  a typed ZOOM.

## The editor: edits

`CadEditor` also moves, copies, turns, scales, mirrors, offsets and erases objects, each as the command of its name does it
to the same objects, through the code the command runs: the drawing a call makes is the drawing the typed command makes,
which the tests compare group by group in the ENTITIES section.

| AutoCAD | `CadEditor` | The command it is |
|---|---|---|
| `Entity.TransformBy(Matrix3d.Displacement)` | `Move<T>(IEnumerable<T>, GeoVector2)` | MOVE, a displacement |
| `Entity.GetTransformedCopy` | `Copy<T>(IEnumerable<T>, GeoVector2)` | COPY, a displacement typed |
| `Entity.TransformBy(Matrix3d.Rotation)` | `Rotate<T>(IEnumerable<T>, GeoPoint2 basePoint, double angle)` | ROTATE |
| `Entity.TransformBy(Matrix3d.Scaling)` | `Scale<T>(IEnumerable<T>, GeoPoint2 basePoint, double factor)` | SCALE |
| `Entity.TransformBy(Matrix3d.Mirroring)` | `Mirror<T>(IEnumerable<T>, GeoPoint2, GeoPoint2, bool eraseSource = false)` | MIRROR |
| `Curve.GetOffsetCurves(distance)` | `Offset(DxfCurve, double distance, GeoPoint2 side)` | OFFSET, one pick |
| `Entity.Erase()` | `Erase(IEnumerable<DxfEntity>)` | ERASE |

The objects are the drawing's own (`c.Document.FindEntity(handle)`; from handles, `c.Selected.Select(c.Document.FindEntity)`),
and a call gives back what the type of its argument says: `Copy(lines, ...)` of an `IEnumerable<DxfLine>` is an
`IReadOnlyList<DxfLine>` of the copies, in the order given, and `Move`, `Rotate`, `Scale` and `Mirror(..., eraseSource: true)`
give the same objects, changed where they stand. A mirror keeps its sources (`eraseSource` false) as MIRROR's "Erase source
objects? <No>" does.

```csharp
[CadCommand("STACK", Description = "Copy the selection up 50 and turn the copies a quarter")]
public IEnumerable<CadPrompt> Stack(CadCommandContext c)
{
    foreach (CadPrompt prompt in c.SelectObjects())
    {
        yield return prompt;
    }

    IReadOnlyList<DxfEntity> picked = c.Selected.Select(c.Document.FindEntity).ToList();
    IReadOnlyList<DxfEntity> copies = c.Editor.Copy(picked, new GeoVector2(0, 50));
    c.Editor.Rotate(copies, new GeoPoint2(0, 0), Math.PI / 2.0);
}
```

On a line from (0, 0) to (100, 0), `Move` by (10, 5) leaves it from (10, 5) to (110, 5); `Rotate` about (0, 0) by pi / 2 ends it at
(0, 100); `Offset(line, 5, new GeoPoint2(50, 10))` adds a line from (0, 5) to (100, 5) on the line's layer; and a circle of radius 10
about (200, 0) is one of radius 20 about (400, 0) after `Scale` about (0, 0) by 2.

- **Refused whole.** An edit changes nothing and throws `InvalidOperationException` with the first object it will not take:
  one of another drawing, or one that an undo or a redo read back since you held it (`The object A1 is not in the drawing
  Plan.dxf.`: look it up again by its handle), an erased one, one inside a block, one on a locked layer (`The object A8 is on
  the locked layer Locked.`), or one whose owner does not allow the change (`This line belongs to the model and can only be
  moved.`; an owner that allows only moving still lets the object be copied and mirrored without erasing it, as the commands
  do). An empty list is allowed: it gives an empty list and records nothing; an object given twice is taken once.
- **Numbers.** A factor that is not above nought or not finite, a distance that is not above the session's `EqualPoint`, an
  angle or a displacement that is not finite throw `ArgumentOutOfRangeException` or `ArgumentException`; a mirror line whose two
  points are not more than `EqualPoint` apart, or so near that the library cannot give the line a direction (about 2E-5 mm),
  throws `ArgumentException`. The typed MIRROR says the same of a second point near the first (`Invalid point: the
  mirror line is too short.`); with the two points one it copies the objects in place, as AutoCAD does.
  `EqualPoint` is read from the session at the call, never from `Tolerance.Global`.
- **Angles and points.** Radians, counter-clockwise about the world Z, whatever ANGDIR and ANGBASE say; the angle is taken from
  nought up to a whole turn as ROTATE takes it (-30 degrees is 330, 2 pi is none), which a hatch's pattern lines show.
  Points and displacements are of the world, not of the UCS.
- **Offset** takes one curve (a line, arc, circle, ellipse, polyline, spline, xline or ray: `ArgumentException`, `Cannot offset
  that object.` for any other), a distance and the point that names the side, as one pick of OFFSET with a typed distance: the
  copies go on the curve's layer and the curve is kept (its Erase, Layer and Through options are not taken). A point on the
  curve names no side and throws `ArgumentException`; an offset that makes no curve (a circle of radius 10 offset inward by 15)
  throws `InvalidOperationException`, `Cannot offset that object.`
- **Check before you make.** `Check` runs the edits a delegate calls with every check they make, those of the numbers, of the
  objects, of the plan and of the owner's gate, and writes nothing: no step, no group, no object, nothing on the command line.
  It gives null where the edit would be made, else the words the call would throw. A plugin that has other changes to make
  first asks it before it makes them (a plugin that states `[assembly: CadPluginApi("1.5")]`):

  ```csharp
  string refused = c.Editor.Check(e => e.Offset(circle, 15.0, new GeoPoint2(5, 0)));   // "Cannot offset that object."
  if (refused == null)
  {
      c.Editor.Copy(lines, new GeoVector2(0, 50));
      c.Editor.Offset(circle, 15.0, new GeoPoint2(30, 0));
  }
  ```

  A circle of radius 10 offset inward by 15 checks to `Cannot offset that object.`, which only the plan of the offset knows; a
  side point on the curve, a distance under `EqualPoint` and an owner that allows only moving (`Rotate`) are found the same way.
  The check looks at the drawing as it stands, so an edit that depends on the changes you make first is checked before them. An
  owner that takes an edit itself can still refuse it in the writing (`The model owner did not take this edit.`); nothing is
  changed then either. Only the edits are held back inside the delegate: a zoom or a variable set there is made.
- **Undo.** Inside a running command the edit joins the command's step; at rest each call is a step of its own named `MOVE`,
  `COPY`, `ROTATE`, `SCALE`, `MIRROR`, `OFFSET` or `ERASE`. The call writes nothing on the command line and leaves the
  pickfirst selection as it was.
- **Mirror and text.** A text, an attribute and an INSERT's attributes stay readable under MIRRTEXT 0 (the drawing's variable),
  a dimension and a multileader keep their plane, and a hatch keeps its pattern under MIRRHATCH 0 (the session's), as MIRROR
  does them.

## The open drawings: open, add, show and close

A plugin reaches the drawings open in the app the way an AutoCAD plugin reaches `Application.DocumentManager`:
`context.Documents` in a callback (`CadPluginContext.Documents`), `c.Documents` in a command (`CadCommandContext.Documents`)
and `session.Documents` for a `CadCommandSession` of your own. It is a [`CadDocuments`](xref:OpenCAD2D.CadDocuments), one
object for the whole window. It is the drawings of the window and not of one drawing, so it is on the context and not on the
[editor](#the-editor-the-view-selection-and-variables), which is the one drawing's, as AutoCAD's `Editor` is. A plugin that
uses it states `[assembly: CadPluginApi("1.4")]`. Each call does what the user's action does, through the window's own code,
and what a Remote call does:

| AutoCAD | `CadDocuments` | What it does |
|---|---|---|
| `DocumentCollection.Count`, the indexer, `foreach` | `Count`, `this[int]`, `foreach` | the drawings open, ordered by file name (a drawing with no file by its name), as Remote lists them |
| `MdiActiveDocument` | `Active` (get, set) | the drawing shown, null with none; set, the drawing is shown as a click on its row of the DRAWINGS list shows it |
| `Open(path, false)` | `Open(string path)` | File > Open; a file open already is shown, not read twice; a file that cannot be read throws with what the command line said |
| `Add(template)` | `Add(string template = null)` | QNEW: Drawing1.dwg and then on, from the template given, or the app's own (the one Options names for QNEW, else the metric template) |
| `Document.CloseAndDiscard()` | `CloseAndDiscard(CadDocument)` | closes without saving and without asking, as the x of a row does once the question is answered Don't save |
| `Document.CloseAndSave(path)` | `CloseAndSave(CadDocument)` | saves to the drawing's file as Ctrl+S does, then closes; a drawing with no file yet is refused |
| (none: AutoCAD asks) | `Close(CadDocument)` | closes a drawing that has no changes unsaved; one that has is refused |

```csharp
// in a plugin that states [assembly: CadPluginApi("1.4")], a ribbon button's callback: show the drawing named plan.dxf, opened where it is not open yet
void ShowPlan(CadPluginContext context)
{
    CadDocument plan = context.Documents.FirstOrDefault(d => d.Title == "plan.dxf")
        ?? context.Documents.Open(@"C:\Projects\plan.dxf");
    context.Documents.Active = plan;
}
```

- **Refusals.** A call that is refused throws `InvalidOperationException` and changes nothing. A drawing with changes not
  saved is refused by `Close` with the words Remote's close uses, `A-101.dxf has changes not saved: save it, or close it
  with discard.`; a drawing a command runs in (or a routine waits for the user in) is refused by every close, `The drawing
  A-101.dxf is busy with the command LINE: end it, then close the drawing again.`, and `CloseAndSave` saves nothing then.
  A drawing that is not open, or null, throws `ArgumentException` or `ArgumentNullException`.
- **A command running.** Showing another drawing leaves the command running in the one shown where it is, as when the user
  clicks another row: it, and an AutoLISP routine waiting in the drawing, go on when the drawing is shown again
  ([commands and drawings](app.md#a-command-and-the-other-drawings)). Ctrl+S and a switch to another layout tab still end them.
  `Open`, `Add` and setting `Active` to another drawing are refused while a command runs there, so that the drawing shown is
  not changed under a command's own body: `Cannot open a drawing. The drawing A-101.dxf is busy with the command
  NUMCIRCLES: end it, then open the drawing again.` They belong to a button's, a menu item's or a DRAWINGS row's callback,
  where no command runs. A command may read the list and close another drawing, and cannot close its own.
- **After a call** that shows another drawing or closes the one shown, `context.Document` is still the drawing it was made
  for: read `context.Documents.Active`, or ask for a new context in the next callback.
- **No window.** In a session with no window (a test of your plugin) `HasWindow` is false: the list is the session's own
  drawing and it is the active one, and `Open`, `Add`, `Active =` and the closes throw `InvalidOperationException`:
  `Cannot open a drawing: this session has no OpenCAD2D window, which holds the open drawings.`
- **Thread.** Call it on the window's thread, as every callback of a plugin is run.

## Events

A plugin, a Python script or a program using the library hears what the user and the routines of AutoLISP do the way an
AutoCAD plugin does, through events. A [`CadCommandSession`](xref:OpenCAD2D.CadCommandSession) stands for AutoCAD's `Document`
(the command line of one drawing, where its commands and its AutoLISP run) and a [`CadDocument`](xref:OpenCAD2D.CadDocument) for its
`Database`; a command reaches its session as `c.Session`.

| AutoCAD 2021 | OpenCAD2D | Argument |
|---|---|---|
| `Document.CommandWillStart` | `CadCommandSession.CommandWillStart` | `CadCommandEventArgs.GlobalCommandName` |
| `Document.CommandEnded` | `CadCommandSession.CommandEnded` | the same |
| `Document.CommandCancelled` | `CadCommandSession.CommandCancelled` | the same |
| `Document.CommandFailed` | `CadCommandSession.CommandFailed` | the same |
| `Document.UnknownCommand` | `CadCommandSession.UnknownCommand` | the same |
| `Document.LispWillStart` | `CadCommandSession.LispWillStart` | `CadLispWillStartEventArgs.FirstLine` |
| `Document.LispEnded`, `LispCancelled` | `CadCommandSession.LispEnded`, `LispCancelled` | `EventArgs` |
| `Application.SystemVariableChanging` | `CadCommandSession.SystemVariableChanging` | `CadSystemVariableEventArgs.Name` |
| `Application.SystemVariableChanged` | `CadCommandSession.SystemVariableChanged` | `string`, the name |
| `Database.BeginSave`, `SaveComplete` | `CadDocument.BeginSave`, `SaveComplete` | `CadSaveEventArgs.FileName` |
| `Database.AbortSave` | `CadDocument.AbortSave` | `EventArgs` |
| `Database.ObjectAppended` | `CadDocument.ObjectAppended` | `CadObjectEventArgs`: `Handle`, `Entity`, `Cause`, and for a table record or an entity of a block definition `Table`, `Name`, `Block` |
| `Database.ObjectModified` | `CadDocument.ObjectModified` | the same |
| `Database.ObjectErased` | `CadDocument.ObjectErased` | `CadObjectErasedEventArgs`: the same and `Erased` |
| `Database.BeginDeepClone`, `BeginDeepCloneTranslation`, `DeepCloneEnded`, `DeepCloneAborted` | `CadDocument.BeginDeepClone`, `BeginDeepCloneTranslation`, `DeepCloneEnded`, `DeepCloneAborted` | `CadIdMappingEventArgs`: `SourceHandles`, `CloneHandles` |
| `Database.BeginInsert`, `InsertEnded`, `InsertAborted` | `CadDocument.BeginInsert`, `InsertEnded`, `InsertAborted` | `CadInsertEventArgs`: `BlockName`, `FileName` |
| `Database.BeginWblockBlock`, `BeginWblockSelectedObjects`, `BeginWblockEntireDatabase`, `WblockEnded`, `WblockAborted` | `CadDocument.BeginWblockBlock` and the others | `CadWblockEventArgs`: `FileName`, `BlockName`, `Handles`, `BasePoint` |
| `Database.XrefBeginAttached`, `XrefAttachEnded`, `XrefAttachAborted`, `XrefBeginRestore`, `XrefRestoreEnded`, `XrefRestoreAborted` | `CadDocument.XrefBeginAttached` and the others | `CadXrefEventArgs`: `Name`, `FileName` |
| `Database.XrefSubCommandStart`, `XrefSubCommandEnd`, `XrefSubCommandAborted` | `CadDocument.XrefSubCommandStart`, `XrefSubCommandEnd`, `XrefSubCommandAborted` | `CadXrefSubCommandEventArgs`: `Operation`, `Names`, `Paths` |
| `Editor.PromptingForPoint`, `Distance`, `Angle`, `Selection`, `Entity`, `Keyword`, `String`, `Integer`, `Double` | `CadCommandSession.PromptingForPoint` and the eight others | `CadPromptingEventArgs.Prompt` |
| `Editor.PromptedForPoint`, `Distance`, `Angle`, `Selection`, `Entity`, `Keyword`, `String`, `Integer`, `Double` | `CadCommandSession.PromptedForPoint` and the eight others | `CadPromptedEventArgs`: `Prompt`, `Input` |
| `Editor.EnteringQuiescentState`, `LeavingQuiescentState` | `CadCommandSession.EnteringQuiescentState`, `LeavingQuiescentState` | `EventArgs` |
| `DocumentCollection.DocumentCreated` | `CadDocuments.DocumentCreated` | `CadDocumentEventArgs.Document` |
| `DocumentCollection.DocumentToBeActivated`, `DocumentActivated` | `CadDocuments.DocumentToBeActivated`, `DocumentActivated` | the same |
| `DocumentCollection.DocumentToBeDeactivated` | `CadDocuments.DocumentToBeDeactivated` | the same |
| `DocumentCollection.DocumentToBeDestroyed` | `CadDocuments.DocumentToBeDestroyed` | the same |
| `DocumentCollection.DocumentDestroyed` | `CadDocuments.DocumentDestroyed` | `CadDocumentDestroyedEventArgs.FileName` |
| `Application.BeginQuit` | `CadDocuments.BeginQuit` | `CadQuitEventArgs`: `IsVetoed`, `Veto()` |
| `Application.Idle` | `CadDocuments.Idle` | `EventArgs` |

`GlobalCommandName` is in capitals without the `_` and `.` typed in front of it: `LINE` for `_.line`, `-LAYOUT`, `U`; an alias
gives the command's own name (`L` gives `LINE`). `FirstLine` is the first line of each top-level form as typed: `(+ 1 2)`, or
`(C:ZZ)` for `ZZ` typed where a routine `c:ZZ` is defined; a line with two forms raises the event once for each. A name is
`UnknownCommand("FOOBAR")` in capitals. `SystemVariableChanged` keeps its type, `EventHandler<string>`. The events are
raised at the points where the reactors of Visual LISP are called (`vlr-commandWillStart` and the others), with the same
exceptions for the command events: none for the question a routine asks with `getpoint`, for the implied window, for a grip
edit or for the value the System Variables box sets. They are raised whether or not a reactor exists, and for one event the handlers of
C# run first and then the callbacks of the reactors.

The order is that of AutoCAD 2021's accoreconsole (`CommandWillStart` is "before the first prompt", so a handler of it sees the
command not started yet):

| What happens | The events, in order |
|---|---|
| `LINE` typed and ended | `CommandWillStart("LINE")`, `CommandEnded("LINE")` |
| `CIRCLE` and Esc | `CommandWillStart("CIRCLE")`, `CommandCancelled("CIRCLE")`; no `CommandEnded` |
| `FOOBAR` typed | `UnknownCommand("FOOBAR")` only |
| `(command "_.LINE" "0,0" "10,0" "")` typed | `LispWillStart`, `CommandWillStart("LINE")`, `CommandEnded("LINE")`, `LispEnded` |
| `(command "_.CIRCLE" "0,0" "zz")` | `LispWillStart`, `CommandWillStart("CIRCLE")`, `LispEnded`; then, when the circle is ended by Esc, `CommandCancelled("CIRCLE")` |
| `(exit)` or `(/ 1 0)` | `LispWillStart`, `LispEnded` |
| `ZZ` typed, a routine `c:ZZ` | `LispWillStart("(C:ZZ)")`, `LispEnded`; no command event |
| Esc at `(getstring "Name: ")` | `LispWillStart`, `LispCancelled`, `LispEnded` |
| `QSAVE` of a drawing with a file | `CommandWillStart("QSAVE")`, `BeginSave`, `SaveComplete`, `CommandEnded("QSAVE")` |
| `LINE` with two segments drawn, then Enter | `CommandWillStart("LINE")`, `ObjectAppended` for each segment, `CommandEnded("LINE")` |

`CommandFailed` is raised in place of `CommandEnded` where an error ended the command, as `vlr-commandFailed` is. A handler of
`CommandWillStart` or `CommandEnded` is told of the command, not given it: **do not start or feed a command from a handler**, as
AutoCAD allows none from a command event, and keep the work for after the event (a flag the next callback reads). The calls
that start or feed one (`Start`, `StartTool`, `Feed`, `FeedSelection`, `Enter`, `Escape`, `StartGripEdit`, `StartGripAction`,
`CycleGripOption`, `StartPointModifier`, `StartWindow`, `EndWindow`, `FeedRecentInput`, `LoadLisp`) and the calls that evaluate AutoLISP
on the session's interpreter (`session.Lisp.Run`, `RunCommand`, `Load`, so that `(command ...)` cannot start a command from a handler either)
throw `InvalidOperationException` from a handler (`Start cannot be called from an event handler: keep the work for after the
event.`), which is then written as any error of a handler is. The guard stays on for as long as the handler runs: a handler that
shows a modal dialog keeps it on while the dialog is open, and a Remote or MCP call fed to the drawing while that dialog's message
loop runs is refused with the same words. A handler of a save event may not save the drawing again either: `Save`, `SaveAs` and
`SaveAsTemplate` throw `InvalidOperationException` from it (`SaveAs cannot be called from a save event handler: use SaveCopy to write a
copy.`), and so do the calls above while it runs; `SaveCopy` is allowed, and is how a handler of `SaveComplete` makes a backup.

**System variables.** Where AutoLISP's `setvar` or `CadEditor.SetVariable` sets one, and the variable's own setter checks the
value first (a whole number, a real, an angle, a switch, a point, which is nearly all of them), `SystemVariableChanging` is
raised before the value is written, so that `GetVariable` in the handler gives the old value (`1.0` where LTSCALE goes from 1.0
to 3.0) and `SystemVariableChanged` the new one; a `setvar` of the same value raises both, as AutoCAD does, and a value the
variable refuses (`(setvar "LTSCALE" "abc")`, `PICKBOX -5`, a read only or unknown name) raises neither, and no reactor of
Visual LISP. A variable that is a text, or an optional text or point whose own take checks and writes the value in one step
(`CLAYER`, `DIMBLK`, `SNAPUNIT`) raises `SystemVariableChanging` after it is written, so a handler of it reads the new value
too. Where the SETVAR command asks the value, the variable's name is typed alone, or the command named after the variable is run
(`LTSCALE`, `PDMODE`), both events are raised once the value is written, for the value the variable has already too
(`SETVAR LTSCALE 1` where LTSCALE is 1), as AutoCAD 2021; Enter at the prompt raises neither. A handler of
`SystemVariableChanging` then reads the new value. A change the drawing refuses after `SystemVariableChanging` was raised (a group of
edits taken back, so that the value is not written) raises no `SystemVariableChanged`. Variables a command changes by itself raise both events too, as AutoCAD 2021 does: `-LAYER Make` or `Set` tells `CLAYER`, `-COLOR`
`CECOLOR`, `-LINETYPE Set` `CELTYPE`, `-STYLE` `TEXTSTYLE`, `FILLET` Radius `FILLETRAD`, `CHAMFER` Distance `CHAMFERA` and `CHAMFERB`, `PLINE`
Width `PLINEWID`, `MLINE` `CMLJUST` and `CMLSCALE`, `UCS` `UCSNAME`, `-DIMSTYLE` `DIMSTYLE`, and `-LAYOUT Set` from the model to a layout (or back)
`TILEMODE`, `-UNITS` `LUNITS`, `LUPREC`, `AUNITS`, `AUPREC`, `ANGBASE` and `ANGDIR`; the hatch and text settings (`HPNAME`, `TEXTSIZE`, `TEXTJUSTIFY`) the same way (the angles, `ANGBASE` and `HPANG`, are compared by the number they hold, so `-UNITS` to radians tells neither unless its value changed; AutoCAD tells `ANGBASE` at every `-UNITS`, changed or not). They come between `CommandWillStart` and
`CommandEnded`, in the order of the variables' names. While a handler or a reactor of Visual LISP hears variables, the session reads a list
of them around each step of a command and tells those whose value is not what it was; both events come once the step has written the
value, so a handler of `SystemVariableChanging` reads the new value, as it does for SETVAR. A variable a command only reads, or that AutoCAD
does not tell (`LASTPOINT`, `OFFSETDIST`, `AREA`), is not in the list; a command that sets a variable to the value it has raises nothing (AutoCAD
raises both), and one that changes a variable and puts it back is not told (AutoCAD tells `QTEXTMODE`, which its commands write in
passing). `CLAYOUT` is no variable of OpenCAD2D, so a layout switched is told by `TILEMODE` where the model is left or reached, and by nothing
between two layouts. Nobody listening, nothing is read.

What a dialog changes is told the same way, once for each variable, when OK or Apply writes it: Options, Drafting Settings,
Drawing Units, Point Style, the Dimension Style Manager and its dialogs, the layer palette, the text, multileader, table and
multiline style dialogs, the Linetype Manager, Lineweight Settings, the text height box, the annotation switches of the
status bar, and a row of Properties with nothing selected. Point Style with a new shape and size tells `PDMODE` and
`PDSIZE`; Cancel tells nothing.

**A handler that throws.** The exception is caught where the event is raised, written to the command line as
`; error in event handler: the message` and the log, and the next handler is called; the command or form goes on. The handlers of
`SystemVariableChanged` used to pass an exception to the caller of `setvar` or `SetVariable`: they no longer do. Handlers run
on the drawing's thread, at the point of the event: a callback of AutoLISP is queued while a form runs, a handler of C#
never is. A handler that sets a variable its own event is raised for is called again, up to 100 deep (less on a thread with little stack, such as the window's: the handlers' own frames
count), where one line, `; error: event cascade stopped`, ends it. A handler may take itself or another out of an event while it runs: the list is copied
for the event.
`CadDocument.Changed` is raised the same way: each handler in turn, one that throws is written to the command line and the log and the next
is called, so the edit, an `Undo` or the roll-back of a command that failed is never left half done by a plugin's fault (a handler that threw
used to reach the window, and the command it was told of was taken back). The same holds for the handler of `CadRemoteToolRun.Ended`. Only handlers from outside the app are isolated: the app's own subscriptions (its engine, window and MCP server assemblies) are called as before, and an out of memory is never caught. The isolation applies to every plugin whatever its assembly is called: a plugin named `OpenCAD2D.Stairs` is isolated too.

**Saving.** `BeginSave` is raised before the file is written and `SaveComplete` after it is written, just before
`CadDocument.Changed` tells of the save, with the full path of the file (`FileName` of the document is that file already). A
save that fails raises `AbortSave` and the exception still reaches the caller: the failures after `BeginSave` count, the file
that cannot be written, a field that cannot be updated. A save of a drawing that is refused (a group of edits is open, a dry run)
raises none. `Save`, `SaveAs`, `SaveAsTemplate`, `QSAVE`, `SAVE`, `SAVEAS`, and the saves of Remote and MCP raise them; `SaveCopy`
(`DXFOUT`, a copy saved over Remote), `-WBLOCK` and the copy autosave writes do not, being no save of this drawing. A handler of
a save event that throws is written to the log, and the save goes on. In the window, a drawing that has a file is saved by the
`QSAVE` that runs, in AutoCAD's order; the Save As of a drawing with no file yet is written by the window once the Save Drawing
As dialog is answered: after `SAVEAS` has ended (`CommandWillStart("SAVEAS")`, `CommandEnded("SAVEAS")`, `BeginSave`,
`SaveComplete`), and after Esc has ended `QSAVE` (`CommandCancelled("QSAVE")`, `BeginSave`, `SaveComplete`).

**Object events.** <a id="object-events"></a>`ObjectAppended`, `ObjectModified` and `ObjectErased` are raised for each entity a step of the
drawing touched, once the step is in the drawing and just before `CadDocument.Changed`, so that the handlers of C# run first and then
the `vlr-acdb-reactor` callbacks of AutoLISP, which are told by the same rule. A step is a command's edit (`LINE` raises
`ObjectAppended` for each segment as it is drawn, inside `CommandWillStart` and `CommandEnded`), an edit a program or the window makes
(the Properties palette, a grip, a dialog, a verb of Remote or MCP, `CadEditor.Apply`: the events come with no command events around
them), and an `U`, a `REDO` or a step taken back. Per entity, from the records of the step, by whether it was in the drawing before
the step and after it: neither raises nothing (a line a step adds and erases again), only after raises `ObjectAppended`
(`ObjectErased` with `Erased` false where `U`, `REDO` or a rollback brings it back, as AutoLISP's `objectUnErased` is), only before
raises `ObjectErased` with `Erased` true, and both times raises `ObjectModified`. The entities of a step come by handle in numeric
order (`9`, `A`, `10`, `1F`). `Cause` is `Edit`, `Undo`, `Redo` or `Rollback`: a step taken back before it ended (the Undo option
inside `OFFSET`, `TRIM` or `FILLET`, a command that fails, `BCLOSE` that discards what the Block Editor drew) raises the undo of what it had
raised, with `Rollback` as the cause. The Undo option inside `LINE` is no rollback: it erases the last segment as an edit of its own, so
that `ObjectErased` comes with `Cause` `Edit`. An object put in the place of one of its own handle (`PEDIT` making a POLYLINE a
lightweight one and back, `JOIN` at `PLINETYPE` 1 or 2, each vertex of a `PLINE` at `PLINETYPE` 0, `CHSPACE` moving an object to the other
space) is there before and after: it raises `ObjectModified`, not an erase and an append. A save, a regen and a drawing read again whole (`Changed` with `Rollback` and no `Records`: read
the drawing again) raise none, and neither does `QSAVE`, where AutoCAD raises many internal ones.

`Entity` is looked for the first time it is read: the entity as the drawing holds it now; for `Erased` true the erased object
(`IsErased`) where the drawing still holds it, as after an `ERASE`, and null after `U`, which reads the drawing again. It is for
reading in the handler: do not keep it (`U` and `REDO` give new objects), and do not write to it. A handler may read the drawing, but
**may not edit it**, as AutoCAD allows none from its object events: `CadEditor.Apply`, `CadDocument.ApplyEdit`, `Undo`, `Redo`,
`BeginGroup`, `EndGroup`, `CancelGroup`, `SavingInGroup`, `Reset`, `TakeSnapshot`, `SaveAs`, `SaveAsTemplate`, the Block Editor and
reference edit members (`OpenBlockEditor`, `SetBlockEditorVisibilityState`, `SaveBlock`, `SaveBlockAs`, `CloseBlockEditor`, `OpenRefEdit`,
`AddToRefEdit`, `RemoveFromRefEdit`, `CloseRefEdit`), `BeginLayerSet`, `EndLayerSet`, `CadDocuments.Close`, `CloseAndDiscard` and
`CloseAndSave`, a step of a view or of a recorded system variable (`ShowSpace`, `ApplySetting`), and everything
that starts or feeds a command, including the temporary sessions of `CadMake` and `CadInquiry`, throw `InvalidOperationException`
(`ApplyEdit cannot be called from an event handler: keep the work for after the event.`). `CadEditor.Check` writes nothing and is
allowed. A handler that throws is written to the log and, where a session runs the drawing, to the command line as
`; error in event handler: the message`, and the next is called; the edit is not affected. The events are the same for the
documents of the MCP server's local mode and of Remote (nothing is sent over Remote yet).

**Table records and block definitions.** <a id="table-objects"></a>A step that changes a table is told by the records of the tables
and the entities inside the block definitions found before and after it: the layers, linetypes, text styles, dimension styles, user coordinate
systems, views, viewports and blocks of the drawing (`CadObjectEventArgs.Table` is `LAYER`, `LTYPE`, `STYLE`, `DIMSTYLE`, `UCS`, `VIEW`, `VPORT` or
`BLOCK_RECORD`, as the DXF tables are named, and `Name` the record's) and each entity of a block that is no layout (`Block` is the name of the block
definition, and `Entity` the entity the step put there). A record or a block entity that is new is `ObjectAppended` (`-LAYER Make` raises
one with `Table` `LAYER`; `-BLOCK` raises `ObjectErased` for each entity it took, `ObjectAppended` for the block record and for each entity it
copied into the definition; so does a file inserted, which makes a block, and `entmake` of a BLOCK), one that is gone is `ObjectErased` (`-PURGE`,
a layer deleted), and a step taken back or done again tells the reverse, with `Erased` false where it brings one back. They are told with the
entities of the step, by handle in numeric order, inside the command's events, and to the `vlr-acdb-reactor` of AutoLISP, whose callback gets the layer,
block record or entity as a VLA object. `Handle` is the record's handle in the drawing (`102` for the first layer made in a new drawing), `Entity` is
null for a record. The entities the Block Editor draws or erases (`LINE` after `BEDIT`) are told once, as they are drawn, with `Block` set to the block being edited, not again by the
next step that changes a table or by `BSAVE`. While a handler of the object events or a reactor of AutoLISP that hears objects exists, the drawing keeps the handles
of its table records and of the entities inside its block definitions; a step that changes a table reads the few records of the symbol tables again, and the
entities of a block only where its record is new or gone or a record of the step names it, by its new or old value whatever the record is called (a block
defined, redefined, renamed, its attributes managed with `BATTMAN`), and of every block where a record names none (`AUDIT`, an external reference bound or reloaded); a change
known to touch no block (a layer, a style, a view, a layout) reads none, so that the cost of a layer step does not grow with the entities in blocks; with no handler, nothing is kept. A handler added late is told only of what changes after it. A block changed
with no record of the step at all, and a block or layer renamed (`-RENAME`, where AutoCAD tells `ObjectModified`), are told as nothing.

Not raised by EV-2: the working-set copies of `REFEDIT` that `REFCLOSE` erases or writes back (`REFEDIT` raises `ObjectAppended` for each
copy it makes, and `REFCLOSE` raises nothing, whether it saves or discards), the entities of a block definition outside the Block Editor (a block redefined, `BATTMAN`, an external reference
reloaded or bound; `Entity` is null for an entity in a block, and an attribute or a vertex that is edited is told as its `INSERT` or
polyline), a table record or a block entity that is changed and stays (a layer given a colour: `Changed.Records` and
`TablesChanged` say it), the dictionaries (named objects, layouts, groups), the registered applications (the drawing keeps none), and the
fields worked out again. `ObjectOpenedForModify`, `ObjectUnappended`, `ObjectReappended`
and the events of one object (`DBObject.Modified`) do not exist: filter by `Handle`. A second `entdel` of an erased entity
makes a copy under a new handle where AutoCAD brings the same one back: it is told as `ObjectErased` for the old handle and
`ObjectAppended` for the new. `OOPS` does bring the same entity back, under its own handle, and tells it as `ObjectErased` with
`Erased` false (AutoCAD's `objectUnErased`, `vlr-objectUnErased` for AutoLISP) after the `ObjectErased` of the erase; only where the drawing
was read again since the erase (U of a command made after it) does it put a copy back, told as `ObjectAppended`. A change of many entities raises one event for each (100 000 erased by one `ERASE` raise 100 000
`ObjectErased`): where a whole step is wanted at once, `CadDocument.Changed` is the bulk path, and its `Records` (public since 1.8,
`ReadOnlyCollection<CadEditRecord>`) carry the old and new value of each property; they hold the records of tables, settings and views
too, with a null `Handle`, an entity's several records, and the records of the entities that followed the edit (an associative
dimension, a hatch).

**Copies.** <a id="copy-events"></a>A document tells of objects and drawings copied, as AutoCAD's `Database` does, in four families raised
where the commands copy: the deep clone (`BeginDeepClone`, `BeginDeepCloneTranslation`, `DeepCloneEnded`, `DeepCloneAborted`), the
insert of a drawing's file or of the Clipboard (`BeginInsert`, `InsertEnded`, `InsertAborted`), the wblock that writes a drawing of its
own (`BeginWblockBlock`, `BeginWblockSelectedObjects`, `BeginWblockEntireDatabase`, `WblockEnded`, `WblockAborted`), and the external
reference (`XrefBeginAttached`, `XrefAttachEnded`, `XrefAttachAborted`, `XrefBeginRestore`, `XrefRestoreEnded`, `XrefRestoreAborted`, and
`XrefSubCommandStart`, `XrefSubCommandEnd`, `XrefSubCommandAborted` around the whole operation). All come inside the command's
`CommandWillStart` and `CommandEnded`, the handlers of C# first and then the reactors of AutoLISP that hear the same moment. What
raises what, and in which order:

| What happens | The events, in order |
|---|---|
| `COPY` of the line `A1` once; `MIRROR`, `ROTATE` and `SCALE` that keep the original, the same | `CommandWillStart("COPY")`, `BeginDeepClone` (`SourceHandles` `A1`), `ObjectAppended`, `BeginDeepCloneTranslation` and `DeepCloneEnded` (`CloneHandles` the copy's handle), `CommandEnded("COPY")`; a `COPY` of several copies raises the pair for each |
| `-BLOCK B1` of `A1` | `CommandWillStart`, `BeginDeepClone`, `BeginDeepCloneTranslation`, `DeepCloneEnded`, `CommandEnded`; `-INSERT B1` of a block the drawing has raises none |
| `-INSERT` of `grid.dxf` (and the INSERT dialog) | `BeginInsert` (`BlockName` `grid`, `FileName`), `BeginDeepClone`, `BeginDeepCloneTranslation`, `DeepCloneEnded`, `InsertEnded` |
| `-WBLOCK` of a block, of objects, of the whole drawing | `BeginDeepClone` (`SourceHandles` the objects, none for the whole drawing), then `BeginWblockBlock`, `BeginWblockSelectedObjects` or `BeginWblockEntireDatabase`; `BeginDeepCloneTranslation`, `DeepCloneEnded`; `WblockEnded` once the file is written, `WblockAborted` where it could not be (the deep clone is ended whichever way it goes) |
| `COPYCLIP`, `CUTCLIP`, `COPYBASE` | the wblock of the objects selected, with a `FileName` of null (the Clipboard) |
| `PASTECLIP`, `PASTEBLOCK`, `PASTEORIG` | `BeginInsert` (`BlockName` null, `FileName` null), the deep clone events, `InsertEnded` (`BlockName` the block `PASTEBLOCK` made) |
| `-XREF Attach` or `Overlay`, `XATTACH` | `XrefSubCommandStart`, then, once the file is chosen and before the insertion point and the scales are asked, `XrefBeginAttached` and the deep clone events; once the INSERT is in the drawing `XrefAttachEnded`, then `XrefSubCommandEnd`. Where the file is not found or a refusal comes first, `XrefSubCommandStart` and `XrefSubCommandAborted` only; where Esc ends the placing, `XrefAttachAborted` and `XrefSubCommandAborted` |
| `-XREF Reload` | `XrefSubCommandStart`, then for each reference whose file is found `XrefBeginAttached`, the deep clone events and `XrefAttachEnded` (AutoCAD reloads with the attach events), `XrefSubCommandEnd`; a reference whose file is gone raises none of them, and where all are, `XrefSubCommandAborted` |
| `-XREF Unload`, `Detach`, `Path` | `XrefSubCommandStart`, `XrefSubCommandEnd` |
| `-XREF Bind` | `XrefSubCommandStart`, the deep clone events, `XrefSubCommandEnd` |
| `XBIND` of layers, blocks, dimension styles, linetypes, text styles | the same as Bind, with the names of what is bound as `Names` and no `Paths` |

**A handler may not edit the drawing.** The handlers of every event of this family run on the drawing's thread, between the steps of the command, and
`ApplyEdit`, `Undo`, `Redo`, `BeginGroup`, `Feed`, `Start` and the others the [object events](#object-events) refuse throw `InvalidOperationException` from
them (`ApplyEdit cannot be called from an event handler: keep the work for after the event.`), which is written to the command line as `; error in event
handler: message` and does not stop the command. Read what the event gives and keep the work for after it.

The deep clone pair brackets the objects appended, except for an attach or an overlay: its deep clone ends before the insertion point is asked, as AutoCAD's does, so
the block and the INSERT are appended after `DeepCloneEnded`, and Esc at the insertion point gives `DeepCloneEnded` and then `XrefAttachAborted`. The copies of the Array option
of `COPY` are made in one step, so the pair of each copy is raised once that step is in the drawing.

The order of `CommandWillStart`, the deep clone pair and `CommandEnded` is what AutoCAD 2021 did (COPY, MIRROR, ROTATE, SCALE, -BLOCK, -WBLOCK, -INSERT
of a file, -XREF and XBIND raised its deep clone reactors between the command's start and end, one pair for each copy made). Its window also
raised, which its console could not deliver, `vlr-beginDeepClone`, `vlr-insert-reactor`, `vlr-wblock-reactor` and the begin and end reactions of
`vlr-xref-reactor`: a wblock gave `wblockNotice`, `beginDeepClone`, `beginWblock` (`beginWblockId` for a block, `beginWblockPt` for objects),
`otherWblock`, the Xlation and end of the deep clone, `endWblock`; an insert `beginInsert`, `beginDeepClone`, `otherInsert`, the Xlation, `endDeepClone`,
`endInsert`; an attach `beginAttach`, `beginDeepClone`, the Xlation and end, `otherAttach` and `endAttach` around the third phase. The events of C# follow
these moments (`BeginDeepClone` before `BeginWblockBlock`), and the reactors of AutoLISP are told of the same ones ([the reactors](lisp.md#reactors)).
`SourceHandles` lists the objects of this drawing that were copied and `CloneHandles` what the copy added to it, in the order it added them
(it is empty at `BeginDeepClone`, and where the copy is made into another drawing, as `-WBLOCK` and `COPYCLIP` do, or comes from a file or
the Clipboard, so that there is no handle of this drawing to tell). An insert that stops before it starts (the file is not found, the name is
refused, the redefine is answered No) raises none. `Operation` of the external reference events is one of `Attach`, `Overlay`, `Detach`, `Reload`,
`Unload`, `Bind` and `Path`; `Names` and `Paths` list the references acted on (the names the typed patterns matched, less the nested ones a detach or a bind
refuses), and an operation that finds none (`-XREF Reload nothing`) raises nothing. `-XREF Path` raises the operation only: AutoCAD's reads the file again
in it, which this does not. `XrefBeginRestore`, `XrefRestoreEnded` and `XrefRestoreAborted` are for the references AutoCAD restores as a drawing
is opened, and are not raised yet. Not raised: `BeginWblockObjects`, `WblockNotice`, `InsertMappingAvailable` and
`WblockMappingAvailable` (a file's or a drawing's objects have no handle in this drawing to map), `XrefBeginOtherAttached`, `XrefComandeered`,
`XrefRedirected`, `XrefPreXrefLockFile`, the veto of `XrefSubCommandStart`, the references read when a drawing is opened, and `-ARRAY`
(AutoCAD's raises its deep clone for each copy; here it raises none yet). Measured in AutoCAD 2021's window (probe ev5, `gui/ev_run_full.txt`): the
whole sequence of a wblock, an insert, an attach, an overlay, a reload, an unload, a detach, a bind, XBIND of a layer and of a block, and a reload of a file
that is gone. Not measured: `COPYCLIP` and `PASTECLIP` (they would touch the real clipboard), the aborted events, a dimension style, a linetype and
a text style bound by XBIND, and AutoCAD's C# `Database` events themselves (they follow the reactors of AutoLISP, which hear the same notifications). A
handler is called in the order it was added. An event nobody listens to costs a command one null check.

**The command line's input.** <a id="input-events"></a>`PromptingForPoint`, `PromptingForDistance`, `PromptingForAngle`, `PromptingForSelection`,
`PromptingForEntity`, `PromptingForKeyword`, `PromptingForString`, `PromptingForInteger` and `PromptingForDouble` are raised on the session when a command asks a
question of that kind (its `Prompt` has the message, the keywords and the default), and the `PromptedFor...` of the same kinds when it is answered,
before the command reads the answer, with the `Prompt` and the answer (`Input`: a point, a keyword, a number, text, handles, or `None` for Enter). A `LINE`
typed, `0,0` and `10,0` given and Enter gives `CommandWillStart("LINE")`, `PromptingForPoint("Specify first point")`, `PromptedForPoint`,
`PromptingForPoint("Specify next point")`, `PromptedForPoint`, `PromptingForPoint("Specify next point")`, `PromptedForPoint` (`Input.Kind` `None`),
`CommandEnded("LINE")`; Esc raises no `PromptedFor...`, only `CommandCancelled`. A question a routine asks with `getpoint`, `entsel` or `ssget` is
raised the same way, `getint` as an integer one and `getreal` as a double one (`PromptingForDouble`, `PromptedForDouble`; `Input.Number` is the number answered, `7` for `getint` answered 7 and `2.5` for `getreal` answered 2.5, and `Input.Text` what was typed; an answer that is no number is refused and asked again: it is told with `Input.Kind` `Text` and no number (`Input.Number` 0), and `PromptingForInteger` is raised again for the new question); `grread`, which asks no one, and a tool at
work that only waits for Esc raise none. `LeavingQuiescentState` is raised when the command line, waiting at `Command:`, starts a command or a line of AutoLISP (before
`CommandWillStart` or `LispWillStart`), and `EnteringQuiescentState` when it has ended and nothing else runs (after `CommandEnded` or `LispEnded`); a
`(command ...)` a routine runs inside its evaluation raises neither again. A corner and a nested pick are asked here as a point and an entity; `PointMonitor`, `SelectionAdded`, `SelectionRemoved`, `Rollover` and the other events of AutoCAD's `Editor` that follow the
cursor belong to a window and are not raised, and the layout and plot events wait for the design of their dialogs. The handlers run on the
session's thread under the guard of the command events: they may not start or feed a command.

**Drawing events.** <a id="drawing-events"></a>The drawings open and the app have their own events, on the object that lists the drawings, `CadPluginHost.Documents`
(the [`CadDocuments`](xref:OpenCAD2D.CadDocuments) of [the open drawings](#the-open-drawings-open-add-show-and-close), the same one `context.Documents` is), where a plugin
adds its handlers in `Initialize` and takes them off in `Terminate`: `DocumentCreated`, `DocumentToBeActivated`, `DocumentActivated`,
`DocumentToBeDeactivated`, `DocumentToBeDestroyed`, `DocumentDestroyed` (each with the drawing, `Document`, except the last: a drawing gone has only its `FileName`),
`BeginQuit`, which a handler may veto, and `Idle`. The window raises them, on its thread, in the order the handlers were added, and the
`vlr-docmanager-reactor` callbacks of AutoLISP (`:vlr-documentCreated`, `:vlr-documentToBeActivated`, `:vlr-documentBecameCurrent`,
`:vlr-documentToBeDeactivated`, `:vlr-documentToBeDestroyed`) come after them. Order, as the window raises them:

| What happens | The events, in order |
|---|---|
| A file opened, or a new drawing, shown at once | `DocumentToBeDeactivated` (the drawing shown before, if any), `DocumentToBeActivated`, `DocumentCreated`, `DocumentActivated` |
| Another drawing shown (a click, `Documents.Active =`) | `DocumentToBeDeactivated` (the one shown), `DocumentToBeActivated`, `DocumentActivated`; none where it is shown already |
| The drawing shown closed, one left | `DocumentToBeDestroyed`, `DocumentToBeActivated` (the next), `DocumentActivated`, `DocumentDestroyed` |
| A drawing not shown closed, or the last one | `DocumentToBeDestroyed`, `DocumentDestroyed` |
| `CLOSE` typed | `CommandWillStart("CLOSE")`, `CommandEnded("CLOSE")`, then the closing above (the window closes once the command has ended) |
| A drawing read again from its file, after something else wrote it | `DocumentToBeDestroyed`, `DocumentDestroyed`, then `DocumentToBeActivated`, `DocumentCreated`, `DocumentActivated` where it is the drawing shown |
| A drawing given under the key of one with no changes, which it replaces | `DocumentToBeDestroyed` (the old), the activation events and `DocumentCreated` of the new, then `DocumentDestroyed` |
| The window closed, `QUIT` or `EXIT` | `BeginQuit`; with no veto the changes not saved are asked about, then `DocumentToBeDestroyed` and `DocumentDestroyed` for each drawing |

`DocumentToBeActivated` comes before `DocumentCreated` for a drawing that is shown at once, the order AutoCAD 2021 gives (measured in accoreconsole:
`OPEN` raised `documentToBeActivated`, `documentCreated`, then `commandEnded`; `CLOSE` raised `commandEnded`, then `documentToBeDestroyed`). `DocumentToBeDestroyed`
sees the drawing still listed and whole (its routines of AutoLISP have heard `vlr-beginClose` and are gone, so they do not hear it), and
`DocumentDestroyed` sees the list and `Active` without it. A handler of these events may read the list and the drawings but **may not
change what is open**: `Open`, `Add`, `Close`, `CloseAndDiscard`, `CloseAndSave` and setting `Active` throw `InvalidOperationException` from one
(`Cannot open a drawing from an event handler of the drawings: keep the work for after the event.`), because the window is in the middle of its own change
(`Idle` is the exception). A handler that throws is written to the log and the next is called. Not raised: `DocumentLockModeChanged` and the
other lock mode events of AutoCAD (it raises them for every command and form: noise), `DocumentActivationChanged`, `DocumentCreateStarted`,
`DocumentCreationCanceled`, `QuitWillStart` and `QuitAborted`.

`BeginQuit` is raised first by every way to close the app that can still be refused: the close button, `QUIT` and `EXIT`, Windows ending its session
(a veto refuses it) and the app closing to install an update (a veto stops the update), before anything is asked or closed; a handler that calls
`Veto()` keeps the window open, the drawings untouched and nothing asked, and the others are still called. It is not raised again once the question
is answered (the window that then closes). `Idle` is raised each time the window's thread has nothing to do (`ComponentDispatcher.ThreadIdle`: the message queue
is empty), often, while the user moves the mouse; the window listens for it only while a handler is added, and holds it back from the start to the end of closing a drawing or quitting: the questions, the Save As dialog of a drawing with no file and the save run message loops of their own, where a handler could close the drawing they are about. A handler of `Idle` that keeps throwing is written to the log once, not at every tick. The AutoLISP reactor of a drawing hears
the events of every drawing and is called in its own drawing's interpreter, with the drawing object of that drawing as its one parameter
(`(vla-get-fullname (car args))` names the reactor's own drawing, whichever drawing the event is about), at once.

```csharp
public sealed class DrawingWatcher : ICadPluginApplication
{
    private CadDocuments _documents;

    public void Initialize(CadPluginHost host)
    {
        _documents = host.Documents;
        _documents.DocumentCreated += OnCreated;
        _documents.DocumentDestroyed += OnDestroyed;
        _documents.BeginQuit += OnQuit;
    }

    public void Terminate()
    {
        _documents.DocumentCreated -= OnCreated;
        _documents.DocumentDestroyed -= OnDestroyed;
        _documents.BeginQuit -= OnQuit;
    }

    private void OnCreated(object sender, CadDocumentEventArgs e) => Log("opened " + e.Document.Title);

    private void OnDestroyed(object sender, CadDocumentDestroyedEventArgs e) => Log("closed " + e.FileName);

    // Keep the app open while an export of ours is running.
    private void OnQuit(object sender, CadQuitEventArgs e)
    {
        if (ExportRunning)
        {
            e.Veto();
        }
    }
}
```

The events belong to one drawing's session, and a handler added to one stays when a plugin is unloaded: take it out in
`Terminate`. A command of a plugin may subscribe through its own session, once for each drawing:

```csharp
public sealed class Watcher : ICadPluginApplication
{
    private readonly List<string> _log = new List<string>();
    private readonly List<CadCommandSession> _watched = new List<CadCommandSession>();

    public void Initialize(CadPluginHost host) { }

    public void Terminate()
    {
        foreach (CadCommandSession session in _watched)
        {
            session.CommandEnded -= OnEnded;
            session.CommandCancelled -= OnCancelled;
            session.Document.SaveComplete -= OnSaved;
        }

        _watched.Clear();
    }

    // WATCH: from now on this drawing's commands are written to the list, and what is saved is said.
    [CadCommand("WATCH", Description = "Log the commands and saves of this drawing")]
    public IEnumerable<CadPrompt> Watch(CadCommandContext c)
    {
        if (!_watched.Contains(c.Session))
        {
            _watched.Add(c.Session);
            c.Session.CommandEnded += OnEnded;
            c.Session.CommandCancelled += OnCancelled;
            c.Session.Document.SaveComplete += OnSaved;
        }

        yield break;
    }

    private void OnEnded(object sender, CadCommandEventArgs e) => _log.Add("ended " + e.GlobalCommandName);

    private void OnCancelled(object sender, CadCommandEventArgs e) => _log.Add("cancelled " + e.GlobalCommandName);

    private void OnSaved(object sender, CadSaveEventArgs e) => _log.Add("saved " + e.FileName);
}
```

Counting the circles each command draws: the session says which command runs, and the document says what it appended.

```csharp
public sealed class CircleCounter : ICadPluginApplication
{
    private readonly Dictionary<string, int> _circles = new Dictionary<string, int>();
    private readonly HashSet<CadCommandSession> _watched = new HashSet<CadCommandSession>();
    private string _command;

    public void Initialize(CadPluginHost host) { }

    public void Terminate() { }

    // COUNTCIRCLES: from now on this drawing counts the circles each command draws, and COUNTCIRCLES again says them.
    [CadCommand("COUNTCIRCLES", Description = "Count the circles each command draws")]
    public IEnumerable<CadPrompt> Count(CadCommandContext c)
    {
        if (_watched.Add(c.Session))
        {
            c.Session.CommandWillStart += (s, e) => _command = e.GlobalCommandName;
            c.Session.CommandEnded += (s, e) => _command = null;
            c.Session.Document.ObjectAppended += (s, e) =>
            {
                // CIRCLE draws one, ARRAY or COPY of a circle draw others: the entity is read in the handler, and not kept.
                if (_command != null && e.Entity is DxfCircle)
                {
                    _circles[_command] = _circles.TryGetValue(_command, out int n) ? n + 1 : 1;
                }
            };
        }

        foreach (KeyValuePair<string, int> pair in _circles.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            c.Write(pair.Key + ": " + pair.Value);
        }

        yield break;
    }
}
```

## The events of objects for a tool written for AutoCAD

A tool of OpenCAD2D.Mgd adds handlers to its drawing (`db.ObjectModified`) or to one object, and is told of every change:
its own, those of the app's commands and grips, of AutoLISP, and of U and REDO. A handler on an object stays on it after
the transaction it was added in.

A handler may read the drawing and write another object in a transaction of its own; one U takes that back with the edit
it answers, also an edit of the Properties palette or a grip. A handler of the object may not open it for write
(`eWasNotifying`); a handler of the drawing may call `UpgradeOpen` on the object it is given and write it, as AutoCAD
2021 allows. During U and REDO a handler writes nothing. A handler that throws is named on the command line; the other
handlers run and the edit stands. A handler that sends a command (`SendStringToExecute`) while a command makes the edit
is answered once that command ends; `GetPoint` and `Editor.Command` are refused there.

```csharp
db.ObjectModified += (sender, e) =>
{
    // Keep the label one above the start of the line.
    if (e.DBObject.ObjectId != lineId || e.DBObject.IsUndoing)
    {
        return;
    }

    using Transaction tr = db.TransactionManager.StartTransaction();
    var line = (Line)tr.GetObject(lineId, OpenMode.ForRead);
    var label = (DBText)tr.GetObject(textId, OpenMode.ForWrite);
    label.Position = line.StartPoint + new Vector3d(0, 1, 0);
    tr.Commit();
};
```

A layer, a linetype, a style or a block record changed in place raises `ObjectModified` like an entity, and an object
appended tells the block it went into modified first. An object opened for write and left as it was is told modified to
the drawing's handlers alone. A drawing a tool opens in the background raises the same events for what is opened for
write.

The drawing also tells what is copied into, out of and inside it (`BeginDeepClone` to `DeepCloneEnded` with the
`IdMapping`, `BeginInsert` to `InsertEnded`, `WblockNotice` to `WblockEnded`, the events of external references), its DXF
copies (`BeginDxfOut`, `DxfOutComplete`), its variables (`SystemVariableChanged`) and its end (`DatabaseToBeDestroyed`,
`Disposed`); `Database.DatabaseConstructed` tells of each new one. `LayoutManager.Current` raises the events of the layouts
of every drawing shown and a `LayerStateManager` those of its drawing's layer states, whether a tool, a command, a tab or
a dialog does the work. One object also raises `Copied`, `ModifiedXData` and `SubObjectModified` (an attribute, a vertex).
What differs from AutoCAD 2021 is in `Differences/DatabaseServices.md` of the library.

## See also

- [Editing as AutoCAD does](editing.md): the command line, `CadCommand` and the undo steps a plugin runs in.
- [Owners](owners.md): why a plugin cannot change what a model drawing owns.
- [Settings, autosave and the window](app.md): the folders the plugins and the settings live in.
