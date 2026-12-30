using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The View tab's named view box lets go of a view picked through a viewport when the view is renamed or deleted, the
    /// layout is left or the drawing closed. No window is made.
    /// </summary>
    public sealed class NamedViewBoxReviewTests
    {
        private static MainViewModel Picked()
        {
            var db = new DxfDatabase("AC1032");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(400, 360, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(db, "plan.dxf"), "plan.dxf");
            model.SetCanvasSize(400, 300);
            Run(model, "-VIEW", "W", "North", "0,0", "100,80", "TILEMODE", "0", "MVIEW", "10,10", "200,150", "MSPACE");
            model.SelectedNamedView = "North";
            Assert.Equal("North", model.SelectedNamedView);
            return model;
        }

        private static void Run(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Execute(line);
            }

            Assert.False(model.IsCommandRunning, "Waits at: " + model.Prompt);
        }

        [Fact]
        public void AViewRenamedWhileItIsShown_IsListedUnderItsNewName()
        {
            MainViewModel model = Picked();

            Run(model, "-RENAME", "VI", "North", "Far north");

            Assert.Equal("Unsaved View", model.SelectedNamedView);
            Assert.Equal(new[] { "Unsaved View", "Far north" }, model.NamedViewItems);
        }

        [Fact]
        public void AViewDeletedWhileItIsShown_LeavesTheBox()
        {
            MainViewModel model = Picked();

            Run(model, "-VIEW", "D", "North");

            Assert.Equal("Unsaved View", model.SelectedNamedView);
            Assert.Equal(new[] { "Unsaved View" }, model.NamedViewItems);
        }

        [Fact]
        public void ALayoutLeft_AndTheDrawingClosed_LetTheViewGo()
        {
            MainViewModel model = Picked();

            Run(model, "TILEMODE", "1");
            Assert.Equal("Unsaved View", model.SelectedNamedView);
            Assert.Equal(new[] { "Unsaved View", "North" }, model.NamedViewItems);

            model.SelectedNamedView = "North";
            Run(model, "TILEMODE", "0");
            Assert.Equal("Unsaved View", model.SelectedNamedView);

            model.AskSaveChanges = _ => CadSaveChoice.DontSave;
            model.CloseAllDocuments();
            Assert.Equal("Unsaved View", model.SelectedNamedView);
            Assert.Equal(new[] { "Unsaved View" }, model.NamedViewItems);
        }
    }
}
