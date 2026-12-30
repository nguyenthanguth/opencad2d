using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GeometryHelper;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Path = System.IO.Path;

namespace OpenCAD2D.Windows
{
    // The menus the tools gave, in the order given, and what of them the right-click menu of the canvas shows.
    internal static class ToolMenus
    {
        private static readonly List<(RXClass Class, ContextMenuExtension Menu)> Added =
            new List<(RXClass, ContextMenuExtension)>();

        // A set given twice for the same class is there once.
        internal static void Add(RXClass objects, ContextMenuExtension menu)
        {
            if (menu == null)
            {
                throw new ArgumentNullException(nameof(menu));
            }

            lock (Added)
            {
                if (!Added.Any(a => a.Class == objects && a.Menu == menu))
                {
                    Added.Add((objects, menu));
                }
            }
        }

        internal static void Remove(RXClass objects, ContextMenuExtension menu)
        {
            lock (Added)
            {
                Added.RemoveAll(a => a.Class == objects && a.Menu == menu);
            }
        }

        internal static void Drop(ContextMenuExtension menu)
        {
            lock (Added)
            {
                Added.RemoveAll(a => a.Menu == menu);
            }
        }

        // A plugin that ends takes its menus with it.
        internal static void Forget(IReadOnlyList<Assembly> assemblies)
        {
            lock (Added)
            {
                Added.RemoveAll(a => assemblies.Contains(a.Menu.Tool));
            }
        }

        // With nothing selected the default sets; else the sets of the classes every selected object derives from.
        internal static IReadOnlyList<CadToolMenuItem> Items(CadDocument document, IReadOnlyList<string> handles)
        {
            (RXClass Class, ContextMenuExtension Menu)[] added;

            lock (Added)
            {
                added = Added.ToArray();
            }

            var made = new List<CadToolMenuItem>();

            if (added.Length == 0)
            {
                return made;
            }

            List<RXClass> selected = null;

            foreach ((RXClass objects, ContextMenuExtension menu) in added)
            {
                if ((objects == null) != (handles.Count == 0))
                {
                    continue;
                }

                if (objects != null)
                {
                    selected ??= Classes(document, handles);

                    if (selected.Count == 0 || !selected.All(c => c.IsDerivedFrom(objects)))
                    {
                        continue;
                    }
                }

                // A tool that fails adds nothing: the others' items and the app's own are shown.
                try
                {
                    menu.RaisePopup();
                    List<CadToolMenuItem> items = Made(menu.MenuItems, new HashSet<Menu> { menu });

                    if (items.Count == 0)
                    {
                        continue;
                    }

                    if (made.Count > 0)
                    {
                        made.Add(new CadToolMenuItem { IsSeparator = true });
                    }

                    if (objects == null && !string.IsNullOrEmpty(menu.Title))
                    {
                        made.Add(new CadToolMenuItem { Text = menu.Title, Items = items });
                    }
                    else
                    {
                        made.AddRange(items);
                    }
                }
                catch (System.Exception exception) when (exception is not OutOfMemoryException)
                {
                    ApplicationServices.EventList.Report(exception, menu.Tool);
                }
            }

            return made;
        }

        private static List<RXClass> Classes(CadDocument document, IReadOnlyList<string> handles)
        {
            Database drawing = DatabaseServices.Database.Of(document);
            return handles
                .Select(drawing.IdOfHandle)
                .Where(id => !id.IsNull)
                .Select(id => id.ObjectClass)
                .Distinct()
                .ToList();
        }

        // The items a tool adds to another menu of the app's, a palette's.
        internal static List<CadToolMenuItem> Made(IReadOnlyList<MenuItem> items)
        {
            var menu = new ContextMenuExtension();

            foreach (MenuItem item in items)
            {
                menu.MenuItems.Add(item);
            }

            return Made(menu.MenuItems, new HashSet<Menu> { menu });
        }

        // An item that holds itself, at any depth, is shown once.
        private static List<CadToolMenuItem> Made(MenuItemCollection items, HashSet<Menu> above)
        {
            var made = new List<CadToolMenuItem>();

            for (int i = 0; i < items.Count; i++)
            {
                MenuItem item = items[i];

                if (!item.Visible || !above.Add(item))
                {
                    continue;
                }

                List<CadToolMenuItem> under = Made(item.MenuItems, above);
                above.Remove(item);
                string words = Words(item.Text ?? string.Empty, out char accessKey);
                made.Add(
                    new CadToolMenuItem
                    {
                        Text = words,
                        AccessKey = accessKey,
                        Icon = Png(item.Icon),
                        IsEnabled = item.Enabled,
                        IsChecked = item.Checked,
                        Items = under,
                        Run = under.Count == 0 ? () => ((IMenuItem)item).OnClicked(EventArgs.Empty) : null,
                    }
                );
            }

            return made;
        }

        // As Windows' menus read words: "&Draw" is "Draw" with D typed to choose it, "&&" is one "&".
        private static string Words(string text, out char accessKey)
        {
            accessKey = '\0';

            if (text.IndexOf('&') < 0)
            {
                return text;
            }

            var words = new StringBuilder(text.Length);

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '&')
                {
                    if (++i == text.Length)
                    {
                        break;
                    }

                    if (text[i] != '&' && accessKey == '\0')
                    {
                        accessKey = text[i];
                    }
                }

                words.Append(text[i]);
            }

            return words.ToString();
        }

        // A picture as the window draws it; none for one that is disposed or cannot be read.
        internal static byte[] Png(Icon icon)
        {
            if (icon == null)
            {
                return null;
            }

            try
            {
                using Bitmap bitmap = icon.ToBitmap();
                var bytes = new MemoryStream();
                bitmap.Save(bytes, ImageFormat.Png);
                return bytes.ToArray();
            }
            catch (System.Exception exception)
                when (exception is ObjectDisposedException
                    || exception is ArgumentException
                    || exception is System.Runtime.InteropServices.ExternalException
                )
            {
                GeometryHelperLog.Warn("OpenCAD2D.Mgd: the picture of a tool's item was not read.", exception);
                return null;
            }
        }
    }
}
