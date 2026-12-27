using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// ABOUT (design board AboutWindow): the versions, the licence and the third-party notices in a list that scrolls, Copy
    /// that takes the lot, from the command line and the Help menu, with no drawing open.
    /// </summary>
    public sealed class AboutWindowTests
    {
        [Fact]
        public void AboutIsAskedOfTheWindowWithNoDrawingOpen()
        {
            var model = new MainViewModel();
            var shown = new List<AboutViewModel>();
            model.ShowAbout = shown.Add;

            model.Execute("ABOUT");
            model.AboutCommand.Execute(null);

            Assert.Equal(2, shown.Count);
        }

        [Fact]
        public void AboutIsAskedOfTheWindowWithADrawingOpen()
        {
            var model = new MainViewModel();
            var shown = new List<AboutViewModel>();
            model.ShowAbout = shown.Add;
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), string.Empty));

            model.Execute("ABOUT");

            Assert.Single(shown);
        }

        [Fact]
        public void WithNoWindowTheCommandSaysSo()
        {
            var model = new MainViewModel();
            model.Execute("ABOUT");
            Assert.Contains("ABOUT is shown by the window.", model.History);
        }

        [Fact]
        public void TheRowsNameTheVersionsAndTheTextHoldsTheLicenceAndTheNotices()
        {
            var about = new AboutViewModel(null);

            Assert.Equal("About OpenCAD2D", about.Title);
            Assert.Equal(
                new[] { "Product", "Geometry library", ".NET", "Windows", "Licence" },
                about.Rows.Select(r => r.Name)
            );
            Assert.Matches(@"^OpenCAD2D \d+\.\d+\.\d+$", about.Rows[0].Value);
            Assert.Matches(new Regex(@"^GeometryHelper \d+\.\d+\.\d+ \([0-9a-f]{8}\)$"), about.Rows[1].Value);
            Assert.Matches(@"^\d+\.\d+.*, 64-bit$", about.Rows[2].Value);
            Assert.Matches(@"^Windows 1[01], 10\.0\.\d+$", about.Rows[3].Value);
            Assert.Equal("MIT, free for any use", about.Rows[4].Value);

            Assert.Contains("MIT License", about.Text);
            Assert.Contains("Copyright (c) 2026", about.Text);
            Assert.Contains("# Third-party notices", about.Text);
            Assert.Contains("HarfBuzz", about.Text);
        }

        [Fact]
        public void CopyPutsTheRowsAndTheWholeListOnTheClipboard()
        {
            var copied = new List<string>();
            var about = new AboutViewModel(copied.Add);
            Assert.False(about.IsCopied);

            about.Copy();

            string text = Assert.Single(copied);
            Assert.StartsWith("Product: " + about.Rows[0].Value + "\r\nGeometry library: ", text);
            Assert.EndsWith("\r\n\r\n" + about.Text.Replace("\n", "\r\n"), text);
            Assert.True(about.IsCopied);
            about.ForgetCopied();
            Assert.False(about.IsCopied);
        }

        [Fact]
        public void CopyWithNoClipboardSaysNothingCopied()
        {
            var about = new AboutViewModel(null);
            about.Copy();
            Assert.False(about.IsCopied);
        }

        [Fact]
        public void TheWindowIsLaidOutAsTheBoardDrawsIt()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var window = new AboutWindow(new AboutViewModel(null));

                try
                {
                    Assert.Equal(520.0, window.Width);
                    Assert.Equal(580.0, window.Height);
                    FrameworkElement body = window.Body;
                    object context = window.DataContext;
                    window.Content = null;
                    body.DataContext = context;
                    body.Measure(new Size(520, 580));
                    body.Arrange(new Rect(0, 0, 520, 580));
                    body.UpdateLayout();

                    List<Button> buttons = Descendants(body).OfType<Button>().Where(b => b.Content is string).ToList();
                    Assert.Equal(new[] { "Copy", "OK" }, buttons.Select(b => (string)b.Content));
                    Assert.True(buttons[1].IsDefault);
                    Assert.True(buttons[1].IsCancel);
                    TextBox list = Descendants(body).OfType<TextBox>().Single();
                    Assert.True(list.IsReadOnly);
                    Assert.Equal(TextWrapping.Wrap, list.TextWrapping);
                    Assert.Equal(ScrollBarVisibility.Visible, list.VerticalScrollBarVisibility);
                    // The list scrolls inside the window: it does not push the footer out of it.
                    Assert.InRange(list.ActualHeight, 150, 420);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }
    }
}
