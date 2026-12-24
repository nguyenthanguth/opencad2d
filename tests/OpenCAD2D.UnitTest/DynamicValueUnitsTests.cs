using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The values of a dynamic block follow the drawing's units: angles AUNITS, distances in a grip's list LUNITS.</summary>
    public class DynamicValueUnitsTests
    {
        private static string Custom(CadDocument document, string insert, string name) =>
            CadProperties
                .Describe(document, document.ModelSpace, new[] { insert })
                .Groups.Single(g => g.Title == CadProperties.CustomGroup)
                .Rows.Single(r => r.Label == name)
                .Value;

        [Theory]
        [InlineData((short)1, "360d0'", "90d0'")]
        [InlineData((short)2, "400.", "100.")]
        public void AFullTurnOfAValue_IsWrittenAsAFullTurn(short aunits, string full, string quarter)
        {
            Assert.StartsWith(full, CadLookupTableRequest.Show("UpdatedAngle", "6.283185307179586", aunits));
            Assert.StartsWith(quarter, CadLookupTableRequest.Show("UpdatedAngle", "1.5707963267948966", aunits));
        }

        [Fact]
        public void ADynamicAngleInProperties_FollowsAunits_AndIsTypedInThem()
        {
            DxfDatabase database = DynamicBlockDrawings.Needle(out string insert);
            CadDocument document = CadDocument.From(database, "needle.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Angle1", "90").Succeeded);
            document.Database.Aunits = 2;
            document.Database.Auprec = 0;

            Assert.Equal("100g", Custom(document, insert, "Angle1"));

            Assert.True(CadDynamicBlocks.SetTypedProperty(document, new[] { insert }, "Angle1", "200").Succeeded);
            Assert.Equal("200g", Custom(document, insert, "Angle1"));
        }

        [Fact]
        public void TheDistancesOfATableGripsList_FollowLunits()
        {
            DxfDatabase database = PlateTableDrawing.Plate(out string insert);
            CadDocument document = CadDocument.From(database, "plate.dxf");
            document.Database.Luprec = 1;
            int grip = CadGrips.Of(document.FindEntity(insert)).Single(g => g.Kind == CadGripKind.CustomList).Index;

            System.Collections.Generic.IReadOnlyList<string> values = CadDynamicBlocks.ValuesOf(
                document,
                insert,
                grip,
                out _
            );

            Assert.Equal("100.0, 50.0", values[0]);
        }
    }
}
