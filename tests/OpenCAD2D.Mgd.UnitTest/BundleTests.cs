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

        // A bundle of its own name whose one .dll part waits for its commands.
        private void Lazy(string bundle, string name, string has, params string[] listed)
        {
            File.Copy(_tools.Dll(name, Source(has)), _tools.At("Bundles", bundle, "Contents", name + ".dll"));
            _tools.Write(
                "Bundles/" + bundle + "/PackageContents.xml",
                "<ApplicationPackage><Components>"
                    + Entry(name + ".dll", "LoadOnCommandInvocation=\"True\"", listed)
                    + "</Components></ApplicationPackage>"
            );
        }

        [Theory]
        [InlineData("BUNREF")]
        [InlineData("(command \"BUNREF\")")]
        [InlineData("BR")]
        public void ALoadRefusedAtTheCommand_RunsNothing_AndIsTriedAgain(string typed)
        {
            Lazy("A.bundle", "M19Refused", "BUNREF", "BUNREF");
            using CadPluginManager manager = Manager();
            var security = new CadLoadSecurity { SecureLoad = 2 };
            manager.LoadSecurity = security;
            CadCommandSession session = BuiltTool.Session(manager);
            session.Registry.Shortcuts = new CadShortcuts(
                new Dictionary<string, string> { ["BR"] = "BUNREF" },
                new Dictionary<string, string>()
            );
            manager.LoadAtStart();
            Tool.Type(session, "REGEN");

            string first = Tool.Type(session, typed);
            string again = Tool.Type(session, typed);

            Assert.Contains("SECURELOAD 2", first);
            Assert.Contains("SECURELOAD 2", again);
            Assert.DoesNotContain("ran BUNREF", again);
            Assert.NotEqual("BUNREF", session.LastCommandName);
            Tool.AssertEnded(session);

            // Once the folder is trusted the same command loads and runs.
            security.SecureLoad = 0;
            Assert.Contains("ran BUNREF", Tool.Type(session, typed));
        }

        [Fact]
        public void ACommandOfTwoBundles_IsStillThereWhenTheFirstHasItNot()
        {
            // A lists BUNX and BUNY but holds BUNY alone; B holds BUNX.
            Lazy("A.bundle", "M19First", "BUNY", "BUNX", "BUNY");
            Lazy("B.bundle", "M19Second", "BUNX", "BUNX");
            using CadPluginManager manager = Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.LoadAtStart();

            Assert.Contains("ran BUNY", Tool.Type(session, "BUNY"));

            Assert.Contains("ran BUNX", Tool.Type(session, "BUNX"));
        }

        [Theory]
        [InlineData("<!DOCTYPE a [<!ENTITY x \"y\">]><ApplicationPackage Name=\"&x;\"/>")]
        [InlineData(
            "<!DOCTYPE a [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">"
                + "<!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]><ApplicationPackage Name=\"&c;\"/>"
        )]
        public void APackageContentsWithEntities_IsNotRead(string xml)
        {
            _tools.Write("Bundles/A.bundle/PackageContents.xml", xml);
            using CadPluginManager manager = Manager();

            CadPluginResult result = Assert.Single(manager.LoadAtStart());

            Assert.False(result.Succeeded);
            Assert.Contains("cannot be read", result.Message);
        }

        [Fact]
        public void APackageContentsOfMegabytes_IsNotRead()
        {
            _tools.Write(
                "Bundles/A.bundle/PackageContents.xml",
                "<ApplicationPackage>" + new string(' ', 5 * 1024 * 1024) + "</ApplicationPackage>"
            );
            using CadPluginManager manager = Manager();

            CadPluginResult result = Assert.Single(manager.LoadAtStart());

            Assert.False(result.Succeeded);
            Assert.Contains("MB", result.Message);
        }

        [Fact]
        public void APartNamedManyTimes_IsAskedAboutOnce()
        {
            Part("many.dll", "M19Many", "BUNMANY");
            Contents(For("R24.0", Enumerable.Repeat(Entry("many.dll"), 10000).ToArray()));
            using CadPluginManager manager = Manager();
            int asked = 0;
            manager.ConfirmUntrusted = _ =>
            {
                asked++;
                return false;
            };

            manager.LoadAtStart();

            Assert.Equal(1, asked);
        }

        [Fact]
        public void APathOutOfTheBundle_IsNotLoaded()
        {
            string outside = _tools.Dll("M19Outside", Source("BUNOUT"));
            Contents(
                "<Components>"
                    + "<ComponentEntry ModuleName=\""
                    + outside
                    + "\"/>"
                    + "<ComponentEntry ModuleName=\"\\\\m19-no-such-server\\share\\x.dll\"/>"
                    + "<ComponentEntry ModuleName=\"./Contents/../../../out/M19Outside/M19Outside.dll\"/>"
                    + "</Components>"
            );
            using CadPluginManager manager = Manager();
            CadPluginResult result = Assert.Single(manager.LoadAtStart());

            Assert.Empty(manager.Plugins);
            Assert.Equal(3, result.Message.Split("there is no such file").Length - 1);
        }

        [Fact]
        public void AFolderOfOddCharacters_IsRead()
        {
            File.Copy(
                _tools.Dll("M19Odd", Source("BUNODD")),
                _tools.At("Bundles", "A #1 %41.bundle", "Contents", "o.dll")
            );
            _tools.Write(
                "Bundles/A #1 %41.bundle/PackageContents.xml",
                "<ApplicationPackage><Components>" + Entry("o.dll") + "</Components></ApplicationPackage>"
            );
            using CadPluginManager manager = Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            manager.LoadAtStart();

            Assert.Contains("ran BUNODD", Tool.Type(session, "BUNODD"));
        }

        [Fact]
        public void ACommandOfABundle_LoadsInsideAnotherCommandAndTransaction()
        {
            string dll = _tools.Dll(
                "M19Inside",
                "using OpenCAD2D.Runtime; using Application = OpenCAD2D.ApplicationServices.Core.Application;\n"
                    + "public class T { [CommandMethod(\"BUNT\", CommandFlags.Transparent)] public void Run() => "
                    + "Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage(\"\\nran BUNT\"); }"
            );
            File.Copy(dll, _tools.At("Bundles", "A.bundle", "Contents", "t.dll"));
            Contents(For("R24.0", Entry("t.dll", "LoadOnCommandInvocation=\"True\"", "BUNT")));
            Lazy("B.bundle", "M19InTran", "BUNI", "BUNI");
            string caller = _tools.Dll(
                "M19Caller",
                "using OpenCAD2D.Runtime; using Application = OpenCAD2D.ApplicationServices.Core.Application;\n"
                    + "public class C { [CommandMethod(\"M19CALL\")] public void Run() { "
                    + "var doc = Application.DocumentManager.MdiActiveDocument; "
                    + "using (var t = doc.TransactionManager.StartTransaction()) { doc.Editor.Command(\"BUNI\"); t.Commit(); } } }"
            );
            using CadPluginManager manager = Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.LoadAtStart();
            manager.Load(caller);

            Assert.Contains("ran BUNI", Tool.Type(session, "M19CALL"));
            Tool.AssertEnded(session);

            string said = Tool.Type(session, "LINE", "0,0", "'BUNT", "10,0", "");

            Assert.Contains("ran BUNT", said);
            Assert.Equal(1, session.Document.Database.ModelSpace.Count);
            Tool.AssertEnded(session);
        }
    }
}
