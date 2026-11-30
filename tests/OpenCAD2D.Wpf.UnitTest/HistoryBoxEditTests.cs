using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The history above the command line when a line it shows is made longer (what a LISP get-function answer does to the line
    /// the routine left open) or the lines are changed some other way: the reader's selection and place are kept, the end is
    /// followed only from the end, and the words selected read over the selection whichever way the runtime draws it.
    /// </summary>
    public sealed class HistoryBoxEditTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private void Hosted(Action<MainViewModel, TextBox, Action> test)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

                for (int i = 0; i < 40; i++)
                {
                    model.Say("Command: LINE " + i);
                }

                var workspace = new CadWorkspace { DataContext = model };

                using (
                    new HwndSource(
                        new HwndSourceParameters("HistoryEdit")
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
                    test(model, workspace.HistoryText, settle);
                }
            });
        }

        private static bool IsAtEnd(TextBox box) => box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 1.0;

        [Fact]
        public void ALineMadeLongerWhileScrolledUp_KeepsTheSelectionAndThePlace()
        {
            Hosted(
                (model, box, settle) =>
                {
                    Assert.True(box.ExtentHeight > box.ViewportHeight);
                    int start = box.Text.IndexOf("LINE 20", StringComparison.Ordinal);
                    box.Select(start, 7);
                    settle();
                    box.ScrollToVerticalOffset(100.0);
                    settle();
                    double offset = box.VerticalOffset;
                    Assert.False(IsAtEnd(box));
                    string text = box.Text;

                    model.History[model.History.Count - 1] += " 10,10";
                    settle();

                    Assert.Equal(offset, box.VerticalOffset, 3);
                    Assert.Equal(start, box.SelectionStart);
                    Assert.Equal(7, box.SelectionLength);
                    Assert.Equal(text + " 10,10", box.Text);
                }
            );
        }

        [Fact]
        public void ALineMadeLongerWhileAtTheEnd_StaysAtTheEnd()
        {
            Hosted(
                (model, box, settle) =>
                {
                    Assert.True(IsAtEnd(box));

                    model.History[model.History.Count - 1] += " 10,10";
                    settle();

                    Assert.True(IsAtEnd(box), "At " + box.VerticalOffset + " of " + box.ExtentHeight);
                    Assert.EndsWith("LINE 39 10,10", box.Text, StringComparison.Ordinal);
                }
            );
        }

        [Fact]
        public void AfterALineIsTakenOut_TheBoxIsFilledAgainAndStandsAtTheEnd()
        {
            Hosted(
                (model, box, settle) =>
                {
                    model.History.RemoveAt(0);
                    settle();

                    Assert.Equal(string.Join(Environment.NewLine, model.History), box.Text);
                    Assert.True(
                        IsAtEnd(box),
                        "At " + box.VerticalOffset + " + " + box.ViewportHeight + " of " + box.ExtentHeight
                    );
                }
            );
        }

        [Fact]
        public void TheSelectionDoesNotCoverTheWords_WhateverWayTheRuntimeDrawsIt()
        {
            Hosted(
                (model, box, settle) =>
                {
                    Assert.InRange(box.SelectionOpacity, 0.3, 0.7);
                    Assert.Equal(Color.FromRgb(0xE6, 0xE9, 0xED), ((SolidColorBrush)box.SelectionTextBrush).Color);
                }
            );
        }
    }
}
