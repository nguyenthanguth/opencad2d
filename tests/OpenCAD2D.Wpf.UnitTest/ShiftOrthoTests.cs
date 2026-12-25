using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Shift held at a point turns ORTHO about for as long, as AutoCAD 2021's temporary override key does.</summary>
    public sealed class ShiftOrthoTests
    {
        private static DxfLine Clicked(bool ortho, ModifierKeys held, bool overrides = true)
        {
            DxfLine line = null;
            PythonWindowKit.OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "ortho.dxf"));
                    model.Snap.IsOn = false;
                    model.Snap.Ortho = ortho;
                    ModifierKeys keys = ModifierKeys.None;
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        KeysHeld = () => keys,
                    };

                    try
                    {
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(800, 600));
                        canvas.Arrange(new Rect(0, 0, 800, 600));
                        canvas.RenderNow();
                        if (!overrides)
                        {
                            model.Execute("TEMPOVERRIDES");
                            model.Execute("0");
                        }

                        model.Execute("LINE");
                        model.Execute("0,0");
                        keys = held;
                        CanvasMouseTests.Click(canvas, CanvasMouseTests.At(canvas, 100, 30));
                        line = model.Document.ModelSpace.Block.OfType<DxfLine>().Single();
                        Assert.Equal(ortho, model.Snap.Ortho);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
            return line;
        }

        [Fact]
        public void ShiftDoesNothingWithTemporaryOverridesOff() =>
            Assert.True(Math.Abs(Clicked(false, ModifierKeys.Shift, false).EndPoint.Y) > 10.0);

        [Theory]
        [InlineData(false, ModifierKeys.None, false)]
        [InlineData(false, ModifierKeys.Shift, true)]
        [InlineData(true, ModifierKeys.None, true)]
        [InlineData(true, ModifierKeys.Shift, false)]
        public void ShiftTurnsOrthoAboutForAsLongAsItIsHeld(bool ortho, ModifierKeys held, bool horizontal)
        {
            DxfLine line = Clicked(ortho, held);

            if (horizontal)
            {
                Assert.Equal(0.0, line.EndPoint.Y, 6);
            }
            else
            {
                Assert.True(Math.Abs(line.EndPoint.Y) > 10.0, "The end was held on the axis: " + line.EndPoint.Y);
            }
        }
    }
}
