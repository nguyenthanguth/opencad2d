using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A new drawing from a template that gives one handle to two objects has two handles.</summary>
    public sealed class HandleGivenTwiceTemplateTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "twice-" + Guid.NewGuid().ToString("N"));

        public HandleGivenTwiceTemplateTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        [Fact]
        public void ANewDrawingFromItIsGivenHandlesOfItsOwn()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var second = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            database.ModelSpace.AppendEntity(first);
            database.ModelSpace.AppendEntity(second);
            string path = Path.Combine(_folder, "twice.dxf");
            database.Save(path);
            string text = File.ReadAllText(path).Replace("\r", "");
            File.WriteAllText(path, text.Replace("\n  5\n" + second.Handle + "\n", "\n  5\n" + first.Handle + "\n"));
            var model = new MainViewModel();

            CadDocument document = model.NewDrawingFrom(path);

            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfLine>().Select(l => l.Handle).Distinct().Count());
            Assert.Contains(model.History, line => line.Contains(first.Handle));
        }
    }
}
