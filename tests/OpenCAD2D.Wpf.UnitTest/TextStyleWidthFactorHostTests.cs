using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The window gives TEXT and MTEXT the width factor of the current text style and injects none of its own.</summary>
    public sealed class TextStyleWidthFactorHostTests
    {
        private static MainViewModel OpenedWithStyle(double width, out CadDocument document)
        {
            var model = new MainViewModel();
            document = CadDocument.From(new DxfDatabase("AC1027"), "w.dxf");
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "NARROW",
                    FileName = "txt",
                    XScale = width,
                }
            );
            document.Database.Textstyle = "NARROW";
            model.OpenDocument(document);
            model.ApplySettings(new GlobalSettings { TextHeight = 3.5 });
            return model;
        }

        [Theory]
        [InlineData(0.7)]
        [InlineData(1.0)]
        public void TextMadeInTheWindowHasTheWidthFactorOfTheCurrentStyle(double width)
        {
            MainViewModel model = OpenedWithStyle(width, out CadDocument document);

            model.Execute("TEXT");
            model.Execute("0,0");
            model.Execute("2.5");
            model.Execute("0");
            model.Execute("PLATE");
            model.Execute(string.Empty);

            DxfDBText text = document.ModelSpace.Block.OfType<DxfDBText>().Single();
            Assert.Equal(width, text.WidthFactor, 9);
        }

        [Fact]
        public void AnMTextMadeInTheWindowHasNoWidthCode()
        {
            MainViewModel model = OpenedWithStyle(0.7, out CadDocument document);

            model.Execute("-MTEXT");
            model.Execute("0,40");
            model.Execute("50,30");
            model.Execute("PLATE");
            model.Execute(string.Empty);

            DxfMText text = document.ModelSpace.Block.OfType<DxfMText>().Single();
            Assert.Equal("PLATE", text.Contents);
            Assert.False(model.Session.Remembered.ContainsKey("text.widthFactor"));
        }
    }
}
