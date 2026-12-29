using System;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The review of C71: words too long to stand whole in the magnifier even at 2 times, "32 [1,260]" with alternate units or
    /// "32" with its tolerances, are shown at 2 times, where 8 times left a comma and the foot of a figure.
    /// </summary>
    public sealed class ReviewC71MagnifierTests
    {
        [Theory]
        [InlineData(false, "DIMGAP")]
        [InlineData(false, "DIMTXT")]
        [InlineData(true, "DIMGAP")]
        [InlineData(true, "DIMTXT")]
        public void WordsTooLongForTheMagnifierAreMagnifiedTheLeast(bool alternate, string key)
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                DxfDatabase database = CadTemplate.CreateMetric();

                foreach (DxfDimStyleTableRecord style in database.DimStyleTable)
                {
                    if (alternate)
                    {
                        style.Dimalt = true;
                    }
                    else
                    {
                        style.Dimtol = true;
                        style.Dimtp = 0.25;
                        style.Dimtm = 0.1;
                        style.Dimtdec = 3;
                    }
                }

                CadDocument document = CadDocument.From(database, "magnifier.dxf");
                var editor = new DimStyleEditViewModel(
                    document,
                    DimStyleEditMode.Modify,
                    CadDimStyleEditor.Current(database)
                );
                var view = new StylePreviewView { Model = editor.PreviewModel, DpiOverride = 1.0 };
                view.Measure(new Size(298, 168));
                view.Arrange(new Rect(0, 0, 298, 168));
                editor.Tab = "Text";
                editor.SetFocused(editor.Fields.First(f => f.PreviewKey == key), true);
                view.Redraw();

                Assert.NotNull(view.Magnified);
                Assert.Equal(2.0, view.InsetZoom);
                CadStyleMeasure measure = view.Magnified;

                foreach (var point in new[] { measure.From, measure.To })
                {
                    view.InsetView.DrawingToPixel(point.X, point.Y, out double x, out double y);
                    Assert.InRange(x, 0.0, view.InsetFrame.Width);
                    Assert.InRange(y, 0.0, view.InsetFrame.Height);
                }
            });
        }
    }
}
