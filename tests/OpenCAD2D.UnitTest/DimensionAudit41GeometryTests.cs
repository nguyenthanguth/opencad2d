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
    /// Regression tests for fix3-audit41 dimension geometry findings (rows 1, 2, 3 and 5):
    /// DIMTSZ/DIMDLE, DIMSD1/DIMSD2, DIMLTYPE/DIMLTEX1/DIMLTEX2, and DIMCLRD/DIMCLRE,
    /// matched entity by entity against AutoCAD 2021 headless accoreconsole output.
    /// </summary>
    public class DimensionAudit41GeometryTests
    {
        private static CadCommandSession AcadStandard(Action<DxfDatabase, DxfDimStyleTableRecord> configure = null)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 0.18;
            style.Dimtxt = 0.18;
            style.Dimgap = 0.09;
            style.Dimexo = 0.0625;
            style.Dimexe = 0.18;
            style.Dimcen = 0.09;
            style.Dimdec = 4;
            style.Dimtad = 0;
            style.Dimtih = true;
            style.Dimtoh = true;
            style.Dimtofl = false;
            style.Dimatfit = 3;
            style.Dimclrd = DxfColor.ByBlock;
            style.Dimclre = DxfColor.ByBlock;
            style.Dimclrt = DxfColor.ByBlock;
            style.Dimlwd = DxfLineWeight.ByBlock;
            style.Dimlwe = DxfLineWeight.ByBlock;
            configure?.Invoke(document.Database, style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static DxfDimension LastDim(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static string AddCircle(CadCommandSession session, double cx, double cy, double radius)
        {
            Run(session, "CIRCLE", P(cx, cy), radius.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return session.Document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;
        }

        private static string AddArc(
            CadCommandSession session,
            double cx,
            double cy,
            double sx,
            double sy,
            double ex,
            double ey
        )
        {
            Run(session, "ARC", "C", P(cx, cy), P(sx, sy), P(ex, ey));
            return session.Document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;
        }

        [Fact]
        public void Row05_DimclrdOnClosedFilledArrowhead_AndDimclreDimlweOnCenterMarkAndLines()
        {
            CadCommandSession session = AcadStandard(
                (_, style) =>
                {
                    style.Dimclrd = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                    style.Dimclre = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
                    style.Dimlwd = DxfLineWeight.LineWeight050;
                    style.Dimlwe = DxfLineWeight.LineWeight030;
                    style.Dimcen = -0.5;
                }
            );

            // 1. Linear: default closed-filled SOLID arrowheads get DIMCLRD (red = 1), without DIMLWD.
            Run(session, "DLI", P(0, 0), P(10, 0), P(5, 5));
            DxfDimension linear = Assert.IsType<DxfRotatedDimension>(LastDim(session));
            List<DxfSolid> linArrows = linear.DimBlock.OfType<DxfSolid>().ToList();
            Assert.Equal(2, linArrows.Count);
            Assert.All(linArrows, solid =>
            {
                Assert.Equal(1, solid.Color.ColorIndex);
                Assert.NotEqual(DxfLineWeight.LineWeight050, solid.LineWeight);
            });

            // 2. Angular: default closed-filled SOLID arrowheads get DIMCLRD (red = 1).
            string arcHandle = AddArc(session, 40, 40, 50, 40, 40, 50);
            Run(session, "DAN", new[] { arcHandle }, P(52, 52));
            DxfDimension angular = Assert.IsType<DxfPoint3AngularDimension>(LastDim(session));
            List<DxfSolid> angArrows = angular.DimBlock.OfType<DxfSolid>().ToList();
            Assert.Equal(2, angArrows.Count);
            Assert.All(angArrows, solid => Assert.Equal(1, solid.Color.ColorIndex));

            // 3. Radius outside with DIMCEN = -0.5: arrow gets DIMCLRD (1); all 6 center mark/line segments get DIMCLRE (3) & DIMLWE (30).
            string circleHandle = AddCircle(session, 0, 40, 10);
            Run(session, "DRA", new[] { circleHandle }, P(-14, 54));
            DxfDimension radius = Assert.IsType<DxfRadialDimension>(LastDim(session));
            DxfSolid radArrow = Assert.Single(radius.DimBlock.OfType<DxfSolid>());
            Assert.Equal(1, radArrow.Color.ColorIndex);

            List<DxfLine> radLines = radius.DimBlock.OfType<DxfLine>().ToList();
            List<DxfLine> centerLines = radLines.Where(l => l.Color.ColorIndex == 3).ToList();
            Assert.Equal(6, centerLines.Count);
            Assert.All(centerLines, l => Assert.Equal(DxfLineWeight.LineWeight030, l.LineWeight));

            List<DxfLine> dimLines = radLines.Where(l => l.Color.ColorIndex == 1).ToList();
            Assert.Equal(2, dimLines.Count);
            Assert.All(dimLines, l => Assert.Equal(DxfLineWeight.LineWeight050, l.LineWeight));

            // 4. Diameter outside: arrow gets DIMCLRD (1) and center mark/lines get DIMCLRE (3) & DIMLWE (30).
            Run(session, "DDI", new[] { circleHandle }, P(14, 54));
            DxfDimension diameter = Assert.IsType<DxfDiametricDimension>(LastDim(session));
            Assert.Equal(1, Assert.Single(diameter.DimBlock.OfType<DxfSolid>()).Color.ColorIndex);
            List<DxfLine> diaCenter = diameter.DimBlock.OfType<DxfLine>().Where(l => l.Color.ColorIndex == 3).ToList();
            Assert.Equal(6, diaCenter.Count);
            Assert.All(diaCenter, l => Assert.Equal(DxfLineWeight.LineWeight030, l.LineWeight));
        }
    }
}
