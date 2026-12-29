using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Dynamic input at the points AutoLISP asks from a base point: the length and the angle, as AutoCAD 2021's pointer input
    /// shows a second point; the other corner of <c>getcorner</c> keeps X and Y, and so does a point with no base point.
    /// </summary>
    public class DynamicInputOfCodeTests
    {
        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static void Fields(MainViewModel model, bool polar, string first, string second)
        {
            Assert.Equal(polar, model.IsDynamicInputPolar);
            Assert.True(model.IsDynamicInputFields);
            Assert.Equal(first, model.DynamicInputFirst);
            Assert.Equal(second, model.DynamicInputSecond);
        }

        private static MainViewModel Room(TestFolder folder)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.Snap.IsOn = false;
            model.Snap.Ortho = false;
            model.Snap.Polar = false;
            return model;
        }

        [Theory]
        [InlineData("(getpoint '(0.0 0.0) \"\\nNext: \")", true, "50.00", "53.1")]
        [InlineData("(getcorner '(0.0 0.0) \"\\nOther: \")", false, "30.00", "40.00")]
        [InlineData("(getpoint \"\\nFirst: \")", false, "30.00", "40.00")]
        public void APointOfAutoLisp_FromABasePoint_ShowsTheLengthAndTheAngle(
            string form,
            bool polar,
            string first,
            string second
        )
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.Execute(form);
                Assert.True(model.IsCommandRunning);
                Cursor(model, 30, 40);

                Fields(model, polar, first, second);
                model.Escape();
            }
        }

        [Fact]
        public void GetpointTypedAtLinesNextPoint_ShowsTheLengthAndTheAngle_AndRectangsCornerKeepsXAndY()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.Execute("RECTANG");
                model.Execute("0,0");
                Cursor(model, 30, 40);
                Fields(model, false, "30.00", "40.00");

                model.Execute("(getpoint '(0.0 0.0) \"\\nIn: \")");
                Cursor(model, 30, 40);
                Fields(model, true, "50.00", "53.1");

                model.Escape();
                model.Escape();
            }
        }
    }
}
