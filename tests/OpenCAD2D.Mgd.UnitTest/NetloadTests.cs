using System;
using System.IO;
using System.Linq;
using OpenCAD2D.Plugins;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>NETLOAD and its kin (M19): what a tool's .dll brings with it, loaded as AutoCAD 2021 loads it.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class NetloadTests : IDisposable
    {
        private readonly BuiltTool _tools = new BuiltTool();

        public void Dispose() => _tools.Dispose();

        private const string Head =
            "using System; using OpenCAD2D.Runtime; using OpenCAD2D.DatabaseServices; "
            + "using Application = OpenCAD2D.ApplicationServices.Core.Application;\n";

        // A tool whose command writes what an expression gives, or the exception it throws.
        private static string Says(string command, string expression, string more = "") =>
            Head
            + "public class Tool_"
            + command
            + " { [CommandMethod(\""
            + command
            + "\")] public void Run() { var ed = Application.DocumentManager.MdiActiveDocument.Editor; "
            + "try { ed.WriteMessage(\"\\nsaid \" + ("
            + expression
            + ")); } catch (System.Exception e) { ed.WriteMessage(\"\\nthrew \" + e.GetType().Name + \": \" + e.Message); } } }\n"
            + more;

        private static string Second =>
            Says(
                "M19B",
                "\"B\"",
                "public class F { [LispFunction(\"m19bfun\")] public object Fun(ResultBuffer a) => 7; }"
            );

        [Fact]
        public void Netload_ByCommandOfLisp_GivesTheCommandAtOnce()
        {
            string dll = _tools.Dll("M19Lisp", Second);
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            session.Feed("(command \"_.NETLOAD\" " + BuiltTool.Lisp(dll) + ")");

            Assert.Contains("said B", Tool.Type(session, "M19B"));
            Assert.Contains("7", Tool.Type(session, "(m19bfun)"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AssemblyLoadFrom_ByATool_RegistersItsCommandsAndFunctions()
        {
            string second = _tools.Dll("M19From", Second);
            string first = _tools.Dll(
                "M19Host",
                Says("M19A", "System.Reflection.Assembly.LoadFrom(@\"" + second + "\").GetName().Name")
            );
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.Load(first);

            Assert.Contains("said M19From", Tool.Type(session, "M19A"));

            Assert.Contains("said B", Tool.Type(session, "M19B"));
            Assert.Contains("7", Tool.Type(session, "(m19bfun)"));
            Assert.Contains(manager.Plugins, p => p.Name == "M19From" && p.IsLoaded);
            Assert.True(manager.Unload("M19From").Succeeded);
            Assert.Null(session.Registry.Find("M19B"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void ExtensionLoader_LoadsAsNetload_AndSaysWhatIsLoaded()
        {
            string second = _tools.Dll("M19Ext", Second);
            string missing = _tools.At("out", "none.dll");
            string expression =
                "ExtensionLoader.IsLoaded(@\"{0}\") + \" \" + ExtensionLoader.Load(@\"{0}\").GetName().Name + \" \" + "
                + "ExtensionLoader.IsLoaded(@\"{0}\") + \" \" + ExtensionLoader.IsLoaded(\"M19Ext.dll\") + \" \" + "
                + "(ExtensionLoader.Load(\"\") == null) + \" \" + ExtensionLoader.Load(@\"{0}\").GetName().Name";
            string first = _tools.Dll(
                "M19Loader",
                Says("M19A", string.Format(expression, second))
                    + Says("M19M", "ExtensionLoader.Load(@\"" + missing + "\")").Replace(Head, string.Empty)
            );
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.Load(first);

            // AutoCAD 2021: IsLoaded true by the full path alone; Load("") null; the same file again gives it back.
            Assert.Contains("said False M19Ext True False True M19Ext", Tool.Type(session, "M19A"));
            Assert.Contains("said B", Tool.Type(session, "M19B"));
            Assert.Contains("threw FileNotFoundException", Tool.Type(session, "M19M"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void TwoTools_EachWithItsOwnVersionOfALibrary()
        {
            string one = _tools.Dll("M19Dep", "public static class Dep { public static int V() => 1; }", "one");
            string two = _tools.Dll("M19Dep", "public static class Dep { public static int V() => 2; }", "two");
            string first = _tools.Dll("M19UseOne", Says("M19ONE", "Dep.V()"), "one", one);
            string other = _tools.Dll("M19UseTwo", Says("M19TWO", "Dep.V()"), "two", two);
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.Load(first);
            manager.Load(other);

            Assert.Contains("said 1", Tool.Type(session, "M19ONE"));
            Assert.Contains("said 2", Tool.Type(session, "M19TWO"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ALibraryUnderRuntimes_IsTakenBeforeTheStubBesideTheTool(bool folder)
        {
            // As a package that has one build for Windows: a stub in the root and the real library under runtimes.
            string stub = _tools.Dll(
                "M19Rid",
                "public static class Dep { public static string V() => \"stub\"; }",
                "rid"
            );
            string real = _tools.Dll(
                "M19Rid",
                "public static class Dep { public static string V() => \"windows\"; }",
                "real"
            );
            string tool = _tools.Dll("M19UseRid", Says("M19RID", "Dep.V()"), "rid", stub);
            File.Copy(real, _tools.At("out", "rid", "runtimes", "win", "lib", "net8.0", "M19Rid.dll"));
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            // The folder of a plugin has every file of its root loaded at once, the stub among them.
            if (folder)
            {
                tool = Path.GetDirectoryName(tool);
            }

            manager.Load(tool);

            Assert.Contains("said windows", Tool.Type(session, "M19RID"));
        }

        [Theory]
        [InlineData("")]
        [InlineData("runtimes/win-x64/native/")]
        public void ANativeFileBesideABareDll_IsFound(string below)
        {
            // version.dll of Windows under a name of its own.
            string name = "m19version" + below.Length;
            string source = Says(
                "M19N",
                "Native.GetFileVersionInfoSizeW(@\"" + typeof(NetloadTests).Assembly.Location + "\", out _) > 0",
                "static class Native { [System.Runtime.InteropServices.DllImport(\""
                    + name
                    + "\", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] "
                    + "public static extern int GetFileVersionInfoSizeW(string file, out int handle); }"
            );
            string tool = _tools.Dll("M19Native" + below.Length, source, "native");
            File.Copy(
                Path.Combine(Environment.SystemDirectory, "version.dll"),
                _tools.At(("out/native/" + below + name + ".dll").Split('/'))
            );
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.Load(tool);

            Assert.Contains("said True", Tool.Type(session, "M19N"));
        }

        [Fact]
        public void ADebugBuild_NamesItsSourceLines_AndItsFileIsNotHeld()
        {
            string tool = _tools.Dll(
                "M19Pdb",
                Head
                    + "public class T { [CommandMethod(\"M19PDB\")] public void Run() { "
                    + "try { throw new InvalidOperationException(); } catch (System.Exception e) { "
                    + "Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage(\"\\n\" + e.StackTrace); } } }"
            );
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.Load(tool);

            File.Delete(tool);
            File.Delete(Path.ChangeExtension(tool, ".pdb"));

            Assert.Contains("M19Pdb.cs:line 2", Tool.Type(session, "M19PDB"));
        }

        [Fact]
        public void AToolBuiltForAutoCad_IsRefusedWithTheConverterNamed()
        {
            string theirs = _tools.Dll("acmgd", "public static class Theirs { public static int V() => 1; }", "acad");
            string tool = _tools.Dll("M19Theirs", Says("M19T", "Theirs.V()"), "acad", theirs);
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            CadPluginResult result = manager.Load(tool);

            Assert.False(result.Succeeded);
            Assert.Contains("built against AutoCAD's libraries (acmgd)", result.Message);
            Assert.Contains("OpenCAD2D.Converter", result.Message);
        }

        [Fact]
        public void AssemblyLoadFrom_FromALispFunctionAndTwice_RegistersOnce()
        {
            string second = _tools.Dll("M19FromLisp", Second);
            string first = _tools.Dll(
                "M19LispHost",
                Head
                    + "public class F { [LispFunction(\"m19hostload\")] public object Fun(ResultBuffer a) { "
                    + "System.Reflection.Assembly.LoadFrom(@\""
                    + second
                    + "\"); System.Reflection.Assembly.LoadFrom(@\""
                    + second
                    + "\"); return 1; } }"
            );
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.Load(first);

            // The function of the loaded library is there within the same expression.
            Assert.Contains("7", Tool.Type(session, "(progn (m19hostload) (m19bfun))"));
            Assert.Single(manager.Plugins, p => p.Name == "M19FromLisp");
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AssemblyLoadFrom_FromInitialize_RegistersToo()
        {
            string second = _tools.Dll("M19FromInit", Second);
            string first = _tools.Dll(
                "M19InitHost",
                Head
                    + "[assembly: ExtensionApplication(typeof(App))]\n"
                    + "public class App : IExtensionApplication { public void Initialize() => "
                    + "System.Reflection.Assembly.LoadFrom(@\""
                    + second
                    + "\"); public void Terminate() { } }"
            );
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            manager.Load(first);

            Assert.Contains("said B", Tool.Type(session, "M19B"));
            Assert.Equal(2, manager.Plugins.Count(p => p.IsLoaded));
        }

        [Fact]
        public void ALibraryUnderRuntimesThatRunsForAFolderPlugin_StandsBehindTheSameGate()
        {
            // TRUSTEDPATHS names the folder alone: what lies below it is not trusted.
            string stub = _tools.Dll(
                "M19Gate",
                "public static class Dep { public static string V() => \"stub\"; }",
                "gate"
            );
            string real = _tools.Dll(
                "M19Gate",
                "public static class Dep { public static string V() => \"windows\"; }",
                "gatereal"
            );
            string tool = _tools.Dll("M19UseGate", Says("M19GATE", "Dep.V()"), "gate", stub);
            string below = _tools.At("out", "gate", "runtimes", "win", "lib", "net8.0", "M19Gate.dll");
            File.Copy(real, below);
            using CadPluginManager manager = _tools.Manager();
            manager.LoadSecurity = new CadLoadSecurity { SecureLoad = 2, TrustedPaths = Path.GetDirectoryName(tool) };

            CadPluginResult result = manager.Load(Path.GetDirectoryName(tool));

            Assert.False(result.Succeeded);
            Assert.Contains("SECURELOAD 2", result.Message);
            manager.LoadSecurity.TrustedPaths = Path.GetDirectoryName(tool) + "\\...";
            Assert.True(manager.Load(Path.GetDirectoryName(tool)).Succeeded);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static WeakReference LoadRunUnload(CadPluginManager manager, CadCommandSession session, string dll)
        {
            var assembly = new WeakReference(manager.Load(dll).Plugin.Assemblies[0]);
            Assert.Contains("said B", Tool.Type(session, "M19B"));
            Assert.Contains("7", Tool.Type(session, "(m19bfun)"));
            Assert.True(manager.Unload(Path.GetFileNameWithoutExtension(dll)).Succeeded);
            return assembly;
        }

        [Fact]
        public void AToolUnloaded_GivesItsMemoryBack_AndLoadsAgain()
        {
            string dll = _tools.Dll("M19Weak", Second);
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            WeakReference assembly = LoadRunUnload(manager, session, dll);

            for (int i = 0; assembly.IsAlive && i < 20; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.False(assembly.IsAlive);
            Assert.True(manager.Load(dll).Succeeded);
            Assert.Contains("said B", Tool.Type(session, "M19B"));
        }

        private const string Draws =
            "using OpenCAD2D.DatabaseServices; using OpenCAD2D.Geometry; using OpenCAD2D.GraphicsInterface; "
            + "using OpenCAD2D.Runtime; using Application = OpenCAD2D.ApplicationServices.Core.Application;\n"
            + "public class Over : DrawableOverrule { public override bool WorldDraw(Drawable d, WorldDraw w) "
            + "{ w.Geometry.WorldLine(Point3d.Origin, new Point3d(1, 1, 0)); return base.WorldDraw(d, w); } }\n"
            + "public class Mark : Drawable { public Mark() : base(System.IntPtr.Zero, false) { } "
            + "protected override int SubSetAttributes(DrawableTraits t) => 0; "
            + "protected override bool SubWorldDraw(WorldDraw w) { w.Geometry.WorldLine(Point3d.Origin, new Point3d(2, 2, 0)); return false; } "
            + "protected override void SubViewportDraw(ViewportDraw v) { } "
            + "protected override int SubViewportDrawLogicalFlags(ViewportDraw v) => 0; }\n"
            + "public class Tool_Draws { [CommandMethod(\"M23D\")] public void Run() { "
            + "var one = new Over(); Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), one, false); one.SetCustomFilter(); "
            + "var none = new IntegerCollection(); "
            + "TransientManager.CurrentTransientManager.AddTransient(new Mark(), TransientDrawingMode.Main, 0, none); "
            + "TransientManager.CurrentTransientManager.AddTransient(new Line(Point3d.Origin, new Point3d(5, 0, 0)), TransientDrawingMode.Highlight, 0, none); "
            + "} }\n";

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static WeakReference LoadDrawUnload(CadPluginManager manager, CadCommandSession session, string dll)
        {
            var assembly = new WeakReference(manager.Load(dll).Plugin.Assemblies[0]);
            Tool.Type(session, "M23D");
            CadDocument document = session.Document;
            Assert.Equal(2, document.GetShownDisplay(document.ModelSpace).Items.Count);
            Assert.Equal(2, CadTransients.Shown(document).Count);
            Assert.True(manager.Unload(Path.GetFileNameWithoutExtension(dll)).Succeeded);
            Assert.Single(document.GetShownDisplay(document.ModelSpace).Items);
            Assert.Null(CadTransients.Shown(document));
            return assembly;
        }

        [Fact]
        public void AToolThatDraws_IsTakenOffTheDrawingWhenUnloaded_AndGivesItsMemoryBack_TenTimes()
        {
            string dll = _tools.Dll("M23Draws", Draws);
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            Tool.Type(session, "LINE", "0,0", "10,0", "");

            for (int load = 0; load < 10; load++)
            {
                WeakReference assembly = LoadDrawUnload(manager, session, dll);

                for (int i = 0; assembly.IsAlive && i < 20; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }

                Assert.False(assembly.IsAlive, "load " + load);
            }
        }

        [Fact]
        public void WhatAssemblyLoadFromLoaded_IsSaidToStayWhenUnloaded()
        {
            string second = _tools.Dll("M19Stays", Second);
            string first = _tools.Dll(
                "M19StaysHost",
                Says("M19A", "System.Reflection.Assembly.LoadFrom(@\"" + second + "\").GetName().Name")
            );
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            manager.Load(first);
            Tool.Type(session, "M19A");

            CadPluginResult result = manager.Unload("M19Stays");

            // .NET frees no assembly a tool loaded itself: the line says so, and PLUGINRELOAD reads it anew.
            Assert.Contains("stays loaded", result.Message);
            CadPluginResult again = manager.Reload("M19Stays");
            Assert.True(again.Succeeded, again.Message);
            Assert.Contains("said B", Tool.Type(session, "M19B"));
        }
    }
}
