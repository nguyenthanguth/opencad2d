using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public class CadEditBlockTests
    {
        private static CadDocument Door(string version)
        {
            var database = new DxfDatabase(version);
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            block.AppendEntity(new DxfAttributeDefinition(new GeoPoint3(100, 10, 0), "1", "A", "A", null));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            return CadDocument.From(database, "door.dxf");
        }

        private static void Edit(CadDocument document, string settings) =>
            CadMake.Run(document, "edit_block", new CadMakeArgs().Set("block", "DOOR").Set("settings", settings));

        private static DxfAttributeDefinition Definition(CadDocument document) =>
            document.Database.BlockTable["DOOR"].OfType<DxfAttributeDefinition>().Single();

        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1018")]
        public void AnAttributeEditThatTheDrawingCannotHoldIsRefusedWholeAndSaysWhy(string version)
        {
            CadDocument document = Door(version);

            // R2000 and R2004 have no lock of an attribute's position: the other three properties of the row would fit.
            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Edit(
                    document,
                    "{\"description\":\"d\",\"attributes\":[{\"tag\":\"A\",\"lockPosition\":true,\"verify\":true,"
                        + "\"justify\":\"MiddleCenter\",\"color\":3}]}"
                )
            );

            Assert.Contains("lock of an attribute's position", refused.Message);
            Assert.False(Definition(document).Verifiable);
            Assert.Equal(256, Definition(document).ColorIndex);
            Assert.True(string.IsNullOrEmpty(document.Database.BlockTable["DOOR"].Comments));
            Assert.False(document.CanUndo);
        }

        [Theory]
        [InlineData("oblique", "86", "-85 to 85")]
        [InlineData("oblique", "-100", "-85 to 85")]
        [InlineData("widthFactor", "1e300", "0.01 to 100")]
        [InlineData("widthFactor", "0.001", "0.01 to 100")]
        public void AnObliqueAngleOrWidthFactorOutOfRangeIsRefusedWithTheRange(string key, string value, string range)
        {
            CadDocument document = Door("AC1032");

            ArgumentException refused = Assert.Throws<ArgumentException>(() =>
                Edit(document, "{\"attributes\":[{\"tag\":\"A\",\"" + key + "\":" + value + "}]}")
            );

            Assert.Contains(range, refused.Message);
            Assert.False(document.CanUndo);
        }

        [Theory]
        [InlineData("oblique", "-85")]
        [InlineData("widthFactor", "0.01")]
        [InlineData("widthFactor", "100")]
        public void AnObliqueAngleOrWidthFactorAtTheEndsOfTheRangeIsTaken(string key, string value)
        {
            CadDocument document = Door("AC1032");

            Edit(document, "{\"attributes\":[{\"tag\":\"A\",\"" + key + "\":" + value + "}]}");

            Assert.True(document.CanUndo);
        }

        [Fact]
        public void AnAnnotativeBlockStaysUniformlyScaledInALaterCall()
        {
            CadDocument document = Door("AC1032");
            Edit(document, "{\"annotative\":true}");

            ArgumentException refused = Assert.Throws<ArgumentException>(() =>
                Edit(document, "{\"scaleUniformly\":false}")
            );

            Assert.Contains("annotative", refused.Message);
            Assert.Equal(DxfBlockScaling.Uniform, document.Database.BlockTable["DOOR"].BlockScaling);

            // Made plain in the same call, it takes any scale.
            Edit(document, "{\"annotative\":false,\"scaleUniformly\":false}");
            Assert.Equal(DxfBlockScaling.Any, document.Database.BlockTable["DOOR"].BlockScaling);
        }
    }
}
