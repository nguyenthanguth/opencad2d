using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The rows AC-06 and AC-10 to AC-23 of the audit that compared OpenCAD2D with AutoCAD 2021's console (accoreconsole): the
    /// pattern list of -HATCH Properties, the long prompts of TRIM, EXTEND, PEDIT and SPLINEDIT broken before their options,
    /// the messages of SPLINEDIT, QDIM and FILLET Polyline, the number typed at MEASURE and DIVIDE, LIST's Delta line, the
    /// repeat after Enter in AREA Add and Subtract, RECTANG and MIRROR with their points at one place, XLINE Offset's "L",
    /// -INSERT of a name nothing answers to, a PEDIT pick on nothing, and the words of LEADER's MTEXT.
    /// </summary>
    public sealed class AcadAuditAc3Tests
    {
        private static CadDocument MetricDocument() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        private static DxfLine AddLine(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static DxfCircle AddCircle(CadDocument document, double x, double y, double radius)
        {
            var circle = new DxfCircle(new GeoPoint3(x, y, 0), new GeoVector3(0, 0, 1), radius);
            document.Database.ModelSpace.AppendEntity(circle);
            return circle;
        }

        /// <summary>A selection of the objects, as one input of <see cref="EditingDrawings.Run"/> (an array alone would be taken for all its inputs).</summary>
        private static object Pick(params DxfEntity[] entities) => entities.Select(e => e.Handle).ToArray();

        private static int Count(CadCommandSession session, string line) => session.History.Count(l => l == line);

        [Fact]
        public void HatchPropertiesQuestionMark_AsksWhichPatternsToList_ListsOneOnEachLine_AndReturnsToTheMainPrompt()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "-HATCH", "P", "?");
            Assert.Equal("Enter pattern(s) to list <*>:", session.PromptText);

            Run(session, Enter);
            Assert.Contains("SOLID           -  Solid fill", session.History);
            Assert.Contains("ANSI31          -  ANSI Iron, Brick, Stone masonry", session.History);
            Assert.DoesNotContain(session.History, line =>
                line.StartsWith("ANSI31, ANSI32", System.StringComparison.Ordinal)
            );
            Assert.StartsWith("Specify internal point or [Properties/", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void HatchPropertiesQuestionMark_ListsOnlyThePatternsOfTheWildcardTyped()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "-HATCH", "P", "?", "ansi3*");
            string[] listed = session.History.Where(l => l.Contains("  -  ")).ToArray();

            Assert.NotEmpty(listed);
            Assert.All(listed, line => Assert.StartsWith("ANSI3", line));
            Assert.DoesNotContain(session.History, line => line.StartsWith("BRICK", System.StringComparison.Ordinal));
            Assert.StartsWith("Specify internal point or [Properties/", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void TrimAndExtend_BreakTheirLongPromptBeforeTheOptions_WithTheSpaceTheLineWrappedAt()
        {
            CadDocument document = MetricDocument();
            AddLine(document, 5, -10, 5, 10);
            CadCommandSession session = Session(document);

            Run(session, "TRIMEXTENDMODE", "1", "TRIM");
            Assert.Equal(
                "Select object to trim or shift-select to extend or\n [cuTting edges/Crossing/mOde/Project/eRase]:",
                session.PromptText
            );
            Run(session, Esc);

            Run(session, "EXTEND");
            Assert.Equal(
                "Select object to extend or shift-select to trim or\n [Boundary edges/Crossing/mOde/Project]:",
                session.PromptText
            );
            Run(session, Esc);
        }

        [Fact]
        public void PeditEditVertex_BreaksItsPromptBeforeTheOptions_For2dAnd3dPolylines()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 0), P(100, 0), P(100, 50), Enter);
            Run(session, "PEDIT", P(50, 0), "E");
            Assert.Equal(
                "Enter a vertex editing option\n[Next/Previous/Break/Insert/Move/Regen/Straighten/Tangent/Width/eXit] <N>:",
                session.PromptText
            );
            Run(session, Esc);

            document.ApplyEdit("draw", null, s =>
                s.Append(
                    document.ModelSpace,
                    new DxfPolyline3d(
                        DxfPoly3dType.SimplePoly,
                        new[] { new GeoPoint3(0, 200, 0), new GeoPoint3(100, 200, 10), new GeoPoint3(100, 300, 20) },
                        false
                    )
                )
            );
            Run(session, "PEDIT", "L", "E");
            Assert.Equal(
                "Enter a vertex editing option\n[Next/Previous/Break/Insert/Move/Regen/Straighten/eXit] <N>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        [Fact]
        public void SplineEditFitData_BreaksItsPromptBeforeTheOptions()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(20, -10, 0),
                    new GeoPoint3(30, 0, 0),
                },
                3,
                0.0
            );
            document.Database.ModelSpace.AppendEntity(spline);

            Run(session, "SPLINEDIT", Pick(spline), "F");
            Assert.Equal(
                "Enter a fit data option\n[Add/Close/Delete/Kink/Move/Purge/Tangents/toLerance/eXit] <eXit>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        [Fact]
        public void SplineEditPickOfAnObjectThatIsNoSpline_SaysSo_AndAsksAgain()
        {
            CadDocument document = MetricDocument();
            DxfCircle circle = AddCircle(document, 0, 0, 10);
            CadCommandSession session = Session(document);

            Run(session, "SPLINEDIT", Pick(circle));

            Assert.Contains("Object selected is not a spline.", session.History);
            Assert.Equal("Select spline:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void QdimEnterOrEscWithNothingSelected_SaysNoObjectsWereFound_AndEnds()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "QDIM", Enter);
            Assert.Equal("No objects found to dimension.", session.History.Last());
            Assert.False(session.IsRunning);

            // AutoCAD 2021 writes the same line after *Cancel* where Esc ends the selection.
            Run(session, "QDIM", Esc);
            Assert.Equal("No objects found to dimension.", session.History.Last());
            Assert.Contains(session.History, l => l.EndsWith("*Cancel*", System.StringComparison.Ordinal));
            Assert.False(session.IsRunning);
        }

        [Theory]
        [InlineData("MEASURE", "Select object to measure:")]
        [InlineData("DIVIDE", "Select object to divide:")]
        public void MeasureAndDivide_ANumberTypedForTheObject_IsInvalid_AndEndsTheCommand(string command, string asked)
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, command);
            Assert.Equal(asked, session.PromptText);
            Run(session, "10");

            Assert.Equal("*Invalid*", session.History.Last());
            Assert.DoesNotContain("*Invalid selection*", session.History);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void MeasureTextTypedForTheObject_IsRefusedAsBefore_AndAsksAgain()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "MEASURE", "abc");

            Assert.Contains("*Invalid selection*", session.History);
            Assert.Contains("Expects a single object.", session.History);
            Assert.Equal("Select object to measure:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void FilletPolyline_CountsTheArcThatRunsIntoALineTangent_AsParallel()
        {
            CadDocument document = MetricDocument();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(50, 100), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(50, 150), 1.0, 0.0, 0.0);
            polyline.AddVertexAt(3, new GeoPoint2(0, 150), 0.0, 0.0, 0.0);
            polyline.Closed = true;
            document.Database.ModelSpace.AppendEntity(polyline);
            CadCommandSession session = Session(document);

            Run(session, "FILLET", "R", "5", "FILLET", "P", P(50, 120));

            // AutoCAD 2021: "2 lines were filleted" and "1 was parallel" for this polyline (the arc, tangent where it ends,
            // runs on into a line); the line that runs into the arc tangent at its start is not counted.
            Assert.Contains("2 lines were filleted", session.History);
            Assert.Equal("1 was parallel", session.History.Last());
            Assert.Equal(6, All<DxfPolyline>(document.ModelSpace).Single().NumberOfVertices);
        }

        [Fact]
        public void FilletPolyline_DoesNotCountALineThatRunsIntoATangentArc()
        {
            CadDocument document = MetricDocument();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(50, 0), 1.0, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(50, 50), 0.0, 0.0, 0.0);
            document.Database.ModelSpace.AppendEntity(polyline);
            CadCommandSession session = Session(document);

            Run(session, "FILLET", "R", "5", "FILLET", "P", P(25, 0));

            Assert.Equal("0 lines were filleted", session.History.Last());
            Assert.DoesNotContain(session.History, line => line.EndsWith("parallel", System.StringComparison.Ordinal));
        }

        [Fact]
        public void ListOfALine_PadsTheValuesOfItsDeltaLine_AsAutoCadDoes()
        {
            CadDocument document = MetricDocument();
            DxfLine line = AddLine(document, 20, 0, 50, 40);
            DxfLine back = AddLine(document, 0, 0, -123.4567, 5.25);
            CadCommandSession session = Session(document);

            Run(session, "LIST", Pick(line), Enter);
            Assert.Contains(
                "                  Delta X =  30.0000, Delta Y =   40.0000, Delta Z =   0.0000",
                session.History
            );

            Run(session, "LIST", Pick(back), Enter);
            Assert.Contains(
                "                  Delta X =-123.4567, Delta Y =    5.2500, Delta Z =   0.0000",
                session.History
            );
        }

        [Theory]
        [InlineData("Add area", "A")]
        [InlineData("Subtract area", "S")]
        public void AreaAddAndSubtractObject_EnterSaysTheLastAreaAndTheTotalOnceMore(string mode, string key)
        {
            CadDocument document = MetricDocument();
            DxfCircle circle = AddCircle(document, 0, 0, 10);
            CadCommandSession session = Session(document);
            string total = key == "A" ? "Total area = 314.1593" : "Total area = -314.1593";

            Run(session, "AREA", key, "O", Pick(circle));
            Assert.Equal(1, Count(session, "Area = 314.1593, Circumference = 62.8319"));
            Assert.Equal(1, Count(session, total));

            Run(session, Enter);
            Assert.Equal(2, Count(session, "Area = 314.1593, Circumference = 62.8319"));
            Assert.Equal(2, Count(session, total));
            Assert.NotNull(mode);
            Run(session, Esc);
        }

        [Fact]
        public void AreaAddObject_EnterWithNothingPicked_SaysNothingMore()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "AREA", "A", "O", Enter);

            Assert.DoesNotContain(session.History, line => line.StartsWith("Area = ", System.StringComparison.Ordinal));
            Assert.DoesNotContain(session.History, line =>
                line.StartsWith("Total area", System.StringComparison.Ordinal)
            );
            Run(session, Esc);
        }

        [Fact]
        public void RectangWithBothCornersAtOnePlace_MakesTheClosedPolylineOfFourVerticesAtIt_AsAutoCadDoes()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);

            Run(session, "RECTANG", P(5, 5), P(5, 5));

            Assert.False(session.IsRunning);
            DxfPolyline made = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.True(made.Closed);
            Assert.Equal(4, made.NumberOfVertices);

            for (int i = 0; i < 4; i++)
            {
                Near(P(5, 5), made.GetPoint2dAt(i));
            }
        }

        [Fact]
        public void RectangWithAFilletAndBothCornersAtOnePlace_MakesTheEightVerticesAtIt()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);

            Run(session, "RECTANG", "F", "2", P(60, 0), P(60, 0));

            DxfPolyline made = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(8, made.NumberOfVertices);
            Assert.All(Enumerable.Range(0, 8), i => Near(P(60, 0), made.GetPoint2dAt(i)));
        }

        [Fact]
        public void MirrorWithBothPointsAtOnePlace_CopiesInPlace_OrKeepsTheObjectWhereErasedAndRemade()
        {
            CadDocument document = MetricDocument();
            DxfLine line = AddLine(document, 20, 40, 30, 40);
            CadCommandSession session = Session(document);

            Run(session, "MIRROR", Pick(line), Enter, P(20, 40), P(20, 40));
            Assert.Equal("Erase source objects? [Yes/No] <No>:", session.PromptText);
            Run(session, "N");
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);

            Run(session, "MIRROR", Pick(line), Enter, P(20, 40), P(20, 40), "Y");
            Assert.DoesNotContain(session.History, l => l.StartsWith("Invalid point", System.StringComparison.Ordinal));
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.All(All<DxfLine>(document.ModelSpace), l =>
            {
                Near(new GeoPoint3(20, 40, 0), l.StartPoint);
                Near(new GeoPoint3(30, 40, 0), l.EndPoint);
            });
        }

        [Fact]
        public void XlineOffsetTypedLastAtTheLineObject_IsRefusedAsExpectingAPointOrGroup()
        {
            CadDocument document = MetricDocument();
            AddLine(document, 0, 0, 100, 0);
            CadCommandSession session = Session(document);

            Run(session, "XLINE", "O", "T", "L");

            Assert.Contains("*Invalid selection*", session.History);
            Assert.Equal("Expects a point or Group", session.History.Last());
            Assert.Equal("Select a line object:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void InsertOfANameThatIsNoBlockAndNoFile_NamesTheFileNotFound_AndIsInvalid()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "-INSERT", "NOPE");

            Assert.Contains("\"NOPE.dwg\": Can't find file in search path:", session.History);
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.DoesNotContain("Block \"NOPE\" not found.", session.History);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void PeditPickOnNothing_AsksAgainWithoutAWord()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "PEDIT", P(500, 500));

            Assert.DoesNotContain("Nothing selected.", session.History);
            Assert.Equal("Select polyline or [Multiple]:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void LeaderWithTypedText_MakesAnMTextThatFlowsLeftToRight_AsAutoCadDoes()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);

            Run(session, "LEADER", P(0, 200), P(20, 220), Enter, "Note", Enter);

            DxfMText text = All<DxfMText>(document.ModelSpace).Single();
            Assert.Equal(DxfFlowDirection.LeftToRight, text.FlowDirection);

            // Group 72 is in the record, as AutoCAD writes it, and not left to the default.
            Run(session, "(cdr (assoc 72 (entget (entlast))))");
            Assert.Equal("1", session.History.Last());
        }
    }
}
