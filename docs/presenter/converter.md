# Converting an AutoCAD tool from the command line

`OpenCAD2D.Converter` makes a copy of a C# tool written for AutoCAD that builds for OpenCAD2D, and says by file and line
what is missing. The library it builds the copy over, `OpenCAD2D.Mgd`, is being written: it is not yet part of the
installed app, so until it is, build both from this repository and name the library's folder.

```
dotnet build src\OpenCAD2D.Converter -c Release
dotnet build src\OpenCAD2D.Mgd -c Release
dotnet src\OpenCAD2D.Converter\bin\Release\net8.0\OpenCAD2D.Converter.dll C:\tools\MyTool C:\tools\MyTool-opencad2d ^
    --opencad2d src\OpenCAD2D.Mgd\bin\Release\net8.0-windows
```

```
OpenCAD2D.Converter <input> <output folder> [--no-build] [--opencad2d <folder>]
```

| Argument | What it is |
|---|---|
| `input` | a `.sln`, `.slnx` or `.csproj` file, a folder, or one `.cs` file. It is only read |
| `output folder` | a folder that is not there or is empty, not inside the input, whatever way it is named (a junction, `\\?\`) |
| `--no-build` | make the copy and run nothing of it |
| `--opencad2d` | the folder that holds `OpenCAD2D.Mgd.dll`; by default beside the converter, then the installed app's |

| Exit code | Meaning |
|---|---|
| 0 | the copy builds (or was not asked to) and nothing was found missing |
| 1 | the copy was made and something is missing, or it could not be built |
| 2 | refused: nothing was written |

**Only convert with a build a tool you trust.** A build runs what the NuGet packages of the tool and its analyzers say,
with your rights. The converter says so before it builds; `--no-build` leaves the build out. Nothing is fetched but by
the restore of `dotnet build`, into your own package folder whatever a `nuget.config` of the tool names.

The original is only read. Before each build the converter asks MSBuild where the project would write and what it
imports, and a project that would write outside the copy (an output folder named through a property, a file copied
there with a `Link` of `..\..`) is not built. What leads out is taken out of the copy and kept there as a comment, so
that `dotnet build` of the copy by hand writes nothing outside it either; the report names each thing taken out.

This guards against the ways the converter knows a project file to write or run by, not against a tool made to do harm:
MSBuild has many more, and the converter is no sandbox.

## What the copy is

- `Autodesk.AutoCAD.*` is `OpenCAD2D.*` and `Autodesk.Windows` is `OpenCAD2D.UI`, in code and in XAML. Comments are left
  as they are. A string is changed only where the whole of it is a name of AutoCAD's
  (`Type.GetType("Autodesk.AutoCAD.DatabaseServices.Line, acdbmgd")`); every other string that names Autodesk is left and
  told in the report. Each file keeps its encoding (code pages too), byte order mark and line endings.
- A `using` of what AutoCAD has and `OpenCAD2D.Mgd` does not stops the build even where nothing of it is used, as
  `using Autodesk.AutoCAD.Windows.Data;` often is. Where nothing of it is used, it is made a comment on its own line:
  `/* taken out by the OpenCAD2D converter, nothing of it is used: using OpenCAD2D.Windows.Data; */`. The same goes
  for `global using` (judged over every file of the project), `using static`, aliases, the `<Using>` items of a
  project file and the `xmlns` of a XAML file whose prefix is not used. Where something is used, it is left and the
  report names what and where. A `cref` of a documentation comment counts as a use, since a build that writes the
  documentation binds it. What a namespace holds is read from AutoCAD's libraries; without them a namespace is left
  and the report says that it cannot be told (an alias is told all the same, by whether it is used). A name after a
  dot is not taken for a type, nor is a type of yours that the file sees, an alias of its own or a name another of its
  `using` lines brings; a member of yours that has the name of one of AutoCAD's types keeps the line, with the
  warning.
- In a project that uses AutoCAD, or refers to or is referred to by one that does: the references and NuGet packages of
  AutoCAD become one reference to `OpenCAD2D.Mgd` from the folder the property `OpenCAD2DDir` names; the target is
  `net8.0-windows`; an old-style project with `packages.config` becomes an SDK-style one that compiles the same files.
- COM references are taken out and named: `dotnet build` stops at one before the compiler has said anything. Reference
  the interop assembly (from NuGet) in its place.
- In a converted project no build step of its own is left: the pre-build and post-build events and every target that
  runs a task (`Exec`, `Copy`, a code generator) are kept as comments and named in the report. A target that made a
  source file is to be run by hand. Other projects are copied as they are, less the steps that name a place outside the
  copy.
- A task the tool declares (`UsingTask`) and a property that names a program in place of the SDK's own (`CscToolPath`,
  `RoslynTargetsPath` and the like) are kept as comments, as are a target that sets one and a target whose items say
  where the SDK is to copy (`DestinationSubDirectory`).
- A `global.json` that says where to run the .NET SDK from (`sdk`, `paths`, of .NET 10) loses those words: the SDK is
  the machine's.
- An output folder outside the copy is taken out.
- What the projects refer to beside the input's folder is in the copy under `_outside`. A library or an imported file that
  does not go along is read from the original's place, and the report names it. A project or a `**` pattern in a folder
  that holds the input (or a whole drive) is refused: convert that folder instead.
- `bin`, `obj`, `.vs` and `.git` are left out.

## What runs otherwise

The files of `src/OpenCAD2D.Mgd/Differences` list what is not there and what is otherwise. One difference lets a tool
work here that fails in AutoCAD: a command of `CommandFlags.Session` or `DocReadLock` writes to the drawing without
`Document.LockDocument()`, where AutoCAD 2021 throws eLockViolation. Keep the lock in a tool that is to run in both.

A tool's partial CUIX is not converted: the app reads it as it is, with CUILOAD or from the tool's `.bundle` (see
[the menus and ribbon of a tool's CUIX](app.md#the-menus-and-ribbon-of-a-tools-cuix)).

## In COM, here instead

`OpenCAD2D.Mgd` has no automation objects of AutoCAD's (`AcadApplication`, `AcadDocument`, `acedGetAcadApplication`),
so a tool typed against them does not build. What such a call does is written in the .NET names instead. `ed` is the
drawing's `Editor`, `doc` its `Document`, `db` its `Database`.

| In COM | Here instead |
|---|---|
| `doc.SendCommand(s)` | `doc.SendStringToExecute(s, ...)`, run after the tool's command; `ed.Command(...)` to wait for it |
| `doc.GetVariable`, `SetVariable` | `Application.GetSystemVariable`, `SetSystemVariable` |
| `app.ZoomExtents()` | `ed.Command("_.ZOOM", "_E")` |
| `app.Preferences` | system variables, and `Application.UserConfigurationManager` for the tool's own settings |
| `app.MenuGroups`, `app.MenuBar` | none |
| `app.ActiveDocument`, `app.Documents.Open` | `Application.DocumentManager.MdiActiveDocument`, `DocumentManager.Open` |
| `doc.ModelSpace.AddLine(p1, p2)` | `new Line(p1, p2)` and `BlockTableRecord.AppendEntity` in a transaction |
| `doc.Regen`, `doc.SaveAs` | `ed.Regen()`, `db.SaveAs` |
| `doc.Plot.PlotToFile` | `PlottingServices.PlotEngine` |
| Export of a layout | there is no EXPORTLAYOUT; `db.Wblock` of the layout's entities |

Three things have nothing to stand for them:

- COM objects themselves are not there, late bound ones (`dynamic acad`) neither.
- The classes of AutoCAD's data extraction are not there; data is extracted by the DATAEXTRACTION command.
- A tool's code cannot open or write a CUIX file; the app itself reads the tool's partial one (above).

## The report

`conversion-report.md` and `conversion-report.json` in the copy (a short form is printed): each project, whether it
builds, the wanted names with how often each is wanted, and every finding by file and line, which is the line of the
original too. A finding is one of:

| Kind | What it means |
|---|---|
| not in OpenCAD2D.Mgd yet | AutoCAD has the name and the library does not yet |
| outside the plan | 3D, Civil 3D and the like, COM, AutoCAD's native libraries, a library built against AutoCAD |
| gone in .NET 8 | Remoting, application domains, WebForms, `Marshal.GetActiveObject` ... |
| of the source | an error of the source itself, or of another library it uses |
| not had | a package, a reference or the SDK |

The converter tells AutoCAD's names from yours by the names in the AutoCAD libraries the tool references, else those of
the AutoCAD installed on your machine, read and never loaded. Where there are none, a name asked of a file that uses
AutoCAD is taken to be AutoCAD's, and the report says so.

## What it leaves as it is

- Comments, and strings that only mention Autodesk.
- Names of Civil 3D, Architecture, Map and the COM Interop (`Autodesk.Civil...`, `Autodesk.AutoCAD.Interop...`).
- Libraries that are not AutoCAD's, those built against AutoCAD among them: convert their source too, or do without.
- Calls into AutoCAD's native libraries and `acad.exe`: they are named, not changed.
- VB.NET sources: only C# and XAML are read.

## What the messages mean, and what to do

A refusal (exit code 2) is one line, and nothing was written unless it says that the copy is not whole.

| Message | What to do |
|---|---|
| An input and an output folder are needed | Give both: `OpenCAD2D.Converter <input> <output folder>` |
| There is no ... | Name a `.sln`, `.slnx`, `.csproj` or `.cs` file, or a folder, that is there |
| The input is a .sln, .slnx or .csproj file, a folder, or one .cs file | Name one of those; VB.NET projects are not converted |
| ... is there already and is not empty | Name a folder that is not there or is empty |
| ... lies inside the input, or is a folder of the tool itself | Name a folder outside the tool |
| There is no C# project or source in ... | Name the folder that holds the tool's `.sln` or `.csproj` |
| ... names ..., whose folder holds the input itself or is a whole drive | Convert that folder instead |
| ... all below a folder that holds the input or a whole drive | Convert that folder instead |
| ... The copy in ... is not whole | Cure what the line names (a file held open, no permission), remove the folder, run again |

A report line (exit code 1 where something is missing):

| Message | What to do |
|---|---|
| not in OpenCAD2D.Mgd yet | Leave that part out for now, or ask for the name to be added |
| "using ..." names what OpenCAD2D.Mgd does not have, and nothing of it is used: it was taken out | Nothing; it is told so that you know |
| ... and it was left: ... is taken to be of it | Take out what uses it, then the `using` line. Where the name is your own, the line can go as it is |
| ... and it was left: without AutoCAD's library that names it ... | Where the build asks for nothing else of it, take the line out |
| 3D, Civil 3D, COM, native libraries | Outside the plan: take that part out, or write it over the .NET names (`Document`, `Database`, `Editor`); for COM, see In COM, here instead |
| The library ... was built against AutoCAD | Convert its source too, or do without it |
| Application domains, Remoting, WebForms, `Thread.Abort` ... | .NET 8 does not have them; the line says what takes their place |
| The COM reference ... was taken out | Reference the interop assembly from NuGet instead, or write what it did as In COM, here instead says |
| Not built: ... would write to ..., outside the copy | What led out is already a comment in the copy: add a place inside the copy where one is wanted, then `dotnet build` |
| Not built: ... The copy still leads there | Do not build the copy as it is: change what the message names first |
| Not built: a project it refers to does not build | Cure that project first |
| There is no .NET SDK 8 or later | Install it, or build the copy where it is |
| OpenCAD2D.Mgd.dll was not found | Name its folder with `--opencad2d`; without it the `using` lines are not checked either |
| AutoCAD's libraries were not found | A misspelled name of yours can be listed as missing: check the name |
| The folder ... is a link and was not copied | Copy what the tool needs from it by hand |
| Not read: it is not text the converter knows | Save the file as UTF-8 and run again |
| ... is read from the original's place | The copy reads that file beside the original; copy it into the copy to move the copy elsewhere |

## A converted tool at its start

A tool that builds is loaded by `NETLOAD`. Its `IExtensionApplication.Initialize` and the handlers it adds
(`Application.Idle`) run as in AutoCAD. What `Initialize` throws is said with the class, the file and the line:
`The plugin Stairs's Initialize failed: Stairs.App.Initialize, App.cs line 12: ...`; a handler that throws ends its
line `(Stairs.App.OnIdle, App.cs line 20)`. A ribbon tab a tool builds by `Autodesk.Windows` is not there yet, so such a
tool does not build, and the report names each ribbon type with its file and line.

Building needs the .NET SDK 8 or later; without it the copy is made all the same and the report says that nothing was
built. A build lists what the compiler sees at once: after a missing type is cured, further errors can come into sight,
and a project that refers to one that does not build is not compiled.
