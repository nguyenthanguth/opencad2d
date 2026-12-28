using System;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GCTANGENT of segments, arcs and lines that do not touch, with what AutoCAD 2021 came to (accoreconsole, 2026-12-28):
    /// the second picked moves as it is, neighbours of a polyline meet where they touch.
    /// </summary>
    public sealed class ConstraintTangentC53AcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData(
            "A1a",
            "pl 100,0,0.5 140,30,0 170,30,0",
            new double[] { 127.5, 5, 155, 30 },
            "",
            "pl 100,0,1.15301 108.75,61.25,0 170,61.25,0"
        )]
        [InlineData(
            "A1b",
            "pl 100,0,0.5 140,30,0 170,30,0",
            new double[] { 155, 30, 127.5, 5 },
            "",
            "pl 131.25,31.25,0.071068 140,30,0 170,30,0"
        )]
        [InlineData(
            "A2a",
            "pl 100,0,0.5 140,30,0 170,0,0",
            new double[] { 127.5, 5, 155, 15 },
            "",
            "pl 100,0,0.7761 130.847087,52.097087,0 176.472087,6.472087,0"
        )]
        [InlineData(
            "A3",
            "pl 100,0,0.5 140,30,0 120,70,0",
            new double[] { 127.5, 5, 130, 50 },
            "",
            "pl 100,0,0.654539 136.70085,43.975425,0 122.95085,71.475425,0"
        )]
        [InlineData(
            "A4a",
            "pl 70,0,0 100,0,0.5 140,30,0",
            new double[] { 85, 0, 127.5, 5 },
            "",
            "pl 70,0,0 100,0,0.414214 131.25,31.25,0"
        )]
        [InlineData(
            "A4b",
            "pl 70,0,0 100,0,0.5 140,30,0",
            new double[] { 127.5, 5, 85, 0 },
            "",
            "pl 70,-1.25,0 108.75,-1.25,0.414214 140,30,0"
        )]
        [InlineData(
            "A5b",
            "pl 0,0,-0.3 40,30,0 80,30,0",
            new double[] { 60, 30, 15.5, 21 },
            "",
            "pl -2.75,-0.083333,-0.316587 40,30,0 80,30,0"
        )]
        [InlineData(
            "A6a",
            "pl 0,0,0 40,0,0.3 70,30,0 70,60,0",
            new double[] { 20, 0, 59.5, 10.5 },
            "",
            "pl 0,0,0 40,0,0.356077 77.75,30.78732,0 70,60,0"
        )]
        [InlineData(
            "A7b",
            "pl 0,0,0 40,0,0.3 70,30,0 70,60,0",
            new double[] { 70, 45, 59.5, 10.5 },
            "",
            "pl 0,0,0 39.21268,-7.75,0.356077 70,30,0 70,60,0"
        )]
        [InlineData(
            "A8a",
            "plc 0,0,0 60,0,0.4 60,40,0 0,40,0",
            new double[] { 30, 0, 68, 20 },
            "",
            "plc 0,0,0 60,0,0.659396 81,49,0 0,40,0"
        )]
        [InlineData(
            "B1a",
            "pl 0,0,0.4 40,0,0.4 80,0,0",
            new double[] { 20, -8, 60, -8 },
            "",
            "pl 0,0,0.659396 49,21,0.659396 98,0,0"
        )]
        [InlineData(
            "B1b",
            "pl 0,0,0.4 40,0,0.4 80,0,0",
            new double[] { 60, -8, 20, -8 },
            "",
            "pl -18,0,0.659396 31,21,0.659396 80,0,0"
        )]
        [InlineData(
            "B2b",
            "pl 0,0,0.4 40,0,-0.4 80,20,0",
            new double[] { 56, 18, 20, -8 },
            "",
            "pl -1.383568,0.876717,0.472921 43.11253,6.354437,-0.337882 80,20,0"
        )]
        [InlineData(
            "B3a",
            "pl 0,0,0.8 30,20,0.2 70,20,0",
            new double[] { 23, -2, 50, 16 },
            "",
            "pl 0,0,1.085005 23.160676,28.641662,0.253553 72.457241,23.603404,0"
        )]
        [InlineData(
            "C3a",
            "ar 0,0,30,0,90|ar 70,20,20,90,270",
            new double[] { 21.213203, 21.213203, 50, 20 },
            "",
            "ar 0,0,30,0,90|ar 48.076197,13.736056,20,90,270"
        )]
        [InlineData(
            "C3b",
            "ar 0,0,30,0,90|ar 70,20,20,90,270",
            new double[] { 50, 20, 21.213203, 21.213203 },
            "",
            "ar 21.923803,6.263944,30,0,90|ar 70,20,20,90,270"
        )]
        [InlineData(
            "D1b",
            "pl 0,0,0 60,0,0 80,30,0|ci 30,40,20",
            new double[] { 30, 20, 30, 0 },
            "",
            "pl 0,20,0 60,20,0 80,30,0|ci 30,40,20"
        )]
        [InlineData(
            "D2b",
            "pl 0,0,0.5 40,0,0 60,20,0|ln 0,30,60,40",
            new double[] { 30, 35, 20, -10 },
            "",
            "pl 1.137002,-6.82201,0.5 41.137002,-6.82201,0 60,20,0|ln 0,30,60,40"
        )]
        [InlineData(
            "D3a",
            "pl 0,0,0.5 40,0,0 60,20,0|ci 20,40,15",
            new double[] { 20, -10, 20, 25 },
            "",
            "pl 0,0,0.5 40,0,0 60,20,0|ci 20,25,15"
        )]
        [InlineData(
            "D3b",
            "pl 0,0,0.5 40,0,0 60,20,0|ci 20,40,15",
            new double[] { 20, 25, 20, -10 },
            "",
            "pl 0,15,0.5 40,15,0 60,20,0|ci 20,40,15"
        )]
        [InlineData(
            "D4a",
            "pl 0,0,0 60,0,0 80,30,0|ar 30,40,20,200,340",
            new double[] { 30, 0, 30, 20 },
            "",
            "pl 0,0,0 60,0,0 80,30,0|ar 30,20,20,200,340"
        )]
        [InlineData(
            "D5b",
            "pl 0,0,0 60,0,0 80,30,0|pl 0,40,0.5 50,40,0 70,60,0",
            new double[] { 25, 27.5, 30, 0 },
            "",
            "pl 0,27.5,0 60,27.5,0 80,30,0|pl 0,40,0.5 50,40,0 70,60,0"
        )]
        [InlineData(
            "D6a",
            "pl 0,0,-0.5 50,0,0 70,-20,0|pl 0,40,0.5 50,40,0 70,60,0",
            new double[] { 25, 12.5, 25, 27.5 },
            "",
            "pl 0,0,-0.5 50,0,0 70,-20,0|pl 0,25,0.5 50,25,0 70,60,0"
        )]
        [InlineData(
            "E1a",
            "pl 0,0,0 60,0,0 60,40,0.5 0,40,0",
            new double[] { 30, 0, 30, 55 },
            "",
            "pl 0,0,0 60,0,0 60,60,0.5 0,60,0"
        )]
        [InlineData(
            "E2a",
            "pl 0,0,0.4 60,0,0 80,40,0 0,50,0",
            new double[] { 30, -12, 40, 45 },
            "",
            "pl 0,0,0.4 60,0,0 83.580126,68.641011,0 3.580126,78.641011,0"
        )]
        [InlineData(
            "F1b",
            "pl 100,0,0.5 140,30,0 170,30,0",
            new double[] { 155, 30, 127.5, 5 },
            "GCHORIZONTAL 155,30",
            "pl 131.25,31.25,0.071068 140,30,0 170,30,0"
        )]
        [InlineData(
            "F2",
            "pl 100,0,0.5 140,30,0 170,0,0",
            new double[] { 127.5, 5, 155, 15 },
            "GCFIX 170,0",
            "pl 100,0,0.719195 133.82703,48.646852,0 170,0,0"
        )]
        [InlineData(
            "F7b",
            "pl 0,0,0 40,0,0.3 70,30,0 70,60,0",
            new double[] { 59.5, 10.5, 20, 0 },
            "GCHORIZONTAL 20,0",
            "pl 0,-0.78732,0 32.25,-0.78732,0.356077 70,30,0 70,60,0"
        )]
        [InlineData(
            "F8a",
            "pl 0,0,0.4 40,0,0.4 80,0,0",
            new double[] { 20, -8, 60, -8 },
            "GCFIXO 20,-8",
            "pl 0,0,0.659396 49,21,0.659396 98,0,0"
        )]
        [InlineData(
            "I5",
            "pl 0,0,0.1 80,0,0 90,40,0",
            new double[] { 40, -4, 85, 20 },
            "",
            "pl 0,0,0.400908 235.968785,149.007804,0 201.733491,12.066627,0"
        )]
        [InlineData(
            "N6",
            "plc 0,0,0.4 60,0,0.4 60,60,0",
            new double[] { 30, -12, 72, 30 },
            "",
            "plc 0,0,0.414214 61.5,1.5,0.4 61.5,61.5,0"
        )]
        [InlineData(
            "N2",
            "pl 0,0,0.5 40,0,0 60,20,0|pl 0,40,-0.5 40,40,0 70,60,0",
            new double[] { 20, -10, 20, 50 },
            "",
            "pl 0,0,0.5 40,0,0 60,20,0|pl 0,30,-0.5 40,30,0 70,60,0"
        )]
        [InlineData(
            "N3",
            "pl 0,0,0.5 40,0,0 60,20,0|pl 0,40,-0.5 40,40,0 70,60,0",
            new double[] { 20, 50, 20, -10 },
            "",
            "pl 0,10,0.5 40,10,0 60,20,0|pl 0,40,-0.5 40,40,0 70,60,0"
        )]
        [InlineData(
            "P1",
            "ci 0,0,20|ci 10,0,20",
            new double[] { -20, 0, 29.996954, 0.349048 },
            "",
            "ci 0,0,20|ci 0,0,20"
        )]
        public void Tangent_MovesWhatAutoCadMoves(string tag, string before, double[] picks, string first, string after)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            DxfEntity[] entities = before.Split('|').Select(o => Draw(document, o)).ToArray();

            if (first.Length > 0)
            {
                string[] words = first.Split(' ');
                double[] at = Numbers(words[1]);

                if (words[0] == "GCFIXO")
                {
                    Run(session, "GCFIX", "Object", P(at[0], at[1]));
                }
                else
                {
                    Run(session, words[0], P(at[0], at[1]));
                }
            }

            string[] was = entities.Select(Read).ToArray();
            Run(session, "GCTANGENT", P(picks[0], picks[1]), P(picks[2], picks[3]));

            Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Geometric, g =>
                g.Kind == CadGeoKind.Tangent
            );
            string[] expected = after.Split('|');
            string[] moved = entities.Select(Read).ToArray();

            for (int i = 0; i < expected.Length; i++)
            {
                Same(tag, expected[i], moved[i]);
            }

            Assert.True(document.Undo());

            for (int i = 0; i < was.Length; i++)
            {
                Same(tag, was[i], Read(document.ModelSpace.Block.ElementAt(i)));
            }

            Assert.True(document.Redo());

            for (int i = 0; i < moved.Length; i++)
            {
                Same(tag, moved[i], Read(document.ModelSpace.Block.ElementAt(i)));
            }
        }

        [Theory]
        [InlineData(true, "Select a circle, arc or ellipse.")]
        [InlineData(false, "Select a line, polyline segment, circle, arc or ellipse.")]
        public void Tangent_OfASpline_IsRefusedInAutoCadsWords(bool afterALine, string wanted)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Draw(document, "ln 0,0,60,0");
            Draw(document, "ci 30,-30,10");
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 30, 0),
                    new GeoPoint3(20, 60, 0),
                    new GeoPoint3(40, 60, 0),
                    new GeoPoint3(60, 30, 0),
                },
                new double[] { 0, 0, 0, 0, 1, 1, 1, 1 },
                null,
                1E-10,
                1E-10
            );
            document.Database.ModelSpace.AppendEntity(spline);

            Run(session, "GCTANGENT", afterALine ? P(30, 0) : P(30, -40), P(30, 52.5));

            Assert.Contains("Invalid selection for Tangent. " + wanted, session.History.Select(h => h.ToString()));
        }

        private static double[] Numbers(string text) =>
            text.Split(',').Select(t => double.Parse(t, CultureInfo.InvariantCulture)).ToArray();

        private static DxfEntity Draw(CadDocument document, string text)
        {
            string[] words = text.Split(' ');
            double[] v = Numbers(words[1]);
            DxfEntity made;

            switch (words[0])
            {
                case "ln":
                    made = new DxfLine(new GeoPoint3(v[0], v[1], 0), new GeoPoint3(v[2], v[3], 0));
                    break;
                case "ci":
                    made = new DxfCircle(new GeoPoint3(v[0], v[1], 0), GeoVector3.ZAxis, v[2]);
                    break;
                case "ar":
                    made = new DxfArc(
                        new GeoPoint3(v[0], v[1], 0),
                        v[2],
                        v[3] * Math.PI / 180.0,
                        v[4] * Math.PI / 180.0
                    );
                    break;
                default:
                    var polyline = new DxfPolyline();

                    for (int i = 1; i < words.Length; i++)
                    {
                        double[] p = Numbers(words[i]);
                        polyline.AddVertexAt(i - 1, P(p[0], p[1]), p[2], 0, 0);
                    }

                    polyline.Closed = words[0] == "plc";
                    made = polyline;
                    break;
            }

            document.Database.ModelSpace.AppendEntity(made);
            return made;
        }

        private static string Text(params double[] v) =>
            string.Join(",", v.Select(x => x.ToString("R", CultureInfo.InvariantCulture)));

        private static string Read(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine l:
                    return "ln " + Text(l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y);
                case DxfArc a:
                    return "ar "
                        + Text(
                            a.Center.X,
                            a.Center.Y,
                            a.Radius,
                            a.StartAngle * 180.0 / Math.PI,
                            a.EndAngle * 180.0 / Math.PI
                        );
                case DxfCircle c:
                    return "ci " + Text(c.Center.X, c.Center.Y, c.Radius);
                default:
                    var p = (DxfPolyline)entity;
                    return (p.Closed ? "plc " : "pl ")
                        + string.Join(
                            " ",
                            Enumerable
                                .Range(0, p.NumberOfVertices)
                                .Select(i => Text(p.GetPoint2dAt(i).X, p.GetPoint2dAt(i).Y, p.GetBulgeAt(i)))
                        );
            }
        }

        private static void Same(string tag, string expected, string actual)
        {
            double[] e = expected.Split(' ').Skip(1).SelectMany(Numbers).ToArray();
            double[] a = actual.Split(' ').Skip(1).SelectMany(Numbers).ToArray();
            Assert.True(
                e.Length == a.Length && e.Zip(a, (x, y) => Math.Abs(x - y)).All(d => d < 2E-3),
                tag + ": " + expected + " expected, " + actual
            );
        }
    }
}
