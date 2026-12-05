using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The shared body of the modeless Layer Properties Manager palette, hosted by either the floating
    /// <see cref="LayerManagerWindow"/> or the docked slot in <see cref="CadWorkspace"/>: current-layer header and search,
    /// running-command strip, toolbar, collapsible filter tree, sortable layer table, and summary footer.
    /// </summary>
    public partial class LayerManagerPanel : UserControl
    {
        // Windows' double-click time by default: a second click on a name later than this opens its cell.
        private const int DoubleClickMilliseconds = 500;

        /// <summary>The layers dragged from the list onto a group filter: the names, as a string array.</summary>
        internal const string LayerNamesFormat = "OpenCAD2D.LayerNames";

        private LayerRowViewModel _clicked;
        private int _clickedAt;
        private bool _committing;
        private Point _dragFrom;

        /// <summary>Makes the Layer Properties Manager panel body.</summary>
        public LayerManagerPanel()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        /// <summary>Raised when Esc is pressed inside the panel outside an inline rename, so the host returns focus to the canvas.</summary>
        public event EventHandler EscapeRequested;

        /// <summary>Gets the current <see cref="LayerManagerViewModel"/> from <see cref="FrameworkElement.DataContext"/>.</summary>
        public LayerManagerViewModel Model => DataContext as LayerManagerViewModel;

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is LayerManagerViewModel model)
            {
                WireDialogs(model);
            }
        }

        /// <summary>Hooks Select Color, Select Linetype, Layer Filter Properties and refusal messages on the model using the enclosing window as owner.</summary>
        internal void WireDialogs(LayerManagerViewModel model)
        {
            if (model == null)
            {
                return;
            }

            model.PickColor = PickColorDialog;
            model.PickLinetype = PickLinetypeDialog;
            model.EditFilter = EditFilterDialog;
            model.ShowMessage = ShowDialogMessage;
        }

        /// <summary>Releases any dialog delegates on <paramref name="model"/> that still point at this panel, so a closed floating palette is neither leaked nor used as a dialog owner.</summary>
        internal void UnwireDialogs(LayerManagerViewModel model)
        {
            if (model == null)
            {
                return;
            }

            if (ReferenceEquals(model.PickColor?.Target, this))
            {
                model.PickColor = null;
            }

            if (ReferenceEquals(model.PickLinetype?.Target, this))
            {
                model.PickLinetype = null;
            }

            if (ReferenceEquals(model.EditFilter?.Target, this))
            {
                model.EditFilter = null;
            }

            if (ReferenceEquals(model.ShowMessage?.Target, this))
            {
                model.ShowMessage = null;
            }
        }

        private bool PickColorDialog(SelectColorViewModel dialog) =>
            SelectColorWindow.Pick(Window.GetWindow(this), dialog);

        private bool PickLinetypeDialog(SelectLinetypeViewModel dialog) =>
            SelectLinetypeWindow.Pick(Window.GetWindow(this), dialog);

        private bool EditFilterDialog(LayerFilterEditViewModel dialog) =>
            LayerFilterPropertiesWindow.Ask(Window.GetWindow(this), dialog);

        private void ShowDialogMessage(string message)
        {
            Window owner = Window.GetWindow(this);

            if (message == CadQuestionTexts.RenameRefused)
            {
                CadQuestionWindow.ShowMessage(
                    owner,
                    CadQuestionTexts.RenameRefusedTitle,
                    message,
                    CadQuestionTexts.RenameRefusedDetail
                );
            }
            else
            {
                CadQuestionWindow.ShowMessage(owner, message);
            }
        }

        /// <summary>Handles Alt+N, Alt+D, Alt+C, and Esc (returning focus to the canvas without closing the palette, D-A8).</summary>
        private void OnPanelPreviewKeyDown(object sender, KeyEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (model == null)
            {
                return;
            }

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            ModifierKeys modifiers = Keyboard.Modifiers;

            if (key == Key.Escape && modifiers == ModifierKeys.None)
            {
                if (e.OriginalSource is TextBox)
                {
                    return;
                }

                EscapeRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }

            if (modifiers == ModifierKeys.Alt && model.IsEditable)
            {
                if (key == Key.N)
                {
                    model.NewLayer();
                    e.Handled = true;
                }
                else if (key == Key.D)
                {
                    model.Delete();
                    e.Handled = true;
                }
                else if (key == Key.C)
                {
                    model.SetCurrent();
                    e.Handled = true;
                }
            }
        }

        /// <summary>F2 and Delete on the layer table.</summary>
        private void OnTableKey(object sender, KeyEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (model == null || !model.IsEditable || e.OriginalSource is TextBox)
            {
                return;
            }

            if (e.Key == Key.F2)
            {
                model.BeginRename();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete)
            {
                model.Delete();
                e.Handled = true;
            }
        }

        /// <summary>A click on a column header sorts by that column (stays live while a command runs, D-A5).</summary>
        private void OnSortHeaderClick(object sender, MouseButtonEventArgs e)
        {
            if (Model != null && sender is FrameworkElement header && header.Tag is string column)
            {
                Model.SortBy(column);
                e.Handled = true;
            }
        }

        /// <summary>
        /// A click on a name: a double click opens its cell, and so does a second click on the chosen row's name that comes
        /// after the double-click time, as Windows lists rename.
        /// </summary>
        private void OnNameDown(object sender, MouseButtonEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (
                model == null
                || !model.IsEditable
                || !(((FrameworkElement)sender).DataContext is LayerRowViewModel row)
            )
            {
                return;
            }

            if (e.ClickCount == 2)
            {
                model.BeginRename(row);
                e.Handled = true;
                return;
            }

            _dragFrom = e.GetPosition(null);
            int now = Environment.TickCount;
            bool slowSecond =
                row == _clicked && row == model.SelectedRow && unchecked(now - _clickedAt) > DoubleClickMilliseconds;
            _clicked = row;
            _clickedAt = now;

            if (slowSecond)
            {
                model.BeginRename(row);
                e.Handled = true;
            }
        }

        /// <summary>The name cell opened: the box takes the keys, the whole name chosen.</summary>
        private void OnNameBoxShown(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is TextBox box && box.IsVisible)
            {
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        box.Focus();
                        box.SelectAll();
                    }),
                    System.Windows.Threading.DispatcherPriority.Input
                );
            }
        }

        /// <summary>Enter keeps the name typed, Esc the old one.</summary>
        private void OnNameBoxKey(object sender, KeyEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (model == null || !(((FrameworkElement)sender).DataContext is LayerRowViewModel row))
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                Commit(row, (TextBox)sender);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                model.CancelRename(row);
                e.Handled = true;
            }
        }

        /// <summary>A click elsewhere keeps the name typed, as Enter does.</summary>
        private void OnNameBoxLeft(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is LayerRowViewModel row && row.IsRenaming && !_committing)
            {
                Commit(row, (TextBox)sender);
            }
        }

        /// <summary>The rename made; refused, the message shown and the cell open again with the name typed chosen.</summary>
        private void Commit(LayerRowViewModel row, TextBox box)
        {
            LayerManagerViewModel model = Model;

            if (model == null)
            {
                return;
            }

            _committing = true;

            try
            {
                if (!model.CommitRename(row) && row.IsRenaming)
                {
                    box.Focus();
                    box.SelectAll();
                }
            }
            finally
            {
                _committing = false;
            }
        }

        /// <summary>The grip of the Name head dragged: the column is as much wider or narrower as the mouse moved.</summary>
        private void OnNameResize(object sender, DragDeltaEventArgs e)
        {
            if (Model != null)
            {
                Model.NameWidth += e.HorizontalChange;
            }
        }

        /// <summary>A layer's name dragged: the layers chosen, or the layer alone where it is not among them, go onto a group filter of the tree.</summary>
        private void OnNameMove(object sender, MouseEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (
                model == null
                || !model.IsEditable
                || e.LeftButton != MouseButtonState.Pressed
                || !(((FrameworkElement)sender).DataContext is LayerRowViewModel row)
                || (
                    Math.Abs(e.GetPosition(null).X - _dragFrom.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(e.GetPosition(null).Y - _dragFrom.Y) < SystemParameters.MinimumVerticalDragDistance
                )
            )
            {
                return;
            }

            List<string> names = row.IsChosen ? model.ChosenNames() : new List<string> { row.Name };
            DragDrop.DoDragDrop(
                (DependencyObject)sender,
                new DataObject(LayerNamesFormat, names.ToArray()),
                DragDropEffects.Copy
            );
        }

        /// <summary>A layer dragged over a node of the filter tree: allowed over a group filter.</summary>
        private void OnFilterDragOver(object sender, DragEventArgs e)
        {
            bool editable = Model?.IsEditable == true;
            bool group = ((FrameworkElement)sender).DataContext is LayerFilterNodeViewModel node && node.IsGroup;
            e.Effects =
                editable && group && e.Data.GetDataPresent(LayerNamesFormat)
                    ? DragDropEffects.Copy
                    : DragDropEffects.None;
            e.Handled = true;
        }

        /// <summary>Layers dropped on a node of the filter tree: added to it where it is a group filter.</summary>
        private void OnFilterDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;

            if (
                Model != null
                && Model.IsEditable
                && ((FrameworkElement)sender).DataContext is LayerFilterNodeViewModel node
                && e.Data.GetData(LayerNamesFormat) is string[] names
            )
            {
                Model.AddLayersToGroup(node, names);
            }
        }

        /// <summary>A node chosen in the tree: its layers are listed.</summary>
        private void OnFilterSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (Model != null && e.NewValue is LayerFilterNodeViewModel node)
            {
                Model.SelectedFilter = node;
            }
        }

        /// <summary>F2 and Delete on the filter tree.</summary>
        private void OnFilterKey(object sender, KeyEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (model == null || !model.IsEditable || e.OriginalSource is TextBox)
            {
                return;
            }

            if (e.Key == Key.F2)
            {
                model.BeginRenameFilter(model.SelectedFilter);
                e.Handled = true;
            }
            else if (e.Key == Key.Delete)
            {
                model.DeleteFilter(model.SelectedFilter);
                e.Handled = true;
            }
        }

        /// <summary>A double click on the name of a filter of the drawing opens it for a new name.</summary>
        private void OnFilterNameDown(object sender, MouseButtonEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (
                model != null
                && model.IsEditable
                && e.ClickCount == 2
                && ((FrameworkElement)sender).DataContext is LayerFilterNodeViewModel node
            )
            {
                if (node.Kind == LayerFilterNodeKind.Property)
                {
                    model.ChangeFilter(node);
                }
                else
                {
                    model.BeginRenameFilter(node);
                }

                e.Handled = true;
            }
        }

        /// <summary>Enter keeps the name typed in the tree, Esc the old one.</summary>
        private void OnFilterNameBoxKey(object sender, KeyEventArgs e)
        {
            LayerManagerViewModel model = Model;

            if (model == null || !(((FrameworkElement)sender).DataContext is LayerFilterNodeViewModel node))
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                CommitFilterName(node, (TextBox)sender);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                model.CancelRenameFilter(node);
                e.Handled = true;
            }
        }

        /// <summary>A click elsewhere keeps the name typed in the tree, as Enter does.</summary>
        private void OnFilterNameBoxLeft(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (
                ((FrameworkElement)sender).DataContext is LayerFilterNodeViewModel node
                && node.IsRenaming
                && !_committing
            )
            {
                CommitFilterName(node, (TextBox)sender);
            }
        }

        private void CommitFilterName(LayerFilterNodeViewModel node, TextBox box)
        {
            LayerManagerViewModel model = Model;

            if (model == null)
            {
                return;
            }

            _committing = true;

            try
            {
                if (!model.CommitRenameFilter(node) && node.IsRenaming)
                {
                    box.Focus();
                    box.SelectAll();
                }
            }
            finally
            {
                _committing = false;
            }
        }

        /// <summary>A layer chosen in the right-click item Add to Group Filter: the layers chosen go into that group.</summary>
        private void OnAddToGroupFilter(object sender, RoutedEventArgs e)
        {
            if (Model != null && ((FrameworkElement)sender).DataContext is LayerFilterNodeViewModel node)
            {
                Model.AddLayersToGroup(node, Model.ChosenNames());
            }
        }

        /// <summary>A value chosen from the list of a cell that can be typed in: set at once, not when the cell is left.</summary>
        private void OnCellDropDownClosed(object sender, EventArgs e) =>
            ((ComboBox)sender).GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();

        /// <summary>Enter in a cell that is typed in: its value set, as leaving the cell sets it.</summary>
        private void OnCellKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
            {
                return;
            }

            DependencyProperty property = sender is ComboBox ? ComboBox.TextProperty : TextBox.TextProperty;
            ((FrameworkElement)sender).GetBindingExpression(property)?.UpdateSource();
            e.Handled = true;
        }
    }
}
