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

        [Theory]
        [InlineData((short)0, "90.00")]
        [InlineData((short)1, "90d0'")]
        [InlineData((short)2, "100.00g")]
        [InlineData((short)3, "1.57r")]
        [InlineData((short)4, "N")]
        public void AnAngleTypedAsItIsShown_LeavesTheBlockAsItIs(short aunits, string shown)
        {
            CadDocument document = Needle(aunits, out string insert);

            Assert.Equal(shown, Custom(document, insert, "Angle1"));
            Assert.True(CadDynamicBlocks.SetTypedProperty(document, new[] { insert }, "Angle1", shown).Succeeded);
            Assert.Equal(Math.PI / 2.0, Radians(document, insert), 2);
        }

        [Theory]
        [InlineData((short)0)]
        [InlineData((short)2)]
        public void AnAngleIsTypedWithTheMarkOfItsUnits_WhateverAunits(short aunits)
        {
            CadDocument document = Needle(aunits, out string insert);

            foreach (string typed in new[] { "50g", "45d0'0\"", "0.7853981633974483r" })
            {
                Assert.True(CadDynamicBlocks.SetTypedProperty(document, new[] { insert }, "Angle1", "10d").Succeeded);
                Assert.True(CadDynamicBlocks.SetTypedProperty(document, new[] { insert }, "Angle1", typed).Succeeded);
                Assert.Equal(Math.PI / 4.0, Radians(document, insert), 9);
            }
        }

        [Theory]
        [InlineData((short)0, "0.00", "30")]
        [InlineData((short)2, "0.00g", "30d")]
        public void AnAngleIsTypedFromAngbase_AndTheWayOfAngdir_AsItIsShown(short aunits, string shown, string thirty)
        {
            CadDocument document = Needle(aunits, out string insert);
            document.Database.Angbase = Math.PI / 2.0;
            document.Database.Angdir = true;

            Assert.Equal(shown, Custom(document, insert, "Angle1"));
            Assert.True(CadDynamicBlocks.SetTypedProperty(document, new[] { insert }, "Angle1", shown).Succeeded);
            Assert.Equal(Math.PI / 2.0, Radians(document, insert), 9);

            Assert.True(CadDynamicBlocks.SetTypedProperty(document, new[] { insert }, "Angle1", thirty).Succeeded);
            Assert.Equal(Math.PI / 3.0, Radians(document, insert), 9);
        }

        private static CadDocument Needle(short aunits, out string insert)
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Needle(out insert), "needle.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Angle1", "90").Succeeded);
            document.Database.Aunits = aunits;
            document.Database.Auprec = 2;
            return document;
        }

        private static double Radians(CadDocument document, string insert) =>
            (double)
                ((DxfBlockReference)document.FindEntity(insert))
                    .DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Angle1")
                    .Value;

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
