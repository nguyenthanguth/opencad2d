using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The order of the file tabs: opened order, moved by a drag, stepped by Ctrl+Tab.</summary>
    public sealed class CadTabOrderTests
    {
        private static CadTabOrder<string> Three()
        {
            var order = new CadTabOrder<string>();
            order.Sync(new[] { "a", "b", "c" });
            return order;
        }

        [Fact]
        public void ADraggedDrawingStaysWhereItWasPutAndANewOneGoesToTheEnd()
        {
            CadTabOrder<string> order = Three();

            Assert.True(order.Move(order.Items[2], 0));
            Assert.Equal(new[] { "c", "a", "b" }, order.Sync(new[] { "a", "b", "c" }));
            Assert.Equal(new[] { "c", "a", "b", "d" }, order.Sync(new[] { "a", "b", "c", "d" }));
        }

        [Fact]
        public void AClosedDrawingLeavesAndOpenedAgainStandsLast()
        {
            CadTabOrder<string> order = Three();

            order.Sync(new[] { "b", "c" });

            Assert.Equal(new[] { "b", "c", "a" }, order.Sync(new[] { "a", "b", "c" }));
        }

        [Fact]
        public void CtrlTabGoesRoundAndFromStartToAnEnd()
        {
            CadTabOrder<string> order = Three();
            string a = order.Items[0],
                c = order.Items[2];

            Assert.Equal("a", order.Step(c, 1));
            Assert.Equal("c", order.Step(a, -1));
            Assert.Equal("a", order.Step(null, 1));
            Assert.Equal("c", order.Step(null, -1));
            Assert.Null(new CadTabOrder<string>().Step(null, 1));
        }
    }
}
