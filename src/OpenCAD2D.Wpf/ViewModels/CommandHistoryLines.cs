using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The lines of the command history, which can take a run of the oldest off in one go: <see cref="RemoveFirst"/> raises one
    /// <see cref="NotifyCollectionChangedAction.Remove"/> for all of them, at index 0, where <c>RemoveAt(0)</c> once for each
    /// would raise as many, and a window that shows the lines would work its text over as often.
    /// </summary>
    internal sealed class CommandHistoryLines : ObservableCollection<string>
    {
        /// <summary>
        /// Adds lines to the end in one go: one <see cref="NotifyCollectionChangedAction.Add"/> for all of them, where an
        /// <c>Add</c> for each would make a window that shows the lines put each into its text, and the text box does a pass over
        /// the whole text for every one (a long text box takes 50 microseconds a line at 400 lines and a good deal more at 10 000).
        /// </summary>
        /// <param name="lines">The lines, the oldest first; none for nothing.</param>
        internal void AddRange(IList<string> lines)
        {
            if (lines.Count == 0)
            {
                return;
            }

            CheckReentrancy();
            int first = Count;

            foreach (string line in lines)
            {
                Items.Add(line);
            }

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(
                new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, lines.ToList(), first)
            );
        }

        /// <summary>Takes the newest lines off, in one <see cref="NotifyCollectionChangedAction.Remove"/> for all of them.</summary>
        /// <param name="count">How many; none or less for nothing, no more than there are.</param>
        /// <returns>How many were taken off.</returns>
        internal int RemoveLast(int count)
        {
            count = System.Math.Min(count, Count);

            if (count <= 0)
            {
                return 0;
            }

            CheckReentrancy();
            int first = Count - count;
            List<string> removed = Items.Skip(first).ToList();

            ((List<string>)Items).RemoveRange(first, count);

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(
                new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, first)
            );
            return count;
        }

        /// <summary>Takes the oldest lines off, the lines kept moving up.</summary>
        /// <param name="count">How many; none or less for nothing, no more than there are.</param>
        internal void RemoveFirst(int count)
        {
            count = System.Math.Min(count, Count);

            if (count <= 0)
            {
                return;
            }

            CheckReentrancy();
            List<string> removed = Items.Take(count).ToList();

            ((List<string>)Items).RemoveRange(0, count);

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, 0));
        }
    }
}
