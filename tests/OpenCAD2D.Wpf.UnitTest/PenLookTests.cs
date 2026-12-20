using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The pen a copy or a preview is drawn with when its object has a linetype or a line weight (<see cref="PenLook"/>).</summary>
    public class PenLookTests
    {
        /// <summary>How a look is drawn: 0.70 mm is 2.6 pixels at 96 dots per inch and 1 at 0.1 mm or with the weights off; a pattern under 3 pixels is solid; the lengths are in multiples of the pen's width.</summary>
        [Fact]
        public void APenLook_GivesTheWidthAndTheDashesTheCanvasDraws()
        {
            var look = new PenLook(0.70, new[] { 12.7, 6.35 });

            var shown = new CanvasOptions { ShowLineWeights = true };
            var hidden = new CanvasOptions { ShowLineWeights = false };
            Assert.Equal(0.70 * 96.0 / 25.4, look.Width(shown, 1.0), 5);
            Assert.Equal(1.0, look.Width(hidden, 1.0), 6);
            Assert.Equal(1.0, new PenLook(0.10, null).Width(shown, 1.0), 6);
            Assert.Equal(0.70 * 96.0 / 25.4 / 1.5, look.Width(shown, 1.5), 5);

            // 12.7 and 6.35 at 2 pixels to the unit: 25.4 and 12.7 pixels, over a pen 2.6458 wide.
            double width = look.Width(shown, 1.0);
            DashStyle dashes = look.DashStyleFor(2.0, 1.0, width);
            Assert.Equal(2, dashes.Dashes.Count);
            Assert.Equal(25.4 / width, dashes.Dashes[0], 5);
            Assert.Equal(12.7 / width, dashes.Dashes[1], 5);

            // A pattern of 0.4 and 0.2 units at 2 pixels to the unit is 1.2 pixels: a solid line.
            Assert.Null(new PenLook(0.0, new[] { 0.4, 0.2 }).DashStyleFor(2.0, 1.0, 1.0));
            Assert.Null(new PenLook(0.0, null).DashStyleFor(2.0, 1.0, 1.0));
        }

        /// <summary>Styles with the same width and the same dashes share one look, though each is an object of its own (as the lines of a dashed drawing's are); a 65th different look is drawn solid.</summary>
        [Fact]
        public void ATable_GivesStylesOfTheSameWidthAndDashesOneLook_AndStopsAtTheLimit()
        {
            var table = new PenLook.Table();
            var pattern = new[] { 12.7, 6.35 };

            int first = table.IdOf(new DisplayStyle(0xFF0000, 0.0, pattern));
            Assert.Equal(1, first);
            Assert.Equal(first, table.IdOf(new DisplayStyle(0x00FF00, 0.0, pattern)));
            Assert.Equal(first, table.IdOf(new DisplayStyle(0xFF0000, 0.0, new[] { 12.7, 6.35 })));
            Assert.Equal(2, table.IdOf(new DisplayStyle(0xFF0000, 0.7, pattern)));
            Assert.Equal(3, table.IdOf(new DisplayStyle(0xFF0000, 0.0, new[] { 12.7, 6.0 })));
            Assert.Equal(0, table.IdOf(null));

            for (int i = 0; i < PenLook.Limit; i++)
            {
                table.IdOf(new DisplayStyle(0, 0.0, new[] { 1.0 + i, 1.0 }));
            }

            Assert.Equal(PenLook.Limit, table.Looks.Count);
            Assert.Equal(0, table.IdOf(new DisplayStyle(0, 0.0, new[] { 500.0, 1.0 })));
            Assert.Equal(first, table.IdOf(new DisplayStyle(0, 0.0, new[] { 12.7, 6.35 })));
        }
    }
}
