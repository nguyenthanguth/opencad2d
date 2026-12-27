using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public sealed partial class BlockAuthoringTests
    {
        [Fact]
        public void AScaleActionOfAPolarParameter_ScalesTheCircle()
        {
            var circle = new DxfCircle(new GeoPoint3(50, 25, 0), GeoVector3.ZAxis, 25);
            CadDocument document = Thing(out string[] handles, circle);
            CadCommandSession session = Start(document, "-BEDIT", "THING");

            Run(session, "BPARAMETER", "Polar", P(0, 0), P(100, 0), P(50, -40), Enter);
            Run(session, "BACTION", "Scale", P(50, 0), handles, Enter);
            SaveAndClose(session);

            Property(document, "Distance1").Value = 200.0;
            DxfCircle scaled = First(document).BlockTableRecord.OfType<DxfCircle>().Single();
            Assert.Equal(50.0, scaled.Radius, 9);
            Assert.True(scaled.Center.IsEqualTo(new GeoPoint3(100, 50, 0), Tight));
        }

        [Theory]
        [InlineData(false, 2)]
        [InlineData(true, 0)]
        public void TheGripsOfAPolarParameter_AreNotOfferedWhereItMeasuresFromItsMiddle(bool fromMiddle, int expected)
        {
            var bar = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            CadDocument document = Thing(out string[] handles, bar);
            CadCommandSession session = Start(document, "-BEDIT", "THING");

            Run(session, "BPARAMETER", "Polar", P(0, 0), P(100, 0), P(50, -10), Enter);
            Run(session, "BACTION", "Polar stretch", P(50, 0), P(90, -10), P(110, 10), handles, Enter, Enter);
            SaveAndClose(session);

            // BPARAMETER has no Base for a polar parameter, a file can have one: group 177 of its two points.
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            int points = Array.IndexOf(lines, "AcDbBlock2PtParameter", Array.IndexOf(lines, "BLOCKPOLARPARAMETER"));
            int from = Array.FindIndex(lines, points, l => l.Trim() == "177");
            Assert.Equal("0", lines[from + 1].Trim());
            lines[from + 1] = fromMiddle ? "1" : "0";
            document = CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "thing.dxf");

            int polar = CadGrips.Of(First(document)).Count(g => g.Custom?.GripType == DxfDynamicBlockGripType.Polar);
            Assert.Equal(expected, polar);
        }
    }
}
