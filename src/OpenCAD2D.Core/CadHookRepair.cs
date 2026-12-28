using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The hook lines of leaders in a DWG saved by OpenCAD2D 5.1.0 or GeometryHelper 15.0.0 or earlier. Their DWG writer
    /// listed the start of a hook line as a vertex, so that the drawing reads with no hook line (no group 75), as AutoCAD
    /// 2021 reads it: an elbow that stays where it is when the note moves. Such a drawing is told by its AcDb:AppInfo
    /// section, which names GeometryHelper and its version, and the hook lines are given back as the drawing is read.
    /// A drawing AutoCAD or another program saved names itself there and is left as it is. A DXF names no writer, and a
    /// DWG of R2000 has no such section and one of R2007 packs it: they are left as they are.
    /// </summary>
    internal static class CadHookRepair
    {
        // The last release whose DWG writer listed the start of a hook line.
        private static readonly Version Listed = new Version(15, 0, 0, 0);

        /// <summary>
        /// Writes a DWG with a writer that lists no start of a hook line, so that it is told from the files of the releases
        /// that did: while the library still numbers itself as the last of them, 15.0.0.0, its AcDb:AppInfo says 15.0.0.1.
        /// </summary>
        /// <param name="write">What writes it, on this thread.</param>
        /// <returns>The bytes written.</returns>
        internal static byte[] Written(Func<byte[]> write)
        {
            string before = DwgFileWriter.AppVersionOverride;

            if (before == null && typeof(DwgWriter).Assembly.GetName().Version <= Listed)
            {
                DwgFileWriter.AppVersionOverride = new Version(Listed.Major, Listed.Minor, Listed.Build, 1).ToString();
            }

            try
            {
                return write();
            }
            finally
            {
                DwgFileWriter.AppVersionOverride = before;
            }
        }

        /// <summary>Gives the hook lines back to a drawing just read, where the file it was read from is one of those.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="path">The path of the DWG it was read from.</param>
        internal static void Apply(DxfDatabase database, string path)
        {
            if (!SavedBefore(path))
            {
                return;
            }

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                List<DxfLeader> leaders = block.OfType<DxfLeader>().Where(l => l.AnnotationHandle != null).ToList();

                if (leaders.Count == 0)
                {
                    continue;
                }

                var notes = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                foreach (DxfEntity entity in block.Where(CadLeaderNotes.Annotates))
                {
                    notes[entity.Handle] = entity;
                }

                foreach (DxfLeader leader in leaders)
                {
                    if (notes.TryGetValue(leader.AnnotationHandle, out DxfEntity note))
                    {
                        CadLeaderNotes.TakeAsHook(leader, note);
                    }
                }
            }
        }

        // Whether the DWG was saved by a release that listed the start of a hook line: its AcDb:AppInfo, which the file
        // header places at 0x2C, is that of GeometryHelper up to that release. A file that cannot be read is not.
        private static bool SavedBefore(string path)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new BinaryReader(file);
                string version = Encoding.ASCII.GetString(reader.ReadBytes(6));

                if (version != "AC1018" && version != "AC1024" && version != "AC1027" && version != "AC1032")
                {
                    return false;
                }

                file.Position = 0x2C;
                long at = reader.ReadUInt32();

                if (at <= 0 || at >= file.Length)
                {
                    return false;
                }

                file.Position = at;

                if (reader.ReadInt32() != 3 || Text(reader) != "AppInfoDataList" || reader.ReadInt32() != 3)
                {
                    return false;
                }

                reader.ReadBytes(16);
                string written = Text(reader);
                reader.ReadBytes(16);

                return Text(reader) == "Written by GeometryHelper"
                    && Version.TryParse(written, out Version release)
                    && release <= Listed;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        // A text of the section: the count of its UTF-16 characters with the closing zero, the characters and the zero.
        private static string Text(BinaryReader reader)
        {
            int count = reader.ReadUInt16();
            byte[] bytes = reader.ReadBytes(count * 2);
            return count > 0 && bytes.Length == count * 2
                ? Encoding.Unicode.GetString(bytes, 0, bytes.Length - 2)
                : null;
        }
    }
}
