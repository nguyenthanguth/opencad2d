using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A new hatch takes the angle and the origin of the UCS, as AutoCAD 2021 makes it (accoreconsole): its pattern angle
    /// (group 52) stays what was asked and its lines are turned by the UCS; HPORIGIN is a point of the UCS.
    /// </summary>
    public sealed class HatchUcsAngleTests
    {
        private static (CadDocument Doc, CadCommandSession Session) Turned(double degrees, double x = 0, double y = 0)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 100.0));
            CadDocument document = CadDocument.From(database, "ucs.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "OSMODE", "0");

            if (x != 0 || y != 0)
            {
                Run(session, "UCS", P(x, y), Enter);
            }

            if (degrees != 0)
            {
                Run(session, "UCS", "Z", degrees.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            return (document, session);
        }

        private static DxfHatch Hatched(CadDocument document, CadCommandSession session, params object[] inputs)
        {
            string circle = document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;
            Run(
                session,
                new object[] { "-HATCH" }
                    .Concat(inputs)
                    .Concat(new object[] { "S", new[] { circle }, Enter, Enter })
                    .ToArray()
            );
            return document.ModelSpace.Block.OfType<DxfHatch>().Last();
        }

        private static double Degrees(double radians) => Math.Round(radians * 180.0 / Math.PI, 6);

        [Theory]
        // UCS, pattern angle asked, the angle of ANSI31's lines.
        [InlineData(45, 0, 90)]
        [InlineData(45, 30, 120)]
        [InlineData(0, 30, 75)]
        public void APatternTakesTheAngleOfTheUcs(double ucs, double asked, double lines)
        {
            (CadDocument document, CadCommandSession session) = Turned(ucs);

            DxfHatch hatch = Hatched(
                document,
                session,
                "P",
                "ANSI31",
                "4",
                asked.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );

            Assert.Equal(asked, Degrees(hatch.PatternAngle));
            Assert.Equal(lines, Degrees(hatch.GetPatternDefinitionAt(0).Angle));
        }

        [Fact]
        public void LinesMadeByTheUserAreTurnedToo()
        {
            (CadDocument document, CadCommandSession session) = Turned(45);

            DxfHatch hatch = Hatched(document, session, "P", "U", "30", "10", "Y");

            Assert.Equal(30.0, Degrees(hatch.PatternAngle));
            Assert.Equal(75.0, Degrees(hatch.GetPatternDefinitionAt(0).Angle));
            Assert.Equal(165.0, Degrees(hatch.GetPatternDefinitionAt(1).Angle));
        }

        [Fact]
        public void TheOriginIsThatOfTheUcs()
        {
            (CadDocument document, CadCommandSession session) = Turned(45, 10, 20);

            DxfHatch hatch = Hatched(document, session, "P", "ANSI31", "4", "0");

            DxfPatternDefinition first = hatch.GetPatternDefinitionAt(0);
            Assert.Equal(10.0, first.BaseX, 6);
            Assert.Equal(20.0, first.BaseY, 6);
        }

        [Fact]
        public void HporiginIsAPointOfTheUcs()
        {
            (CadDocument document, CadCommandSession session) = Turned(45);
            Run(session, "HPORIGIN", "5,5");

            DxfHatch hatch = Hatched(document, session, "P", "ANSI31", "4", "0");

            // AutoCAD: (0, 7.0711).
            DxfPatternDefinition first = hatch.GetPatternDefinitionAt(0);
            Assert.Equal(0.0, first.BaseX, 6);
            Assert.Equal(5.0 * Math.Sqrt(2.0), first.BaseY, 6);
            Assert.Equal(5.0, document.HatchSettings.OriginX, 6);
            Assert.Equal(5.0, document.HatchSettings.OriginY, 6);
        }

        [Fact]
        public void TheOriginIsFoundAgainThroughTheTurn()
        {
            (CadDocument document, CadCommandSession session) = Turned(45, 10, 20);

            DxfHatch hatch = Hatched(document, session, "P", "AR-CONC", "1", "0");

            GeoPoint2 origin = CadHatchOrigin.Of(hatch, document);
            Assert.Equal(10.0, origin.X, 6);
            Assert.Equal(20.0, origin.Y, 6);
        }
    }
}
