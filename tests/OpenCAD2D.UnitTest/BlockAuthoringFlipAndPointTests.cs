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
    /// BPARAMETER and BACTION with a flip beside a stretch, an action by another point of its parameter than the second one, and
    /// a stretch frame given as a crossing polygon (CPolygon). The block is PANEL, a rectangle 100 by 50 of four lines.
    /// </summary>
    public class BlockAuthoringFlipAndPointTests
    {
        /// <summary>PANEL, its lines the right edge, the bottom, the top and the left edge, and an INSERT of it, its Block Editor open.</summary>
        private static CadCommandSession Panel(out CadDocument document, out string[] lines)
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "PANEL", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            DxfLine[] made =
            {
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine line in made)
            {
                block.AppendEntity(line);
            }

            lines = made.Select(l => l.Handle).ToArray();
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 500, 0), block));
            document = CadDocument.From(db, "panel.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "PANEL");
        }

        private static DxfBlockReference Saved(CadCommandSession session)
        {
            Run(session, "BSAVE", "BCLOSE");
            Assert.Null(session.Document.BlockEditor);
            return All<DxfBlockReference>(session.Document.ModelSpace)[0];
        }

        private static void Set(DxfBlockReference insert, string name, object value) =>
            insert.DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == name).Value = value;

        private static void Has(DxfBlockReference insert, double ax, double ay, double bx, double by) =>
            Assert.Contains(insert.BlockTableRecord.OfType<DxfLine>(), l =>
                !l.IsErased
                && l.StartPoint.IsEqualTo(new GeoPoint3(ax, ay, 0), Tight)
                && l.EndPoint.IsEqualTo(new GeoPoint3(bx, by, 0), Tight)
            );

        private static void WidthAndItsStretch(CadCommandSession session, string[] lines)
        {
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -30));
            Run(
                session,
                "BACTION",
                "sTretch",
                P(50, 0),
                Enter,
                P(70, -10),
                P(130, 60),
                lines.Take(3).ToArray(),
                Enter,
                Enter
            );
        }

        [Fact]
        public void AFlipBesideAStretch_IsMadeByHand_AndTheInsertIsFlippedAndSetWider()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            WidthAndItsStretch(session, lines);

            Run(session, "BPARAMETER", "Flip", P(20, -10), P(20, 60), P(30, 70));
            Run(session, "BACTION", "Flip", P(20, -10), lines, Enter, Enter);

            Assert.Equal(4, document.BlockEditor.Elements.Count);

            // The flip's objects are its entities: the stretch and the parameter it carries are not counted.
            Assert.Equal(
                "4",
                CadBlockAuthoring
                    .Describe(document.BlockEditor.Elements[3])
                    .Groups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Number of objects")
                    .Value
            );
            DxfBlockReference insert = Saved(session);
            Set(insert, "Flip state1", (short)1);
            Set(insert, "Distance1", 150.0);
            Has(insert, -110, 0, -110, 50);
            Has(insert, 40, 50, 40, 0);
        }

        [Fact]
        public void TwoFlipsBesideAStretch_AreMadeByHand_TheDoor()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Flip", P(20, -10), P(20, 40), P(30, -20));
            Run(session, "BACTION", "Flip", P(20, -10), lines, Enter, Enter);
            Run(session, "BPARAMETER", "Flip", P(-10, 60), P(130, 60), P(140, 70));
            Run(session, "BACTION", "Flip", P(130, 60), lines, Enter, Enter);
            WidthAndItsStretch(session, lines);

            Assert.Equal(6, document.BlockEditor.Elements.Count);
            DxfBlockReference insert = Saved(session);
            Set(insert, "Flip state1", (short)1);
            Set(insert, "Flip state2", (short)1);
            Set(insert, "Distance1", 150.0);
            Has(insert, -110, 120, -110, 70);
            Has(insert, 40, 70, 40, 120);
        }

        [Fact]
        public void AnAngleOffsetThatWouldPartTheFlipFromTheMove_IsRefusedInProperties_NothingChanged()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -30));
            Run(session, "BACTION", "Move", P(100, 0), Enter, new[] { lines[1], lines[2] }, Enter, Enter);
            Run(session, "BPARAMETER", "Flip", P(-10, 12), P(130, 12), P(140, 25));
            Run(session, "BACTION", "Flip", P(-10, 12), new[] { lines[1] }, Enter, Enter);
            CadAuthoringElement move = document.BlockEditor.Elements[1];
            Assert.Equal("Move action", move.TypeName);

            CadEditResult refused = CadBlockAuthoring.SetProperty(document, move.Handle, "Angle offset", "90");

            Assert.False(refused.Succeeded);
            Assert.Contains("put the reflection line along the move", refused.Message);
            Assert.Equal(
                "0.0000",
                CadBlockAuthoring
                    .Describe(document.BlockEditor.Elements[1])
                    .Groups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Angle offset")
                    .Value
            );
            DxfBlockReference insert = Saved(session);
            Set(insert, "Flip state1", (short)1);
            Set(insert, "Distance1", 150.0);
            Has(insert, 50, 24, 150, 24);
        }

        [Fact]
        public void ChainActionsOfAParameterAFlipHolds_IsRefusedInProperties_NothingChanged()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            WidthAndItsStretch(session, lines);
            Run(session, "BPARAMETER", "Flip", P(20, -10), P(20, 60), P(30, 70));
            Run(session, "BACTION", "Flip", P(20, -10), lines, Enter, Enter);
            CadAuthoringElement width = document.BlockEditor.Elements[0];

            CadEditResult refused = CadBlockAuthoring.SetProperty(document, width.Handle, "Chain actions", "Yes");

            Assert.False(refused.Succeeded);
            Assert.Contains("turn Chain actions off", refused.Message);
            Assert.Equal(
                "No",
                CadBlockAuthoring
                    .Describe(document.BlockEditor.Elements[0])
                    .Groups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Chain actions")
                    .Value
            );
        }

        [Fact]
        public void AFlipOfAllOfAParameterGivenChainInBparameter_IsRefusedByBaction()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", "Chain", "Yes", P(0, 0), P(100, 0), P(50, -30));
            Run(session, "BACTION", "sTretch", P(50, 0), Enter, P(70, -10), P(130, 60), lines.Take(3).ToArray(), Enter);
            Run(session, Enter);
            Run(session, "BPARAMETER", "Flip", P(20, -10), P(20, 60), P(30, 70));

            Run(session, "BACTION", "Flip", P(20, -10), lines, Enter, Enter);

            Assert.Contains(session.History, line => line.Contains("turn Chain actions off"));
            Assert.Equal(3, document.BlockEditor.Elements.Count);
        }

        [Theory]
        [InlineData("sTart point")]
        [InlineData(null)]
        public void AStretchByTheStartPoint_IsTiedByTheKeywordOrByAPointNearIt(string keyword)
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -30));

            Run(
                session,
                "BACTION",
                "sTretch",
                P(50, 0),
                (object)keyword ?? P(1, 1),
                P(-10, -10),
                P(10, 60),
                new[] { lines[1], lines[3] },
                Enter,
                Enter
            );

            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(document.BlockEditor.Space.Block);
            Assert.Equal("start", Assert.Single(info.Actions).ParameterPoint);
        }

        [Fact]
        public void AStretchByACornerOfAnXyParameter_FollowsOneDistance()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Xy", P(0, 0), P(100, 50), P(100, 70));

            // The top left corner: x of the base point, y of the end point.
            Run(
                session,
                "BACTION",
                "sTretch",
                P(100, 25),
                "Ycorner",
                P(-10, 40),
                P(10, 60),
                new[] { lines[2], lines[3] },
                Enter,
                Enter
            );

            DxfBlockReference insert = Saved(session);
            Set(insert, "Horizontal1", 160.0);
            Set(insert, "Vertical1", 80.0);
            Has(insert, 0, 80, 100, 50);
            Has(insert, 0, 80, 0, 0);
        }

        [Fact]
        public void AStretchFrameGivenAsACrossingPolygon_HoldsThePointsInsideIt()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -30));

            Run(
                session,
                "BACTION",
                "sTretch",
                P(50, 0),
                Enter,
                "CPolygon",
                P(90, 40),
                P(120, 40),
                P(100, 80),
                Enter,
                new[] { lines[0], lines[2] },
                Enter,
                Enter
            );

            DxfBlockReference insert = Saved(session);
            Set(insert, "Distance1", 150.0);
            Has(insert, 100, 0, 150, 50);
            Has(insert, 0, 50, 150, 50);
            Has(insert, 0, 0, 100, 0);
        }

        [Fact]
        public void ACrossingPolygon_AsksOnBelowThreePoints_AndRefusesASideThatCrossesAnother()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -30));

            Run(session, "BACTION", "sTretch", P(50, 0), Enter, "CPolygon", P(90, 40), P(120, 40), Enter);
            Assert.StartsWith("Specify endpoint of line", session.Prompt.Text);

            // The side from (100, 80) to (105, 30) would cross the one from (90, 40) to (120, 40).
            Run(session, P(100, 80), P(105, 30));
            Assert.Contains("Invalid point, polygon segments cannot intersect.", session.History);
            Run(session, Enter, new[] { lines[0], lines[2] }, Enter, Enter);

            DxfBlockReference insert = Saved(session);
            Set(insert, "Distance1", 150.0);
            Has(insert, 100, 0, 150, 50);
            Has(insert, 0, 50, 150, 50);
        }

        [Fact]
        public void ACrossingPolygonThatTouchesItself_IsRefusedAtEnter_BeforeTheObjectsAreAsked()
        {
            CadCommandSession session = Panel(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -30));
            Run(session, "BACTION", "sTretch", P(50, 0), Enter, "CPolygon");

            // The fifth point lies on the side from (130, -10) to (130, 60): a touch, which no pick refuses.
            Run(session, P(90, -10), P(130, -10), P(130, 60), P(90, 60), P(130, 25), Enter);
            Assert.Contains("Invalid point, polygon segments cannot intersect.", session.History);
            Assert.StartsWith("Specify endpoint of line", session.Prompt.Text);

            Run(session, "Undo", Enter, new[] { lines[0] }, Enter, Enter);
            DxfBlockReference insert = Saved(session);
            Set(insert, "Distance1", 150.0);
            Has(insert, 150, 0, 150, 50);
        }
    }
}
