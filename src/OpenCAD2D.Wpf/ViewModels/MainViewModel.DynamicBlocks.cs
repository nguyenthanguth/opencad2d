using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Dynamic blocks in use, as AutoCAD 2021 drives them: a flip grip clicked flips the block, a visibility or lookup grip
    /// clicked shows its list at the grip, the current value ticked; the right-click menu of a selection holding a dynamic
    /// block offers Reset Block (RESETBLOCK); a row of the Custom group of Properties is set by the property's name.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// A custom grip of a dynamic block reference clicked, or the arrow of a clip boundary, as the canvas reports it: the arrow turns the clip inside out at once, a flip grip flips the block at once,
        /// one undo step, and gives no list; a visibility or a lookup grip gives its list, a row of each value allowed in the
        /// parameter's order, the value shown ticked, a row chosen setting it.
        /// </summary>
        /// <param name="handle">The handle of the block reference.</param>
        /// <param name="gripIndex">The index of the grip, as <see cref="CadGrips.Of"/> gives it.</param>
        /// <returns>The rows of the list; null for a flip grip, a grip of another kind, or no drawing.</returns>
        public IReadOnlyList<CadMenuItemViewModel> ClickCustomGrip(string handle, int gripIndex)
        {
            if (_current == null || _current.Session.IsRunning)
            {
                return null;
            }

            CadDocument document = _current.Document;

            // The arrow of a clip boundary turns the clip inside out at once, one undo step.
            DxfEntity clipped = document.FindEntity(handle);

            if (clipped is DxfBlockReference || clipped is DxfRasterImage || clipped is DxfPdfUnderlay)
            {
                IReadOnlyList<CadGrip> grips = CadGrips.Shown(document, clipped);

                if (gripIndex >= 0 && gripIndex < grips.Count && grips[gripIndex].Kind == CadGripKind.ClipFlip)
                {
                    CadEditResult turned = CadGrips.ClickClipFlip(document, handle, gripIndex);

                    if (!turned.Succeeded)
                    {
                        Say(turned.Message);
                    }

                    return null;
                }
            }

            IReadOnlyList<string> values = CadDynamicBlocks.ValuesOf(document, handle, gripIndex, out _, out int shown);

            if (values.Count == 0)
            {
                CadEditResult result = CadDynamicBlocks.Click(document, handle, gripIndex);

                if (!result.Succeeded)
                {
                    Say(result.Message);
                }

                return null;
            }

            var rows = new List<CadMenuItemViewModel>();

            for (int i = 0; i < values.Count; i++)
            {
                // By its place: two rows of a block properties table may read alike.
                int place = i;
                rows.Add(
                    new CadMenuItemViewModel(
                        values[i],
                        () =>
                        {
                            CadEditResult result = CadDynamicBlocks.ChooseAt(document, handle, gripIndex, place);

                            if (!result.Succeeded)
                            {
                                Say(result.Message);
                            }
                        },
                        isChecked: place == shown
                    )
                );
            }

            return rows;
        }

        /// <summary>
        /// The right-click menu of the drawing shown while no command runs: the menu of the cells of a table where cells are
        /// selected (<see cref="TableCellViewModel.Menu"/>); else Reset Block, R its access key as AutoCAD's, which runs RESETBLOCK on the selection, where it
        /// holds a dynamic block reference, and Table Indicator Color where it holds a table; null where it holds neither.
        /// </summary>
        /// <returns>The items; null for no menu.</returns>
        public IReadOnlyList<CadMenuItemViewModel> ShortcutMenu()
        {
            if (_current == null || _current.Session.IsRunning)
            {
                return null;
            }

            if (_tableCell != null)
            {
                return _tableCell.Menu();
            }

            CadDocument document = _current.Document;
            bool dynamic = document.Selection.Handles.Any(h =>
                document.FindEntity(h) is DxfBlockReference insert && IsDynamic(insert)
            );
            var items = new List<CadMenuItemViewModel>();

            if (dynamic)
            {
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.main.reset-block"),
                        () => StartCommand("RESETBLOCK"),
                        toolTip: CadTexts.Get("ui.main.resets-the-selected-dynamic-block-references"),
                        accessKey: 'R'
                    )
                );
            }

            if (TableSelected())
            {
                items.Add(
                    new CadMenuItemViewModel(CadTexts.Get("ui.main.table-indicator-color"), PickTableIndicatorColor)
                );
            }

            return items.Count == 0 ? null : items;
        }

        /// <summary>Whether a block reference places a dynamic block; false where that cannot be read.</summary>
        private static bool IsDynamic(DxfBlockReference insert)
        {
            try
            {
                return insert.IsDynamicBlock;
            }
            catch (System.Exception exception)
                when (exception is System.NotSupportedException
                    || exception is System.InvalidOperationException
                    || exception is System.FormatException
                )
            {
                return false;
            }
        }

        /// <summary>A row of the Custom group typed or chosen: the dynamic property of its name set on the selection.</summary>
        private bool CommitCustomProperty(IReadOnlyCollection<string> handles, string name, string text)
        {
            if (_current == null)
            {
                return false;
            }

            CadEditResult result = CadDynamicBlocks.SetTypedProperty(_current.Document, handles, name, text);

            if (!result.Succeeded)
            {
                Say(result.Message);
            }

            return result.Succeeded;
        }
    }
}
