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
| `output folder` | a folder that is not there or is empty, not inside the input |
| `--no-build` | make the copy and run nothing of it |
| `--opencad2d` | the folder that holds `OpenCAD2D.Mgd.dll`; by default beside the converter, then the installed app's |

| Exit code | Meaning |
|---|---|
| 0 | the copy builds (or was not asked to) and nothing was found missing |
| 1 | the copy was made and something is missing, or it could not be built |
| 2 | refused: nothing was written |

**Only convert with a build a tool you trust.** A build runs whatever the project files and NuGet packages of the tool
say, with your rights. The converter says so before it builds; `--no-build` leaves the build out. Nothing is fetched but
by the restore of `dotnet build`.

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
- Other projects are copied as they are, less the build steps that write to a place outside the copy.
- A post-build copy to an AutoCAD folder, a `.bundle` or anywhere else is taken out, kept as a comment and named in the
  report. An output folder outside the copy is taken out too.
- What the projects refer to beside the input's folder is in the copy under `_outside`. A library or an imported file that
  does not go along is read from the original's place, and the report names it.
- `bin`, `obj`, `.vs` and `.git` are left out.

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

The converter tells AutoCAD's names from yours by the names in the AutoCAD libraries the tool references, read on your
machine and never loaded. Where there are none, a name asked of a file that uses AutoCAD is taken to be AutoCAD's.

Building needs the .NET SDK 8 or later; without it the copy is made all the same and the report says that nothing was
built. A build lists what the compiler sees at once: after a missing type is cured, further errors can come into sight,
and a project that refers to one that does not build is not compiled.
