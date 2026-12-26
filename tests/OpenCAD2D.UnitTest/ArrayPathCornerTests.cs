using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The item of a path array that stands on a corner of its path is turned by the leg it comes along, as AutoCAD 2021 turns
    /// it, whichever way the path is run: a line of 10 arrayed 5 times over 100 east and 100 north.
    /// </summary>
    public sealed class ArrayPathCornerTests
    {
        [Theory]
        [InlineData(false, "0,0,0 50,0,0 100,0,0 100,50,90 100,100,90")]
        [InlineData(true, "0,0,180 100,0,270 100,100,270 100,50,270 50,0,180")]
        public void TheCornerItem_IsTurnedByTheLegItComesAlong(bool reversed, string expected)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 0), P(100, 0), P(100, 100), Enter);
            string path = All<DxfPolyline>(document.ModelSpace).Single().Handle;
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "ARRAYPATH", new[] { line }, Enter, new[] { path }, "M", "D", "I", "5", "X");

            if (reversed)
            {
                Run(session, "REVERSE", new[] { path }, Enter);
            }

            Run(session, "EXPLODE", new[] { All<DxfBlockReference>(document.ModelSpace).Single().Handle }, Enter);

            var found = All<DxfLine>(document.ModelSpace)
                .Where(l => l.Handle != line)
                .Select(l =>
                    FormattableString.Invariant(
                        $"{Math.Round(l.StartPoint.X) + 0.0},{Math.Round(l.StartPoint.Y) + 0.0},{(Math.Round(Math.Atan2(l.EndPoint.Y - l.StartPoint.Y, l.EndPoint.X - l.StartPoint.X) * 180.0 / Math.PI) + 360.0) % 360.0}"
                    )
                )
                .OrderBy(s => s, StringComparer.Ordinal);

            Assert.Equal(expected.Split(' ').OrderBy(s => s, StringComparer.Ordinal), found);
        }
    }
}
