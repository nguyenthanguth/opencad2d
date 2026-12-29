// Two plot routines as tools written for AutoCAD have them, one layout to a PDF and every layout to one, as the converter
// writes them over: only the namespaces differ from what AutoCAD 2021 builds and runs.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Application;

namespace OpenCAD2D.Mgd.UnitTest.PlotSamples
{
    public class PlotRoutines
    {
        // The current layout to a PDF beside the drawing, fitted to ISO A4.
        [CommandMethod("PLOTONE")]
        public void PlotOne()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting)
            {
                ed.WriteMessage("\nAnother plot is in progress.");
                return;
            }

            PromptResult file = ed.GetString("\nPDF file: ");
            if (file.Status != PromptStatus.OK)
                return;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                var layout = (Layout)tr.GetObject(btr.LayoutId, OpenMode.ForRead);
                var settings = new PlotSettings(layout.ModelType);
                settings.CopyFrom(layout);
                PlotSettingsValidator psv = PlotSettingsValidator.Current;
                psv.SetPlotType(settings, OpenCAD2D.DatabaseServices.PlotType.Extents);
                psv.SetUseStandardScale(settings, true);
                psv.SetStdScaleType(settings, StdScaleType.ScaleToFit);
                psv.SetPlotCentered(settings, true);
                psv.SetPlotConfigurationName(settings, "DWG To PDF.pc3", "ISO_A4_(210.00_x_297.00_MM)");

                var info = new PlotInfo();
                info.Layout = btr.LayoutId;
                info.OverrideSettings = settings;
                var validator = new PlotInfoValidator();
                validator.MediaMatchingPolicy = MatchingPolicy.MatchEnabled;
                validator.Validate(info);

                using (PlotEngine engine = PlotFactory.CreatePublishEngine())
                {
                    engine.BeginPlot(null, null);
                    engine.BeginDocument(info, doc.Name, null, 1, true, file.StringResult);
                    var page = new PlotPageInfo();
                    engine.BeginPage(page, info, true, null);
                    engine.BeginGenerateGraphics(null);
                    engine.EndGenerateGraphics(null);
                    engine.EndPage(null);
                    engine.EndDocument(null);
                    engine.EndPlot(null);
                }

                tr.Commit();
            }

            ed.WriteMessage("\nPlotted.");
        }

        // Every paper layout into one PDF of a page each, with the progress dialog.
        [CommandMethod("PLOTALL")]
        public void PlotAll()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            PromptResult file = ed.GetString("\nPDF file: ");
            if (file.Status != PromptStatus.OK || PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting)
                return;

            string was = LayoutManager.Current.CurrentLayout;
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var dictionary = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
                var layouts = new List<Layout>();
                foreach (DBDictionaryEntry entry in dictionary)
                {
                    var layout = (Layout)tr.GetObject(entry.Value, OpenMode.ForRead);
                    if (!layout.ModelType)
                        layouts.Add(layout);
                }

                layouts = layouts.OrderBy(l => l.TabOrder).ToList();
                var validator = new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled };

                using (var progress = new PlotProgressDialog(false, layouts.Count, true))
                using (PlotEngine engine = PlotFactory.CreatePublishEngine())
                {
                    progress.set_PlotMsgString(PlotMessageIndex.DialogTitle, "Plotting every layout");
                    progress.set_PlotMsgString(PlotMessageIndex.CancelJobButtonMessage, "Cancel Job");
                    progress.set_PlotMsgString(PlotMessageIndex.CancelSheetButtonMessage, "Cancel Sheet");
                    progress.LowerPlotProgressRange = 0;
                    progress.UpperPlotProgressRange = 100;
                    progress.PlotProgressPos = 0;
                    progress.OnBeginPlot();
                    progress.IsVisible = true;
                    engine.BeginPlot(progress, null);

                    int sheet = 0;
                    foreach (Layout layout in layouts)
                    {
                        LayoutManager.Current.CurrentLayout = layout.LayoutName;
                        var info = new PlotInfo { Layout = layout.ObjectId };
                        var settings = new PlotSettings(layout.ModelType);
                        settings.CopyFrom(layout);
                        PlotSettingsValidator psv = PlotSettingsValidator.Current;
                        psv.SetPlotConfigurationName(settings, "DWG To PDF.pc3", "ISO_A3_(420.00_x_297.00_MM)");
                        psv.SetPlotType(settings, OpenCAD2D.DatabaseServices.PlotType.Layout);
                        psv.SetUseStandardScale(settings, true);
                        psv.SetStdScaleType(settings, StdScaleType.StdScale1To1);
                        info.OverrideSettings = settings;
                        validator.Validate(info);

                        if (sheet == 0)
                            engine.BeginDocument(info, doc.Name, null, 1, true, file.StringResult);

                        progress.set_PlotMsgString(PlotMessageIndex.SheetName, layout.LayoutName);
                        progress.OnBeginSheet();
                        var page = new PlotPageInfo();
                        engine.BeginPage(page, info, sheet == layouts.Count - 1, null);
                        engine.BeginGenerateGraphics(null);
                        engine.EndGenerateGraphics(null);
                        engine.EndPage(null);
                        progress.OnEndSheet();
                        sheet++;
                        progress.PlotProgressPos = 100 * sheet / layouts.Count;
                        if (progress.IsPlotCancelled)
                            break;
                    }

                    engine.EndDocument(null);
                    progress.OnEndPlot();
                    engine.EndPlot(null);
                    ed.WriteMessage("\nPlotted " + sheet + " sheet(s).");
                }

                tr.Commit();
            }

            LayoutManager.Current.CurrentLayout = was;
        }
    }
}
