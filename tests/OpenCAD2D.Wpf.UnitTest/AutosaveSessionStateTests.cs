using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the window holds beside the drawing and writes at a save is in the autosave copy too: the UCS, the snap and grid of
    /// a viewport, the objects ISOLATEOBJECTS hid shown.
    /// </summary>
    public sealed class AutosaveSessionStateTests
    {
        private static DxfDatabase OneLine()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return db;
        }

        // behind.dxf after `before`, with a LINE under way and shown.dxf shown where `waiting` is true.
        private static DxfDatabase Autosaved(TestFolder folder, bool waiting, System.Action<MainViewModel> before)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("behind.dxf", OneLine())));
            before(model);

            if (waiting)
            {
                model.Execute("LINE");
                model.Execute("0,7");
                model.Execute("10,7");
                Assert.True(model.Open(folder.Write("shown.dxf", OneLine())));
            }

            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            string copy = System.IO.Path.Combine(folder.FullPath, "behind.autosave.dxf");
            Assert.Contains(copy, model.Autosave());
            return CadDrawingFile.Open(copy);
        }

        private static void MoveUcs(MainViewModel model)
        {
            model.Execute("UCS");
            model.Execute("5,6,0");
            model.Execute("");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheCopyHasTheUcsSetSinceTheLastSave(bool waiting)
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase copy = Autosaved(folder, waiting, MoveUcs);

                Assert.Equal(5.0, copy.Ucsorg.X, 6);
                Assert.Equal(6.0, copy.Ucsorg.Y, 6);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheCopyHasTheSnapAndGridAViewportWasGiven(bool waiting)
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase copy = Autosaved(folder, waiting, model =>
                {
                    CadDocument document = model.Document;
                    document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
                    model.Execute("-VPORTS");
                    model.Execute("10,10");
                    model.Execute("110,70");
                    model.Execute("MSPACE");
                    model.Execute("SNAPUNIT");
                    model.Execute("3,4");
                });

                DxfViewport written = copy
                    .Layouts.SelectMany(l => l.BlockTableRecord.OfType<DxfViewport>())
                    .Single(v => !v.IsErased && v.Width < 500 && System.Math.Abs(v.CenterPoint.X - 60) < 1);
                Assert.Equal(3.0, written.SnapIncrement.X, 6);
                Assert.Equal(4.0, written.SnapIncrement.Y, 6);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheCopyShowsWhatHideObjectsHid(bool waiting)
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase copy = Autosaved(folder, waiting, model =>
                {
                    model.Execute("HIDEOBJECTS");
                    model.Execute("ALL");
                    model.Execute("");
                    Assert.False(model.Document.Database.ModelSpace.OfType<DxfLine>().Single().Visible);
                });

                Assert.True(copy.ModelSpace.OfType<DxfLine>().First().Visible);
            }
        }
    }
}
