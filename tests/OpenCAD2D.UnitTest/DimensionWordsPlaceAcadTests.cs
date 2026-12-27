using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where the words of jogged radii, of radii and of stretched arc lengths stand, as AutoCAD 2021 puts them (accoreconsole,
    /// C19's review sets; Standard's metric sizes, 2.5 words and arrowheads).
    /// </summary>
    public sealed class DimensionWordsPlaceAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession) Start(string move, string above)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            CadDocument document = CadDocument.From(database, "words.dxf");
            CadCommandSession session = Run(Session(document), "DIMTIH", "0", "DIMTOH", "0");
            Run(
                session,
                "DIMTMOVE",
                move,
                "DIMTAD",
                above,
                "DIMTXT",
                "2.5",
                "DIMGAP",
                "0.625",
                "DIMASZ",
                "2.5",
                "DIMEXO",
                "0.625",
                "DIMEXE",
                "1.25",
                "DIMDSEP",
                "."
            );
            return (document, session);
        }

        private static T Made<T>(CadDocument document)
            where T : DxfDimension => document.ModelSpace.Block.OfType<T>().Last(d => !d.IsErased);

        private static DxfMText Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single(t => !t.IsErased);

        private static void Near(double x, double y, GeoPoint3 at)
        {
            Assert.InRange(at.X, x - 2e-3, x + 2e-3);
            Assert.InRange(at.Y, y - 2e-3, y + 2e-3);
        }

        private static string Circle(CadCommandSession session, GeoPoint2 centre, string radius)
        {
            Run(session, "CIRCLE", centre, radius);
            return session.Document.ModelSpace.Block.OfType<DxfCircle>().Last(c => !c.IsErased).Handle;
        }

        [Fact]
        public void JoggedWordsUnderDimtmoveTwo_StandAtTheirPoint()
        {
            (CadDocument document, CadCommandSession session) = Start("2", "1");
            string circle = Circle(session, P(16.4415, 7.5019), "54.7652");
            // The harness's JOG: the radius picked, then the centre drawn, the words and the jog.
            Run(session, "DIMJOGGED", new[] { circle }, P(34.4178, -1.3918), P(49.8825, -13.9866), P(43.0601, -1.5488));

            DxfRadialDimensionLarge made = Made<DxfRadialDimensionLarge>(document);
            Near(made.TextPosition.X, made.TextPosition.Y, Words(made).Location);
        }

        [Fact]
        public void DimteditOfAJoggedRadius_KeepsThePointGiven()
        {
            (CadDocument document, CadCommandSession session) = Start("0", "1");
            string circle = Circle(session, P(3.0434, -7.4406), "30.9826");
            Run(session, "DIMJOGGED", new[] { circle }, P(8.2534, -2.5322), P(24.2973, -2.9934), P(17.5185, 0.2197));
            DxfRadialDimensionLarge made = Made<DxfRadialDimensionLarge>(document);
            Run(session, "DIMTEDIT", new[] { made.Handle }, P(27.6246, -1.2401));

            Near(27.6246, -1.2401, made.TextPosition);
            Near(27.159, 0.604, Words(made).Location);
        }

        [Fact]
        public void RadiusWordsJustPastTheRim_UnderDimtmoveOne_GoOutOfTheArrowheadsWay()
        {
            (CadDocument document, CadCommandSession session) = Start("1", "0");
            string circle = Circle(session, P(-19.9606, 8.3048), "25.9112");
            Run(session, "DIMRADIUS", new[] { circle }, P(3.7249, 31.9903));
            DxfRadialDimension made = Made<DxfRadialDimension>(document);
            Run(session, "DIMTEDIT", new[] { made.Handle }, P(-13.0544, 46.8340));

            GeoPoint3 centre = made.Center;
            double far = Math.Sqrt(
                Math.Pow(made.TextPosition.X - centre.X, 2) + Math.Pow(made.TextPosition.Y - centre.Y, 2)
            );
            Assert.InRange(far - 25.9112, 10.79, 10.82);
        }

        [Fact]
        public void AnArcLengthWithOneEndStretchedOffItsCircle_DrawsThatExtensionLineFromWhereTheEndStands()
        {
            (CadDocument document, CadCommandSession session) = Start("0", "0");
            var centre = new GeoPoint2(2.5202, 16.8320);
            GeoPoint2 On(double degrees) =>
                P(
                    centre.X + 23.2095 * Math.Cos(degrees * Math.PI / 180.0),
                    centre.Y + 23.2095 * Math.Sin(degrees * Math.PI / 180.0)
                );
            Run(session, "ARC", "C", centre, On(166.0623), On(220.6235));
            Run(session, "DIMARC", On((166.0623 + 220.6235) / 2.0), P(-31.5039, 8.7621));
            Run(
                session,
                "ERASE",
                new[] { document.ModelSpace.Block.OfType<DxfArc>().Last(a => !a.IsErased).Handle },
                Enter
            );
            Run(
                session,
                "STRETCH",
                "C",
                P(-20.3060, 22.1224),
                P(-19.7060, 22.7224),
                Enter,
                P(0, 0),
                P(-5.0798, -3.7740)
            );

            DxfArcDimension made = Made<DxfArcDimension>(document);
            Assert.Contains(made.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                Math.Abs(l.StartPoint.X + 15.689) < 2e-3
                && Math.Abs(l.StartPoint.Y - 1.523) < 2e-3
                && Math.Abs(l.EndPoint.X + 28.009) < 2e-3
                && Math.Abs(l.EndPoint.Y + 2.582) < 2e-3
            );
        }
    }
}
