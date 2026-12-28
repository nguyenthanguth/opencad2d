using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoCAD 2021 did (accoreconsole, 2026-12-28) where a value of a dimensional constraint was changed, and where
    /// MIRROR, ROTATE, SCALE or MOVE took one of two tied objects. Each case is its script and what AutoCAD's saved file
    /// reads as: the objects, then each constraint by its kind and what it is tied to (e0.s1.End: the first object, its
    /// second segment, that segment's end).
    /// </summary>
    public sealed class ConstraintValuesC55AcadTests
    {
        private static GeoPoint2 At(string token)
        {
            string[] xy = token.Split(',');
            return P(
                double.Parse(xy[0], CultureInfo.InvariantCulture),
                double.Parse(xy[1], CultureInfo.InvariantCulture)
            );
        }

        private static double N(string token) => double.Parse(token, CultureInfo.InvariantCulture);

        private static void Draw(CadDocument document, string[] w)
        {
            DxfBlockTableRecord space = document.Database.ModelSpace;

            if (w[0] == "line")
            {
                GeoPoint2 a = At(w[1]);
                GeoPoint2 b = At(w[2]);
                space.AppendEntity(new DxfLine(new GeoPoint3(a.X, a.Y, 0), new GeoPoint3(b.X, b.Y, 0)));
            }
            else if (w[0] == "circle")
            {
                GeoPoint2 c = At(w[1]);
                space.AppendEntity(new DxfCircle(new GeoPoint3(c.X, c.Y, 0), GeoVector3.ZAxis, N(w[2])));
            }
            else if (w[0] == "arc")
            {
                GeoPoint2 c = At(w[1]);
                space.AppendEntity(
                    new DxfArc(
                        new GeoPoint3(c.X, c.Y, 0),
                        N(w[2]),
                        N(w[3]) * Math.PI / 180.0,
                        N(w[4]) * Math.PI / 180.0
                    )
                );
            }
            else
            {
                var polyline = new DxfPolyline();

                for (int i = 1; i < w.Length; i++)
                {
                    string[] v = w[i].Split(',');
                    polyline.AddVertexAt(i - 1, P(N(v[0]), N(v[1])), v.Length > 2 ? N(v[2]) : 0, 0, 0);
                }

                polyline.Closed = w[0] == "plc";
                space.AppendEntity(polyline);
            }
        }

        private static List<DxfEntity> Objects(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased && !(e is DxfDimension)).ToList();

        private static string F(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

        private static string Show(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine l:
                    return "LINE ("
                        + F(l.StartPoint.X)
                        + ","
                        + F(l.StartPoint.Y)
                        + ") ("
                        + F(l.EndPoint.X)
                        + ","
                        + F(l.EndPoint.Y)
                        + ")";
                case DxfArc a:
                    return "ARC ("
                        + F(a.Center.X)
                        + ","
                        + F(a.Center.Y)
                        + ") r"
                        + F(a.Radius)
                        + " r"
                        + F(a.StartAngle)
                        + " r"
                        + F(a.EndAngle);
                case DxfCircle c:
                    return "CIRCLE (" + F(c.Center.X) + "," + F(c.Center.Y) + ") r" + F(c.Radius);
                case DxfPolyline p:
                    return "LWPOLYLINE "
                        + string.Join(
                            " ",
                            Enumerable
                                .Range(0, p.NumberOfVertices)
                                .Select(i =>
                                    "("
                                    + F(p.GetPoint2dAt(i).X)
                                    + ","
                                    + F(p.GetPoint2dAt(i).Y)
                                    + ")"
                                    + (p.GetBulgeAt(i) != 0 ? " b" + F(p.GetBulgeAt(i)) : "")
                                )
                        );
                default:
                    return entity.GetType().Name;
            }
        }

        private static List<string> Constraints(CadDocument document)
        {
            List<DxfEntity> objects = Objects(document);
            string Name(string handle) =>
                "e" + objects.FindIndex(e => string.Equals(e.Handle, handle, StringComparison.OrdinalIgnoreCase));
            string Ref(CadRef r) => Name(r.Handle) + (r.Segment >= 0 ? ".s" + r.Segment : "") + "." + r.Part;
            CadConstraintSet set = CadConstraints.Open(document, document.ModelSpace).Set;
            Assert.Null(set.Refusal);
            return set
                .Geometric.Select(g => "G " + g.Kind + " " + string.Join(" ", g.Refs.Select(Ref)))
                .Concat(
                    set.Dimensional.Select(d =>
                        "D "
                        + d.Kind
                        + " "
                        + string.Join(" ", d.Refs.Select(Ref))
                        + (d.Kind == CadDimKind.Angular ? " dir " + d.Direction : "")
                    )
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
        }

        private static void Same(string expected, string actual)
        {
            const string Number = @"-?\d+\.\d+";
            double[] wanted = Regex.Matches(expected, Number).Cast<Match>().Select(m => N(m.Value)).ToArray();
            double[] got = Regex.Matches(actual, Number).Cast<Match>().Select(m => N(m.Value)).ToArray();
            Assert.True(
                Regex.Replace(expected, Number, "#") == Regex.Replace(actual, Number, "#")
                    && wanted.Zip(got, (a, b) => Math.Abs(a - b)).All(d => d <= 2E-3),
                "AutoCAD: " + expected + Environment.NewLine + "ours:    " + actual
            );
        }

        private static string State(CadDocument document) =>
            string.Join(" | ", Objects(document).Select(Show)) + " ; " + string.Join(" ; ", Constraints(document));

        private static void Check(string tag, int removed, string script, string expected)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.PickAperture = 1.0;
            string before = null;
            int lines = 0;
            string[] commands = script.Split(';');

            for (int c = 0; c < commands.Length; c++)
            {
                string[] w = commands[c].Split(' ');

                if (w[0] != "do")
                {
                    Draw(document, w);
                    continue;
                }

                // The last command is the edit measured, or the last two where two values were changed.
                bool edit =
                    w[1] == "-PARAMETERS" || w[1] == "MIRROR" || w[1] == "ROTATE" || w[1] == "SCALE" || w[1] == "MOVE";

                if (before == null && (edit || IsTyped(w)))
                {
                    before = State(document);
                    lines = session.History.Count;
                }

                foreach (string token in w.Skip(1))
                {
                    if (token == "-")
                    {
                        session.Enter();
                    }
                    else if (token[0] == '#')
                    {
                        session.FeedSelection(
                            token.Substring(1).Split(',').Select(i => Objects(document)[int.Parse(i)].Handle).ToArray()
                        );
                    }
                    else if (Regex.IsMatch(token, @"^-?[\d.]+,-?[\d.]+$"))
                    {
                        session.Feed(At(token));
                    }
                    else
                    {
                        session.Feed(token);
                    }
                }
            }

            string[] parts = expected.Split(';');
            Same(parts[0], string.Join(" | ", Objects(document).Select(Show)));
            Assert.Equal(parts.Skip(1), Constraints(document));
            int said = session
                .History.Skip(lines)
                .Select(l => Regex.Match(l, @"^(\d+) constraint\(s\) removed$"))
                .Where(m => m.Success)
                .Sum(m => int.Parse(m.Groups[1].Value));
            Assert.True(removed == said, tag + ": removed " + said + ", AutoCAD " + removed);

            // U and REDO of the change.
            if (before != null)
            {
                string after = State(document);
                int steps = commands.Count(c => c.StartsWith("do -PARAMETERS", StringComparison.Ordinal));
                steps = Math.Max(1, steps);

                for (int i = 0; i < steps; i++)
                {
                    Assert.True(document.Undo());
                }

                Same(before, State(document));

                for (int i = 0; i < steps; i++)
                {
                    Assert.True(document.Redo());
                }

                Same(after, State(document));
            }
        }

        // A dimension made with a value typed, which moves what it measures.
        private static bool IsTyped(string[] w) =>
            w[1].StartsWith("DC", StringComparison.Ordinal) && w[w.Length - 1] != "-";

        /// <summary>
        /// A value changed or typed holds the point picked first; the line or segment of the other point goes with it as a
        /// whole where nothing holds its other end. A polyline 0,0 100,0 130,60 200,60 whose second segment is given 80.4984
        /// for 67.0820, picked from 130,60: AutoCAD 2021 moves 100,0 to 94,-12 and nothing else.
        /// </summary>
        [Theory]
        [InlineData(
            "lr",
            0,
            "line 0,0 100,40;do DCALIGNED 100,40 0,0 57.428,1.43 -;do -PARAMETERS Edit d1 129.2 -",
            "LINE (-19.9592,-7.9837) (100.0000,40.0000);D Aligned e0.End e0.Start"
        )]
        [InlineData(
            "lvr",
            0,
            "line 0,0 100,40;do DCVERTICAL 100,40 0,0 130,20 -;do -PARAMETERS Edit d1 55 -",
            "LINE (0.0000,-15.0000) (100.0000,40.0000);D Vertical e0.End e0.Start"
        )]
        [InlineData(
            "ltr",
            0,
            "line 0,0 100,40;do DCLINEAR 100,40 0,0 50,-30 125",
            "LINE (-25.0000,0.0000) (100.0000,40.0000);D Horizontal e0.End e0.Start"
        )]
        [InlineData(
            "lf",
            0,
            "line 0,0 100,40;do DCALIGNED 0,0 100,40 57.428,1.43 -;do -PARAMETERS Edit d1 129.2 -",
            "LINE (0.0000,0.0000) (119.9592,47.9837);D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "tlf",
            0,
            "line 0,0 40,0;line 60,30 120,50;do DCALIGNED 40,0 60,30 30,30 -;do -PARAMETERS Edit d1 50 -",
            "LINE (0.0000,0.0000) (40.0000,0.0000) | LINE (67.7350,41.6025) (127.7350,61.6025);D Aligned e0.End e1.Start"
        )]
        [InlineData(
            "tlr",
            0,
            "line 0,0 40,0;line 60,30 120,50;do DCALIGNED 60,30 40,0 30,30 -;do -PARAMETERS Edit d1 50 -",
            "LINE (-7.7350,-11.6025) (32.2650,-11.6025) | LINE (60.0000,30.0000) (120.0000,50.0000);D Aligned e1.Start e0.End"
        )]
        [InlineData(
            "tjf",
            0,
            "line 0,0 100,0;line 100,0 130,60;do GCCOINCIDENT 90,0 106,12;do DCALIGNED 0,0 130,60 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (100.0000,0.0000) (154.3531,71.2399);D Aligned e0.Start e1.End;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "tjr",
            0,
            "line 0,0 100,0;line 100,0 130,60;do GCCOINCIDENT 90,0 106,12;do DCALIGNED 130,60 0,0 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (-24.3531,-11.2399) (75.6469,-11.2399) | LINE (75.6469,-11.2399) (130.0000,60.0000);D Aligned e1.End e0.Start;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "fo1",
            0,
            "line 0,0 40,0;line 60,30 120,50;do GCFIX Object 90,40;do DCALIGNED 40,0 60,30 30,30 -;do -PARAMETERS Edit d1 50 -",
            "LINE (0.0000,0.0000) (40.0000,0.0000) | LINE (75.5323,35.1774) (120.0000,50.0000);D Aligned e0.End e1.Start;G Fix e1.Whole"
        )]
        [InlineData(
            "fo2",
            0,
            "line 0,0 40,0;line 60,30 120,50;do GCFIX Object 90,40;do DCALIGNED 60,30 40,0 30,30 -;do -PARAMETERS Edit d1 50 -",
            "LINE (-7.7350,-11.6025) (32.2650,-11.6025) | LINE (60.0000,30.0000) (120.0000,50.0000);D Aligned e1.Start e0.End;G Fix e1.Whole"
        )]
        [InlineData(
            "s0f",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 0,0 100,0 50,-20 -;do -PARAMETERS Edit d1 120 -",
            "LWPOLYLINE (0.0000,0.0000) (120.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End"
        )]
        [InlineData(
            "s0r",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 100,0 0,0 50,-20 -;do -PARAMETERS Edit d1 120 -",
            "LWPOLYLINE (-20.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.End e0.s0.Start"
        )]
        [InlineData(
            "s0o",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 60,0 50,-20 -;do -PARAMETERS Edit d1 120 -",
            "LWPOLYLINE (0.0000,0.0000) (120.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End"
        )]
        [InlineData(
            "s1f",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 100,0 130,60 132.889,21.056 -;do -PARAMETERS Edit d1 80.4984 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (136.0000,72.0000) (200.0000,60.0000);D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "s1r",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 130,60 100,0 132.889,21.056 -;do -PARAMETERS Edit d1 80.4984 -",
            "LWPOLYLINE (0.0000,0.0000) (94.0000,-12.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s1.End e0.s1.Start"
        )]
        [InlineData(
            "s1o",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 118,36 132.889,21.056 -;do -PARAMETERS Edit d1 80.4984 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,-0.0000) (136.0000,72.0000) (200.0000,60.0000);D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "s2f",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 130,60 200,60 165,40 -;do -PARAMETERS Edit d1 84 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (214.0000,60.0000);D Aligned e0.s2.Start e0.s2.End"
        )]
        [InlineData(
            "s2r",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 200,60 130,60 165,40 -;do -PARAMETERS Edit d1 84 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (116.0000,60.0000) (200.0000,60.0000);D Aligned e0.s2.End e0.s2.Start"
        )]
        [InlineData(
            "s1tf",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCLINEAR 100,0 130,60 140,20 40",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,40.0000) (200.0000,60.0000);D Vertical e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "s1tr",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCLINEAR 130,60 100,0 140,20 40",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,20.0000) (130.0000,60.0000) (200.0000,60.0000);D Vertical e0.s1.End e0.s1.Start"
        )]
        [InlineData(
            "h02",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCHORIZONTAL 0,0 130,60 60,-30 -;do -PARAMETERS Edit d1 160 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (160.0000,60.0000) (230.0000,60.0000);D Horizontal e0.s0.Start e0.s2.Start"
        )]
        [InlineData(
            "h20",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCHORIZONTAL 130,60 0,0 60,-30 -;do -PARAMETERS Edit d1 160 -",
            "LWPOLYLINE (-30.0000,0.0000) (70.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Horizontal e0.s2.Start e0.s0.Start"
        )]
        [InlineData(
            "v03",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 0,0 200,60 100,100 -;do -PARAMETERS Edit d1 240 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (159.8783,68.9635) (229.8783,68.9635);D Aligned e0.s0.Start e0.s2.End"
        )]
        [InlineData(
            "v30",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 200,60 0,0 100,100 -;do -PARAMETERS Edit d1 240 -",
            "LWPOLYLINE (-29.8783,-8.9635) (70.1217,-8.9635) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s2.End e0.s0.Start"
        )]
        [InlineData(
            "c0f",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 0,0 100,0 50,-20 -;do -PARAMETERS Edit d1 115 -",
            "LWPOLYLINE (0.0000,0.0000) (115.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s0.Start e0.s0.End"
        )]
        [InlineData(
            "c0r",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 100,0 0,0 50,-20 -;do -PARAMETERS Edit d1 115 -",
            "LWPOLYLINE (-15.0000,0.0000) (100.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s0.End e0.s0.Start"
        )]
        [InlineData(
            "c1f",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 100,0 120,80 129.403,35.149 -;do -PARAMETERS Edit d1 94.8314 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (123.0000,92.0000) (0.0000,80.0000);D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "c1r",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 120,80 100,0 129.403,35.149 -;do -PARAMETERS Edit d1 94.8314 -",
            "LWPOLYLINE (0.0000,0.0000) (97.0000,-12.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s1.End e0.s1.Start"
        )]
        [InlineData(
            "c2f",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 120,80 0,80 60,100 -;do -PARAMETERS Edit d1 138 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (120.0000,80.0000) (-18.0000,80.0000);D Aligned e0.s2.Start e0.s2.End"
        )]
        [InlineData(
            "c2r",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 0,80 120,80 60,100 -;do -PARAMETERS Edit d1 138 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (138.0000,80.0000) (0.0000,80.0000);D Aligned e0.s2.End e0.s2.Start"
        )]
        [InlineData(
            "c3f",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 0,80 0,0 -20,40 -;do -PARAMETERS Edit d1 92 -",
            "LWPOLYLINE (0.0000,-12.0000) (100.0000,-12.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s3.Start e0.s0.Start"
        )]
        [InlineData(
            "c3r",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 0,0 0,80 -20,40 -;do -PARAMETERS Edit d1 92 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (120.0000,80.0000) (0.0000,92.0000);D Aligned e0.s0.Start e0.s3.Start"
        )]
        [InlineData(
            "c3o",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED Object 0,32 -20,40 -;do -PARAMETERS Edit d1 92 -",
            "LWPOLYLINE (0.0000,-12.0000) (100.0000,-12.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s3.Start e0.s0.Start"
        )]
        [InlineData(
            "c1o",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED Object 112,48 135,35 -;do -PARAMETERS Edit d1 95 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,-0.0000) (123.0409,92.1635) (0.0000,80.0000);D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "x1f",
            0,
            "line 100,0 130,60;line 0,0 100,0;do GCCOINCIDENT 106,12 90,0;do DCALIGNED 0,0 130,60 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (100.0000,0.0000) (154.3531,71.2399) | LINE (0.0000,0.0000) (100.0000,0.0000);D Aligned e1.Start e0.End;G Coincident e0.Start e1.End"
        )]
        [InlineData(
            "x1r",
            0,
            "line 100,0 130,60;line 0,0 100,0;do GCCOINCIDENT 106,12 90,0;do DCALIGNED 130,60 0,0 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (75.6469,-11.2399) (130.0000,60.0000) | LINE (-24.3531,-11.2399) (75.6469,-11.2399);D Aligned e0.End e1.Start;G Coincident e0.Start e1.End"
        )]
        [InlineData(
            "x2r",
            0,
            "line 100,0 130,60;line 0,0 100,0;do GCCOINCIDENT 90,0 106,12;do DCALIGNED 130,60 0,0 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (75.6469,-11.2399) (130.0000,60.0000) | LINE (-24.3531,-11.2399) (75.6469,-11.2399);D Aligned e0.End e1.Start;G Coincident e1.End e0.Start"
        )]
        [InlineData(
            "x3r",
            0,
            "line 0,0 100,0;line 100,0 130,60;do GCCOINCIDENT 106,12 90,0;do DCALIGNED 130,60 0,0 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (-24.3531,-11.2399) (75.6469,-11.2399) | LINE (75.6469,-11.2399) (130.0000,60.0000);D Aligned e1.End e0.Start;G Coincident e1.Start e0.End"
        )]
        [InlineData(
            "x4n",
            0,
            "line 0,0 100,0;line 100,0 130,60;do DCALIGNED 0,0 130,60 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (124.3531,11.2399) (154.3531,71.2399);D Aligned e0.Start e1.End"
        )]
        [InlineData(
            "x4m",
            0,
            "line 0,0 100,0;line 100,0 130,60;do DCALIGNED 130,60 0,0 40,60 -;do -PARAMETERS Edit d1 170 -",
            "LINE (-24.3531,-11.2399) (75.6469,-11.2399) | LINE (100.0000,0.0000) (130.0000,60.0000);D Aligned e1.End e0.Start"
        )]
        [InlineData(
            "x5f",
            0,
            "line 0,0 100,0;line 100,0 130,60;line 130,60 200,60;do GCCOINCIDENT 90,0 106,12;do GCCOINCIDENT 124,48 142,60;do DCALIGNED 0,0 200,60 40,90 -;do -PARAMETERS Edit d1 240 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (100.0000,0.0000) (130.0000,60.0000) | LINE (130.0000,60.0000) (229.8783,68.9635);D Aligned e0.Start e2.End;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "x5r",
            0,
            "line 0,0 100,0;line 100,0 130,60;line 130,60 200,60;do GCCOINCIDENT 90,0 106,12;do GCCOINCIDENT 124,48 142,60;do DCALIGNED 200,60 0,0 40,90 -;do -PARAMETERS Edit d1 240 -",
            "LINE (-29.8783,-8.9635) (70.1217,-8.9635) | LINE (70.1217,-8.9635) (100.1217,51.0365) | LINE (100.1217,51.0365) (200.0000,60.0000);D Aligned e2.End e0.Start;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "x6f",
            0,
            "line 0,0 100,0;line 100,0 130,60;line 130,60 200,60;do GCCOINCIDENT 90,0 106,12;do GCCOINCIDENT 124,48 142,60;do DCALIGNED 0,0 130,60 40,90 -;do -PARAMETERS Edit d1 170 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (100.0000,0.0000) (154.3531,71.2399) | LINE (154.3531,71.2399) (224.3531,71.2399);D Aligned e0.Start e2.Start;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "x6r",
            0,
            "line 0,0 100,0;line 100,0 130,60;line 130,60 200,60;do GCCOINCIDENT 90,0 106,12;do GCCOINCIDENT 124,48 142,60;do DCALIGNED 200,60 100,0 40,90 -;do -PARAMETERS Edit d1 140 -",
            "LINE (-20.0490,-12.0294) (79.9510,-12.0294) | LINE (79.9510,-12.0294) (109.9510,47.9706) | LINE (109.9510,47.9706) (200.0000,60.0000);D Aligned e2.End e1.Start;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "x7f",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 50,0;do DCALIGNED 0,0 200,60 60,100 -;do -PARAMETERS Edit d1 240 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (159.8783,68.9635) (229.8783,68.9635);D Aligned e0.s0.Start e0.s2.End;G Horizontal e0.s0.Whole"
        )]
        [InlineData(
            "x7r",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 50,0;do DCALIGNED 200,60 0,0 60,100 -;do -PARAMETERS Edit d1 240 -",
            "LWPOLYLINE (-29.8783,-8.9635) (70.1217,-8.9635) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s2.End e0.s0.Start;G Horizontal e0.s0.Whole"
        )]
        [InlineData(
            "x8f",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 165,60;do DCALIGNED 0,0 130,60 60,100 -;do -PARAMETERS Edit d1 170 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (154.3531,71.2399) (224.3531,71.2399);D Aligned e0.s0.Start e0.s2.Start;G Horizontal e0.s2.Whole"
        )]
        [InlineData(
            "x8r",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 165,60;do DCALIGNED 130,60 0,0 60,100 -;do -PARAMETERS Edit d1 170 -",
            "LWPOLYLINE (-24.3531,-11.2399) (75.6469,-11.2399) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s2.Start e0.s0.Start;G Horizontal e0.s2.Whole"
        )]
        [InlineData(
            "p01b",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 60,0 50,-20 -;do DCALIGNED 130,60 100,0 132.889,21.056 -;do -PARAMETERS Edit d2 53.6656 -",
            "LWPOLYLINE (6.0000,12.0000) (106.0000,12.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s1.End e0.s0.End"
        )]
        [InlineData(
            "p10",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 118,36 132.889,21.056 -;do DCALIGNED Object 60,0 50,-20 -;do -PARAMETERS Edit d1 80.4984 -;do -PARAMETERS Edit d2 80 -",
            "LWPOLYLINE (0.0000,0.0000) (80.0000,-0.0000) (116.0000,72.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "p10b",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 118,36 132.889,21.056 -;do DCALIGNED Object 60,0 50,-20 -;do -PARAMETERS Edit d2 80 -",
            "LWPOLYLINE (0.0000,0.0000) (80.0000,-0.0000) (110.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "p20",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 172,60 165,40 -;do DCALIGNED 0,0 100,0 50,-20 -;do -PARAMETERS Edit d1 84 -;do -PARAMETERS Edit d2 80 -",
            "LWPOLYLINE (0.0000,0.0000) (80.0000,0.0000) (130.0000,60.0000) (214.0000,60.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s2.Start e0.s2.End"
        )]
        [InlineData(
            "p20b",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 172,60 165,40 -;do DCALIGNED 0,0 100,0 50,-20 -;do -PARAMETERS Edit d2 80 -",
            "LWPOLYLINE (0.0000,0.0000) (80.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s2.Start e0.s2.End"
        )]
        [InlineData(
            "p02",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 60,0 50,-20 -;do DCALIGNED 200,60 130,60 165,40 -;do -PARAMETERS Edit d1 120 -;do -PARAMETERS Edit d2 56 -",
            "LWPOLYLINE (0.0000,0.0000) (120.0000,0.0000) (144.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s2.End e0.s2.Start"
        )]
        [InlineData(
            "p02b",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 60,0 50,-20 -;do DCALIGNED 200,60 130,60 165,40 -;do -PARAMETERS Edit d2 56 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (144.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s2.End e0.s2.Start"
        )]
        [InlineData(
            "p12b",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 118,36 132.889,21.056 -;do DCALIGNED Object 172,60 165,40 -;do -PARAMETERS Edit d2 56 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,-0.0000) (130.0000,60.0000) (186.0000,60.0000);D Aligned e0.s1.End e0.s2.End;D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "p21",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 172,60 165,40 -;do DCALIGNED 100,0 130,60 132.889,21.056 -;do -PARAMETERS Edit d1 84 -;do -PARAMETERS Edit d2 53.6656 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (124.0000,48.0000) (208.0000,48.0000);D Aligned e0.s1.Start e0.s1.End;D Aligned e0.s2.Start e0.s2.End"
        )]
        [InlineData(
            "p21b",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED Object 172,60 165,40 -;do DCALIGNED 100,0 130,60 132.889,21.056 -;do -PARAMETERS Edit d2 53.6656 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (124.0000,48.0000) (194.0000,48.0000);D Aligned e0.s1.Start e0.s1.End;D Aligned e0.s2.Start e0.s2.End"
        )]
        [InlineData(
            "c30",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 0,0 0,80 -20,40 -;do DCALIGNED Object 60,0 50,-20 -;do -PARAMETERS Edit d1 96 -;do -PARAMETERS Edit d2 85 -",
            "LWPOLYLINE (0.0000,0.0000) (85.0000,0.0000) (120.0000,80.0000) (0.0000,96.0000);D Aligned e0.s0.Start e0.s0.End;D Aligned e0.s0.Start e0.s3.Start"
        )]
        [InlineData(
            "c03",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 100,0 0,0 50,-20 -;do DCALIGNED Object 0,32 -20,40 -;do -PARAMETERS Edit d1 120 -;do -PARAMETERS Edit d2 68 -",
            "LWPOLYLINE (-20.0000,12.0000) (100.0000,12.0000) (120.0000,80.0000) (-20.0000,80.0000);D Aligned e0.s0.End e0.s0.Start;D Aligned e0.s3.Start e0.s0.Start"
        )]
        public void AValueChanged_HoldsThePointPickedFirst(string tag, int removed, string script, string expected) =>
            Check(tag, removed, script, expected);

        /// <summary>
        /// A radius grows an arc about its centre, its ends keeping their directions, unless a point joined to it holds; an
        /// angle holds the segment picked first and turns the other, keeping its length.
        /// </summary>
        [Theory]
        [InlineData(
            "arad",
            0,
            "arc 0,0 50 0 120;do DCRADIUS 25,43.3013 40,70 -;do -PARAMETERS Edit rad1 65 -",
            "ARC (0.0000,0.0000) r65.0000 r0.0000 r2.0944;D Radius e0.Whole"
        )]
        [InlineData(
            "adia",
            0,
            "arc 0,0 50 0 120;do DCDIAMETER 25,43.3013 40,70 -;do -PARAMETERS Edit dia1 130 -",
            "ARC (0.0000,0.0000) r65.0000 r0.0000 r2.0944;D Diameter e0.Whole"
        )]
        [InlineData(
            "rj",
            0,
            "arc 0,0 50 0 120;line 50,0 90,0;do GCCOINCIDENT 49,8 56,0;do DCRADIUS 25,43.3013 40,70 -;do -PARAMETERS Edit rad1 65 -",
            "ARC (-15.0000,0.0000) r65.0000 r0.0000 r2.0944 | LINE (50.0000,0.0000) (90.0000,0.0000);D Radius e0.Whole;G Coincident e0.Start e1.Start"
        )]
        [InlineData(
            "rt",
            0,
            "arc 0,0 50 0 120;line -25,43.3013 -80,43.3013;do GCCOINCIDENT -20,46 -30,43.3013;do DCRADIUS 25,43.3013 40,70 -;do -PARAMETERS Edit rad1 40 -",
            "ARC (-5.0000,8.6603) r40.0000 r0.0000 r2.0944 | LINE (-25.0000,43.3013) (-80.0000,43.3013);D Radius e0.Whole;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "parad",
            0,
            "pl 0,0,0 100,0,0.414214 140,40,0 140,100,0;do DCRADIUS 128.284,11.716 160,-10 -;do -PARAMETERS Edit rad1 55 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,-15.0000) b0.4142 (155.0000,40.0000) (140.0000,100.0000);D Radius e0.s1.Whole"
        )]
        [InlineData(
            "gq12",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCANGULAR 60,0 112,48 90,20 -;do -PARAMETERS Edit ang1 90 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (100.0000,82.4621) (0.0000,80.0000);D Angular e0.s0.Whole e0.s1.Whole dir 1"
        )]
        [InlineData(
            "gq21",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCANGULAR 112,48 60,0 90,20 -;do -PARAMETERS Edit ang1 90 -",
            "LWPOLYLINE (2.9857,24.2536) (100.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Angular e0.s1.Whole e0.s0.Whole dir -1"
        )]
        [InlineData(
            "gs23",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCANGULAR 118,36 165,60 150,45 -;do -PARAMETERS Edit ang1 135 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (196.4078,82.1359);D Angular e0.s1.Whole e0.s2.Whole dir 2"
        )]
        [InlineData(
            "gs32",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCANGULAR 165,60 118,36 150,45 -;do -PARAMETERS Edit ang1 135 -",
            "LWPOLYLINE (0.0000,0.0000) (82.5658,12.5658) (130.0000,60.0000) (200.0000,60.0000);D Angular e0.s2.Whole e0.s1.Whole dir -2"
        )]
        [InlineData(
            "gp12",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCANGULAR 60,0 118,36 100,25 -;do -PARAMETERS Edit ang1 135 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (147.4342,47.4342) (200.0000,60.0000);D Angular e0.s0.Whole e0.s1.Whole dir -2"
        )]
        [InlineData(
            "gp21",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCANGULAR 118,36 60,0 100,25 -;do -PARAMETERS Edit ang1 135 -",
            "LWPOLYLINE (5.1317,-31.6228) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Angular e0.s1.Whole e0.s0.Whole dir 2"
        )]
        [InlineData(
            "g12",
            0,
            "line 0,0 100,0;line 0,0 80,60;do DCANGULAR 60,0 40,30 45,15 -;do -PARAMETERS Edit ang1 55 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (57.3576,81.9152);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "g21",
            0,
            "line 0,0 100,0;line 0,0 80,60;do DCANGULAR 40,30 60,0 45,15 -;do -PARAMETERS Edit ang1 55 -",
            "LINE (0.0000,0.0000) (95.0352,-31.1176) | LINE (0.0000,0.0000) (80.0000,60.0000);D Angular e1.Whole e0.Whole dir -1"
        )]
        [InlineData(
            "g3a",
            0,
            "line 0,0 100,0;line 0,0 80,60;do DCANGULAR 3Point 0,0 100,0 80,60 45,15 -;do -PARAMETERS Edit ang1 55 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (57.3576,81.9152);D Angular e1.Start e0.End e1.End dir 1"
        )]
        [InlineData(
            "g3b",
            0,
            "line 0,0 100,0;line 0,0 80,60;do DCANGULAR 3Point 0,0 80,60 100,0 45,15 -;do -PARAMETERS Edit ang1 55 -",
            "LINE (0.0000,0.0000) (95.0352,-31.1176) | LINE (0.0000,0.0000) (80.0000,60.0000);D Angular e1.Start e1.End e0.End dir -1"
        )]
        [InlineData(
            "aef",
            0,
            "arc 0,0 50 0 120;do DCALIGNED 50,0 -25,43.3013 30,90 -;do -PARAMETERS Edit d1 95 -",
            "ARC (1.0575,10.2292) r50.0000 r6.0771 r2.3004;D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "aer",
            0,
            "arc 0,0 50 0 120;do DCALIGNED -25,43.3013 50,0 30,90 -;do -PARAMETERS Edit d1 95 -",
            "ARC (8.3300,6.0305) r50.0000 r6.0771 r2.3004;D Aligned e0.End e0.Start"
        )]
        [InlineData(
            "tcf",
            0,
            "circle 0,0 10;circle 80,30 10;do DCALIGNED 0,0 80,30 30,40 -;do -PARAMETERS Edit d1 110 -",
            "CIRCLE (0.0000,0.0000) r10.0000 | CIRCLE (80.0000,30.0000) r10.0000"
        )]
        [InlineData(
            "tmr",
            0,
            "line 0,0 40,0;circle 80,30 10;do DCALIGNED 80,30 40,0 40,40 -;do -PARAMETERS Edit d1 65 -",
            "LINE (0.0000,0.0000) (40.0000,0.0000) | CIRCLE (80.0000,30.0000) r10.0000"
        )]
        [InlineData(
            "fs",
            0,
            "line 0,0 100,40;do GCFIX 0,0;do DCALIGNED 100,40 0,0 57.428,1.43 -;do -PARAMETERS Edit d1 129.2 -",
            "LINE (0.0000,0.0000) (119.9592,47.9837);D Aligned e0.End e0.Start;G Fix e0.Start"
        )]
        [InlineData(
            "fe",
            0,
            "line 0,0 100,40;do GCFIX 100,40;do DCALIGNED 0,0 100,40 57.428,1.43 -;do -PARAMETERS Edit d1 129.2 -",
            "LINE (-19.9592,-7.9837) (100.0000,40.0000);D Aligned e0.Start e0.End;G Fix e0.End"
        )]
        public void ARadiusOrAnAngleChanged_MovesAsAutoCad(string tag, int removed, string script, string expected) =>
            Check(tag, removed, script, expected);

        /// <summary>
        /// The vertex a closed polyline starts at is named on segment 0, also where the closing segment was picked.
        /// </summary>
        [Theory]
        [InlineData(
            "tlast",
            0,
            "plc 0,0 100,0 40,70;do DCALIGNED Object 16,28 2.635,44.923 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (40.0000,70.0000);D Aligned e0.s2.Start e0.s0.Start"
        )]
        [InlineData(
            "tpts",
            0,
            "plc 0,0 100,0 40,70;do DCALIGNED 40,70 0,0 2.635,44.923 -",
            "LWPOLYLINE (-0.0000,-0.0000) (100.0000,-0.0000) (40.0000,70.0000);D Aligned e0.s2.Start e0.s0.Start"
        )]
        [InlineData(
            "tfirst",
            0,
            "plc 0,0 100,0 40,70;do DCALIGNED Object 60,0 50,-20 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (40.0000,70.0000);D Aligned e0.s0.Start e0.s0.End"
        )]
        [InlineData(
            "qlast",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED Object 0,32 -20,40 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s3.Start e0.s0.Start"
        )]
        [InlineData(
            "qpts",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED 0,80 0,0 -20,40 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s3.Start e0.s0.Start"
        )]
        [InlineData(
            "qfirst",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED Object 60,0 50,-20 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s0.Start e0.s0.End"
        )]
        [InlineData(
            "qmid",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCALIGNED Object 112,48 129.403,35.149 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,-0.0000) (120.0000,80.0000) (0.0000,80.0000);D Aligned e0.s1.Start e0.s1.End"
        )]
        [InlineData(
            "nlast",
            0,
            "plc 0,0 100,0 130,60 50,110 -30,60;do DCALIGNED Object -12,24 -32.889,21.056 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (50.0000,110.0000) (-30.0000,60.0000);D Aligned e0.s4.Start e0.s0.Start"
        )]
        [InlineData(
            "npts",
            0,
            "plc 0,0 100,0 130,60 50,110 -30,60;do DCALIGNED -30,60 0,0 -32.889,21.056 -",
            "LWPOLYLINE (0.0000,-0.0000) (100.0000,-0.0000) (130.0000,60.0000) (50.0000,110.0000) (-30.0000,60.0000);D Aligned e0.s4.Start e0.s0.Start"
        )]
        [InlineData(
            "nfirst",
            0,
            "plc 0,0 100,0 130,60 50,110 -30,60;do DCALIGNED Object 60,0 50,-20 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (50.0000,110.0000) (-30.0000,60.0000);D Aligned e0.s0.Start e0.s0.End"
        )]
        public void TheLastSegmentOfAClosedPolyline_NamesItsEndAsSegmentNought(
            string tag,
            int removed,
            string script,
            string expected
        ) => Check(tag, removed, script, expected);

        /// <summary>
        /// MIRROR with the source erased leaves every object where it was put: a constraint the mirrored one still meets
        /// stays, another goes and is counted. Of two joined lines one mirrored: 1 constraint(s) removed, the other stays.
        /// </summary>
        [Theory]
        [InlineData(
            "jmir0",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "jmir1",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (72.4771,-91.7431) (39.4495,-141.8349)"
        )]
        [InlineData(
            "emir0",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (10.0000,40.0000) (95.7493,91.4496);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "emir1",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (-24.6789,-75.5963) (18.5891,-165.7511);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "pmir0",
            1,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (10.0000,40.0000) (90.0000,40.0000)"
        )]
        [InlineData(
            "pmir1",
            1,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (-24.6789,-75.5963) (42.1101,-119.6330)"
        )]
        [InlineData(
            "tmir0",
            1,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MIRROR #0 - 0,-20 100,-50 Yes",
            "CIRCLE (14.2202,-89.2661) r30.0000 | LINE (0.0000,0.0000) (100.0000,0.0000)"
        )]
        [InlineData(
            "tmir1",
            1,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MIRROR #1 - 0,-20 100,-50 Yes",
            "CIRCLE (50.0000,30.0000) r30.0000 | LINE (-11.0092,-36.6972) (72.4771,-91.7431)"
        )]
        [InlineData(
            "h0",
            1,
            "line 0,0 100,0;line 20,40 90,40;do GCHORIZONTAL 50,0;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (20.0000,40.0000) (90.0000,40.0000)"
        )]
        [InlineData(
            "h1",
            0,
            "line 0,0 100,0;line 20,40 90,40;do GCHORIZONTAL 50,0;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (-16.3303,-81.1009) (42.1101,-119.6330);G Horizontal e0.Whole"
        )]
        [InlineData(
            "h2",
            1,
            "line 0,0 100,0;line 20,40 90,40;do GCHORIZONTAL 50,0;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (-16.3303,-81.1009) (42.1101,-119.6330)"
        )]
        [InlineData(
            "v0",
            1,
            "line 0,0 0,80;line 30,0 30,50;do GCVERTICAL 0,40;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (-55.0459,-103.4862) | LINE (30.0000,0.0000) (30.0000,50.0000)"
        )]
        [InlineData(
            "v2",
            1,
            "line 0,0 0,80;line 30,0 30,50;do GCVERTICAL 0,40;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (-55.0459,-103.4862) | LINE (14.0367,-53.2110) (-13.4862,-94.9541)"
        )]
        [InlineData(
            "perp0",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCPERPENDICULAR 50,0 100,30;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "perp1",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCPERPENDICULAR 50,0 100,30;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (72.4771,-91.7431) (39.4495,-141.8349)"
        )]
        [InlineData(
            "perp2",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCPERPENDICULAR 50,0 100,30;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (72.4771,-91.7431) (39.4495,-141.8349);G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "col0",
            1,
            "line 0,0 40,0;line 60,0 100,0;do GCCOLLINEAR 20,0 80,0;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (22.3853,-58.7156) | LINE (60.0000,0.0000) (100.0000,0.0000)"
        )]
        [InlineData(
            "col1",
            1,
            "line 0,0 40,0;line 60,0 100,0;do GCCOLLINEAR 20,0 80,0;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (40.0000,0.0000) | LINE (39.0826,-69.7248) (72.4771,-91.7431)"
        )]
        [InlineData(
            "col2",
            0,
            "line 0,0 40,0;line 60,0 100,0;do GCCOLLINEAR 20,0 80,0;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (22.3853,-58.7156) | LINE (39.0826,-69.7248) (72.4771,-91.7431);G Collinear e0.Whole e1.Whole"
        )]
        [InlineData(
            "con0",
            1,
            "circle 0,0 30;circle 0,0 50;do GCCONCENTRIC 30,0 50,0;do MIRROR #0 - 0,-20 100,-50 Yes",
            "CIRCLE (-11.0092,-36.6972) r30.0000 | CIRCLE (0.0000,0.0000) r50.0000"
        )]
        [InlineData(
            "con1",
            1,
            "circle 0,0 30;circle 0,0 50;do GCCONCENTRIC 30,0 50,0;do MIRROR #1 - 0,-20 100,-50 Yes",
            "CIRCLE (0.0000,0.0000) r30.0000 | CIRCLE (-11.0092,-36.6972) r50.0000"
        )]
        [InlineData(
            "con2",
            0,
            "circle 0,0 30;circle 0,0 50;do GCCONCENTRIC 30,0 50,0;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "CIRCLE (-11.0092,-36.6972) r30.0000 | CIRCLE (-11.0092,-36.6972) r50.0000;G Concentric e0.Whole e1.Whole"
        )]
        [InlineData(
            "eqr0",
            0,
            "circle 0,0 30;circle 90,0 20;do GCEQUAL 30,0 110,0;do MIRROR #0 - 0,-20 100,-50 Yes",
            "CIRCLE (-11.0092,-36.6972) r30.0000 | CIRCLE (90.0000,0.0000) r30.0000;G EqualRadius e0.Whole e1.Whole"
        )]
        [InlineData(
            "fix0",
            2,
            "line 0,0 100,0;line 100,0 100,60;do GCFIX 0,0;do GCCOINCIDENT 90,0 100,12;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "fix1",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCFIX 0,0;do GCCOINCIDENT 90,0 100,12;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (72.4771,-91.7431) (39.4495,-141.8349);G Fix e0.Start"
        )]
        [InlineData(
            "fix2",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCFIX 0,0;do GCCOINCIDENT 90,0 100,12;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (72.4771,-91.7431) (39.4495,-141.8349);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "fixo0",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCFIX Object 50,0;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "fixo2",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCFIX Object 50,0;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (72.4771,-91.7431) (39.4495,-141.8349)"
        )]
        [InlineData(
            "dim0",
            1,
            "line 0,0 100,0;line 100,0 100,60;do DCALIGNED 0,0 100,0 50,-20 -;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "dim1",
            1,
            "line 0,0 100,0;line 100,0 100,60;do DCALIGNED 0,0 100,0 50,-20 -;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (72.4771,-91.7431) (39.4495,-141.8349)"
        )]
        [InlineData(
            "dim2",
            0,
            "line 0,0 100,0;line 100,0 100,60;do DCALIGNED 0,0 100,0 50,-20 -;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (72.4771,-91.7431) (39.4495,-141.8349);D Aligned e0.Start e1.Start"
        )]
        [InlineData(
            "dim20",
            2,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do DCALIGNED 0,0 100,60 40,40 -;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "dim21",
            2,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do DCALIGNED 0,0 100,60 40,40 -;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (72.4771,-91.7431) (39.4495,-141.8349)"
        )]
        [InlineData(
            "dim22",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do DCALIGNED 0,0 100,60 40,40 -;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-11.0092,-36.6972) (72.4771,-91.7431) | LINE (72.4771,-91.7431) (39.4495,-141.8349);D Aligned e0.Start e1.End;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "rad0",
            0,
            "circle 0,0 30;circle 90,0 20;do DCRADIUS 30,0 40,30 -;do MIRROR #0 - 0,-20 100,-50 Yes",
            "CIRCLE (-11.0092,-36.6972) r30.0000 | CIRCLE (90.0000,0.0000) r20.0000;D Radius e0.Whole"
        )]
        [InlineData(
            "rad1",
            0,
            "circle 0,0 30;circle 90,0 20;do DCRADIUS 30,0 40,30 -;do MIRROR #1 - 0,-20 100,-50 Yes",
            "CIRCLE (0.0000,0.0000) r30.0000 | CIRCLE (64.1284,-86.2385) r20.0000;D Radius e0.Whole"
        )]
        [InlineData(
            "sym0",
            1,
            "line 10,10 40,60;line 90,10 60,60;line 50,0 50,90;do GCSYMMETRIC 20,27 80,27 50,45;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-8.1651,-50.5505) (-10.6422,-108.8073) | LINE (90.0000,10.0000) (60.0000,60.0000) | LINE (50.0000,0.0000) (50.0000,90.0000)"
        )]
        [InlineData(
            "sym1",
            1,
            "line 10,10 40,60;line 90,10 60,60;line 50,0 50,90;do GCSYMMETRIC 20,27 80,27 50,45;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (10.0000,10.0000) (40.0000,60.0000) | LINE (58.6239,-94.5872) (6.0550,-119.8165) | LINE (50.0000,0.0000) (50.0000,90.0000)"
        )]
        [InlineData(
            "sym2",
            1,
            "line 10,10 40,60;line 90,10 60,60;line 50,0 50,90;do GCSYMMETRIC 20,27 80,27 50,45;do MIRROR #2 - 0,-20 100,-50 Yes",
            "LINE (10.0000,10.0000) (40.0000,60.0000) | LINE (90.0000,10.0000) (60.0000,60.0000) | LINE (30.7339,-64.2202) (-18.8073,-139.3578)"
        )]
        [InlineData(
            "plh",
            1,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 50,0;do DCALIGNED 0,0 100,0 50,-20 -;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LWPOLYLINE (-11.0092,-36.6972) (72.4771,-91.7431) (64.4954,-158.3486) (122.9358,-196.8807);D Aligned e0.s0.Start e0.s0.End"
        )]
        [InlineData(
            "plc",
            2,
            "pl 0,0 100,0 130,60 200,60;line 200,60 260,60;do GCHORIZONTAL 50,0;do GCCOINCIDENT 190,60 206,60;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LWPOLYLINE (-11.0092,-36.6972) (72.4771,-91.7431) (64.4954,-158.3486) (122.9358,-196.8807) | LINE (200.0000,60.0000) (260.0000,60.0000)"
        )]
        [InlineData(
            "pln",
            1,
            "pl 0,0 100,0 130,60 200,60;line 200,60 260,60;do GCPARALLEL 50,0 230,60;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000) | LINE (122.9358,-196.8807) (173.0275,-229.9083)"
        )]
        [InlineData(
            "jvm",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MIRROR #0 - 150,0 150,10 Yes",
            "LINE (300.0000,0.0000) (200.0000,0.0000) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "jhm",
            1,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MIRROR #0 - 0,-30 10,-30 Yes",
            "LINE (0.0000,-60.0000) (100.0000,-60.0000) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "jax",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MIRROR #0 - 100,0 100,10 Yes",
            "LINE (200.0000,0.0000) (100.0000,0.0000) | LINE (100.0000,0.0000) (100.0000,60.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "hvm",
            0,
            "line 0,0 100,0;line 20,40 90,40;do GCHORIZONTAL 50,0;do MIRROR #0 - 150,0 150,10 Yes",
            "LINE (300.0000,0.0000) (200.0000,0.0000) | LINE (20.0000,40.0000) (90.0000,40.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "hax",
            0,
            "line 0,0 100,0;line 20,40 90,40;do GCHORIZONTAL 50,0;do MIRROR #0 - 100,0 100,10 Yes",
            "LINE (200.0000,0.0000) (100.0000,0.0000) | LINE (20.0000,40.0000) (90.0000,40.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "parvm",
            0,
            "line 0,0 100,0;line 20,40 90,40;do GCPARALLEL 50,0 50,40;do MIRROR #0 - 150,0 150,10 Yes",
            "LINE (300.0000,0.0000) (200.0000,0.0000) | LINE (20.0000,40.0000) (90.0000,40.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "parax",
            0,
            "line 0,0 100,0;line 20,40 90,40;do GCPARALLEL 50,0 50,40;do MIRROR #0 - 100,0 100,10 Yes",
            "LINE (200.0000,0.0000) (100.0000,0.0000) | LINE (20.0000,40.0000) (90.0000,40.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "dhvm",
            1,
            "line 0,0 100,0;line 100,0 100,60;do DCHORIZONTAL 0,0 100,0 50,-20 -;do MIRROR #0 - 150,0 150,10 Yes",
            "LINE (300.0000,0.0000) (200.0000,0.0000) | LINE (100.0000,0.0000) (100.0000,60.0000)"
        )]
        [InlineData(
            "dhhm",
            0,
            "line 0,0 100,0;line 100,0 100,60;do DCHORIZONTAL 0,0 100,0 50,-20 -;do MIRROR #0 - 0,-30 10,-30 Yes",
            "LINE (0.0000,-60.0000) (100.0000,-60.0000) | LINE (100.0000,0.0000) (100.0000,60.0000);D Horizontal e0.Start e1.Start"
        )]
        [InlineData(
            "dhax",
            0,
            "line 0,0 100,0;line 100,0 100,60;do DCHORIZONTAL 0,0 100,0 50,-20 -;do MIRROR #0 - 100,0 100,10 Yes",
            "LINE (200.0000,0.0000) (100.0000,0.0000) | LINE (100.0000,0.0000) (100.0000,60.0000);D Horizontal e0.Start e1.Start"
        )]
        [InlineData(
            "dhxvm",
            0,
            "line 0,0 80,60;do DCHORIZONTAL 0,0 80,60 40,-20 -;do MIRROR #0 - 150,0 150,10 Yes",
            "LINE (300.0000,0.0000) (220.0000,60.0000);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "dhxax",
            0,
            "line 0,0 80,60;do DCHORIZONTAL 0,0 80,60 40,-20 -;do MIRROR #0 - 100,0 100,10 Yes",
            "LINE (200.0000,0.0000) (120.0000,60.0000);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "davm",
            0,
            "line 0,0 80,60;do DCALIGNED 0,0 80,60 40,50 -;do MIRROR #0 - 150,0 150,10 Yes",
            "LINE (300.0000,0.0000) (220.0000,60.0000);D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "anvm",
            1,
            "line 0,0 100,0;line 0,0 80,60;do DCANGULAR 60,0 40,30 45,15 -;do MIRROR #0 - 150,0 150,10 Yes",
            "LINE (300.0000,0.0000) (200.0000,0.0000) | LINE (0.0000,0.0000) (80.0000,60.0000)"
        )]
        [InlineData(
            "anhm",
            0,
            "line 0,0 100,0;line 0,0 80,60;do DCANGULAR 60,0 40,30 45,15 -;do MIRROR #0 - 0,-30 10,-30 Yes",
            "LINE (0.0000,-60.0000) (100.0000,-60.0000) | LINE (0.0000,0.0000) (80.0000,60.0000);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "anax",
            1,
            "line 0,0 100,0;line 0,0 80,60;do DCANGULAR 60,0 40,30 45,15 -;do MIRROR #0 - 100,0 100,10 Yes",
            "LINE (200.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (80.0000,60.0000)"
        )]
        [InlineData(
            "tgvm",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MIRROR #0 - 150,0 150,10 Yes",
            "CIRCLE (250.0000,30.0000) r30.0000 | LINE (0.0000,0.0000) (100.0000,0.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tghm",
            1,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MIRROR #0 - 0,-30 10,-30 Yes",
            "CIRCLE (50.0000,-90.0000) r30.0000 | LINE (0.0000,0.0000) (100.0000,0.0000)"
        )]
        [InlineData(
            "tgax",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MIRROR #0 - 100,0 100,10 Yes",
            "CIRCLE (150.0000,30.0000) r30.0000 | LINE (0.0000,0.0000) (100.0000,0.0000);G Tangent e0.Whole e1.Whole"
        )]
        public void MirrorWithErase_KeepsOnlyWhatTheMirroredObjectStillMeets(
            string tag,
            int removed,
            string script,
            string expected
        ) => Check(tag, removed, script, expected);

        /// <summary>
        /// ROTATE, SCALE and MOVE of one of two joined, equal, parallel or tangent objects keep the constraint: the other
        /// follows.
        /// </summary>
        [Theory]
        [InlineData(
            "jrot0",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do ROTATE #0 - 0,-20 30",
            "LINE (-10.0000,-2.6795) (76.6025,47.3205) | LINE (76.6025,47.3205) (76.6025,107.3205);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "jrot1",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do ROTATE #1 - 0,-20 30",
            "LINE (-23.3975,47.3205) (76.6025,47.3205) | LINE (76.6025,47.3205) (46.6025,99.2820);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "jsca0",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do SCALE #0 - 0,0 1.5",
            "LINE (0.0000,0.0000) (150.0000,0.0000) | LINE (150.0000,0.0000) (150.0000,60.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "jsca1",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do SCALE #1 - 0,0 1.5",
            "LINE (50.0000,0.0000) (150.0000,0.0000) | LINE (150.0000,0.0000) (150.0000,90.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "jmov0",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MOVE #0 - 0,0 10,15",
            "LINE (10.0000,15.0000) (110.0000,15.0000) | LINE (110.0000,15.0000) (110.0000,75.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "jmov1",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MOVE #1 - 0,0 10,15",
            "LINE (10.0000,15.0000) (110.0000,15.0000) | LINE (110.0000,15.0000) (110.0000,75.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "jmik0",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MIRROR #0 - 0,-20 100,-50 No",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (100.0000,0.0000) (100.0000,60.0000) | LINE (-11.0092,-36.6972) (72.4771,-91.7431);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "jmik1",
            0,
            "line 0,0 100,0;line 100,0 100,60;do GCCOINCIDENT 90,0 100,12;do MIRROR #1 - 0,-20 100,-50 No",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (100.0000,0.0000) (100.0000,60.0000) | LINE (72.4771,-91.7431) (39.4495,-141.8349);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "erot0",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do ROTATE #0 - 0,-20 30",
            "LINE (-10.0000,-2.6795) (76.6025,47.3205) | LINE (10.0000,40.0000) (95.7493,91.4496);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "erot1",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do ROTATE #1 - 0,-20 30",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (-21.3397,36.9615) (27.1965,124.3928);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "esca0",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do SCALE #0 - 0,0 1.5",
            "LINE (0.0000,0.0000) (150.0000,0.0000) | LINE (10.0000,40.0000) (138.6239,117.1744);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "esca1",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do SCALE #1 - 0,0 1.5",
            "LINE (0.0000,0.0000) (150.0000,0.0000) | LINE (15.0000,60.0000) (143.6239,137.1744);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "emov0",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do MOVE #0 - 0,0 10,15",
            "LINE (10.0000,15.0000) (110.0000,15.0000) | LINE (10.0000,40.0000) (95.7493,91.4496);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "emov1",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do MOVE #1 - 0,0 10,15",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (20.0000,55.0000) (105.7493,106.4496);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "emik0",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do MIRROR #0 - 0,-20 100,-50 No",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (10.0000,40.0000) (95.7493,91.4496) | LINE (-11.0092,-36.6972) (72.4771,-91.7431);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "emik1",
            0,
            "line 0,0 100,0;line 10,40 60,70;do GCEQUAL 50,0 35,55;do MIRROR #1 - 0,-20 100,-50 No",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (10.0000,40.0000) (95.7493,91.4496) | LINE (-24.6789,-75.5963) (18.5891,-165.7511);G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "prot0",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do ROTATE #0 - 0,-20 30",
            "LINE (-10.0000,-2.6795) (76.6025,47.3205) | LINE (10.0000,40.0000) (79.2820,80.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "prot1",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do ROTATE #1 - 0,-20 30",
            "LINE (0.0000,0.0000) (86.6025,50.0000) | LINE (-21.3397,36.9615) (47.9423,76.9615);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "psca0",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do SCALE #0 - 0,0 1.5",
            "LINE (0.0000,0.0000) (150.0000,0.0000) | LINE (10.0000,40.0000) (90.0000,40.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "psca1",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do SCALE #1 - 0,0 1.5",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (15.0000,60.0000) (135.0000,60.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "pmov0",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do MOVE #0 - 0,0 10,15",
            "LINE (10.0000,15.0000) (110.0000,15.0000) | LINE (10.0000,40.0000) (90.0000,40.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "pmov1",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do MOVE #1 - 0,0 10,15",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (20.0000,55.0000) (100.0000,55.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "pmik0",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do MIRROR #0 - 0,-20 100,-50 No",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (10.0000,40.0000) (90.0000,40.0000) | LINE (-11.0092,-36.6972) (72.4771,-91.7431);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "pmik1",
            0,
            "line 0,0 100,0;line 10,40 90,40;do GCPARALLEL 50,0 50,40;do MIRROR #1 - 0,-20 100,-50 No",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (10.0000,40.0000) (90.0000,40.0000) | LINE (-24.6789,-75.5963) (42.1101,-119.6330);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "trot0",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do ROTATE #0 - 0,-20 30",
            "CIRCLE (18.3013,48.3013) r30.0000 | LINE (0.0000,18.3013) (100.0000,18.3013);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tsca0",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do SCALE #0 - 0,0 1.5",
            "CIRCLE (75.0000,45.0000) r45.0000 | LINE (0.0000,0.0000) (100.0000,0.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tsca1",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do SCALE #1 - 0,0 1.5",
            "CIRCLE (50.0000,30.0000) r30.0000 | LINE (0.0000,0.0000) (150.0000,0.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tmov0",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MOVE #0 - 0,0 10,15",
            "CIRCLE (60.0000,45.0000) r30.0000 | LINE (0.0000,15.0000) (100.0000,15.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tmov1",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MOVE #1 - 0,0 10,15",
            "CIRCLE (50.0000,45.0000) r30.0000 | LINE (10.0000,15.0000) (110.0000,15.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tmik0",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MIRROR #0 - 0,-20 100,-50 No",
            "CIRCLE (50.0000,30.0000) r30.0000 | LINE (0.0000,0.0000) (100.0000,0.0000) | CIRCLE (14.2202,-89.2661) r30.0000;G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tmik1",
            0,
            "circle 50,30 30;line 0,0 100,0;do GCTANGENT 80,30 80,0;do MIRROR #1 - 0,-20 100,-50 No",
            "CIRCLE (50.0000,30.0000) r30.0000 | LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (-11.0092,-36.6972) (72.4771,-91.7431);G Tangent e0.Whole e1.Whole"
        )]
        public void RotateScaleAndMoveOfOneOfTwoTied_KeepTheConstraints(
            string tag,
            int removed,
            string script,
            string expected
        ) => Check(tag, removed, script, expected);
    }
}
