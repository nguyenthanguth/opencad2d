using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenCAD2D
{
    /// <summary>
    /// TIME: shows the time now and the times of the drawing as AutoCAD 2021 writes them (when it was made and last saved, the
    /// time it has been edited in all, the user's elapsed timer and the time left to the next autosave), then asks "Enter option
    /// [Display/ON/OFF/Reset]:" until Esc or Enter. Display shows them again; ON and OFF start and stop the elapsed timer; Reset
    /// sets it to nought. The times read as the variables TDCREATE, TDUCREATE, TDUPDATE, TDUUPDATE, TDINDWG and TDUSRTIMER.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Time(CadCommandContext c)
        {
            ShowTimes(c);

            while (true)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.time.enter-option"),
                    new[] { "Display", "ON", "OFF", "Reset" }
                );
                CadDocumentTimes times = c.Document.Times;

                if (c.Input.Is("Display"))
                {
                    ShowTimes(c);
                }
                else if (c.Input.Is("ON"))
                {
                    times.SetTimer(true);
                    c.Write(CadTexts.Get("cmd.time.timer-on"));
                }
                else if (c.Input.Is("OFF"))
                {
                    times.SetTimer(false);
                    c.Write(CadTexts.Get("cmd.time.timer-off"));
                }
                else if (c.Input.Is("Reset"))
                {
                    times.ResetTimer();
                    c.Write(CadTexts.Get("cmd.time.timer-reset-to-zero"));
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>The display of TIME: a blank line, the time now, the times of the drawing, a blank line.</summary>
        private static void ShowTimes(CadCommandContext c)
        {
            CadDocumentTimes times = c.Document.Times;
            int minutes = 10;
            CadSystemVariable saveTime = c.Session.Registry.FindVariable("SAVETIME");

            if (
                saveTime != null
                && int.TryParse(
                    saveTime.GetValue(c.Session),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int interval
                )
                && interval >= 0
            )
            {
                minutes = interval;
            }

            TimeSpan? autosave = minutes > 0 ? times.NextAutosave(minutes) : null;
            c.Write(string.Empty);
            c.Write(
                TimeLine(string.Empty, CadTexts.Get("cmd.time.current-time"), CadDocumentTimes.Show(times.Clock()))
            );
            c.Write(CadTexts.Get("cmd.time.times-for-this-drawing"));
            c.Write(TimeLine("  ", CadTexts.Get("cmd.time.created"), CadDocumentTimes.Show(times.Created)));
            c.Write(TimeLine("  ", CadTexts.Get("cmd.time.last-updated"), CadDocumentTimes.Show(times.Updated)));
            c.Write(TimeLine("  ", CadTexts.Get("cmd.time.total-editing-time"), CadDocumentTimes.Show(times.Editing)));
            c.Write(
                TimeLine(
                    "  ",
                    times.TimerRunning
                        ? CadTexts.Get("cmd.time.elapsed-timer-on")
                        : CadTexts.Get("cmd.time.elapsed-timer-off"),
                    CadDocumentTimes.Show(times.Timer)
                )
            );
            c.Write(
                TimeLine(
                    "  ",
                    CadTexts.Get("cmd.time.next-automatic-save-in"),
                    minutes == 0 ? CadTexts.Get("cmd.time.disabled")
                        : autosave.HasValue ? CadDocumentTimes.Show(autosave.Value)
                        : CadTexts.Get("cmd.time.no-modifications-yet")
                )
            );
            c.Write(string.Empty);
        }

        /// <summary>A label padded to the column the values of TIME start at.</summary>
        private static string TimeLine(string indent, string label, string value) =>
            CadTexts.Join(indent, label, new string(' ', Math.Max(0, 26 - indent.Length - label.Length)) + value);
    }
}
