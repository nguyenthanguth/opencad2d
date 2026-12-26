using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>REVERT never drops a drawing it cannot open again, and keeps a drawing read-only as it was opened.</summary>
    public sealed class RevertReviewTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "revert-" + Guid.NewGuid().ToString("N"));

        public RevertReviewTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string Saved()
        {
            string path = Path.Combine(_folder, "a.dxf");
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            database.Save(path);
            return path;
        }

        [Fact]
        public void RevertOfAFileNoLongerThereKeepsTheDrawingAndItsChanges()
        {
            string path = Saved();
            var model = new MainViewModel();
            Assert.True(model.Open(path));
            model.Execute("LINE");
            model.Execute("0,5");
            model.Execute("10,5");
            model.Execute("");
            CadDocument document = model.Document;
            File.Delete(path);

            model.Execute("REVERT");

            Assert.Contains(model.Session.History, line => line.Contains("is not there"));
            Assert.False(model.RevertDocument());
            Assert.Same(document, model.Document);
            Assert.True(document.IsModified);
        }

        [Fact]
        public void RevertOfADrawingOpenedReadOnlyOpensItReadOnlyAgain()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(Saved(), true));
            Assert.True(model.Document.IsReadOnly);

            Assert.True(model.RevertDocument());

            Assert.True(model.Document.IsReadOnly);
        }
    }
}
