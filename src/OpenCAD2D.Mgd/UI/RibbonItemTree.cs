using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.UI
{
    // What is under an item: the list of a list button, a menu item, a combo box or a gallery, and a row panel's items.
    internal static class RibbonItemTree
    {
        internal static IEnumerable<object> Under(RibbonItem item) =>
            item is RibbonListButton button ? button.Items
            : item is RibbonMenuItem menu ? menu.Items
            : item is RibbonList list ? list.Items
            : item is RibbonRowPanel rows ? rows.Items
            : Enumerable.Empty<object>();

        // An item under itself would be walked without end, by the window and by FindItem. AutoCAD 2021 takes a menu item,
        // a split button or a combo box into its own list; here that is refused. Every list asks, so no ring is ever made and
        // the walk below ends.
        internal static void Refuse(RibbonItem holder, object item)
        {
            if (holder == null || !(item is RibbonItem top))
            {
                return;
            }

            var left = new Stack<RibbonItem>();
            var seen = new HashSet<RibbonItem>();
            left.Push(top);

            while (left.Count > 0)
            {
                RibbonItem next = left.Pop();

                if (next == holder)
                {
                    throw new InvalidOperationException(
                        "An item cannot be put into its own list, nor into the list of an item under it."
                    );
                }

                if (seen.Add(next))
                {
                    foreach (RibbonItem under in Under(next).OfType<RibbonItem>())
                    {
                        left.Push(under);
                    }
                }
            }
        }
    }
}
