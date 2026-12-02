using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The dialogs left by earlier rounds in the workspace: Multiline Style, Multiline Edit Tools, Plot Stamp, Image Adjust,
    /// Attribute Extraction, Xbind, Insert Object, the Drawing Recovery Manager, Annotation Object Scale, Insert Layout(s),
    /// Template Options, and EXPORTPDF's Save As PDF, Page Setup Override and Export to PDF Options.
    /// </summary>
    public partial class CadWorkspace
    {
        /// <summary>Gives the view model the windows of the dialogs left by earlier rounds.</summary>
        private void AttachDialogsFive()
        {
            MainViewModel model = _model;
            model.ShowMlineStyle = dialog => MlineStyleWindow.Show(Window.GetWindow(this), dialog);
            model.ShowMlineEditTools = dialog => MlineEditToolsWindow.Show(Window.GetWindow(this), dialog);
            model.ShowPlotStamp = dialog => PlotStampWindow.Show(Window.GetWindow(this), dialog);
            model.ShowImageAdjust = dialog => ImageAdjustWindow.Show(Window.GetWindow(this), dialog);
            model.ShowAttributeExtraction = dialog => AttributeExtractionWindow.Show(Window.GetWindow(this), dialog);
            model.ShowXbind = dialog => XbindWindow.Show(Window.GetWindow(this), dialog);
            model.ShowInsertObject = dialog => InsertObjectWindow.Show(Window.GetWindow(this), dialog);
            model.ShowDrawingRecovery = palette => DrawingRecoveryWindow.Show(Window.GetWindow(this), palette);
            model.ShowSystemVariables = dialog => SystemVariablesWindow.Show(Window.GetWindow(this), dialog);
            model.ShowObjectScale = dialog => ObjectScaleWindow.Show(Window.GetWindow(this), dialog);
            model.ShowReferenceEdit = dialog => ReferenceEditWindow.Show(Window.GetWindow(this), dialog);
            model.ShowInsertLayout = dialog => InsertLayoutWindow.Show(Window.GetWindow(this), dialog);
            model.ShowTemplateOptions = dialog => TemplateOptionsWindow.Show(Window.GetWindow(this), dialog);
            model.ShowSelectTemplate = dialog => SelectTemplateWindow.Show(Window.GetWindow(this), dialog);
            model.ShowSaveAsPdf = dialog => SaveAsPdfWindow.Show(Window.GetWindow(this), dialog);
            model.ShowPageSetupOverride = dialog => PageSetupOverrideWindow.Show(Window.GetWindow(this), dialog);
            model.ShowExportPdfOptions = dialog => ExportPdfOptionsWindow.Show(Window.GetWindow(this), dialog);
            model.OpenInViewer = OpenInViewer;
            model.ShowPublish = dialog => PublishWindow.Show(Window.GetWindow(this), dialog);
            model.ShowSheetSetPublishOptions = dialog =>
                SheetSetPublishOptionsWindow.Show(Window.GetWindow(this), dialog);
            model.AskSheetSetPublishFile = path =>
                SheetSetPublishOptionsWindow.AskPdfFile(Window.GetWindow(this), path);
            model.RunSheetSetPublish = (list, printers) =>
                SheetSetPublishProgressWindow.Run(Window.GetWindow(this), list, printers, model);
            model.ShowTransmittal = dialog => TransmittalWindow.Show(Window.GetWindow(this), dialog);
        }

        /// <summary>EXPORTPDF's Open in viewer when done: the PDF opened by the program Windows gives its type; a failure is logged.</summary>
        private static void OpenInViewer(string file)
        {
            try
            {
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            }
            catch (Exception exception)
                when (exception is Win32Exception
                    || exception is InvalidOperationException
                    || exception is FileNotFoundException
                )
            {
                GeometryHelperLog.Warn("CadWorkspace: " + file + " was not opened in a viewer.", exception);
            }
        }
    }
}
