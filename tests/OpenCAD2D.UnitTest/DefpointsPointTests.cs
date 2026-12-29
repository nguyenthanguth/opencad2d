using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A POINT on the layer Defpoints, measured in AutoCAD 2021 (2026-12-29, the screen by WMFOUT): a dot whatever PDMODE and
    /// PDSIZE are, the definition points of a dimension among them. The layer is the point's own; every other point follows
    /// the point style wherever it stands. PDMODE 35 (a cross with a circle) and PDSIZE 10 throughout: a mark has an arc of
    /// radius 5 and two lines, a dot is one chain of one vertex.
    /// </summary>
    public sealed class DefpointsPointTests : IDisposable
    {
        private const double Size = 10.0;
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c65-" + Guid.NewGuid().ToString("N"));

        public DefpointsPointTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // The point style is set before the document is made of the drawing, as a file read has it.
        private static CadDocument Styled(int pdmode = 35, double pdsize = Size)
        {
            var database = new DxfDatabase("AC1027") { Pdmode = pdmode, Pdsize = pdsize };
            database.Limmax = new GeoPoint2(420.0, 297.0);
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Defpoints", IsPlottable = false });
            return CadDocument.From(database, "points.dxf");
        }

        private static DxfDBPoint Point(DxfBlockTableRecord owner, double x, double y, string layer)
        {
            var point = new DxfDBPoint(new GeoPoint3(x, y, 0));
            owner.AppendEntity(point);
            point.Layer = layer;
            return point;
        }

        private static DxfBlockTableRecord Block(DxfDatabase database, string name, params string[] layers)
        {
            var block = new DxfBlockTableRecord { Name = name };
            database.BlockTable.Add(block);

            for (int i = 0; i < layers.Length; i++)
            {
                Point(block, 20.0 * i, 0, layers[i]);
            }

            return block;
        }

        private static DxfBlockReference Insert(CadDocument document, DxfBlockTableRecord block, double x, double y)
        {
            var reference = new DxfBlockReference(new GeoPoint3(x, y, 0), block);
            document.Database.ModelSpace.AppendEntity(reference);
            return reference;
        }

        private static List<DisplayItem2> Drawn(CadDocument document) =>
            document.GetDisplay(document.ModelSpace).Items.ToList();

        private static bool IsDotAt(DisplayItem2 item, double x, double y) =>
            item is DisplayPolyline2 chain
            && chain.Xy.Count == 2
            && Math.Abs(chain.Xy[0] - x) < 1E-6
            && Math.Abs(chain.Xy[1] - y) < 1E-6;

        private static bool IsCircleAt(DisplayItem2 item, double x, double y, double radius) =>
            item is DisplayArc2 arc
            && Math.Abs(arc.Cx - x) < 1E-6
            && Math.Abs(arc.Cy - y) < 1E-6
            && Math.Abs(arc.Radius - radius) < 1E-6;

        private static void Dot(IReadOnlyList<DisplayItem2> items, double x, double y)
        {
            Assert.Contains(items, i => IsDotAt(i, x, y));
            Assert.DoesNotContain(items, i => IsCircleAt(i, x, y, Size / 2));
        }

        private static void Mark(IReadOnlyList<DisplayItem2> items, double x, double y, double radius = Size / 2) =>
            Assert.Contains(items, i => IsCircleAt(i, x, y, radius));

        [Fact]
        public void APointInASpaceIsAMarkOnAnyLayerAndADotOnDefpoints_WhateverTheCaseOfItsName()
        {
            CadDocument document = Styled();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "NOPLOT", IsPlottable = false });
            Point(document.Database.ModelSpace, 0, 0, "0");
            Point(document.Database.ModelSpace, 100, 0, "NOPLOT");
            Point(document.Database.ModelSpace, 200, 0, "DEFPOINTS");

            List<DisplayItem2> drawn = Drawn(document);

            Mark(drawn, 0, 0);
            Mark(drawn, 100, 0);
            Dot(drawn, 200, 0);
            Assert.Equal(7, drawn.Count);
        }

        [Fact]
        public void APointInPaperSpaceOnDefpointsIsADot()
        {
            CadDocument document = Styled();
            CadSpace sheet = document.Spaces.First(s => !s.IsModel);
            DxfBlockTableRecord record = sheet.Block;
            Point(record, 0, 0, "0");
            Point(record, 100, 0, "Defpoints");

            List<DisplayItem2> drawn = document.GetDisplay(sheet).Items.ToList();

            Mark(drawn, 0, 0);
            Dot(drawn, 100, 0);
        }

        [Fact]
        public void APointOnDefpointsIsADotEvenWherePdmodeOneShowsNoPoint_AndAtARelativeSize()
        {
            CadDocument document = Styled(1);
            Point(document.Database.ModelSpace, 0, 0, "0");
            Point(document.Database.ModelSpace, 100, 0, "Defpoints");
            CadDocument relative = Styled(35, -5.0);
            Point(relative.Database.ModelSpace, 100, 0, "Defpoints");

            Assert.True(IsDotAt(Assert.Single(Drawn(document)), 100, 0));
            Assert.True(IsDotAt(Assert.Single(Drawn(relative)), 100, 0));
        }

        [Fact]
        public void InABlockItIsThePointsOwnLayerThatCounts()
        {
            CadDocument document = Styled();
            DxfDatabase database = document.Database;
            DxfBlockTableRecord pair = Block(database, "PB", "0", "Defpoints");
            var nest = new DxfBlockTableRecord { Name = "PBN" };
            database.BlockTable.Add(nest);
            nest.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), pair));
            Insert(document, pair, 0, 0);
            Insert(document, nest, 0, 100);
            // A point on layer 0 in a block inserted on Defpoints keeps its mark.
            Insert(document, Block(database, "P0", "0"), 0, 200).Layer = "Defpoints";

            List<DisplayItem2> drawn = Drawn(document);

            Mark(drawn, 0, 0);
            Dot(drawn, 20, 0);
            Mark(drawn, 0, 100);
            Dot(drawn, 20, 100);
            Mark(drawn, 0, 200);
        }

        [Fact]
        public void AnArrayItemShowsTheMarkAsABlocksPointDoes()
        {
            CadDocument document = Styled();
            Insert(document, Block(document.Database, "U9", "0"), 0, 0);
            DxfDBPoint point = Point(document.Database.ModelSpace, 100, 0, "0");
            Run(Session(document), "ARRAYRECT", new[] { point.Handle }, Enter, Enter);

            List<DisplayItem2> drawn = Drawn(document);

            Mark(drawn, 0, 0);
            Mark(drawn, 100, 0);
        }

        [Fact]
        public void InAReferenceAPointOnDefpointsIsADotAndAnotherTakesTheHostsStyle()
        {
            DxfDatabase child = CadTemplate.CreateMetric();
            child.Pdmode = 66;
            child.LayerTable.Add(new DxfLayerTableRecord { Name = "Defpoints" });
            Point(child.ModelSpace, 0, 0, "0");
            Point(child.ModelSpace, 100, 0, "Defpoints");
            child.Save(Path.Combine(_folder, "child.dxf"));
            DxfDatabase host = CadTemplate.CreateMetric();
            host.Pdmode = 35;
            host.Pdsize = Size;
            host.ModelSpace.AppendEntity(
                new DxfBlockReference(GeoPoint3.Origin, host.AttachXref(".\\child.dxf", "child"))
            );
            host.Save(Path.Combine(_folder, "host.dxf"));

            List<DisplayItem2> drawn = Drawn(CadDocument.Open(Path.Combine(_folder, "host.dxf")));

            Mark(drawn, 0, 0);
            Dot(drawn, 100, 0);
        }

        /// <summary>Each dimension command, the points of whose picture are all on Defpoints.</summary>
        [Theory]
        [InlineData("DIMLINEAR")]
        [InlineData("DIMALIGNED")]
        [InlineData("ANGULAR2")]
        [InlineData("ANGULAR3")]
        [InlineData("DIMRADIUS")]
        [InlineData("DIMDIAMETER")]
        [InlineData("DIMORDINATE")]
        [InlineData("DIMARC")]
        [InlineData("DIMJOGGED")]
        [InlineData("ANNOTATIVE")]
        public void TheDefinitionPointsOfADimensionAreDots(string kind)
        {
            CadDocument document = Styled();
            DxfDimension dimension = Make(document, kind);

            AssertDots(document, dimension);
        }

        private static DxfDimension Make(CadDocument document, string kind)
        {
            DxfBlockTableRecord model = document.Database.ModelSpace;
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 300.0);
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 300.0, 0.0, Math.PI / 2);
            var one = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(600, 0, 0));
            var two = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(500, 500, 0));
            model.AppendEntity(circle);
            model.AppendEntity(arc);
            model.AppendEntity(one);
            model.AppendEntity(two);

            if (kind == "ANNOTATIVE")
            {
                document.Database.Dimstyle = "Annotative";
            }

            CadCommandSession session = Session(document);

            switch (kind)
            {
                case "DIMALIGNED":
                    Run(session, "DIMALIGNED", P(1000, 0), P(1600, 200), P(1200, 500));
                    break;
                case "ANGULAR2":
                    Run(session, "DIMANGULAR", new[] { one.Handle }, new[] { two.Handle }, P(400, 150));
                    break;
                case "ANGULAR3":
                    Run(session, "DIMANGULAR", Enter, P(1000, 0), P(1600, 0), P(1400, 500), P(1500, 200));
                    break;
                case "DIMRADIUS":
                case "DIMDIAMETER":
                    Run(session, kind, new[] { circle.Handle }, P(500, 200));
                    break;
                case "DIMORDINATE":
                    Run(session, "DIMORDINATE", P(1000, 1000), P(1100, 1600));
                    break;
                case "DIMARC":
                    Run(session, "DIMARC", new[] { arc.Handle }, P(400, 400));
                    break;
                case "DIMJOGGED":
                    Run(session, "DIMJOGGED", new[] { circle.Handle }, P(-500, -500), P(600, 200), P(-100, -100));
                    break;
                default:
                    Run(session, "DIMLINEAR", P(1000, 0), P(1600, 0), P(1300, 400));
                    break;
            }

            Assert.False(session.IsRunning);
            return All<DxfDimension>(document.ModelSpace).Single();
        }

        private static List<GeoPoint3> AssertDots(CadDocument document, DxfDimension dimension)
        {
            List<GeoPoint3> points = dimension.DimBlock.OfType<DxfDBPoint>().Select(p => p.Position).ToList();
            Assert.NotEmpty(points);
            List<DisplayItem2> own = Drawn(document).Where(i => i.Handle == dimension.Handle).ToList();

            foreach (GeoPoint3 p in points)
            {
                Dot(own, p.X, p.Y);
            }

            return points;
        }

        [Fact]
        public void PointsMovedOffDefpointsShowThePointStyle_AndUndoMakesThemDotsAgain()
        {
            CadDocument document = Styled();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "PTS" });
            DxfDBPoint point = Point(document.Database.ModelSpace, 0, 2000, "Defpoints");
            DxfDimension dimension = Make(document, "DIMLINEAR");
            Dot(Drawn(document), 0, 2000);

            Run(Session(document), "CHPROP", new[] { point.Handle }, Enter, "LAyer", "PTS", Enter);
            Mark(Drawn(document), 0, 2000);

            Assert.True(document.Undo());
            Dot(Drawn(document), 0, 2000);
            Assert.True(document.Redo());
            Mark(Drawn(document), 0, 2000);

            // A *D block inserted as a plain block, its points on a layer of another name: marks.
            DxfBlockTableRecord picture = document.Database.BlockTable[dimension.DimBlock.Name];

            foreach (DxfDBPoint node in picture.OfType<DxfDBPoint>().ToList())
            {
                node.Layer = "PTS";
            }

            Insert(document, picture, 0, 3000);
            // Added behind the back of the display the document keeps, so drawn by a builder of its own.
            Mark(
                new DisplayBuilder(document.Database, document)
                    .Build(document.Database.ModelSpace, true)
                    .Items.ToList(),
                1000,
                3000
            );
        }

        [Fact]
        public void TheRenamedLayerIsNotDefpointsAnyLonger()
        {
            CadDocument document = Styled();
            Point(document.Database.ModelSpace, 0, 0, "Defpoints");
            Dot(Drawn(document), 0, 0);

            Run(Session(document), "-RENAME", "LAyer", "Defpoints", "DP2");

            Assert.Equal("DP2", All<DxfDBPoint>(document.ModelSpace).Single().Layer);
            Mark(Drawn(document), 0, 0);
            Assert.True(document.Undo());
            Dot(Drawn(document), 0, 0);
        }

        [Fact]
        public void APointInADimensionsOwnArrowBlockShowsTheMarkScaledWithTheArrow()
        {
            CadDocument document = Styled();
            DxfBlockTableRecord arrow = Block(document.Database, "PTARROW");
            Point(arrow, -2, 1, "0");
            foreach (
                string[] variable in new[]
                {
                    new[] { "DIMBLK", "PTARROW" },
                    new[] { "DIMASZ", "10" },
                    new[] { "DIMSCALE", "1" },
                }
            )
            {
                Run(Session(document), variable[0], variable[1]);
            }

            Run(Session(document), "DIMLINEAR", P(0, 0), P(600, 0), P(300, 400));
            DxfDimension dimension = All<DxfDimension>(document.ModelSpace).Single();
            DxfBlockReference[] arrows = dimension.DimBlock.OfType<DxfBlockReference>().ToArray();
            Assert.Equal(2, arrows.Length);
            List<DisplayItem2> drawn = Drawn(document);

            foreach (DxfBlockReference head in arrows)
            {
                double sin = Math.Sin(head.Rotation),
                    cos = Math.Cos(head.Rotation);
                double s = head.ScaleFactors.X;
                Mark(
                    drawn,
                    head.Position.X + s * (-2 * cos - sin),
                    head.Position.Y + s * (-2 * sin + cos),
                    Size / 2 * s
                );
            }

            AssertDots(document, dimension);
        }

        [Fact]
        public void APointInALeadersArrowBlockShowsTheMark()
        {
            CadDocument document = Styled();
            DxfBlockTableRecord arrow = Block(document.Database, "PTARROW");
            Point(arrow, -2, 1, "0");
            foreach (
                string[] variable in new[]
                {
                    new[] { "DIMLDRBLK", "PTARROW" },
                    new[] { "DIMASZ", "10" },
                    new[] { "DIMSCALE", "1" },
                }
            )
            {
                Run(Session(document), variable[0], variable[1]);
            }

            Run(Session(document), "LEADER", P(0, 0), P(200, 0), Enter, Enter, "None");

            // The arrow block stands at the tip turned about, its x axis from the second vertex to the first: (-2, 1) scaled
            // by 10 lands at (20, -10), and the point's circle of radius 5 in the block is one of 50.
            Mark(Drawn(document), 20, -10, 50.0);
        }

        [Fact]
        public void APointInAMultileadersBlockFollowsItsOwnLayer()
        {
            CadDocument plain = BlankWithMLeaderStyle();
            plain.Database.Pdmode = 35;
            plain.Database.Pdsize = Size;
            CadDocument document = CadDocument.From(plain.Database, "mleader.dxf");
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Defpoints" });
            DxfBlockTableRecord pair = Block(document.Database, "PBM", "0", "Defpoints");
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            style.ContentType = DxfContentType.BlockContent;
            style.Block = pair;
            Run(Session(document), "MLD", P(-60, 20), P(-45, 25));
            DxfMLeader made = All<DxfMLeader>(document.ModelSpace).Single();
            made.BlockContent = pair;
            made.BlockPosition = new GeoPoint3(-40, 25, 0);
            made.BlockScale = new GeoVector3(1, 1, 1);

            List<DisplayItem2> drawn = Drawn(document);

            Mark(drawn, -40, 25);
            Dot(drawn, -20, 25);
        }

        [Fact]
        public void APointInATableCellsBlockFollowsItsOwnLayer()
        {
            CadDocument document = Styled();
            DxfBlockTableRecord pair = Block(document.Database, "PB", "0", "Defpoints");
            var table = new DxfTable(GeoPoint3.Origin, 1, 1, 100.0, 100.0);
            document.Database.ModelSpace.AppendEntity(table);
            var cell = new DxfBlockReference(new GeoPoint3(10, -50, 0), pair);

            List<DisplayItem2> drawn = new DisplayBuilder(document.Database, document)
                .BuildTable(table, new DxfEntity[] { cell })
                .ToList();

            Mark(drawn, 10, -50);
            Dot(drawn, 30, -50);
        }

        [Fact]
        public void TheDimensionDrawnBesideTheCursorShowsDots()
        {
            CadDocument document = Styled();
            DxfDimension dimension = Make(document, "DIMLINEAR");

            // What MOVE and a grip draw of a dimension: the entity alone, moved.
            IReadOnlyList<DisplayItem2> preview = new DisplayBuilder(document.Database, document).BuildLoose(
                new DxfEntity[] { dimension }
            );

            foreach (DxfDBPoint node in dimension.DimBlock.OfType<DxfDBPoint>())
            {
                Dot(preview, node.Position.X, node.Position.Y);
            }
        }

        [Fact]
        public void AnExplodedDimensionLeavesNoPoint()
        {
            CadDocument document = Styled();
            DxfDimension dimension = Make(document, "DIMLINEAR");

            Run(Session(document), "EXPLODE", new[] { dimension.Handle }, Enter);

            Assert.Empty(All<DxfDimension>(document.ModelSpace));
            Assert.Empty(All<DxfDBPoint>(document.ModelSpace));
        }

        [Fact]
        public void ADimensionIsPickedAtItsPointAndNoLongerWhereAMarkWouldBe_AndNodeSnapsThere()
        {
            CadDocument document = Styled();
            DxfDimension dimension = Make(document, "DIMLINEAR");
            var index = new PickIndex(document.GetDisplay(document.ModelSpace));

            // The first origin (1000, 0): the extension line starts above it, the mark of PDMODE 35 would reach (1005, 0).
            Assert.Equal(new[] { dimension.Handle }, index.Pick(1000, 0, 0.5));
            Assert.Empty(index.Pick(1005, 0, 0.5));
            Assert.Empty(index.Pick(1000 - 7.07, -7.07, 0.5));
            var snap = new ObjectSnap(Tight) { Modes = CadSnapModes.Node, IsOn = true };
            CadSnapResult node = snap.Snap(index, P(1001, 1), 5.0);
            Assert.Equal(CadSnapKind.Node, node.Kind);
            Assert.Equal(0.0, node.Point.DistanceTo(P(1000, 0)), 9);
        }

        [Fact]
        public void APointOnDefpointsAddsNothingButItsPlaceToTheExtents()
        {
            CadDocument document = Styled(35, 100.0);
            Point(document.Database.ModelSpace, 0, 0, "Defpoints");
            Point(document.Database.ModelSpace, 900, 800, "Defpoints");
            CadCommandSession session = Session(document);
            session.View = new CadView(800, 600);

            Run(session, "ZOOM", "E");

            Assert.Equal(900.0, document.Database.Extmax.X, 6);
            Assert.Equal(800.0, document.Database.Extmax.Y, 6);
            Assert.Equal(0.0, document.Database.Extmin.X, 6);
        }

        [Fact]
        public void APointOfABlockOnDefpointsIsCulledAsADot()
        {
            CadDocument document = Styled(35, -5.0);
            document.PointViewHeight = 1000.0;
            Insert(document, Block(document.Database, "PB", "Defpoints"), 10, 20);
            DisplayItem2 dot = Assert.Single(Drawn(document));

            Assert.True(IsDotAt(dot, 10, 20));
        }
    }
}
