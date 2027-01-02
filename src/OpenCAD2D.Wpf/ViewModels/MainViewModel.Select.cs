using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Quick Select dialog of QSELECT and the Find and Replace dialog of FIND, each shown through a function the workspace
    /// sets, so that a test drives them with none; with none, each command says the window shows it.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>Gets or sets how the workspace shows Quick Select: true when OK was pressed, the dialog then applied.</summary>
        public Func<QuickSelectViewModel, bool> ShowQuickSelect { get; set; }

        /// <summary>Gets or sets how the workspace shows Find and Replace, which works until it is closed.</summary>
        public Action<FindReplaceViewModel> ShowFindReplace { get; set; }

        /// <summary>
        /// Zooms the view to objects, as Find and Replace's Zoom: the space they are in shown, as a click on its tab shows it
        /// (one undo step, none where it is shown already), and the view on the box of what they draw, with a margin. Objects of
        /// model space worked in through a viewport of a layout are zoomed to in the viewport, the layout staying, as AutoCAD's
        /// Find does there.
        /// </summary>
        /// <param name="handles">The handles; those the document has no entity of are passed over.</param>
        public void ZoomToObjects(IReadOnlyList<string> handles)
        {
            if (_current == null || handles == null)
            {
                return;
            }

            CadDocument document = _current.Document;
            CadSpace space = handles.Select(document.FindSpace).FirstOrDefault(s => s != null);

            if (space == null)
            {
                return;
            }

            bool through = document.ActiveViewport != null && space == document.WorkingSpace;

            if (!through)
            {
                // The switch is an undo step, as a click on the tab is.
                SelectSpace(space);

                if (space != document.CurrentSpace)
                {
                    return;
                }
            }

            PickIndex index = document.GetPickIndex(space);
            DisplayBox box = DisplayBox.Empty;

            foreach (string handle in handles)
            {
                foreach (int i in index.IndicesOf(handle))
                {
                    box = box.Union(index.List.Items[i].Bounds);
                }
            }

            if (box.IsEmpty)
            {
                return;
            }

            double margin = Math.Max(Math.Max(box.Width, box.Height) * 0.5, 1.0);
            box = box.Inflate(margin);

            if (through)
            {
                // ZOOM Window's own code: the viewport's view, or the paper's where the viewport is locked.
                _current.Session.Editor.ZoomWindow(
                    new GeoPoint2(box.MinX, box.MinY),
                    new GeoPoint2(box.MaxX, box.MaxY)
                );
            }
            else
            {
                ViewState state = _current.ViewOf(space, _canvasWidth, _canvasHeight);
                state.View.ZoomTo(box);
                state.FitPending = false;
                NotifyViewChangedByUser();
            }

            Revision++;
            RefreshViewGroup();
        }

        /// <summary>
        /// QSELECT's request: the dialog shown where the workspace shows it, OK selecting; Select objects answered "Select
        /// objects", so that the command asks them and shows the dialog again.
        /// </summary>
        private void OnQuickSelectRequested(CadUiRequestEventArgs e)
        {
            CadDocument document = e.Document ?? _current?.Document;

            if (document == null || ShowQuickSelect == null)
            {
                return;
            }

            var dialog = new QuickSelectViewModel(document, _current?.Session);

            if (ShowQuickSelect(dialog))
            {
                dialog.Apply();
            }
            else if (dialog.IsSelectingObjects)
            {
                e.Answer = CadTexts.Get("ui.main.select-objects");
            }

            e.Handled = true;
        }

        /// <summary>FIND's request: the dialog shown where the workspace shows it.</summary>
        private void OnFindRequested(CadUiRequestEventArgs e)
        {
            CadDocument document = e.Document ?? _current?.Document;

            if (document == null || ShowFindReplace == null)
            {
                return;
            }

            var dialog = new FindReplaceViewModel(
                document,
                _current?.Session,
                e.Payload as IReadOnlyList<string>,
                ZoomToObjects
            );

            // The Find Text box of Annotate › Text opens it with the words typed there.
            if (FindWhatNext != null)
            {
                dialog.FindWhat = FindWhatNext;
            }

            document.InDialog(() => ShowFindReplace(dialog));
            e.Handled = true;
        }
    }
}
