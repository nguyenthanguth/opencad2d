using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Path = System.IO.Path;
#if AUTOCAD
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using CadException = Autodesk.AutoCAD.Runtime.Exception;
#else
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using AcApp = OpenCAD2D.ApplicationServices.Core.Application;
using CadException = OpenCAD2D.Runtime.Exception;
#endif

namespace DrawingSchedule
{
    /// <summary>
    /// DRAWINGSCHEDULE reads every DWG and DXF of a folder without opening it in the window, counts the blocks inserted
    /// in each model space and writes them into a table of the current drawing.
    /// </summary>
    public sealed class ScheduleCommands
    {
        /// <summary>Asks for the folder and the place of the table.</summary>
        [CommandMethod("DRAWINGSCHEDULE")]
        public void Write()
        {
            Document document = AcApp.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            PromptResult folder = editor.GetString(
                new PromptStringOptions("\nFolder of the drawings: ") { AllowSpaces = true }
            );

            if (folder.Status != PromptStatus.OK)
            {
                return;
            }

            string path = folder.StringResult.Trim().Trim('"');

            if (!Directory.Exists(path))
            {
                editor.WriteMessage("\nThere is no folder " + path + ".");
                return;
            }

            var rows = new List<string[]>();
            int drawings = 0;

            foreach (
                string file in Directory
                    .GetFiles(path)
                    .Where(IsDrawing)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            )
            {
                try
                {
                    foreach (KeyValuePair<string, int> block in Count(file))
                    {
                        rows.Add(
                            new[]
                            {
                                Path.GetFileName(file),
                                block.Key,
                                block.Value.ToString(CultureInfo.InvariantCulture),
                            }
                        );
                    }

                    drawings++;
                }
                catch (CadException e)
                {
                    editor.WriteMessage("\n" + Path.GetFileName(file) + " was not read: " + e.ErrorStatus);
                }
            }

            editor.WriteMessage("\n" + drawings + " drawings read, " + rows.Count + " rows.");

            if (rows.Count == 0)
            {
                return;
            }

            PromptPointResult at = editor.GetPoint("\nTop left corner of the table: ");

            if (at.Status == PromptStatus.OK)
            {
                Table(document.Database, rows, at.Value.TransformBy(editor.CurrentUserCoordinateSystem));
            }
        }

        private static bool IsDrawing(string file)
        {
            string extension = Path.GetExtension(file);
            return string.Equals(extension, ".dwg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".dxf", StringComparison.OrdinalIgnoreCase);
        }

        // The blocks of one drawing's model space, by name in order. Blocks without a name of their own (as a dimension's)
        // are left out.
        private static SortedDictionary<string, int> Count(string file)
        {
            var counts = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            using (var database = new Database(false, true))
            {
                if (string.Equals(Path.GetExtension(file), ".dxf", StringComparison.OrdinalIgnoreCase))
                {
                    database.DxfIn(file, null);
                }
                else
                {
                    database.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, false, null);
                }

                using (Transaction transaction = database.TransactionManager.StartTransaction())
                {
                    var space = (BlockTableRecord)
                        transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(database), OpenMode.ForRead);

                    foreach (ObjectId id in space)
                    {
                        if (
                            transaction.GetObject(id, OpenMode.ForRead) is BlockReference reference
                            && !reference.Name.StartsWith("*", StringComparison.Ordinal)
                        )
                        {
                            counts.TryGetValue(reference.Name, out int had);
                            counts[reference.Name] = had + 1;
                        }
                    }

                    transaction.Commit();
                }
            }

            return counts;
        }

        private static void Table(Database database, List<string[]> rows, Point3d at)
        {
            string[] heads = { "Drawing", "Block", "Count" };
            double[] widths = { 60, 40, 20 };

            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                var table = new Table { TableStyle = database.Tablestyle, Position = at };
                table.SetSize(rows.Count + 2, heads.Length);
                table.SetRowHeight(8);

                for (int column = 0; column < heads.Length; column++)
                {
                    table.Columns[column].Width = widths[column];
                    table.Cells[1, column].TextString = heads[column];
                }

                table.Cells[0, 0].TextString = "Blocks";

                for (int row = 0; row < rows.Count; row++)
                {
                    for (int column = 0; column < heads.Length; column++)
                    {
                        table.Cells[row + 2, column].TextString = rows[row][column];
                    }
                }

                table.GenerateLayout();
                var space = (BlockTableRecord)transaction.GetObject(database.CurrentSpaceId, OpenMode.ForWrite);
                space.AppendEntity(table);
                transaction.AddNewlyCreatedDBObject(table, true);
                transaction.Commit();
            }
        }
    }
}
