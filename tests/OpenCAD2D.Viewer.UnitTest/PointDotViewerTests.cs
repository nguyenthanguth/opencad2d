using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>The viewer draws the dot of a POINT as the app does, one pixel; a chain of one vertex else keeps its disc.</summary>
    public class PointDotViewerTests
    {
        private static int Lit(bool point, double x, double y)
        {
            var dot = new DisplayPolyline2(new[] { x, y }, false, new DisplayStyle(0xFF0000, 0.25, null), "1", "0")
            {
                IsPointDot = point,
            };
            var list = new DisplayList2();
            list.Add(dot);
            int lit = 0;

            Sta.Run(() =>
            {
                DrawingGroup group = CadDrawing.ToWpf(list, 1.0, Colors.Black, new DisplayBox(0, 0, 20, 20));
                lit = Picture.Of(20, 20, group, 1.0, 0.0, 0.0, Colors.Black).Count(c => c != 0);
            });
            return lit;
        }

        [Theory]
        [InlineData(10.5, 10.5)]
        [InlineData(10.0, 10.0)]
        [InlineData(10.3, 9.8)]
        public void TheDotOfAPointIsOnePixel(double x, double y) => Assert.Equal(1, Lit(true, x, y));

        [Fact]
        public void AnotherChainOfOneVertexKeepsItsDisc() => Assert.InRange(Lit(false, 10.5, 10.5), 4, 25);
    }
}
