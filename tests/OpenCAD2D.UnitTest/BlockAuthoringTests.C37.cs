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

            Run(session, "BPARAMETER", "Polar", P(0, 0), P(100, 0), P(50, -40));
            Run(session, "BACTION", "Scale", P(50, 0), handles, Enter, Enter);
            SaveAndClose(session);

            Property(document, "Distance1").Value = 200.0;
            DxfCircle scaled = First(document).BlockTableRecord.OfType<DxfCircle>().Single();
            Assert.Equal(50.0, scaled.Radius, 9);
            Assert.True(scaled.Center.IsEqualTo(new GeoPoint3(100, 50, 0), Tight));
        }

        [Theory]
        [InlineData("Startpoint", 2)]
        [InlineData("Midpoint", 0)]
        public void TheGripsOfAPolarParameter_AreNotOfferedWhereItMeasuresFromItsMiddle(string from, int expected)
        {
            var bar = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            CadDocument document = Thing(out string[] handles, bar);
            CadCommandSession session = Start(document, "-BEDIT", "THING");

            Run(session, "BPARAMETER", "Polar", "Base", from, P(0, 0), P(100, 0), P(50, -10));
            Run(session, "BACTION", "Polar stretch", P(50, 0), P(90, -10), P(110, 10), handles, Enter, Enter, Enter);
            SaveAndClose(session);

            int polar = CadGrips.Of(First(document)).Count(g => g.Custom?.GripType == DxfDynamicBlockGripType.Polar);
            Assert.Equal(expected, polar);
        }
    }
}
