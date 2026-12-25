using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A HATCH with a loop flagged NotClosed has no area, as AutoCAD 2021 gives it none (the library's
    /// <see cref="DxfHatch.Area"/> throws for it): Properties, LIST, AREA, MEASUREGEOM, LISP and the measure of MCP and Remote
    /// say so and never fail. A polyline left open whose ends meet bounds a closed loop, as to AutoCAD.
    /// </summary>
    public class HatchOpenLoopAreaTests
    {
        private static DxfHatch Hatch(CadDocument document, CadCommandSession session, params object[][] outlines)
        {
            foreach (object[] outline in outlines)
            {
                Run(session, "PLINE");
                Run(session, outline);
                Run(session, Enter);
            }

            string[] handles = All<DxfPolyline>(document.ModelSpace).Select(p => p.Handle).ToArray();
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "S", handles, Enter, Enter);
            return Assert.Single(All<DxfHatch>(document.ModelSpace));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AHatchWithALoopNotClosedHasNoAreaAnywhereItIsAsked(bool besideASquare)
        {
            // AutoCAD 2021: 92 = 33, LIST writes no Area line, AREA says "Selected object does not have an area", and
            // getpropertyvalue fails for "Area"; the same for a square with a loose line beside it (92 = 1 and 33).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfHatch hatch = besideASquare
                ? Hatch(
                    document,
                    session,
                    new object[] { "100,0", "120,0", "120,20", "100,20", "100,0" },
                    new object[] { "150,0", "170,0", "170,5" }
                )
                : Hatch(document, session, new object[] { "0,0", "20,0", "20,20", "0,20" });
            Assert.Contains(Enumerable.Range(0, hatch.NumberOfLoops), i =>
                (hatch.LoopTypeAt(i) & DxfHatchLoopTypes.NotClosed) != 0
            );
            string[] picked = { hatch.Handle };

            CadSelectionInfo info = CadProperties.Describe(document, document.ModelSpace, picked);
            CadPropertyRow area = info.Groups.SelectMany(g => g.Rows).Single(r => r.Label == "Area");
            Assert.Equal(string.Empty, area.Value);

            int from = session.History.Count;
            Run(session, "LIST", picked, Enter);
            Assert.DoesNotContain(session.History.Skip(from), line => line.Contains("Area"));

            from = session.History.Count;
            Run(session, "AREA", "O", picked, Esc);
            Assert.Contains(session.History.Skip(from), line => line.Contains("Selected object does not have an area"));
            Assert.DoesNotContain(session.History.Skip(from), line => line.Contains("Area = "));

            from = session.History.Count;
            Run(session, "MEASUREGEOM", "AR", "O", picked, Esc, Esc);
            Assert.Contains(session.History.Skip(from), line => line.Contains("Selected object does not have an area"));
            Assert.DoesNotContain(session.History.Skip(from), line => line.Contains("Area = "));

            from = session.History.Count;
            Run(session, "(getpropertyvalue (handent \"" + hatch.Handle + "\") \"Area\")");
            Assert.Contains(session.History.Skip(from), line => line.Contains("error"));
            Assert.Null(CadEntityMeasure.Area(hatch));

            Run(session, "DATAEXTRACTION", Esc);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AHatchOfAPolylineLeftOpenWhoseEndsMeetIsAClosedLoopOfAreaFourHundred()
        {
            // AutoCAD 2021: PLINE 30,0 50,0 50,20 30,20 30,0 <Enter> (70 = 0), -HATCH Select objects: one loop of 92 = 1,
            // Area 400. Ends 1e-9 apart are still one closed loop; 1e-5 apart "Unable to fill the boundary with solid."
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfHatch hatch = Hatch(document, session, new object[] { "30,0", "50,0", "50,20", "30,20", "30,0" });

            Assert.False(Assert.Single(All<DxfPolyline>(document.ModelSpace)).Closed);
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(0, (int)(hatch.LoopTypeAt(0) & DxfHatchLoopTypes.NotClosed));
            Assert.Equal(400.0, hatch.Area, 9);
        }
    }
}
