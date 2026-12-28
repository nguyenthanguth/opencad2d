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
            else if (w[0] == "ellipse")
            {
                GeoPoint2 c = At(w[1]);
                GeoPoint2 m = At(w[2]);
                space.AppendEntity(
                    new DxfEllipse(
                        new GeoPoint3(c.X, c.Y, 0),
                        GeoVector3.ZAxis,
                        new GeoVector3(m.X, m.Y, 0),
                        N(w[3]),
                        0.0,
                        2.0 * Math.PI
                    )
                );
            }
            else if (w[0] == "text")
            {
                GeoPoint2 c = At(w[1]);
                space.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(c.X, c.Y, 0),
                        Height = N(w[2]),
                        TextString = "ABCD",
                        Rotation = N(w[3]) * Math.PI / 180.0,
                    }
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
                case DxfEllipse el:
                    return "ELLIPSE ("
                        + F(el.Center.X)
                        + ","
                        + F(el.Center.Y)
                        + ") m("
                        + F(el.MajorAxis.X)
                        + ","
                        + F(el.MajorAxis.Y)
                        + ") k"
                        + F(el.RadiusRatio);
                case DxfDBText t:
                    return "TEXT (" + F(t.Position.X) + "," + F(t.Position.Y) + ") a" + F(t.Rotation);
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

        // The last command of the script is refused for no place meets it: its words, and the objects and constraints as
        // they were.
        internal static void Refused(string script)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.PickAperture = 1.0;
            string[] commands = script.Split(';');

            for (int c = 0; c < commands.Length - 1; c++)
            {
                Play(document, session, commands[c]);
            }

            string before = State(document);
            int lines = session.History.Count;
            Play(document, session, commands[commands.Length - 1]);

            Assert.Contains(session.History.Skip(lines), line => line.EndsWith("Constraints cannot be satisfied."));
            Assert.Equal(before, State(document));
        }

        private static void Play(CadDocument document, CadCommandSession session, string command)
        {
            string[] w = command.Split(' ');

            if (w[0] != "do")
            {
                Draw(document, w);
                return;
            }

            foreach (string token in w.Skip(1))
            {
                if (token == "-")
                {
                    session.Enter();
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

        internal static void Check(string tag, int removed, string script, string expected)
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
                bool edit = (w[1] == "-PARAMETERS" && w[2] == "Edit") || c == commands.Length - 1;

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
                int steps = commands.Count(c => c.StartsWith("do -PARAMETERS Edit", StringComparison.Ordinal));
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
            w[1].StartsWith("DC", StringComparison.Ordinal)
            && double.TryParse(w[w.Length - 1], NumberStyles.Float, CultureInfo.InvariantCulture, out _);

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
        // At 90 two sectors hold the value. AutoCAD 2021, given 60 or 70 after it, turns the line as the one said here does
        // (ConstraintTurnsC57AcadTests).
        [InlineData(
            "gq12",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCANGULAR 60,0 112,48 90,20 -;do -PARAMETERS Edit ang1 90 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (100.0000,82.4621) (0.0000,80.0000);D Angular e0.s0.Whole e0.s1.Whole dir -2"
        )]
        // At 90 two sectors hold the value. AutoCAD 2021, given 60 or 70 after it, turns the line as the one said here does
        // (ConstraintTurnsC57AcadTests).
        [InlineData(
            "gq21",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCANGULAR 112,48 60,0 90,20 -;do -PARAMETERS Edit ang1 90 -",
            "LWPOLYLINE (2.9857,24.2536) (100.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Angular e0.s1.Whole e0.s0.Whole dir 2"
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

        // What the review wrote starts here.
        // The review's cases: two and more values changed at once are taken in the order their constraints were made.
        [Theory]
        [InlineData(
            "x1",
            0,
            "line 0,0 100,0;line 0,40 60,70;do DCALIGNED 0,0 100,0 50,-18 -;do DCALIGNED 0,40 60,70 38.05,38.9 d1/2;do -PARAMETERS Edit d1 130 -",
            "LINE (0.0000,0.0000) (130.0000,0.0000) | LINE (0.0000,40.0000) (58.1378,69.0689);D Aligned e0.Start e0.End;D Aligned e1.Start e1.End"
        )]
        [InlineData(
            "x2",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do GCVERTICAL 100,30;do GCHORIZONTAL 50,60;do GCVERTICAL 0,30;do DCALIGNED 0,0 100,0 50,-18 -;do DCALIGNED 100,0 100,60 118,30 d1/2;do -PARAMETERS Edit d1 140 -",
            "LWPOLYLINE (0.0000,0.0000) (140.0000,0.0000) (140.0000,70.0000) (0.0000,70.0000);D Aligned e0.s0.End e0.s1.End;D Aligned e0.s0.Start e0.s0.End;G Horizontal e0.s0.Whole;G Horizontal e0.s2.Whole;G Vertical e0.s1.Whole;G Vertical e0.s3.Whole"
        )]
        [InlineData(
            "x3",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do GCVERTICAL 100,30;do GCHORIZONTAL 50,60;do GCVERTICAL 0,30;do DCALIGNED 0,0 100,0 50,-18 -;do DCALIGNED 100,0 100,60 118,30 d1/2;do -PARAMETERS Edit d2 90 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (100.0000,90.0000) (-0.0000,90.0000);D Aligned e0.s0.End e0.s1.End;D Aligned e0.s0.Start e0.s0.End;G Horizontal e0.s0.Whole;G Horizontal e0.s2.Whole;G Vertical e0.s1.Whole;G Vertical e0.s3.Whole"
        )]
        [InlineData(
            "x4",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do GCVERTICAL 100,30;do GCHORIZONTAL 50,60;do GCVERTICAL 0,30;do -PARAMETERS N w 100;do DCALIGNED 100,0 0,0 50,18 w;do DCALIGNED 100,60 100,0 82,30 w/2;do -PARAMETERS Edit w 150 -",
            "LWPOLYLINE (-50.0000,10.0000) (100.0000,10.0000) (100.0000,85.0000) (-50.0000,85.0000);D Aligned e0.s0.End e0.s0.Start;D Aligned e0.s1.End e0.s0.End;G Horizontal e0.s0.Whole;G Horizontal e0.s2.Whole;G Vertical e0.s1.Whole;G Vertical e0.s3.Whole"
        )]
        [InlineData(
            "t0f",
            0,
            "plc 0,0 90,10 30,70;do DCALIGNED 0,0 90,10 46.988,-12.89 -;do -PARAMETERS Edit d1 113.192 -",
            "LWPOLYLINE (0.0000,0.0000) (112.4997,12.5000) (30.0000,70.0000);D Aligned e0.s0.Start e0.s0.End"
        )]
        [InlineData(
            "t2f",
            0,
            "plc 0,0 90,10 30,70;do DCALIGNED 30,70 0,0 -1.545,42.091 -;do -PARAMETERS Edit d1 60.9262 -",
            "LWPOLYLINE (6.0000,14.0000) (96.0000,24.0000) (30.0000,70.0000);D Aligned e0.s2.Start e0.s0.Start"
        )]
        [InlineData(
            "t4o",
            0,
            "plc 0,0 90,10 30,70;do DCALIGNED Object 21,49 -1.545,42.091 -;do -PARAMETERS Edit d1 95.1972 -",
            "LWPOLYLINE (-7.5000,-17.5000) (82.5000,-7.5000) (30.0000,70.0000);D Aligned e0.s2.Start e0.s0.Start"
        )]
        [InlineData(
            "pe2",
            0,
            "plc 0,0 80,-10 120,40 60,90 -10,50;do DCALIGNED -10,50 0,0 -22.65,21.47 -;do -PARAMETERS Edit d1 61.1882 -",
            "LWPOLYLINE (2.0000,-10.0000) (82.0000,-20.0000) (120.0000,40.0000) (60.0000,90.0000) (-10.0000,50.0000);D Aligned e0.s4.Start e0.s0.Start"
        )]
        [InlineData(
            "pe4",
            0,
            "plc 0,0 80,-10 120,40 60,90 -10,50;do DCHORIZONTAL 0,0 120,40 50,-40 -;do -PARAMETERS Edit d1 144 -",
            "LWPOLYLINE (0.0000,0.0000) (80.0000,-10.0000) (144.0000,40.0000) (84.0000,90.0000) (-10.0000,50.0000);D Horizontal e0.s0.Start e0.s2.Start"
        )]
        [InlineData(
            "pe8",
            0,
            "plc 0,0 80,-10 120,40 60,90 -10,50;do DCALIGNED -10,50 80,-10 25.015,5.023 -;do -PARAMETERS Edit d1 129.8 -",
            "LWPOLYLINE (0.0000,0.0000) (98.0001,-22.0001) (138.0001,27.9999) (60.0000,90.0000) (-10.0000,50.0000);D Aligned e0.s4.Start e0.s1.Start"
        )]
        [InlineData(
            "g3",
            0,
            "line 0,0 100,0;line 30,20 80,70;do DCANGULAR 10,0 70,60 -10,10 -;do -PARAMETERS Edit ang1 120 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (24.1421,24.4949) (59.4975,85.7321);D Angular e0.Whole e1.Whole dir -2"
        )]
        [InlineData(
            "g5",
            0,
            "line 0,0 100,0;line 50,-30 70,50;do DCANGULAR 90,0 66,34 85,20 -;do -PARAMETERS Edit ang1 60 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (42.0384,-26.7804) (83.2694,44.6339);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "g8",
            0,
            "plc 0,0 90,10 30,70;do DCANGULAR 15,35 45,5 20,20 -;do -PARAMETERS Edit ang1 80 -",
            "LWPOLYLINE (0.0000,0.0000) (88.1618,-20.6759) (30.0000,70.0000);D Angular e0.s2.Whole e0.s0.Whole dir -2"
        )]
        [InlineData(
            "a1a",
            0,
            "arc 20,10 40 -60 60;do DCANGULAR 60,10 90,20 -;do -PARAMETERS Edit ang1 90 -",
            "ARC (20.0000,10.0000) r40.0000 r5.2360 r0.5236;D Angular e0.Center e0.Start e0.End dir 1"
        )]
        [InlineData(
            "a2v",
            0,
            "arc 0,0 60 150 300;do DCVERTICAL 30,-51.9615 -51.9615,30 -90,0 -;do -PARAMETERS Edit d1 70 -",
            "ARC (6.1474,3.0935) r60.0000 r2.8899 r5.1212;D Vertical e0.End e0.Start"
        )]
        [InlineData(
            "a1c",
            0,
            "arc 20,10 40 -60 60;do DCALIGNED 40,44.641 40,-24.641 80,10 -;do -PARAMETERS Edit d1 50 -",
            "ARC (8.7750,19.6410) r40.0000 r5.6081 r0.6751;D Aligned e0.End e0.Start"
        )]
        [InlineData(
            "j1",
            0,
            "arc 0,0 50 0 90;line 50,0 50,-60;do GCCOINCIDENT 50,-5 49.9,3;do DCRADIUS 35.3553,35.3553 60,60 -;do -PARAMETERS Edit rad1 70 -",
            "ARC (-20.0000,0.0000) r70.0000 r0.0000 r1.5708 | LINE (50.0000,0.0000) (50.0000,-60.0000);D Radius e0.Whole;G Coincident e1.Start e0.Start"
        )]
        [InlineData(
            "j3",
            0,
            "arc 0,0 50 0 90;line 0,50 -60,50;do GCCOINCIDENT -5,50 3,49.9;do DCRADIUS 35.3553,35.3553 60,60 -;do -PARAMETERS Edit rad1 70 -",
            "ARC (-0.0000,-20.0000) r70.0000 r0.0000 r1.5708 | LINE (0.0000,50.0000) (-60.0000,50.0000);D Radius e0.Whole;G Coincident e1.Start e0.End"
        )]
        [InlineData(
            "r2",
            0,
            "circle 10,5 25;do DCDIAMETER 10,30 30,45 -;do -PARAMETERS Edit dia1 20 -",
            "CIRCLE (10.0000,5.0000) r10.0000;D Diameter e0.Whole"
        )]
        [InlineData(
            "w3",
            0,
            "line 0,0 50,0;line 50,0 80,40;line 80,40 130,40;do GCCOINCIDENT 45,0 53,4;do GCCOINCIDENT 77,36 85,40;do DCALIGNED 0,0 130,40 76.763,-18.231 -;do -PARAMETERS Edit d1 160 -",
            "LINE (0.0000,0.0000) (50.0000,0.0000) | LINE (50.0000,0.0000) (80.0000,40.0000) | LINE (80.0000,40.0000) (152.9246,47.0537);D Aligned e0.Start e2.End;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "w4",
            0,
            "line 0,0 50,0;line 50,0 80,40;line 80,40 130,40;do GCCOINCIDENT 45,0 53,4;do GCCOINCIDENT 77,36 85,40;do DCALIGNED 130,40 0,0 53.237,58.231 -;do -PARAMETERS Edit d1 160 -",
            "LINE (-22.9246,-7.0537) (27.0754,-7.0537) | LINE (27.0754,-7.0537) (57.0754,32.9463) | LINE (57.0754,32.9463) (130.0000,40.0000);D Aligned e2.End e0.Start;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "f2",
            0,
            "line 0,0 100,0;line 100,0 130,60;do GCCOINCIDENT 90,0 106,12;do GCFIX 130,60;do DCALIGNED 0,0 100,0 50,-18 -;do -PARAMETERS Edit d1 120 -",
            "LINE (0.0000,0.0000) (120.0000,0.0000) | LINE (120.0000,0.0000) (130.0000,60.0000);D Aligned e0.Start e1.Start;G Coincident e0.End e1.Start;G Fix e1.End"
        )]
        [InlineData(
            "f3",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do GCVERTICAL 100,30;do GCHORIZONTAL 50,60;do GCVERTICAL 0,30;do GCFIX Object 0,30;do DCALIGNED 0,60 100,60 50,42 -;do -PARAMETERS Edit d1 140 -",
            "LWPOLYLINE (0.0000,0.0000) (140.0000,0.0000) (140.0000,60.0000) (0.0000,60.0000);D Aligned e0.s2.End e0.s1.End;G Fix e0.s3.Whole;G Horizontal e0.s0.Whole;G Horizontal e0.s2.Whole;G Vertical e0.s1.Whole;G Vertical e0.s3.Whole"
        )]
        [InlineData(
            "f4",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do GCVERTICAL 100,30;do GCHORIZONTAL 50,60;do GCVERTICAL 0,30;do GCFIX Object 0,30;do DCALIGNED 100,60 0,60 50,78 -;do -PARAMETERS Edit d1 140 -",
            "LWPOLYLINE (0.0000,0.0000) (140.0000,0.0000) (140.0000,60.0000) (0.0000,60.0000);D Aligned e0.s1.End e0.s2.End;G Fix e0.s3.Whole;G Horizontal e0.s0.Whole;G Horizontal e0.s2.Whole;G Vertical e0.s1.Whole;G Vertical e0.s3.Whole"
        )]
        [InlineData(
            "f5",
            0,
            "circle 0,0 15;line 60,40 100,40;do GCFIX Object 0,15;do DCALIGNED 0,0 60,40 39.985,5.023 -;do -PARAMETERS Edit d1 90 -",
            "CIRCLE (0.0000,0.0000) r15.0000 | LINE (60.0000,40.0000) (100.0000,40.0000);G Fix e0.Whole"
        )]
        [InlineData(
            "f6",
            0,
            "circle 0,0 15;line 60,40 100,40;do GCFIX Object 0,15;do DCALIGNED 60,40 0,0 20.015,34.977 -;do -PARAMETERS Edit d1 90 -",
            "CIRCLE (0.0000,0.0000) r15.0000 | LINE (60.0000,40.0000) (100.0000,40.0000);G Fix e0.Whole"
        )]
        [InlineData(
            "pbr",
            0,
            "plc 0,0,0 80,0,0.5 80,60,0 0,60,0;do DCRADIUS 95,30 130,30 -;do -PARAMETERS Edit rad1 31 -",
            "LWPOLYLINE (0.0000,0.0000) (76.1000,5.2000) b0.5000 (76.1000,54.8000) (0.0000,60.0000);D Radius e0.s1.Whole"
        )]
        [InlineData(
            "pbc",
            0,
            "plc 0,0,0 80,0,0.5 80,60,0 0,60,0;do DCALIGNED 80,60 80,0 130,30 -;do -PARAMETERS Edit d1 72 -",
            "LWPOLYLINE (0.0000,0.0000) (80.0000,-12.0000) b0.7500 (80.0000,60.0000) (0.0000,60.0000);D Aligned e0.s1.End e0.s1.Start"
        )]
        public void TheReviewsValuesAsAutoCad(string tag, int removed, string script, string expected) =>
            Check(tag, removed, script, expected);

        // Which segment GCFIX and a dimensional constraint name a vertex on: the one that ends there where it is constrained
        // already, else the one that starts there.
        [Theory]
        [InlineData(
            "n1",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCVERTICAL 100,30;do GCHORIZONTAL 50,0;do DCALIGNED 100,0 100,60 118,30 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (100.0000,60.0000) (0.0000,60.0000);D Aligned e0.s0.End e0.s1.End;G Horizontal e0.s0.Whole;G Vertical e0.s1.Whole"
        )]
        [InlineData(
            "n4",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do GCVERTICAL 100,30;do DCALIGNED 100,0 0,60 59.261,45.435 -",
            "LWPOLYLINE (-0.0000,0.0000) (100.0000,0.0000) (100.0000,60.0000) (-0.0000,60.0000);D Aligned e0.s0.End e0.s3.Start;G Horizontal e0.s0.Whole;G Vertical e0.s1.Whole"
        )]
        [InlineData(
            "n5",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do GCVERTICAL 100,30;do DCALIGNED 100,60 0,0 40.739,45.435 -",
            "LWPOLYLINE (-0.0000,-0.0000) (100.0000,-0.0000) (100.0000,60.0000) (0.0000,60.0000);D Aligned e0.s1.End e0.s0.Start;G Horizontal e0.s0.Whole;G Vertical e0.s1.Whole"
        )]
        [InlineData(
            "n9",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 170,60;do GCHORIZONTAL 50,0;do DCALIGNED 0,0 130,60 72.543,13.657 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s2.Start;G Horizontal e0.s0.Whole;G Horizontal e0.s2.Whole"
        )]
        [InlineData(
            "n11",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 170,60;do DCALIGNED 100,0 200,60 159.261,14.565 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s1.Start e0.s2.End;G Horizontal e0.s2.Whole"
        )]
        [InlineData(
            "n14",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCFIX 100,0;do DCALIGNED 100,0 200,60 159.261,14.565 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s1.Start e0.s2.End;G Fix e0.s1.Start"
        )]
        [InlineData(
            "m2",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do DCALIGNED Object 100,18 118,30 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (100.0000,60.0000) (0.0000,60.0000);D Aligned e0.s0.End e0.s1.End;G Horizontal e0.s0.Whole"
        )]
        [InlineData(
            "m5",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCFIX 100,0",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);G Fix e0.s1.Start"
        )]
        [InlineData(
            "m6",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCHORIZONTAL 50,0;do GCFIX 100,0",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);G Fix e0.s0.End;G Horizontal e0.s0.Whole"
        )]
        [InlineData(
            "m12",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 100,0 200,60 159.261,14.565 -;do GCFIX 100,0",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s1.Start e0.s2.End;G Fix e0.s1.Start"
        )]
        [InlineData(
            "m13",
            0,
            "pl 0,0 100,0 130,60 200,60;do DCALIGNED 0,0 130,60 72.543,13.657 -;do GCFIX 130,60",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s0.Start e0.s2.Start;G Fix e0.s2.Start"
        )]
        [InlineData(
            "m14",
            0,
            "pl 0,0 100,0 130,60 200,60;do GCFIX 130,60;do DCALIGNED 130,60 0,0 57.457,46.343 -",
            "LWPOLYLINE (-0.0000,-0.0000) (100.0000,-0.0000) (130.0000,60.0000) (200.0000,60.0000);D Aligned e0.s2.Start e0.s0.Start;G Fix e0.s2.Start"
        )]
        // At 90 two sectors hold the value. AutoCAD 2021, given 60 or 70 after it, turns the line as the one said here does
        // (ConstraintTurnsC57AcadTests).
        [InlineData(
            "m16",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do DCANGULAR 60,0 100,40 80,20 -;do DCALIGNED 100,0 100,60 118,30 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (100.0000,60.0000) (0.0000,60.0000);D Aligned e0.s0.End e0.s1.End;D Angular e0.s0.Whole e0.s1.Whole dir -2;G Horizontal e0.s0.Whole"
        )]
        public void AVertexIsNamedAsAutoCadNamesIt(string tag, int removed, string script, string expected) =>
            Check(tag, removed, script, expected);

        // GCCOINCIDENT of a point and an object: the object of the second pick goes onto the other as it is.
        [Theory]
        [InlineData(
            "q1",
            0,
            "line 200,100 300,100;line 250,110 270,160;do GCCOINCIDENT Object 220,100 250,110",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LINE (250.0000,100.0000) (270.0000,150.0000);G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "q2",
            0,
            "line 200,100 300,100;line 250,110 270,160;do GCCOINCIDENT Object 220,100 270,160",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LINE (250.0000,50.0000) (270.0000,100.0000);G PointOnCurve e1.End e0.Whole"
        )]
        [InlineData(
            "q3",
            0,
            "line 200,100 300,100;line 250,110 270,160;do GCCOINCIDENT 250,110 Object 220,100",
            "LINE (200.0000,110.0000) (300.0000,110.0000) | LINE (250.0000,110.0000) (270.0000,160.0000);G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "q4",
            0,
            "line 200,100 300,100;arc 260,140 20 180 300;do GCCOINCIDENT Object 220,100 240,140",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | ARC (260.0000,100.0000) r20.0000 r3.1416 r5.2360;G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "q6",
            0,
            "circle 200,100 30;line 250,110 270,160;do GCCOINCIDENT Object 200,130 250,110",
            "CIRCLE (200.0000,100.0000) r30.0000 | LINE (229.4174,105.8835) (249.4174,155.8835);G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "q7",
            0,
            "line 200,100 300,100;pl 230,120 250,150 290,160;do GCCOINCIDENT Object 220,100 230,120",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LWPOLYLINE (230.0000,100.0000) (250.0000,130.0000) (290.0000,160.0000);G PointOnCurve e1.s0.Start e0.Whole"
        )]
        [InlineData(
            "q8",
            0,
            "line 200,100 300,100;pl 230,120 250,150 290,160;do GCCOINCIDENT Object 220,100 250,150",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LWPOLYLINE (230.0000,120.0000) (250.0000,100.0000) (290.0000,110.0000);G PointOnCurve e1.s1.Start e0.Whole"
        )]
        [InlineData(
            "q9",
            0,
            "line 200,100 300,100;line 250,110 270,160;do GCCOINCIDENT Object 270,160 250,100",
            "LINE (196.5517,101.3793) (296.5517,101.3793) | LINE (250.0000,110.0000) (270.0000,160.0000);G PointOnCurve e0.Mid e1.Whole"
        )]
        [InlineData(
            "q11",
            0,
            "line 200,100 300,100;line 250,110 270,160;do GCHORIZONTAL 220,100;do GCCOINCIDENT Object 220,100 250,110",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LINE (250.0000,100.0000) (270.0000,150.0000);G Horizontal e0.Whole;G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "q12",
            0,
            "line 200,100 300,100;line 250,110 270,160;do GCFIX 270,160;do GCCOINCIDENT Object 220,100 250,110",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LINE (250.0000,100.0000) (270.0000,160.0000);G Fix e1.End;G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "s1",
            0,
            "line 250,110 270,160;pl 200,50 300,60 330,120;do GCCOINCIDENT 250,110 Object 240,54",
            "LINE (250.0000,110.0000) (270.0000,160.0000) | LWPOLYLINE (194.5545,104.4554) (294.5545,114.4554) (330.0000,120.0000);G PointOnCurve e0.Start e1.s0.Whole"
        )]
        [InlineData(
            "s2",
            0,
            "line 250,110 270,160;circle 250,60 20;do GCCOINCIDENT 250,110 Object 250,80",
            "LINE (250.0000,110.0000) (270.0000,160.0000) | CIRCLE (250.0000,90.0000) r20.0000;G PointOnCurve e0.Start e1.Whole"
        )]
        [InlineData(
            "s3",
            0,
            "line 250,110 270,160;arc 250,60 30 30 150;do GCCOINCIDENT 250,110 Object 250,90",
            "LINE (250.0000,110.0000) (270.0000,160.0000) | ARC (250.0000,80.0000) r30.0000 r0.5236 r2.6180;G PointOnCurve e0.Start e1.Whole"
        )]
        [InlineData(
            "s4",
            0,
            "circle 200,100 30;arc 280,140 20 180 300;do GCCOINCIDENT Object 200,130 260,140",
            "CIRCLE (200.0000,100.0000) r30.0000 | ARC (244.9615,116.6410) r20.0000 r3.1416 r5.2360;G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "s7",
            0,
            "line 200,100 300,100;line 250,110 270,160;do GCFIX Object 220,100;do GCCOINCIDENT 250,110 Object 220,100",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LINE (250.0000,100.0000) (270.0000,150.0000);G Fix e0.Whole;G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "s8",
            0,
            "pl 200,50 300,60 330,120;line 250,110 270,160;do GCCOINCIDENT Object 240,54 270,160",
            "LWPOLYLINE (200.0000,50.0000) (300.0000,60.0000) (330.0000,120.0000) | LINE (260.1980,8.0198) (280.1980,58.0198);G PointOnCurve e1.End e0.s0.Whole"
        )]
        [InlineData(
            "s9",
            0,
            "line 200,100 300,100;line 250,110 270,160;do DCALIGNED 250,110 270,160 290,130 -;do GCCOINCIDENT Object 220,100 250,110",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LINE (250.0000,100.0000) (270.0000,150.0000);D Aligned e1.Start e1.End;G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "s10",
            0,
            "line 200,100 300,100;line 250,110 270,160;do DCALIGNED 200,100 300,100 250,80 -;do GCCOINCIDENT 250,110 Object 220,100",
            "LINE (200.0000,110.0000) (300.0000,110.0000) | LINE (250.0000,110.0000) (270.0000,160.0000);D Aligned e0.Start e0.End;G PointOnCurve e1.Start e0.Whole"
        )]
        [InlineData(
            "s11",
            0,
            "line 200,100 300,100;plc 230,120 250,150 290,160;do GCCOINCIDENT Object 220,100 230,120",
            "LINE (200.0000,100.0000) (300.0000,100.0000) | LWPOLYLINE (230.0000,100.0000) (250.0000,130.0000) (290.0000,160.0000);G PointOnCurve e1.s0.Start e0.Whole"
        )]
        [InlineData(
            "s12",
            0,
            "line 250,110 270,160;line 200,100 300,130;do GCCOINCIDENT 270,160 Object 240,112",
            "LINE (250.0000,110.0000) (270.0000,160.0000) | LINE (189.2661,135.7798) (289.2661,165.7798);G PointOnCurve e0.End e1.Whole"
        )]
        public void APointPutOnAnObjectMovesAsAutoCadMovesIt(string tag, int removed, string script, string expected) =>
            Check(tag, removed, script, expected);

        // MIRROR, ROTATE, SCALE and MOVE of one of two and of two of three tied objects, and the copies MIRROR and ROTATE
        // make of level and upright lines.
        [Theory]
        [InlineData(
            "j2mir0",
            1,
            "line 20,20 120,20;line 120,20 120,80;do GCCOINCIDENT 110,20 120,30;do MIRROR #0 - 0,-20 100,-50 Yes",
            "LINE (-5.3211,-64.4037) (78.1651,-119.4495) | LINE (120.0000,20.0000) (120.0000,80.0000)"
        )]
        [InlineData(
            "j2mik0",
            0,
            "line 20,20 120,20;line 120,20 120,80;do GCCOINCIDENT 110,20 120,30;do MIRROR #0 - 0,-20 100,-50 No",
            "LINE (20.0000,20.0000) (120.0000,20.0000) | LINE (120.0000,20.0000) (120.0000,80.0000) | LINE (-5.3211,-64.4037) (78.1651,-119.4495);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "j2rot0",
            0,
            "line 20,20 120,20;line 120,20 120,80;do GCCOINCIDENT 110,20 120,30;do ROTATE #0 - 20,20 40",
            "LINE (20.0000,20.0000) (96.6044,84.2788) | LINE (96.6044,84.2788) (96.6044,144.2788);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "j2mir1",
            1,
            "line 20,20 120,20;line 120,20 120,80;do GCCOINCIDENT 110,20 120,30;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (20.0000,20.0000) (120.0000,20.0000) | LINE (78.1651,-119.4495) (45.1376,-169.5413)"
        )]
        [InlineData(
            "j2miv1",
            1,
            "line 20,20 120,20;line 120,20 120,80;do GCCOINCIDENT 110,20 120,30;do MIRROR #1 - 200,0 200,10 Yes",
            "LINE (20.0000,20.0000) (120.0000,20.0000) | LINE (280.0000,20.0000) (280.0000,80.0000)"
        )]
        [InlineData(
            "j3mir01",
            1,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-5.3211,-64.4037) (36.4220,-91.9266) | LINE (36.4220,-91.9266) (39.4495,-141.8349) | LINE (100.0000,60.0000) (150.0000,60.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "j3mik01",
            0,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #0,1 - 0,-20 100,-50 No",
            "LINE (20.0000,20.0000) (70.0000,20.0000) | LINE (70.0000,20.0000) (100.0000,60.0000) | LINE (100.0000,60.0000) (150.0000,60.0000) | LINE (-5.3211,-64.4037) (36.4220,-91.9266) | LINE (36.4220,-91.9266) (39.4495,-141.8349);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e3.End e4.Start"
        )]
        [InlineData(
            "j3rot01",
            0,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do ROTATE #0,1 - 20,20 40",
            "LINE (20.0000,20.0000) (58.3022,52.1394) | LINE (58.3022,52.1394) (55.5721,102.0648) | LINE (55.5721,102.0648) (105.5721,102.0648);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "j3sca01",
            0,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do SCALE #0,1 - 20,20 1.4",
            "LINE (20.0000,20.0000) (90.0000,20.0000) | LINE (90.0000,20.0000) (132.0000,76.0000) | LINE (132.0000,76.0000) (182.0000,76.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "j3mov01",
            0,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MOVE #0,1 - 0,0 -12,9",
            "LINE (8.0000,29.0000) (58.0000,29.0000) | LINE (58.0000,29.0000) (88.0000,69.0000) | LINE (88.0000,69.0000) (138.0000,69.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "j3mir12",
            1,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #1,2 - 0,-20 100,-50 Yes",
            "LINE (20.0000,20.0000) (70.0000,20.0000) | LINE (36.4220,-91.9266) (39.4495,-141.8349) | LINE (39.4495,-141.8349) (81.1927,-169.3578);G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "j3miv12",
            1,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #1,2 - 200,0 200,10 Yes",
            "LINE (20.0000,20.0000) (70.0000,20.0000) | LINE (330.0000,20.0000) (300.0000,60.0000) | LINE (300.0000,60.0000) (250.0000,60.0000);G Coincident e1.End e2.Start"
        )]
        [InlineData(
            "j3mir02",
            2,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #0,2 - 0,-20 100,-50 Yes",
            "LINE (-5.3211,-64.4037) (36.4220,-91.9266) | LINE (70.0000,20.0000) (100.0000,60.0000) | LINE (39.4495,-141.8349) (81.1927,-169.3578)"
        )]
        [InlineData(
            "j3miv02",
            2,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #0,2 - 200,0 200,10 Yes",
            "LINE (380.0000,20.0000) (330.0000,20.0000) | LINE (70.0000,20.0000) (100.0000,60.0000) | LINE (300.0000,60.0000) (250.0000,60.0000)"
        )]
        [InlineData(
            "j3mir1",
            2,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (20.0000,20.0000) (70.0000,20.0000) | LINE (36.4220,-91.9266) (39.4495,-141.8349) | LINE (100.0000,60.0000) (150.0000,60.0000)"
        )]
        [InlineData(
            "j3miv1",
            2,
            "line 20,20 70,20;line 70,20 100,60;line 100,60 150,60;do GCCOINCIDENT 65,20 73,24;do GCCOINCIDENT 97,56 105,60;do MIRROR #1 - 200,0 200,10 Yes",
            "LINE (20.0000,20.0000) (70.0000,20.0000) | LINE (330.0000,20.0000) (300.0000,60.0000) | LINE (100.0000,60.0000) (150.0000,60.0000)"
        )]
        [InlineData(
            "eqmir01",
            0,
            "line 20,20 100,20;line 20,50 84,98;line 110,40 110,110;do GCEQUAL 60,20 52,74;do GCEQUAL 60,20 110,75;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-5.3211,-64.4037) (61.4679,-108.4404) | LINE (-21.8349,-89.4495) (5.1743,-164.7523) | LINE (110.0000,40.0000) (110.0000,120.0000);G EqualLength e0.Whole e1.Whole;G EqualLength e0.Whole e2.Whole"
        )]
        [InlineData(
            "eqmik01",
            0,
            "line 20,20 100,20;line 20,50 84,98;line 110,40 110,110;do GCEQUAL 60,20 52,74;do GCEQUAL 60,20 110,75;do MIRROR #0,1 - 0,-20 100,-50 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (20.0000,50.0000) (84.0000,98.0000) | LINE (110.0000,40.0000) (110.0000,120.0000) | LINE (-5.3211,-64.4037) (61.4679,-108.4404) | LINE (-21.8349,-89.4495) (5.1743,-164.7523);G EqualLength e0.Whole e1.Whole;G EqualLength e0.Whole e2.Whole;G EqualLength e3.Whole e4.Whole"
        )]
        [InlineData(
            "eqrot01",
            0,
            "line 20,20 100,20;line 20,50 84,98;line 110,40 110,110;do GCEQUAL 60,20 52,74;do GCEQUAL 60,20 110,75;do ROTATE #0,1 - 20,20 40",
            "LINE (20.0000,20.0000) (81.2836,71.4230) | LINE (0.7164,42.9813) (18.8894,120.8899) | LINE (110.0000,40.0000) (110.0000,120.0000);G EqualLength e0.Whole e1.Whole;G EqualLength e0.Whole e2.Whole"
        )]
        [InlineData(
            "eqmir1",
            0,
            "line 20,20 100,20;line 20,50 84,98;line 110,40 110,110;do GCEQUAL 60,20 52,74;do GCEQUAL 60,20 110,75;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (-21.8349,-89.4495) (5.1743,-164.7523) | LINE (110.0000,40.0000) (110.0000,120.0000);G EqualLength e0.Whole e1.Whole;G EqualLength e0.Whole e2.Whole"
        )]
        [InlineData(
            "eqmiv1",
            0,
            "line 20,20 100,20;line 20,50 84,98;line 110,40 110,110;do GCEQUAL 60,20 52,74;do GCEQUAL 60,20 110,75;do MIRROR #1 - 200,0 200,10 Yes",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (380.0000,50.0000) (316.0000,98.0000) | LINE (110.0000,40.0000) (110.0000,120.0000);G EqualLength e0.Whole e1.Whole;G EqualLength e0.Whole e2.Whole"
        )]
        [InlineData(
            "pamir01",
            1,
            "line 20,20 100,40;line 20,60 100,80;line 120,20 105,80;do GCPARALLEL 60,30 60,70;do GCPERPENDICULAR 60,30 112,50;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "LINE (-5.3211,-64.4037) (50.4587,-125.1376) | LINE (-27.3394,-97.7982) (28.4404,-158.5321) | LINE (120.0000,20.0000) (105.0000,80.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "pamik01",
            0,
            "line 20,20 100,40;line 20,60 100,80;line 120,20 105,80;do GCPARALLEL 60,30 60,70;do GCPERPENDICULAR 60,30 112,50;do MIRROR #0,1 - 0,-20 100,-50 No",
            "LINE (20.0000,20.0000) (100.0000,40.0000) | LINE (20.0000,60.0000) (100.0000,80.0000) | LINE (120.0000,20.0000) (105.0000,80.0000) | LINE (-5.3211,-64.4037) (50.4587,-125.1376) | LINE (-27.3394,-97.7982) (28.4404,-158.5321);G Parallel e0.Whole e1.Whole;G Parallel e3.Whole e4.Whole;G Perpendicular e0.Whole e2.Whole"
        )]
        [InlineData(
            "pamir2",
            1,
            "line 20,20 100,40;line 20,60 100,80;line 120,20 105,80;do GCPARALLEL 60,30 60,70;do GCPERPENDICULAR 60,30 112,50;do MIRROR #2 - 0,-20 100,-50 Yes",
            "LINE (20.0000,20.0000) (100.0000,40.0000) | LINE (20.0000,60.0000) (100.0000,80.0000) | LINE (78.1651,-119.4495) (32.6147,-161.2844);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "pamiv2",
            1,
            "line 20,20 100,40;line 20,60 100,80;line 120,20 105,80;do GCPARALLEL 60,30 60,70;do GCPERPENDICULAR 60,30 112,50;do MIRROR #2 - 200,0 200,10 Yes",
            "LINE (20.0000,20.0000) (100.0000,40.0000) | LINE (20.0000,60.0000) (100.0000,80.0000) | LINE (280.0000,20.0000) (295.0000,80.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "tamir01",
            1,
            "circle 60,50 30;line 20,20 120,20;circle 110,50 20;do GCTANGENT 60,80 100,20;do GCTANGENT 60,80 110,70;do MIRROR #0,1 - 0,-20 100,-50 Yes",
            "CIRCLE (11.5596,-111.4679) r30.0000 | LINE (-5.3211,-64.4037) (78.1651,-119.4495) | CIRCLE (110.0000,50.0000) r20.0000;G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tamik01",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,50 20;do GCTANGENT 60,80 100,20;do GCTANGENT 60,80 110,70;do MIRROR #0,1 - 0,-20 100,-50 No",
            "CIRCLE (60.0000,50.0000) r30.0000 | LINE (20.0000,20.0000) (120.0000,20.0000) | CIRCLE (110.0000,50.0000) r20.0000 | CIRCLE (11.5596,-111.4679) r30.0000 | LINE (-5.3211,-64.4037) (78.1651,-119.4495);G Tangent e0.Whole e1.Whole;G Tangent e0.Whole e2.Whole;G Tangent e3.Whole e4.Whole"
        )]
        [InlineData(
            "tarot01",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,50 20;do GCTANGENT 60,80 100,20;do GCTANGENT 60,80 110,70;do ROTATE #0,1 - 20,20 40",
            "CIRCLE (31.3581,68.6928) r30.0000 | LINE (20.0000,20.0000) (96.6044,84.2788) | CIRCLE (80.0028,57.1302) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e0.Whole e2.Whole"
        )]
        [InlineData(
            "tamov01",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,50 20;do GCTANGENT 60,80 100,20;do GCTANGENT 60,80 110,70;do MOVE #0,1 - 0,0 -12,9",
            "CIRCLE (48.0000,59.0000) r30.0000 | LINE (8.0000,29.0000) (108.0000,29.0000) | CIRCLE (97.4814,51.8172) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e0.Whole e2.Whole"
        )]
        [InlineData(
            "tamir2",
            1,
            "circle 60,50 30;line 20,20 120,20;circle 110,50 20;do GCTANGENT 60,80 100,20;do GCTANGENT 60,80 110,70;do MIRROR #2 - 0,-20 100,-50 Yes",
            "CIRCLE (60.0000,50.0000) r30.0000 | LINE (20.0000,20.0000) (120.0000,20.0000) | CIRCLE (53.3028,-138.9908) r20.0000;G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tamiv2",
            1,
            "circle 60,50 30;line 20,20 120,20;circle 110,50 20;do GCTANGENT 60,80 100,20;do GCTANGENT 60,80 110,70;do MIRROR #2 - 200,0 200,10 Yes",
            "CIRCLE (60.0000,50.0000) r30.0000 | LINE (20.0000,20.0000) (120.0000,20.0000) | CIRCLE (290.0000,50.0000) r20.0000;G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tbmir1",
            1,
            "circle 60,50 30;circle 110,50 20;do GCTANGENT 60,80 110,70;do MIRROR #1 - 0,-20 100,-50 Yes",
            "CIRCLE (60.0000,50.0000) r30.0000 | CIRCLE (53.3028,-138.9908) r20.0000"
        )]
        [InlineData(
            "tbmik1",
            0,
            "circle 60,50 30;circle 110,50 20;do GCTANGENT 60,80 110,70;do MIRROR #1 - 0,-20 100,-50 No",
            "CIRCLE (60.0000,50.0000) r30.0000 | CIRCLE (110.0000,50.0000) r20.0000 | CIRCLE (53.3028,-138.9908) r20.0000;G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tbrot1",
            0,
            "circle 60,50 30;circle 110,50 20;do GCTANGENT 60,80 110,70;do ROTATE #1 - 20,20 40",
            "CIRCLE (60.3252,51.7114) r30.0000 | CIRCLE (69.6604,100.8322) r20.0000;G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "symir02",
            1,
            "line 30,30 60,90;line 110,30 80,90;line 70,0 70,120;do GCSYMMETRIC 45,60 95,60 70,10;do MIRROR #0,2 - 0,-20 100,-50 Yes",
            "LINE (-2.4771,-78.2569) (-10.4587,-144.8624) | LINE (110.0000,30.0000) (80.0000,90.0000) | LINE (47.4312,-75.2294) (-18.6239,-175.4128)"
        )]
        [InlineData(
            "symik02",
            0,
            "line 30,30 60,90;line 110,30 80,90;line 70,0 70,120;do GCSYMMETRIC 45,60 95,60 70,10;do MIRROR #0,2 - 0,-20 100,-50 No",
            "LINE (30.0000,30.0000) (60.0000,90.0000) | LINE (110.0000,30.0000) (80.0000,90.0000) | LINE (70.0000,0.0000) (70.0000,120.0000) | LINE (-2.4771,-78.2569) (-10.4587,-144.8624) | LINE (47.4312,-75.2294) (-18.6239,-175.4128);G Symmetric e0.Whole e1.Whole e2.Whole"
        )]
        [InlineData(
            "syrot02",
            0,
            "line 30,30 60,90;line 110,30 80,90;line 70,0 70,120;do GCSYMMETRIC 45,60 95,60 70,10;do ROTATE #0,2 - 20,20 40",
            "LINE (21.2326,34.0883) (5.6466,99.3346) | LINE (125.9090,66.7021) (64.3604,93.3812) | LINE (71.1580,36.8185) (-5.9765,128.7438);G Symmetric e0.Whole e1.Whole e2.Whole"
        )]
        [InlineData(
            "symir2",
            1,
            "line 30,30 60,90;line 110,30 80,90;line 70,0 70,120;do GCSYMMETRIC 45,60 95,60 70,10;do MIRROR #2 - 0,-20 100,-50 Yes",
            "LINE (30.0000,30.0000) (60.0000,90.0000) | LINE (110.0000,30.0000) (80.0000,90.0000) | LINE (47.4312,-75.2294) (-18.6239,-175.4128)"
        )]
        [InlineData(
            "symiv2",
            1,
            "line 30,30 60,90;line 110,30 80,90;line 70,0 70,120;do GCSYMMETRIC 45,60 95,60 70,10;do MIRROR #2 - 200,0 200,10 Yes",
            "LINE (30.0000,30.0000) (60.0000,90.0000) | LINE (110.0000,30.0000) (80.0000,90.0000) | LINE (330.0000,0.0000) (330.0000,120.0000)"
        )]
        [InlineData(
            "hvmir1",
            2,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 60,20;do GCVERTICAL 100,45;do GCCOINCIDENT 90,20 100,30;do MIRROR #1 - 0,-20 100,-50 Yes",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (61.4679,-108.4404) (33.9450,-150.1835);G Horizontal e0.Whole"
        )]
        [InlineData(
            "hvmik1",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 60,20;do GCVERTICAL 100,45;do GCCOINCIDENT 90,20 100,30;do MIRROR #1 - 0,-20 100,-50 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,70.0000) | LINE (61.4679,-108.4404) (33.9450,-150.1835);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "y1",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 60,20;do GCVERTICAL 100,45;do GCCOINCIDENT 90,20 100,30;do MIRROR #0,1 - 0,-20 100,-50 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,70.0000) | LINE (-5.3211,-64.4037) (61.4679,-108.4404) | LINE (61.4679,-108.4404) (33.9450,-150.1835);G Coincident e0.End e1.Start;G Coincident e2.End e3.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "y2",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 60,20;do GCVERTICAL 100,45;do GCCOINCIDENT 90,20 100,30;do MIRROR #0,1 - 200,0 200,10 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,70.0000) | LINE (380.0000,20.0000) (300.0000,20.0000) | LINE (300.0000,20.0000) (300.0000,70.0000);G Coincident e0.End e1.Start;G Coincident e2.End e3.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole;G Vertical e3.Whole"
        )]
        [InlineData(
            "y3",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 60,20;do GCVERTICAL 100,45;do GCCOINCIDENT 90,20 100,30;do ROTATE #0,1 - 20,20 Copy 40",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,70.0000) | LINE (20.0000,20.0000) (81.2836,71.4230) | LINE (81.2836,71.4230) (49.1442,109.7252);G Coincident e0.End e1.Start;G Coincident e2.End e3.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "y4",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 60,20;do GCVERTICAL 100,45;do GCCOINCIDENT 90,20 100,30;do ROTATE #0,1 - 20,20 Copy 90",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,70.0000) | LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (-30.0000,100.0000);G Coincident e0.End e1.Start;G Coincident e2.End e3.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "y5",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 60,20;do GCVERTICAL 100,45;do GCCOINCIDENT 90,20 100,30;do MIRROR #0 - 0,-20 100,-50 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,70.0000) | LINE (-5.3211,-64.4037) (61.4679,-108.4404);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        public void OneOfTwoTransformedAsAutoCad(string tag, int removed, string script, string expected) =>
            Check(tag, removed, script, expected);
    }
}
