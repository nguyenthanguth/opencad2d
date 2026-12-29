using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Dynamic input goes by the kind of a get function, not by its words, and a command AutoLISP runs shows the fields it
    /// shows when typed.
    /// </summary>
    public class DynamicInputOfCodeReviewTests
    {
        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static MainViewModel Room(TestFolder folder)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.Snap.IsOn = false;
            model.Snap.Ortho = false;
            model.Snap.Polar = false;
            model.DynamicInput.IsOn = true;
            return model;
        }

        [Theory]
        [InlineData("(getpoint '(0.0 0.0) \"\\nCorner of the wall: \")", true, "50.00", "53.1")]
        [InlineData("(command \"_.RECTANG\" \"0,0\" pause)", false, "30.00", "40.00")]
        [InlineData("(command \"_.LINE\" \"0,0\" pause \"\")", true, "50.00", "53.1")]
        public void TheKindOfAQuestion_NotItsWords(string form, bool polar, string first, string second)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.Execute(form);
                Assert.True(model.IsCommandRunning);
                Cursor(model, 30, 40);

                Assert.True(model.IsDynamicInputFields, model.Session.Prompt.Message);
                Assert.Equal(polar, model.IsDynamicInputPolar);
                Assert.Equal(first, model.DynamicInputFirst);
                Assert.Equal(second, model.DynamicInputSecond);
                model.Escape();
                model.Escape();
            }
        }

        // Typed into the fields at getpoint's point from (100, 100), the last point elsewhere, the cursor to its right.
        [Theory]
        [InlineData("50", 150, 100)]
        [InlineData("10,20", 110, 120)]
        [InlineData("@10<90", 100, 110)]
        [InlineData("10<90", 100, 110)]
        [InlineData("#510,620", 510, 620)]
        public void TypedAtGetpoint(string typed, double x, double y)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.Execute("(setq p (getpoint '(100.0 100.0) \"\\nNext: \"))");
                Cursor(model, 500, 100);
                Assert.True(model.IsDynamicInputPolar);
                model.CommandText = typed;
                model.SubmitCommand();
                Assert.False(model.IsCommandRunning);
                model.Execute("(command \"_.POINT\" p)");
                Assert.False(model.IsCommandRunning, string.Join("\n", model.Session.History));
                Assert.True(
                    model.Session.Document.Database.ModelSpace.Any(e => e is DxfDBPoint),
                    string.Join("\n", model.Session.History)
                );
                DxfDBPoint made = null;

                foreach (DxfEntity entity in model.Session.Document.Database.ModelSpace)
                {
                    made = entity as DxfDBPoint ?? made;
                }

                Assert.Equal(x, made.Position.X, 9);
                Assert.Equal(y, made.Position.Y, 9);
            }
        }

        // <45 holds the angle, a length then gives the point on it; Tab locks a length; Esc ends.
        [Fact]
        public void AnAngleTyped_ALengthLocked_AndEsc_AtGetpoint()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.Execute("(setq p (getpoint '(0.0 0.0) \"\\nNext: \"))");
                Cursor(model, 500, 0);
                model.CommandText = "<90";
                model.SubmitCommand();
                Assert.True(model.IsCommandRunning);
                Assert.Equal("90.0", model.DynamicInputSecond);

                model.CommandText = "30";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.IsDynamicInputFirstLocked);
                Assert.Equal("30", model.DynamicInputFirst);
                model.Escape();
                Assert.False(model.IsCommandRunning);
            }
        }
    }
}
