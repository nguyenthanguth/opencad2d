using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// DRAGMODE other than 2 draws no copy of the objects ROTATE, SCALE and MOVE carry, so the canvas leaves the originals
    /// drawn as they are, as AutoCAD does, instead of fading them with nothing drawn in their place.
    /// </summary>
    public class DragmodeCanvasTests
    {
        private static void OnCanvas(Action<MainViewModel, CadCanvas, string> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out string bottom, out _))));
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        KeysHeld = () => ModifierKeys.None,
                    };

                    try
                    {
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(800, 600));
                        canvas.Arrange(new Rect(0, 0, 800, 600));
                        canvas.RenderNow();
                        test(model, canvas, bottom);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });

        [Theory]
        [InlineData("ROTATE", "Specify rotation angle")]
        [InlineData("SCALE", "Specify scale factor")]
        public void TheOriginals_AreFadedAtDragmodeTwo_AndLeftAloneAtZeroAndOne(string command, string prompt)
        {
            OnCanvas(
                (model, canvas, bottom) =>
                {
                    foreach (string mode in new[] { "2", "0", "1" })
                    {
                        model.Execute("SETVAR");
                        model.Execute("DRAGMODE");
                        model.Execute(mode);
                        model.Execute(command);
                        model.Execute("FENCE");
                        model.Execute("10,-10");
                        model.Execute("10,10");
                        model.Execute(string.Empty);
                        model.Execute(string.Empty);
                        model.Execute("0,0");

                        Assert.StartsWith(prompt, model.Prompt);

                        if (mode == "2")
                        {
                            Assert.Equal(new[] { bottom }, canvas.Faded());
                        }
                        else
                        {
                            Assert.Empty(canvas.Faded());
                        }

                        model.Escape();
                    }
                }
            );
        }
    }
}
