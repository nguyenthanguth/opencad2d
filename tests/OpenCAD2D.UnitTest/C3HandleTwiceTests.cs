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

        [Fact]
        public void TheSecondOfAHandleGetsOneOfItsOwn_AndItIsSaid()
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

            CadDocument document = CadDocument.Open(path);

            string[] handles = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();
            Assert.Equal(2, handles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Contains(document.ReadLosses, line => line.Contains(first.Handle));
            Assert.Null(document.NextUndo);
        }
    }
}
