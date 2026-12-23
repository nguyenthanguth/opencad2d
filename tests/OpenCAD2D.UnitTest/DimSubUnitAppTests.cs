using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The sub-units of dimensions, which AutoCAD 2021 lists with -DIMSTYLE STatus and has as no variable, and the stack of
    /// DIMTALN (<c>~.</c>), which puts the decimal points of its halves one over the other.
    /// </summary>
    public class DimSubUnitAppTests
    {
        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        [Theory]
        [InlineData("DIMMZF")]
        [InlineData("DIMMZS")]
        [InlineData("DIMALTMZF")]
        [InlineData("DIMALTMZS")]
        [InlineData("DIMTALN")]
        public void TheSubUnitsAndDimtaln_AreNoVariable_AsAutoCadHasNone(string name)
        {
            CadCommandSession session = Session(Metric());

            Assert.DoesNotContain(session.Registry.Variables, v => v.Name == name);
        }

        [Fact]
        public void Status_ListsTheSubUnitsAsAutoCadDoes_AndNoDimtaln()
        {
            CadCommandSession session = Run(Session(Metric()), "-DIMSTYLE", "STatus");

            Assert.Contains("DIMMZF      100.0000             Sub-zero factor for metric dimensions", session.History);
            Assert.Contains(session.History, l => l.StartsWith("DIMALTMZS", System.StringComparison.Ordinal));
            Assert.DoesNotContain(session.History, l => l.StartsWith("DIMTALN", System.StringComparison.Ordinal));
        }

        [Fact]
        public void AStackOfDimtaln_IsExplodedAsTwoHalvesWithTheirPointsOneOverTheOther()
        {
            CadDocument document = Metric();
            var mtext = new DxfMText
            {
                Contents = "\\S11.5~.2.5;",
                TextHeight = 2.5,
                Attachment = DxfAttachmentPoint.TopLeft,
                Location = new GeoPoint3(0, 0, 0),
            };
            document.Database.ModelSpace.AppendEntity(mtext);

            Run(Session(document), "EXPLODE", new[] { mtext.Handle }, Enter);

            DxfDBText[] pieces = All<DxfDBText>(document.ModelSpace).ToArray();
            Assert.Equal(new[] { "11.5", "2.5" }, pieces.Select(p => p.TextString));
            Assert.True(pieces[0].Position.Y > pieces[1].Position.Y);

            // The lower half has a digit fewer before its point, and stands a digit further right.
            Assert.True(pieces[1].Position.X > pieces[0].Position.X + 0.5);
        }
    }
}
