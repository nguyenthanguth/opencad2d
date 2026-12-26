using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The autosave copy of a drawing as it stood before the command that waits in it.</summary>
    public sealed class AutosaveBeforeCommandTests
    {
        private static DxfDatabase OneLine()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            db.SetHeader("$ORTHOMODE", new DxfTypedValue(70, "0"));
            return db;
        }

        private static string Ortho(DxfDatabase database) => database.GetHeader("$ORTHOMODE").First().Value.Trim();

        // behind.dxf with a LINE under way, one segment drawn after what `before` did, and shown.dxf shown.
        private static DxfDatabase AutosaveOfBehind(TestFolder folder, System.Action<MainViewModel> before)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("behind.dxf", OneLine())));
            before(model);
            model.Execute("LINE");
            model.Execute("0,7");
            model.Execute("10,7");
            Assert.True(model.Open(folder.Write("shown.dxf", OneLine())));
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            string copy = System.IO.Path.Combine(folder.FullPath, "behind.autosave.dxf");
            Assert.Contains(copy, model.Autosave());
            return CadDrawingFile.Open(copy);
        }

        [Fact]
        public void ItKeepsTheSettingsMadeBeforeTheCommand()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase copy = AutosaveOfBehind(folder, model =>
                {
                    model.Execute("ORTHOMODE");
                    model.Execute("1");
                    Assert.Equal("1", Ortho(model.Document.Database));
                });

                Assert.Equal("1", Ortho(copy));
                Assert.Single(copy.ModelSpace.OfType<DxfLine>());
            }
        }

        [Fact]
        public void AViewportVpmaxHasMaximized_IsWrittenAsItWasBefore()
        {
            using (var folder = new TestFolder())
            {
                double width = 0.0;
                DxfDatabase copy = AutosaveOfBehind(folder, model =>
                {
                    CadDocument document = model.Document;
                    document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
                    model.Execute("-VPORTS");
                    model.Execute("10,10");
                    model.Execute("110,70");
                    DxfViewport viewport = document
                        .CurrentSpace.Block.OfType<DxfViewport>()
                        .Single(v => !v.IsErased && v.Number > 1);
                    width = viewport.Width;
                    Assert.True(document.MaximizeViewport(viewport.Handle, new DisplayBox(0, 0, 1000, 600)).Succeeded);
                });

                DxfViewport written = copy
                    .Layouts.SelectMany(l => l.BlockTableRecord.OfType<DxfViewport>())
                    .Single(v => !v.IsErased && v.Width < 500 && System.Math.Abs(v.CenterPoint.X - 60) < 1);
                Assert.Equal(width, written.Width, 6);
            }
        }
    }
}
