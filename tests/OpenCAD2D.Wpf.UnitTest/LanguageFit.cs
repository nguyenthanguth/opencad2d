using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What is wrong with the texts of a window laid out off the screen: a text cut by its panel, ended in an ellipsis with
    /// no tooltip that says it whole, over its neighbour, or with a character its font has no glyph for.
    /// </summary>
    internal static class LanguageFit
    {
        /// <summary>Every element of the tree of what is drawn under the root, the root first.</summary>
        public static IEnumerable<DependencyObject> All(DependencyObject root)
        {
            var left = new Queue<DependencyObject>();
            left.Enqueue(root);

            while (left.Count > 0)
            {
                DependencyObject element = left.Dequeue();
                yield return element;

                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                {
                    left.Enqueue(VisualTreeHelper.GetChild(element, i));
                }
            }
        }

        /// <summary>
        /// Gets all the faults of the texts of a laid-out tree, each as "kind: text", with the place in the tree of the
        /// control it is on: the same control has the same place in every language.
        /// </summary>
        public static IEnumerable<(string At, string Text)> Faults(FrameworkElement root) =>
            CutTexts(root)
                .Select(t => (At: Place(t, root), Text: "cut: " + t.Text))
                .Concat(Trimmed(root))
                .Concat(Torn(root))
                .Concat(Lost(root))
                .Concat(Over(root))
                .Concat(Narrow(root))
                .Concat(Boxes(root))
                .Select(f => (f.At, f.Text.Replace("\r", string.Empty).Replace("\n", "\\n")));

        // The way down from the root: the type and the number of every element among those of its holder.
        private static string Place(DependencyObject element, DependencyObject root)
        {
            var steps = new List<string>();

            for (DependencyObject at = element; at != null && at != root; at = VisualTreeHelper.GetParent(at))
            {
                DependencyObject holder = VisualTreeHelper.GetParent(at);
                int number = 0;

                while (holder != null && !ReferenceEquals(VisualTreeHelper.GetChild(holder, number), at))
                {
                    number++;
                }

                steps.Add(at.GetType().Name + number.ToString(CultureInfo.InvariantCulture));
            }

            steps.Reverse();
            return string.Join("/", steps);
        }

        /// <summary>
        /// The texts of which a part is outside what their panels show: those a ScrollViewer can bring into view, and those
        /// that end in an ellipsis on purpose, aside.
        /// </summary>
        public static IEnumerable<string> Cut(FrameworkElement root) => CutTexts(root).Select(t => t.Text);

        private static IEnumerable<TextBlock> CutTexts(FrameworkElement root)
        {
            foreach (TextBlock text in Texts(root).Where(t => t.TextTrimming == TextTrimming.None))
            {
                Rect whole = text.TransformToAncestor(root).TransformBounds(new Rect(text.RenderSize));
                Rect seen = Seen(text, root, whole);

                if (
                    whole.Width > 1
                    && (seen.IsEmpty || seen.Width < whole.Width - 1.5 || seen.Height < whole.Height - 1.5)
                )
                {
                    yield return text;
                }
                else if (WantsLines(text))
                {
                    yield return text;
                }
            }
        }

        // A text that wraps and was given less height than its lines take: the last of them are not drawn.
        private static bool WantsLines(TextBlock text)
        {
            double room = text.ActualWidth - text.Padding.Left - text.Padding.Right;

            if (text.TextWrapping == TextWrapping.NoWrap || room <= 0 || string.IsNullOrEmpty(text.Text))
            {
                return false;
            }

            var lines = new FormattedText(
                text.Text,
                CultureInfo.GetCultureInfo(text.Language.IetfLanguageTag),
                FlowDirection.LeftToRight,
                new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
                text.FontSize,
                Brushes.Black,
                null,
                TextOptions.GetTextFormattingMode(text),
                1.0
            )
            {
                // A hair more than the room, as the layout rounds its width.
                MaxTextWidth = room + 0.5,
            };

            return lines.Height > text.ActualHeight - text.Padding.Top - text.Padding.Bottom + 4;
        }

        private static IEnumerable<TextBlock> Texts(FrameworkElement root) =>
            All(root)
                .OfType<TextBlock>()
                .Where(text =>
                    (text.IsVisible || Shows(text, root))
                    && (!string.IsNullOrWhiteSpace(text.Text) || text.Inlines.Count >= 2)
                );

        // The part of a rectangle of an element that the panels above it show.
        private static Rect Seen(FrameworkElement element, FrameworkElement root, Rect whole, bool now = false)
        {
            Rect seen = whole;
            bool scrolls = false;

            for (DependencyObject at = element; at != root; at = VisualTreeHelper.GetParent(at))
            {
                if (at is ScrollContentPresenter scrolled)
                {
                    // Up and down, what is outside is scrolled to; across only where the bar across is shown.
                    Rect shown = scrolled.TransformToAncestor(root).TransformBounds(new Rect(scrolled.RenderSize));
                    var viewer = scrolled.TemplatedParent as ScrollViewer;

                    if (viewer?.ComputedHorizontalScrollBarVisibility != Visibility.Visible && !seen.IsEmpty)
                    {
                        seen.Intersect(new Rect(shown.X, seen.Y, shown.Width, seen.Height));
                        seen.Intersect(new Rect(0, seen.Y, root.RenderSize.Width, seen.Height));
                    }

                    // What is scrolled out of sight now lies over nothing, whichever way it was scrolled.
                    if (now && !seen.IsEmpty)
                    {
                        seen.Intersect(shown);
                    }
                    else if (!seen.IsEmpty)
                    {
                        seen = new Rect(seen.X, whole.Y, seen.Width, whole.Height);
                    }

                    scrolls = true;
                    break;
                }

                if (at is FrameworkElement framework)
                {
                    Geometry clip = LayoutInformation.GetLayoutClip(framework);

                    if (clip != null && !seen.IsEmpty)
                    {
                        seen.Intersect(framework.TransformToAncestor(root).TransformBounds(clip.Bounds));
                    }
                }
            }

            if (!scrolls && !seen.IsEmpty)
            {
                seen.Intersect(new Rect(root.RenderSize));
            }

            return seen;
        }

        // Off the screen nothing is "visible": no element up to the root is collapsed, hidden or wholly clear.
        private static bool Shows(DependencyObject element, DependencyObject root)
        {
            for (DependencyObject at = element; at != null && at != root; at = VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement ui && (ui.Visibility != Visibility.Visible || ui.Opacity == 0))
                {
                    return false;
                }
            }

            return true;
        }

        private static double Natural(FrameworkElement of, string words) =>
            new FormattedText(
                words,
                CultureInfo.GetCultureInfo(of.Language.IetfLanguageTag),
                FlowDirection.LeftToRight,
                new Typeface(
                    (FontFamily)of.GetValue(TextBlock.FontFamilyProperty),
                    (FontStyle)of.GetValue(TextBlock.FontStyleProperty),
                    (FontWeight)of.GetValue(TextBlock.FontWeightProperty),
                    (FontStretch)of.GetValue(TextBlock.FontStretchProperty)
                ),
                (double)of.GetValue(TextBlock.FontSizeProperty),
                Brushes.Black,
                null,
                TextOptions.GetTextFormattingMode(of),
                1.0
            ).WidthIncludingTrailingWhitespace;

        // A tooltip of the element or of one that holds it says the whole text.
        private static bool Told(DependencyObject element, DependencyObject root, string words)
        {
            for (DependencyObject at = element; at != null; at = VisualTreeHelper.GetParent(at))
            {
                object tip = (at as FrameworkElement)?.ToolTip;

                if (tip is ToolTip box)
                {
                    tip = box.Content;
                }

                string said =
                    tip as string
                    ?? (tip as TextBlock)?.Text
                    ?? (
                        tip is DependencyObject held
                            ? string.Join(" ", Logical(held).OfType<TextBlock>().Select(t => t.Text))
                            : null
                    );

                if (said != null && said.Contains(words))
                {
                    return true;
                }

                if (at == root)
                {
                    break;
                }
            }

            return false;
        }

        private static IEnumerable<DependencyObject> Logical(DependencyObject root)
        {
            yield return root;

            foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                foreach (DependencyObject under in Logical(child))
                {
                    yield return under;
                }
            }
        }

        private static IEnumerable<(string At, string Text)> Trimmed(FrameworkElement root)
        {
            foreach (TextBlock text in Texts(root))
            {
                if (text.TextTrimming == TextTrimming.None || text.TextWrapping != TextWrapping.NoWrap)
                {
                    continue;
                }

                double room = text.ActualWidth - text.Padding.Left - text.Padding.Right;

                if (Natural(text, text.Text) > room + 1 && !Told(text, root, text.Text))
                {
                    yield return (Place(text, root), "ellipsis: " + text.Text);
                }
            }
        }

        // A word wider than the room its text wraps in is torn in two, with no hyphen. Lines of Chinese, Japanese and Korean
        // break between any two characters.
        private static IEnumerable<(string At, string Text)> Torn(FrameworkElement root)
        {
            foreach (TextBlock text in Texts(root).Where(t => t.TextWrapping == TextWrapping.Wrap))
            {
                double room = text.ActualWidth - text.Padding.Left - text.Padding.Right;

                foreach (string word in text.Text.Split(' ', '\n', '-', '/'))
                {
                    if (word.All(c => char.IsLetter(c) && c < '\u2E80') && Natural(text, word) > room + 1)
                    {
                        yield return (Place(text, root), "torn: " + word);
                    }
                }
            }
        }

        // A box or a button of which a quarter or more is outside what its panels show.
        private static IEnumerable<(string At, string Text)> Lost(FrameworkElement root)
        {
            foreach (FrameworkElement box in All(root).OfType<FrameworkElement>())
            {
                if (
                    !(box is TextBox || box is ComboBox || box is ButtonBase)
                    || box.TemplatedParent != null
                    || box.ActualWidth <= 0
                    || !Shows(box, root)
                )
                {
                    continue;
                }

                Rect whole = box.TransformToAncestor(root).TransformBounds(new Rect(box.RenderSize));
                Rect seen = Seen(box, root, whole);

                if (seen.IsEmpty || seen.Width < whole.Width * 0.75)
                {
                    yield return (Place(box, root), "lost: " + box.GetType().Name + " " + box.Name);
                }
            }
        }

        // Where the ink of a text is, and the boxes a text must keep out of.
        private static IEnumerable<(string At, string Text)> Over(FrameworkElement root)
        {
            var texts = new List<(TextBlock Text, Rect Ink)>();

            foreach (TextBlock text in Texts(root).Where(t => Shows(t, root)))
            {
                Rect ink = VisualTreeHelper.GetDescendantBounds(text);

                if (ink.IsEmpty || ink.Width < 1)
                {
                    continue;
                }

                ink = text.TransformToAncestor(root).TransformBounds(ink);
                ink.Intersect(Seen(text, root, ink, true));

                if (!ink.IsEmpty)
                {
                    texts.Add((text, ink));
                }
            }

            List<(FrameworkElement Box, Rect At)> boxes = All(root)
                .OfType<FrameworkElement>()
                .Where(e => e is TextBox || e is ComboBox || e is ToggleButton || e is Button)
                // The button that drops a list lies under the words of the box on purpose.
                .Where(e => !(e.TemplatedParent is ComboBox))
                .Where(e => e.ActualWidth > 0 && Shows(e, root))
                .Select(e =>
                {
                    Rect at = e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));
                    at.Intersect(Seen(e, root, at, true));
                    return (e, at);
                })
                .Where(b => !b.at.IsEmpty)
                .ToList();

            for (int i = 0; i < texts.Count; i++)
            {
                (TextBlock text, Rect ink) = texts[i];

                for (int j = i + 1; j < texts.Count; j++)
                {
                    if (Crosses(ink, texts[j].Ink))
                    {
                        yield return (
                            Place(text, root) + " " + Place(texts[j].Text, root),
                            "over: " + text.Text + " | " + texts[j].Text.Text
                        );
                    }
                }

                foreach ((FrameworkElement box, Rect at) in boxes)
                {
                    if (Crosses(ink, at) && !box.IsAncestorOf(text) && !text.IsAncestorOf(box))
                    {
                        yield return (
                            Place(text, root) + " " + Place(box, root),
                            "over-box: " + text.Text + " | " + box.GetType().Name + " " + box.Name
                        );
                    }
                }
            }
        }

        private static bool Crosses(Rect a, Rect b)
        {
            Rect both = Rect.Intersect(a, b);
            return !both.IsEmpty && both.Width > 2 && both.Height > 3;
        }

        // A box that shows one line and scrolls it: a read-only text, a number, which a long unit beside it may leave no room,
        // and the choices a list box of one line can show.
        private static IEnumerable<(string At, string Text)> Narrow(FrameworkElement root)
        {
            foreach (TextBox box in All(root).OfType<TextBox>())
            {
                if (
                    (
                        box.IsReadOnly && box.ActualWidth > 0
                        || double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                    )
                    && box.TextWrapping == TextWrapping.NoWrap
                    && !box.AcceptsReturn
                    && Shows(box, root)
                    && !string.IsNullOrEmpty(box.Text)
                    && box.ExtentWidth > box.ViewportWidth + 1
                    && !Told(box, root, box.Text)
                )
                {
                    yield return (Place(box, root), "cut-in-box: " + box.Text);
                }
            }

            foreach (ComboBox combo in All(root).OfType<ComboBox>())
            {
                if (
                    combo.IsEditable
                    || combo.ActualWidth <= 0
                    || combo.ItemTemplate != null
                    || Grows(combo)
                    || !Shows(combo, root)
                )
                {
                    continue;
                }

                ContentPresenter shown = All(combo)
                    .OfType<ContentPresenter>()
                    .FirstOrDefault(p => ReferenceEquals(p.Content, combo.SelectionBoxItem));

                if (shown == null || !(VisualTreeHelper.GetParent(shown) is FrameworkElement holder))
                {
                    continue;
                }

                // A list of names in a narrow place: the one chosen is read whole in the tooltip of the box.
                if (combo.SelectedItem is string chosen && Equals(combo.ToolTip, chosen))
                {
                    continue;
                }

                double room = holder.ActualWidth - shown.Margin.Left - shown.Margin.Right;

                for (int i = 0; i < combo.Items.Count; i++)
                {
                    object item = combo.Items[i];
                    string words =
                        item as string
                        ?? (item as ComboBoxItem)?.Content as string
                        ?? (
                            combo.DisplayMemberPath.Length > 0
                                ? item.GetType().GetProperty(combo.DisplayMemberPath)?.GetValue(item) as string
                                : null
                        );

                    if (words != null && Natural(combo, CadUiLanguage.Show(words)) > room + 1)
                    {
                        yield return (Place(combo, root) + "#" + i, "cut-choice: " + CadUiLanguage.Show(words));
                    }
                }
            }
        }

        // A box in a column that takes the width of what it holds is widened by the choice made.
        private static bool Grows(FrameworkElement box) =>
            VisualTreeHelper.GetParent(box) is Grid grid
            && grid.ColumnDefinitions.Count > Grid.GetColumn(box)
            && grid.ColumnDefinitions[Grid.GetColumn(box)].Width.IsAuto;

        // A glyph of number 0 is the box a font draws for a character it lacks.
        private static IEnumerable<(string At, string Text)> Boxes(FrameworkElement root)
        {
            foreach (Visual visual in All(root).OfType<Visual>())
            {
                foreach (GlyphRun run in Runs(VisualTreeHelper.GetDrawing(visual)))
                {
                    if (run.Characters == null || !run.GlyphIndices.Contains((ushort)0))
                    {
                        continue;
                    }

                    string words = new string(run.Characters.ToArray());

                    if (words.Any(c => !char.IsWhiteSpace(c) && !char.IsControl(c)))
                    {
                        yield return (Place(visual, root), "box: " + words);
                    }
                }
            }
        }

        private static IEnumerable<GlyphRun> Runs(Drawing drawing)
        {
            if (drawing is GlyphRunDrawing glyphs && glyphs.GlyphRun != null)
            {
                yield return glyphs.GlyphRun;
            }
            else if (drawing is DrawingGroup group)
            {
                foreach (GlyphRun run in group.Children.SelectMany(Runs))
                {
                    yield return run;
                }
            }
        }
    }
}
