using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where the halves of a stack stand under the alignment codes <c>\A1</c> and <c>\A2</c>, and how high the words are:
    /// MTEXT 2.5 high of arial.ttf, attached at its middle, as AutoCAD 2021 explodes it in accoreconsole. The words stand as
    /// they do without a stack and the stack goes to them: for <c>\A1</c> the middle of the gap between its halves stands at
    /// the middle of the line, for <c>\A2</c> the top of its upper half at the top. The height is the same under every code.
    /// </summary>
    public sealed class MTextStackAlignmentAcadTests
    {
        private static CadMTextLayout LayoutOf(
            string contents,
            DxfAttachmentPoint attachment = DxfAttachmentPoint.MiddleCenter
        )
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 2.5,
                Attachment = attachment,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            return document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle));
        }

        // A fraction with an empty part, attached at its bottom left: the empty part has no height, so the bar, the other part
        // and the box are those of a stack that much lower, as AutoCAD 2021 explodes and measures them.
        [Theory]
        [InlineData(@"H\S1/;", "1", 0.8333, 3.344)]
        [InlineData(@"H\S/2;", "2", 0.0, 3.344)]
        [InlineData(@"H\S1#;", "1", 0.0, 2.510)]
        [InlineData(@"H\S#2;", "2", 0.0, 2.510)]
        [InlineData(@"H\S/g;", "g", 0.0, 3.420)]
        [InlineData(@"H\S1^;", "1", 0.8333, 3.344)]
        [InlineData(@"\A1;H\S1/;", "1", 2.0887, 3.344)]
        [InlineData(@"\A1;H\S/2;", "2", -1.2551, 3.344)]
        [InlineData(@"\A2;H\S1#;", "1", 0.010, 2.510)]
        [InlineData(@"\A2;H\S#2;", "2", -2.5, 2.510)]
        public void AnEmptyPartOfAFractionHasNoHeight(string contents, string part, double baseline, double high)
        {
            CadMTextLayout layout = LayoutOf(contents, DxfAttachmentPoint.BottomLeft);

            Assert.Equal(baseline, Baseline(layout, part), 2);
            Assert.Equal(high, layout.ActualHeight, 2);
        }

        private static double Baseline(CadMTextLayout layout, string run) =>
            layout.Pieces.First(piece => piece.Text == run).Y;

        [Theory]
        [InlineData(@"\A1;H\S+0,1^-2;", "+0,1", 0.4167, "-2", -2.9269)]
        [InlineData(@"\A1;H\S+1^-0,2;", "+1", 0.4167, "-0,2", -3.4214)]
        [InlineData(@"\A2;H\S+0,1^-2;", "+0,1", 0.6742, "-2", -2.6694)]
        [InlineData(@"\A2;H\S+1^-0,2;", "+1", 0.6742, "-0,2", -3.1639)]
        [InlineData(@"\A1;H\S1/y;", "1", 0.4167, "y", -2.9627)]
        [InlineData(@"\A1;H\S1#y;", "1", 0.0, "y", -2.5460)]
        [InlineData(@"\A2;H{\H0.5x;\S+0,1^-0,2;}", "+0,1", 0.4607, "-0,2", -1.4583)]
        [InlineData(@"\A0;H\S+0,1^-2;", "+0,1", 0.1694, "-2", -3.1742)]
        public void TheHalvesStandAsAutoCadSetsThem(
            string contents,
            string upper,
            double top,
            string lower,
            double bottom
        )
        {
            CadMTextLayout layout = LayoutOf(contents);

            Assert.Equal(top, Baseline(layout, upper), 3);
            Assert.Equal(bottom, Baseline(layout, lower), 3);
        }

        [Fact]
        public void TwoStacksOfOneLine_ShareTheBaselineOfTheirUpperHalves()
        {
            CadMTextLayout layout = LayoutOf(@"\A1;H\Sx^x; \Sy^y;");

            Assert.Equal(0.4167, Baseline(layout, "x"), 3);
            Assert.Equal(0.4167, Baseline(layout, "y"), 3);
        }

        [Theory]
        [InlineData(@"\A0;6\S+0,1^-2;", 6.3910)]
        [InlineData(@"\A1;6\S+0,1^-2;", 6.3910)]
        [InlineData(@"\A2;6\S+0,1^-2;", 6.3910)]
        [InlineData(@"\A1;,\S+1^-2;", 6.3483)]
        [InlineData(@"\A1;H{\H0.5x;g}", 2.867497)]
        [InlineData(@"\A2;H{\H0.5x;g}", 2.867497)]
        [InlineData(@"\A1;H\S^-0,2;", 3.8381)]
        public void TheWordsAreAsHighUnderEveryAlignmentCode(string contents, double high) =>
            Assert.Equal(high, LayoutOf(contents).ActualHeight, 3);
    }
}
