using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// A group of 2D constraints keeps its points and directions in the axes of its work plane, as AutoCAD 2021 writes one
    /// made under a turned UCS or by exploding a turned block: a line drawn along the x axis of a UCS turned 90 degrees is held
    /// by a Horizontal of that plane, which in the drawing is a Vertical.
    /// </summary>
    public class ConstraintWorkPlaneTests
    {
        // Lines of which one is held horizontal, one vertical, one fixed at its start and two measured along x and y.
        private static CadDocument Constrained()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(56, 0), Enter);
            Run(session, "LINE", P(100, 0), P(100, 40), Enter);
            Run(session, "LINE", P(0, 20), P(80, 20), Enter);
            Run(session, "GCHORIZONTAL", P(10, 0));
            Run(session, "GCVERTICAL", P(100, 10));
            Run(session, "GCFIX", P(0, 20));
            Run(session, "DCHORIZONTAL", P(0, 0), P(56, 0), P(25, -10), Enter);
            Run(session, "DCVERTICAL", P(100, 0), P(100, 40), P(110, 20), Enter);
            return document;
        }

        // The same constraints written in a work plane turned by an angle (mirrored too, or not) about a point: every point and
        // direction of the group given in its axes, the plane saying which those are. The drawing means what it meant.
        private static CadDocument Turned(CadDocument document, double degrees, bool mirrored)
        {
            double angle = degrees * Math.PI / 180.0;
            var u = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            var v = mirrored ? new GeoVector2(u.Y, -u.X) : new GeoVector2(-u.Y, u.X);
            var origin = new GeoPoint2(100, 50);
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            string entity = null;
            bool nodes = false;
            int plane = 0;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                int code = int.Parse(lines[i].Trim(), CultureInfo.InvariantCulture);
                string value = lines[i + 1].Trim();

                if (code == 0)
                {
                    entity = value;
                    nodes = false;
                    plane = 0;
                    continue;
                }

                if (entity != "ACDBASSOC2DCONSTRAINTGROUP")
                {
                    continue;
                }

                // The names of the group's nodes stand after its plane.
                nodes |= code == 1;

                if (code != 10 && code != 11)
                {
                    continue;
                }

                double x = double.Parse(value, CultureInfo.InvariantCulture);
                double y = double.Parse(lines[i + 3].Trim(), CultureInfo.InvariantCulture);
                GeoVector2 to;

                if (!nodes)
                {
                    to =
                        plane == 0 ? new GeoVector2(origin.X, origin.Y)
                        : plane == 1 ? u
                        : v;
                    plane++;
                }
                else
                {
                    // Of these lines, only a direction is 1 long; no point of the drawing is.
                    bool direction = Math.Abs(Math.Sqrt(x * x + y * y) - 1.0) < 1E-9;
                    var was = direction ? new GeoVector2(x, y) : new GeoVector2(x - origin.X, y - origin.Y);
                    to = new GeoVector2(was.X * u.X + was.Y * u.Y, was.X * v.X + was.Y * v.Y);
                }

                lines[i + 1] = to.X.ToString("R", CultureInfo.InvariantCulture);
                lines[i + 3] = to.Y.ToString("R", CultureInfo.InvariantCulture);
            }

            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\n", lines)));
            return CadDocument.From(DxfDatabase.Open(stream), "turned.dxf");
        }

        private static CadConstraintSet Set(CadDocument document) =>
            CadConstraintStore.Read(document.Database, document.ModelSpace.Block, h =>
                document.ModelSpace.Block.FirstOrDefault(e => !e.IsErased && e.Handle == h)
            );

        private static List<string> Told(CadConstraintSet set) =>
            set
                .Geometric.Select(c =>
                    c.Kind + (c.Place == null ? "" : " " + string.Join(",", c.Place.Select(p => Math.Round(p, 6))))
                )
                .Concat(set.Dimensional.Select(d => d.Kind + " " + d.Direction + " " + d.Name))
                .ToList();

        [Theory]
        [InlineData(90, false)]
        [InlineData(180, false)]
        [InlineData(30, false)]
        [InlineData(0, true)]
        [InlineData(270, true)]
        public void ConstraintsOfATurnedWorkPlane_AreReadInTheDrawing(double degrees, bool mirrored)
        {
            CadDocument document = Constrained();
            List<string> expected = Told(Set(document));
            Assert.Contains("Horizontal", expected);
            Assert.Contains("Fix 0,20", expected);

            CadConstraintSet set = Set(Turned(document, degrees, mirrored));

            Assert.Null(set.Refusal);
            Assert.Equal(expected, Told(set));
        }

        [Fact]
        public void TheDirectionOfADistance_IsTheOneItsPointsStandIn()
        {
            CadDocument document = Constrained();
            List<string> expected = Told(Set(document));

            // AutoCAD 2021 wrote the vector of a distance made under a UCS turned 90 degrees the other way round than it writes
            // one in the world's: the points say which way it runs.
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            int turned = 0;

            for (int i = 0; i + 5 < lines.Length; i += 2)
            {
                // The groups 280 of 1 and then 10, 20: the vector of a distance along x or y.
                if (lines[i].Trim() == "280" && lines[i + 1].Trim() == "1" && lines[i + 2].Trim() == "10")
                {
                    foreach (int at in new[] { i + 3, i + 5 })
                    {
                        double value = double.Parse(lines[at], CultureInfo.InvariantCulture);
                        lines[at] = (-value).ToString("R", CultureInfo.InvariantCulture);
                    }

                    turned++;
                }
            }

            Assert.Equal(2, turned);
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\n", lines)));

            Assert.Equal(expected, Told(Set(CadDocument.From(DxfDatabase.Open(stream), "other.dxf"))));
        }
    }
}
