using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A TEXT set to Fit or Aligned of a DXF whose height and width factor do not fill its two points is given those that do
    /// on opening, as AutoCAD 2021 computes them and writes them at the next save; its two points stay.
    /// </summary>
    public sealed class FittedTextOfDxfSavedTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "d3-fit-" + Guid.NewGuid().ToString("N"));

        public FittedTextOfDxfSavedTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        [Theory]
        [InlineData(DxfTextHorizontalMode.TextFit, 100.0, 0.0)]
        [InlineData(DxfTextHorizontalMode.TextAlign, 100.0, 100.0)]
        public void ItIsOpenedWithTheNumbersThatFillItsPoints(DxfTextHorizontalMode mode, double x, double y)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var text = new DxfDBText { TextString = "ABC", Height = 5.0 };
            database.ModelSpace.AppendEntity(text);
            text.HorizontalMode = mode;
            text.AlignmentPoint = new GeoPoint3(x, y, 0);
            text.Position = GeoPoint3.Origin;
            double height = text.Height;
            double width = text.WidthFactor;
            Assert.True(height > 40.0 || width > 2.0, height + " " + width);

            // As another program leaves them.
            database.FontSearchPath = string.Empty;
            text.Height = 5.0;
            text.WidthFactor = 1.0;
            string path = Path.Combine(_folder, "as-written.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);

            DxfDBText read = Assert.Single(document.Database.ModelSpace.OfType<DxfDBText>());
            Assert.Equal(height, read.Height, 6);
            Assert.Equal(width, read.WidthFactor, 6);
            Assert.Equal(GeoPoint3.Origin, read.Position);
            Assert.Equal(x, read.AlignmentPoint.X, 9);
            Assert.Equal(y, read.AlignmentPoint.Y, 9);
        }

        // AutoCAD 2021 saves "%%c25" of tahoma.ttf aligned over 100 with a height of 45.674846625766868: the library measures
        // another diameter sign (40.41), so a file that is right would be changed by being opened.
        [Fact]
        public void ADiameterSignOfATrueTypeFontKeepsTheHeightTheFileGives()
        {
            const double AutoCads = 45.674846625766868;
            DxfDatabase database = CadTemplate.CreateMetric();
            var style = new DxfTextStyleTableRecord { Name = "Tahoma", FileName = "tahoma.ttf" };
            database.TextStyleTable.Add(style);
            var text = new DxfDBText
            {
                TextString = "%%c25",
                Height = AutoCads,
                TextStyleName = "Tahoma",
            };
            database.ModelSpace.AppendEntity(text);
            text.HorizontalMode = DxfTextHorizontalMode.TextAlign;
            text.AlignmentPoint = new GeoPoint3(100, 0, 0);
            text.Position = GeoPoint3.Origin;
            string path = Path.Combine(_folder, "diameter.dxf");
            database.Save(path);

            CadDocument document = CadDocument.Open(path);

            Assert.Equal(AutoCads, Assert.Single(document.Database.ModelSpace.OfType<DxfDBText>()).Height, 6);
        }
    }
}
