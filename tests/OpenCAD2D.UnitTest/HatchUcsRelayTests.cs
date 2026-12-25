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
    /// An edit that lays a hatch's lines anew turns them to the current UCS, as AutoCAD 2021 does (accoreconsole): a scale,
    /// angle or origin changed, -HATCHEDIT Properties, ADd boundaries and MATCHPROP. ANSI31 made with the UCS turned 45
    /// degrees runs at 90; laid anew in the world it runs at 45. A layer, a move or a copy of the boundary keeps the lines.
    /// </summary>
    public sealed class HatchUcsRelayTests
    {
        private sealed class Drawing
        {
            public CadDocument Document;
            public CadCommandSession Session;

            public Drawing()
            {
                Document = CadDocument.From(new DxfDatabase("AC1027"), "relay.dxf");
                Session = EditingDrawings.Session(Document);
                Session.Tolerance = Tolerance.Default;
                Run(Session, "OSMODE", "0");
            }

            public void Ucs(string degrees) => Run(Session, "UCS", "Z", degrees);

            public void World() => Run(Session, "UCS", "W");

            public string Circle(double x, double radius = 100.0)
            {
                var circle = new DxfCircle(new GeoPoint3(x, 0, 0), new GeoVector3(0, 0, 1), radius);
                Document.Database.ModelSpace.AppendEntity(circle);
                return circle.Handle;
            }

            public string Hatch(string circle, params string[] ucs)
            {
                if (ucs.Length > 0)
                {
                    Ucs(ucs[0]);
                }

                Run(Session, "-HATCH", "P", "ANSI31", "4", "0", "S", new[] { circle }, Enter, Enter);
                World();
                return Document.ModelSpace.Block.OfType<DxfHatch>().Last().Handle;
            }

            public double Lines(string handle) =>
                Math.Round(
                    ((DxfHatch)Document.FindEntity(handle)).GetPatternDefinitionAt(0).Angle * 180.0 / Math.PI,
                    6
                );

            public void Set(string handle, string row, string value) =>
                Assert.True(CadPropertyEditor.Set(Document, new[] { handle }, row, value).Succeeded);
        }

        [Theory]
        // The row changed, the value, the UCS at the change, the angle of the lines AutoCAD writes.
        [InlineData("Scale", "8", "0", 45)]
        [InlineData("Angle", "10", "0", 55)]
        [InlineData("Scale", "8", "30", 75)]
        public void APropertyOfThePatternLaysTheLinesInTheCurrentUcs(string row, string value, string ucs, double lines)
        {
            var drawing = new Drawing();
            string hatch = drawing.Hatch(drawing.Circle(0), "45");
            drawing.Ucs(ucs);

            drawing.Set(hatch, row, value);

            Assert.Equal(lines, drawing.Lines(hatch));
        }

        [Fact]
        public void ALayerKeepsTheLines()
        {
            var drawing = new Drawing();
            string hatch = drawing.Hatch(drawing.Circle(0), "45");

            drawing.Set(hatch, "Color", "1");
            Run(drawing.Session, "-HATCHEDIT", new[] { hatch }, "LAyer", "0");

            Assert.Equal(90.0, drawing.Lines(hatch));
        }

        [Theory]
        // Whether the source and the destination are made under UCS 45, the UCS at the change, the destination's lines.
        [InlineData(false, true, "0", 45)]
        [InlineData(false, false, "30", 75)]
        [InlineData(true, true, "0", 45)]
        public void MatchPropLaysTheDestinationInTheCurrentUcs(bool source, bool turned, string ucs, double lines)
        {
            var drawing = new Drawing();
            string first = drawing.Circle(0);
            string second = drawing.Circle(300);
            string from = drawing.Hatch(first, source ? "45" : "0");
            string to = drawing.Hatch(second, turned ? "45" : "0");
            drawing.Ucs(ucs);

            Run(drawing.Session, "MATCHPROP", new[] { from }, new[] { to }, Enter);

            Assert.Equal(lines, drawing.Lines(to));
        }

        [Fact]
        public void HatchEditPropertiesUnchangedTurnsTheLinesToTheUcs()
        {
            var drawing = new Drawing();
            string hatch = drawing.Hatch(drawing.Circle(0));
            drawing.Ucs("45");

            Run(drawing.Session, "-HATCHEDIT", new[] { hatch }, "P", "", "", "");

            Assert.Equal(90.0, drawing.Lines(hatch));
        }

        [Theory]
        [InlineData("HATCHSETORIGIN")]
        [InlineData("-HATCHEDIT")]
        public void ANewOriginTurnsTheLinesToTheUcs(string command)
        {
            var drawing = new Drawing();
            string hatch = drawing.Hatch(drawing.Circle(0));
            drawing.Ucs("45");

            if (command == "HATCHSETORIGIN")
            {
                Run(drawing.Session, command, new[] { hatch }, Enter, P(10, 10));
            }
            else
            {
                Run(drawing.Session, command, new[] { hatch }, "O", "S", P(10, 10), "N");
            }

            Assert.Equal(90.0, drawing.Lines(hatch));
            GeoPoint2 origin = CadHatchOrigin.Of((DxfHatch)drawing.Document.FindEntity(hatch), drawing.Document);
            Assert.Equal(10.0, origin.X, 6);
            Assert.Equal(10.0, origin.Y, 6);
        }

        [Fact]
        public void AddingABoundaryTurnsTheLinesToTheUcs()
        {
            var drawing = new Drawing();
            string hatch = drawing.Hatch(drawing.Circle(0), "45");
            Run(drawing.Session, "CIRCLE", P(300, 0), "30");
            string added = drawing.Document.ModelSpace.Block.OfType<DxfCircle>().Last().Handle;

            Run(
                drawing.Session,
                "-HATCHEDIT",
                new[] { hatch },
                "ADd boundaries",
                "Select objects",
                new[] { added },
                Enter,
                Enter
            );

            Assert.Equal(2, ((DxfHatch)drawing.Document.FindEntity(hatch)).NumberOfLoops);
            Assert.Equal(45.0, drawing.Lines(hatch));
        }

        [Fact]
        public void AnAnnotativeHatchHasTheLinesOfItsScaleTurnedToo()
        {
            var drawing = new Drawing();
            string hatch = drawing.Hatch(drawing.Circle(0));
            Run(drawing.Session, "-HATCHEDIT", new[] { hatch }, "ANnotative", "Yes");
            drawing.Ucs("45");

            Run(drawing.Session, "HATCHSETORIGIN", new[] { hatch }, Enter, P(10, 10));

            var made = (DxfHatch)drawing.Document.FindEntity(hatch);
            Assert.Equal(90.0, drawing.Lines(hatch));
            double shown = CadPropertyEditor.AtOwnSize(drawing.Document, made).GetPatternDefinitionAt(0).Angle;
            Assert.Equal(90.0, shown * 180.0 / Math.PI, 6);
            string[] written = drawing.Document.Database.ToText().Split('\n').Select(x => x.Trim()).ToArray();
            int context = Array.LastIndexOf(written, "AcDbHatchScaleContextData");
            context = context >= 0 ? context : Array.LastIndexOf(written, "ACDB_HATCHSCALECONTEXTDATA_CLASS");
            int angle = Array.IndexOf(written, "53", context);
            Assert.Equal(90.0, double.Parse(written[angle + 1], System.Globalization.CultureInfo.InvariantCulture), 6);

            // One undo gives back the lines of the hatch and of its scale.
            Run(drawing.Session, "U");
            Assert.Equal(45.0, drawing.Lines(hatch));
            var undone = (DxfHatch)drawing.Document.FindEntity(hatch);
            Assert.Equal(
                45.0,
                CadPropertyEditor.AtOwnSize(drawing.Document, undone).GetPatternDefinitionAt(0).Angle * 180.0 / Math.PI,
                6
            );
        }
    }
}
