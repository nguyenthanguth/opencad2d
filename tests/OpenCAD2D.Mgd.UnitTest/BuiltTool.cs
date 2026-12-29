using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A folder of a test's own in which tools are written as source, built by the app's compiler and loaded.</summary>
    internal sealed class BuiltTool : IDisposable
    {
        internal BuiltTool()
        {
            MgdHost.Register();
            Folder = Path.Combine(Path.GetTempPath(), "m19-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Folder);
        }

        internal string Folder { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Folder, true);
            }
            catch (System.Exception exception)
                when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // A copy the runtime still holds goes with the temporary folder.
            }
        }

        /// <summary>A path below the folder, its folder made.</summary>
        internal string At(params string[] parts)
        {
            string path = Path.Combine(new[] { Folder }.Concat(parts).ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return path;
        }

        internal string Write(string relative, string text)
        {
            string path = At(relative.Split('/'));
            File.WriteAllText(path, text);
            return path;
        }

        /// <summary>The .csproj of a tool that refers to OpenCAD2D.Mgd, and to the libraries named.</summary>
        internal static string Project(string extra = "", params string[] libraries) =>
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0-windows</TargetFramework>"
            + "<AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup><ItemGroup>"
            + "<PackageReference Include=\"OpenCAD2D.Mgd\" Version=\"1.0.0\" />"
            + string.Concat(
                libraries.Select(l =>
                    "<Reference Include=\""
                    + Path.GetFileNameWithoutExtension(l)
                    + "\"><HintPath>libs\\"
                    + Path.GetFileName(l)
                    + "</HintPath></Reference>"
                )
            )
            + extra
            + "</ItemGroup></Project>";

        /// <summary>Builds a library of one source into <c>out/&lt;folder&gt;/&lt;name&gt;.dll</c>, its PDB beside it.</summary>
        internal string Dll(string name, string source, string folder = null, params string[] libraries)
        {
            folder ??= name;
            string project = "src/" + folder + "-" + name + "/";

            foreach (string library in libraries)
            {
                File.Copy(library, At((project + "libs/" + Path.GetFileName(library)).Split('/')), true);
            }

            Write(project + name + ".cs", source);
            string csproj = Write(project + name + ".csproj", Project(string.Empty, libraries));
            CadPluginBuild build = new CadPluginAssemblyLoader(At("cache", "x")).Compile(name, csproj);

            if (!build.Succeeded)
            {
                throw new InvalidOperationException(string.Join("\n", build.Errors));
            }

            string dll = At("out", folder, name + ".dll");
            File.Copy(build.AssemblyPath, dll, true);
            File.Copy(build.PdbPath, Path.ChangeExtension(dll, ".pdb"), true);
            return dll;
        }

        /// <summary>A manager whose plugin folder is <c>Plugins</c> of the folder, that trusts what it is asked about.</summary>
        internal CadPluginManager Manager() =>
            new CadPluginManager(
                new CadPluginAssemblyLoader(At("cache", "m")),
                Path.Combine(Folder, "Plugins"),
                Path.Combine(Folder, "plugins.json"),
                Path.Combine(Folder, "copies")
            )
            {
                ConfirmUntrusted = _ => true,
            };

        /// <summary>A session of a new drawing with the manager's commands.</summary>
        internal static CadCommandSession Session(CadPluginManager manager)
        {
            var registry = CadCommandRegistry.CreateDefault();
            manager.Attach(registry);
            return new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032"), "load.dxf"), registry);
        }

        /// <summary>A path as a LISP string writes it.</summary>
        internal static string Lisp(string path) => "\"" + path.Replace('\\', '/') + "\"";
    }
}
