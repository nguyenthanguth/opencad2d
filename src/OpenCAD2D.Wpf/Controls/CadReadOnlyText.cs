using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Changes a line, or takes the oldest lines off the top or the newest off the end, in the text of a read-only box that shows a list of lines (the
    /// history of the command line and the text window) without setting the whole text again, which would drop the reader's selection, send the view to the top and cost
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

            Overwrite(box, text);

            // A selection that ends exactly where the old line ended stops there, so that a line made longer is not taken into it;
            // a caret alone, or a selection that starts there, follows the text. (The box always anchors a selection at its
            // start, so the end the reader dragged from is not kept.)
            int newStart = Moved(selectionStart, start, oldLine.Length, text.Length, false);
            int newEnd = Moved(selectionEnd, start, oldLine.Length, text.Length, selectionEnd > selectionStart);
            box.Select(newStart, newEnd - newStart);

            // The box lays its text out again before the view is put back: until it has, the extent is not known and the view
            // is clamped to the top.
            box.UpdateLayout();
            PutBack(box, atEnd, vertical, horizontal);
            HoldCaretScroll(box, atEnd, vertical, horizontal);

            return true;
        }

        /// <summary>
        /// Takes the oldest lines off the top of the text, the rest moving up. The selection and the caret move up by what was
        /// taken (a selection that reaches into it keeps what is left, one wholly inside it is gone and the caret stands at the new
        /// top), and the view moves up by the lines taken, so that the reader still sees the same words; at the end it stays at
        /// the end.
        /// </summary>
        /// <param name="box">The box; its text is the lines joined by line breaks.</param>
        /// <param name="removed">The lines taken off, the oldest first, as the box had them at its top.</param>
        /// <returns>False where the top of the box was not those lines (or they were all of it), and nothing was changed.</returns>
        internal static bool TryRemoveHead(TextBox box, IList<string> removed)
        {
            if (removed == null || removed.Count == 0)
            {
                return false;
            }

            string expected = string.Concat(removed.Select(l => l + Environment.NewLine));
            int length = expected.Length;
            int selectionStart = box.SelectionStart;
            int selectionEnd = selectionStart + box.SelectionLength;
            double vertical = box.VerticalOffset;
            double horizontal = box.HorizontalOffset;
            bool atEnd = vertical + box.ViewportHeight >= box.ExtentHeight - 1.0;

            // Where the reader had left the view somewhere else than at the end, the lines that go, as the box lays them out (a
            // line written with line breaks in it is more than one). Asking costs the box a layout, as putting the view back
            // does below, which a script of a thousand commands would ask for a thousand times; a view at the end is followed
            // to the new end by the window as it is for every line written.
            double shifted = vertical;

            if (!atEnd)
            {
                int gone = box.GetLineIndexFromCharacterIndex(length);
                double line = box.LineCount > 0 ? box.ExtentHeight / box.LineCount : 0.0;
                shifted = gone > 0 ? Math.Max(0.0, vertical - gone * line) : vertical;
            }

            // The text of the box is looked at through the selection, a piece of it, never the whole of it.
            box.Select(0, length);

            if (box.SelectedText != expected)
            {
                box.Select(selectionStart, selectionEnd - selectionStart);
                return false;
            }

            Overwrite(box, string.Empty);
            int newStart = Moved(selectionStart, 0, length, 0, false);
            int newEnd = Moved(selectionEnd, 0, length, 0, selectionEnd > selectionStart);
            box.Select(newStart, newEnd - newStart);

            if (!atEnd)
            {
                box.UpdateLayout();
                PutBack(box, false, shifted, horizontal);
            }

            HoldCaretScroll(box, atEnd, shifted, horizontal);
            return true;
        }

        /// <summary>
        /// Takes the newest lines off the end of the text, as the history does where the session takes back the echo lines that
        /// CMDECHO 0 hides. The selection and the caret keep their places (a selection that reaches into the end keeps what is left, one
        /// wholly inside it is gone and the caret stands at the new end), and the view stays where the reader had put it; at the
        /// end it stays at the end.
        /// </summary>
        /// <param name="box">The box; its text is the lines joined by line breaks.</param>
        /// <param name="lines">The lines now, those that were taken off the end already gone.</param>
        /// <param name="removed">The lines taken off, the oldest first, as the box had them at its end.</param>
        /// <returns>False where the end of the box was not those lines after <paramref name="lines"/> (or they were all of it), and nothing was changed.</returns>
        internal static bool TryRemoveTail(TextBox box, IList<string> lines, IList<string> removed)
        {
            if (removed == null || removed.Count == 0 || lines.Count == 0)
            {
                return false;
            }

            // The line break that ended the last line kept, and the lines taken off after it.
            string expected = string.Concat(removed.Select(l => Environment.NewLine + l));
            int start = -Environment.NewLine.Length;

            foreach (string line in lines)
            {
                start += line.Length + Environment.NewLine.Length;
            }

            int selectionStart = box.SelectionStart;
            int selectionEnd = selectionStart + box.SelectionLength;
            double vertical = box.VerticalOffset;
            double horizontal = box.HorizontalOffset;
            bool atEnd = vertical + box.ViewportHeight >= box.ExtentHeight - 1.0;

            // The text of the box is looked at through the selection, a piece of it, never the whole of it; one character more than
            // the lines taken off is asked for, and the box gives less where it ends there.
            box.Select(start, expected.Length + 1);

            if (box.SelectedText != expected)
            {
                box.Select(selectionStart, selectionEnd - selectionStart);
                return false;
            }

            Overwrite(box, string.Empty);
            int newStart = Moved(selectionStart, start, expected.Length, 0, false);
            int newEnd = Moved(selectionEnd, start, expected.Length, 0, selectionEnd > selectionStart);
            box.Select(newStart, newEnd - newStart);
            // The view is put back at once only where the reader had left it somewhere else than at the end: it costs the box a
            // layout of its text, which a routine that hides the echo of a thousand commands would ask for a thousand times, and a
            // view at the end is followed to the new end by the window as it is for every line written.
            if (!atEnd)
            {
                box.UpdateLayout();
                PutBack(box, false, vertical, horizontal);
            }

            HoldCaretScroll(box, atEnd, vertical, horizontal);
            return true;
        }

        /// <summary>Puts text in place of what is selected in a box that is read-only.</summary>
        private static void Overwrite(TextBox box, string text)
        {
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
        }

        /// <summary>Puts the view of the box where it was: at its end where it was there, else at the offsets it had.</summary>
        private static void PutBack(TextBox box, bool atEnd, double vertical, double horizontal)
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
                box.ScrollToVerticalOffset(vertical);
                box.ScrollToHorizontalOffset(horizontal);
            }
        }

        private static readonly ConditionalWeakTable<TextBox, Action> Pending =
            new ConditionalWeakTable<TextBox, Action>();

        /// <summary>
        /// Undoes, once, the scroll to the caret that WPF makes for the selection set in <see cref="TryReplaceLine"/>: it does so a
        /// moment later, from the dispatcher (to the top, for a caret up there). The first request to bring something into view
        /// that follows puts the view back, unless the left button is down (the reader is dragging the bar or a selection), and
        /// then the watch is over; it is over too when the dispatcher is idle, or when <see cref="Cancel"/> is called. Nothing
        /// else the reader does to the view is touched, however long the dispatcher stays busy.
        /// </summary>
        private static void HoldCaretScroll(TextBox box, bool atEnd, double vertical, double horizontal)
        {
            Cancel(box);
            RequestBringIntoViewEventHandler watch = null;
            Action stop = () => box.RemoveHandler(FrameworkElement.RequestBringIntoViewEvent, watch);
            watch = (s, e) =>
            {
                stop();
                Pending.Remove(box);

                if (Mouse.LeftButton != MouseButtonState.Pressed)
                {
                    PutBack(box, atEnd, vertical, horizontal);
                }
            };
            box.AddHandler(FrameworkElement.RequestBringIntoViewEvent, watch, true);
            Pending.Add(box, stop);
            box.Dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle,
                new Action(() =>
                {
                    if (Pending.TryGetValue(box, out Action current) && current == stop)
                    {
                        stop();
                        Pending.Remove(box);
                    }
                })
            );
        }

        /// <summary>Ends the watch of <see cref="TryReplaceLine"/> on a box, as when the box is filled again and shown at its end.</summary>
        /// <param name="box">The box.</param>
        internal static void Cancel(TextBox box)
        {
            if (Pending.TryGetValue(box, out Action stop))
            {
                stop();
                Pending.Remove(box);
            }
        }

        /// <summary>
        /// Where a point of the text stands after the piece of <paramref name="oldLength"/> at <paramref name="start"/> became one of
        /// <paramref name="newLength"/>; <paramref name="endOfSelection"/> for the end of a selection that is not empty.
        /// </summary>
        private static int Moved(int point, int start, int oldLength, int newLength, bool endOfSelection) =>
            point <= start ? point
            : point == start + oldLength && endOfSelection ? start + Math.Min(oldLength, newLength)
            : point >= start + oldLength ? point + newLength - oldLength
            : start + Math.Min(point - start, newLength);
    }
}
