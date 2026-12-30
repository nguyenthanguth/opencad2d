// Every layout of a folder's drawings into one PDF, as a tool written for AutoCAD has it, the namespaces changed; the
// same source built for AutoCAD 2021 publishes pages of the same count, order and sizes (PublishingWindowTests).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Publishing;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Application;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest.PublishSample
{
    public class Commands
    {
        [CommandMethod("PUBLISHFOLDER", CommandFlags.Session)]
        public void PublishFolder()
        {
            Editor ed = Application.DocumentManager.MdiActiveDocument.Editor;
            PromptResult asked = ed.GetString(new PromptStringOptions("\nFolder of drawings: ") { AllowSpaces = true });

            if (asked.Status != PromptStatus.OK)
                return;

            string folder = asked.StringResult;
            var entries = new DsdEntryCollection();

            foreach (
                string file in Directory.GetFiles(folder, "*.dwg").OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            )
            {
                using (var side = new Database(false, true))
                {
                    side.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, true, null);

                    using (Transaction tr = side.TransactionManager.StartTransaction())
                    {
                        var layouts = (DBDictionary)tr.GetObject(side.LayoutDictionaryId, OpenMode.ForRead);
                        var sheets = new List<Layout>();

                        foreach (DBDictionaryEntry each in layouts)
                        {
                            var layout = (Layout)tr.GetObject(each.Value, OpenMode.ForRead);

                            if (!layout.ModelType)
                                sheets.Add(layout);
                        }

                        foreach (Layout layout in sheets.OrderBy(l => l.TabOrder))
                        {
                            entries.Add(
                                new DsdEntry
                                {
                                    DwgName = file,
                                    Layout = layout.LayoutName,
                                    Title = Path.GetFileNameWithoutExtension(file) + "-" + layout.LayoutName,
                                }
                            );
                        }

                        tr.Commit();
                    }
                }
            }

            var data = new DsdData
            {
                SheetType = SheetType.MultiPdf,
                ProjectPath = folder,
                DestinationName = Path.Combine(folder, "all.pdf"),
                NoOfCopies = 1,
            };
            data.SetDsdEntryCollection(entries);

            // Without this the publisher asks for the file's name.
            string list = Path.Combine(folder, "all.dsd");
            data.WriteDsd(list);
            File.WriteAllText(list, File.ReadAllText(list).Replace("PromptForDwfName=TRUE", "PromptForDwfName=FALSE"));
            data.ReadDsd(list);

            object background = Application.GetSystemVariable("BACKGROUNDPLOT");
            Application.SetSystemVariable("BACKGROUNDPLOT", (short)0);

            try
            {
                PlotConfig config = PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3");
                Application.Publisher.PublishExecute(data, config);
                ed.WriteMessage("\nPublished " + entries.Count + " sheets.");
            }
            finally
            {
                Application.SetSystemVariable("BACKGROUNDPLOT", background);
            }
        }
    }
}
