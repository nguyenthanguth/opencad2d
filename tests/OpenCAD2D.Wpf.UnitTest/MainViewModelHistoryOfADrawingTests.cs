using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The command line shows the history of the drawing shown, as each drawing of AutoCAD 2021 keeps its own.</summary>
    public sealed class MainViewModelHistoryOfADrawingTests
    {
        private static DxfDatabase Plan() => CadTemplate.CreateMetric();

        private static bool Wrote(MainViewModel model, string text) => model.History.Any(l => l.Contains(text));

        [Fact]
        public void EachDrawingShowsItsOwnLines()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                string a = folder.Write("a.dxf", Plan());
                string b = folder.Write("b.dxf", Plan());
                Assert.True(model.Open(a));
                model.Execute("ID");
                model.Execute("111,2");
                Assert.True(Wrote(model, "111.0000"));

                Assert.True(model.Open(b));
                Assert.False(Wrote(model, "111.0000"));
                model.Execute("ID");
                model.Execute("333,4");

                Assert.True(model.Open(a));
                Assert.True(Wrote(model, "111.0000"));
                Assert.False(Wrote(model, "333.0000"));
                Assert.Equal(model.Session.History.Last(), model.History.Last());

                Assert.True(model.Open(b));
                Assert.True(Wrote(model, "333.0000"));
                Assert.False(Wrote(model, "111.0000"));
            }
        }

        [Fact]
        public void ClosingADrawing_ShowsTheLinesOfTheOneThenShown()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                string a = folder.Write("a.dxf", Plan());
                Assert.True(model.Open(a));
                model.Execute("ID");
                model.Execute("111,2");
                Assert.True(model.Open(folder.Write("b.dxf", Plan())));
                model.Execute("ID");
                model.Execute("333,4");

                model.CloseDocument();

                Assert.True(Wrote(model, "111.0000"));
                Assert.False(Wrote(model, "333.0000"));
            }
        }
    }
}
