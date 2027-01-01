using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    // The ribbon of the customization files loaded, in the reading a tool's ribbon is drawn from (CadToolRibbon): the file's
    // own tabs, and its pull-down menus as drop-down buttons in the panel Menus, which stands last in the first of those
    // tabs, or alone in a tab named after the group where the file holds menus only. The pictures are made once a group, and
    // the objects of the reading stand for themselves from one reading to the next, so that nothing is drawn again for
    // nothing.
    internal sealed class CuixRibbon
    {
        private static string MenusTitle => CadTexts.Get("ui.cuix-ribbon.menus");

        private readonly Action<string, string> _run;
        private readonly Action _changed;
        private readonly Func<string, string> _diesel;

        // What a group needs from one reading to the next; let go with the group.
        private readonly ConditionalWeakTable<CadCuix, Group> _groups = new ConditionalWeakTable<CadCuix, Group>();
        private readonly List<KeyValuePair<object, CadCustomization>> _tabs =
            new List<KeyValuePair<object, CadCustomization>>();

        /// <param name="run">Runs a macro of a group.</param>
        /// <param name="changed">Draws the ribbon again.</param>
        /// <param name="diesel">Works out the DIESEL of a menu's label.</param>
        internal CuixRibbon(Action<string, string> run, Action changed, Func<string, string> diesel)
        {
            _run = run;
            _changed = changed;
            _diesel = diesel;
        }

        private sealed class Group
        {
            internal readonly Dictionary<string, ImageSource> Pictures = new Dictionary<string, ImageSource>(
                StringComparer.OrdinalIgnoreCase
            );
            internal readonly Dictionary<CadCuixItem, CadCuixItem> Picked = new Dictionary<CadCuixItem, CadCuixItem>();
            internal readonly HashSet<CadCuixItem> Down = new HashSet<CadCuixItem>();
            internal readonly object MenusButton = new object();
        }

        /// <summary>The group a tab of this ribbon belongs to; null for another.</summary>
        internal CadCustomization GroupOf(object tabSource) =>
            _tabs.FirstOrDefault(t => ReferenceEquals(t.Key, tabSource)).Value;

        internal IReadOnlyList<CadToolTab> Read(IReadOnlyList<CadCustomization> groups)
        {
            var tabs = new List<CadToolTab>();
            _tabs.Clear();

            foreach (CadCustomization loaded in groups)
            {
                CadCuix cuix = loaded.Cuix;
                Group state = _groups.GetValue(cuix, _ => new Group());
                var made = new List<CadToolTab>();

                foreach (CadCuixTab tab in cuix.Tabs)
                {
                    made.Add(Tab(tab, tab.Id, tab.Title, tab.Panels.Select(p => Panel(cuix, state, p)).ToList()));
                }

                if (cuix.Menus.Count > 0)
                {
                    if (made.Count == 0)
                    {
                        made.Add(
                            Tab(cuix, cuix.Name, cuix.DisplayName, new List<CadToolPanel> { Menus(cuix, state, true) })
                        );
                    }
                    else
                    {
                        ((List<CadToolPanel>)made[0].Panels).Add(Menus(cuix, state, false));
                    }
                }

                foreach (CadToolTab tab in made)
                {
                    _tabs.Add(new KeyValuePair<object, CadCustomization>(tab.Source, loaded));
                    tabs.Add(tab);
                }
            }

            return tabs;
        }

        private static CadToolTab Tab(object source, string id, string title, List<CadToolPanel> panels) =>
            new CadToolTab
            {
                Source = source,
                Id = id,
                Title = title,
                IsEnabled = true,
                Panels = panels,
            };

        private CadToolPanel Panel(CadCuix cuix, Group state, CadCuixPanel panel)
        {
            IReadOnlyList<IReadOnlyList<CadToolItem>> Rows(List<List<CadCuixItem>> rows) =>
                rows.Select(r => (IReadOnlyList<CadToolItem>)r.Select(i => Item(cuix, state, i)).ToList()).ToList();

            CadToolItem launcher = null;

            if (panel.Launcher != null)
            {
                CadCuixMacro macro = panel.Launcher;
                launcher = Plain(cuix, panel.Launcher, CadToolItemKind.Button, macro.Name);
                launcher.ToolTip = Tip(macro, null);
                launcher.Click = () => _run(cuix.Name, macro.Command);
            }

            return new CadToolPanel
            {
                Source = panel,
                Title = panel.Title,
                IsEnabled = true,
                Rows = Rows(panel.Rows),
                SlideOutRows = Rows(panel.SlideOutRows),
                Launcher = launcher,
            };
        }

        private static CadToolItem Plain(CadCuix cuix, object source, CadToolItemKind kind, string text) =>
            new CadToolItem
            {
                Source = source,
                Kind = kind,
                Tool = cuix.Name,
                Text = text ?? string.Empty,
                IsEnabled = true,
                ShowToolTipOnDisabled = false,
                Width = double.NaN,
                Selected = -1,
                ChoiceHeight = double.NaN,
                ChoiceWidth = double.NaN,
                DropWidth = double.NaN,
            };

        private static CadToolToolTip Tip(CadCuixMacro macro, string title) =>
            new CadToolToolTip { Title = title ?? macro.Name, Content = macro.Help };

        private CadToolItem Item(CadCuix cuix, Group state, CadCuixItem item)
        {
            switch (item.Kind)
            {
                case CadCuixItemKind.Separator:
                    return Plain(cuix, item, CadToolItemKind.Line, null);
                case CadCuixItemKind.SubPanel:
                    CadToolItem rows = Plain(cuix, item, CadToolItemKind.Rows, null);
                    rows.Rows = item
                        .Rows.Select(r => (IReadOnlyList<CadToolItem>)r.Select(i => Item(cuix, state, i)).ToList())
                        .ToList();
                    return rows;
                case CadCuixItemKind.List:
                    return List(cuix, state, item);
                default:
                    CadCuixMacro macro = item.Macro;
                    bool toggle = item.Kind == CadCuixItemKind.Toggle;
                    CadToolItem button = Plain(
                        cuix,
                        item,
                        toggle ? CadToolItemKind.Toggle : CadToolItemKind.Button,
                        item.Text
                    );
                    Shape(button, item);
                    button.Image = Picture(cuix, state, item, macro, item.IsLarge);
                    button.ToolTip = Tip(macro, item.TooltipTitle);
                    button.IsChecked = toggle ? state.Down.Contains(item) : (bool?)null;
                    button.Click = () =>
                    {
                        if (toggle && !state.Down.Remove(item))
                        {
                            state.Down.Add(item);
                        }

                        _run(cuix.Name, macro.Command);
                    };
                    return button;
            }
        }

        private static void Shape(CadToolItem made, CadCuixItem item)
        {
            made.IsLarge = item.IsLarge;
            made.IsVertical = item.IsLarge;
            made.ShowText = item.ShowText;
        }

        // A split button or a drop-down. A split one that follows the pick shows the item picked last and runs it.
        private CadToolItem List(CadCuix cuix, Group state, CadCuixItem item)
        {
            CadCuixItem first = FirstButton(item);

            if (!state.Picked.TryGetValue(item, out CadCuixItem current))
            {
                current = first;
            }

            CadCuixItem shown = item.IsSplit && item.FollowsPick ? current : first;
            string text = item.IsSplit && item.FollowsPick && !item.KeepsText ? current.Text : item.Text;
            CadToolItem made = Plain(cuix, item, CadToolItemKind.DropDown, text.Length > 0 ? text : first.Text);
            Shape(made, item);
            made.IsSplit = item.IsSplit;
            string large = item.LargeImage;
            string small = item.SmallImage;
            bool own = !(item.IsSplit && item.FollowsPick) && !(string.IsNullOrEmpty(large ?? small));
            made.Image = own
                ? Picture(cuix, state, item, shown.Macro, item.IsLarge)
                : Picture(cuix, state, shown, shown.Macro, item.IsLarge);
            made.ToolTip = item.IsSplit
                ? Tip(shown.Macro, shown.TooltipTitle)
                : Tip(shown.Macro, item.TooltipTitle ?? item.Text);
            made.Choices = item.Items.Select(i => Choice(cuix, state, item, i)).ToList();

            if (item.IsSplit)
            {
                CadCuixMacro macro = shown.Macro;
                made.Click = () => _run(cuix.Name, macro.Command);
            }

            return made;
        }

        // The first button of a list, of a list inside it where it starts with one.
        private static CadCuixItem FirstButton(CadCuixItem list)
        {
            CadCuixItem item = list.Items.First(i => i.Kind != CadCuixItemKind.Separator);
            return item.Kind == CadCuixItemKind.List ? FirstButton(item) : item;
        }

        private CadToolChoice Choice(CadCuix cuix, Group state, CadCuixItem list, CadCuixItem item)
        {
            if (item.Kind == CadCuixItemKind.Separator)
            {
                return new CadToolChoice { Source = item, IsSeparator = true };
            }

            if (item.Kind == CadCuixItemKind.List)
            {
                return new CadToolChoice
                {
                    Source = item,
                    Text = item.Text,
                    IsEnabled = true,
                    Image = Picture(cuix, state, FirstButton(item), FirstButton(item).Macro, false),
                    Children = item.Items.Select(i => Choice(cuix, state, list, i)).ToList(),
                };
            }

            CadCuixMacro macro = item.Macro;
            return new CadToolChoice
            {
                Source = item,
                Text = item.Text,
                IsEnabled = true,
                Image = Picture(cuix, state, item, macro, false),
                Pick = () =>
                {
                    if (list.IsSplit && list.FollowsPick)
                    {
                        state.Picked[list] = item;
                        _changed();
                    }

                    _run(cuix.Name, macro.Command);
                },
            };
        }

        // The panel Menus: a button for each menu where it is alone in its tab, one button with each menu as a submenu where
        // it stands behind the file's own panels.
        private CadToolPanel Menus(CadCuix cuix, Group state, bool alone)
        {
            var items = new List<CadToolItem>();

            if (alone)
            {
                foreach (CadCuixMenu menu in cuix.Menus)
                {
                    items.Add(
                        Large(cuix, menu, menu.Title, FirstPicture(cuix, state, menu), Entries(cuix, state, menu))
                    );
                }
            }
            else
            {
                List<CadToolChoice> choices = cuix
                    .Menus.Select(m => new CadToolChoice
                    {
                        Source = m,
                        Text = Label(m.Title, out bool enabled, out _),
                        IsEnabled = enabled,
                        Image = FirstPicture(cuix, state, m) ?? Blank,
                        Children = Entries(cuix, state, m),
                    })
                    .ToList();
                items.Add(Large(cuix, state.MenusButton, MenusTitle, MenuPicture, choices));
            }

            return new CadToolPanel
            {
                Source = cuix.Menus,
                Title = MenusTitle,
                IsEnabled = true,
                Rows = new[] { (IReadOnlyList<CadToolItem>)items },
                SlideOutRows = Array.Empty<IReadOnlyList<CadToolItem>>(),
            };
        }

        private CadToolItem Large(
            CadCuix cuix,
            object source,
            string title,
            ImageSource picture,
            IReadOnlyList<CadToolChoice> choices
        )
        {
            string text = Label(title, out bool enabled, out _);
            CadToolItem made = Plain(cuix, source, CadToolItemKind.DropDown, text);
            made.IsLarge = made.IsVertical = made.ShowText = true;
            made.IsEnabled = enabled;
            made.Image = picture ?? Letter(text);
            made.Choices = choices;
            return made;
        }

        private IReadOnlyList<CadToolChoice> Entries(CadCuix cuix, Group state, CadCuixMenu menu) =>
            menu
                .Items.Select(i =>
                {
                    if (i.IsSeparator)
                    {
                        return new CadToolChoice { Source = i, IsSeparator = true };
                    }

                    string text = Label(i.Text, out bool enabled, out bool ticked);
                    CadCuixMacro macro = i.Macro;
                    return new CadToolChoice
                    {
                        Source = i,
                        Text = text,
                        IsEnabled = enabled,
                        IsChecked = ticked,
                        Image = (
                            i.Submenu == null
                                ? MacroPicture(cuix, state, macro.SmallImage, macro.LargeImage)
                                : FirstPicture(cuix, state, i.Submenu)
                        ) ?? Blank,
                        Children = i.Submenu == null ? null : Entries(cuix, state, i.Submenu),
                        Pick = macro == null ? (Action)null : () => _run(cuix.Name, macro.Command),
                    };
                })
                .ToList();

        // A label of a menu as AutoCAD reads it: DIESEL worked out, "~" greyed, "!." ticked, "&" before the key that picks it
        // left out, and the text of a key after a tab left out.
        private string Label(string label, out bool enabled, out bool ticked)
        {
            string text = label ?? string.Empty;

            if (text.Contains("$("))
            {
                text = _diesel(text) ?? text;
            }

            enabled = true;
            ticked = false;

            while (true)
            {
                if (text.StartsWith("~", StringComparison.Ordinal))
                {
                    enabled = false;
                    text = text.Substring(1);
                }
                else if (text.StartsWith("!.", StringComparison.Ordinal))
                {
                    ticked = true;
                    text = text.Substring(2);
                }
                else
                {
                    break;
                }
            }

            int tab = text.IndexOf("\\t", StringComparison.Ordinal);
            text = tab < 0 ? text : text.Substring(0, tab);
            return text.Replace("&&", "\u0001").Replace("&", string.Empty).Replace('\u0001', '&');
        }

        private ImageSource FirstPicture(CadCuix cuix, Group state, CadCuixMenu menu)
        {
            foreach (CadCuixMenuItem item in menu.Items.Where(i => !i.IsSeparator))
            {
                ImageSource picture =
                    item.Submenu != null
                        ? FirstPicture(cuix, state, item.Submenu)
                        : MacroPicture(cuix, state, item.Macro.LargeImage, item.Macro.SmallImage);

                if (picture != null)
                {
                    return picture;
                }
            }

            return null;
        }

        // The first of the two names the file has a picture of; null where neither is there.
        private static ImageSource MacroPicture(CadCuix cuix, Group state, string first, string second) =>
            Decoded(cuix, state, first) ?? Decoded(cuix, state, second);

        private ImageSource Picture(CadCuix cuix, Group state, CadCuixItem item, CadCuixMacro macro, bool large)
        {
            string small = item.SmallImage ?? macro?.SmallImage;
            string big = item.LargeImage ?? macro?.LargeImage;
            return MacroPicture(cuix, state, large ? big : small, large ? small : big)
                ?? Letter(CommandName(macro) ?? item.Text);
        }

        // The word the macro types first, without what comes before it: "^C^C_CIRCLE" is CIRCLE.
        private static string CommandName(CadCuixMacro macro)
        {
            string command = macro?.Command ?? string.Empty;
            int at = 0;

            while (at < command.Length)
            {
                if (command[at] == '^' && at + 1 < command.Length)
                {
                    at += 2;
                }
                else if ("_.-'*+; \t".IndexOf(command[at]) >= 0)
                {
                    at++;
                }
                else
                {
                    break;
                }
            }

            return at < command.Length && char.IsLetterOrDigit(command[at]) ? command.Substring(at) : null;
        }

        private static ImageSource Decoded(CadCuix cuix, Group state, string name)
        {
            if (string.IsNullOrEmpty(name) || !cuix.Images.TryGetValue(name, out byte[] bytes))
            {
                return null;
            }

            if (!state.Pictures.TryGetValue(name, out ImageSource picture))
            {
                picture = Decode(bytes, cuix.Name, name);
                state.Pictures.Add(name, picture);
            }

            return picture;
        }

        // A .bmp has no transparency of its own: AutoCAD takes its RGB 192,192,192 for it. A 32 bit one with an alpha channel,
        // which Windows' decoder drops, is read by its bytes.
        internal static BitmapSource Decode(byte[] bytes, string group, string name)
        {
            try
            {
                BitmapSource frame;

                using (var stream = new MemoryStream(bytes, false))
                {
                    // Nothing is decoded before the size is known: 140 KB of a .png hold 20,000 pixels square, 1.6 GB of them.
                    var decoder = BitmapDecoder.Create(
                        stream,
                        BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                        BitmapCacheOption.None
                    );
                    frame = decoder.Frames[0];

                    // A picture of this size is no icon.
                    if (frame.PixelWidth > 256 || frame.PixelHeight > 256)
                    {
                        return null;
                    }

                    var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                    int width = converted.PixelWidth;
                    int height = converted.PixelHeight;
                    var pixels = new byte[width * height * 4];
                    converted.CopyPixels(pixels, width * 4, 0);

                    if (bytes.Length > 54 && bytes[0] == 'B' && bytes[1] == 'M' && !Alpha(bytes, pixels, width, height))
                    {
                        for (int i = 0; i < pixels.Length; i += 4)
                        {
                            bool clear = pixels[i] == 192 && pixels[i + 1] == 192 && pixels[i + 2] == 192;
                            pixels[i + 3] = clear ? (byte)0 : (byte)255;
                        }
                    }

                    var made = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
                    made.Freeze();
                    return made;
                }
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn(
                    "CuixRibbon: the picture " + name + " of " + group + " cannot be read.",
                    exception
                );
                return null;
            }
        }

        // Puts the alpha of a 32 bit .bmp into the pixels, and says whether it had one.
        private static bool Alpha(byte[] bmp, byte[] pixels, int width, int height)
        {
            int start = BitConverter.ToInt32(bmp, 10);
            int rows = BitConverter.ToInt32(bmp, 22);

            if (
                BitConverter.ToInt16(bmp, 28) != 32
                || BitConverter.ToInt32(bmp, 30) != 0
                || start < 0
                || start + (long)width * height * 4 > bmp.Length
            )
            {
                return false;
            }

            var alpha = new byte[width * height];
            bool any = false;

            for (int y = 0; y < height; y++)
            {
                // The rows of a .bmp run bottom up where its height is positive.
                int row = rows > 0 ? height - 1 - y : y;

                for (int x = 0; x < width; x++)
                {
                    alpha[y * width + x] = bmp[start + (row * width + x) * 4 + 3];
                    any |= alpha[y * width + x] != 0;
                }
            }

            for (int i = 0; any && i < alpha.Length; i++)
            {
                pixels[i * 4 + 3] = alpha[i];
            }

            return any;
        }

        private static readonly Dictionary<char, ImageSource> Letters = new Dictionary<char, ImageSource>();
        private static ImageSource _blank;
        private static ImageSource _menuPicture;

        // Room of a picture with nothing in it, so that the words of a list stand in one column.
        private static ImageSource Blank => _blank ?? (_blank = Drawing(null));

        // Three lines, as a bitmap: a folded panel shows the first picture of its buttons, which must be one. Its pixels are
        // written here, since drawing into a bitmap starts the renderer, at the cost of some 100 ms of the app's start.
        private static ImageSource MenuPicture
        {
            get
            {
                if (_menuPicture == null)
                {
                    const int Size = 64;
                    var pixels = new byte[Size * Size * 4];

                    foreach (int line in new[] { 16, 32, 48 })
                    {
                        for (int y = line - 3; y < line + 3; y++)
                        {
                            for (int x = 10; x < 54; x++)
                            {
                                int at = (y * Size + x) * 4;
                                pixels[at] = pixels[at + 1] = pixels[at + 2] = 220;
                                pixels[at + 3] = 255;
                            }
                        }
                    }

                    var bitmap = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Bgra32, null, pixels, Size * 4);
                    bitmap.Freeze();
                    _menuPicture = bitmap;
                }

                return _menuPicture;
            }
        }

        private static DrawingImage Drawing(Drawing drawn)
        {
            var group = new DrawingGroup();
            group.Children.Add(
                new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16)))
            );

            if (drawn != null)
            {
                group.Children.Add(drawn);
            }

            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }

        // The first letter, drawn where there is no picture to read.
        private static ImageSource Letter(string name)
        {
            char letter = char.ToUpperInvariant((name ?? string.Empty).FirstOrDefault(char.IsLetterOrDigit));
            letter = letter == '\0' ? '?' : letter;

            lock (Letters)
            {
                if (!Letters.TryGetValue(letter, out ImageSource image))
                {
                    var text = new FormattedText(
                        letter.ToString(),
                        CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        new Typeface(
                            // not translated: a font
                            new FontFamily("Segoe UI"),
                            FontStyles.Normal,
                            FontWeights.SemiBold,
                            FontStretches.Normal
                        ),
                        12,
                        Brushes.Gainsboro,
                        1.0
                    );
                    var box = new GeometryDrawing(
                        null,
                        new Pen(Brushes.Gray, 1),
                        new RectangleGeometry(new Rect(0.5, 0.5, 15, 15), 2, 2)
                    );
                    var glyph = new GeometryDrawing(
                        Brushes.Gainsboro,
                        null,
                        text.BuildGeometry(new Point(8 - text.Width / 2, 8 - text.Height / 2))
                    );
                    var both = new DrawingGroup();
                    both.Children.Add(box);
                    both.Children.Add(glyph);
                    image = Drawing(both);
                    Letters.Add(letter, image);
                }

                return image;
            }
        }
    }
}
