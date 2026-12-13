using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The SVG writer keeps a small drawing's shape (a drawing in metres with a detail 0.00004 long), and slants a text by the
    /// angle it carries whatever its width factor.
    /// </summary>
    public class Om1SvgWriterTests
    {
        private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

        private static XDocument SvgOf(DxfDatabase db)
        {
            CadDocument document = CadDocument.From(db, "om1.dxf");
            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);
            return XDocument.Parse(Encoding.UTF8.GetString(CadSvgWriter.Write(picture)));
        }

        [Fact]
        public void ADrawingFiftyMillimetresAcrossInMetres_KeepsItsPointsToAFractionOfAPixel()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0.05, 0.0123456, 0)));

            XElement line = Assert.Single(SvgOf(db).Root.Elements(Svg + "polyline"));
            string[] points = line.Attribute("points").Value.Split(' ');
            string[] start = points[0].Split(',');
            string[] end = points[1].Split(',');

            // The page is 1 333 pixels across for 0.05, so 0.0001 of a unit would be 2.7 pixels: the 4 decimals of a drawing
            // in millimetres are too few here. The picture's box is the line's, y turned down.
            Assert.Equal(0.05, double.Parse(end[0], CultureInfo.InvariantCulture), 7);
            Assert.Equal(0.0123456, double.Parse(start[1], CultureInfo.InvariantCulture), 7);
        }

        [Fact]
        public void ADrawingInMillimetres_IsWrittenWithFourDecimalsAsBefore()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000.123456, 500, 0)));

            XElement line = Assert.Single(SvgOf(db).Root.Elements(Svg + "polyline"));

            Assert.Contains("1000.1235", line.Attribute("points").Value);
        }

        [Fact]
        public void ATextWithWidthFactorAndOblique_SlantsBeforeItIsSqueezed()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    TextString = "OBLIQUE",
                    Height = 10.0,
                    WidthFactor = 0.5,
                    Oblique = 30.0 * Math.PI / 180.0,
                }
            );

            XElement text = Assert.Single(SvgOf(db).Root.Elements(Svg + "text"));
            string transform = text.Attribute("transform").Value;

            // Read right to left a transform list squeezes first, then slants: the slant keeps its 30 degrees.
            Match order = Regex.Match(transform, @"skewX\(-30\) scale\(0\.5 1\)");
            Assert.True(order.Success, transform);
        }
    }
}
