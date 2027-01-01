using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD 2021's Move or Copy dialog (U9 M1, board UicLayoutTabMenu): lists all layouts in tab order followed by
    /// <see cref="MoveToEnd"/> and offers a "Create a copy" option to move or copy one or more selected layouts.
    /// </summary>
    public sealed class MoveCopyLayoutViewModel : ObservableObject
    {
        /// <summary>The last list entry, placing the moved or copied layout(s) after the last tab.</summary>
        public static readonly string MoveToEnd = CadTexts.Get("ui.move-copy-layout.move-to-end");

        private string _selectedTarget;
        private bool _createCopy;

        /// <summary>Makes the dialog model over the drawing's layouts in tab order and the layout(s) chosen to act on.</summary>
        /// <param name="allLayouts">All non-Model layout names in current tab order.</param>
        /// <param name="selectedLayouts">The layout name(s) being moved or copied, in tab order.</param>
        /// <exception cref="ArgumentNullException">Thrown when either list is null.</exception>
        public MoveCopyLayoutViewModel(IReadOnlyList<string> allLayouts, IReadOnlyList<string> selectedLayouts)
        {
            if (allLayouts == null)
            {
                throw new ArgumentNullException(nameof(allLayouts));
            }

            if (selectedLayouts == null)
            {
                throw new ArgumentNullException(nameof(selectedLayouts));
            }

            SelectedLayouts = selectedLayouts.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            var targets = new List<string>(allLayouts.Count + 1);
            targets.AddRange(allLayouts.Where(n => !string.IsNullOrWhiteSpace(n)));
            targets.Add(MoveToEnd);
            Targets = targets;

            string initial = SelectedLayouts.FirstOrDefault(s =>
                targets.Any(t => string.Equals(t, s, StringComparison.OrdinalIgnoreCase))
            );
            _selectedTarget = initial ?? targets[0];
        }

        /// <summary>Gets the layout name(s) being moved or copied, in tab order.</summary>
        public IReadOnlyList<string> SelectedLayouts { get; }

        /// <summary>Gets the subtitle shown above the list.</summary>
        public string Subtitle =>
            SelectedLayouts.Count == 1
                ? CadTexts.Format("ui.move-copy-layout.title.move-or-copy-selected-layout", SelectedLayouts[0])
                : CadTexts.Format(
                    "ui.move-copy-layout.title.move-or-copy-selected-layouts",
                    SelectedLayouts.Count.ToString(CultureInfo.InvariantCulture)
                );

        /// <summary>Gets the target list: every layout in tab order, followed by <see cref="MoveToEnd"/>.</summary>
        public IReadOnlyList<string> Targets { get; }

        /// <summary>Gets or sets the chosen entry in <see cref="Targets"/>.</summary>
        public string SelectedTarget
        {
            get => _selectedTarget;
            set
            {
                if (Set(ref _selectedTarget, value))
                {
                    Raise(nameof(BeforeLayout));
                    Raise(nameof(CanOk));
                }
            }
        }

        /// <summary>Gets or sets whether to create copies (<c>Layout1 (2)</c>, etc.) instead of moving the selected layout(s).</summary>
        public bool CreateCopy
        {
            get => _createCopy;
            set => Set(ref _createCopy, value);
        }

        /// <summary>Gets the layout name to insert before, or null when <see cref="MoveToEnd"/> is selected.</summary>
        public string BeforeLayout =>
            string.Equals(_selectedTarget, MoveToEnd, StringComparison.Ordinal) ? null : _selectedTarget;

        /// <summary>Gets whether OK is enabled.</summary>
        public bool CanOk => SelectedLayouts.Count > 0 && !string.IsNullOrEmpty(_selectedTarget);
    }
}
