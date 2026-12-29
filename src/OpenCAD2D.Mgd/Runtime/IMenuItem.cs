using System;
using System.Collections.Generic;
using System.Drawing;

namespace OpenCAD2D.Runtime
{
    /// <summary>An item of a menu a tool adds, <see cref="Windows.MenuItem"/>.</summary>
    public interface IMenuItem
    {
        /// <summary>Gets or sets the words.</summary>
        string Text { get; set; }

        /// <summary>Gets or sets whether it can be chosen.</summary>
        bool Enabled { get; set; }

        /// <summary>Gets or sets whether it is ticked.</summary>
        bool Checked { get; set; }

        /// <summary>Gets or sets whether it is shown.</summary>
        bool Visible { get; set; }

        /// <summary>Gets or sets the picture beside the words.</summary>
        Icon Icon { get; set; }

        /// <summary>Gets the items of the menu it opens.</summary>
        IEnumerable<IMenuItem> Items { get; }

        /// <summary>Is told that the item was chosen.</summary>
        event EventHandler Click;

        /// <summary>Raises <see cref="Click"/>.</summary>
        /// <param name="eventArgs">What the handlers are given.</param>
        void OnClicked(EventArgs eventArgs);
    }
}
