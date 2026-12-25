using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A close that does not go through leaves the command waiting in a drawing, and loses no change.</summary>
    public sealed class CloseKeepsTheWaitingCommandTests
    {
        private static DxfDatabase OneLine()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return db;
        }

        private static void DrawALine(MainViewModel model)
        {
            model.Execute("LINE");
            model.Execute("0,7");
            model.Execute("10,7");
        }

        [Fact]
        public void ACloseSaveOfAReadOnlyDrawing_LeavesItsCommandWaiting()
        {
            using (var folder = new TestFolder())
            {
                string path = folder.Write("locked.dxf", OneLine());
                var model = new MainViewModel();
                Assert.True(model.Open(path, true));
                DrawALine(model);
                CadCommandSession session = model.Session;
                model.AskSaveChanges = _ => CadSaveChoice.Save;

                Assert.False(model.CloseDocument(model.Document));

                Assert.True(session.IsRunning);
            }
        }

        [Fact]
        public void ACloseAllThatCannotSaveOne_LeavesTheCommandsOfTheDrawingsItDidNotSave()
        {
            using (var folder = new TestFolder())
            {
                string locked = folder.Write("a-locked.dxf", OneLine());
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("b-unchanged.dxf", OneLine())));
                model.Execute("LINE");
                model.Execute("0,7");
                CadCommandSession unchanged = model.Session;
                Assert.True(model.Open(locked, true));
                DrawALine(model);
                CadCommandSession refused = model.Session;
                model.AskSaveChanges = _ => CadSaveChoice.Save;

                Assert.False(model.CloseAllDocuments());

                Assert.True(refused.IsRunning);
                Assert.True(unchanged.IsRunning);
            }
        }

        [Fact]
        public void ACloseAll_AsksAboutADrawingTheRoutineChangesAsItIsEnded()
        {
            var model = new MainViewModel();
            CadDocument first = CadDocument.From(OneLine(), "first.dxf");
            CadDocument second = CadDocument.From(OneLine(), "second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);
            Assert.True(model.ShowDocument(first));
            model.Execute(
                "(progn (defun *error* (m) (entmake '((0 . \"CIRCLE\") (10 1.0 1.0 0.0) (40 . 1.0)))) (getpoint \"P: \"))"
            );
            Assert.True(model.Session.IsLispWaiting);
            Assert.False(first.IsModified);
            int questions = 0;
            model.AskSaveChanges = _ =>
            {
                questions++;
                return CadSaveChoice.Cancel;
            };
            model.AskSaveAll = _ => CadSaveChoice.Cancel;

            bool closed = model.CloseAllDocuments();

            Assert.Single(first.Database.ModelSpace.OfType<DxfCircle>());
            Assert.False(closed);
            Assert.Equal(1, questions);
        }
    }
}
