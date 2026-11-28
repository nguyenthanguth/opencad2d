using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the full review of the command session, input, snaps and selection found: the Intersection snap at the sample
    /// points of a curve drawn in pieces, a command started while a form of AutoLISP waits at another command's prompt,
    /// wild-card patterns that are not well formed, and SELECTSIMILAR on dynamic blocks.
    /// </summary>
    public sealed class CoreReviewR1Tests
    {
        private static DisplayPolyline2 SampledChain(PickIndex index) =>
            index.List.Items.OfType<DisplayPolyline2>().First(c => c.IsSampled);

        private static ObjectSnap Intersections() => new ObjectSnap(Tight) { Modes = CadSnapModes.Intersection };

        [Fact]
        public void TheSampleVertexOfAnEllipse_IsNoIntersection_AndALineAcrossItStillIs()
        {
            // A 100 by 50 half-axis ellipse is drawn as 180 points; two pieces of it meeting at a sample point are not a crossing.
            CadDocument document = Blank();
            document.ApplyEdit("t", null, s =>
                s.Append(
                    document.ModelSpace,
                    new DxfEllipse(
                        new GeoPoint3(0, 0, 0),
                        new GeoVector3(0, 0, 1),
                        new GeoVector3(100, 0, 0),
                        0.5,
                        0,
                        2 * Math.PI
                    )
                )
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            DisplayPolyline2 chain = SampledChain(index);
            int k = chain.Count / 3;
            var vertex = new GeoPoint2(chain.Xy[2 * k], chain.Xy[2 * k + 1]);

            CadSnapResult alone = Intersections().Snap(index, new GeoPoint2(vertex.X + 0.01, vertex.Y), 1.0);
            Assert.Equal(CadSnapKind.None, alone.Kind);

            // A vertical line through the vertex crosses the ellipse there, and the snap finds that crossing.
            document.ApplyEdit("t", null, s =>
                s.Append(
                    document.ModelSpace,
                    new DxfLine(new GeoPoint3(vertex.X, -80, 0), new GeoPoint3(vertex.X, 80, 0))
                )
            );
            index = document.GetPickIndex(document.ModelSpace);
            CadSnapResult crossing = Intersections().Snap(index, new GeoPoint2(vertex.X + 0.01, vertex.Y + 0.01), 1.0);
            Assert.Equal(CadSnapKind.Intersection, crossing.Kind);
            Assert.Equal(vertex.X, crossing.Point.X, 0.05);
            Assert.Equal(vertex.Y, crossing.Point.Y, 0.05);
        }

        [Fact]
        public void ASplineThatCrossesItself_GivesAnIntersectionAtTheCrossingAndNoneAtItsSamplePoints()
        {
            CadDocument document = Blank();
            var spline = new DxfSpline();
            document.Database.ModelSpace.AppendEntity(spline);
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(40, 40, 0),
                    new GeoPoint3(80, 0, 0),
                    new GeoPoint3(40, -40, 0),
                    new GeoPoint3(-10, 50, 0),
                },
                3,
                0.0
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            DisplayPolyline2 chain = SampledChain(index);
            int n = chain.Count;
            GeoPoint2 At(int i) => new GeoPoint2(chain.Xy[2 * i], chain.Xy[2 * i + 1]);

            // The crossing: two pieces that do not touch end to end and cross.
            GeoPoint2? crossing = null;

            for (int i = 0; i < n - 1 && crossing == null; i++)
            {
                for (int j = i + 2; j < n - 1 && crossing == null; j++)
                {
                    GeoPoint2 a = At(i);
                    GeoVector2 r = At(i + 1) - a;
                    GeoPoint2 b = At(j);
                    GeoVector2 s = At(j + 1) - b;
                    double d = r.X * s.Y - r.Y * s.X;

                    if (Math.Abs(d) < 1E-12)
                    {
                        continue;
                    }

                    GeoVector2 q = b - a;
                    double t = (q.X * s.Y - q.Y * s.X) / d;
                    double u = (q.X * r.Y - q.Y * r.X) / d;

                    if (t > 0.05 && t < 0.95 && u > 0.05 && u < 0.95)
                    {
                        crossing = a + r * t;
                    }
                }
            }

            Assert.NotNull(crossing);
            CadSnapResult found = Intersections().Snap(index, crossing.Value, 1.0);
            Assert.Equal(CadSnapKind.Intersection, found.Kind);
            Assert.True((found.Point - crossing.Value).Length < 0.05);

            // A sample point far from the crossing gives nothing.
            int far = (0 + n / 8);
            Assert.True((At(far) - crossing.Value).Length > 5.0);
            Assert.Equal(
                CadSnapKind.None,
                Intersections().Snap(index, new GeoPoint2(At(far).X + 0.01, At(far).Y), 1.0).Kind
            );
        }

        [Fact]
        public void StartingACommand_EndsAFormWaitingAtAnotherCommandsPromptAndThatCommandToo()
        {
            CadCommandSession session = Run(Session(Blank()), "LINE", "0,0", "10,0", "(getpoint \"X: \")");
            Assert.True(session.IsRunning);

            session.Start("CIRCLE");
            Assert.Equal("CIRCLE", session.Current.Name);
            Run(session, "50,50", "5");

            Assert.False(session.IsRunning);
            Assert.Contains(session.History, h => h.Contains("[Undo]") && h.Contains("*Cancel*"));
            Run(session, "U");
            Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Assert.Empty(All<DxfCircle>(session.Document.ModelSpace));
        }

        [Fact]
        public void ACancellingMacro_EndsAFormWaitingAtAnotherCommandsPromptAndThatCommandToo()
        {
            CadCommandSession session = Run(Session(Blank()), "LINE", "0,0", "10,0", "(getpoint \"X: \")");

            session.RunMacro("^C^C_CIRCLE;50,50;5;", "Probe", session.Feed);

            Assert.False(session.IsRunning);
            Assert.Contains(session.History, h => h.Contains("[Undo]") && h.Contains("*Cancel*"));
            Run(session, "U");
            Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Assert.Empty(All<DxfCircle>(session.Document.ModelSpace));
        }

        [Theory]
        [InlineData("A", "[Z-A]", false)]
        [InlineData("A", "[A-Z]", true)]
        [InlineData("-", "[Z-A]", false)]
        [InlineData("A", "[~Z-A]", true)]
        [InlineData("A", "[~]", true)]
        [InlineData("AB", "[~]", false)]
        [InlineData("A", "[~", false)]
        [InlineData("[~", "[~", true)]
        [InlineData("A", "[]", false)]
        [InlineData("^", "[^]", true)]
        [InlineData("A", "[^]", false)]
        [InlineData("-", "[A-]", true)]
        [InlineData("B", "[A-]", false)]
        [InlineData("B", "[A-C]", true)]
        [InlineData("1", "[~A-C]", true)]
        [InlineData("B", "[~A-C]", false)]
        public void AWildcardThatIsNotWellFormed_NeverThrows(string text, string pattern, bool expected)
        {
            Assert.Equal(expected, CadWildcard.IsMatch(text, pattern, true));
            Assert.NotNull(CadWildcard.ToRegex(pattern, true, false));
        }

        [Fact]
        public void SelectSimilarOnADynamicBlock_TakesTheOtherReferencesOfItInAnotherState()
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "OC_PANEL", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            DxfLine[] lines =
            {
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine line in lines)
            {
                block.AppendEntity(line);
            }

            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 150, 200 })
            );
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), lines.Take(3));
            var first = new DxfBlockReference(new GeoPoint3(1000, 500, 0), block);
            var second = new DxfBlockReference(new GeoPoint3(2000, 500, 0), block);
            database.ModelSpace.AppendEntity(first);
            database.ModelSpace.AppendEntity(second);
            CadDocument document = CadDocument.From(database, "panel.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { second.Handle }, "Width", "150").Succeeded);
            Assert.NotEqual(first.Name, second.Name);
            CadCommandSession session = Session(document);

            Run(session, "SELECTSIMILAR", new[] { first.Handle }, Enter);

            Assert.Equal(
                new[] { first.Handle, second.Handle }.OrderBy(h => h, StringComparer.Ordinal).ToArray(),
                document.Selection.Handles.OrderBy(h => h, StringComparer.Ordinal).ToArray()
            );
        }

        // ---- R1b ----

        [Fact]
        public void FilterTextHeight_OfAnMtext_IsItsLetterHeightNotTheHeightOfItsBox()
        {
            CadDocument document = Blank();
            var text = new DxfMText
            {
                Location = new GeoPoint3(100, 10, 0),
                TextHeight = 2.5,
                Width = 30,
                Contents = "ABC",
            };
            document.Database.ModelSpace.AppendEntity(text);
            var filter = new CadSelectionFilter();
            filter.Lines.Add(new CadFilterLine(CadFilterProperty.TextHeight, "2.5", "="));

            Assert.Equal(new[] { text.Handle }, filter.Apply(document, new[] { text.Handle }).ToArray());
            Assert.Contains(CadSelectionFilter.LinesOf(text), l =>
                l.Property == CadFilterProperty.TextHeight && l.Value.StartsWith("2.5", StringComparison.Ordinal)
            );
        }

        /// <summary>A block GB with a line on VIS from (0, -50) to (100, 50) and a circle of radius 1 on the frozen layer HID at (50, 0), inserted at the origin.</summary>
        private static CadDocument FrozenCircleOverALine(
            out DxfBlockReference insert,
            out DxfLine line,
            out DxfCircle circle
        )
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "VIS" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HID", IsFrozen = true });
            var block = new DxfBlockTableRecord { Name = "GB", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            line = new DxfLine(new GeoPoint3(0, -50, 0), new GeoPoint3(100, 50, 0)) { Layer = "VIS" };
            circle = new DxfCircle(new GeoPoint3(50, 0, 0), new GeoVector3(0, 0, 1), 1) { Layer = "HID" };
            block.AppendEntity(line);
            block.AppendEntity(circle);
            insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            return CadDocument.From(database, "frozen.dxf");
        }

        [Fact]
        public void TheNestedPick_SkipsAnObjectOnAFrozenLayer()
        {
            CadDocument document = FrozenCircleOverALine(out DxfBlockReference insert, out DxfLine line, out _);

            DxfEntity picked = CadDocument.FindNestedPick(document.Database, insert, P(50, 0), 0.5, true);

            Assert.Same(line, picked);
        }

        [Fact]
        public void TheNestedPick_TakesLayerZeroInsideABlockAsTheLayerOfItsReference()
        {
            // Layer 0 is frozen, but the reference is on VIS: its circle on layer 0 is drawn on VIS, so the pick reaches it.
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "VIS" });
            database.LayerTable["0"].IsFrozen = true;
            var block = new DxfBlockTableRecord { Name = "GB", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, -50, 0), new GeoPoint3(100, 50, 0)) { Layer = "VIS" });
            var circle = new DxfCircle(new GeoPoint3(50, 0, 0), new GeoVector3(0, 0, 1), 1) { Layer = "0" };
            block.AppendEntity(circle);
            var top = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Layer = "VIS" };
            database.ModelSpace.AppendEntity(top);
            CadDocument document = CadDocument.From(database, "zero.dxf");

            Assert.Same(circle, CadDocument.FindNestedPick(document.Database, top, P(50, 0), 0.5, true));
        }

        [Fact]
        public void TwoSplinesOfOneBlockMeetingEndToEnd_GiveAnIntersectionAtTheirJunction()
        {
            // Every item of a block carries the handle of its reference, so the handle cannot tell the pieces of one curve.
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "SS", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);

            foreach (
                GeoPoint3[] fit in new[]
                {
                    new[] { new GeoPoint3(-40, 0, 0), new GeoPoint3(-20, 10, 0), new GeoPoint3(0, 0, 0) },
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(20, -10, 0), new GeoPoint3(40, 5, 0) },
                }
            )
            {
                var spline = new DxfSpline();
                block.AppendEntity(spline);
                spline.FitData = new DxfFitData(fit, 3, 0.0);
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadDocument document = CadDocument.From(database, "ss.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            CadSnapResult result = Intersections().Snap(index, new GeoPoint2(0.01, 0.01), 1.0);

            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Assert.Equal(0.0, result.Point.X, 0.05);
            Assert.Equal(0.0, result.Point.Y, 0.05);
        }

        [Fact]
        public void LayoffWithEntityNesting_TurnsOffTheLayerOfTheObjectDrawnNotOneFrozen()
        {
            CadDocument document = FrozenCircleOverALine(out _, out _, out _);
            CadCommandSession session = Run(Session(document), "LAYOFF", "S", "B", "E", P(50, 0));

            Assert.Equal("Layer \"VIS\" has been turned off.", session.History.Last());
            Assert.True(document.Database.LayerTable["VIS"].IsOff);
        }

        [Fact]
        public void ThePluginSnapOffers_LeaveOutAnObjectInsideABlockThatIsNotDrawn()
        {
            CadDocument document = FrozenCircleOverALine(
                out DxfBlockReference insert,
                out DxfLine line,
                out DxfCircle circle
            );
            var snap = new OpenCAD2D.Plugins.CadCustomSnap("Test", "CTEST", request => new GeoPoint2[0]);

            List<ObjectSnap.SnapOffer> offers = ObjectSnap.OffersFor(
                document.Database,
                document.FindEntity,
                new[] { insert.Handle },
                P(50, 0),
                0.5,
                new[] { snap }
            );

            Assert.Contains(offers, o => o.Handle == line.Handle);
            Assert.DoesNotContain(offers, o => o.Handle == circle.Handle);
        }

        [Theory]
        [InlineData(":ai_lisp|A\n(8 . \"WALLS\")\n:ai_str|A\nArc Radius\t\t=\t15\n")]
        [InlineData(":ai_lisp|A\n(99999999999 . \"WALLS\")\n:ai_str|A\nLayer\t\t=\tWALLS\n")]
        public void ANamedFilterFileThatCannotBeRead_GivesTheSyntaxErrorAndKeepsTheListsHeld(string body)
        {
            var filter = new CadSelectionFilter();
            filter.Lines.Add(new CadFilterLine(CadFilterProperty.Layer, "WALLS"));
            filter.SaveAs("Keep");

            Assert.Equal(
                "Syntax error in Named Filter List file.  Delete filter.nfl.",
                filter.LoadNfl("Filter.nfl  --  Do not edit this file.\n" + body)
            );
            Assert.Equal(new[] { CadSelectionFilter.Unnamed, "Keep" }, filter.Names);
        }

        [Fact]
        public void AddVertexWithCopy_PreviewsTheDrawingAsItIsAfterUndoWithTheCursorStillStanding()
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Polyline("0", "R1", false, 0, 0, 0, 100, 0, 0, 100, 50, 0, 0, 50, 0)
                ),
                "rect.dxf"
            );
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripAction("R1", 3, CadGripAction.AddVertex));
            Run(session, "C", P(-10, 40));
            GeoPoint2 cursor = P(-20, 30);

            int before = VertexCount(session.Prompt.Preview.Items(cursor));
            Run(session, "U");
            int after = VertexCount(session.Prompt.Preview.Items(cursor));

            Assert.Equal(before - 1, after);
        }

        private static int VertexCount(IReadOnlyList<DisplayItem2> items) =>
            items.OfType<DisplayPolyline2>().Max(p => p.Count);
    }
}
