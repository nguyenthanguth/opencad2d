using System.Windows;

namespace OpenCAD2D.Wpf
{
    /// <summary>The Plot Styles folder dialog of STYLESMANAGER, with the Plot Style Table Editor and Add Plot Style Table it opens.</summary>
    public partial class CadWorkspace
    {
        /// <summary>Gives the view model the windows of plot style tables.</summary>
        private void AttachPlotStyles()
        {
            _model.ShowSelectPlotStyle = dialog => PlotStyleSelectWindow.Show(Window.GetWindow(this), dialog);
            _model.ShowPlotStyles = dialog =>
            {
                Window owner = Window.GetWindow(this);
                dialog.ShowEditor = editor => PlotStyleEditorWindow.Show(owner, editor);
                dialog.ShowNew = made => PlotStyleNewWindow.Show(owner, made);
                return PlotStylesWindow.Show(owner, dialog);
            };
        }
    }
}
