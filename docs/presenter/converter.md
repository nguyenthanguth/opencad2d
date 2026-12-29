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
there with a `Link` of `..\..`) is not built: the report says why.

## What the copy is

- `Autodesk.AutoCAD.*` is `OpenCAD2D.*` and `Autodesk.Windows` is `OpenCAD2D.UI`, in code and in XAML. Comments are left
  as they are. A string is changed only where the whole of it is a name of AutoCAD's
  (`Type.GetType("Autodesk.AutoCAD.DatabaseServices.Line, acdbmgd")`); every other string that names Autodesk is left and
  told in the report. Each file keeps its encoding (code pages too), byte order mark and line endings.
- In a project that uses AutoCAD, or refers to or is referred to by one that does: the references and NuGet packages of
  AutoCAD become one reference to `OpenCAD2D.Mgd` from the folder the property `OpenCAD2DDir` names; the target is
  `net8.0-windows`; an old-style project with `packages.config` becomes an SDK-style one that compiles the same files.
- COM references are taken out and named: `dotnet build` stops at one before the compiler has said anything. Reference
  the interop assembly (from NuGet) in its place.
- In a converted project no build step of its own is left: the pre-build and post-build events and every target that
  runs a task (`Exec`, `Copy`, a code generator) are kept as comments and named in the report. A target that made a
  source file is to be run by hand. Other projects are copied as they are, less the steps that name a place outside the
  copy.
- An output folder outside the copy is taken out.
- What the projects refer to beside the input's folder is in the copy under `_outside`. A library or an imported file that
  does not go along is read from the original's place, and the report names it. A project or a `**` pattern in a folder
  that holds the input (or a whole drive) is refused: convert that folder instead.
- `bin`, `obj`, `.vs` and `.git` are left out.

## What runs otherwise

The files of `src/OpenCAD2D.Mgd/Differences` list what is not there and what is otherwise. One difference lets a tool
work here that fails in AutoCAD: a command of `CommandFlags.Session` or `DocReadLock` writes to the drawing without
`Document.LockDocument()`, where AutoCAD 2021 throws eLockViolation. Keep the lock in a tool that is to run in both.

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

Building needs the .NET SDK 8 or later; without it the copy is made all the same and the report says that nothing was
built. A build lists what the compiler sees at once: after a missing type is cured, further errors can come into sight,
and a project that refers to one that does not build is not compiled.
