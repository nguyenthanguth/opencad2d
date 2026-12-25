using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A constant attribute definition of a block that is inserted follows ATTDISP as an attribute does: AutoCAD 2021 plots
    /// none under OFF, the visible one under Normal and the invisible one too under ON.
    /// </summary>
    public sealed class ConstantAttributeAttdispTests
    {
        [Theory]
        [InlineData(0, "")]
        [InlineData(1, "VIS")]
        [InlineData(2, "HID|VIS")]
        public void AConstantDefinitionFollowsAttdisp(int attmode, string shown)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "constant.dxf");
            DxfDatabase database = document.Database;
            var block = new DxfBlockTableRecord { Name = "C" };
            database.BlockTable.Add(block);

            foreach ((string value, double y, bool invisible) in new[] { ("VIS", 0.0, false), ("HID", 20.0, true) })
            {
                var definition = new DxfAttributeDefinition
                {
                    Position = new GeoPoint3(0, y, 0),
                    Height = 5.0,
                    Tag = value,
                    TextString = value,
                };
                block.AppendEntity(definition);
                definition.Constant = true;
                definition.Invisible = invisible;
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, block));
            database.Attmode = attmode;

            Assert.Equal(
                shown,
                string.Join(
                    "|",
                    new DisplayBuilder(database, document)
                        .Build(database.ModelSpace, true)
                        .Items.OfType<DisplayText2>()
                        .Select(t => t.Text)
                        .OrderBy(t => t, System.StringComparer.Ordinal)
                )
            );
        }
    }
}
