using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Select Custom Arrow Block over a drawing's blocks, which "User Arrow..." at the end of an arrowhead list opens: the
    /// blocks to choose from, the name chosen or typed, and the line saying why OK did not take it. Leader Settings, the Dimension
    /// Style dialog and the Multileader Style dialog each hold one and say what a block kept becomes: the arrowhead. The window is
    /// <see cref="SelectArrowBlockWindow"/>.
    /// </summary>
    public sealed class UserArrowChooser : ObservableObject
    {
        /// <summary>The last entry of an arrowhead list, which asks for a block of the drawing as the arrow.</summary>
        // not translated: public consts the dimension and leader dialogs compare and show
        public const string UserArrowEntry = "User Arrow...";

        // The entry as a list holds it: equal to the const, and shown in the language.
        internal static readonly string UserArrowText = CadTexts.Get("ui.user-arrow-chooser.user-arrow");

        /// <summary>The line of Select Custom Arrow Block in a drawing of no block, as board QLeaderUserArrowNoBlocks says it.</summary>
        public const string NoBlocks =
            // not translated: public consts the dimension and leader dialogs compare and show
            "The drawing has no block to use as an arrow. Make one with BLOCK first, or Cancel.";

        private bool _choosing;
        private string _block = string.Empty;
        private string _message = string.Empty;
        private bool _notFound;
        private readonly List<string> _chosen = new List<string>();
        private Action<string> _keep;

        internal UserArrowChooser(IReadOnlyList<string> blocks, string kept)
        {
            UserArrowBlocks = blocks ?? throw new ArgumentNullException(nameof(blocks));
            Kept = kept ?? string.Empty;
        }

        /// <summary>Gets the block last kept as an arrow, empty before one is; the box offers it where the arrow in use is no block.</summary>
        public string Kept { get; private set; }

        /// <summary>
        /// Gets whether Select Custom Arrow Block is open over the dialog, the drawing's blocks asked for a user arrow; the window
        /// shows it as a dialog of its own while this is true.
        /// </summary>
        public bool IsChoosingUserArrow
        {
            get => _choosing;
            private set => Set(ref _choosing, value);
        }

        /// <summary>Gets the blocks of the drawing a user arrow can be, by name.</summary>
        public IReadOnlyList<string> UserArrowBlocks { get; }

        /// <summary>Gets whether the drawing has a block to use as an arrow: with none, the list and its button are greyed.</summary>
        public bool HasUserArrowBlocks => UserArrowBlocks.Count > 0;

        /// <summary>Gets or sets the name of the block chosen or typed for the user arrow.</summary>
        public string UserArrowBlock
        {
            get => _block;
            set
            {
                if (Set(ref _block, value ?? string.Empty))
                {
                    Raise(nameof(CanKeepUserArrow));
                }
            }
        }

        /// <summary>Gets whether OK of Select Custom Arrow Block can be pressed: not while its box is empty.</summary>
        public bool CanKeepUserArrow => (_block ?? string.Empty).Trim().Length > 0;

        /// <summary>
        /// Gets the line under the box of Select Custom Arrow Block: why OK did not take the name typed, or that the drawing
        /// has no block to choose; empty otherwise.
        /// </summary>
        public string UserArrowMessage
        {
            get => _message;
            private set => Set(ref _message, value ?? string.Empty);
        }

        /// <summary>Gets whether the name typed was not found: the box's border and the line under it are then orange.</summary>
        public bool IsUserArrowNotFound
        {
            get => _notFound;
            private set => Set(ref _notFound, value);
        }

        /// <summary>
        /// OK of Select Custom Arrow Block: the block named, letters of either case the same, kept as the arrow by what asked
        /// for it, and the dialog closed.
        /// </summary>
        /// <returns>Whether it was kept: false where the drawing has no block of the name, said in
        /// <see cref="UserArrowMessage"/> ("The drawing has no block TAGX."), the dialog left open.</returns>
        public bool KeepUserArrow()
        {
            string typed = (_block ?? string.Empty).Trim();
            string name = UserArrowBlocks.FirstOrDefault(b =>
                string.Equals(b, typed, StringComparison.OrdinalIgnoreCase)
            );

            if (name == null)
            {
                UserArrowMessage = HasUserArrowBlocks
                    ? CadTexts.Format("ui.user-arrow-chooser.the-drawing-has-no-block", typed)
                    : CadTexts.Get("ui.user-arrow-chooser.no-blocks");
                IsUserArrowNotFound = HasUserArrowBlocks;
                return false;
            }

            Kept = name;

            if (!_chosen.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                _chosen.Add(name);
            }

            _keep?.Invoke(name);
            UserArrowMessage = string.Empty;
            IsUserArrowNotFound = false;
            IsChoosingUserArrow = false;
            return true;
        }

        /// <summary>Cancel, Esc or the close button of Select Custom Arrow Block: the dialog closed, the arrowhead left as it was.</summary>
        public void DropUserArrow()
        {
            UserArrowMessage = string.Empty;
            IsUserArrowNotFound = false;
            IsChoosingUserArrow = false;
        }

        /// <summary>
        /// The names an arrowhead list shows before "User Arrow...": AutoCAD's arrowheads, then each block in use and each block
        /// kept in this dialog that they do not name yet, letters of either case the same.
        /// </summary>
        /// <param name="inUse">The arrowheads in use now, as the variables of the style name them; empty ones are left out.</param>
        internal List<string> ArrowNames(IEnumerable<string> inUse)
        {
            List<string> names = CadArrowheads.Names.ToList();

            foreach (string own in inUse.Concat(_chosen))
            {
                if (!string.IsNullOrEmpty(own) && !names.Contains(own, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(own);
                }
            }

            return names;
        }

        /// <summary>
        /// "User Arrow...": Select Custom Arrow Block asked, the block in use as the arrow chosen, else the one last kept, else
        /// the first block; with no block in the drawing, its box empty and a line saying so.
        /// </summary>
        /// <param name="inUse">The arrowhead in use now, a block of the drawing or not.</param>
        /// <param name="keep">What OK makes of the block named: the arrowhead it asked for.</param>
        internal void Ask(string inUse, Action<string> keep)
        {
            _keep = keep;
            UserArrowBlock =
                UserArrowBlocks.Count == 0 ? string.Empty
                : UserArrowBlocks.Contains(inUse) ? inUse
                : UserArrowBlocks.Contains(Kept) ? Kept
                : UserArrowBlocks[0];
            UserArrowMessage =
                UserArrowBlocks.Count == 0 ? CadTexts.Get("ui.user-arrow-chooser.no-blocks") : string.Empty;
            IsUserArrowNotFound = false;
            IsChoosingUserArrow = true;
        }
    }
}
