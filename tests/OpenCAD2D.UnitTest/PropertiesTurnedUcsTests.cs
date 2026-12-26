using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    // AutoCAD 2021 in a UCS turned 30 degrees (getpropertyvalue): the points of an object are world points; the Delta
    // of a line and the Rotation of an MTEXT are of the UCS; the Angle of a line and the Rotation of a TEXT and of an
    // INSERT are of the world.
    public class PropertiesTurnedUcsTests
    {
        private static CadDocument Turned(DxfEntity entity, out string handle)
        {
            var database = CadTemplate.CreateMetric();
            var document = CadDocument.From(database);
            database.ModelSpace.AppendEntity(entity);
            handle = entity.Handle;
            document.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(5.0, 7.0), Math.PI / 6.0));
            return document;
        }

        private static double Shown(CadDocument document, string handle, string label) =>
            double.Parse(
                CadProperties
                    .Describe(document, null, new[] { handle })
                    .Groups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == label)
                    .Value,
                CultureInfo.InvariantCulture
            );

        private static DxfMText Words() =>
            new DxfMText
            {
                Contents = "ab",
                TextHeight = 2.0,
                Location = new GeoPoint3(10.0, 2.0, 0.0),
                Rotation = 0.5,
            };

        [Fact]
        public void TheDeltaOfALineIsOfTheUcs_AndItsPointsAndAngleOfTheWorld()
        {
            CadDocument document = Turned(
                new DxfLine(new GeoPoint3(1.0, 1.0, 0.0), new GeoPoint3(11.0, 4.0, 0.0)),
                out string handle
            );

            Assert.Equal(10.1603, Shown(document, handle, "Delta X"), 3);
            Assert.Equal(-2.4019, Shown(document, handle, "Delta Y"), 3);
            Assert.Equal(1.0, Shown(document, handle, "Start X"), 3);
            Assert.Equal(4.0, Shown(document, handle, "End Y"), 3);
            Assert.Equal(16.6992, Shown(document, handle, "Angle"), 0);
        }

        [Fact]
        public void TheRotationOfAnMTextIsOfTheUcs_ShownAndWritten()
        {
            DxfMText mtext = Words();
            CadDocument document = Turned(mtext, out string handle);

            // 0.5 rad in the world is -0.0236 rad from the X axis of the UCS: 358.648 degrees.
            Assert.Equal(358.648, Shown(document, handle, "Rotation"), 0);
            Assert.Equal(10.0, Shown(document, handle, "Position X"), 0);

            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, "Rotation", "15");

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(Math.PI / 4.0, ((DxfMText)document.FindEntity(handle)).Rotation, 6);
            Assert.Equal(15.0, Shown(document, handle, "Rotation"), 0);
        }

        [Fact]
        public void TheRotationOfATextIsOfTheWorld()
        {
            var text = new DxfDBText
            {
                TextString = "ab",
                Height = 2.0,
                Rotation = 0.5,
            };
            CadDocument document = Turned(text, out string handle);

            Assert.Equal(28.648, Shown(document, handle, "Rotation"), 0);
        }
    }
}
