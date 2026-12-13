using System;
using System.Diagnostics;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The time a justified text takes to be worked out again when its words change (fix3-txt1): Find and Replace over thousands of
    /// them takes time in proportion to their number, as one text does, with no fonts set (the drawing measures each in its picture) and
    /// without a regeneration for each.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class TextJustifyTimingTests
    {
        private readonly ITestOutputHelper _output;

        public TextJustifyTimingTests(ITestOutputHelper output) => _output = output;

        private static CadDocument ManyCentredTexts(int count)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                var text = new DxfDBText
                {
                    Position = new GeoPoint3(0, i * 20.0, 0),
                    Height = 10.0,
                    TextString = "Words " + i,
                };
                db.ModelSpace.AppendEntity(text);
                text.Justify = DxfAttachmentPoint.MiddleCenter;
                text.AlignmentPoint = new GeoPoint3(0, i * 20.0, 0);
            }

            return CadDocument.From(db, "many.dxf");
        }

        private static void ReplaceAll(CadDocument document)
        {
            var options = new CadFindOptions();
            var found = CadFind.Find(document, "Words", options, CadFindScope.EntireDrawing);
            Assert.True(CadFind.ReplaceAll(document, found, "Words", "Longer words", options).Succeeded);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FindAndReplaceOverEightThousandCentredTexts_TakesTimeInProportionToTheirNumber()
        {
            // The first measure reads the machine's fonts once; it is not what is timed.
            ReplaceAll(ManyCentredTexts(10));

            TimeSpan eight = SpeedGuard.AssertWithin(1.5, () => ManyCentredTexts(8000), ReplaceAll);
            TimeSpan two = SpeedGuard.AssertWithin(1.5, () => ManyCentredTexts(2000), ReplaceAll);
            _output.WriteLine(
                $"Find and Replace, no fonts: 8000 centred texts {eight.TotalMilliseconds:0} ms, 2000 {two.TotalMilliseconds:0} ms"
            );

            // Four times the texts is four times the time, not sixteen as a regeneration for each would make it.
            Assert.True(
                eight.TotalMilliseconds < 8.0 * Math.Max(two.TotalMilliseconds, 25.0),
                $"8000 texts took {eight.TotalMilliseconds:0} ms, 2000 took {two.TotalMilliseconds:0} ms"
            );
        }
    }
}
