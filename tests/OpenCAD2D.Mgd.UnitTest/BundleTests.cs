using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.Lisp;
using OpenCAD2D.Plugins;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A .bundle folder (M19): PackageContents.xml with C#, AutoLISP and CUIX parts.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class BundleTests : IDisposable
    {
        private readonly BuiltTool _tools = new BuiltTool();

        public void Dispose() => _tools.Dispose();

        private static string Source(string command) =>
            "using OpenCAD2D.Runtime; using Application = OpenCAD2D.ApplicationServices.Core.Application;\n"
            + "public class T_"
            + command
            + " { [CommandMethod(\""
            + command
            + "\")] public void Run() => Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage(\"\\nran "
            + command
            + "\"); }";

        private void Part(string dll, string name, string command) =>
            File.Copy(_tools.Dll(name, Source(command)), _tools.At("Bundles", "A.bundle", "Contents", dll));

        private void Contents(string components) =>
            _tools.Write(
                "Bundles/A.bundle/PackageContents.xml",
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><ApplicationPackage SchemaVersion=\"1.0\" Name=\"Stairs\" AppVersion=\"1.0\">"
                    + components
                    + "</ApplicationPackage>"
            );

        private static string Entry(string module, string load = "", params string[] commands) =>
            "<ComponentEntry ModuleName=\"./Contents/"
            + module
            + "\" "
            + load
            + ">"
            + (
                commands.Length == 0
                    ? string.Empty
                    : "<Commands>"
                        + string.Concat(commands.Select(c => "<Command Global=\"" + c + "\" Local=\"" + c + "\"/>"))
                        + "</Commands>"
            )
            + "</ComponentEntry>";

        private static string For(string series, params string[] entries) =>
            "<Components><RuntimeRequirements OS=\"Win64\" Platform=\"AutoCAD*\" SeriesMin=\""
            + series
            + "\" SeriesMax=\""
            + series
            + "\"/>"
            + string.Concat(entries)
            + "</Components>";

        private CadPluginManager Manager()
        {
            CadPluginManager manager = _tools.Manager();
            manager.BundleFolders.Add(Path.Combine(_tools.Folder, "Bundles"));
            return manager;
        }

        [Fact]
        public void TheDllAndLispPartsForThisSeries_AreLoaded_AndTheRestSaid()
        {
            Part("s.dll", "M19Bun", "BUNA");
            Part("old.dll", "M19BunOld", "BUNOLD");
            _tools.Write("Bundles/A.bundle/Contents/s.lsp", "(defun c:bunlsp () (princ \"ran lisp\") (princ))");
            _tools.Write("Bundles/A.bundle/Contents/s.cuix", "x");
            Contents(For("R24.0", Entry("s.dll"), Entry("s.lsp"), Entry("s.cuix")) + For("R23.1", Entry("old.dll")));
            using CadPluginManager manager = Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            IReadOnlyList<CadPluginResult> results = manager.LoadAtStart();

            Assert.Contains("ran BUNA", Tool.Type(session, "BUNA"));
            Assert.Null(session.Registry.Find("BUNOLD"));
            var startup = new LispStartup { Bundled = () => manager.BundleLisps };
            startup.OnDocumentOpened(session);
            Assert.Contains("ran lisp", Tool.Type(session, "BUNLSP"));
            Assert.Contains(results, r =>
                r.Message.Contains("Bundle Stairs") && r.Message.Contains("./Contents/s.cuix (menus")
            );
            Assert.DoesNotContain(results, r => r.Message.Contains("old.dll"));
            Assert.True(manager.Plugins.Single().IsInstalled);
        }

        [Theory]
        [InlineData("BUNLAZY")]
        [InlineData("(command \"BUNLAZY\")")]
        [InlineData("_.BUNLAZY")]
        public void LoadOnCommandInvocation_LoadsAtTheFirstStartOfTheCommand(string typed)
        {
            Part("l.dll", "M19Lazy", "BUNLAZY");
            Contents(For("R24.0", Entry("l.dll", "LoadOnCommandInvocation=\"True\"", "BUNLAZY")));
            using CadPluginManager manager = Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.LoadAtStart();

            // Known before it is loaded, in a drawing attached before and after.
            Assert.Empty(manager.Plugins);
            CadCommandSession other = BuiltTool.Session(manager);
            Assert.NotNull(other.Registry.Find("BUNLAZY"));

            Assert.Contains("ran BUNLAZY", Tool.Type(session, typed));

            Assert.Contains("ran BUNLAZY", Tool.Type(other, "BUNLAZY"));
            Assert.Single(manager.Plugins);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void ABundleOutsideTheTrustedFolders_StandsBehindSecureLoad()
        {
            Part("t.dll", "M19Untrusted", "BUNNO");
            _tools.Write("Bundles/A.bundle/Contents/t.lsp", "(defun c:bunlsp () (princ \"ran lisp\") (princ))");
            Contents(For("R24.0", Entry("t.dll"), Entry("t.lsp")));
            using CadPluginManager manager = Manager();
            var security = new CadLoadSecurity { SecureLoad = 2 };
            manager.LoadSecurity = security;
            CadCommandSession session = BuiltTool.Session(manager);
            session.LoadSecurity = security;

            IReadOnlyList<CadPluginResult> results = manager.LoadAtStart();
            new LispStartup { Bundled = () => manager.BundleLisps }.OnDocumentOpened(session);

            Assert.Null(session.Registry.Find("BUNNO"));
            Assert.Contains(results, r => !r.Succeeded && r.Message.Contains("SECURELOAD 2"));
            Assert.Contains("Unknown command", Tool.Type(session, "BUNLSP"));
        }

        [Fact]
        public void ABrokenPackageContents_IsSaidAndTheOthersLoad()
        {
            _tools.Write("Bundles/0.bundle/PackageContents.xml", "<ApplicationPackage>");
            Part("b.dll", "M19Beside", "BUNB");
            Contents(For("R24.0", Entry("b.dll"), Entry("../../../out.dll")));
            using CadPluginManager manager = Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            IReadOnlyList<CadPluginResult> results = manager.LoadAtStart();

            Assert.Contains(results, r => !r.Succeeded && r.Message.Contains("0.bundle"));
            Assert.Contains(results, r => r.Message.Contains("../../../out.dll (there is no such file"));
            Assert.Contains("ran BUNB", Tool.Type(session, "BUNB"));
        }
    }
}
