using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The three tools of <c>examples</c> written as for AutoCAD: each loads from its source folder as the app loads it,
    /// and its command makes what the guide says.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class SampleToolsTests : IDisposable
    {
        private readonly BuiltTool _built = new BuiltTool();
        private readonly string _settings = ToolSettings.Folder;

        public SampleToolsTests() => ToolSettings.Folder = _built.Folder;

        public void Dispose()
        {
            ToolRibbon.Reset();
            ToolSettings.Folder = _settings;
            _built.Dispose();
        }

        private sealed class Window : ICadRibbonWindow
        {
            public void RibbonChanged() { }

            public void ShowRibbonTab(object source) { }

            public bool IsRibbonTabShown(string id) => true;
        }

        internal static string Examples => Path.Combine(GeneratedTests.Library, "..", "..", "examples");

        // The sample's files copied to a folder of the test's own, so that no build writes into the repository.
        internal static void Copy(string sample, string to)
        {
            string from = Path.Combine(Examples, sample);

            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(from, file);

                if (
                    relative.StartsWith("bin" + Path.DirectorySeparatorChar)
                    || relative.StartsWith("obj" + Path.DirectorySeparatorChar)
                )
                {
                    continue;
                }

                string target = Path.Combine(to, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
        }

        private CadCommandSession Loaded(CadPluginManager manager, string sample)
        {
            string folder = _built.At("source", sample, "x");
            folder = Path.GetDirectoryName(folder);
            Copy(sample, folder);
            CadCommandSession session = BuiltTool.Session(manager);

            CadPluginResult result = manager.Load(folder);

            Assert.True(result.Succeeded, result.ToString());
            // A sample with a line about its .csproj would write it at every start of a user's.
            Assert.DoesNotContain(".csproj", result.ToString());
            return session;
        }

        private static List<T> InModelSpace<T>(CadCommandSession session)
            where T : Entity
        {
            Database database = ApplicationServices.Core.Application.DocumentManager.Of(session).Database;
            using Transaction transaction = database.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)
                transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(database), OpenMode.ForRead);
            var found = new List<T>();

            foreach (ObjectId id in space)
            {
                if (transaction.GetObject(id, OpenMode.ForRead) is T entity)
                {
                    found.Add(entity);
                }
            }

            return found;
        }

        [Fact]
        public void BoltRows_FromItsFolder_DrawsTheRowsOfTheGuide()
        {
            using CadPluginManager manager = _built.Manager();
            CadCommandSession session = Loaded(manager, "BoltRows");

            string said = Tool.Type(session, "BOLTROWS", "0,0", "200,0", "3", "2", "70");

            Assert.Contains("6 bolts M16 inserted.", said);
            Assert.Equal(6, InModelSpace<BlockReference>(session).Count);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void PlateJig_PutsItsTabOnTheRibbon_AndUnloadTakesIt()
        {
            using CadPluginManager manager = _built.Manager();
            Loaded(manager, "PlateJig");
            // As the app starts: the tool is loaded first, and told when the window has its ribbon.
            Assert.DoesNotContain(ToolRibbon.Instance.Read(), t => t.Title == "Plates");
            ToolRibbon.Instance.Attach(new Window());

            CadToolTab tab = Assert.Single(ToolRibbon.Instance.Read(), t => t.Title == "Plates");
            Assert.Equal(2, tab.Panels[0].Rows[0].Count);
            Assert.True(manager.Unload("PlateJig").Succeeded);
            Assert.DoesNotContain(ToolRibbon.Instance.Read(), t => t.Title == "Plates");
        }

        [Fact]
        public void PlateJig_DragsAPlate_OnItsLayer_AndKeepsTheChamfer()
        {
            using CadPluginManager manager = _built.Manager();
            CadCommandSession session = Loaded(manager, "PlateJig");

            string said = Tool.Type(session, "PLATE", "0,0", "100,60");
            Polyline square = Assert.Single(InModelSpace<Polyline>(session));
            Assert.True(square.NumberOfVertices == 4 && square.Closed, said);
            Assert.Equal("PLATES", square.Layer);
            Assert.Equal(6000, square.Area, 6);

            Tool.Type(session, "U");
            Assert.Empty(InModelSpace<Polyline>(session));

            said = Tool.Type(session, "PLATE", "Chamfer", "10", "0,0", "100,60");
            Polyline cut = Assert.Single(InModelSpace<Polyline>(session));
            Assert.Equal(8, cut.NumberOfVertices);
            Assert.Equal(6000 - 4 * 50, cut.Area, 6);

            // Kept for the next run of the command, and of the app.
            Assert.Contains("\"10\"", File.ReadAllText(Path.Combine(_built.Folder, "ToolSettings.json")));
            Tool.Type(session, "PLATE", "200,0", "300,60");
            Assert.Equal(8, InModelSpace<Polyline>(session).Last().NumberOfVertices);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void PlateJig_WithEscWhileDragging_DrawsNothing()
        {
            using CadPluginManager manager = _built.Manager();
            CadCommandSession session = Loaded(manager, "PlateJig");

            Tool.Type(session, "PLATE", "0,0", Tool.Esc);

            Assert.Empty(InModelSpace<Polyline>(session));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void PlateJig_ShowsItsPalette()
        {
            CadPluginManager manager = null;
            CadCommandSession session = null;

            try
            {
                WindowTests.InWindow(
                    () =>
                    {
                        manager = _built.Manager();
                        session = Loaded(manager, "PlateJig");
                        session.Feed("PLATEPALETTE");
                    },
                    () =>
                    {
                        Tool.AssertEnded(session);
                        var model = Assert.Single(Windows.PaletteSets.Models(), m => m.Name == "Plates");
                        Assert.True(model.Open);
                        Assert.Equal("Plates", Assert.Single(model.Tabs).Name);
                        // The palette is dark and a label's text black: the panel brings a light background of its own.
                        var holder = (System.Windows.Controls.Border)Assert.Single(model.Tabs).View();
                        var panel = (System.Windows.Controls.StackPanel)holder.Child;
                        Assert.Same(System.Windows.SystemColors.ControlBrush, panel.Background);
                        // Unloading the tool takes its palette away.
                        Assert.True(manager.Unload("PlateJig").Succeeded);
                        Assert.DoesNotContain(Windows.PaletteSets.Models(), m => m.Name == "Plates");
                    }
                );
            }
            finally
            {
                manager?.Dispose();
            }
        }

        [Fact]
        public void DrawingSchedule_ReadsAFolder_AndWritesTheTable()
        {
            string drawings = Path.GetDirectoryName(_built.At("drawings", "x"));

            using (CadPluginManager bolts = _built.Manager())
            {
                CadCommandSession made = Loaded(bolts, "BoltRows");
                Tool.Type(made, "BOLTROWS", "0,0", "200,0", "3", "1");
                Database database = ApplicationServices.Core.Application.DocumentManager.Of(made).Database;
                database.SaveAs(Path.Combine(drawings, "a.dwg"), DwgVersion.Current);
                Tool.Type(made, "BOLTROWS", "0,100", "200,100", "2", "1");
                database.DxfOut(Path.Combine(drawings, "b.dxf"), 16, DwgVersion.Current);
            }

            File.WriteAllText(Path.Combine(drawings, "c.dwg"), "not a drawing");
            using CadPluginManager manager = _built.Manager();
            CadCommandSession session = Loaded(manager, "DrawingSchedule");

            string said = Tool.Type(session, "DRAWINGSCHEDULE", drawings, "0,0");

            Assert.Contains("c.dwg was not read", said);
            Assert.Contains("2 drawings read, 2 rows.", said);
            Table table = Assert.Single(InModelSpace<Table>(session));
            Database drawing = ApplicationServices.Core.Application.DocumentManager.Of(session).Database;
            using Transaction transaction = drawing.TransactionManager.StartTransaction();
            var read = (Table)transaction.GetObject(table.ObjectId, OpenMode.ForRead);
            string[] rows = Enumerable
                .Range(2, read.Rows.Count - 2)
                .Select(r => string.Join("|", Enumerable.Range(0, 3).Select(c => read.Cells[r, c].TextString)))
                .ToArray();
            Assert.Equal(new[] { "a.dwg|BOLT-M16|3", "b.dxf|BOLT-M16|5" }, rows);
            Tool.AssertEnded(session);
        }

        [Theory]
        [InlineData("BoltRows")]
        [InlineData("PlateJig")]
        [InlineData("DrawingSchedule")]
        public void ASample_BuildsWithTheSdk_AgainstTheLibrary_WithNoWarning(string sample)
        {
            string folder = Path.GetDirectoryName(_built.At("sdk", sample, "x"));
            Copy(sample, folder);

            Dotnet("build", folder);
        }

        [Theory]
        [InlineData("BoltRows")]
        [InlineData("PlateJig")]
        [InlineData("DrawingSchedule")]
        public void TheDrawingF5Opens_IsAnEmptyOneInMillimetres(string sample)
        {
            using var drawing = new HeadlessDrawing(Path.Combine(Examples, sample, "Start.dxf"));

            Assert.Equal(UnitsValue.Millimeters, drawing.Database.Insunits);
            using Transaction transaction = drawing.Database.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)
                transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(drawing.Database), OpenMode.ForRead);
            Assert.False(space.GetEnumerator().MoveNext());
            var styles = (TextStyleTable)transaction.GetObject(drawing.Database.TextStyleTableId, OpenMode.ForRead);

            // A font that does not come with the app or Windows asks for it at every F5: "Missing SHX files".
            foreach (ObjectId id in styles)
            {
                var style = (TextStyleTableRecord)transaction.GetObject(id, OpenMode.ForRead);
                Assert.EndsWith(".ttf", style.FileName, StringComparison.OrdinalIgnoreCase);
            }
        }

        [Fact]
        public void TheSampleTestProject_Passes()
        {
            string folder = Path.GetDirectoryName(_built.At("sdk", "BoltRows.Tests", "x"));
            Copy("BoltRows.Tests", folder);
            Copy("BoltRows", Path.GetDirectoryName(_built.At("sdk", "BoltRows", "x")));

            string said = Dotnet("test", folder);

            Assert.Contains("Passed!", said);
        }

        // dotnet, with OpenCAD2DDir naming the folder of these tests, which holds OpenCAD2D.Mgd.dll and what it needs.
        private static string Dotnet(string verb, string folder)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            foreach (
                string argument in new[]
                {
                    verb,
                    "-c",
                    "Release",
                    "-nodeReuse:false",
                    "-p:OpenCAD2DDir=" + AppContext.BaseDirectory.TrimEnd('\\', '/'),
                    "-warnaserror",
                }
            )
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start);
            System.Threading.Tasks.Task<string> errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(300_000), "dotnet did not end");
            Assert.True(process.ExitCode == 0, output + errors.Result);
            return output;
        }
    }
}
