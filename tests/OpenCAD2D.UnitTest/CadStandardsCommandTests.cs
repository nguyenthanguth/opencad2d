using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STANDARDS and CHECKSTANDARDS: the typed forms -STANDARDS and -CHECKSTANDARDS, the two dialogs' requests, and the watch
    /// that tells a standards violation while drawing.
    /// </summary>
    public sealed class CadStandardsCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "dws-command-tests",
            Guid.NewGuid().ToString("N")
        );

        private readonly string _standard;

        public CadStandardsCommandTests()
        {
            Directory.CreateDirectory(_folder);
            var file = new DxfDatabase("AC1032");
            file.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 7 });
            file.LayerTable.Add(new DxfLayerTableRecord { Name = "DOOR", ColorIndex = 3 });
            _standard = Path.Combine(_folder, "office.dws");
            CadDrawingFile.Save(file, _standard);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>A drawing with WALL of colour 30 and a layer Walls with a line on it, the office file associated where asked.</summary>
        private CadCommandSession Start(bool associated = true)
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 30 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Walls", ColorIndex = 30 });
            database.ModelSpace.AppendEntity(
                new DxfLine(
                    new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                    new GeometryHelper.Geometry.GeoPoint3(10, 0, 0)
                )
                {
                    Layer = "Walls",
                }
            );
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "plan.dxf"));

            if (associated)
            {
                Assert.True(CadDwsCheck.SetFiles(document, new[] { _standard }).Succeeded);
            }

            return Session(document);
        }

        private static string Said(CadCommandSession session) => string.Join("\n", session.History);

        [Fact]
        public void TypedStandards_AddsListsAndRemovesTheFiles()
        {
            CadCommandSession session = Start(associated: false);
            Run(session, "-STANDARDS", "?", "Add", _standard, "?", Enter);
            Assert.Contains("There are no standards files associated with the current drawing.", Said(session));
            Assert.Contains("1. " + _standard, Said(session));
            Assert.Equal(new[] { _standard }, CadDwsCheck.Files(session.Document).Select(f => f.Path));

            Run(
                session,
                "-STANDARDS",
                "Add",
                _standard,
                "Add",
                Path.Combine(_folder, "none.dws"),
                "Remove",
                "office",
                Enter
            );
            Assert.Contains("Duplicate file name", Said(session));
            Assert.Contains("none.dws (File not found)", Said(session));
            Assert.Empty(CadDwsCheck.Files(session.Document));
        }

        [Fact]
        public void TypedCheckStandards_ReportsAsTextAndAsAJsonFile()
        {
            CadCommandSession session = Start();
            Run(session, "-CHECKSTANDARDS", Enter, Enter, Enter);
            Assert.Contains("1. Layer 'WALL' Properties are non-standard", Said(session));
            Assert.Contains("2. Layer 'Walls' Name is non-standard", Said(session));
            Assert.Contains("2 problems found, 0 ignored.", Said(session));

            string report = Path.Combine(_folder, "report.json");
            Run(session, "-CHECKSTANDARDS", "Report", "Json", report);
            Assert.Contains("\"recommended\":\"WALL\"", File.ReadAllText(report));
        }

        [Fact]
        public void TypedCheckStandards_FixesOneIgnoresOneAndFixesAllRecommended()
        {
            CadCommandSession session = Start();
            Run(session, "-CHECKSTANDARDS", "Fix", "2", "DOOR");
            Assert.False(session.Document.Database.LayerTable.Has("Walls"));
            Assert.Equal("DOOR", session.Document.Database.ModelSpace.First().Layer);

            Run(session, "-CHECKSTANDARDS", "All");
            Assert.Contains("1 problem fixed.", Said(session));
            Assert.Equal(7, session.Document.Database.LayerTable["WALL"].ColorIndex);

            Run(session, "U");
            Assert.Equal(30, session.Document.Database.LayerTable["WALL"].ColorIndex);
            Run(session, "-CHECKSTANDARDS", "Ignore", "1");
            Assert.Empty(CadDwsCheck.Check(session.Document).Problems);
            Assert.Equal(1, CadDwsCheck.Check(session.Document).Ignored);
        }

        [Fact]
        public void TheDialogCommands_WithNoWindow_NameTheTypedForms()
        {
            CadCommandSession session = Start();
            Run(session, "STANDARDS");
            Assert.Contains("-STANDARDS is its command line form", Said(session));
            Run(session, "CHECKSTANDARDS");
            Assert.Contains("-CHECKSTANDARDS is its command line form", Said(session));
        }

        [Fact]
        public void TheCheckDialogsRequest_FixesPassesAndIgnores_AndCountsThem()
        {
            CadCommandSession session = Start();
            var request = new CadCheckStandardsRequest(session.Document) { User = "drafter" };
            request.Start();
            Assert.Equal(2, request.Found);
            Assert.Equal("WALL", request.Problem.Name);
            request.Next(false);
            Assert.Equal("Walls", request.Problem.Name);
            request.Next(true);
            Assert.True(request.IsComplete);
            Assert.Equal(new[] { "WALL" }, request.Left);
            Assert.Equal(new[] { "Walls" }, request.IgnoredInCheck);

            request.FixAutomatically = true;
            request.Start();
            Assert.Equal(1, request.Found);
            Assert.Equal(new[] { "WALL" }, request.FixedAutomatically);
            Assert.True(request.IsComplete);
        }

        [Fact]
        public void TheConfigureDialogsRequest_ListsMovesAndGivesTheDrawingTheFiles()
        {
            CadCommandSession session = Start();
            var request = new CadStandardsConfigureRequest(session.Document);
            string other = Path.Combine(_folder, "other.dws");
            File.Copy(_standard, other);

            Assert.Equal(1, request.Add(new[] { other, _standard, "plan.dwg" }));
            Assert.Contains("not a standards file", request.Message);
            Assert.Equal(0, request.Move(1, -1));
            Assert.Equal(new[] { other, _standard }, request.Paths);
            Assert.True(request.Apply().Succeeded);
            Assert.Equal(request.Paths, CadDwsCheck.Files(session.Document).Select(f => f.Path));
            request.Remove(0);
            Assert.Single(request.Paths);
        }

        [Fact]
        public void TheWatch_TellsALayerMadeOrChangedAgainstTheStandard_NotWhatWasThereNorUndo()
        {
            CadCommandSession session = Start();
            using (var watch = new CadStandardsWatch(session.Document))
            {
                int told = 0;
                string last = null;
                watch.Violated += (s, e) =>
                {
                    told++;
                    last = e.Problems[0].Message;
                };
                Assert.True(watch.HasStandards);
                Assert.False(watch.HasViolation);

                Run(session, "-LAYER", "New", "Roof", Enter);
                Assert.Equal(1, told);
                Assert.Equal("Layer 'Roof' Name is non-standard", last);
                Assert.True(watch.HasViolation);

                Run(session, "-LAYER", "Color", "5", "DOOR", Enter);
                Assert.Equal(1, told);
                Run(session, "-LAYER", "New", "DOOR", Enter);
                Assert.Equal(2, told);
                Assert.Equal("Layer 'DOOR' Properties are non-standard", last);
                Run(session, "-LAYER", "Color", "4", "DOOR", Enter);
                Assert.Equal(3, told);

                Run(session, "U");
                Assert.Equal(3, told);
                watch.Acknowledge();
                Assert.False(watch.HasViolation);
            }
        }

        [Fact]
        public void TheWatch_OfADrawingWithNoStandards_SaysNothing()
        {
            CadCommandSession session = Start(associated: false);
            using (var watch = new CadStandardsWatch(session.Document))
            {
                watch.Violated += (s, e) => Assert.Fail("told");
                Run(session, "-LAYER", "New", "Roof", Enter);
                Assert.False(watch.HasStandards);
                Run(session, "-STANDARDS", "Add", _standard, Enter);
                Assert.True(watch.HasStandards);
                Assert.False(watch.HasViolation);
            }
        }
    }
}
