using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Changes a line in the text of a read-only box that shows a list of lines (the history of the command line and the text
    /// window) without setting the whole text again, which would drop the reader's selection, send the view to the top and cost
    /// a pass over every line (83 ms at 10 000 lines, 842 ms at 100 000, for each answer a LISP get-function gives).
    /// </summary>
    internal static class CadReadOnlyText
    {
        /// <summary>
        /// Puts a line that was made another in its place in the text. The selection and the caret move with the text round the
        /// change (a point inside the old line stays inside what is left of it), the view stays where the reader had put it, and
        /// the end is followed only where the view was at the end.
        /// </summary>
        /// <param name="box">The box; its text is the lines joined by line breaks.</param>
        /// <param name="lines">The lines now, the one at <paramref name="index"/> already the new one.</param>
        /// <param name="index">The place of the line.</param>
        /// <param name="oldLine">The line before.</param>
        /// <returns>False where the text of the box was not what the lines say, and nothing was changed.</returns>
        internal static bool TryReplaceLine(TextBox box, IList<string> lines, int index, string oldLine)
        {
            if (index < 0 || index >= lines.Count || oldLine == null)
            {
                return false;
            }

            int start = 0;

            for (int i = 0; i < index; i++)
            {
                start += lines[i].Length + Environment.NewLine.Length;
            }

            int selectionStart = box.SelectionStart;
            int selectionEnd = selectionStart + box.SelectionLength;
            double vertical = box.VerticalOffset;
            double horizontal = box.HorizontalOffset;
            bool atEnd = vertical + box.ViewportHeight >= box.ExtentHeight - 1.0;
            string text = lines[index];

            // The text of the box is looked at through the selection, a piece of it, never the whole of it.
            box.Select(start, oldLine.Length);

            if (box.SelectedText != oldLine)
            {
                box.Select(selectionStart, selectionEnd - selectionStart);
                return false;
            }

            bool readOnly = box.IsReadOnly;
            box.IsReadOnly = false;

            try
            {
                box.SelectedText = text;
            }
            finally
            {
                box.IsReadOnly = readOnly;
            }

            box.Select(
                Moved(selectionStart, start, oldLine.Length, text.Length),
                Moved(selectionEnd, start, oldLine.Length, text.Length)
                    - Moved(selectionStart, start, oldLine.Length, text.Length)
            );

            // The box lays its text out again before the view is put back: until it has, the extent is not known and the view
            // is clamped to the top.
            box.UpdateLayout();

            Action putBack = () =>
            {
                if (atEnd)
                {
                    if (box.VerticalOffset + box.ViewportHeight < box.ExtentHeight - 1.0)
                    {
                        box.ScrollToEnd();
                    }
                }
                else
                {
                    if (Math.Abs(box.VerticalOffset - vertical) > 0.5)
                    {
                        box.ScrollToVerticalOffset(vertical);
                    }

                    if (Math.Abs(box.HorizontalOffset - horizontal) > 0.5)
                    {
                        box.ScrollToHorizontalOffset(horizontal);
                    }
                }
            };
            putBack();

            // The selection set above makes WPF scroll to the caret a moment later, from the dispatcher (to the top, for a caret
            // up there): the view is put back as often as it moves until the dispatcher is idle.
            var keep = new ScrollChangedEventHandler((s, e) => putBack());
            box.AddHandler(ScrollViewer.ScrollChangedEvent, keep);
            box.Dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle,
                new Action(() => box.RemoveHandler(ScrollViewer.ScrollChangedEvent, keep))
            );

            return true;
        }

        /// <summary>Where a point of the text stands after the piece of <paramref name="oldLength"/> at <paramref name="start"/> became one of <paramref name="newLength"/>.</summary>
        private static int Moved(int point, int start, int oldLength, int newLength) =>
            point <= start ? point
            : point >= start + oldLength ? point + newLength - oldLength
            : start + Math.Min(point - start, newLength);
    }
}
