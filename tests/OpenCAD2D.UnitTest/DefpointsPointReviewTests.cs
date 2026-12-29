using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dots of points on Defpoints as a layer changes under a display list already made (which is mended, not built
    /// again), with U and REDO, and what else was not in <see cref="DefpointsPointTests"/>: the layer's name in a bound
    /// reference, the layer off or frozen, and the plot. PDMODE 35 and PDSIZE 10, as in <see cref="DefpointsPointTests"/>.
    /// </summary>
    public sealed class DefpointsPointReviewTests
    {
        private const double Size = 10.0;

        internal static CadDocument Styled(params string[] layers)
        {
            var database = new DxfDatabase("AC1027") { Pdmode = 35, Pdsize = Size };

            foreach (string name in layers)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }

            return CadDocument.From(database, "points.dxf");
        }

        internal static DxfDBPoint Point(DxfBlockTableRecord owner, double x, double y, string layer)
        {
            var point = new DxfDBPoint(new GeoPoint3(x, y, 0));
            owner.AppendEntity(point);
            point.Layer = layer;
            return point;
        }

        // A point on the layer in model space at (0, 0), in a block inserted at (0, 100), and in a block in a block at (0, 200).
        private static DxfDBPoint Three(CadDocument document, string layer)
        {
            DxfDatabase database = document.Database;
            var block = new DxfBlockTableRecord { Name = "PB" };
            database.BlockTable.Add(block);
            Point(block, 0, 0, layer);
            var nest = new DxfBlockTableRecord { Name = "PBN" };
            database.BlockTable.Add(nest);
            nest.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, block));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 100, 0), block));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 200, 0), nest));
            return Point(database.ModelSpace, 0, 0, layer);
        }

        private static List<DisplayItem2> Drawn(CadDocument document) =>
            document.GetDisplay(document.ModelSpace).Items.ToList();

        private static bool Marked(CadDocument document, double x, double y) =>
            Drawn(document)
                .OfType<DisplayArc2>()
                .Any(a =>
                    Math.Abs(a.Cx - x) < 1E-6 && Math.Abs(a.Cy - y) < 1E-6 && Math.Abs(a.Radius - Size / 2) < 1E-6
                );

        internal static bool Dotted(CadDocument document, double x, double y) =>
            !Marked(document, x, y)
            && Drawn(document)
                .OfType<DisplayPolyline2>()
                .Any(p => p.Count == 1 && Math.Abs(p.VertexX(0) - x) < 1E-6 && Math.Abs(p.VertexY(0) - y) < 1E-6);

        private static void All3(CadDocument document, bool dots)
        {
            foreach (double y in new[] { 0.0, 100.0, 200.0 })
            {
                Assert.True(dots ? Dotted(document, 0, y) : Marked(document, 0, y), $"at (0, {y}), dots {dots}");
            }
        }

        [Fact]
        public void ALayerRenamedIntoDefpointsTurnsItsPointsIntoDots_InBlocksToo_AndUndoBack()
        {
            CadDocument document = Styled("PTS");
            Three(document, "PTS");
            All3(document, false);

            Run(Session(document), "-RENAME", "LAyer", "PTS", "Defpoints");

            All3(document, true);
            Assert.True(document.Undo());
            All3(document, false);
            Assert.True(document.Redo());
            All3(document, true);
        }

        [Fact]
        public void DefpointsRenamedAwayTurnsTheDotsOfBlocksIntoMarks_AndUndoBack()
        {
            CadDocument document = Styled("Defpoints");
            Three(document, "Defpoints");
            All3(document, true);

            Run(Session(document), "-RENAME", "LAyer", "Defpoints", "DP2");

            All3(document, false);
            Assert.True(document.Undo());
            All3(document, true);
            Assert.True(document.Redo());
            All3(document, false);
        }

        // The drawing has no Defpoints until the dimension puts its points on it, and its list is made before.
        [Theory]
        [InlineData("-RENAME")]
        [InlineData("ENTMOD")]
        public void ADimensionsPointsFollowTheRenameOfTheirLayer(string way)
        {
            CadDocument document = Styled();
            Assert.Empty(Drawn(document));
            Run(Session(document), "DIMLINEAR", P(1000, 0), P(1600, 0), P(1300, 400));
            Assert.True(Dotted(document, 1000, 0));

            if (way == "ENTMOD")
            {
                Session(document)
                    .Feed(
                        "(entmod (subst (cons 2 \"DP2\") (cons 2 \"Defpoints\") (entget (tblobjname \"LAYER\" \"Defpoints\"))))"
                    );
            }
            else
            {
                Run(Session(document), "-RENAME", "LAyer", "Defpoints", "DP2");
            }

            Assert.True(Marked(document, 1000, 0));
            Assert.True(document.Undo());
            Assert.True(Dotted(document, 1000, 0));
            Assert.True(document.Redo());
            Assert.True(Marked(document, 1000, 0));
        }

        [Theory]
        [InlineData("PROPERTIES")]
        [InlineData("CHPROP")]
        [InlineData("ENTMOD")]
        public void APointsOwnLayerChangedChangesItsLook_AndUndoBack(string way)
        {
            CadDocument document = Styled("PTS", "Defpoints");
            DxfDBPoint point = Point(document.Database.ModelSpace, 0, 0, "PTS");
            Assert.True(Marked(document, 0, 0));

            foreach (string layer in new[] { "Defpoints", "PTS" })
            {
                if (way == "PROPERTIES")
                {
                    Assert.True(CadPropertyEditor.Set(document, new[] { point.Handle }, "Layer", layer).Succeeded);
                }
                else if (way == "CHPROP")
                {
                    Run(Session(document), "CHPROP", new[] { point.Handle }, Enter, "LAyer", layer, Enter);
                }
                else
                {
                    Session(document)
                        .Feed(
                            $"(entmod (subst (cons 8 \"{layer}\") (assoc 8 (entget (handent \"{point.Handle}\"))) "
                                + $"(entget (handent \"{point.Handle}\"))))"
                        );
                }

                bool dot = layer == "Defpoints";
                Assert.True(dot ? Dotted(document, 0, 0) : Marked(document, 0, 0), layer);
                Assert.True(document.Undo());
                Assert.True(dot ? Marked(document, 0, 0) : Dotted(document, 0, 0), layer + " undone");
                Assert.True(document.Redo());
                Assert.True(dot ? Dotted(document, 0, 0) : Marked(document, 0, 0), layer + " redone");
            }
        }

        [Fact]
        public void APdmodeChangedLeavesTheDotsOfDefpoints()
        {
            CadDocument document = Styled("Defpoints");
            Point(document.Database.ModelSpace, 0, 0, "Defpoints");
            Assert.True(Dotted(document, 0, 0));

            foreach (string mode in new[] { "34", "1", "0", "66" })
            {
                Run(Session(document), "PDMODE", mode);
                Assert.True(Dotted(document, 0, 0), "PDMODE " + mode);
                Assert.Single(Drawn(document));
            }
        }

        // AutoCAD 2021 (accoreconsole, 2026-12-29, PDMODE 35): a point on x$0$Defpoints, the layer a bound reference leaves,
        // and one on Defpoints2 are marks.
        [Fact]
        public void OnlyTheNameItselfOrAReferencesIsDefpoints()
        {
            CadDocument document = Styled("x$0$Defpoints", "Defpoints2");
            Point(document.Database.ModelSpace, 0, 0, "x$0$Defpoints");
            Point(document.Database.ModelSpace, 100, 0, "Defpoints2");

            Assert.True(Marked(document, 0, 0));
            Assert.True(Marked(document, 100, 0));
        }

        [Fact]
        public void APointMovedOffDefpointsPlotsItsMark_AndOneOnDefpointsDoesNotPlot()
        {
            CadDocument document = Styled("PTS", "Defpoints");
            Point(document.Database.ModelSpace, 0, 0, "Defpoints");
            DxfDBPoint moved = Point(document.Database.ModelSpace, 100, 0, "Defpoints");
            Assert.True(CadPropertyEditor.Set(document, new[] { moved.Handle }, "Layer", "PTS").Succeeded);

            List<DisplayItem2> plotted = document
                .GetPlotDisplay(document.ModelSpace, true)
                .Items.Where(i => !i.IsNotPlotted)
                .ToList();

            // The mark of the point moved, a circle and two lines, and nothing of the one left.
            Assert.Equal(3, plotted.Count);
            Assert.All(plotted, i => Assert.Equal(moved.Handle, i.Handle));
        }

        // At PDMODE 1 a point shows nothing and the culling of a clipped block takes it for empty; one on Defpoints is not.
        [Fact]
        public void AtPdmodeOneADotOfAClippedBlockIsNotCulledAway()
        {
            CadDocument document = Styled("Defpoints");
            Run(Session(document), "PDMODE", "1");
            var block = new DxfBlockTableRecord { Name = "PB" };
            document.Database.BlockTable.Add(block);
            Point(block, 0, 0, "Defpoints");
            var outer = new DxfBlockTableRecord { Name = "PBO" };
            document.Database.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, block));
            var insert = new DxfBlockReference(GeoPoint3.Origin, outer);
            document.Database.ModelSpace.AppendEntity(insert);

            Run(Session(document), "XCLIP", new[] { insert.Handle }, Enter, "New", "Rectangular", P(-5, -5), P(5, 5));

            Assert.Contains(Drawn(document), i => i is DisplayPolyline2 p && p.Count == 1 && p.BlockClip != null);
        }
    }

    /// <summary>The dot of a point whose layer is off or frozen, in a picture; alone, since a picture sets the measure of letters.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class DefpointsHiddenLayerPictureTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DefpointsOffOrFrozenShowsNoDot(bool frozen)
        {
            CadDocument document = DefpointsPointReviewTests.Styled("Defpoints");
            DefpointsPointReviewTests.Point(document.Database.ModelSpace, 0, 0, "Defpoints");
            Assert.True(DefpointsPointReviewTests.Dotted(document, 0, 0));

            Run(Session(document), "-LAYER", frozen ? "Freeze" : "OFf", "Defpoints", Enter);

            Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;
            CadRenderImage image;

            try
            {
                image = CadRender.Draw(
                    document,
                    new CadRenderOptions
                    {
                        Width = 100,
                        Height = 100,
                        Box = new DisplayBox(-5, -5, 5, 5),
                    }
                );
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = measure;
            }

            byte[] rgb = image.Rgb;

            for (int i = 0; i < rgb.Length; i += 3)
            {
                Assert.True(rgb[i] == rgb[0] && rgb[i + 1] == rgb[1] && rgb[i + 2] == rgb[2]);
            }
        }
    }
}
