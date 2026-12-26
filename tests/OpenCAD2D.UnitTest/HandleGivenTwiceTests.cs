using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A DXF that gives one handle to two objects opens with two handles, and says so.</summary>
    public sealed class HandleGivenTwiceTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "twice-" + Guid.NewGuid().ToString("N"));

        public HandleGivenTwiceTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // A drawing of two lines, the second given the handle of the first.
        private string Twice(out string handle)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var second = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            database.ModelSpace.AppendEntity(first);
            database.ModelSpace.AppendEntity(second);
            string path = Path.Combine(_folder, "twice.dxf");
            database.Save(path);
            string text = File.ReadAllText(path).Replace("\r", "");
            string twice = "\n  5\n" + second.Handle + "\n";
            Assert.Contains(twice, text);
            File.WriteAllText(path, text.Replace(twice, "\n  5\n" + first.Handle + "\n"));

            handle = first.Handle;
            return path;
        }

        private static string[] Handles(CadDocument document) =>
            All<DxfLine>(document.ModelSpace)
                .Select(l => l.Handle)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        [Fact]
        public void TheSecondOfAHandleGetsOneOfItsOwn_AndItIsSaid()
        {
            string path = Twice(out string handle);

            CadDocument document = CadDocument.Open(path);

            Assert.Equal(2, Handles(document).Length);
            Assert.Contains(document.ReadLosses, line => line.Contains(handle));
            Assert.Null(document.NextUndo);
            Assert.False(document.IsModified);
        }

        [Fact]
        public void HandentFindsEachOfTheTwo()
        {
            string path = Twice(out string handle);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            string other = Handles(document).Single(h => !string.Equals(h, handle, StringComparison.OrdinalIgnoreCase));

            Assert.Equal(
                "0.0",
                LispEntityTests.Value(session, "(cadr (cdr (assoc 10 (entget (handent \"" + handle + "\")))))").Trim()
            );
            Assert.Equal(
                "5.0",
                LispEntityTests.Value(session, "(cadr (cdr (assoc 10 (entget (handent \"" + other + "\")))))").Trim()
            );
        }

        [Fact]
        public void AStreamAndRecoverGiveTwoHandlesToo()
        {
            string path = Twice(out string handle);

            using (FileStream stream = File.OpenRead(path))
            {
                CadDocument streamed = CadDocument.Open(stream, "twice.dxf");
                Assert.Equal(2, Handles(streamed).Length);
                Assert.Contains(streamed.ReadLosses, line => line.Contains(handle));
            }

            CadDocument recovered = CadRecovery.Open(path, out _);
            Assert.Equal(2, Handles(recovered).Length);
        }

        [Fact]
        public void AnExternalReferenceToSuchAFileDrawsBothLines()
        {
            string path = Twice(out _);
            CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dxf"));

            Run(Session(host), "-XREF", "A", path, P(0, 0), "1", "1", "0");

            DisplayItem2[] items = host.GetDisplay(host.ModelSpace).Items.ToArray();
            double[] heights = items.OfType<DisplayPolyline2>().Select(line => line.Xy[1]).Distinct().ToArray();
            Assert.Equal(new[] { 0.0, 5.0 }, heights.OrderBy(y => y).ToArray());
        }
    }
}
