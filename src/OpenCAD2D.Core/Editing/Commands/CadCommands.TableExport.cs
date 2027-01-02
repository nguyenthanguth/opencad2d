using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>TABLEEXPORT, a table written to a CSV file, as AutoCAD 2021's Export of the table menu runs it.</summary>
    internal static partial class CadCommands
    {
        /// <summary>The type of the file TABLEEXPORT's Export Data dialog lists.</summary>
        private static string CsvFileType => CadTexts.Get("cmd.table-export.comma-delimited-csv");

        internal static void AddTableExportTo(CadCommandRegistry registry) =>
            registry.Add(new CadCommand("TABLEEXPORT", TableExport));

        /// <summary>
        /// TABLEEXPORT: "Select a table:", asked again with "Object selected is not a table." for any other object; then the
        /// file, by the window's Export Data dialog or, with no window or FILEDIA 0, "Enter file name &lt;file&gt;:", and the
        /// table written to it (<see cref="CadTableCsv"/>), ".csv" added to a name with no extension, in the system's ANSI code page
        /// (<see cref="CadCodePages.System"/>; UTF-8 without a mark where the system has none to give), as AutoCAD writes it. Nothing is said when it is written and the drawing is not changed,
        /// so its undo step holds no edit;
        /// a file that cannot be written gives "Can't  open file.", in AutoCAD's own two spaces.
        /// </summary>
        private static IEnumerable<CadPrompt> TableExport(CadCommandContext c)
        {
            DxfTable table = null;

            while (table == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.table-export.select-a-table"));
                string handle = c.Input.Handles?.FirstOrDefault();

                if (handle == null)
                {
                    yield break;
                }

                table = c.Document.FindEntity(handle) as DxfTable;

                if (table == null)
                {
                    c.Write(CadTexts.Get("cmd.table-export.object-selected-is-not-a-table"));
                }
            }

            string offered = ImageFileName(c.Document, ".csv");
            var job = new CadExportJob(
                CadTexts.Get("cmd.table-export.export-data"),
                new[] { CsvFileType },
                CsvFileType,
                offered
            );
            string file;

            if (c.Session.FileDialogs && c.Session.Request("TABLEEXPORT", c.Document, job))
            {
                if (job.FileName == null)
                {
                    yield break;
                }

                file = job.FileName;
            }
            else
            {
                while (true)
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.common.enter-file-name"), offered);
                    string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
                    file = typed.Length > 0 ? typed : offered;

                    bool endsWithSep =
                        file.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                        || file.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal);

                    if (endsWithSep || IsValidOutFilePath(file))
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.invalid-file-name"));
                }
            }

            try
            {
                if (!Path.IsPathRooted(file))
                {
                    file = Path.Combine(Path.GetDirectoryName(offered) ?? string.Empty, file);
                }

                bool endsWithSeparator =
                    file.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    || file.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal);

                if (!endsWithSeparator && !Path.HasExtension(file))
                {
                    file += ".csv";
                }

                CadSettingsFile.ReplacingText(
                    file,
                    CadTableCsv.Of(table),
                    CadCodePages.System() ?? new UTF8Encoding(false)
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Get("cmd.table-export.cant-open-file"));
            }
        }
    }
}
