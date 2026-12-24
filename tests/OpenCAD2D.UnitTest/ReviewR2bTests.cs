using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Faults of the core draw and modify commands found in the second pass of the full review of 2026-11-28: ARRAYEDIT
    /// Replace on a polar array, a path array moved with its path, the MLSTYLE file of a bare name, SKETCH's spline
    /// tolerance, and POLYGON's typed radius in a turned UCS.
    /// </summary>
    public class ReviewR2bTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfBlockReference TheArray(CadDocument document) =>
            All<DxfBlockReference>(document.ModelSpace).Single();

        private static List<DxfCircle> Exploded(CadDocument document)
        {
            DxfBlockReference insert = TheArray(document);
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            return CadArrays.Explode(document, record, insert).Cast<DxfCircle>().ToList();
        }

        [Fact]
        public void ArrayEditReplaceOnAPolarArray_PutsTheReplacementWhereTheSourceWas()
        {
            var database = new DxfDatabase("AC1027");
            var source = new DxfCircle(new GeoPoint3(60, 0, 0), new GeoVector3(0, 0, 1), 5);
            var replacement = new DxfCircle(new GeoPoint3(200, 200, 0), new GeoVector3(0, 0, 1), 3);
            database.ModelSpace.AppendEntity(source);
            database.ModelSpace.AppendEntity(replacement);
            CadDocument document = CadDocument.From(database, "polar.dxf");
            Start(document, "ARRAYPOLAR", new[] { source.Handle }, Enter, P(0, 0), "AS", "Y", "X");
            string handle = TheArray(document).Handle;

            Start(
                document,
                "ARRAYEDIT",
                new[] { handle },
                "REP",
                new[] { replacement.Handle },
                Enter,
                P(200, 200),
                "S",
                "X"
            );

            List<DxfCircle> items = Exploded(document);
            Assert.Equal(6, items.Count);
            Assert.All(items, c => Assert.Equal(3.0, c.Radius, 9));
            Assert.All(items, c => Assert.Equal(60.0, Math.Sqrt(c.Center.X * c.Center.X + c.Center.Y * c.Center.Y), 6));
            Assert.Contains(items, c => Math.Abs(c.Center.X - 60) < 1E-6 && Math.Abs(c.Center.Y) < 1E-6);
            Assert.Contains(items, c => Math.Abs(c.Center.X - 30) < 1E-6 && Math.Abs(c.Center.Y - 51.961524) < 1E-4);
        }

        [Fact]
        public void APathArrayMovedWithItsPath_StaysAnArray_OnThePathWhereItIsNow()
        {
            var database = new DxfDatabase("AC1027");
            var source = new DxfCircle(new GeoPoint3(0, 5, 0), new GeoVector3(0, 0, 1), 2);
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(source);
            database.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(database, "path.dxf");
            Start(document, "ARRAYPATH", new[] { source.Handle }, Enter, P(50, 0), "AS", "Y", "I", "20", Enter, "X");
            string insert = TheArray(document).Handle;

            Start(document, "MOVE", new[] { insert, path.Handle }, Enter, P(0, 0), P(0, 50));

            Assert.NotNull(CadArrays.Find(document.Database, TheArray(document)));
            List<DxfCircle> items = Exploded(document);
            Assert.Equal(6, items.Count);
            Assert.Contains(items, c => Math.Abs(c.Center.X) < 1E-6 && Math.Abs(c.Center.Y - 55) < 1E-6);
            Assert.Contains(items, c => Math.Abs(c.Center.X - 100) < 1E-6 && Math.Abs(c.Center.Y - 55) < 1E-6);
        }

        [Fact]
        public void APathArrayMovedOnItsOwn_StaysAnArrayWithoutItsPath()
        {
            var database = new DxfDatabase("AC1027");
            var source = new DxfCircle(new GeoPoint3(0, 5, 0), new GeoVector3(0, 0, 1), 2);
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(source);
            database.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(database, "path.dxf");
            Start(document, "ARRAYPATH", new[] { source.Handle }, Enter, P(50, 0), "AS", "Y", "I", "20", Enter, "X");
            string insert = TheArray(document).Handle;

            Start(document, "MOVE", new[] { insert }, Enter, P(0, 0), P(0, 50));

            // As AutoCAD 2021 leaves it.
            CadArrays.Record record = CadArrays.Find(document.Database, TheArray(document));
            Assert.NotNull(record);
            Assert.Null(record.PathHandle);
        }

        [Fact]
        public void MlstyleSaveOfABareName_WritesBesideTheDrawing_AndLoadFindsItThere()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-mln-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument from = Blank();
                from.SaveAs(Path.Combine(folder, "from.dxf"));
                CadCommandSession saving = Start(from, "MLSTYLE", "Save", Enter, "walls");

                string file = Path.Combine(folder, "walls.mln");
                Assert.True(File.Exists(file));
                Assert.Contains("Multiline style STANDARD saved to " + file + ".", saving.History);

                CadDocument to = Blank();
                to.SaveAs(Path.Combine(folder, "to.dxf"));
                CadCommandSession loading = Start(to, "MLSTYLE", "Load", "walls", "?");
                Assert.Contains("  STANDARD", loading.History);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ASketchOfTypeSpline_TakesTheFitToleranceFromSktolerance()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SKETCH", "I", "1", "L", "0.8", "T", "S", P(0, 10));
            session.Feed(P(2, 11));
            session.Feed(P(4, 9));
            session.Feed(P(6, 10));
            Run(session, Enter, Esc);

            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.Equal(0.8, spline.FitTolerance, 9);
        }

        [Fact]
        public void PolygonWithATypedRadius_LaysItsBottomSideAlongTheUcsXAxis()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "UCS", "Z", "30");

            Run(session, "POLYGON", "4", P(0, 0), "I", "10");

            DxfPolyline square = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            GeoPoint2 first = square.GetPoint2dAt(1);
            GeoPoint2 second = square.GetPoint2dAt(2);
            Assert.Equal(Math.PI / 6.0, Math.Atan2(second.Y - first.Y, second.X - first.X), 9);
        }

        private static CadDocument PathArrayWithItsPath(out string insert, out string path)
        {
            var database = new DxfDatabase("AC1027");
            var source = new DxfCircle(new GeoPoint3(0, 5, 0), new GeoVector3(0, 0, 1), 2);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(source);
            database.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(database, "path.dxf");
            Start(document, "ARRAYPATH", new[] { source.Handle }, Enter, P(50, 0), "AS", "Y", "I", "20", Enter, "X");
            insert = TheArray(document).Handle;
            path = line.Handle;
            return document;
        }

        [Fact]
        public void APathArrayScaledWithItsPath_StaysTiedToIt()
        {
            CadDocument document = PathArrayWithItsPath(out string insert, out string path);

            Start(document, "SCALE", new[] { insert, path }, Enter, P(0, 0), "2");

            // As AutoCAD 2021 leaves it.
            CadArrays.Record record = CadArrays.Find(document.Database, TheArray(document));
            Assert.NotNull(record);
            Assert.Equal(path, record.PathHandle);
        }

        [Fact]
        public void APathArrayMirroredWithItsPath_StaysTiedToIt()
        {
            CadDocument document = PathArrayWithItsPath(out string insert, out string path);

            Start(document, "MIRROR", new[] { insert, path }, Enter, P(0, 0), P(0, 10), "Y");

            // As AutoCAD 2021 leaves it.
            CadArrays.Record record = CadArrays.Find(document.Database, TheArray(document));
            Assert.NotNull(record);
            Assert.Equal(Assert.Single(All<DxfLine>(document.ModelSpace)).Handle, record.PathHandle);
        }

        [Fact]
        public void APathArrayWhoseInsertWasAlreadyTurned_StaysAnArrayMovedWithItsPath_AndKeepsItsTurn()
        {
            CadDocument document = PathArrayWithItsPath(out string handle, out string path);
            document.ApplyEdit("turn", null, s =>
            {
                var now = (DxfBlockReference)s.Document.FindEntity(handle);
                now.Rotation = 0.5;
                CadArrays.Record record = CadArrays.Find(s.Database, now);
                CadAssocArray array = CadArrays.ReadArray(s.Document, record, out _);
                CadArrays.Rebuild(s.Document, record, array, now, array.SourceTurn());
            });
            Assert.Equal(0.5, ((DxfBlockReference)document.FindEntity(handle)).Rotation, 9);

            Start(document, "MOVE", new[] { handle, path }, Enter, P(0, 0), P(0, 50));

            var moved = (DxfBlockReference)document.FindEntity(handle);
            Assert.NotNull(CadArrays.Find(document.Database, moved));
            Assert.Equal(0.5, moved.Rotation, 9);
            Assert.Equal(0.0, moved.Position.Y, 9);
        }

        [Fact]
        public void TheFolderOfAMlineStyleFile_IsTheDrawings_ElseDocuments_ElseAFixedPlace_NeverTheWorkingFolder()
        {
            Assert.Equal(@"D:\plans", CadCommands.MlineStyleFolder(@"D:\plans", @"C:\Users\u\Documents"));
            Assert.Equal(@"C:\Users\u\Documents", CadCommands.MlineStyleFolder(null, @"C:\Users\u\Documents"));

            string fallback = CadCommands.MlineStyleFolder(null, string.Empty);

            Assert.True(Path.IsPathRooted(fallback));
            Assert.NotEqual(
                Path.GetFullPath(Directory.GetCurrentDirectory()),
                Path.GetFullPath(fallback),
                StringComparer.OrdinalIgnoreCase
            );
        }
    }
}
