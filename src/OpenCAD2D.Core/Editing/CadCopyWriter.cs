using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// Writes a plain copy of a drawing as a DXF or a DWG and leaves the drawing as it is, for the MCP server's <c>save_as</c> and the
    /// Remote request that does the same in the app: a copy as DXFOUT writes it, with no save event, no fields worked out for a save
    /// and no .bak. SAVE to another name is a save in those respects and uses <see cref="CadDocument.SaveCopyAsSave"/> instead.
    /// </summary>
    internal static class CadCopyWriter
    {
        /// <summary>
        /// Writes the copy: a DXF straight from the document, a DWG from a document of its own made from the DXF of it, because the
        /// writer of a DWG saves a document and makes it the file the document is known by.
        /// </summary>
        /// <param name="document">The drawing; it is read and never changed, and its own file, name and changes not saved stay as they are.</param>
        /// <param name="full">The full path of the file.</param>
        /// <param name="kind"><c>dxf</c> or <c>dwg</c>.</param>
        /// <param name="code">The version as <c>AC1032</c>; null for the drawing's own (a DXF) or the writer's default (a DWG).</param>
        /// <returns>What the file could not hold, a sentence each.</returns>
        public static IReadOnlyList<string> Write(CadDocument document, string full, string kind, string code)
        {
            document?.ThrowIfDryRun();

            if (string.Equals(kind, "dxf", StringComparison.OrdinalIgnoreCase))
            {
                return document.SaveCopy(full, code);
            }

            string temporary = Path.Combine(
                Path.GetTempPath(),
                "opencad2d-copy-" + Guid.NewGuid().ToString("N") + ".dxf"
            );

            try
            {
                document.SaveCopy(temporary, null);
                CadDocument copy = CadDocument.Open(temporary);

                // What the DWG the drawing came from holds unread is no part of the DXF, and goes to the DWG written from here.
                copy.Database.CarryUnread(document.Database);
                copy.SaveAs(full, code, null);
                return (copy.LeftOutOfDwg ?? string.Empty)
                    .Replace("\r", string.Empty)
                    .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim())
                    .ToList();
            }
            finally
            {
                try
                {
                    if (File.Exists(temporary))
                    {
                        File.Delete(temporary);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
