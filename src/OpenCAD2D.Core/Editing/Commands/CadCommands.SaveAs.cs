using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// SAVEAS and DXFOUT on the command line (FILEDIA 0, or no window), asking in the words of AutoCAD 2021: SAVEAS the file
    /// format, for a DXF its settings, then the file; DXFOUT the file, then the settings.
    /// </summary>
    internal static partial class CadCommands
    {
        // The versions a DXF is written in, newest first as AutoCAD lists them in its Save As: the version, how its prompt
        // lists it, and the words it is typed by (the year, the Light name, or the listed form), any case.
        private static readonly Format[] DxfChoices =
        {
            new Format("AC1009", "R12(LT2)", "R12", "LT2", "R12(LT2)"),
            new Format("AC1015", "2000(LT2000)", "2000", "LT2000", "2000(LT2000)"),
            new Format("AC1018", "2004(LT2004)", "2004", "LT2004", "2004(LT2004)"),
            new Format("AC1021", "2007(LT2007)", "2007", "LT2007", "2007(LT2007)"),
            new Format("AC1024", "2010(LT2010)", "2010", "LT2010", "2010(LT2010)"),
            new Format("AC1027", "2013(LT2013)", "2013", "LT2013", "2013(LT2013)"),
            new Format("AC1032", "2018(LT2018)", "2018", "LT2018", "2018(LT2018)"),
        };

        // The formats of the DWG the prompt lists, as the version it stands for, how it is listed and how it is typed. R14
        // is listed as AutoCAD lists it and refused, since the DWG writer writes 2000, 2004, 2007, 2010, 2013 and 2018 only.
        private static readonly Format[] DwgChoices =
        {
            new Format("AutoCAD R14(LT98/LT97) Drawing", "R14(LT98&LT97)", "R14", "LT98", "LT97", "R14(LT98&LT97)"),
            new Format("AutoCAD 2000(LT2000) Drawing", "2000(LT2000)", "2000", "LT2000", "2000(LT2000)"),
            new Format("AutoCAD 2004(LT2004) Drawing", "2004(LT2004)", "2004", "LT2004", "2004(LT2004)"),
            new Format("AutoCAD 2007(LT2007) Drawing", "2007(LT2007)", "2007", "LT2007", "2007(LT2007)"),
            new Format("AutoCAD 2010(LT2010) Drawing", "2010(LT2010)", "2010", "LT2010", "2010(LT2010)"),
            new Format("AutoCAD 2013(LT2013) Drawing", "2013(LT2013)", "2013", "LT2013", "2013(LT2013)"),
            new Format("AutoCAD 2018 Drawing", "2018(LT2018)", "2018", "LT2018", "2018(LT2018)"),
        };

        /// <summary>The version of the DWG a format of <see cref="DwgChoices"/> is, by its label: AC1027 for 2013(LT2013); null for one the DWG writer does not write.</summary>
        private static string DwgVersionOf(Format format)
        {
            string version = DxfChoices.FirstOrDefault(d => d.Label == format.Label)?.Key;
            return CadDrawingFile.IsDwgVersion(version) ? version : null;
        }

        /// <summary>The version to hand to the document to save a DWG as: null for AutoCAD 2018, which is what a DWG is written as where none is given.</summary>
        private static string DwgSaveVersion(string dwgVersion) => dwgVersion == "AC1032" ? null : dwgVersion;

        /// <summary>A format the prompts list: what it is known by, how the prompt lists it, and the words it is typed by, of any case.</summary>
        private sealed class Format
        {
            internal Format(string key, string label, params string[] words)
            {
                Key = key;
                Label = label;
                Words = words;
            }

            internal string Key { get; }

            internal string Label { get; }

            internal string[] Words { get; }
        }

        /// <summary>What a typed SAVEAS or DXFOUT decided: the file, the version (null for AutoCAD 2018 DWG), and DXF options.</summary>
        private sealed class SaveChoice
        {
            internal string File { get; set; }

            internal string Version { get; set; }

            internal CadDxfSaveOptions DxfOptions { get; set; }
        }

        private static string LowDxfPrecisionWarning => CadTexts.Get("cmd.save-as.warning-you-have-specified-a-lower");

        /// <summary>Says what AutoCAD says of a text DXF written with fewer than 16 decimal places.</summary>
        private static void WarnOfLowPrecision(CadCommandContext c, CadDxfSaveOptions options)
        {
            if (options != null && !options.Binary && options.Precision < 16)
            {
                c.Write(LowDxfPrecisionWarning);
            }
        }

        private static readonly HashSet<string> DryRunRefusedCommands = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            "ATTEXT",
            "-ATTEXT",
            "BMPOUT",
            "DATAEXTRACTION",
            "-DATAEXTRACTION",
            "DXFOUT",
            "ETRANSMIT",
            "-ETRANSMIT",
            "EXPORT",
            "-EXPORT",
            "EXPORTDWF",
            "EXPORTDWFX",
            "EXPORTPDF",
            "JPGOUT",
            "NEWSHEETSET",
            "PLOT",
            "-PLOT",
            "PNGOUT",
            "PSOUT",
            "PUBLISH",
            "-PUBLISH",
            "QSAVE",
            "SAVE",
            "SAVEAS",
            "STLOUT",
            "SVGOUT",
            "TABLEEXPORT",
            "WBLOCK",
            "-WBLOCK",
            "WMFOUT",
        };

        /// <summary>Whether a command saves, exports, or plots the drawing to a file and is therefore refused during a dry run.</summary>
        internal static bool RefusedInDryRun(string name) => name != null && DryRunRefusedCommands.Contains(name);

        internal static void AddSaveAsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("SAVEAS", SaveAs));
            registry.Add(new CadCommand("DXFOUT", DxfOut));
        }

        /// <summary>
        /// SAVEAS: the window's Save Drawing As dialog; with FILEDIA 0 or no window, "Current file format" and "Enter file format
        /// [R14(LT98&amp;LT97)/2000(LT2000)/.../2018(LT2018)/Dxf/Template/Standards] &lt;2018&gt;:", the DWG of AutoCAD 2018, 2013, 2010, 2007, 2004 or 2000 and
        /// Dxf the formats it writes; Dxf asks its settings, the version among them, then the file, which is handed to the window to
        /// save, or saved here with no window.
        /// </summary>
        private static IEnumerable<CadPrompt> SaveAs(CadCommandContext c)
        {
            if (c.Session.FileDialogs && c.Session.Request("SAVEAS"))
            {
                yield break;
            }

            foreach (CadPrompt prompt in SaveAsTyped(c, c.Document.FileName ?? c.Document.Title))
            {
                yield return prompt;
            }
        }

        /// <summary>The typed Save As of SAVEAS and of QSAVE of a drawing with no file: the format, the settings of a DXF, the file, then the saving.</summary>
        private static IEnumerable<CadPrompt> SaveAsTyped(CadCommandContext c, string offered)
        {
            bool wasDwg = CadDrawingFile.IsDwgName(offered);
            bool wasTemplate = CadDrawingFile.IsTemplateName(offered);
            bool wasStandards = CadDrawingFile.IsStandardsName(offered);
            string own = c.Document.SaveVersion ?? c.Document.Database.Version;

            // A DXF drawing is offered the type of Options' "Save as", and a DWG one its DXF type, as AutoCAD 2021 offers them.
            string optionsType = c.Document.SaveTypeOffered(offered);

            if (CadExportJob.DwgVersionOfType(optionsType) != null)
            {
                wasDwg = true;
                offered = Path.ChangeExtension(offered, ".dwg");
            }
            else if (CadExportJob.DxfVersionOfType(optionsType) is string dxfType)
            {
                own = dxfType;

                if (wasDwg)
                {
                    wasDwg = false;
                    offered = Path.ChangeExtension(offered, ".dxf");
                }
            }

            bool wasDwgContainer = wasDwg || wasTemplate || wasStandards;

            // The version of a DWG: the one the drawing was last saved as where that is written, else AutoCAD 2018.
            string dwgVersion = wasDwg ? c.Document.DwgVersionToSave() ?? "AC1032" : "AC1032";
            Format dwgNow = DwgChoices.First(d => DwgVersionOf(d) == dwgVersion);
            string current =
                wasTemplate ? CadTexts.Get("cmd.save-as.autocad-drawing-template-dwt")
                : wasStandards ? CadTexts.Get("cmd.save-as.autocad-drawing-standards-dws")
                : wasDwg ? dwgNow.Key
                : CadTexts.Format("cmd.save-as.autocad-dxf-format", DxfShown(own));
            string defaultFormat =
                wasTemplate ? "Template"
                : wasStandards ? "Standards"
                : wasDwg ? dwgNow.Words[0]
                : CadTexts.Format("cmd.save-as.dxf", DxfShown(own));
            c.Write(CadTexts.Format("cmd.save-as.current-file-format", current));
            string list = string.Join("/", DwgChoices.Select(d => d.Label)) + "/Standards/DXF/Template";
            bool dxf = false;
            bool typedFormat = false;

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.save-as.enter-file-format", $"[{list}]", null),
                    defaultFormat
                );
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (typed.Length == 0)
                {
                    if (wasTemplate)
                    {
                        foreach (CadPrompt prompt in SaveAsTemplateTyped(c, offered))
                        {
                            yield return prompt;
                        }

                        yield break;
                    }

                    if (wasStandards)
                    {
                        foreach (CadPrompt prompt in SaveAsStandardsTyped(c, offered))
                        {
                            yield return prompt;
                        }

                        yield break;
                    }

                    dxf = !wasDwg;
                    break;
                }

                typedFormat = true;

                if (Named(typed, "DXF"))
                {
                    dxf = true;
                    break;
                }

                if (Named(typed, "Template"))
                {
                    foreach (CadPrompt prompt in SaveAsTemplateTyped(c, offered))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (Named(typed, "Standards"))
                {
                    foreach (CadPrompt prompt in SaveAsStandardsTyped(c, offered))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                string clean = typed.TrimStart('_');
                var dwg = DwgChoices.Where(d => d.Words.Contains(clean, StringComparer.OrdinalIgnoreCase)).ToList();

                if (dwg.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-option"));
                    continue;
                }

                string chosen = DwgVersionOf(dwg[0]);

                if (chosen == null)
                {
                    c.Write(CadTexts.Format("cmd.save-as.dwg-is-not-written-a-dwg", dwg[0].Key));
                    yield break;
                }

                dwgVersion = chosen;
                break;
            }

            var choice = new SaveChoice();

            if (dxf)
            {
                choice.Version = wasDwgContainer ? "AC1032" : DxfDefault(own);

                foreach (CadPrompt prompt in DxfSettings(c, choice))
                {
                    yield return prompt;
                }

                if (choice.Version == null)
                {
                    yield break;
                }

                offered = wasDwgContainer ? Path.ChangeExtension(offered, ".dxf") : offered;
            }
            else
            {
                choice.Version = DwgSaveVersion(dwgVersion);
                offered = wasDwg ? offered : Path.ChangeExtension(offered, ".dwg");
            }

            yield return CadPrompt.ForString(CadTexts.Get("cmd.save-as.save-drawing-as"), offered);
            string file = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            file = file.Length == 0 ? offered : file;
            string extension = dxf ? ".dxf" : ".dwg";
            string other = dxf ? ".dwg" : ".dxf";

            if (!typedFormat && file.EndsWith(other, StringComparison.OrdinalIgnoreCase))
            {
                // The format was no more than the one offered: the name says what it is, as it did before the format was asked.
                dxf = !dxf;
                extension = other;
                choice.Version = dxf ? (wasDwgContainer ? "AC1032" : DxfDefault(own)) : DwgSaveVersion(dwgVersion);
                if (!dxf)
                {
                    choice.DxfOptions = null;
                }
            }

            string target = file.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? file : file + extension;
            choice.File = CadDataSource.Resolve(target, c.Document.DrawingFolder) ?? target;

            if (CadPaths.HasReservedDeviceName(choice.File))
            {
                c.Write(CadTexts.Format("cmd.save-as.cannot-save-the-name-is-reserved", choice.File));
                yield break;
            }

            var replace = new Ref<bool>();

            foreach (CadPrompt prompt in AskToReplace(c, choice.File, true, true, replace))
            {
                yield return prompt;
            }

            if (!replace.Value)
            {
                yield break;
            }

            var job = new CadExportJob(
                CadTexts.Get("cmd.save-as.save-drawing-as-2"),
                CadExportJob.DwgSaveTypes.Concat(CadExportJob.DxfSaveTypes).ToList(),
                dxf ? CadExportJob.DxfTypeOfVersion(choice.Version) : CadExportJob.DwgTypeOfVersion(dwgVersion),
                choice.File
            )
            {
                DxfOptions = dxf ? choice.DxfOptions : null,
            };

            if (c.Session.Request("SAVEAS", c.Document, job))
            {
                if (dxf && choice.DxfOptions != null && !choice.DxfOptions.Binary && choice.DxfOptions.Precision < 16)
                {
                    c.Write(LowDxfPrecisionWarning);
                }

                yield break;
            }

            try
            {
                c.Document.SavingInGroup(() =>
                    c.Document.SaveAs(
                        choice.File,
                        choice.Version,
                        null,
                        KeepsBackup(c),
                        VariableLookup(c.Session),
                        dxf ? choice.DxfOptions : null
                    )
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                WriteNotSaved(c, choice.File, exception);
                yield break;
            }

            if (dxf && choice.DxfOptions != null && !choice.DxfOptions.Binary && choice.DxfOptions.Precision < 16)
            {
                c.Write(LowDxfPrecisionWarning);
            }

            c.Write(CadTexts.Format("cmd.save-as.saved", c.Document.FileName));
            SayLeftOut(c);
        }

        /// <summary>
        /// SAVEAS Template, typed: "Save drawing as &lt;Drawing1.dwt&gt;:", the file given the extension .dwt where it ends
        /// otherwise, then saved immediately without extra prompts (as AutoCAD 2021's command-line SAVEAS Template does),
        /// keeping the drawing's current measurement and template description.
        /// </summary>
        private static IEnumerable<CadPrompt> SaveAsTemplateTyped(CadCommandContext c, string offered)
        {
            string suggested = Path.ChangeExtension(offered, ".dwt");
            yield return CadPrompt.ForString(CadTexts.Get("cmd.save-as.save-drawing-as"), suggested);
            string file = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            file = file.Length == 0 ? suggested : file;
            file = CadDrawingFile.IsTemplateName(file) ? file : file + ".dwt";
            file = CadDataSource.Resolve(file, c.Document.DrawingFolder) ?? file;

            if (CadPaths.HasReservedDeviceName(file))
            {
                c.Write(CadTexts.Format("cmd.save-as.cannot-save-the-name-is-reserved", file));
                yield break;
            }

            var replace = new Ref<bool>();

            foreach (CadPrompt prompt in AskToReplace(c, file, true, true, replace))
            {
                yield return prompt;
            }

            if (!replace.Value)
            {
                yield break;
            }

            bool metric = c.Document.Database.Measurement == DxfMeasurementValue.Metric;
            string description = c.Document.TemplateDescription ?? string.Empty;
            var options = new CadTemplateOptionsRequest(file, metric) { Description = description, IsAccepted = true };

            if (c.Session.Request("SAVEAS", c.Document, options))
            {
                yield break;
            }

            try
            {
                c.Document.SavingInGroup(() =>
                    c.Document.SaveAsTemplate(file, description, metric, null, KeepsBackup(c))
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                WriteNotSaved(c, file, exception);
                yield break;
            }

            c.Write(CadTexts.Format("cmd.save-as.saved", c.Document.FileName));
            SayLeftOut(c);
        }

        /// <summary>
        /// SAVEAS Standards, typed: "Save drawing as &lt;Drawing1.dws&gt;:", the file given the extension .dws where it ends
        /// otherwise, then saved as an AutoCAD 2018 DWG standards file (*.dws), as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> SaveAsStandardsTyped(CadCommandContext c, string offered)
        {
            string suggested = Path.ChangeExtension(offered, ".dws");
            yield return CadPrompt.ForString(CadTexts.Get("cmd.save-as.save-drawing-as"), suggested);
            string file = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            file = file.Length == 0 ? suggested : file;
            file = CadDrawingFile.IsStandardsName(file) ? file : file + ".dws";
            file = CadDataSource.Resolve(file, c.Document.DrawingFolder) ?? file;

            if (CadPaths.HasReservedDeviceName(file))
            {
                c.Write(CadTexts.Format("cmd.save-as.cannot-save-the-name-is-reserved", file));
                yield break;
            }

            var replace = new Ref<bool>();

            foreach (CadPrompt prompt in AskToReplace(c, file, true, true, replace))
            {
                yield return prompt;
            }

            if (!replace.Value)
            {
                yield break;
            }

            var job = new CadExportJob(
                CadTexts.Get("cmd.save-as.save-drawing-as-2"),
                CadExportJob.DwgSaveTypes.Concat(CadExportJob.DxfSaveTypes).ToList(),
                CadExportJob.Dwg,
                file
            );

            if (c.Session.Request("SAVEAS", c.Document, job))
            {
                yield break;
            }

            try
            {
                c.Document.SavingInGroup(() =>
                    c.Document.SaveAs(file, null, null, KeepsBackup(c), VariableLookup(c.Session))
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                WriteNotSaved(c, file, exception);
                yield break;
            }

            c.Write(CadTexts.Format("cmd.save-as.saved", c.Document.FileName));
            SayLeftOut(c);
        }

        /// <summary>
        /// DXFOUT: a DXF copy of the drawing, which keeps its own file. The window's Create DXF File dialog, or with FILEDIA 0 or
        /// no window "Save drawing as &lt;file.dxf&gt;:" then the settings, as SAVEAS asks them.
        /// </summary>
        private static IEnumerable<CadPrompt> DxfOut(CadCommandContext c)
        {
            string own = c.Document.SaveVersion ?? c.Document.Database.Version;
            string currentFile = c.Document.FileName ?? c.Document.Title;
            string name = Path.GetFileNameWithoutExtension(currentFile);
            string folder = c.Document.HasFile ? Path.GetDirectoryName(c.Document.FileName) : null;
            string offered = string.IsNullOrEmpty(folder) ? name : Path.Combine(folder, name);
            string offeredDxf = offered + ".dxf";
            bool wasDwgContainer =
                CadDrawingFile.IsDwgName(currentFile)
                || CadDrawingFile.IsTemplateName(currentFile)
                || CadDrawingFile.IsStandardsName(currentFile);
            var choice = new SaveChoice { Version = wasDwgContainer ? "AC1032" : DxfDefault(own) };

            // The version SAVEAS chose, else that of Options' "Save as", as AutoCAD 2021's DXFOUT offers it.
            string chosen = c.Document.SaveVersion ?? c.Document.OptionsSaveVersion();

            if (DxfChoices.Any(d => d.Key == chosen))
            {
                choice.Version = chosen;
            }

            if (c.Session.FileDialogs)
            {
                var job = new CadExportJob(
                    CadTexts.Get("cmd.save-as.create-dxf-file"),
                    CadExportJob.DxfSaveTypes,
                    CadExportJob.DxfTypeOfVersion(choice.Version),
                    offeredDxf
                );

                if (c.Session.Request("DXFOUT", c.Document, job))
                {
                    if (job.FileName != null)
                    {
                        choice.File = job.FileName;
                        choice.Version = CadExportJob.DxfVersionOfType(job.FileType) ?? choice.Version;
                        WriteCopy(c, choice);
                    }

                    yield break;
                }
            }

            yield return CadPrompt.ForString(CadTexts.Get("cmd.save-as.save-drawing-as"), offeredDxf);
            string file = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            file = file.Length == 0 ? offeredDxf : file;
            string dxfTarget = file.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase) ? file : file + ".dxf";
            choice.File = CadDataSource.Resolve(dxfTarget, c.Document.DrawingFolder) ?? dxfTarget;
            foreach (CadPrompt prompt in DxfSettings(c, choice))
            {
                yield return prompt;
            }

            if (choice.Version == null)
            {
                yield break;
            }

            // AutoCAD 2021 (accoreconsole, FILEDIA 0) asks it after the settings: the file, the places of accuracy, then this.
            var replace = new Ref<bool>();

            foreach (CadPrompt prompt in AskToReplace(c, choice.File, false, true, replace))
            {
                yield return prompt;
            }

            if (replace.Value)
            {
                WriteCopy(c, choice);
            }
        }

        // A write-protected drawing is told in AutoCAD's sentence alone: it is what AutoCAD says, not a fault of the save.
        private static void WriteNotSaved(CadCommandContext c, string file, Exception exception) =>
            c.Write(
                exception.Message == CadDrawingLock.WriteProtected
                    ? exception.Message
                    : CadTexts.Format("cmd.common.cannot-save", file, exception.Message)
            );

        /// <summary>Writes the copy DXFOUT made, or says why not.</summary>
        private static void WriteCopy(CadCommandContext c, SaveChoice choice)
        {
            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                c.Write(dryRun);
                return;
            }

            try
            {
                IReadOnlyList<string> said = null;
                c.Document.SavingInGroup(() =>
                    said = c.Document.SaveCopy(choice.File, choice.Version, choice.DxfOptions)
                );

                foreach (string sentence in said)
                {
                    c.Write(sentence);
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                WriteNotSaved(c, choice.File, exception);
                return;
            }

            if (choice.DxfOptions != null && !choice.DxfOptions.Binary && choice.DxfOptions.Precision < 16)
            {
                c.Write(LowDxfPrecisionWarning);
            }

            c.Write(
                CadTexts.Format(
                    "cmd.save-as.wrote",
                    CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(choice.File))
                )
            );
        }

        /// <summary>
        /// The settings of a DXF as AutoCAD 2021 asks them: "Current DXF settings: Precision= N Format= ASCII Preview= Yes/No
        /// Version= 2018" and "Enter decimal places of accuracy (0 to 16) or [Binary/select Objects/Preview/Version] &lt;16&gt;:".
        /// </summary>
        private static IEnumerable<CadPrompt> DxfSettings(CadCommandContext c, SaveChoice choice)
        {
            int rememberedPrecision = (int)Kept(c.Session, "dxf.precision", 16.0);

            if (rememberedPrecision < 0 || rememberedPrecision > 16)
            {
                rememberedPrecision = 16;
            }

            bool rememberedPreview = Kept(c.Session, "dxf.preview", 0.0) != 0.0;
            var options = new CadDxfSaveOptions { Precision = 16, Preview = rememberedPreview };
            choice.DxfOptions = options;

            c.Write(
                CadTexts.Format(
                    "cmd.save-as.current-dxf-settings",
                    rememberedPrecision.ToString(CultureInfo.InvariantCulture),
                    options.Preview ? "Yes" : "No",
                    DxfShown(choice.Version)
                )
            );

            while (true)
            {
                string[] keywords =
                    options.SelectedHandles == null
                        ? new[] { "Binary", "select Objects", "Preview", "Version" }
                        : new[] { "Binary", "Preview", "Version" };
                yield return CadPrompt
                    .ForInteger(CadTexts.Get("cmd.save-as.enter-decimal-places-of-accuracy-0"), keywords, "16")
                    .Refusing(CadTexts.Get("error.save-as.requires-an-integer-between-0-and"));

                if (c.Input.Is("Binary"))
                {
                    options.Binary = true;
                    yield break;
                }

                if (c.Input.Is("select Objects"))
                {
                    yield return CadPrompt.ForSelection();

                    if (c.Input.Handles != null && c.Input.Handles.Count > 0)
                    {
                        options.SelectedHandles = c.Input.Handles.ToList();
                    }

                    continue;
                }

                if (c.Input.Is("Preview"))
                {
                    yield return CadPrompt
                        .ForKeyword(
                            CadTexts.Get("cmd.save-as.save-thumbnail-preview-image"),
                            new[] { "Yes", "No" },
                            "Yes"
                        )
                        .Refusing(CadTexts.Get("cmd.common.yes-or-no"));
                    options.Preview = c.Input.IsNone || c.Input.Is("Yes");
                    c.Session.Remembered["dxf.preview"] = options.Preview ? 1.0 : 0.0;
                    continue;
                }

                if (c.Input.Is("Version"))
                {
                    foreach (CadPrompt prompt in DxfVersion(c, choice))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    if (c.Input.Number < 0 || c.Input.Number > 16)
                    {
                        c.Write(CadTexts.Get("cmd.save-as.requires-an-integer-between-0-and"));
                        continue;
                    }

                    options.Precision = (int)c.Input.Number;
                    c.Session.Remembered["dxf.precision"] = options.Precision;
                    yield break;
                }

                options.Precision = 16;
                c.Session.Remembered["dxf.precision"] = 16.0;
                yield break;
            }
        }

        /// <summary>"Enter version [R12(LT2)/2000(LT2000)/.../2018(LT2018)] &lt;2018&gt;:", the version typed taken; R14 and the others refused and asked again.</summary>
        private static IEnumerable<CadPrompt> DxfVersion(CadCommandContext c, SaveChoice choice)
        {
            string list = string.Join("/", DxfChoices.Select(d => d.Label));

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.save-as.enter-version", $"[{list}]", null),
                    DxfShown(choice.Version)
                );
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (typed.Length == 0)
                {
                    yield break;
                }

                string clean = typed.TrimStart('_');
                var found = DxfChoices.Where(d => d.Words.Contains(clean, StringComparer.OrdinalIgnoreCase)).ToList();

                if (found.Count > 0)
                {
                    choice.Version = found[0].Key;
                    yield break;
                }

                if (DwgChoices[0].Words.Contains(clean, StringComparer.OrdinalIgnoreCase))
                {
                    c.Write(CadTexts.Get("cmd.save-as.r14-is-not-written-a-dxf"));
                }
                else
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-option"));
                }
            }
        }

        /// <summary>
        /// Where the file is there already, says "A drawing with this name already exists." and asks
        /// "Do you want to replace it? &lt;N&gt;" (without colon), repeating with "Yes or No, please." on invalid input,
        /// as AutoCAD 2021 asks it before a typed save writes over a file; only a Yes replaces it. The drawing's own file is
        /// written over without asking where <paramref name="ownFileSaved"/> is set, as a save of the drawing does. The file of R12 a drawing was opened from is not its own in that sense, and is asked about.
        /// <paramref name="expertSkips"/> is set for SAVEAS, SAVE and DXFOUT, which an <c>EXPERT</c> of 2 or more lets write over a file without asking, as AutoCAD 2021 does (the PDF export still asks).
        /// <paramref name="replace"/> is true where the file may be written: none is there, or Yes was said.
        /// </summary>
        private static IEnumerable<CadPrompt> AskToReplace(
            CadCommandContext c,
            string file,
            bool ownFileSaved,
            bool expertSkips,
            Ref<bool> replace
        )
        {
            replace.Value = true;

            // A file on a share that does not answer is neither looked for nor written.
            string silent = CadShareProbe.Shared.Silence(file);

            if (silent != null)
            {
                c.Write(CadTexts.Format("cmd.common.cannot-save", file, silent));
                replace.Value = false;
                yield break;
            }

            if (
                !File.Exists(CadSettingsFile.LongIfNeeded(file))
                || (expertSkips && ExpertAtLeast(c, 2))
                || (
                    ownFileSaved
                    && !c.Document.NeedsSaveAs
                    && CadPaths.CompareFiles(c.Document.FileName, file) == CadFileComparison.Same
                )
            )
            {
                yield break;
            }

            while (true)
            {
                c.Write(CadTexts.Get("cmd.save-as.a-drawing-with-this-name-already"));
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.save-as.do-you-want-to-replace-it"), "N")
                    .WithoutColon();
                string answer = Typed(c, "N").TrimStart('_');

                if (answer.Length == 0 || Named(answer, "No"))
                {
                    replace.Value = false;
                    yield break;
                }

                if (Named(answer, "Yes"))
                {
                    replace.Value = true;
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.yes-or-no"));
            }
        }

        /// <summary>
        /// Whether a save by a command keeps the file it replaces as the .bak beside it: ISAVEBAK, which the window keeps in Global
        /// settings and so every drawing and session follows, is 1. With no window there is no such variable, and none is kept.
        /// </summary>
        internal static bool KeepsBackup(CadCommandContext c) => KeepsBackup(c.Session);

        internal static bool KeepsBackup(CadCommandSession session)
        {
            CadSystemVariable variable = session.Registry.FindVariable("ISAVEBAK");
            return variable != null && variable.GetValue(session) == "1";
        }

        /// <summary>Whether an answer names a word of the prompt: whole, or by its first letters, of either case (ignoring a leading global underscore).</summary>
        private static bool Named(string typed, string word)
        {
            string clean = (typed ?? string.Empty).TrimStart('_');
            return clean.Length > 0 && word.StartsWith(clean, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The version a DXF is offered in: the own of a drawing that is a DXF where it is written, AutoCAD 2018 for any other, and for a DWG, which is of AutoCAD 2018.</summary>
        private static string DxfDefault(string own) =>
            DxfChoices.Any(d => string.Equals(d.Key, own, StringComparison.OrdinalIgnoreCase))
                ? own.ToUpperInvariant()
                : "AC1032";

        /// <summary>A version as the prompts show it: "2018" for AC1032, "R12" for AC1009.</summary>
        private static string DxfShown(string version)
        {
            foreach (Format format in DxfChoices)
            {
                if (string.Equals(format.Key, version, StringComparison.OrdinalIgnoreCase))
                {
                    return format.Words[0];
                }
            }

            return string.IsNullOrEmpty(version) ? "2018" : version;
        }
    }
}
