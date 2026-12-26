using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A command under way in a drawing while another is shown: it waits, and goes on when its drawing is shown again, as
    /// AutoCAD keeps each drawing's command.
    /// </summary>
    public sealed class MainViewModelSwitchingDrawingsTests
    {
        private static CadDocument DrawingWithLine(string title)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return CadDocument.From(db, title);
        }

        private static (MainViewModel Model, CadDocument First, CadDocument Second) TwoDrawings()
        {
            var model = new MainViewModel();
            CadDocument first = DrawingWithLine("first.dxf");
            CadDocument second = DrawingWithLine("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);
            Assert.True(model.ShowDocument(first));
            return (model, first, second);
        }

        private static int Lines(CadDocument document) => document.Database.ModelSpace.OfType<DxfLine>().Count();

        [Fact]
        public void ALineBegunInOneDrawing_WaitsWhileAnotherIsShown_AndIsFinishedThere()
        {
            (MainViewModel model, CadDocument first, CadDocument second) = TwoDrawings();
            model.Execute("LINE");
            model.Execute("0,5");
            CadCommandSession session = model.Session;
            string asked = model.Prompt;

            Assert.True(model.ShowDocument(second));

            Assert.True(session.IsRunning);
            Assert.False(model.IsCommandRunning);
            Assert.Equal(string.Empty, model.Prompt);

            // The other drawing is worked in meanwhile.
            model.Execute("LINE");
            model.Execute("0,7");
            model.Execute("10,7");
            model.Enter();
            Assert.Equal(2, Lines(second));
            Assert.Equal(1, Lines(first));

            Assert.True(model.ShowDocument(first));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(asked, model.Prompt);
            model.Execute("10,5");
            model.Enter();

            Assert.Equal(2, Lines(first));
            Assert.Equal(2, Lines(second));
            Assert.False(first.IsInGroup);
            Assert.True(first.Undo());
            Assert.Equal(1, Lines(first));
            Assert.True(first.Redo());
            Assert.Equal(2, Lines(first));
        }

        [Fact]
        public void ARoutineAskingForAPoint_WaitsWhileAnotherDrawingIsShown()
        {
            (MainViewModel model, CadDocument first, CadDocument second) = TwoDrawings();
            model.Execute("(setq p (getpoint \"\\nWhere: \"))");
            CadCommandSession session = model.Session;
            Assert.True(session.IsLispWaiting);

            Assert.True(model.ShowDocument(second));
            Assert.True(session.IsLispWaiting);

            Assert.True(model.ShowDocument(first));
            model.Execute("3,4");
            Assert.False(session.IsLispWaiting);
            model.Execute("!p");
            Assert.Contains(session.History, line => line.Contains("(3.0 4.0 0.0)"));
        }

        [Fact]
        public void TheAngleHeldForAPoint_IsNotCarriedToAnotherDrawing_AndComesBackWithItsOwn()
        {
            (MainViewModel model, CadDocument first, CadDocument second) = TwoDrawings();
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("<30");
            double? held = model.Snap.AngleOverride;
            Assert.NotNull(held);

            Assert.True(model.ShowDocument(second));
            Assert.Null(model.Snap.AngleOverride);
            Assert.Null(model.Snap.LastSegment);

            Assert.True(model.ShowDocument(first));
            Assert.Equal(held, model.Snap.AngleOverride);
            model.Escape();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("AC1024")]
        public void AProgramsSaveOfADrawingNotShown_LeavesTheUsersCommandAndTheViewAsTheyWere(string saveAs)
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("behind.dxf", DrawingWithLine("behind.dxf").Database)));
                CadDocument behind = model.Document;
                model.Execute("LINE");
                model.Execute("0,7");
                model.Execute("10,7");
                model.Enter();
                Assert.True(model.Open(folder.Write("shown.dxf", DrawingWithLine("shown.dxf").Database)));
                CadDocument shown = model.Document;
                model.Execute("LINE");
                model.Execute("0,5");
                CadCommandSession session = model.Session;
                string asked = model.Prompt;

                if (saveAs == null)
                {
                    model.SaveForRemote(behind);
                }
                else
                {
                    model.SaveAsForRemote(behind, System.IO.Path.Combine(folder.FullPath, "other.dxf"), saveAs);
                }

                Assert.Same(shown, model.Document);
                Assert.True(session.IsRunning);
                Assert.Equal(asked, model.Prompt);
                Assert.False(behind.IsModified);
                Assert.Equal(2, CadDrawingFile.Open(behind.FileName).ModelSpace.OfType<DxfLine>().Count());
                Assert.Contains(model.SessionOfDocument(behind).History, line => line.StartsWith("Saved "));
                model.Escape();
            }
        }

        [Fact]
        public void ASnapTypedForOnePoint_IsKeptWhileAnotherDrawingIsShown()
        {
            (MainViewModel model, CadDocument first, CadDocument second) = TwoDrawings();
            model.Execute("LINE");
            model.Execute("END");
            Assert.Equal(CadSnapModes.Endpoint, model.Snap.Override);

            Assert.True(model.ShowDocument(second));
            Assert.Null(model.Snap.Override);

            Assert.True(model.ShowDocument(first));
            Assert.Equal(CadSnapModes.Endpoint, model.Snap.Override);
            Assert.Equal(CadSnapModes.Endpoint, model.Session.SnapOverride);

            // The point typed is taken to the end of the line near it, and the override ends with it.
            model.Execute("9.9,0.1");
            Assert.Null(model.Snap.Override);
            model.Execute("10,5");
            model.Enter();
            DxfLine drawn = first.Database.ModelSpace.OfType<DxfLine>().Last();
            Assert.Equal(10, drawn.StartPoint.X, 9);
            Assert.Equal(0, drawn.StartPoint.Y, 9);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACloseCancelled_LeavesTheCommandWaiting(bool all)
        {
            (MainViewModel model, CadDocument first, CadDocument second) = TwoDrawings();
            model.Execute("LINE");
            model.Execute("0,5");
            model.Execute("10,5");
            CadCommandSession session = model.Session;
            string asked = model.Prompt;
            Assert.True(model.ShowDocument(second));
            model.Execute("LINE");
            model.Execute("0,7");
            model.Execute("10,7");
            model.Enter();
            int questions = 0;
            model.AskSaveChanges = _ =>
            {
                questions++;
                return CadSaveChoice.Cancel;
            };
            model.AskSaveAll = _ =>
            {
                questions++;
                return CadSaveChoice.Cancel;
            };

            Assert.False(all ? model.CloseAllDocuments() : model.CloseDocument(first));

            Assert.Equal(1, questions);
            Assert.True(session.IsRunning);
            Assert.True(model.ShowDocument(first));
            Assert.Equal(asked, model.Prompt);
            model.Execute("10,9");
            model.Enter();
            Assert.Equal(3, Lines(first));
        }

        [Fact]
        public void TheAutosaveOfADrawingNotShownWhoseCommandWaits_IsOfTheDrawingBeforeTheCommand()
        {
            using (var folder = new TestFolder())
            {
                (MainViewModel model, CadDocument behind) = BehindWithALineUnderWay(
                    folder,
                    out CadCommandSession session
                );
                model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
                string copy = System.IO.Path.Combine(folder.FullPath, "behind.autosave.dxf");

                Assert.Contains(copy, model.Autosave());

                // The line of the file, not the segment of the LINE that waits.
                Assert.Single(CadDrawingFile.Open(copy).ModelSpace.OfType<DxfLine>());
                Assert.Equal(2, Lines(behind));
                Assert.True(session.IsRunning);
                Assert.True(behind.IsInGroup);

                Assert.True(model.ShowDocument(behind));
                model.Execute("10,9");
                model.Enter();
                Assert.Contains(copy, model.Autosave());
                Assert.Equal(3, CadDrawingFile.Open(copy).ModelSpace.OfType<DxfLine>().Count());
                Assert.True(behind.Undo());
                Assert.Equal(1, Lines(behind));
            }
        }

        // behind.dxf of one line, a LINE under way in it with one segment drawn, and shown.dxf shown.
        private static (MainViewModel Model, CadDocument Behind) BehindWithALineUnderWay(
            TestFolder folder,
            out CadCommandSession session
        )
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("behind.dxf", DrawingWithLine("behind.dxf").Database)));
            CadDocument behind = model.Document;
            model.Execute("LINE");
            model.Execute("0,7");
            model.Execute("10,7");
            session = model.Session;
            Assert.True(model.Open(folder.Write("shown.dxf", DrawingWithLine("shown.dxf").Database)));
            return (model, behind);
        }

        [Fact]
        public void ADrawingClosedWhileItsCommandWaits_EndsTheCommand()
        {
            (MainViewModel model, CadDocument first, CadDocument second) = TwoDrawings();
            model.Execute("LINE");
            model.Execute("0,5");
            CadCommandSession session = model.Session;
            Assert.True(model.ShowDocument(second));

            Assert.True(model.CloseDocument(first));

            Assert.False(session.IsRunning);
            Assert.False(first.IsInGroup);
            Assert.Same(second, model.Document);
        }
    }
}
