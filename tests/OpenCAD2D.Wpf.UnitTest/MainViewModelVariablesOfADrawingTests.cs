using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The variables a drawing keeps, got and set by a program on a drawing that is not shown, as Remote and MCP do: they are
    /// that drawing's, and the drawing shown is left as it was, as AutoCAD's <c>Document</c> keeps its own.
    /// </summary>
    public sealed class MainViewModelVariablesOfADrawingTests
    {
        private static CadDocument DrawingWithLine(string title)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return CadDocument.From(db, title);
        }

        private static (MainViewModel Model, CadDocument Aside, CadDocument Shown) TwoDrawings()
        {
            var model = new MainViewModel();
            CadDocument aside = DrawingWithLine("aside.dxf");
            CadDocument shown = DrawingWithLine("shown.dxf");
            model.OpenDocument(aside);
            model.OpenDocument(shown);
            return (model, aside, shown);
        }

        private static CadEditor Editor(MainViewModel model, CadDocument document) =>
            new CadEditor(model.SessionOfDocument(document));

        private static bool On(MainViewModel model, string name)
        {
            foreach (StatusToggleViewModel toggle in model.Toggles)
            {
                if (toggle.Name == name)
                {
                    return toggle.IsOn;
                }
            }

            return false;
        }

        [Theory]
        [InlineData("ORTHOMODE", 1)]
        [InlineData("SNAPMODE", 1)]
        [InlineData("GRIDMODE", 1)]
        [InlineData("GRIDMAJOR", 7)]
        [InlineData("SNAPSTYL", 1)]
        [InlineData("GRIDDISPLAY", 5)]
        [InlineData("LWDISPLAY", 0)]
        [InlineData("SNAPISOPAIR", 2)]
        public void AWholeNumberSetOnADrawingNotShown_IsThatDrawingsAlone(string name, object value)
        {
            (MainViewModel model, CadDocument aside, CadDocument shown) = TwoDrawings();
            object before = Editor(model, shown).GetVariable(name);
            object asideBefore = Editor(model, aside).GetVariable(name);
            string[] toggles = { "ORTHO", "SNAP", "GRID", "LWT" };
            bool[] on = System.Array.ConvertAll(toggles, t => On(model, t));

            Editor(model, aside).SetVariable(name, value);

            Assert.NotEqual(asideBefore, Editor(model, aside).GetVariable(name));
            Assert.Equal(before, Editor(model, shown).GetVariable(name));
            Assert.Equal(on, System.Array.ConvertAll(toggles, t => On(model, t)));
            Assert.Same(shown, model.Document);
            Assert.False(shown.IsModified);
            Assert.False(shown.HasStepsToUndo);
            Assert.True(aside.HasStepsToUndo);

            // Shown, the drawing has what was set; undone, what it had.
            object set = Editor(model, aside).GetVariable(name);
            Assert.True(model.ShowDocument(aside));
            Assert.Equal(set, Editor(model, aside).GetVariable(name));
            Assert.True(aside.Undo());
            Assert.Equal(asideBefore, Editor(model, aside).GetVariable(name));
            Assert.True(aside.Redo());
            Assert.Equal(set, Editor(model, aside).GetVariable(name));
        }

        [Theory]
        [InlineData("SNAPUNIT")]
        [InlineData("GRIDUNIT")]
        [InlineData("SNAPBASE")]
        public void APointSetOnADrawingNotShown_IsWrittenIntoItsActiveViewport(string name)
        {
            (MainViewModel model, CadDocument aside, CadDocument shown) = TwoDrawings();
            double gridX = model.Snap.GridX;
            double spacing = model.GridSpacingX;

            Editor(model, aside).SetVariable(name, new[] { 3.0, 4.0 });

            Assert.Equal(new[] { 3.0, 4.0 }, (double[])Editor(model, aside).GetVariable(name));
            DxfViewportTableRecord active = aside.Database.ViewportTable["*Active"];
            GeoPoint2 written =
                name == "SNAPUNIT" ? new GeoPoint2(active.SnapIncrements.X, active.SnapIncrements.Y)
                : name == "GRIDUNIT" ? new GeoPoint2(active.GridIncrements.X, active.GridIncrements.Y)
                : active.SnapBase;
            Assert.Equal(3.0, written.X);
            Assert.Equal(4.0, written.Y);
            Assert.Equal(gridX, model.Snap.GridX);
            Assert.Equal(spacing, model.GridSpacingX);
            Assert.Equal(GeoPoint2.Origin, model.SnapBase);
            Assert.False(shown.IsModified);
        }

        [Fact]
        public void SnapAngleSetOnADrawingNotShown_LeavesTheCanvasAsItWas()
        {
            (MainViewModel model, CadDocument aside, CadDocument shown) = TwoDrawings();

            Editor(model, aside).SetVariable("SNAPANG", 0.5);

            Assert.Equal(0.5, (double)Editor(model, aside).GetVariable("SNAPANG"), 12);
            Assert.Equal(0.0, (double)Editor(model, shown).GetVariable("SNAPANG"), 12);
            Assert.Equal(0.0, model.SnapAngle);
            Assert.Equal(0.0, model.Snap.SnapAngle);
        }

        [Fact]
        public void OrthomodeOfTheDrawingShown_IsNotReadForOneNotShown()
        {
            (MainViewModel model, CadDocument aside, CadDocument shown) = TwoDrawings();

            Editor(model, shown).SetVariable("ORTHOMODE", 1);
            Editor(model, shown).SetVariable("SNAPUNIT", new[] { 2.0, 2.0 });

            Assert.Equal(0, Editor(model, aside).GetVariable("ORTHOMODE"));
            Assert.Equal(new[] { 10.0, 10.0 }, (double[])Editor(model, aside).GetVariable("SNAPUNIT"));
            Assert.True(On(model, "ORTHO"));
        }

        /// <summary>
        /// A drawing with no $LWDISPLAY is shown with the window's lineweights, on as a settings file starts: LWDISPLAY set to
        /// what is shown is written all the same, since AutoCAD 2021 reads a file without it as 0.
        /// </summary>
        [Theory]
        [InlineData(".dxf", true)]
        [InlineData(".dwg", true)]
        [InlineData(".dxf", false)]
        public void LwdisplaySetToWhatTheWindowShows_IsSavedWithTheDrawing(string extension, bool typed)
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                model.OpenDocument(DrawingWithLine("lw.dxf"));
                Assert.Null(model.Document.Database.GetHeader("$LWDISPLAY"));
                Assert.True(model.ShowLineWeights);

                if (typed)
                {
                    model.Execute("LWDISPLAY");
                    model.Execute("1");
                }
                else
                {
                    new CadEditor(model.Session).SetVariable("LWDISPLAY", 1);
                }

                Assert.True(model.Document.IsModified);
                string path = System.IO.Path.Combine(folder.FullPath, "lw" + extension);
                Assert.True(model.SaveAs(path));
                DxfDatabase read = CadDrawingFile.Open(path);
                Assert.NotNull(read.GetHeader("$LWDISPLAY"));
                Assert.True(read.LineWeightDisplay);

                // The drawing holds it now: set again to the same value, nothing changes.
                Editor(model, model.Document).SetVariable("LWDISPLAY", 1);
                Assert.False(model.Document.IsModified);
            }
        }

        /// <summary>
        /// XCLIPFRAME set to what is shown is written too: AutoCAD 2021 reads a file with no $XCLIPFRAME as 2, where 1 is shown.
        /// </summary>
        [Theory]
        [InlineData(".dxf", true)]
        [InlineData(".dwg", false)]
        public void XclipframeSetToWhatIsShown_IsSavedWithADrawingThatSaidNothingOfIt(string extension, bool typed)
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                model.OpenDocument(DrawingWithLine("frames.dxf"));
                Assert.Null(model.Document.Database.GetHeader("$XCLIPFRAME"));
                Assert.Equal(1, Editor(model, model.Document).GetVariable("XCLIPFRAME"));

                if (typed)
                {
                    model.Execute("XCLIPFRAME");
                    model.Execute("1");
                }
                else
                {
                    Editor(model, model.Document).SetVariable("XCLIPFRAME", 1);
                }

                string path = System.IO.Path.Combine(folder.FullPath, "frames" + extension);
                Assert.True(model.SaveAs(path));
                DxfDatabase read = CadDrawingFile.Open(path);
                Assert.NotNull(read.GetHeader("$XCLIPFRAME"));
                Assert.Equal(1, read.XclipFrame);
            }
        }

        [Fact]
        public void AVariableTypedByLispInADrawingNotShown_GoesToIt()
        {
            (MainViewModel model, CadDocument aside, CadDocument shown) = TwoDrawings();

            model.SessionOfDocument(aside).FeedTyped("(setvar \"ORTHOMODE\" 1)");

            Assert.True(aside.Database.Orthomode);
            Assert.False(shown.Database.Orthomode);
            Assert.False(On(model, "ORTHO"));
        }
    }
}
