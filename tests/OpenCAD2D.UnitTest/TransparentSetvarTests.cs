using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// SETVAR run inside another command as AutoCAD 2021 runs 'SETVAR, and the Recent Input the prompts keep: points and
    /// numbers typed written in the drawing's units, and none at Select objects.
    /// </summary>
    public class TransparentSetvarTests
    {
        [Fact]
        public void SetvarTypedAtLinesNextPoint_SetsTheVariable_AndTheLineGoesOn()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            int lines = All<DxfLine>(document.ModelSpace).Count();

            Run(session, "LINE", "0,300", "'SETVAR");

            Assert.True(session.IsTransparent);
            Assert.Equal("SETVAR", session.Current.Name);
            Assert.StartsWith(">>Enter variable name or [?]", session.PromptText);

            Run(session, "LTSCALE", "2");

            Assert.Equal(2.0, document.Database.Ltscale, 9);
            Assert.False(session.IsTransparent);
            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal("Resuming LINE command.", session.History.Last());
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);

            Run(session, "100,300", Enter);

            Assert.Equal(lines + 1, All<DxfLine>(document.ModelSpace).Count());
        }

        [Fact]
        public void PointsTypedInDecimalUnits_AreKeptToTheDrawingsPlaces_AsTheDrawingWritesThem()
        {
            CadDocument document = Plan();
            document.Database.Luprec = 2;
            CadCommandSession session = Session(document);

            Run(session, "LINE", "0,300", "100.456,300", "@0,50");

            Assert.Equal(new[] { "100.46,350.00", "100.46,300.00", "0.00,300.00" }, session.RecentInput);
        }

        [Fact]
        public void SelectionSetsAnswered_AreNotOfferedAgainAtSelectObjects_AsAutoCad2021DoesNot()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            string[] handles = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(session, "MOVE");
            Assert.Empty(session.RecentInput);
            Run(session, (object)new[] { handles[0] }, Enter, Esc);
            Run(session, "MOVE", (object)new[] { handles[0], handles[1] }, Esc);
            Run(session, "COPY");

            Assert.StartsWith("Select objects", session.PromptText);
            Assert.Empty(session.RecentInput);
            Assert.False(session.FeedRecentInput(0));
        }

        [Fact]
        public void TransparentPickaddBeforeLinesFirstSegment_UndoesLineAndPickaddInOneU()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.Equal(1, document.PickAdd);

            // AutoCAD 2021: LINE, 'PICKADD 0, 0,0, 10,0, Enter, then one U undoes both LINE and PICKADD.
            Run(session, "LINE", "'PICKADD", "0", "0,0", "10,0", Enter);

            Assert.Equal(0, document.PickAdd);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(1, document.PickAdd);
            Assert.False(document.CanUndo);
            Assert.Contains("LINE", session.History);
        }

        [Fact]
        public void TransparentSetvarAndLtscaleBeforeLinesFirstSegment_UndoInOneU()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", "'SETVAR", "PICKADD", "0", "'LTSCALE", "3", "0,0", "10,0", Enter);

            Assert.Equal(0, document.PickAdd);
            Assert.Equal(3.0, document.Database.Ltscale, 9);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(1, document.PickAdd);
            Assert.Equal(1.0, document.Database.Ltscale, 9);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void TransparentPickaddBeforeCancelledLine_UndoesInOneStepNamedLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", "'PICKADD", "0", Esc);

            Assert.Equal(0, document.PickAdd);
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");

            Assert.Equal(1, document.PickAdd);
            Assert.False(document.CanUndo);
        }
    }
}
