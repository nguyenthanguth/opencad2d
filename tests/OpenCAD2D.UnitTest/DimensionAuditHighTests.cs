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
    /// Regression tests for the HIGH findings of audit7 in the dimension command files
    /// (rows #1-#15 and the DimensionEdit part of #25).
    /// </summary>
    public class DimensionAuditHighTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfLayerTableRecord LockedLayer(CadDocument document, string name = "LOCKED")
        {
            var layer = new DxfLayerTableRecord { Name = name, IsLocked = true };
            document.Database.LayerTable.Add(layer);
            return layer;
        }

        [Fact]
        public void Row01_DimAngular_ZeroLengthLine_IsRefusedAndMeetReturnsFalse()
        {
            var zero = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 0, 0));
            var normal = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            Assert.False(CadCommands.Meet(zero, normal, Tolerance.Default, out _));

            CadDocument document = Blank();
            document.ModelSpace.Block.AppendEntity(zero);
            document.ModelSpace.Block.AppendEntity(normal);
            CadCommandSession session = Start(document, "DIMANGULAR", new[] { zero.Handle }, new[] { normal.Handle });

            Assert.False(session.IsRunning);
            Assert.Contains("Zero length line.", session.History);
            Assert.Empty(All<DxfDimension>(document.ModelSpace));
        }

        [Fact]
        public void Row02_DimAngular_CoincidentEndpointOrZeroRadiusCircle_CreatesNoBogusAngle()
        {
            // 3-point: vertex == p1 == p2 must be refused with "Arc endpoints equal." and create nothing.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DIMANGULAR", Enter, P(0, 0), P(0, 0), P(0, 0));
            Assert.False(session.IsRunning);
            Assert.Contains("Arc endpoints equal.", session.History);
            Assert.Empty(All<DxfDimension>(document.ModelSpace));

            // 3-point: vertex == p1 and p2 = (0, 100) must not fabricate a bogus +X ray / 90 degree angle.
            CadDocument doc2 = Blank();
            Start(doc2, "DIMANGULAR", Enter, P(0, 0), P(0, 0), P(0, 100), P(50, 50));
            Assert.Empty(All<DxfDimension>(doc2.ModelSpace));

            // Zero-radius circle must not create a 360 degree angular dimension.
            CadDocument doc3 = Blank();
            var zeroCircle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 0.0);
            doc3.ModelSpace.Block.AppendEntity(zeroCircle);
            Start(doc3, "DIMANGULAR", new[] { zeroCircle.Handle }, P(50, 0), P(0, 50));
            Assert.Empty(All<DxfDimension>(doc3.ModelSpace));
        }

        [Fact]
        public void Row03_DimDistributeEqual_SpacesAllPickedDimensionsEvenlyBetweenOutermost()
        {
            // Matches AutoCAD 2021 probe5.utf8.txt section 3c & 3d: no base prompt; every picked dimension (including the first)
            // is spaced evenly between the two outermost.
            // Case 1 (3c): Y = 0, 0, 10 -> 0, 5, 10 (and Y = 0, 2, 10 -> 0, 5, 10).
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Start(
                doc1,
                "DLI",
                P(0, 0),
                P(50, 0),
                P(25, 0),
                "DLI",
                P(0, 0),
                P(50, 0),
                P(25, 0),
                "DLI",
                P(0, 0),
                P(50, 0),
                P(25, 10)
            );
            List<DxfRotatedDimension> dims1 = All<DxfRotatedDimension>(doc1.ModelSpace);
            Run(s1, "DIM", "D", "E", new[] { dims1[0].Handle, dims1[1].Handle, dims1[2].Handle }, Enter, Enter);
            Assert.DoesNotContain(s1.History, h => h.Contains("Select base dimension"));
            Assert.Equal(0.0, Entity<DxfRotatedDimension>(doc1, dims1[0].Handle).DimLinePoint.Y, 6);
            Assert.Equal(5.0, Entity<DxfRotatedDimension>(doc1, dims1[1].Handle).DimLinePoint.Y, 6);
            Assert.Equal(10.0, Entity<DxfRotatedDimension>(doc1, dims1[2].Handle).DimLinePoint.Y, 6);

            // Case 2 (3d): Y = 0, 10, 20, 30, -100 -> -100, -67.5, -35, -2.5, 30.
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Start(
                doc2,
                "DLI",
                P(100, 0),
                P(150, 0),
                P(125, 0),
                "DLI",
                P(100, 0),
                P(150, 0),
                P(125, 10),
                "DLI",
                P(100, 0),
                P(150, 0),
                P(125, 20),
                "DLI",
                P(100, 0),
                P(150, 0),
                P(125, 30),
                "DLI",
                P(100, 0),
                P(150, 0),
                P(125, -100)
            );
            List<DxfRotatedDimension> dims2 = All<DxfRotatedDimension>(doc2.ModelSpace);
            Run(
                s2,
                "DIM",
                "D",
                "E",
                new[] { dims2[0].Handle, dims2[1].Handle, dims2[2].Handle, dims2[3].Handle, dims2[4].Handle },
                Enter,
                Enter
            );
            Assert.Equal(-67.5, Entity<DxfRotatedDimension>(doc2, dims2[0].Handle).DimLinePoint.Y, 6);
            Assert.Equal(-35.0, Entity<DxfRotatedDimension>(doc2, dims2[1].Handle).DimLinePoint.Y, 6);
            Assert.Equal(-2.5, Entity<DxfRotatedDimension>(doc2, dims2[2].Handle).DimLinePoint.Y, 6);
            Assert.Equal(30.0, Entity<DxfRotatedDimension>(doc2, dims2[3].Handle).DimLinePoint.Y, 6);
            Assert.Equal(-100.0, Entity<DxfRotatedDimension>(doc2, dims2[4].Handle).DimLinePoint.Y, 6);
        }

        [Fact]
        public void Row04_AngularLaidOut_TextCrossingNegativeXAxis_BreaksArcAndPushesCollidingArrowsOut()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtad = 0;
            style.Dimtmove = 0;
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimtih = true;

            double from = 150.0 * Math.PI / 180.0;
            double sweep = 60.0 * Math.PI / 180.0;
            double radius = 30.0;

            // Text placed at 195 deg (atan2 = -2.88 rad) must break the arc into 2 arcs.
            double a195 = 195.0 * Math.PI / 180.0;
            var placed195 = new GeoPoint2(Math.Cos(a195) * radius, Math.Sin(a195) * radius);
            List<DxfEntity> pic195 = CadCommands.AngularLaidOut(
                style,
                1.0,
                2.5,
                GeoPoint2.Origin,
                radius,
                from,
                sweep,
                new[] { 30.0, 30.0 },
                new[] { 30.0, 30.0 },
                "60°",
                placed195,
                0.0,
                null,
                out _,
                out _
            );
            Assert.Equal(2, pic195.OfType<DxfArc>().Count());

            // Text placed at 207 deg (overlapping the arrow at 210 deg) must push the arrows outside.
            double a207 = 207.0 * Math.PI / 180.0;
            var placed207 = new GeoPoint2(Math.Cos(a207) * radius, Math.Sin(a207) * radius);
            List<DxfEntity> pic207 = CadCommands.AngularLaidOut(
                style,
                1.0,
                2.5,
                GeoPoint2.Origin,
                radius,
                from,
                sweep,
                new[] { 30.0, 30.0 },
                new[] { 30.0, 30.0 },
                "60°",
                placed207,
                0.0,
                null,
                out _,
                out _
            );
            // When arrows are pushed outside, the two outer arrow-tail arcs lie outside [from, from+sweep].
            List<DxfArc> arcs207 = pic207.OfType<DxfArc>().ToList();
            Assert.True(arcs207.Count >= 2);
            Assert.Contains(arcs207, a => CadGrips.Sweep(from, a.StartAngle) > sweep);
        }

        [Fact]
        public void Row05_FreeRadial_DimtihBoxClearOfVerticalRadius_DoesNotPushArrowOutside()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtih = true;
            style.Dimtmove = 2;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimtxt = 2.5;
            style.Dimtofl = false;
            document.Database.SetDimstyleData(style);

            var block = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(block);
            var dim = new DxfRadialDimension(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 20, 0), 0.0, "1", null)
            {
                DimensionStyle = style,
                DimBlock = block,
                TextPosition = new GeoPoint3(1.7, 10, 0),
                UsingDefaultTextPosition = false,
            };
            document.ModelSpace.Block.AppendEntity(dim);
            CadCommands.Redraw(dim);

            // Arrow must remain inside (no tail segment extending past Y=20).
            List<DxfLine> lines = dim.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased).ToList();
            Assert.DoesNotContain(lines, l => Math.Max(l.StartPoint.Y, l.EndPoint.Y) > 20.0 + 1E-6);
        }

        [Fact]
        public void Row06_AngularLaidOut_DegenerateArcSpans_ProduceNoReflexOrFullCircleArc()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;

            // Case 1: DIMASZ=0 with arrows outside must not emit zero-sweep (360 deg) tail arcs.
            double sweep5 = 5.0 * Math.PI / 180.0;
            style.Dimtix = false;
            style.Dimasz = 0.0;
            style.Dimtofl = false;
            List<DxfEntity> pic2 = CadCommands.AngularLaidOut(
                style,
                1.0,
                2.5,
                GeoPoint2.Origin,
                10.0,
                0.0,
                sweep5,
                new[] { 10.0, 10.0 },
                new[] { 10.0, 10.0 },
                "5°",
                null,
                0.0,
                null,
                out _,
                out _
            );
            Assert.All(pic2.OfType<DxfArc>(), a => Assert.True(Math.Abs(a.StartAngle - a.EndAngle) > 1E-9));

            // Case 3: sweep=0 with DIMTOFL=true must not emit a 360 deg arc.
            style.Dimasz = 2.5;
            style.Dimtofl = true;
            List<DxfEntity> pic3 = CadCommands.AngularLaidOut(
                style,
                1.0,
                2.5,
                GeoPoint2.Origin,
                10.0,
                0.0,
                0.0,
                new[] { 10.0, 10.0 },
                new[] { 10.0, 10.0 },
                "0°",
                null,
                0.0,
                null,
                out _,
                out _
            );
            Assert.All(pic3.OfType<DxfArc>(), a => Assert.True(Math.Abs(a.StartAngle - a.EndAngle) > 1E-9));
        }

        [Fact]
        public void Row06_AngularLaidOut_DimtixNarrowAngleWithDimtadZero_KeepsLongArc()
        {
            // Regression test: 8-degree angle at R=20 with DIMTIX=1, DIMTAD=0 (a > b) must keep the 7.167 -> 0.833 arc.
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimtix = true;
            style.Dimsoxd = false;
            style.Dimtad = 0;

            double sweep8 = 8.0 * Math.PI / 180.0;
            List<DxfEntity> picture = CadCommands.AngularLaidOut(
                style,
                1.0,
                2.5,
                GeoPoint2.Origin,
                20.0,
                0.0,
                sweep8,
                new[] { 40.0, 40.0 },
                new[] { 40.0, 40.0 },
                "8°",
                null,
                0.0,
                null,
                out _,
                out _
            );
            DxfArc arc = Assert.Single(picture.OfType<DxfArc>());
            Assert.Equal(7.168, arc.StartAngle * 180.0 / Math.PI, 2);
            Assert.Equal(0.832, arc.EndAngle * 180.0 / Math.PI, 2);
        }

        [Fact]
        public void Row07_DimArc_PartialPlacedInside_KeepsSameArcLengthAfterRedraw()
        {
            CadDocument document = Blank();
            StandardCurrent(document.Database);
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0);
            document.ModelSpace.Block.AppendEntity(arc);
            double a20 = 20.0 * Math.PI / 180.0;
            double a60 = 60.0 * Math.PI / 180.0;
            Start(
                document,
                "DIMARC",
                new[] { arc.Handle },
                "Partial",
                P(10.0 * Math.Cos(a20), 10.0 * Math.Sin(a20)),
                P(10.0 * Math.Cos(a60), 10.0 * Math.Sin(a60)),
                P(1.532, 1.286)
            );

            DxfArcDimension dim = Assert.Single(All<DxfArcDimension>(document.ModelSpace));
            string before = dim.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.StartsWith("\\A1;6.98", before, StringComparison.Ordinal);

            CadCommands.Redraw(dim);
            string after = dim.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.StartsWith("\\A1;6.98", after, StringComparison.Ordinal);
        }

        [Fact]
        public void Row08_ArcLength_SmallSweepFarDistance_DoesNotEmitFullCircle()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            List<DxfEntity> picture = CadCommands.ArcLength(
                style,
                1.0,
                2.5,
                GeoPoint2.Origin,
                1.0,
                0.0,
                1E-6,
                2E6,
                "0.0000",
                2,
                null,
                false,
                out _,
                out _
            );
            Assert.NotNull(picture);
            Assert.All(picture.OfType<DxfArc>(), a => Assert.True(CadGrips.Sweep(a.StartAngle, a.EndAngle) < 0.1));
        }

        [Fact]
        public void Row09_DimJogged_NonFiniteSpan_DoesNotThrowNullReferenceException()
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(new GeoPoint3(-1E308, 0, 0), new GeoVector3(0, 0, 1), 10.0);
            document.ModelSpace.Block.AppendEntity(circle);
            CadCommandSession session = Start(
                document,
                "DIMJOGGED",
                new[] { circle.Handle },
                P(1E308, 0),
                "Angle",
                "30",
                P(0, 0),
                P(0, 0)
            );
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
        }

        [Fact]
        public void Row10_SharedDimBlock_DimBreakAndDimTEditLeft_PreservePictureInsteadOfEmptying()
        {
            // Case 1: DIMBREAK on one of two dimensions sharing a *D block keeps its lines and breaks them.
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Start(doc1, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension d1 = Assert.Single(All<DxfRotatedDimension>(doc1.ModelSpace));
            var d2 = (DxfRotatedDimension)d1.Clone();
            d2.DimBlock = d1.DimBlock;
            doc1.ModelSpace.Block.AppendEntity(d2);
            Run(s1, "LINE", P(20, -10), P(20, 30), Enter);

            Run(s1, "DIMBREAK", new[] { d1.Handle }, "Auto");
            List<DxfLine> lines1 = Entity<DxfRotatedDimension>(doc1, d1.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .ToList();
            Assert.True(lines1.Count >= 4, "DIMBREAK on shared *D block must not empty the picture.");

            // Case 2: DIMTEDIT Left on a dimension sharing a *D block places text at the same X as an unshared one.
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Start(doc2, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension unshared = Assert.Single(All<DxfRotatedDimension>(doc2.ModelSpace));
            Run(s2, "DIMTEDIT", new[] { unshared.Handle }, "Left");
            double expectedX = Entity<DxfRotatedDimension>(doc2, unshared.Handle).TextPosition.X;

            CadDocument doc3 = Blank();
            CadCommandSession s3 = Start(doc3, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension shared1 = Assert.Single(All<DxfRotatedDimension>(doc3.ModelSpace));
            var shared2 = (DxfRotatedDimension)shared1.Clone();
            shared2.DimBlock = shared1.DimBlock;
            doc3.ModelSpace.Block.AppendEntity(shared2);
            Run(s3, "DIMTEDIT", new[] { shared1.Handle }, "Left");
            double actualX = Entity<DxfRotatedDimension>(doc3, shared1.Handle).TextPosition.X;
            Assert.Equal(expectedX, actualX, 6);
        }

        [Fact]
        public void Row11_DimSpace_DegenerateAlignedBase_DoesNotThrowNullReferenceException()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(block);
            var degenerate = new DxfAlignedDimension(
                new GeoPoint3(10, 10, 0),
                new GeoPoint3(10, 10, 0),
                new GeoPoint3(10, 20, 0),
                string.Empty,
                null
            )
            {
                DimBlock = block,
            };
            document.ModelSpace.Block.AppendEntity(degenerate);
            CadCommandSession session = Start(document, "DLI", P(0, 0), P(50, 0), P(25, 20));
            DxfRotatedDimension other = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            Run(session, "DIMSPACE", new[] { degenerate.Handle }, new[] { other.Handle }, Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
        }

        [Fact]
        public void Row12_QDim_BaselineAfterRemovingAllPoints_DoesNotThrow()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(100, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(
                session,
                "QDIM",
                new[] { line.Handle },
                Enter,
                "Baseline",
                "Edit",
                P(0, 0),
                P(100, 0),
                Enter,
                P(50, 20)
            );
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Empty(All<DxfDimension>(document.ModelSpace));
        }

        [Fact]
        public void Row13_DimOverride_SkipsLockedLayerAndUsesSelected()
        {
            // Locked layer skips modification and reports "1 was on a locked layer.".
            CadDocument doc2 = Blank();
            LockedLayer(doc2, "LOCKED");
            CadCommandSession s2 = Start(doc2, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension d2 = Assert.Single(All<DxfRotatedDimension>(doc2.ModelSpace));
            d2.Layer = "LOCKED";
            Run(s2, "DIMOVERRIDE", "DIMSCALE", "2", Enter, new[] { d2.Handle }, Enter);
            Assert.Contains("1 was on a locked layer.", s2.History);
            Assert.Equal(1.0, Entity<DxfRotatedDimension>(doc2, d2.Handle).Dimscale, 9);
        }

        [Fact]
        public void Row14_DimInspect_ShortDimension_NeverReversesDimensionLinesOutsideExtensionLines()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable[document.Database.Dimstyle];
            style.Dimtad = 0;
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            document.Database.SetDimstyleData(style);

            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 0), P(15, 0), P(7.5, 10));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Run(session, "-DIMINSPECT", "Add", new[] { dim.Handle }, Enter, "Round", "INSPECT", "100%");

            List<DxfLine> onDimLine = Entity<DxfRotatedDimension>(document, dim.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l =>
                    !l.IsErased && Math.Abs(l.StartPoint.Y - 10.0) < 1E-9 && Math.Abs(l.EndPoint.Y - 10.0) < 1E-9
                )
                .ToList();
            Assert.All(onDimLine, l =>
            {
                Assert.True(l.StartPoint.X >= -1E-6 && l.StartPoint.X <= 15.0 + 1E-6);
                Assert.True(l.EndPoint.X >= -1E-6 && l.EndPoint.X <= 15.0 + 1E-6);
            });
        }

        [Fact]
        public void Row15_DcAngular_MatchesPickedQuadrantInsteadOfReflexAngle()
        {
            CadDocument document = Blank();
            Start(
                document,
                "LINE",
                P(10, 0),
                P(0, 0),
                Enter,
                "LINE",
                P(0, 0),
                P(0, 10),
                Enter,
                "DCANGULAR",
                P(5, 0),
                P(0, 5),
                P(5, 5),
                Enter
            );

            CadConstraintSet set = CadConstraints.Open(document, document.ModelSpace).Set;
            CadDimConstraint dim = Assert.Single(set.Dimensional);
            Assert.Equal(90.0, set.Parameter(dim.Name).Value, 6);
            DxfDimension shown = Assert.IsAssignableFrom<DxfDimension>(document.FindEntity(dim.DimensionHandle));
            Assert.StartsWith("ang1=90", shown.DimensionText, StringComparison.Ordinal);
        }

        [Fact]
        public void Row25_DimTEditDimSpaceDimBreak_RejectLockedLayerDimensions()
        {
            CadDocument document = Blank();
            LockedLayer(document, "LOCKED");
            CadCommandSession session = Start(
                document,
                "DLI",
                P(0, 0),
                P(50, 0),
                P(25, 20),
                "DLI",
                P(0, 0),
                P(50, 0),
                P(25, 40),
                "LINE",
                P(10, 0),
                P(10, 30),
                Enter
            );
            List<DxfRotatedDimension> dims = All<DxfRotatedDimension>(document.ModelSpace);
            DxfRotatedDimension lockedDim = dims[0];
            DxfRotatedDimension freeDim = dims[1];
            lockedDim.Layer = "LOCKED";
            double lockedTextXBefore = lockedDim.TextPosition.X;
            double lockedLineYBefore = lockedDim.DimLinePoint.Y;
            int lockedLinesBefore = lockedDim.DimBlock.OfType<DxfLine>().Count(l => !l.IsErased);

            // DIMTEDIT rejects locked dim.
            Run(session, "DIMTEDIT", new[] { lockedDim.Handle });
            Assert.False(session.IsRunning);
            Assert.Contains("1 was on a locked layer.", session.History);
            Assert.Equal(lockedTextXBefore, Entity<DxfRotatedDimension>(document, lockedDim.Handle).TextPosition.X, 9);

            // DIMSPACE rejects locked dim as target to space.
            Run(session, "DIMSPACE", new[] { freeDim.Handle }, new[] { lockedDim.Handle }, Enter, "10");
            Assert.DoesNotContain("Invalid Input.", session.History);
            Assert.Equal(lockedLineYBefore, Entity<DxfRotatedDimension>(document, lockedDim.Handle).DimLinePoint.Y, 9);

            // DIMSPACE allows locked dim as base (not modified) to space an unlocked target, as AutoCAD 2021 does.
            Run(session, "DIMSPACE", new[] { lockedDim.Handle }, new[] { freeDim.Handle }, Enter, "10");
            Assert.Equal(30.0, Entity<DxfRotatedDimension>(document, freeDim.Handle).DimLinePoint.Y, 6);

            // DIMBREAK rejects locked dim.
            Run(session, "DIMBREAK", new[] { lockedDim.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(
                lockedLinesBefore,
                Entity<DxfRotatedDimension>(document, lockedDim.Handle)
                    .DimBlock.OfType<DxfLine>()
                    .Count(l => !l.IsErased)
            );
        }
    }
}
