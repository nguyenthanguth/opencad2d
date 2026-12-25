using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Dimensions with one of their two dimension lines suppressed (DIMSD1, DIMSD2), the lines of their pictures as AutoCAD
    /// 2021 drew them in accoreconsole under ISO-25: with the arrowheads outside, the line between the extension lines is
    /// kept as far as the words over it reach, and a jogged radius keeps the line from the back of its jog.
    /// </summary>
    public class DimensionSuppressedLineAcadTests
    {
        private static CadCommandSession Iso(bool first)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "iso.dxf");
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimexe = 1.25;
            style.Dimexo = 0.625;
            style.Dimdec = 2;
            style.Dimzin = 8;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            style.Dimsd1 = first;
            style.Dimsd2 = !first;
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static List<DxfLine> Lines(CadCommandSession session) =>
            session
                .Document.ModelSpace.Block.OfType<DxfDimension>()
                .Last()
                .DimBlock.OfType<DxfLine>()
                .Where(line => !line.IsErased)
                .ToList();

        private static void Has(List<DxfLine> lines, double x1, double y1, double x2, double y2)
        {
            bool At(GeoPoint3 p, double x, double y) => Math.Abs(p.X - x) < 0.05 && Math.Abs(p.Y - y) < 0.05;

            Assert.True(
                lines.Any(l =>
                    At(l.StartPoint, x1, y1) && At(l.EndPoint, x2, y2)
                    || At(l.StartPoint, x2, y2) && At(l.EndPoint, x1, y1)
                ),
                string.Join(
                    "; ",
                    lines.Select(l =>
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "({0:0.###}, {1:0.###})-({2:0.###}, {3:0.###})",
                            l.StartPoint.X,
                            l.StartPoint.Y,
                            l.EndPoint.X,
                            l.EndPoint.Y
                        )
                    )
                )
            );
        }

        [Fact]
        public void TheFirstLineSuppressedKeepsTheLineToTheFarEndOfTheWords()
        {
            CadCommandSession session = Iso(first: true);
            Run(session, "DIMLINEAR", "0,0", "4,4", "V", "-6,2");

            Has(Lines(session), -6.0, 4.0, -6.0, 0.51);
        }

        [Fact]
        public void TheSecondLineSuppressedKeepsTheLineToTheFarEndOfTheWords()
        {
            CadCommandSession session = Iso(first: false);
            Run(session, "DIMLINEAR", "0,0", "12.282123,0", "H", "6.141061,-3");

            Has(Lines(session), 2.5, -3.0, 10.869, -3.0);
        }

        [Fact]
        public void AJoggedRadiusKeepsTheLineFromTheBackOfItsJog()
        {
            CadCommandSession session = Iso(first: true);
            var circle = new DxfCircle { Center = GeoPoint3.Origin, Radius = 20.0 };
            session.Document.Database.ModelSpace.AppendEntity(circle);
            Run(
                session,
                "DIMJOGGED",
                new[] { circle.Handle },
                "0.709034,3.936657",
                "10.871163,10.33527",
                "8.394738,7.108332"
            );

            List<DxfLine> lines = Lines(session);
            Assert.Single(lines);
            Has(lines, 7.2343239, 6.877708, 14.4948842, 13.78036);
        }
    }
}
