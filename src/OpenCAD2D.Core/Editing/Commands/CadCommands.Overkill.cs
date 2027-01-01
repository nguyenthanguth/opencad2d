using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenCAD2D
{
    /// <summary>
    /// OVERKILL and -OVERKILL as AutoCAD 2021 asks them (probed through its console): the objects, then the settings, then the
    /// deletion of duplicates and of overlaps, written as "1 duplicate(s) deleted" and "2 overlapping object(s) or segment(s)
    /// deleted". The window's Delete Duplicate Objects dialog sets the settings; with no window, and for -OVERKILL, they are
    /// changed through the options. The settings stay with the session from one run to the next, as AutoCAD keeps them.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] OverkillKeywords =
        {
            "Done",
            "Ignore",
            "tOlerance",
            "optimize Plines",
            "combine parTial overlap",
            "combine Endtoend",
            "Associativity",
        };

        private static readonly KeyValuePair<string, CadOverkillIgnore>[] OverkillIgnoreChoices =
        {
            new KeyValuePair<string, CadOverkillIgnore>("None", CadOverkillIgnore.None),
            new KeyValuePair<string, CadOverkillIgnore>("All", CadOverkillIgnore.All),
            new KeyValuePair<string, CadOverkillIgnore>("Color", CadOverkillIgnore.Color),
            new KeyValuePair<string, CadOverkillIgnore>("LAyer", CadOverkillIgnore.Layer),
            new KeyValuePair<string, CadOverkillIgnore>("Ltype", CadOverkillIgnore.Linetype),
            new KeyValuePair<string, CadOverkillIgnore>("ltScale", CadOverkillIgnore.LinetypeScale),
            new KeyValuePair<string, CadOverkillIgnore>("LWeight", CadOverkillIgnore.Lineweight),
            new KeyValuePair<string, CadOverkillIgnore>("Thickness", CadOverkillIgnore.Thickness),
            new KeyValuePair<string, CadOverkillIgnore>("TRansparency", CadOverkillIgnore.Transparency),
            new KeyValuePair<string, CadOverkillIgnore>("plotSTyle", CadOverkillIgnore.PlotStyle),
            new KeyValuePair<string, CadOverkillIgnore>("Material", CadOverkillIgnore.Material),
        };

        private static readonly string[] OverkillIgnoreKeywords = Array.ConvertAll(OverkillIgnoreChoices, choice =>
            choice.Key
        );

        private static IEnumerable<CadPrompt> OverkillDialog(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            var request = new CadOverkillRequest(c.Session.Overkill.Clone(), c.Selected.Count);

            if (!c.Session.Request("OVERKILL", c.Document, request))
            {
                foreach (CadPrompt prompt in OverkillOptions(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (request.Action == CadDialogAction.Ok)
            {
                c.Session.Overkill = request.Settings;
                OverkillRun(c, request.Settings);
            }
        }

        private static IEnumerable<CadPrompt> OverkillTyped(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            foreach (CadPrompt prompt in OverkillOptions(c))
            {
                yield return prompt;
            }
        }

        /// <summary>The settings shown and the options offered until Done, then the run; the settings kept for the session once it is made.</summary>
        private static IEnumerable<CadPrompt> OverkillOptions(CadCommandContext c)
        {
            CadOverkillSettings settings = c.Session.Overkill.Clone();

            while (true)
            {
                c.Write(CadTexts.Format("cmd.overkill.current-settings", settings.Describe()));
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.overkill.enter-an-option-to-change"),
                    OverkillKeywords,
                    "done"
                );

                if (c.Input.Is("Done") || c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.Is("Ignore"))
                {
                    c.Write(CadTexts.Get("cmd.overkill.specify-properties-to-ignore-when-comparing"));
                    yield return CadPrompt.ForKeyword(
                        string.Empty,
                        OverkillIgnoreKeywords,
                        CadOverkillSettings.IgnoreWords(settings.Ignore)
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        foreach (KeyValuePair<string, CadOverkillIgnore> choice in OverkillIgnoreChoices)
                        {
                            if (c.Input.Is(choice.Key))
                            {
                                settings.Ignore = choice.Value;
                                break;
                            }
                        }
                    }
                }
                else if (c.Input.Is("tOlerance"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.overkill.specify-tolerance-for-object-comparison-precision"),
                                null,
                                null,
                                settings.Tolerance.ToString("0.000000", CultureInfo.InvariantCulture)
                            )
                            .AcceptingText();

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            c.Write(CadTexts.Get("cmd.common.requires-numeric-value"));
                            c.Write(CadTexts.Get("cmd.overkill.the-tolerance-value-must-be-numeric"));
                            continue;
                        }

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            if (c.Input.Number < 0.0)
                            {
                                c.Write(CadTexts.Get("cmd.overkill.the-tolerance-value-must-be-numeric"));
                                continue;
                            }

                            settings.Tolerance = c.Input.Number;
                        }

                        break;
                    }
                }
                else if (c.Input.Is("optimize Plines"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForKeyword(
                            CadTexts.Get("cmd.overkill.optimize-segments-within-plines"),
                            new[] { "segment wiDth", "Break polyline", "Yes", "No" },
                            settings.OptimizePolylines ? "Yes" : "No"
                        );

                        if (c.Input.Is("segment wiDth"))
                        {
                            yield return CadPrompt.ForKeyword(
                                CadTexts.Get("cmd.overkill.ignore-segment-widths"),
                                new[] { "Yes", "No" },
                                settings.IgnorePolylineWidths ? "Yes" : "No"
                            );
                            settings.IgnorePolylineWidths = YesNo(c, settings.IgnorePolylineWidths);
                            continue;
                        }

                        if (c.Input.Is("Break polyline"))
                        {
                            yield return CadPrompt.ForKeyword(
                                CadTexts.Get("cmd.overkill.break-polylines"),
                                new[] { "Yes", "No" },
                                settings.DoNotBreakPolylines ? "No" : "Yes"
                            );
                            settings.DoNotBreakPolylines = !YesNo(c, !settings.DoNotBreakPolylines);
                            continue;
                        }

                        settings.OptimizePolylines = YesNo(c, settings.OptimizePolylines);
                        break;
                    }
                }
                else if (c.Input.Is("combine parTial overlap"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.overkill.combine-co-linear-objects-that-partially"),
                        new[] { "Yes", "No" },
                        settings.CombinePartialOverlaps ? "Yes" : "No"
                    );
                    settings.CombinePartialOverlaps = YesNo(c, settings.CombinePartialOverlaps);
                }
                else if (c.Input.Is("combine Endtoend"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.overkill.combine-co-linear-objects-when-aligned"),
                        new[] { "Yes", "No" },
                        settings.CombineEndToEnd ? "Yes" : "No"
                    );
                    settings.CombineEndToEnd = YesNo(c, settings.CombineEndToEnd);
                }
                else if (c.Input.Is("Associativity"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.overkill.maintain-associative-objects"),
                        new[] { "Yes", "No" },
                        settings.MaintainAssociativity ? "Yes" : "No"
                    );
                    settings.MaintainAssociativity = YesNo(c, settings.MaintainAssociativity);
                }
            }

            c.Session.Overkill = settings;
            OverkillRun(c, settings);
        }

        /// <summary>A Yes or No answered, the value kept where Enter took the default.</summary>
        private static bool YesNo(CadCommandContext c, bool current) =>
            c.Input.Is("Yes") ? true
            : c.Input.Is("No") ? false
            : current;

        /// <summary>Runs OVERKILL over the objects selected and writes what it deleted, as AutoCAD does.</summary>
        private static void OverkillRun(CadCommandContext c, CadOverkillSettings settings)
        {
            CadOverkillResult result = CadOverkill.Run(c, c.Selected, settings);

            c.Write(CadTexts.Plural("cmd.overkill.duplicate-s-deleted", result.Duplicates));

            if (settings.CombinePartialOverlaps || settings.CombineEndToEnd)
            {
                c.Write(CadTexts.Plural("cmd.overkill.overlapping-object-s-or-segment-s", result.Overlaps));
            }

            foreach (string notice in result.Notices)
            {
                c.Write(notice);
            }
        }
    }
}
