using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The view the window keeps of a space other than the one shown, which -PLOT of that space with the area Display takes
    /// (<see cref="CadCommandSession.ViewOfSpace"/>): the view of a space the window has shown, none for one it has not, and
    /// asking makes none.
    /// </summary>
    public class PlotOtherSpaceViewTests
    {
        [Fact]
        public void TheViewKeptOfASpace_IsGivenOnceItWasShown_AndAskingForOneNotShownMakesNone()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("sheets.dxf", CadTemplate.CreateMetric())));
                CadDocument document = model.Document;
                CadSpace layout = document.Spaces.First(s => !s.IsModel);

                Assert.NotNull(model.Session.ViewOfSpace(document.ModelSpace));
                Assert.Null(model.Session.ViewOfSpace(layout));
                Assert.Null(model.Session.ViewOfSpace(layout));

                model.SelectSpace(layout);

                Assert.NotNull(model.Session.ViewOfSpace(layout));
                Assert.Same(model.View, model.Session.ViewOfSpace(layout));
            }
        }
    }
}
