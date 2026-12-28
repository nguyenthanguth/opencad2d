using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A plot to a file and PNGOUT of the window, Esc heard while they are written: the command line says *Cancel*, a file of
    /// the name stays as it was, and the drawing is as it was. Driven with no window shown.
    /// </summary>
    public sealed class PlotStoppedWindowTests
    {
        private static readonly byte[] Before = { 1, 2, 3, 4 };

        private static void Run(Action<MainViewModel, CadCanvas, string> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var database = new DxfDatabase("AC1027");

                        for (int i = 0; i < 2000; i++)
                        {
                            database.ModelSpace.AppendEntity(
                                new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(100, i + 1, 0))
                            );
                        }

                        var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                        model.OpenForRemote(folder.Write("plan.dxf", database));
                        var canvas = new CadCanvas
                        {
                            Document = model.Document,
                            Space = model.Space,
                            View = model.View,
                            Session = model.Session,
                            Snap = model.Snap,
                        };
                        canvas.Measure(new Size(400, 300));
                        canvas.Arrange(new Rect(0, 0, 400, 300));
                        canvas.RenderNow();
                        test(model, canvas, folder.FullPath);
                        canvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        private static void PressEscape(MainViewModel model)
        {
            int now = 0;
            model.Progress.Clock = () => now += 100;
            model.Progress.CancelPoll = () => true;
        }

        [Theory]
        [InlineData("-PLOT")]
        [InlineData("PNGOUT")]
        public void EscWhileTheFileIsWritten_LeavesTheOldFile_AndTheDrawing(string command)
        {
            Run(
                (model, canvas, folder) =>
                {
                    string path = Path.Combine(folder, command == "-PLOT" ? "kept.pdf" : "kept.png");
                    File.WriteAllBytes(path, Before);
                    model.Session.Feed("FILEDIA");
                    model.Session.Feed("0");
                    Assert.False(model.Document.IsModified);
                    PressEscape(model);

                    string[] answers =
                        command == "-PLOT"
                            ? new[] { "-PLOT", "N", "Model", "", CadPlotSettings.PdfDevice, path, "N", "Y" }
                            : new[] { "PNGOUT", path, "" };

                    foreach (string answer in answers)
                    {
                        model.Session.Feed(answer);
                    }

                    string said = string.Join("\n", model.Session.History);
                    Assert.False(model.Session.IsRunning, said);
                    Assert.Contains("*Cancel*", said);
                    Assert.DoesNotContain("Plot written", said);
                    Assert.Equal(Before, File.ReadAllBytes(path));
                    // Nothing was written into the drawing (the undo list names every command, as AutoCAD's does).
                    Assert.False(model.Document.IsModified);
                    Assert.False(model.Progress.IsBusy);
                    Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
                }
            );
        }
    }
}
