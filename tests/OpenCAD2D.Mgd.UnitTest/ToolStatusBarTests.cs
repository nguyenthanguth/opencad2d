using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;
using OpenCAD2D.Windows;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Application;
using Forms = System.Windows.Forms;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The panes and tray items a tool puts on the status bar, as the window reads them. No window is shown.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ToolStatusBarTests : Drawings
    {
        private int _changes;

        public ToolStatusBarTests()
        {
            MgdHost.Register();
            CadCodeHost.ActiveSession = () => Session;
            CadCodeHost.StatusChanged = () => _changes++;
        }

        public override void Dispose()
        {
            Application.StatusBar.Panes.Clear();
            Application.StatusBar.TrayItems.Clear();
            CadCodeHost.StatusChanged = null;
            CadCodeHost.ShowBubble = null;
            CadCodeHost.CloseBubbles = null;
            CadCodeHost.StatusOrigin = null;
            CadCodeHost.ActiveSession = null;
            base.Dispose();
        }

        private static IReadOnlyList<CadStatusItem> Shown() => CadCodeHost.StatusItems();

        private static string Words() => string.Join(" ", Shown().Select(i => (i.IsTray ? "tray:" : "") + i.Text));

        [Fact]
        public void Panes_stand_in_their_order_before_the_tray_items_and_follow_their_changes()
        {
            var a = new Pane { Text = "a" };
            var b = new Pane { Text = "b" };
            var tray = new TrayItem { ToolTipText = "t", Icon = SystemIcons.Warning };
            PaneCollection panes = Application.StatusBar.Panes;

            a.Text = "A";
            Assert.Equal(0, _changes);
            Application.StatusBar.TrayItems.Add(tray);
            Assert.Equal(0, panes.Add(a));
            panes.Insert(0, b);
            Assert.Equal(1, panes.Add(a));
            Assert.Equal(3, _changes);
            Assert.Equal("b A tray:", Words());
            Assert.Equal("t", Shown()[2].ToolTip);
            Assert.NotNull(Shown()[2].Icon);
            Assert.Null(Shown()[2].Pressed);

            a.Text = "A2";
            a.Text = "A2";
            Assert.Equal(4, _changes);
            b.Visible = false;
            Assert.Equal("A2 tray:", Words());
            Assert.Equal(2, panes.Count);
            Assert.Same(a, panes[1]);
            Assert.True(panes.Contains(b));
            Assert.Equal(new[] { b, a }, panes.Cast<Pane>());

            a.MinimumWidth = 40;
            a.MaximumWidth = -5;
            a.Style = PaneStyles.NoBorders | PaneStyles.PopOut;
            a.Enabled = false;
            CadStatusItem shown = Shown()[0];
            Assert.Equal(
                "40 0 False True False",
                $"{shown.MinimumWidth} {shown.MaximumWidth} {shown.HasBorder} {shown.IsPoppedOut} {shown.IsEnabled}"
            );
            Assert.Same(panes, Application.StatusBar.Panes);
            var document = new ApplicationServices.Document(Session);
            Assert.Same(Application.StatusBar, document.GetStatusBar());
        }

        [Fact]
        public void An_item_taken_off_or_disposed_of_is_told_it_is_deleted()
        {
            var deleted = new List<string>();
            var a = new Pane { Text = "a" };
            var b = new Pane { Text = "b" };
            var c = new TrayItem();
            a.Deleted += (s, e) => deleted.Add("a");
            b.Deleted += (s, e) => deleted.Add("b");
            c.Deleted += (s, e) => deleted.Add("c");
            Application.StatusBar.Panes.Add(a);
            Application.StatusBar.Panes.Add(b);
            Application.StatusBar.TrayItems.Add(c);

            Application.StatusBar.Panes.Remove(a);
            Application.StatusBar.Panes.Remove(a);
            b.Dispose();
            b.Dispose();
            Application.StatusBar.TrayItems.RemoveAt(0);

            Assert.Equal(new[] { "a", "b", "c" }, deleted);
            Assert.Empty(Shown());
            Assert.Throws<ObjectDisposedException>(() => Application.StatusBar.Panes.Add(b));
            Assert.Throws<ArgumentNullException>(() => Application.StatusBar.Panes.Add(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => Application.StatusBar.Panes.RemoveAt(0));
            IList list = Application.StatusBar.Panes;
            Assert.Equal(0, list.Add(a));
            list[0] = a;
            Assert.Single(list);
        }

        [Fact]
        public void A_press_is_told_with_its_button_and_place()
        {
            var pane = new Pane { Text = "p" };
            Application.StatusBar.Panes.Add(pane);
            var told = new List<string>();
            StatusBarMouseDownEventHandler hear = (s, e) =>
                told.Add($"{ReferenceEquals(s, pane)} {e.Button} {e.DoubleClick} {e.X} {e.Y}");
            pane.MouseDown += hear;

            Shown()[0].Pressed(1, false, 7, 8);
            Shown()[0].Pressed(0, true, 9, 1);
            Assert.Equal(new[] { "True Right False 7 8", "True Left True 9 1" }, told);

            pane.MouseDown -= hear;
            Assert.Null(Shown()[0].Pressed);

            CadCodeHost.StatusOrigin = () => (100, 200);
            Assert.Equal(new Point(103, 204), pane.PointToScreen(new Point(3, 4)));
            Assert.Equal(new Point(3, 4), pane.PointToClient(new Point(103, 204)));
        }

        [Fact]
        public void A_bubble_is_shown_by_the_window_and_told_why_it_went()
        {
            var tray = new TrayItem();
            var bubble = new TrayItemBubbleWindow
            {
                Title = "T",
                Text = "words",
                Text2 = "more",
                HyperText = "site",
                HyperLink = "https://example.org/",
                IconType = IconType.Warning,
            };
            var reasons = new List<TrayItemBubbleWindowCloseReason>();
            bubble.Closed += (s, e) => reasons.Add(e.CloseReason);

            // On no bar, then with no window.
            tray.ShowBubbleWindow(bubble);
            Application.StatusBar.TrayItems.Add(tray);
            tray.ShowBubbleWindow(bubble);
            Assert.Equal(
                new[]
                {
                    TrayItemBubbleWindowCloseReason.FailedToCreate,
                    TrayItemBubbleWindowCloseReason.FailedToCreate,
                },
                reasons
            );

            CadStatusBubble asked = null;
            object closed = "none";
            CadCodeHost.ShowBubble = b =>
            {
                asked = b;
                return true;
            };
            CadCodeHost.CloseBubbles = source => closed = source;
            reasons.Clear();
            tray.ShowBubbleWindow(bubble);
            Assert.Equal(
                "T|words|more|site|https://example.org/|3",
                $"{asked.Title}|{asked.Text}|{asked.Text2}|{asked.HyperText}|{asked.HyperLink}|{asked.IconType}"
            );
            Assert.Same(tray, asked.Source);
            Assert.Empty(reasons);
            asked.Closed(4);
            Assert.Equal(new[] { TrayItemBubbleWindowCloseReason.TimedOut }, reasons);

            tray.CloseBubbleWindows();
            Assert.Same(tray, closed);
            Application.StatusBar.CloseBubbleWindows();
            Assert.Null(closed);
            Assert.Throws<ArgumentNullException>(() => tray.ShowBubbleWindow(null));
        }

        [Fact]
        public void A_tool_that_ends_takes_its_panes_with_it()
        {
            Application.StatusBar.Panes.Add(new Pane { Text = "a" });
            Application.StatusBar.TrayItems.Add(new TrayItem());

            CadCodeHost.PluginEnded(new[] { typeof(SampleTool.Commands).Assembly });
            Assert.Equal("a tray:", Words());
            CadCodeHost.PluginEnded(new[] { typeof(ToolStatusBarTests).Assembly });
            Assert.Empty(Shown());
        }
    }
}
