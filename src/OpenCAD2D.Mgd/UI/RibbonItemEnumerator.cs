using System;
using System.Collections;
using System.Collections.Generic;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// Walks the items of a list, AutoCAD's <c>RibbonItemEnumerator</c>: a row panel is not given itself, its items are.
    /// </summary>
    public class RibbonItemEnumerator : IEnumerator<RibbonItem>
    {
        private readonly RibbonItemCollection _items;
        private IEnumerator<RibbonItem> _walk;

        /// <summary>Makes a walk of a list.</summary>
        /// <param name="items">The list.</param>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public RibbonItemEnumerator(RibbonItemCollection items)
        {
            _items = items ?? throw new ArgumentNullException(nameof(items));
            _walk = Leaves(_items).GetEnumerator();
        }

        /// <summary>Gets the item walked to.</summary>
        public RibbonItem Current => _walk.Current;

        object IEnumerator.Current => Current;

        /// <summary>Walks to the next item.</summary>
        /// <returns>Whether there is one.</returns>
        public bool MoveNext() => _walk.MoveNext();

        /// <summary>Starts the walk again.</summary>
        public void Reset() => _walk = Leaves(_items).GetEnumerator();

        /// <summary>Gets this walk, so that <c>foreach</c> takes it.</summary>
        /// <returns>The walk.</returns>
        public IEnumerator<RibbonItem> GetEnumerator() => this;

        /// <summary>Ends the walk.</summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Ends the walk.</summary>
        /// <param name="disposing">Whether <see cref="Dispose()"/> was called.</param>
        protected virtual void Dispose(bool disposing) => _walk.Dispose();

        internal static IEnumerable<RibbonItem> Leaves(RibbonItemCollection items)
        {
            foreach (RibbonItem item in items)
            {
                if (item is RibbonRowPanel rows)
                {
                    foreach (RibbonItem inner in Leaves(rows.Items))
                    {
                        yield return inner;
                    }
                }
                else if (item != null)
                {
                    yield return item;
                }
            }
        }
    }
}
