using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands that repair a drawing: RECOVER, which opens a damaged file as a new document of what could be read, and
    /// AUDIT, which checks the drawing shown and fixes it where asked, one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// RECOVER: with FILEDIA 1 asks the window's Select File dialog (GETFILED); with FILEDIA 0 or no dialog handler,
        /// prompts "Enter name of drawing to open &lt;file&gt;:", appends .dwg when no extension is given, prints
        /// "Cannot find the specified drawing file." and re-prompts until an existing file is named or Esc cancels. Opens
        /// what could be recovered as a new document "plan.dxf (recovered)" and writes the presenter's audit summary.
        /// </summary>
        private static IEnumerable<CadPrompt> Recover(CadCommandContext c)
        {
            string offered = c.Document.HasFile ? c.Document.FileName : null;
            string name = null;

            if (c.Session.FileDialogs)
            {
                CadUiRequestEventArgs asked = c.Session.Ask(
                    "GETFILED",
                    c.Document,
                    new CadGetFileRequest("Select File", offered ?? string.Empty, "dwg;dxf", 4)
                );

                if (asked.Handled)
                {
                    if (string.IsNullOrWhiteSpace(asked.Answer))
                    {
                        yield break;
                    }

                    name = asked.Answer.Trim().Trim('"');

                    if (!FileThere(c, CadSettingsFile.LongIfNeeded(name)))
                    {
                        c.Write("Cannot find the specified drawing file.");
                        yield break;
                    }
                }
            }

            if (name == null)
            {
                while (true)
                {
                    yield return CadPrompt.ForString("Enter name of drawing to open", offered);
                    string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                    if (typed.Length == 0)
                    {
                        if (string.IsNullOrEmpty(offered))
                        {
                            yield break;
                        }

                        typed = offered;
                    }

                    string resolved = CadDataSource.Resolve(typed, c.Document.DrawingFolder) ?? typed;

                    if (string.IsNullOrEmpty(Path.GetExtension(resolved)))
                    {
                        resolved += ".dwg";
                    }

                    if (!FileThere(c, CadSettingsFile.LongIfNeeded(resolved)))
                    {
                        c.Write("Cannot find the specified drawing file.");
                        continue;
                    }

                    name = resolved;
                    break;
                }
            }

            CadDocument recovered;
            DxfRepairReport report;

            try
            {
                using CadProgressMeter meter = c.LongWork("Recovering " + CadSettingsFile.FileNameOf(name));
                CadDocument opened = null;
                DxfRepairReport found = null;
                RunHeard(c, meter, stop => opened = CadRecovery.Open(name, meter.Part(0.0, 1.0), stop, out found));
                (recovered, report) = (opened, found);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is FormatException
                )
            {
                c.Write("Cannot recover \"" + name + "\": " + exception.Message);
                yield break;
            }

            WriteAuditReport(c, recovered.Database, report);

            foreach (string line in recovered.ReadLosses)
            {
                c.Write(line);
            }

            if (CadRecovery.NothingRecovered(report))
            {
                c.Write("Nothing could be recovered of \"" + name + "\".");
                yield break;
            }

            string full = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(name));

            if (!c.Session.Request("RECOVER", recovered, full))
            {
                c.Write("The recovered drawing " + recovered.Title + " is shown by the window.");
            }
        }

        /// <summary>
        /// Writes the audit summary (Auditing Header, Tables, Entities Pass 1/2, Blocks with the blocks that insert themselves as
        /// AutoCAD words them, AcDsRecords, repair lines up to <see cref="CadRecovery.Shown"/>, total errors/fixed and erased
        /// count) matching AUDIT and reused by RECOVER.
        /// </summary>
        private static void WriteAuditReport(CadCommandContext c, DxfDatabase database, DxfRepairReport report)
        {
            // AutoCAD counts the objects a hundred at a time: 100 on a blank drawing, 200 with 150 lines more (the count here is the
            // presenter's own, which is not AutoCAD's).
            string counted = (Math.Max(1, (database.ApproxNumObjects + 99) / 100) * 100)
                .ToString(CultureInfo.InvariantCulture)
                .PadRight(8);
            int blocks = database.BlockTable.Count(b => !b.IsLayout);
            c.Write("Auditing Header");
            c.Write("Auditing Tables");
            c.Write("Auditing Entities Pass 1");
            c.Write("Pass 1 " + counted + "objects audited");
            c.Write("Auditing Entities Pass 2");
            c.Write("Pass 2 " + counted + "objects audited");
            c.Write("Auditing Blocks");

            // The blocks that insert themselves are told under "Auditing Blocks", before the count of blocks, as AutoCAD 2021 tells
            // them; every other repair after "Auditing AcDsRecords". The first Shown of the report are told, and what was lost.
            List<DxfRepair> told = CadRecovery.Told(report);

            foreach (DxfRepair repair in told)
            {
                if (repair.Kind == DxfRepairKind.SelfReferencingBlock)
                {
                    WriteSelfReferencing(c, repair);
                }
            }

            c.Write(" " + blocks.ToString(CultureInfo.InvariantCulture).PadRight(8) + "Blocks audited");
            c.Write("Auditing AcDsRecords");

            foreach (DxfRepair repair in told)
            {
                if (repair.Kind != DxfRepairKind.SelfReferencingBlock)
                {
                    c.Write(repair.Message);
                }
            }

            if (report.Count > told.Count)
            {
                c.Write((report.Count - told.Count).ToString(CultureInfo.InvariantCulture) + " more in the log.");
            }

            c.Write(
                "Total errors found "
                    + report.Count.ToString(CultureInfo.InvariantCulture)
                    + " fixed "
                    + report.FixedCount.ToString(CultureInfo.InvariantCulture)
            );
            // The entities erased for a number that is not finite, and the objects a damaged DWG could not give.
            c.Write("Erased " + report.ErasedCount.ToString(CultureInfo.InvariantCulture) + " objects");
        }

        /// <summary>
        /// The lines AutoCAD 2021 writes under "Auditing Blocks" for blocks that insert themselves: "Blocks are self referencing",
        /// a line <c>Block "A" references block "B"</c> for each step of the path walked, and, where the INSERT was replaced,
        /// <c>The reference to block "B" from block "A" will be deleted</c> (the block the closing INSERT stands in first, as
        /// AutoCAD words it). An anonymous block is named without its number: <c>*U</c> for <c>*U12</c>.
        /// </summary>
        private static void WriteSelfReferencing(CadCommandContext c, DxfRepair loop)
        {
            IReadOnlyList<string> path = loop.BlockPath;
            c.Write("Blocks are self referencing");

            for (int i = 0; i + 1 < path.Count; i++)
            {
                c.Write(
                    "Block \""
                        + DxfBlockLoops.Said(path[i])
                        + "\" references block \""
                        + DxfBlockLoops.Said(path[i + 1])
                        + "\""
                );
            }

            if (loop.IsFixed)
            {
                c.Write(
                    "The reference to block \""
                        + DxfBlockLoops.Said(path[path.Count - 2])
                        + "\" from block \""
                        + DxfBlockLoops.Said(path[path.Count - 1])
                        + "\" will be deleted"
                );
            }
        }

        /// <summary>
        /// AUDIT: "Fix any errors detected? [Yes/No] &lt;N&gt;:", then AutoCAD 2021's report, "Auditing Header", "Auditing Tables",
        /// "Auditing Entities Pass 1" and the objects it counted, a hundred at a time, "Pass 1 100     objects audited", Pass 2 the
        /// same, "Auditing Blocks" with the blocks that insert themselves as AutoCAD words them ("Blocks are self referencing",
        /// <c>Block "A" references block "A"</c> and, with Yes, <c>The reference to block "A" from block "A" will be deleted</c>)
        /// and the blocks audited, "Auditing AcDsRecords", each other error the presenter found as
        /// <see cref="DxfDatabase.Audit(bool)"/> words it, "Total errors found 1 fixed 0" and "Erased 0 objects". With Yes, what can be
        /// fixed is fixed as one undo step; the INSERT that closes a loop of blocks is replaced by a text, as AutoCAD does.
        /// </summary>
        /// <summary>
        /// Runs a part of a long work that only reads, which the window runs off its thread so that the panel moves and Esc is
        /// heard meanwhile; a routine or a program waits for it here. Throws where the work was stopped, when the part has ended.
        /// </summary>
        private static void RunHeard(CadCommandContext c, CadProgressMeter meter, Action<CancellationToken> part)
        {
            var request = new CadLongRunRequest(meter, part);

            if (!c.Session.FileDialogs || !c.Session.Request("LONGRUN", c.Document, request))
            {
                part(meter.Token);
            }

            meter.ThrowIfCancelled();
        }

        private static IEnumerable<CadPrompt> Audit(CadCommandContext c)
        {
            yield return CadPrompt
                .ForKeyword("Fix any errors detected?", new[] { "Yes", "No" }, "N")
                .Refusing("Yes or No, please.");

            if (c.Input.Kind != CadInputKind.Keyword && !c.Input.IsNone)
            {
                yield break;
            }

            DxfRepairReport report = null;
            bool fix = c.Input.Is("Yes");

            using (CadProgressMeter meter = c.LongWork("Auditing " + c.Document.Title))
            {
                // With Yes the drawing is audited twice, each half of the meter: to see what there is, then to fix it.
                double first = fix ? 0.5 : 1.0;
                RunHeard(c, meter, stop => report = c.Database.Audit(false, meter.Part(0.0, first), stop));

                // Only what the audit fixes in place makes an undo step: an INSERT of no block, a handle two records have and the
                // like are told, and RECOVER fixes the second.
                if (
                    fix
                    && report.Repairs.Any(r =>
                        r.Kind >= DxfRepairKind.BadNumber && r.Kind <= DxfRepairKind.WrongLoopCount
                        || (r.Kind >= DxfRepairKind.MissingLayer && r.Kind <= DxfRepairKind.MissingDimStyle)
                        || r.Kind == DxfRepairKind.BrokenDictionaryEntry
                        || r.Kind == DxfRepairKind.SelfReferencingBlock
                    )
                )
                {
                    CadEditResult result = c.Apply(
                        new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Audit", null, null) },
                        s =>
                        {
                            report = s.Database.Audit(true, meter.Part(first, 1.0), meter.Token);
                            meter.ThrowIfCancelled();
                        }
                    );

                    if (!result.Succeeded)
                    {
                        meter.Token.ThrowIfCancellationRequested();
                        yield break;
                    }
                }
            }

            WriteAuditReport(c, c.Database, report);
        }
    }
}
