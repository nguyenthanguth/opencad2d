using System;
using System.IO;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A history past its cap, its box at its end, is trimmed with no layout of the window.</summary>
    public sealed class CommandHistoryTrimLayoutTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void ALineWrittenPastTheCap_LaysNothingOutAtOnce_AndTheBoxStaysAtItsEnd()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

            for (int i = 0; i < 400; i++)
            {
                model.Say("Line " + i + ": the history of the command line");
            }

            TextWindowTextBoxTests.OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                using (
                    new HwndSource(
                        new HwndSourceParameters("HistoryTrim")
                        {
                            ParentWindow = new IntPtr(-3),
                            Width = 1600,
                            Height = 960,
                            WindowStyle = 0,
                        }
                    )
                    {
                        RootVisual = workspace,
                    }
                )
                {
                    Action settle = () =>
                    {
                        workspace.UpdateLayout();
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        workspace.UpdateLayout();
                    };
                    settle();
                    TextBox box = workspace.HistoryText;
                    box.ScrollToEnd();
                    settle();

                    // Something else of the window waits for its layout: the next one is the frame's, not each line's.
                    workspace.InvalidateMeasure();

                    for (int i = 0; i < 100; i++)
                    {
                        model.Say("More " + i);
                    }

                    Assert.False(workspace.IsMeasureValid);

                    settle();
                    Assert.Equal(400, model.History.Count);
                    Assert.Equal(string.Join(Environment.NewLine, model.History), box.Text);
                    Assert.True(box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 1.0);
                }
            });
        }
    }
}
