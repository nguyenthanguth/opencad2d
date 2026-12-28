using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D
{
    /// <summary>
    /// ETRANSMIT and -ETRANSMIT: a drawing and what it needs in one zip or folder, by a transmittal setup. ETRANSMIT is
    /// the window's Create Transmittal; -ETRANSMIT, and ETRANSMIT with no window, asks in the words of AutoCAD 2021.
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddEtransmitTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("ETRANSMIT", Etransmit));
            registry.Add(new CadCommand("-ETRANSMIT", EtransmitTyped));
        }

        private static IEnumerable<CadPrompt> Etransmit(CadCommandContext c) =>
            c.Document.RefEdit == null && c.Session.FileDialogs && c.Session.Request("ETRANSMIT", c.Document)
                ? Enumerable.Empty<CadPrompt>()
                : EtransmitTyped(c);

        private static IEnumerable<CadPrompt> EtransmitTyped(CadCommandContext c)
        {
            CadDocument document = c.Document;

            if (document.RefuseIfDryRun(out string dryRun))
            {
                c.Write(dryRun);
                yield break;
            }

            if (document.RefEdit != null)
            {
                c.Write("Please finish reference editing before using eTransmit.");
                yield break;
            }

            // The package is made of the files, so a drawing with changes, or none on disk, is saved first.
            if (!document.HasFile || document.IsModified)
            {
                yield return CadPrompt.ForKeyword(
                    document.HasFile
                        ? "You must save changes before continuing with eTransmit.  Save changes to "
                            + document.FileName
                            + "?"
                        : "You must save as a DWG file before continuing with eTransmit.  Save?",
                    new[] { "Yes", "No" },
                    "Yes"
                );

                if (c.Input.Kind != CadInputKind.Keyword && c.Input.Kind != CadInputKind.None || c.Input.Is("No"))
                {
                    yield break;
                }

                if (document.NeedsSaveAs)
                {
                    string dwg = document.HasFile ? Path.ChangeExtension(document.FileName, ".dwg") : document.Title;

                    foreach (CadPrompt prompt in SaveAsTyped(c, dwg))
                    {
                        yield return prompt;
                    }
                }
                else if (!TryTransmittal(c, () => document.Save()))
                {
                    yield break;
                }

                if (!document.HasFile || document.IsModified)
                {
                    yield break;
                }
            }

            CadTransmittalSetups setups = c.Session.TransmittalSetups;
            c.Write("Current transmittal setup: " + setups.Current.Name);
            var options = new[] { "Create transmittal package", "Report only", "CUrrent setup", "CHoose setup" };

            while (true)
            {
                yield return CadPrompt.ForKeyword("Enter an option", options, "Report only");

                if (c.Input.Kind != CadInputKind.Keyword && c.Input.Kind != CadInputKind.None)
                {
                    yield break;
                }

                if (c.Input.Kind == CadInputKind.Keyword && c.Input.Is("CUrrent setup"))
                {
                    c.Write("Current transmittal setup: " + setups.Current.Name);
                    continue;
                }

                if (c.Input.Kind == CadInputKind.Keyword && c.Input.Is("CHoose setup"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForString("Choose Transmittal Setup or [?]", setups.Current.Name);

                        if (c.Input.Kind != CadInputKind.Text && c.Input.Kind != CadInputKind.None)
                        {
                            yield break;
                        }

                        string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                        if (name.Length == 0)
                        {
                            break;
                        }

                        if (name == "?")
                        {
                            foreach (CadTransmittalSetup each in setups.All)
                            {
                                c.Write(each.Name);
                            }

                            continue;
                        }

                        if (setups.Find(name) != null)
                        {
                            setups.Current = setups.Find(name);

                            // The window keeps the choice in the settings at once.
                            c.Session.Request("ETRANSMITSETUPS", document);
                            break;
                        }

                        c.Write("Transmittal setup not found.");
                    }

                    continue;
                }

                break;
            }

            bool report = c.Input.Kind != CadInputKind.Keyword || c.Input.Is("Report only");
            CadTransmittal transmittal = CadTransmittal.ForDrawing(document, setups.Current);
            IReadOnlyList<CadTransmittalFile> files = null;

            if (!TryTransmittal(c, () =>
                {
                    using (c.Progress.Start("Gathering files ..."))
                    {
                        files = transmittal.Gather(null);
                    }
                }))
            {
                yield break;
            }

            if (!report && transmittal.WithoutDrawing(files) is string without)
            {
                c.Write(without);
                yield break;
            }

            bool zip = transmittal.Setup.PackageType == CadTransmittalPackageType.Zip;
            string offered = report ? transmittal.ReportPath() : transmittal.PackagePath();
            string path = offered;
            bool ask = report || transmittal.Setup.NameRule == CadTransmittalNameRule.Prompt;

            while (ask)
            {
                yield return CadPrompt.ForString(
                    report ? "Report name and location:" : "Transmittal name and location:",
                    offered
                );

                if (c.Input.Kind != CadInputKind.Text && c.Input.Kind != CadInputKind.None)
                {
                    yield break;
                }

                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
                path = typed.Length == 0 ? offered : typed;

                try
                {
                    path = Path.GetFullPath(Path.Combine(transmittal.PackageFolder, path));
                }
                catch (Exception e)
                    when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
                {
                    c.Write("Invalid path: " + path);
                    continue;
                }

                string extension =
                    report ? ".txt"
                    : zip ? ".zip"
                    : string.Empty;

                if (extension.Length > 0 && !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                {
                    path += extension;
                }

                if (Unanswered(c, path))
                {
                    continue;
                }

                if (!File.Exists(CadSettingsFile.LongIfNeeded(path)))
                {
                    break;
                }

                yield return CadPrompt.ForKeyword(
                    "Overwrite existing " + (report ? "report" : "transmittal") + " file, " + path + "?",
                    new[] { "Yes", "No" },
                    "Yes"
                );

                if (c.Input.Kind != CadInputKind.Keyword && c.Input.Kind != CadInputKind.None)
                {
                    yield break;
                }

                if (!c.Input.Is("No"))
                {
                    break;
                }
            }

            // What is there already, and whether any of it is a file the package is made of.
            IReadOnlyList<CadTransmittal.Target> existing = Array.Empty<CadTransmittal.Target>();

            if (!TryTransmittal(c, () =>
                {
                    if (report)
                    {
                        transmittal.RefuseSource(files, path);
                    }
                    else
                    {
                        existing = transmittal.ExistingTargets(files, path);
                    }
                }))
            {
                yield break;
            }

            bool all = false;

            foreach (CadTransmittal.Target target in existing)
            {
                // The zip has been asked about, and "Overwrite if necessary" asks nothing; neither covers a read-only file.
                bool silent = zip || all || transmittal.Setup.NameRule == CadTransmittalNameRule.Overwrite;

                if (silent && !target.IsReadOnly)
                {
                    continue;
                }

                yield return CadPrompt
                    .ForKeyword(
                        "Overwrite "
                            + (target.IsReadOnly ? "read-only " : string.Empty)
                            + "file "
                            + target.Path
                            + " with file "
                            + (target.Source ?? Path.GetFileName(target.Path))
                            + "?",
                        new[] { "Yes", "No", "yes to All", "Cancel" },
                        "Yes"
                    )
                    // AutoCAD's own keyword, which its scripts and routines answer with.
                    .Hiding("All");

                if (
                    c.Input.Kind != CadInputKind.Keyword && c.Input.Kind != CadInputKind.None
                    || c.Input.Is("Cancel")
                    || zip && c.Input.Is("No")
                )
                {
                    c.Write("The transmittal was canceled.");
                    yield break;
                }

                if (c.Input.Is("No"))
                {
                    transmittal.Kept.Add(target.Path);
                    continue;
                }

                all |= c.Input.Is("yes to All") || c.Input.Is("All");

                if (target.IsReadOnly)
                {
                    transmittal.ReadOnlyReplaced.Add(target.Path);
                }
            }

            TryTransmittal(c, () =>
            {
                using (CadProgressMeter meter = c.Progress.Start(report ? "Creating the report" : "Creating " + path))
                {
                    if (report)
                    {
                        string text = transmittal.Report(files, path);
                        CadSettingsFile.Replacing(path, temporary => File.WriteAllText(temporary, text));
                        c.Write("Report created: " + path + ".");
                        return;
                    }

                    CadTransmittalResult result = null;

                    void Write(IProgress<double> share, CancellationToken stop) =>
                        result = transmittal.Write(files, path, share, stop);

                    // The window runs it so that Esc stops it; a routine or a program waits for it here.
                    Action<IProgress<double>, CancellationToken> work = Write;

                    if (!c.Session.FileDialogs || !c.Session.Request("ETRANSMITRUN", c.Document, work))
                    {
                        Write(meter, CancellationToken.None);
                    }

                    foreach (CadTransmittalFile file in files.Where(f => !f.IsFound))
                    {
                        c.Write("Not found: " + file.Reference);
                    }

                    foreach (string change in result.Changes)
                    {
                        c.Write(change);
                    }

                    c.Write("Transmittal created: " + result.ZipPath + ".");
                }
            });
        }

        /// <summary>Does a step of ETRANSMIT that reads or writes files; a failure is said, and false.</summary>
        private static bool TryTransmittal(CadCommandContext c, Action step)
        {
            try
            {
                step();
                return true;
            }
            catch (OperationCanceledException)
            {
                c.Write("The transmittal was canceled.");
                c.Session.LeaveNoStep();
                return false;
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is InvalidOperationException
                    || e is NotSupportedException
                    || e is ArgumentException
                    || e is FormatException
                )
            {
                GeometryHelperLog.Warn("ETRANSMIT: the transmittal was not made.", e);
                c.Write("Transmittal creation failed. " + e.Message);
                return false;
            }
        }
    }
}
