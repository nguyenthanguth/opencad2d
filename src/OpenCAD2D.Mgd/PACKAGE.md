# OpenCAD2D.Mgd

Runs C# tools written for AutoCAD in OpenCAD2D. Not affiliated with Autodesk.

A tool keeps its code and changes its namespaces: `Autodesk.AutoCAD.*` becomes `OpenCAD2D.*` and `Autodesk.Windows`
becomes `OpenCAD2D.UI`. It refers to this package in place of `acdbmgd`, `acmgd`, `accoremgd` and `AdWindows`, and is
built for `net8.0-windows`, x64.

## The project of a tool

```xml
<Project Sdk="Microsoft.NET.Sdk">
    <PropertyGroup>
        <TargetFramework>net8.0-windows</TargetFramework>
        <PlatformTarget>x64</PlatformTarget>
        <UseWPF>true</UseWPF>
    </PropertyGroup>

    <ItemGroup>
        <PackageReference Include="OpenCAD2D.Mgd" Version="8.0.0" ExcludeAssets="runtime;contentFiles" />
    </ItemGroup>
</Project>
```

`ExcludeAssets="runtime;contentFiles"` keeps the app's own DLLs, fonts and hatch patterns out of the tool's folder: the
app brings them. A test project of the tool refers to the package without it.

## A command

```csharp
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Runtime;

public class Commands
{
    [CommandMethod("HELLO")]
    public void Hello()
    {
        Editor editor = Application.DocumentManager.MdiActiveDocument.Editor;
        editor.WriteMessage("\nHello from a tool.");
    }
}
```

`NETLOAD` the DLL in OpenCAD2D and type `HELLO`.

## More

- [Coming from AutoCAD](https://nguyenthanguth.github.io/opencad2d/guides/presenter/from-autocad.html): what runs and what
  does not, converting a tool, debugging, tests and giving a tool to others.
