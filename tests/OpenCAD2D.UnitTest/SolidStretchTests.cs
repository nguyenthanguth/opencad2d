using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>STRETCH of solids and regions by their stretch points, as AutoCAD 2021 moves them whole.</summary>
    public class SolidStretchTests
    {
        private static CadCommandSession Start(DxfDatabase database) =>
            Session(CadDocument.From(database, "solids.dxf"));

        private static double Left(CadCommandSession session) =>
            session.Document.ModelSpace.Block.Single().GeometricExtents.Min.X;

        private static void Stretch(CadCommandSession session, string first, string second) =>
            Run(session, "STRETCH", "C", first, second, Enter, "0,0", "5,0");

        [Theory]
        [InlineData("-12,-12", "-8,-8", -5)]
        [InlineData("-2,-12", "2,-8", -10)]
        public void Stretch_ABoxGoesWholeByACorner_NotByTheMiddleOfAnEdge(string first, string second, double left)
        {
            CadCommandSession session = Start(SolidSamples.Drawing(SolidSamples.Box));

            Stretch(session, first, second);

            Assert.Equal(left, Left(session), 6);
        }

        [Fact]
        public void Stretch_ARegionEdgedByASplineGoesByItsStart()
        {
            CadCommandSession session = Start(SolidSamples.Drawing("REGION", new[] { SolidSamples.SplineRegion }));
            double left = Left(session);

            Stretch(session, "3399,-1", "3401,1");

            Assert.Equal(left + 5, Left(session), 6);
            Assert.DoesNotContain(session.History, line => line == "0 found");
        }
    }
}
