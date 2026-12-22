using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// How long the System Variables window takes to fill its list of some 310 variables from a drawing, to lay itself out with
    /// the list and the pane, to read every value again as the prompt changes, and to set a value, each a ceiling a hang or a
    /// slow value reader crosses by a wide margin.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class SystemVariablesWindowSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly TestFolder _folder = new TestFolder();

        public SystemVariablesWindowSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void TheListFills_TheValuesAreReadAgain_AndAValueIsSet_WellUnderASecondEach()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            SystemVariablesViewModel last = null;

            TimeSpan fill = SpeedGuard.AssertWithin(0.5, () =>
            {
                last?.Dispose();
                last = new SystemVariablesViewModel(model);
            });
            SystemVariablesViewModel dialog = last;
            Assert.True(dialog.Rows.Count > 300);

            TimeSpan refresh = SpeedGuard.AssertWithin(0.1, () => dialog.Refresh());

            string[] text = { "5", "6" };
            int turn = 0;
            TimeSpan set = SpeedGuard.AssertWithin(0.2, () =>
            {
                dialog.Selected = dialog.Rows.Find("PICKBOX");
                dialog.TypedText = text[turn++ % 2];
                Assert.True(dialog.Set());
            });

            TimeSpan search = SpeedGuard.AssertWithin(0.1, () =>
            {
                dialog.SearchText = "linetype";
                dialog.SearchText = string.Empty;
            });

            TimeSpan layout = TimeSpan.Zero;
            OnSta(() =>
            {
                var watch = Stopwatch.StartNew();
                var window = new SystemVariablesWindow(dialog);

                try
                {
                    FrameworkElement root = window.Body;
                    window.Content = null;
                    root.DataContext = dialog;
                    root.Measure(new Size(900, 560));
                    root.Arrange(new Rect(0, 0, 900, 560));
                    root.UpdateLayout();
                    layout = watch.Elapsed;
                }
                finally
                {
                    window.Close();
                }
            });

            _output.WriteLine(
                "fill "
                    + fill.TotalMilliseconds.ToString("0.0")
                    + " ms, layout "
                    + layout.TotalMilliseconds.ToString("0.0")
                    + " ms, refresh "
                    + refresh.TotalMilliseconds.ToString("0.00")
                    + " ms, set "
                    + set.TotalMilliseconds.ToString("0.00")
                    + " ms, search "
                    + search.TotalMilliseconds.ToString("0.00")
                    + " ms"
            );
            Assert.True(layout < TimeSpan.FromSeconds(3), layout.ToString());
            dialog.Dispose();
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
    }

    internal static class SystemVariableRowListExtensions
    {
        public static SystemVariableRow Find(
            this System.Collections.Generic.IReadOnlyList<SystemVariableRow> rows,
            string name
        )
        {
            foreach (SystemVariableRow row in rows)
            {
                if (row.Name == name)
                {
                    return row;
                }
            }

            return null;
        }
    }
}
