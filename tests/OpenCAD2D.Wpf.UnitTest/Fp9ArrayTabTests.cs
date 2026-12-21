using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The boxes of the Array tab refuse a value that is not a finite number.</summary>
    public sealed class Fp9ArrayTabTests
    {
        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public void ABoxGivenAValueThatIsNotFinite_LeavesTheArrayAsItWas(double value)
        {
            var database = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(10, 10, 0), new GeoVector3(0, 0, 1), 5);
            database.ModelSpace.AppendEntity(circle);
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "array.dxf"));
            model.Document.Selection.Set(new[] { circle.Handle });

            foreach (string input in new[] { "ARRAYRECT", "AS", "Y", "COU", "3", "4", "S", "20", "30", "X" })
            {
                model.Execute(input);
            }

            string insert = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            model.Document.Selection.Set(new[] { insert });
            ArrayTabViewModel tab = model.ArrayEditor;
            string start = model.Document.Database.ToText();

            tab.Between = value;
            tab.Total = value;
            tab.RowBetween = value;
            tab.RowTotal = value;
            tab.RowElevation = value;
            tab.LevelBetween = value;
            tab.LevelTotal = value;

            Assert.Equal(20.0, tab.Between, 9);
            Assert.Equal(30.0, tab.RowBetween, 9);
            Assert.Equal(0.0, tab.RowElevation, 9);
            Assert.Equal(start, model.Document.Database.ToText());
        }
    }
}
