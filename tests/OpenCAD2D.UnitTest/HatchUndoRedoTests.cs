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
    /// U and REDO of each change to a hatch: STRETCH, an island moved out, ADd boundaries, HATCHSETORIGIN, the Properties
    /// palette and the move of a boundary that is a region, an XLINE or a dimension. The drawing also saves and reads again.
    /// </summary>
    public sealed class HatchUndoRedoTests
    {
        private static void Rectangle(CadCommandSession session, double x0, double y0, double x1, double y1) =>
            Run(session, "RECTANG", P(x0, y0), P(x1, y1));

        private static string Last(CadDocument document) => document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;

        private static string State(CadDocument document)
        {
            string Number(double value) => (Math.Round(value, 4) + 0.0).ToString(CultureInfo.InvariantCulture);
            string At(double x, double y) => Number(x) + "," + Number(y);

            return string.Join(
                "\n",
                document
                    .ModelSpace.Block.OfType<DxfHatch>()
                    .Select(h =>
                        h.Associative
                        + " "
                        + string.Join(" ", Enumerable.Range(0, h.NumberOfLoops).Select(i => (int)h.LoopTypeAt(i)))
                        + " "
                        + At(h.GeometricExtents.Min.X, h.GeometricExtents.Min.Y)
                        + " "
                        + At(h.GeometricExtents.Max.X, h.GeometricExtents.Max.Y)
                        + " "
                        + string.Join(
                            " ",
                            h.GetHatchLinesData()
                                .Select(l => At(l.StartPoint.X, l.StartPoint.Y) + "-" + At(l.EndPoint.X, l.EndPoint.Y))
                        )
                    )
            );
        }

        [Theory]
        [InlineData("stretch")]
        [InlineData("island")]
        [InlineData("add")]
        [InlineData("origin")]
        [InlineData("property")]
        [InlineData("region")]
        [InlineData("xline")]
        [InlineData("dimension")]
        public void AChangeToAHatchIsUndoneAndRedone(string change)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "undo.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "OSMODE", "0");
            Rectangle(session, 0, 0, 100, 100);
            string outer = Last(document);
            Action act;

            if (change == "region")
            {
                Run(session, "REGION", new[] { outer }, Enter);
                string region = Last(document);
                Run(session, "-HATCH", "S", new[] { region }, Enter, Enter);
                act = () => Run(session, "MOVE", new[] { region }, Enter, P(0, 0), P(10, 0));
            }
            else if (change == "xline")
            {
                Run(session, "XLINE", "V", P(50, 0), Enter);
                string xline = Last(document);
                Run(session, "-HATCH", P(20, 20), Enter);
                act = () => Run(session, "MOVE", new[] { xline }, Enter, P(0, 0), P(10, 0));
            }
            else if (change == "dimension")
            {
                Run(session, "DIMALIGNED", P(10, 50), P(90, 50), P(50, 70));
                string dimension = Last(document);
                Run(session, "-HATCH", "S", new[] { outer, dimension }, Enter, Enter);
                act = () => Run(session, "MOVE", new[] { dimension }, Enter, P(0, 0), P(0, 10));
            }
            else
            {
                Rectangle(session, 30, 30, 70, 70);
                string inner = Last(document);

                if (change == "stretch")
                {
                    Run(session, "HPASSOC", "0");
                }

                Run(session, "-HATCH", P(10, 10), Enter);
                string hatch = Last(document);

                switch (change)
                {
                    case "stretch":
                        act = () => Run(session, "STRETCH", "C", P(40, 40), P(80, 80), Enter, P(0, 0), P(50, 0));
                        break;
                    case "island":
                        act = () => Run(session, "MOVE", new[] { inner }, Enter, P(0, 0), P(200, 0));
                        break;
                    case "add":
                        Run(session, "CIRCLE", P(200, 50), "20");
                        string circle = Last(document);
                        act = () =>
                            Run(
                                session,
                                "-HATCHEDIT",
                                new[] { hatch },
                                "ADd boundaries",
                                "Select objects",
                                new[] { circle },
                                Enter,
                                Enter
                            );
                        break;
                    case "origin":
                        act = () => Run(session, "HATCHSETORIGIN", new[] { hatch }, Enter, P(3, 4));
                        break;
                    default:
                        act = () =>
                            Assert.True(CadPropertyEditor.Set(document, new[] { hatch }, "Scale", "2").Succeeded);
                        break;
                }
            }

            string before = State(document);
            Assert.NotEmpty(before);

            act();
            string after = State(document);
            Assert.NotEqual(before, after);

            Run(session, "U");
            Assert.Equal(before, State(document));

            Run(session, "REDO");
            Assert.Equal(after, State(document));
            AssertReopens(document);
        }
    }
}
