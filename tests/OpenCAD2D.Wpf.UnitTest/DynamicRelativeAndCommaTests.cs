using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Dynamic input: an "@" typed into a field at a first point counts from the last point, and a comma typed at a second point
    /// turns the length and angle into X and Y, as what is typed is then read.
    /// </summary>
    public sealed class DynamicRelativeAndCommaTests
    {
        private static MainViewModel Opened()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "relative.dxf"));
            return model;
        }

        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        // The last point at (1000, 200): the end of a line drawn and ended.
        private static void LastPointAt(MainViewModel model)
        {
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("1000,200");
            model.Escape();
            Assert.Equal(1000.0, model.Session.LastPoint.X, 9);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnAtTypedIntoAFieldAtAFirstPointCountsFromTheLastPoint(bool tab)
        {
            MainViewModel model = Opened();
            LastPointAt(model);
            model.Execute("LINE");
            Cursor(model, 5, 5);
            model.CommandText = "@100";

            if (tab)
            {
                Assert.True(model.TabDynamicInput());
                model.CommandText = "50";
            }
            else
            {
                model.CommandText = "@100,50";
            }

            model.SubmitCommand();

            Assert.Equal(1100.0, model.Session.Prompt.BasePoint.Value.X, 9);
            Assert.Equal(250.0, model.Session.Prompt.BasePoint.Value.Y, 9);
            model.Escape();
        }

        [Fact]
        public void APlainNumberAtAFirstPointStaysAbsolute()
        {
            MainViewModel model = Opened();
            LastPointAt(model);
            model.Execute("LINE");
            Cursor(model, 5, 5);
            model.CommandText = "100";
            Assert.True(model.TabDynamicInput());
            model.CommandText = "50";

            model.SubmitCommand();

            Assert.Equal(100.0, model.Session.Prompt.BasePoint.Value.X, 9);
            Assert.Equal(50.0, model.Session.Prompt.BasePoint.Value.Y, 9);
            model.Escape();
        }

        [Fact]
        public void ACommaTypedAtASecondPointShowsXAndYNotAnAngle()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,0");
            Cursor(model, 300, 400);
            Assert.True(model.IsDynamicInputPolar);

            model.CommandText = "100,50";

            Assert.False(model.IsDynamicInputPolar);
            Assert.False(model.IsDynamicInputAngle);
            Assert.False(model.IsDynamicInputLength);
            Assert.True(model.IsDynamicInputFields);
            Assert.Equal("100", model.DynamicInputFirst);
            Assert.Equal("50", model.DynamicInputSecond);

            model.SubmitCommand();

            DxfLine line = model.Document.ModelSpace.Block.OfType<DxfLine>().Single();
            Assert.Equal(100.0, line.EndPoint.X, 9);
            Assert.Equal(50.0, line.EndPoint.Y, 9);
            Assert.True(model.IsDynamicInputPolar);
            model.Escape();
        }

        [Fact]
        public void AnAngleTypedKeepsTheLengthAndAngleFields()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,0");
            Cursor(model, 300, 400);

            model.CommandText = "100<30";

            Assert.True(model.IsDynamicInputPolar);
            model.Escape();
        }
    }
}
