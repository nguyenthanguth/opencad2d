using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A drawing closed and opened again, or reloaded, starts a history of its own; what was said while no drawing was
    /// shown stays above the lines of the drawing then shown.
    /// </summary>
    public sealed class MainViewModelHistoryReopenedTests
    {
        private static DxfDatabase Plan() => CadTemplate.CreateMetric();

        private static bool Wrote(MainViewModel model, string text) => model.History.Any(l => l.Contains(text));

        private static void Id(MainViewModel model, string point)
        {
            model.Execute("ID");
            model.Execute(point);
        }

        [Fact]
        public void TheOnlyDrawingClosedAndOpenedAgain_DoesNotShowItsOldLines()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                string a = folder.Write("a.dxf", Plan());
                Assert.True(model.Open(a));
                Id(model, "111,2");
                model.CloseDocument();

                Assert.True(model.Open(a));

                Assert.False(Wrote(model, "111.0000"));
                Id(model, "333,4");
                Assert.True(Wrote(model, "333.0000"));
            }
        }

        [Fact]
        public void AReloadedDrawing_DoesNotShowTheLinesOfTheOneItReplaces()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                string a = folder.Write("a.dxf", Plan());
                Assert.True(model.Open(a));
                Id(model, "111,2");

                Assert.True(model.Reload(a, discardChanges: true));

                Assert.False(Wrote(model, "111.0000"));
                Id(model, "333,4");
                Assert.True(Wrote(model, "333.0000"));
            }
        }

        [Fact]
        public void WhatWasSaidBeforeADrawingWasShown_IsStillAboveItsLinesAfterASwitchBack()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                model.Say("said before any drawing");
                string a = folder.Write("a.dxf", Plan());
                Assert.True(model.Open(a));
                Id(model, "111,2");
                Assert.True(model.Open(folder.Write("b.dxf", Plan())));
                Assert.False(Wrote(model, "said before any drawing"));

                Assert.True(model.Open(a));

                Assert.Equal("said before any drawing", model.History[0]);
                Assert.True(Wrote(model, "111.0000"));
            }
        }
    }
}
