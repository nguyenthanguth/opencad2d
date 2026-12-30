# Coming from AutoCAD

A C# tool written for AutoCAD 2021 runs in OpenCAD2D once its namespaces are changed. `OpenCAD2D.Mgd.dll`, installed
beside `OpenCAD2D.exe`, has the names of AutoCAD's .NET interface for 2D work: `Autodesk.AutoCAD.DatabaseServices` is
`OpenCAD2D.DatabaseServices`, and so on. You need OpenCAD2D, the .NET SDK 8 or later, and the source of the tool; a tool
of which you have only the DLL cannot be moved. OpenCAD2D is not affiliated with Autodesk.

## What runs and what does not

| Area | Runs | Not there, or otherwise |
|---|---|---|
| Commands, prompts, keywords, selection | `[CommandMethod]`, `Editor.GetPoint` and the other questions, selection filters, `Editor.Command`, `[LispFunction]` | [EditorInput](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/EditorInput.md), [Runtime](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/Runtime.md) |
| Drawings and objects | transactions, one U for a command, lines to splines, text, blocks with attributes, dynamic blocks, dimensions, leaders, hatches, tables, layouts, viewports, xrefs, XData, dictionaries, drawings read in the background | [DatabaseServices](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/DatabaseServices.md) |
| Geometry | points, vectors, matrices, planes, curves, NURBS | [Geometry](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/Geometry.md) |
| Jigs, transient graphics, overrules, events | `EntityJig`, `DrawJig`, `TransientManager`, the overrules, events of the app, the drawing and its objects | [GraphicsInterface](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/GraphicsInterface.md) |
| Ribbon, palettes, dialogs, status bar | `OpenCAD2D.UI` ribbon tabs, `PaletteSet`, the color, linetype and file dialogs, your own WPF and WinForms windows; see [plugins](plugins.md#the-ribbon-of-a-tool-written-for-autocad) | [UI](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/UI.md), [Ribbon](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/Ribbon.md), [Windows](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/Windows.md) |
| Plot and publish | `PlotEngine`, plot settings, `Publisher`, DSD files | [PlottingServices](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/PlottingServices.md), [Publishing](https://github.com/nguyenthanguth/opencad2d/blob/main/src/OpenCAD2D.Mgd/Differences/Publishing.md) |
| Menus | a partial CUIX is read as it is, see [the menus of a CUIX](plugins.md#the-menus-of-a-cuix) | the classes that build or edit a CUIX |
| 3D | 3D solids and surfaces of a drawing are read, moved, copied and erased as any entity | making or editing solids, surfaces and meshes; materials, lights, render, visual styles |
| COM | nothing | `AcadApplication` and the other automation objects, also late bound; see [In COM, here instead](converter.md#in-com-here-instead) |
| Civil 3D, Architecture, Map, native ARX | nothing | their classes, `acad.exe` and ARX functions called by P/Invoke |

A member that is not there is not there at all, so the build says so. The few that are there and do nothing, such as
`FlushGraphics`, whose work is done already, are named in the Differences files.

## From a tool to its first run

1. **Convert.** The converter, installed beside the app, makes a copy of the tool that builds here and reports by file
   and line what is missing. The original is only read. Only convert with a build a tool you trust
   ([what the converter does](converter.md)).

   <!-- test: convert -->
   ```bat
   "%LOCALAPPDATA%\Programs\OpenCAD2D\OpenCAD2D.Converter.exe" C:\tools\Stairs C:\tools\Stairs-opencad2d
   ```

   It exits with 0 where the copy builds, and writes `conversion-report.md` in the copy.

2. **Build.** `dotnet build` of the copy, or open it in Visual Studio. The tool's DLL is in its `bin` folder. The copy
   looks for `OpenCAD2D.Mgd.dll` where the setup puts the app, `%LOCALAPPDATA%\Programs\OpenCAD2D`; installed
   elsewhere, name the folder: `dotnet build -p:OpenCAD2DDir=D:\Apps\OpenCAD2D`.
3. **Load.** In OpenCAD2D type `NETLOAD`, choose the DLL, and type the tool's command. A folder outside the trusted
   folders asks first ([SECURELOAD](#trust)).
4. **Keep it.** A DLL or a folder in `Plugins` beside `OpenCAD2D.exe` loads at every start
   ([where a plugin lives](plugins.md#where-a-plugin-lives)); a `.bundle` folder does too ([below](#giving-a-tool-to-others)).

## What the converter changes, and what you change by hand

The converter changes the namespaces in code and XAML, makes the references and NuGet packages of AutoCAD one reference
to `OpenCAD2D.Mgd.dll`, sets `net8.0-windows`, turns an old project file into an SDK-style one and takes out build
steps. [converter.md](converter.md#what-the-copy-is) lists all of it. By hand:

| In the tool | Instead |
|---|---|
| `[DllImport("acad.exe")]`, `accore.dll`, `acdb24.dll` | the .NET names: `Editor.Command`, `Editor`, `Database`, `SystemObjects` |
| `Autodesk.Private.Windows` and other private namespaces | the public ribbon and palette classes; drop what only they did |
| COM (`dynamic acad`, `AcadApplication`) | [the .NET names](converter.md#in-com-here-instead) |
| Libraries built against AutoCAD | convert their source too, or do without |

A palette of OpenCAD2D is dark: a WPF panel with the black text WPF gives a label needs a background of its own, as the
palette of the sample `PlateJig` has.

What .NET 8 lacks or does otherwise than .NET Framework 4.8:

- Remoting, application domains (`AppDomain.CreateDomain`), `Thread.Abort`, WebForms and WCF hosting are gone.
- `BinaryFormatter` is obsolete, and a build warns of it (SYSLIB0011): write settings as JSON or XML, or keep them
  through `Application.UserConfigurationManager`.
- `Process.Start("https://...")` or of a document needs `new ProcessStartInfo(path) { UseShellExecute = true }`.
- `System.Configuration.ConfigurationManager` and `System.Data.SqlClient` come from NuGet packages.
- A project that refers to `OpenCAD2D.Mgd.dll` needs `<UseWPF>true</UseWPF>`, else the build stops at warning MSB3277
  about `WindowsBase` where warnings are errors.
- Compare geometry with a `Tolerance` as before; numbers are computed by .NET 8, and `ToString` of a `double` writes up
  to 17 digits where .NET Framework wrote 15.

### The package

The library is also the NuGet package `OpenCAD2D.Mgd`, from OpenCAD2D 7.0.0, for a machine that builds a tool without the
app installed: `dotnet add package OpenCAD2D.Mgd` in place of the reference to the DLL. The app brings its own
`OpenCAD2D.Mgd.dll`, `OpenCAD2D.Core.dll`, `OpenCAD2D.Remote.dll`, `GeometryHelper.dll`, fonts, hatches and linetypes, so
a tool the app loads must not copy them beside itself: give the `PackageReference` the attribute
`ExcludeAssets="runtime;contentFiles"`. A test project of the tool takes the package without it.

## One source for AutoCAD and OpenCAD2D

Keep one source and choose the namespaces by a symbol. This is a whole tool:

<!-- test: tool -->
```csharp
#if AUTOCAD
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
#else
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using AcApp = OpenCAD2D.ApplicationServices.Core.Application;
#endif

namespace Posts
{
    public class PostCommands
    {
        [CommandMethod("POST")]
        public void Post()
        {
            Document document = AcApp.DocumentManager.MdiActiveDocument;
            PromptPointResult at = document.Editor.GetPoint("\nPost: ");

            if (at.Status != PromptStatus.OK)
            {
                return;
            }

            using (Transaction transaction = document.Database.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)
                    transaction.GetObject(document.Database.CurrentSpaceId, OpenMode.ForWrite);
                var circle = new Circle(
                    at.Value.TransformBy(document.Editor.CurrentUserCoordinateSystem),
                    Vector3d.ZAxis,
                    57
                );
                space.AppendEntity(circle);
                transaction.AddNewlyCreatedDBObject(circle, true);
                transaction.Commit();
                document.Editor.WriteMessage("\nPost of 114 mm placed.");
            }
        }
    }
}
```

Its project builds for OpenCAD2D as it stands, and for AutoCAD 2021 with
`dotnet build -p:AutoCadDir="C:\Program Files\Autodesk\AutoCAD 2021"`:

<!-- test: project -->
```xml
<Project Sdk="Microsoft.NET.Sdk">
    <PropertyGroup>
        <TargetFramework>net8.0-windows</TargetFramework>
        <PlatformTarget>x64</PlatformTarget>
        <UseWPF>true</UseWPF>
        <LangVersion>latest</LangVersion>
        <OpenCAD2DDir Condition="'$(OpenCAD2DDir)' == ''">$(LOCALAPPDATA)\Programs\OpenCAD2D</OpenCAD2DDir>
    </PropertyGroup>

    <ItemGroup>
        <Reference Include="OpenCAD2D.Mgd">
            <HintPath>$(OpenCAD2DDir)\OpenCAD2D.Mgd.dll</HintPath>
            <Private>false</Private>
        </Reference>
    </ItemGroup>

    <Choose>
        <When Condition="'$(AutoCadDir)' != ''">
            <PropertyGroup>
                <TargetFramework>net48</TargetFramework>
                <DefineConstants>$(DefineConstants);AUTOCAD</DefineConstants>
            </PropertyGroup>
            <ItemGroup>
                <Reference Remove="OpenCAD2D.Mgd" />
                <Reference Include="accoremgd" HintPath="$(AutoCadDir)\accoremgd.dll" Private="false" />
                <Reference Include="acdbmgd" HintPath="$(AutoCadDir)\acdbmgd.dll" Private="false" />
                <Reference Include="acmgd" HintPath="$(AutoCadDir)\acmgd.dll" Private="false" />
            </ItemGroup>
        </When>
    </Choose>
</Project>
```

A tool with a ribbon adds `AdWindows.dll` to the AutoCAD references and `using Autodesk.Windows;` against
`using OpenCAD2D.UI;`, as the sample `PlateJig` does. The folder of the source and the project is also a plugin of
OpenCAD2D as it is: `NETLOAD` takes the `.csproj` and compiles it, with no SDK
([a plugin as C# source](plugins.md#a-plugin-as-c-source); it does not read `Choose`).

## Debugging

In Visual Studio give the project a `Properties\launchSettings.json` and press F5:

<!-- test: launch -->
```json
{
  "profiles": {
    "OpenCAD2D": {
      "commandName": "Executable",
      "executablePath": "$(OpenCAD2DDir)\\OpenCAD2D.exe",
      "commandLineArgs": "\"$(ProjectDir)Start.dxf\" --plugin \"$(TargetPath)\""
    }
  }
}
```

`--plugin` loads the DLL as `NETLOAD` does once the drawings named are shown, in a window of its own even where
OpenCAD2D runs already. A build folder is not trusted at first: answer **Always Load**, or put it in `TRUSTEDPATHS`
(`C:\tools\Posts\bin\...`) and nothing is asked after a build. The app loads a copy of the DLL with its `.pdb`, so the
file is never locked: build again while the app runs and type `PLUGINRELOAD`, then the tool's name (`Posts`).

VS Code (C# Dev Kit, a `launch.json` of type `coreclr` whose `program` is `OpenCAD2D.exe` with the same arguments) and
JetBrains Rider (which reads `launchSettings.json`) should do the same; neither has been tried. Attaching a debugger to
`OpenCAD2D.exe` works as with any .NET 8 program.

## Tests without a window

`OpenCAD2D.Hosting.HeadlessDrawing` is a drawing with its command line and no window. A tool's test project loads the
tool, types at the command line and looks at the drawing; AutoCAD has nothing like it.

<!-- test: test -->
```csharp
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

public class PostTests
{
    [Fact]
    public void Post_DrawsACircleOfRadius57()
    {
        using var drawing = new HeadlessDrawing();
        drawing.Load(typeof(Posts.PostCommands).Assembly);

        string said = drawing.Run("POST", "100,200");

        Assert.Contains("Post of 114 mm placed.", said);
        using Transaction transaction = drawing.Database.TransactionManager.StartTransaction();
        var space = (BlockTableRecord)
            transaction.GetObject(drawing.Database.CurrentSpaceId, OpenMode.ForRead);

        foreach (ObjectId id in space)
        {
            var circle = (Circle)transaction.GetObject(id, OpenMode.ForRead);
            Assert.Equal(57, circle.Radius);
        }
    }
}
```

The test project is `net8.0-windows` with `<UseWPF>true</UseWPF>`, refers to the tool's project and to
`OpenCAD2D.Mgd.dll` (without `<Private>false</Private>`, so that the DLLs are copied beside the tests), and is run by
`dotnet test`. `Samples\BoltRows.Tests` beside the app is one, ready to run. `Run("")` is Enter and `Run("\u001b")` is
Esc. There is no window: no ribbon and no palette, and `Application.ShowModalDialog` throws
`InvalidOperationException`. A window the tool shows by itself (`form.ShowDialog()`) would appear on screen, so test
what the tool does, not its dialogs. What the tool keeps with `Application.UserConfigurationManager` goes to a temporary folder.

## Giving a tool to others

A folder `Posts.bundle` with a `PackageContents.xml`, as AutoCAD's autoloader reads it, loads at every start from
`%AppData%\OpenCAD2D\ApplicationPlugins` (one user) or `%ProgramData%\OpenCAD2D\ApplicationPlugins` (every user); the
DLL built for OpenCAD2D goes in its `Contents` ([`.bundle` folders](plugins.md#bundle-folders)):

<!-- test: bundle -->
```xml
<ApplicationPackage SchemaVersion="1.0" Name="Posts" AppVersion="1.0">
  <Components>
    <RuntimeRequirements OS="Win64" Platform="OpenCAD2D" SeriesMin="R24.0" SeriesMax="R24.0"/>
    <ComponentEntry ModuleName="./Contents/Posts.dll"/>
  </Components>
</ApplicationPackage>
```

One bundle can serve both programs: a second `Components` block with `Platform="AutoCAD*"` names the DLL built for
AutoCAD.

### Trust

Loading a tool runs its code with the user's rights, so OpenCAD2D asks as AutoCAD does: with `SECURELOAD` at 1, its
start value, a tool outside the trusted folders asks Always Load, Load Once or Do Not Load; at 2 it is refused. The
folders under the program folder are trusted; others are named in `TRUSTEDPATHS`
([loading and unloading](plugins.md#loading-and-unloading)). Unlike AutoCAD, the two `ApplicationPlugins` folders above
are not trusted by themselves.

## Samples

Beside `OpenCAD2D.exe`, in `Samples` (and `examples/` of the repository), each a source folder with one source for both
programs and a `launchSettings.json`. Copy a folder out of the program folder before you change it. Load one with
`NETLOAD` and its `.csproj`.

| Folder | Command | Shows |
|---|---|---|
| `BoltRows` | `BOLTROWS` | prompts and keywords, the UCS, a transaction, a block with an attribute; `BoltRows.Tests` tests it |
| `PlateJig` | `PLATE`, `PLATEPALETTE` | an `EntityJig`, a ribbon tab, a palette made in code, settings kept between sessions |
| `DrawingSchedule` | `DRAWINGSCHEDULE` | the drawings of a folder read in the background, their blocks written into a table |

`BOLTROWS` answered with the points `0,0` and `200,0`, 3 bolts in a row, 2 rows and 70 between them writes
`6 bolts M16 inserted.`
