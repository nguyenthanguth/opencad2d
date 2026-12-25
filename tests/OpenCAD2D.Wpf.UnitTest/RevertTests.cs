using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>REVERT, the Express Tools command: the drawing's file opened again, the changes dropped.</summary>
    public sealed class RevertTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "revert-" + Guid.NewGuid().ToString("N"));

        public RevertTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private MainViewModel Opened(out int[] reverts)
        {
            string path = Path.Combine(_folder, "a.dxf");
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            database.Save(path);
            var model = new MainViewModel();
            Assert.True(model.Open(path));
            var asked = new int[1];
            model.RevertRequested += (s, e) => asked[0]++;
            reverts = asked;
            return model;
        }

        private static int Lines(MainViewModel model) => model.Document.ModelSpace.Block.OfType<DxfLine>().Count();

        [Fact]
        public void RevertAsksAboutChangesThenReopensTheFile()
        {
            MainViewModel model = Opened(out int[] reverts);
            model.Execute("LINE");
            model.Execute("0,5");
            model.Execute("10,5");
            model.Execute("");
            Assert.Equal(2, Lines(model));

            model.Execute("REVERT");
            model.Execute("No");
            Assert.Equal(0, reverts[0]);
            model.Execute("REVERT");
            model.Execute("Yes");
            Assert.Equal(1, reverts[0]);
            Assert.True(model.RevertDocument());

            Assert.Equal(1, Lines(model));
            Assert.False(model.Document.IsModified);
        }

        [Fact]
        public void RevertOfADrawingNeverSavedSaysSo()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "new.dxf"));

            model.Execute("REVERT");

            Assert.Contains(model.Session.History, line => line.Contains("never been saved"));
        }
    }
}
