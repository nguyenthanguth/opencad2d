using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>REVERT of a file that is there but cannot be read keeps the drawing and its changes.</summary>
    public sealed class RevertDamagedTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "revert-" + Guid.NewGuid().ToString("N"));

        public RevertDamagedTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        [Theory]
        [InlineData("not a drawing at all")]
        [InlineData("  0\nSECTION\n  2\nENTITIES\n  0\nLINE\n 10\nabc\n")]
        public void RevertOfADamagedFileKeepsTheDrawingAndItsChanges(string damage)
        {
            string path = Path.Combine(_folder, "a.dxf");
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            database.Save(path);
            var model = new MainViewModel();
            Assert.True(model.Open(path));
            model.Execute("LINE");
            model.Execute("0,5");
            model.Execute("10,5");
            model.Execute("");
            CadDocument document = model.Document;
            File.WriteAllText(path, damage);

            Assert.False(model.RevertDocument());

            Assert.Same(document, model.Document);
            Assert.True(document.IsModified);
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfLine>().Count());
        }
    }
}
