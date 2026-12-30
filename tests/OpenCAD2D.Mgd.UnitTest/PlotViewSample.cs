// A routine as public forums write it, converted by the namespaces alone: the window of the current view to the closest
// sheet, and a plot inside the transaction that has drawn. AutoCAD 2021 builds and runs the same source.
using System;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Application;
using PlotType = OpenCAD2D.DatabaseServices.PlotType;

namespace OpenCAD2D.Mgd.UnitTest.PlotViewSample
{
    public class Commands
    {
        // The window of the current view to the closest ISO sheet of DWG To PDF.pc3, fitted and centred.
        [CommandMethod("PLOTVIEW")]
        public void PlotView()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            PromptResult file = ed.GetString("\nPDF file: ");
            if (file.Status != PromptStatus.OK)
                return;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                var layout = (Layout)tr.GetObject(btr.LayoutId, OpenMode.ForRead);
                var settings = new PlotSettings(layout.ModelType);
                settings.CopyFrom(layout);

                ViewTableRecord view = ed.GetCurrentView();
                double width = view.Width;
                double height = view.Height;
                Point2d centre = view.CenterPoint;
                var window = new Extents2d(
                    centre.X - width / 2,
                    centre.Y - height / 2,
                    centre.X + width / 2,
                    centre.Y + height / 2
                );

                PlotSettingsValidator psv = PlotSettingsValidator.Current;
                psv.SetPlotConfigurationName(settings, "DWG To PDF.pc3", null);
                psv.RefreshLists(settings);
                string closest = null;
                double best = double.MaxValue;
                Point2d sheet = new Point2d();
                foreach (string name in psv.GetCanonicalMediaNameList(settings))
                {
                    if (!name.StartsWith("ISO_A"))
                        continue;
                    psv.SetPlotConfigurationName(settings, "DWG To PDF.pc3", name);
                    Point2d size = settings.PlotPaperSize;
                    double miss =
                        Math.Abs(Math.Max(size.X, size.Y) - Math.Max(width, height))
                        + Math.Abs(Math.Min(size.X, size.Y) - Math.Min(width, height));
                    if (miss < best)
                    {
                        best = miss;
                        closest = name;
                        sheet = size;
                    }
                }

                psv.SetPlotConfigurationName(settings, "DWG To PDF.pc3", closest);
                psv.SetPlotWindowArea(settings, window);
                psv.SetPlotType(settings, PlotType.Window);
                psv.SetUseStandardScale(settings, true);
                psv.SetStdScaleType(settings, StdScaleType.ScaleToFit);
                psv.SetPlotCentered(settings, true);
                psv.SetPlotPaperUnits(settings, PlotPaperUnit.Millimeters);
                psv.SetPlotRotation(
                    settings,
                    (width > height) == (sheet.X > sheet.Y) ? PlotRotation.Degrees000 : PlotRotation.Degrees090
                );
                ed.WriteMessage(
                    "\nVIEW " + width + " x " + height + " at " + centre.X + "," + centre.Y + " SHEET " + closest
                );

                var info = new PlotInfo();
                info.Layout = btr.LayoutId;
                info.OverrideSettings = settings;
                var validator = new PlotInfoValidator();
                validator.MediaMatchingPolicy = MatchingPolicy.MatchEnabled;
                validator.Validate(info);
                Plot(doc, info, file.StringResult);
                tr.Commit();
            }
        }

        // The extents plotted inside the transaction that has just drawn a circle and not yet ended.
        [CommandMethod("PLOTOPEN")]
        public void PlotOpen()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Database db = doc.Database;
            PromptResult file = doc.Editor.GetString("\nPDF file: ");
            if (file.Status != PromptStatus.OK)
                return;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var circle = new Circle(new Point3d(100, 50, 0), Vector3d.ZAxis, 30);
                btr.AppendEntity(circle);
                tr.AddNewlyCreatedDBObject(circle, true);
                var layout = (Layout)tr.GetObject(btr.LayoutId, OpenMode.ForRead);
                var settings = new PlotSettings(layout.ModelType);
                settings.CopyFrom(layout);
                PlotSettingsValidator psv = PlotSettingsValidator.Current;
                psv.SetPlotConfigurationName(settings, "DWG To PDF.pc3", "ISO_A4_(210.00_x_297.00_MM)");
                psv.SetPlotType(settings, PlotType.Extents);
                psv.SetUseStandardScale(settings, true);
                psv.SetStdScaleType(settings, StdScaleType.ScaleToFit);
                psv.SetPlotCentered(settings, true);
                var info = new PlotInfo();
                info.Layout = btr.LayoutId;
                info.OverrideSettings = settings;
                new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled }.Validate(info);
                Plot(doc, info, file.StringResult);
                tr.Commit();
            }
        }

        private static void Plot(Document doc, PlotInfo info, string file)
        {
            using (PlotEngine engine = PlotFactory.CreatePublishEngine())
            {
                engine.BeginPlot(null, null);
                engine.BeginDocument(info, doc.Name, null, 1, true, file);
                var page = new PlotPageInfo();
                engine.BeginPage(page, info, true, null);
                engine.BeginGenerateGraphics(null);
                engine.EndGenerateGraphics(null);
                engine.EndPage(null);
                engine.EndDocument(null);
                engine.EndPlot(null);
            }
        }
    }
}
