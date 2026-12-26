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
    /// An arc whose start angle is its end angle is one point, as AutoCAD 2021 has it (measured in accoreconsole): its
    /// extents are that point, a pick or a window elsewhere on the circle does not take it; an arc from 0 to 360 degrees is
    /// the whole circle.
    /// </summary>
    public class UnsweptArcTests
    {
        private static CadDocument Arc(string start, string end, out string handle)
        {
            string text = new DxfDatabase("AC1032").ToText().Replace("\r\n", "\n");
            string record =
                "  0\nARC\n  5\nA1\n100\nAcDbEntity\n  8\n0\n100\nAcDbCircle\n 10\n0.0\n 20\n0.0\n 40\n10.0\n100\nAcDbArc\n 50\n"
                + start
                + "\n 51\n"
                + end
                + "\n";
            int at = text.IndexOf("ENTITIES\n", StringComparison.Ordinal) + "ENTITIES\n".Length;
            DxfDatabase database = DxfDatabase.Parse(text.Substring(0, at) + record + text.Substring(at));
            CadDocument document = CadDocument.From(database, "unswept.dxf");
            handle = All<DxfArc>(document.ModelSpace).Single().Handle;
            return document;
        }

        [Theory]
        [InlineData("30.0", "30.0")]
        [InlineData("30.0", "30.000000000001")]
        // A whole turn written backwards is no turn: AutoCAD 2021 gives these arcs a length of 0.
        [InlineData("390.0", "30.0")]
        [InlineData("750.0", "30.0")]
        public void AnArcThatStartsWhereItEndsIsAPoint(string start, string end)
        {
            CadDocument document = Arc(start, end, out string handle);
            DisplayBox box = document.GetDisplay(document.ModelSpace).Items.Single(i => i.Handle == handle).Bounds;

            Assert.Equal(10 * Math.Cos(Math.PI / 6), box.MinX, 6);
            Assert.Equal(box.MinX, box.MaxX, 6);
            Assert.Equal(5.0, box.MinY, 6);
            Assert.Equal(box.MinY, box.MaxY, 6);
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            Assert.Contains(handle, index.Pick(8.66, 5, 0.5));
            Assert.Empty(index.Pick(-10, 0, 0.5));
        }

        [Theory]
        [InlineData("MIRROR|0,0|10,0|N")]
        [InlineData("MIRROR|0,0|10,7|N")]
        [InlineData("ROTATE|0,0|37")]
        [InlineData("ROTATE|3,4|330")]
        [InlineData("SCALE|0,0|3")]
        [InlineData("MOVE|0,0|100,50")]
        public void AnArcOfNoSweepTransformedStaysAPoint(string command)
        {
            CadDocument document = Arc("30.0", "30.0", out string handle);
            CadCommandSession session = EditingDrawings.Session(document);
            string[] inputs = command.Split('|');

            EditingDrawings.Run(session, inputs[0], new[] { handle }, EditingDrawings.Enter);

            foreach (string input in inputs.Skip(1))
            {
                EditingDrawings.Run(session, input);
            }

            Assert.False(session.IsRunning);
            DisplayBox box = document.GetDisplay(document.ModelSpace).Items.Single(i => i.Handle == handle).Bounds;
            Assert.Equal(box.MinX, box.MaxX, 6);
            Assert.Equal(box.MinY, box.MaxY, 6);
        }

        [Theory]
        [InlineData("30.0", "30.0")]
        [InlineData("390.0", "30.0")]
        public void AnArcOfNoSweepBoundsNoHatch(string start, string end)
        {
            CadDocument document = Arc(start, end, out _);
            document.ModelSpace.Block.AppendEntity(new DxfLine(new GeoPoint3(-20, 0, 0), new GeoPoint3(20, 0, 0)));

            Assert.Null(CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(1, 3), Tolerance.Default));
        }

        [Theory]
        [InlineData("0.0", "360.0")]
        [InlineData("90.0", "450.0")]
        [InlineData("30.0", "390.0")]
        [InlineData("-30.0", "330.0")]
        public void AnArcOfAWholeTurnStaysTheCircle(string start, string end)
        {
            CadDocument document = Arc(start, end, out string handle);

            Assert.Contains(handle, document.GetPickIndex(document.ModelSpace).Pick(-10, 0, 0.5));
        }
    }
}
