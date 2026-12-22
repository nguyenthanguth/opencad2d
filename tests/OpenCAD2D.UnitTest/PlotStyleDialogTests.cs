using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// PLOTSTYLE's dialog as the command asks the window for it and makes what its OK chose (no window here), when it asks the
    /// prompts of -PLOTSTYLE instead, and the answer Layer - Current Layer Off keeps in Global settings.
    /// </summary>
    public class PlotStyleDialogTests
    {
        /// <summary>A drawing of named plot styles whose model layout names monochrome.stb, with two lines.</summary>
        private static CadDocument Named(out DxfLine first, out DxfLine second)
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            second = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0));
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            CadDocument document = CadDocument.From(db, "named.dxf");
            CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = "monochrome.stb";
            return document;
        }

        private static CadDocument Named() => Named(out _, out _);

        /// <summary>A session whose window answers PLOTSTYLE by <paramref name="answer"/>.</summary>
        private static CadCommandSession Windowed(CadDocument document, Action<CadPlotStyleRequest> answer)
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (s, e) =>
            {
                if (e.Payload is CadPlotStyleRequest request)
                {
                    Assert.Equal("PLOTSTYLE", e.Name);
                    answer(request);
                    e.Handled = true;
                }
            };
            return session;
        }

        private static string Table(CadDocument document) => CadCurrentPlotStyle.TableName(document);

        private static string StyleOf(CadDocument document, DxfEntity entity) =>
            CadProperties.EntityPlotStyleText(document.Database, document.FindEntity(entity.Handle));

        [Fact]
        public void Ok_WithNothingSelected_ChangesTheTableAndCplotstyle_InOneUndoStep()
        {
            CadDocument document = Named();
            int asked = 0;
            CadCommandSession session = Windowed(document, request =>
            {
                asked++;
                Assert.Empty(request.Handles);
                Assert.Equal(CadDialogAction.Cancel, request.Action);
                request.StyleSheet = "";
                request.PlotStyle = "Normal";
                request.Action = CadDialogAction.Ok;
            });

            Run(session, "PLOTSTYLE");

            Assert.Equal(1, asked);
            Assert.False(session.IsRunning);
            Assert.Equal("", Table(document));
            Assert.Equal("Normal", CadCurrentPlotStyle.Text(document.Database));
            Assert.True(document.Undo());
            Assert.Equal("monochrome.stb", Table(document));
            Assert.Equal("ByLayer", CadCurrentPlotStyle.Text(document.Database));
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void Ok_WithObjectsSelected_ChangesTheirPlotStyleAndNotCplotstyle_InOneUndoStep()
        {
            CadDocument document = Named(out DxfLine first, out DxfLine second);
            CadCommandSession session = Windowed(document, request =>
            {
                Assert.Equal(
                    new[] { first.Handle, second.Handle }.OrderBy(h => h, StringComparer.OrdinalIgnoreCase),
                    request.Handles
                );
                request.PlotStyle = "Style 1";
                request.Action = CadDialogAction.Ok;
            });
            document.Selection.Set(new[] { first.Handle, second.Handle });

            Run(session, "PLOTSTYLE");

            Assert.Equal("Style 1", StyleOf(document, first));
            Assert.Equal("Style 1", StyleOf(document, second));
            Assert.Equal("ByLayer", CadCurrentPlotStyle.Text(document.Database));
            Assert.Equal(2, document.Selection.Count);
            Assert.True(document.Undo());
            Assert.Equal("ByLayer", StyleOf(document, first));
            Assert.Equal("ByLayer", StyleOf(document, second));
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void Ok_LeavesObjectsOfALockedLayer_AndCplotstyleWhereAllAreLocked()
        {
            CadDocument document = Named(out DxfLine first, out DxfLine second);
            document.Database.LayerTable["0"].IsLocked = true;
            CadCommandSession session = Windowed(document, request =>
            {
                request.PlotStyle = "Normal";
                request.Action = CadDialogAction.Ok;
            });
            document.Selection.Set(new[] { first.Handle, second.Handle });

            Run(session, "PLOTSTYLE");

            Assert.Equal("ByLayer", StyleOf(document, first));
            Assert.Equal("ByLayer", CadCurrentPlotStyle.Text(document.Database));
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void Cancel_ChangesNothing()
        {
            CadDocument document = Named();
            CadCommandSession session = Windowed(document, request =>
            {
                request.StyleSheet = "";
                request.PlotStyle = "Normal";
            });

            Run(session, "PLOTSTYLE");

            Assert.False(session.IsRunning);
            Assert.Equal("monochrome.stb", Table(document));
            Assert.Equal("ByLayer", CadCurrentPlotStyle.Text(document.Database));
            UndoSteps.AssertNoEdit(document);
        }

        [Theory]
        [InlineData("FILEDIA")]
        [InlineData("CMDDIA")]
        public void WithTheDialogsOff_PlotstyleAsksThePromptsOfMinusPlotstyle(string variable)
        {
            int asked = 0;
            CadCommandSession session = Windowed(Named(), _ => asked++);
            Run(session, variable, "0");

            Run(session, "PLOTSTYLE");

            Assert.Equal(0, asked);
            Assert.Equal("Enter an option [?/Current]:", session.PromptText);
        }

        [Fact]
        public void RunByARoutineOrAProgram_PlotstyleAsksThePromptsOfMinusPlotstyle()
        {
            int asked = 0;
            CadCommandSession lisp = Windowed(Named(), _ => asked++);
            lisp.Feed("(command \"PLOTSTYLE\")");
            Assert.Equal(0, asked);
            Assert.Equal("Enter an option [?/Current]:", lisp.PromptText);

            CadCommandSession program = Windowed(Named(), _ => asked++);
            program.FeedForProgram(() => program.Feed("PLOTSTYLE"));
            Assert.Equal(0, asked);
            Assert.Equal("Enter an option [?/Current]:", program.PromptText);
        }

        [Fact]
        public void InAColourDrawing_AndAsMinusPlotstyle_TheWindowIsNotAsked()
        {
            int asked = 0;
            CadCommandSession colour = Windowed(Blank(), _ => asked++);
            Run(colour, "PLOTSTYLE");
            Assert.False(colour.IsRunning);
            Assert.Contains("plot style table attached to your drawing.", colour.History);

            CadCommandSession named = Windowed(Named(), _ => asked++);
            Run(named, "-PLOTSTYLE");
            Assert.Equal("Enter an option [?/Current]:", named.PromptText);
            Assert.Equal(0, asked);
        }

        [Fact]
        public void TheCurrentLayerOffAnswer_IsAskUntilKept_AndIsSavedWithTheSettings()
        {
            Assert.Equal("Ask", new GlobalSettings().CurrentLayerOff);
            Assert.Throws<ArgumentException>(() => new GlobalSettings { CurrentLayerOff = "Cancel" });
            string path = Path.Combine(Path.GetTempPath(), "pd1-" + Guid.NewGuid().ToString("N") + ".json");

            try
            {
                new GlobalSettings { CurrentLayerOff = "no" }.Save(path);
                Assert.Equal("No", GlobalSettings.Load(path).CurrentLayerOff);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
