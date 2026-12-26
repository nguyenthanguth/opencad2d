using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What a command that changes an annotative dimension at a scale other than its default does to every scale.</summary>
    public class DimensionCurrentScaleCommandsTests
    {
        /// <summary>A dimension 2000 long of the scales 1:50 (the default) and 1:100, its words put at each.</summary>
        private static DxfDimension Made(out CadDocument document)
        {
            document = AnnotativeDimensionTests.Scaled();
            document.Database.Cannoscale = "1:50";
            CadCommandSession session = Run(Session(document), "DIMLINEAR", P(0, 0), P(2000, 0), P(1000, 400));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Run(Run(session, "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:100"), Enter);
            document.Database.Cannoscale = "1:100";
            Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, P(700, 400));
            document.Database.Cannoscale = "1:50";
            Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, P(1400, 400));
            return dimension;
        }

        private static DxfBlockTableRecord[] Blocks(CadDocument document, DxfDimension dimension) =>
            CadCommands
                .ReadAnnotationScaleContexts(dimension)
                .Select(c =>
                    document.Database.BlockTable[
                        CadCommands.ReadContextValues(c.Item, "AcDbDimensionObjectContextData", new[] { 2 })[2].Trim()
                    ]
                )
                .ToArray();

        private static string[] Words(CadDocument document, DxfDimension dimension) =>
            Blocks(document, dimension)
                .Select(b =>
                {
                    DxfMText m = Assert.Single(b.OfType<DxfMText>(), t => !t.IsErased);
                    return Math.Round(m.Location.X, 1) + "," + Math.Round(m.Location.Y, 1);
                })
                .ToArray();

        [Fact]
        public void DimbreakAtTheSecondScale_KeepsEveryScalesWordsAndBreaksEveryPicture()
        {
            DxfDimension dimension = Made(out CadDocument document);
            document.Database.Cannoscale = "1:100";
            document.ModelSpace.Block.AppendEntity(new DxfLine(P3(300, -100), P3(300, 800)));
            string[] before = Words(document, dimension);
            GeoPoint3 words = dimension.TextPosition;

            Run(Session(document), "DIMBREAK", new[] { dimension.Handle }, "Auto");

            Assert.Equal(before, Words(document, dimension));
            Assert.True((words - dimension.TextPosition).Length < 1e-6);

            foreach (DxfBlockTableRecord picture in Blocks(document, dimension))
            {
                // The line of each scale is in two pieces about the line at x = 300.
                Assert.DoesNotContain(picture.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                    Math.Min(l.StartPoint.X, l.EndPoint.X) < 299 && Math.Max(l.StartPoint.X, l.EndPoint.X) > 301
                );
            }
        }

        [Fact]
        public void VlaPutTextPosition_PutsTheWordsOfTheShownScaleAsDimtedit()
        {
            DxfDimension dimension = Made(out CadDocument document);
            document.Database.Cannoscale = "1:100";
            string[] before = Words(document, dimension);
            CadCommandSession session = Session(document);
            session.Feed("(vl-load-com)");
            session.Feed("(setq d (vlax-ename->vla-object (entlast)))");
            session.Feed("(vla-put-TextPosition d (vlax-3d-point 300.0 700.0 0.0))");

            Assert.Equal(before[0], Words(document, dimension)[0]);
            GeoPoint3 words = CadCommands.ShownWords(dimension);
            Assert.InRange(words.X, 299.999, 300.001);
            Assert.InRange(words.Y, 699.999, 700.001);
        }

        [Fact]
        public void VlaPutTextPosition_OnAnExtensionLineIsPushedOut()
        {
            CadDocument document = Blank();
            StandardCurrent(document.Database);
            CadCommandSession session = Run(Session(document), "DIMLINEAR", P(0, 0), P(40, 0), P(20, 10));
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            session.Feed("(vl-load-com)");
            session.Feed("(vla-put-TextPosition (vlax-ename->vla-object (entlast)) (vlax-3d-point 0.0 20.0 0.0))");

            // AutoCAD 2021's setpropertyvalue of TextPosition: the point pushed past the extension line, the line through it.
            Assert.True(dimension.TextPosition.X < 0.0);
            Assert.InRange(((DxfRotatedDimension)dimension).DimLinePoint.Y, 19.999, 20.001);
        }

        [Fact]
        public void TheWordsReadFromAnAnnotativeDimensionAreTheCurrentScales()
        {
            DxfDimension dimension = Made(out CadDocument document);
            document.Database.Cannoscale = "1:100";
            GeoPoint3 shown = CadCommands.ShownWords(dimension);
            document.Database.Cannoscale = "1:50";

            Assert.InRange(shown.X, 699.999, 700.001);
            Assert.InRange(CadCommands.ShownWords(dimension).X, 1399.999, 1400.001);
        }

        private static GeoPoint3 P3(double x, double y) => new GeoPoint3(x, y, 0);
    }
}
