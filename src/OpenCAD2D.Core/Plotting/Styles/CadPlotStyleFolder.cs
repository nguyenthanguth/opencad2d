using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The folder of plot style tables the Plot and Page Setup dialogs list and a plot reads, as AutoCAD's Plot Styles folder,
    /// and the tables the presenter makes itself: <c>acad.ctb</c>, <c>monochrome.ctb</c>, <c>grayscale.ctb</c> and the three
    /// screening tables, <c>acad.stb</c>, <c>monochrome.stb</c> and <c>grayscale.stb</c>. None is a file of AutoCAD's; they are
    /// made by <see cref="BuiltIn"/> and written to the folder by <see cref="EnsureBuiltIns"/>.
    /// </summary>
    /// <remarks>
    /// A document names its folder in <see cref="CadDocument.PlotStyleFolder"/>; where that is empty no disk is read and the
    /// built-in tables stand in, so that a plot of a drawing opened with no window is the same as before tables were files.
    /// Where a built-in table's file is not in the folder (deleted, or the folder made by hand) the built-in table stands in
    /// for it too; one the user has edited or replaced is read as it is.
    /// </remarks>
    public static class CadPlotStyleFolder
    {
        /// <summary>The name of the folder the presenter makes where Global settings give none: PlotStyles under %AppData%\OpenCAD2D.</summary>
        public static string DefaultPath =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OpenCAD2D",
                "PlotStyles"
            );

        /// <summary>
        /// Gets the folder a setting stands for: the setting, trimmed, where it names one; where it is empty the folder
        /// <c>PlotStyles</c> beside the settings file, which is <see cref="DefaultPath"/> for the user's own settings file.
        /// </summary>
        /// <param name="setting">The folder of Global settings, empty for the default.</param>
        /// <param name="settingsFile">The file the settings are kept in (<see cref="GlobalSettings.DefaultPath"/> for the user's); null for that.</param>
        /// <returns>The folder's path.</returns>
        public static string Resolve(string setting, string settingsFile = null)
        {
            if (!string.IsNullOrWhiteSpace(setting))
            {
                return setting.Trim();
            }

            string beside = string.IsNullOrWhiteSpace(settingsFile)
                ? null
                : Path.GetDirectoryName(Path.GetFullPath(settingsFile));
            return string.IsNullOrEmpty(beside) ? DefaultPath : Path.Combine(beside, "PlotStyles");
        }

        /// <summary>Gets the names of the tables the presenter makes, in the order the lists show them, with the extension: <c>acad.ctb</c> and on.</summary>
        public static IReadOnlyList<string> BuiltInNames { get; } =
            new[]
            {
                "acad.ctb",
                "grayscale.ctb",
                "monochrome.ctb",
                "Screening 25%.ctb",
                "Screening 50%.ctb",
                "Screening 75%.ctb",
                "acad.stb",
                "grayscale.stb",
                "monochrome.stb",
            };

        /// <summary>
        /// Makes one of the tables the presenter makes. <c>acad</c> changes nothing; <c>monochrome</c> plots every colour in
        /// black; <c>grayscale</c> plots every colour as the grey of its brightness (dithering and grayscale on, the object's
        /// colour kept); <c>Screening 25%</c>, 50 and 75 plot the object's colour screened to that per cent.
        /// </summary>
        /// <param name="fileName">The name with its extension, one of <see cref="BuiltInNames"/>, letters of either case the same.</param>
        /// <returns>A new table, its <see cref="CadPlotStyleSheet.FileName"/> the name; null where the name is not one of them.</returns>
        public static CadPlotStyleSheet BuiltIn(string fileName)
        {
            string name = BuiltInNames.FirstOrDefault(n =>
                string.Equals(n, (fileName ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
            );

            if (name == null)
            {
                return null;
            }

            bool named = name.EndsWith(CadPlotStyleSheet.NamedExtension, StringComparison.OrdinalIgnoreCase);
            CadPlotStyleSheet sheet = named ? CadPlotStyleSheet.NewNamed() : CadPlotStyleSheet.NewColorDependent();
            string kind = name.Substring(0, name.Length - 4);
            sheet.FileName = name;

            if (named && kind == "monochrome")
            {
                // Match AutoCAD 2021's monochrome.stb: Normal stays at the object's colour and Style 1 plots black.
                CadPlotStyle style1 = sheet.AddStyle("Style_1");
                style1.LocalizedName = "Style 1";
                style1.Rgb = 0x000000;
            }
            else
            {
                foreach (CadPlotStyle style in sheet.Styles)
                {
                    switch (kind)
                    {
                        case "monochrome":
                            style.Rgb = 0x000000;
                            break;
                        case "grayscale":
                            style.Grayscale = true;
                            break;
                        case "Screening 25%":
                            style.Screening = 25;
                            break;
                        case "Screening 50%":
                            style.Screening = 50;
                            break;
                        case "Screening 75%":
                            style.Screening = 75;
                            break;
                    }
                }
            }

            sheet.Description =
                kind == "acad" ? "Every object plots as it is." // not translated: written into the plot style table
                : named && kind == "monochrome" ? "Normal plots in the object's colour; Style 1 plots in black." // not translated: written into the plot style table
                : kind == "monochrome" ? "Every colour plots in black." // not translated: written into the plot style table
                : kind == "grayscale" ? "Every colour plots as the grey of its brightness." // not translated: written into the plot style table
                : "Every colour plots screened to " + kind.Substring(10, 2) + " per cent."; // not translated: written into the plot style table
            return sheet;
        }

        /// <summary>
        /// Gets the names of the tables a folder holds, to list in the Plot dialog: its .ctb files (<paramref name="named"/>
        /// false) or its .stb files, in ordinal order of their names with letters of either case the same, ties by case. Where
        /// <paramref name="folder"/> is empty, the names of the tables the presenter makes of that kind.
        /// </summary>
        /// <param name="folder">The folder; null or empty for none, the built-in tables standing in.</param>
        /// <param name="named">True for named tables (.stb), false for colour-dependent ones (.ctb).</param>
        /// <returns>The names with their extensions, a new list; empty where the folder is missing or holds none.</returns>
        public static IReadOnlyList<string> Names(string folder, bool named)
        {
            string extension = named ? CadPlotStyleSheet.NamedExtension : CadPlotStyleSheet.ColorDependentExtension;
            var names = new List<string>();

            if (string.IsNullOrWhiteSpace(folder))
            {
                names.AddRange(BuiltInNames.Where(n => n.EndsWith(extension, StringComparison.OrdinalIgnoreCase)));
            }
            else
            {
                try
                {
                    if (CadShareProbe.Shared.Answers(folder, CadShareProbe.CommandWait) && Directory.Exists(folder))
                    {
                        names.AddRange(
                            Directory
                                .GetFiles(folder, "*" + extension)
                                .Select(Path.GetFileName)
                                .Where(n =>
                                    string.Equals(Path.GetExtension(n), extension, StringComparison.OrdinalIgnoreCase)
                                )
                        );
                    }
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                        || exception is PathTooLongException
                    )
                {
                    GeometryHelperLog.Warn(
                        "CadPlotStyleFolder: the folder " + folder + " could not be read.",
                        exception
                    );
                }
            }

            names.Sort(
                (a, b) =>
                {
                    int byName = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a, b);
                }
            );
            return names;
        }

        /// <summary>
        /// Reads a table of a folder by its name: the file, letters of either case the same; where the file is not there, or
        /// the folder is empty, the built-in table of that name. A file that does not read is said once in the log, as a
        /// warning, and the built-in table of its name stands in where there is one.
        /// <para>
        /// A full path, as a layout keeps where -PLOT was given one, is read where a file is there; else it is the table
        /// of the file's name alone: <c>D:/gone/monochrome.ctb</c> reads as <c>monochrome.ctb</c>.
        /// </para>
        /// </summary>
        /// <param name="folder">The folder; null or empty for none.</param>
        /// <param name="fileName">The table's file name with its extension, as <c>monochrome.ctb</c>, or its full path.</param>
        /// <returns>The table; null where there is none of the name, or the name is empty.</returns>
        public static CadPlotStyleSheet Load(string folder, string fileName)
        {
            string name = (fileName ?? string.Empty).Trim();

            if (IsFullPath(name))
            {
                CadPlotStyleSheet there =
                    CadShareProbe.Shared.Answers(name, CadShareProbe.CommandWait) && File.Exists(name)
                        ? Read(name)
                        : null;

                if (there != null)
                {
                    return there;
                }

                name = Leaf(name);
            }

            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(folder) && CadShareProbe.Shared.Answers(folder, CadShareProbe.CommandWait))
            {
                try
                {
                    string path = FileOf(folder, name);

                    CadPlotStyleSheet sheet = path == null ? null : Read(path);

                    if (sheet != null)
                    {
                        return sheet;
                    }
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                        || exception is PathTooLongException
                    )
                {
                    GeometryHelperLog.Warn(
                        "CadPlotStyleFolder: the folder " + folder + " could not be read.",
                        exception
                    );
                }
            }

            return BuiltIn(name);
        }

        /// <summary>
        /// What a plot says where a folder its table is looked for in has not answered: the server of its full path, of the
        /// plot style folder, or of the drawing's folder where the plot style folder lacks the table; null where the table is
        /// read as asked. A table the presenter makes stands in for its file, and another name plots without a table.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="fileName">The table asked for, by name or full path.</param>
        internal static string Silent(CadDocument document, string fileName)
        {
            string folder = document.PlotStyleFolder;
            string name = (fileName ?? string.Empty).Trim();

            if (name.Length == 0)
            {
                return null;
            }

            string silent = null;

            if (IsFullPath(name))
            {
                silent = CadShareProbe.Shared.Silence(name);

                if (silent == null && File.Exists(name))
                {
                    return null;
                }
            }

            string leaf = Leaf(name);

            if (leaf.Length == 0 || leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return silent == null
                    ? null
                    : Said(name, silent, CadTexts.Get("cmd.plot-style-folder.the-plot-is-made-without-it"));
            }

            silent = silent ?? (string.IsNullOrWhiteSpace(folder) ? null : CadShareProbe.Shared.Silence(folder));

            // The table beside the drawing is asked for only where the plot style folder has none of the name.
            silent = silent ?? (Holds(folder, leaf) ? null : CadShareProbe.Shared.Silence(document.DrawingFolder));

            if (silent == null)
            {
                return null;
            }

            string holding = FolderHolding(document, name);

            return Said(
                name,
                silent,
                Load(holding, name) == null ? CadTexts.Get("cmd.plot-style-folder.the-plot-is-made-without-it")
                    : !Holds(holding, leaf) ? CadTexts.Get("cmd.plot-style-folder.the-built-in-table-of-that")
                    : holding != folder ? CadTexts.Get("cmd.plot-style-folder.the-table-of-that-name-beside")
                    : CadTexts.Get("cmd.plot-style-folder.another-table-of-that-name-is")
            );
        }

        private static string Said(string name, string silent, string instead) =>
            CadTexts.Format("cmd.plot-style-folder.the-plot-style-table-is-not", name, silent, instead);

        /// <summary>
        /// The table a drawing means by a name: that of the plot style folder, or one beside the drawing's file where the folder
        /// has none, as AutoCAD 2021 finds it, else the built-in one.
        /// </summary>
        internal static CadPlotStyleSheet LoadFor(CadDocument document, string fileName) =>
            Load(FolderHolding(document, fileName), fileName);

        /// <summary>The folder a table of a name is read from for a drawing: the plot style folder, or the drawing's where it alone has a file of the name.</summary>
        internal static string FolderHolding(CadDocument document, string fileName)
        {
            string folder = document.PlotStyleFolder;
            string beside = document.DrawingFolder;
            string name = Leaf((fileName ?? string.Empty).Trim());

            if (beside == null || name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return folder;
            }

            return !Holds(folder, name) && Holds(beside, name) ? beside : folder;
        }

        /// <summary>Whether a folder has a file of a name; false where its server does not answer or it cannot be read.</summary>
        private static bool Holds(string folder, string name)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(folder)
                    && CadShareProbe.Shared.Answers(folder, CadShareProbe.CommandWait)
                    && FileOf(folder, name) != null;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return false;
            }
        }

        /// <summary>Whether a name is a full path, with a slash and from a root: a name relative to a folder is not one.</summary>
        internal static bool IsFullPath(string name) =>
            name.IndexOfAny(Path.GetInvalidPathChars()) < 0
            && Path.IsPathRooted(name)
            && name.IndexOfAny(new[] { '/', '\\' }) >= 0;

        /// <summary>The last part of a path, after its last slash of either kind.</summary>
        internal static string Leaf(string name) => name.Substring(name.LastIndexOfAny(new[] { '/', '\\' }) + 1);

        /// <summary>The table of a file; null where it does not read, which is said in the log.</summary>
        private static CadPlotStyleSheet Read(string path)
        {
            try
            {
                return CadPlotStyleSheet.Load(path);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is InvalidDataException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                GeometryHelperLog.Warn(
                    "CadPlotStyleFolder: the plot style table " + path + " does not read.",
                    exception
                );
                return null;
            }
        }

        /// <summary>The path of a file of a folder by its name, letters of either case the same; null where the folder has none.</summary>
        private static string FileOf(string folder, string name)
        {
            string path = Path.Combine(folder, name);

            if (File.Exists(path))
            {
                return path;
            }

            if (!Directory.Exists(folder))
            {
                return null;
            }

            return Directory
                .GetFiles(folder)
                .Where(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        /// <summary>
        /// Makes the folder where it is missing and writes the tables the presenter makes that it lacks, never one it has:
        /// a table the user edited is kept. The window calls it as it starts and after Global settings change the folder.
        /// </summary>
        /// <param name="folder">The folder.</param>
        /// <returns>The names of the files written, in the order of <see cref="BuiltInNames"/>; empty where the folder has them all or cannot be written to (said in the log).</returns>
        /// <exception cref="ArgumentException">Thrown when the folder is empty.</exception>
        public static IReadOnlyList<string> EnsureBuiltIns(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                throw new ArgumentException("A folder of plot style tables needs a path.", nameof(folder));
            }

            var written = new List<string>();

            try
            {
                Directory.CreateDirectory(folder);

                foreach (string name in BuiltInNames)
                {
                    if (FileOf(folder, name) == null)
                    {
                        BuiltIn(name).Save(Path.Combine(folder, name));
                        written.Add(name);
                    }
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                GeometryHelperLog.Warn(
                    "CadPlotStyleFolder: the folder " + folder + " could not be written to.",
                    exception
                );
            }

            return written;
        }

        /// <summary>
        /// Says why a name cannot name a plot style table file, as Windows refuses one: empty, longer than 120 letters, or
        /// with a character a file name cannot hold. The extension is not part of the name.
        /// </summary>
        /// <param name="name">The name typed, without .ctb or .stb.</param>
        /// <returns>The reason, in a sentence; null where the name is a good one.</returns>
        public static string CheckFileName(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();

            if (trimmed.Length == 0)
            {
                return CadTexts.Get("cmd.plot-style-folder.a-plot-style-table-needs-a");
            }

            if (trimmed.Length > 120)
            {
                return CadTexts.Get("cmd.plot-style-folder.a-plot-style-tables-name-is");
            }

            if (
                trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || trimmed.EndsWith(".", StringComparison.Ordinal)
            )
            {
                return CadTexts.Get("cmd.plot-style-folder.a-plot-style-tables-name-may");
            }

            return null;
        }
    }
}
