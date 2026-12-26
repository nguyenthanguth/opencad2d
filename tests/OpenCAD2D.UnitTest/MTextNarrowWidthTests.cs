using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>MTEXT of a width of a tenth of its height at most, which AutoCAD 2021 does not wrap.</summary>
    public sealed class MTextNarrowWidthTests : IDisposable
    {
        private const double Close = 1E-9;
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        private DisplayText2 Shown(string contents, double width = 0.0, Action<DxfMText> more = null)
        {
            _folder.Write("test.shx", ShxFiles.Unifont());
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "OC_SHX", FileName = "test.shx" });
            var mtext = new DxfMText
            {
                Contents = contents,
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 10.0,
                Width = width,
            };
            database.ModelSpace.AppendEntity(mtext);
            mtext.TextStyleName = "OC_SHX";
            more?.Invoke(mtext);
            CadDocument document = CadDocument.From(database);
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, null, null, f => f == "Arial");
            return document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
        }

        private static DisplayText2[] Lines(DisplayText2 shown) => shown.Parts.OfType<DisplayText2>().ToArray();

        [Theory]
        [InlineData(0.5, 1)]
        [InlineData(1.0, 1)]
        [InlineData(1.001, 3)]
        [InlineData(9.0, 3)]
        public void AWidthOfATenthOfTheHeightAtMost_WrapsNothing(double width, int lines)
        {
            Assert.Equal(lines, Lines(Shown("II II II", width)).Length);
        }
    }
}
