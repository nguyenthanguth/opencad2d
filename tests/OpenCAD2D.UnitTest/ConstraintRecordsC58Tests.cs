using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The records of constrained geometry as AutoCAD 2021 writes them (accoreconsole, 2026-12-29): the kinds of the nodes
    /// of the constraint group and their order.
    /// </summary>
    public sealed class ConstraintRecordsC58Tests
    {
        private static void Drawn(out CadDocument document, DxfEntity[] entities, params object[] inputs)
        {
            document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.PickAperture = 1.0;
            Run(session, inputs);
        }

        // The groups of the constraint group as the drawing saves it: code and value.
        private static List<(string Code, string Value)> Group(CadDocument document)
        {
            var stream = new MemoryStream();
            BigDrawing.SaveState(document.Database, stream);
            string[] lines = Encoding.UTF8.GetString(stream.ToArray()).Split('\n').Select(l => l.Trim()).ToArray();
            var group = new List<(string Code, string Value)>();
            bool inside = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i] == "0")
                {
                    inside = lines[i + 1] == "ACDBASSOC2DCONSTRAINTGROUP";
                }

                if (inside)
                {
                    group.Add((lines[i], lines[i + 1]));
                }
            }

            return group;
        }

        private static string Kinds(CadDocument document) =>
            string.Join(
                " ",
                Group(document)
                    .Where(g => g.Code == "1" && g.Value.StartsWith("Ac", StringComparison.Ordinal))
                    .Select(g => g.Value.Replace("AcConstrained", "~").Replace("Constraint", ""))
            );

        private static string Constraints(CadDocument document) =>
            string.Join(
                "; ",
                CadConstraints
                    .Open(document, document.ModelSpace)
                    .Set.Geometric.Select(g => g.Kind + " " + string.Join(" ", g.Refs.Select(r => r.Part)))
            );

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static DxfEllipse Ellipse(double start, double end) =>
            new DxfEllipse(new GeoPoint3(30, 40, 0), GeoVector3.ZAxis, new GeoVector3(25, 0, 0), 0.5, start, end);

        [Fact]
        public void AnEllipticalArc_IsBoundedWithItsStartAndEnd()
        {
            Drawn(out CadDocument document, new DxfEntity[] { Ellipse(Math.PI, 2 * Math.PI) }, "GCFIX", P(30, 27.5));

            Assert.Equal(
                "~BoundedEllipse ~ImplicitPoint AcPointCurve ~ImplicitPoint AcPointCurve ~ImplicitPoint "
                    + "AcCenterPoint AcFixed",
                Kinds(document)
            );
            Assert.Equal("Fix Center", Constraints(document));
        }

        [Fact]
        public void AWholeEllipse_IsNotBounded()
        {
            Drawn(out CadDocument document, new DxfEntity[] { Ellipse(0, 2 * Math.PI) }, "GCFIX", P(30, 52.5));

            Assert.Equal("~Ellipse ~ImplicitPoint AcCenterPoint AcFixed", Kinds(document));
        }

        [Fact]
        public void AText_HasItsPointAndTheLineOfItsWords()
        {
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                Height = 5,
                TextString = "ABCD",
                Rotation = Math.PI / 6,
            };

            Drawn(out CadDocument document, new DxfEntity[] { text }, "GCHORIZONTAL", P(12, 11));

            Assert.StartsWith(
                "~Point ~BoundedLine ~ImplicitPoint AcPointCurve ~ImplicitPoint AcPointCurve AcPointCoincidence",
                Kinds(document)
            );
            Assert.Equal("Horizontal Whole", Constraints(document));
            Assert.Equal(0.0, Assert.Single(All<DxfDBText>(document.ModelSpace)).Rotation, 9);
        }

        [Fact]
        public void ACoincidenceWithATextsPoint_IsReadAsItsStart()
        {
            var text = new DxfDBText
            {
                Position = new GeoPoint3(100, 50, 0),
                Height = 5,
                TextString = "ABCD",
            };

            Drawn(
                out CadDocument document,
                new DxfEntity[] { Line(0, 0, 60, 20), text },
                "GCCOINCIDENT",
                P(54, 18),
                P(100, 50)
            );

            Assert.Equal("Coincident End Start", Constraints(document));
        }

        [Fact]
        public void AFixedPoint_IsMarkedSo()
        {
            Drawn(out CadDocument document, new DxfEntity[] { Line(0, 0, 60, 20) }, "GCFIX", P(6, 2));

            // The point under GCFIX is the second node: its two links, then its flags, 0.
            string written = string.Join(" ", Group(document).Select(g => g.Code + ":" + g.Value));
            Assert.Contains("90:2 90:2 90:3 90:6 70:0", written);
        }

        [Fact]
        public void AMiddlePoint_IsHeldToTheCurveAndToItsMiddle()
        {
            Drawn(
                out CadDocument document,
                new DxfEntity[] { Line(0, 0, 60, 20), Line(80, 0, 120, 40) },
                "GCCOINCIDENT",
                P(30, 10),
                P(100, 20)
            );

            string kinds = Kinds(document);
            Assert.Equal(2, kinds.Split(new[] { "AcPointCurve AcMidPoint" }, StringSplitOptions.None).Length - 1);
            Assert.Equal("Coincident Mid Mid", Constraints(document));
        }

        [Fact]
        public void ASpline_HasAPointForEachControlPoint()
        {
            Drawn(
                out CadDocument document,
                new DxfEntity[] { Line(0, 0, 60, 20) },
                "SPLINE",
                P(0, 60),
                P(20, 80),
                P(40, 60),
                P(60, 90),
                "",
                "GCCOINCIDENT",
                P(54, 18),
                P(60, 90)
            );

            int controls = Assert.Single(All<DxfSpline>(document.ModelSpace)).NumControlPoints;
            Assert.EndsWith(
                "~Spline " + string.Concat(Enumerable.Repeat("~ImplicitPoint ", controls)) + "AcPointCoincidence",
                Kinds(document)
            );
            Assert.Equal("Coincident End End", Constraints(document));
        }
    }
}
