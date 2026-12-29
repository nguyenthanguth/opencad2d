using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Application;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The items a tool adds to the right-click menu, as the window asks for them. No menu is shown.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ToolMenuTests : Drawings
    {
        private readonly List<ContextMenuExtension> _made = new();

        public ToolMenuTests()
        {
            MgdHost.Register();
            CadCodeHost.ActiveSession = () => Session;
        }

        public override void Dispose()
        {
            foreach (ContextMenuExtension menu in _made)
            {
                menu.Dispose();
            }

            CadCodeHost.ActiveSession = null;
            base.Dispose();
        }

        private ContextMenuExtension Extension(string title, params string[] items)
        {
            var menu = new ContextMenuExtension { Title = title };

            foreach (string text in items)
            {
                menu.MenuItems.Add(new MenuItem(text));
            }

            _made.Add(menu);
            return menu;
        }

        private IReadOnlyList<CadToolMenuItem> Menu(params ObjectId[] selected) =>
            CadCodeHost.CanvasMenu(Document, selected.Select(id => id.Handle.ToString()).ToList());

        private static string Words(IEnumerable<CadToolMenuItem> items) =>
            string.Join(
                " ",
                items.Select(i =>
                    i.IsSeparator ? "|"
                    : i.Items.Count > 0 ? $"{i.Text}[{Words(i.Items)}]"
                    : (i.IsChecked ? "+" : "") + (i.IsEnabled ? "" : "-") + i.Text
                )
            );

        [Fact]
        public void The_menu_of_nothing_selected_opens_a_titled_set_and_lays_an_untitled_one_out()
        {
            Application.AddDefaultContextMenuExtension(Extension("Grid", "A", "B"));
            Application.AddDefaultContextMenuExtension(Extension(null, "C"));
            ObjectId line = Append(Db, NewLine(0));

            Assert.Equal("Grid[A B] | C", Words(Menu()));
            Assert.Empty(Menu(line));
        }

        [Fact]
        public void A_set_of_a_class_is_shown_where_every_object_selected_derives_from_it()
        {
            Application.AddObjectContextMenuExtension(RXObject.GetClass(typeof(Line)), Extension("x", "OnLines"));
            Application.AddObjectContextMenuExtension(RXObject.GetClass(typeof(Curve)), Extension("y", "OnCurves"));
            ObjectId line = Append(Db, NewLine(0));
            ObjectId circle = Append(Db, new Circle(new Point3d(0, 0, 0), Vector3d.ZAxis, 2));
            ObjectId text = Append(Db, new DBText { TextString = "t", Height = 1 });

            // A title is of no account where objects are selected.
            Assert.Equal("OnLines | OnCurves", Words(Menu(line)));
            Assert.Equal("OnCurves", Words(Menu(line, circle)));
            Assert.Empty(Menu(line, text));
            Assert.Empty(Menu());
        }

        [Fact]
        public void Popup_ticks_greys_and_hides_before_the_menu_is_read_and_a_click_runs_as_tool_code()
        {
            ContextMenuExtension menu = Extension(null, "Ticked", "Grey", "Hidden", "Draws");
            menu.MenuItems[2].Visible = true;
            var draws = menu.MenuItems[3];
            ObjectId drawn = ObjectId.Null;
            draws.Click += (sender, e) =>
            {
                Assert.Same(draws, sender);
                drawn = Append(Db, NewLine(5));
            };
            int popped = 0;
            menu.Popup += (sender, e) =>
            {
                Assert.Same(menu, sender);
                popped++;
                menu.MenuItems[0].Checked = true;
                menu.MenuItems[1].Enabled = false;
                menu.MenuItems[2].Visible = false;
            };
            Application.AddDefaultContextMenuExtension(menu);

            IReadOnlyList<CadToolMenuItem> shown = Menu();
            Assert.Equal("+Ticked -Grey Draws", Words(shown));
            Assert.Equal(1, popped);
            Assert.True(drawn.IsNull);

            shown[2].Run();
            Assert.False(drawn.IsNull);
            Assert.Equal(new[] { "LINE" }, Entities());

            // One step of the undo, as the handler's one transaction is.
            Session.Start("U");
            Assert.Empty(Entities());
        }

        [Fact]
        public void A_handler_that_throws_says_so_and_the_others_still_show()
        {
            ContextMenuExtension broken = Extension(null, "A");
            broken.Popup += (s, e) => throw new InvalidOperationException("popup broke");
            ContextMenuExtension good = Extension(null, "B");
            good.MenuItems[0].Click += (s, e) => throw new InvalidOperationException("click broke");
            Application.AddDefaultContextMenuExtension(broken);
            Application.AddDefaultContextMenuExtension(good);

            IReadOnlyList<CadToolMenuItem> shown = Menu();
            Assert.Equal("A | B", Words(shown));
            shown[2].Run();

            Assert.Contains(Session.History, l => l.Contains("popup broke"));
            Assert.Contains(Session.History, l => l.Contains("click broke"));
        }

        [Fact]
        public void A_set_is_there_once_until_removed_or_disposed_of()
        {
            ContextMenuExtension menu = Extension(null, "A");
            RXClass line = RXObject.GetClass(typeof(Line));
            ObjectId one = Append(Db, NewLine(0));
            Application.AddDefaultContextMenuExtension(menu);
            Application.AddDefaultContextMenuExtension(menu);
            Application.AddObjectContextMenuExtension(line, menu);
            Assert.Equal("A", Words(Menu()));
            Assert.Equal("A", Words(Menu(one)));

            Application.RemoveDefaultContextMenuExtension(menu);
            Application.RemoveDefaultContextMenuExtension(menu);
            Assert.Empty(Menu());
            Assert.Equal("A", Words(Menu(one)));

            Application.RemoveObjectContextMenuExtension(line, menu);
            Assert.Empty(Menu(one));

            Application.AddDefaultContextMenuExtension(menu);
            menu.Dispose();
            Assert.Empty(Menu());

            Assert.Throws<ArgumentNullException>(() => Application.AddDefaultContextMenuExtension(null));
            Assert.Throws<ArgumentNullException>(() => Application.AddObjectContextMenuExtension(null, menu));
            Assert.Throws<ArgumentNullException>(() => menu.MenuItems.Add(null));
        }

        [Fact]
        public void The_items_of_a_menu_are_kept_in_order_and_open_menus_of_their_own()
        {
            ContextMenuExtension menu = Extension(null, "A", "C");
            var b = new MenuItem("B", SystemIcons.Information);
            menu.MenuItems.Insert(1, b);
            var child = new MenuItem("b1");
            b.MenuItems.Add(child);

            // One that holds itself is shown once.
            child.MenuItems.Add(b);
            Application.AddDefaultContextMenuExtension(menu);

            IReadOnlyList<CadToolMenuItem> shown = Menu();
            Assert.Equal("A B[b1] C", Words(shown));
            Assert.Equal((byte)'P', shown[1].Icon[1]);
            Assert.Null(shown[1].Run);
            Assert.Equal(3, menu.MenuItems.Count);
            Assert.Equal(1, menu.MenuItems.IndexOf(b));
            Assert.Equal(-1, menu.MenuItems.IndexOf(child));
            menu.MenuItems.Remove(child);
            menu.MenuItems.Remove(b);
            Assert.Equal(new[] { "A", "C" }, menu.MenuItems.Select(i => i.Text));
            Assert.Equal("b1", ((IMenuItem)b).Items.Single().Text);

            int clicked = 0;
            child.Click += (s, e) => clicked++;
            ((IMenuItem)child).OnClicked(null);
            Assert.Equal(1, clicked);
        }

        [Fact]
        public void A_tool_that_ends_takes_its_menus_with_it()
        {
            Application.AddDefaultContextMenuExtension(Extension(null, "A"));

            CadCodeHost.PluginEnded(new[] { typeof(SampleTool.Commands).Assembly });
            Assert.Equal("A", Words(Menu()));
            CadCodeHost.PluginEnded(new[] { typeof(ToolMenuTests).Assembly });
            Assert.Empty(Menu());
        }

        [Fact]
        public void A_double_click_is_told_with_its_point()
        {
            var told = new List<Point3d>();
            BeginDoubleClickEventHandler hear = (s, e) => told.Add(e.Location);
            ApplicationServices.Core.Application.BeginDoubleClick += hear;

            try
            {
                CadCodeHost.DoubleClicked(Document, new GeometryHelper.Geometry.GeoPoint2(3, 4));
            }
            finally
            {
                ApplicationServices.Core.Application.BeginDoubleClick -= hear;
            }

            CadCodeHost.DoubleClicked(Document, new GeometryHelper.Geometry.GeoPoint2(5, 6));
            Assert.Equal(new[] { new Point3d(3, 4, 0) }, told);
        }
    }
}
