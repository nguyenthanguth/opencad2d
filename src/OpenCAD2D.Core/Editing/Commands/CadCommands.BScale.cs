using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// BSCALE, PSBSCALE and PSTSCALE, the Express Tools commands: block references scaled about their own insertion points,
    /// and texts to a height on the sheet.
    /// </summary>
    internal static partial class CadCommands
    {
        private const string BScaleModeKey = "bscale.mode";
        private const string BScaleRelativeKey = "bscale.relative";
        private const string BScaleAbsoluteKey = "bscale.absolute";
        private const string PsBScaleModeKey = "psbscale.mode";
        private const string PsBScaleKey = "psbscale.scale";
        private const string PsBScaleApplication = "ACET-PSBSCALE";
        private const string PsTScaleModeKey = "pstscale.mode";
        private const string PsTScaleHeightKey = "pstscale.height";
        private const string PsTScaleBaseKey = "pstscale.base";
        private const string PsTScaleApplication = "ACET-PSTSCALE";
        private static readonly string[] PsTScaleBases =
        {
            "Existing",
            "Start",
            "Center",
            "Middle",
            "Right",
            "TL",
            "TC",
            "TR",
            "ML",
            "MC",
            "MR",
            "BL",
            "BC",
            "BR",
        };
        private static readonly string[] BScaleModes = { "Absolute", "Relative" };
        private static readonly string[] PsScaleModes = { "Set", "Update" };

        /// <summary>
        /// BSCALE: the scale factors of the block references selected made final (Absolute) or multiplied (Relative), each
        /// about its own insertion point, its attributes carried with it. An insert at 2 with an attribute 4 high, scaled by
        /// 2, 3 and 1, is at 4, 6 and 2, its attribute 12 high at a width factor of 0.667.
        /// </summary>
        private static IEnumerable<CadPrompt> BScale(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), e =>
                    e is DxfBlockReference
                )
            )
            {
                yield return prompt;
            }

            List<DxfBlockReference> inserts = SelectedInserts(c);

            if (inserts.Count == 0)
            {
                yield break;
            }

            int mode = (int)c.Remembered(BScaleModeKey, 1.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.bscale.specify-type-of-scaling"),
                BScaleModes,
                BScaleModes[mode]
            );
            mode = Chosen(c, BScaleModes, mode);

            if (mode < 0)
            {
                yield break;
            }

            c.Remember(BScaleModeKey, mode);
            var factors = new double[3];

            foreach (
                CadPrompt prompt in ScaleFactorPrompts(
                    c,
                    mode == 1 ? BScaleRelativeKey : BScaleAbsoluteKey,
                    mode == 1 ? CadTexts.Get("cmd.bscale.x-scale-factor") : CadTexts.Get("cmd.bscale.absolute-x-scale"),
                    mode == 1
                        ? CadTexts.Prompt("cmd.bscale.y-scale-factor", null, "<use X scale factor>")
                        : CadTexts.Prompt("cmd.bscale.absolute-y-scale", null, "<use X scale>"),
                    mode == 1
                        ? CadTexts.Prompt("cmd.bscale.z-scale-factor", null, "<use X scale factor>")
                        : CadTexts.Prompt("cmd.bscale.absolute-z-scale", null, "<use X scale>"),
                    factors
                )
            )
            {
                yield return prompt;
            }

            if (factors[0] > 0.0)
            {
                bool relative = mode == 1;
                ScaleInserts(c, inserts, insert =>
                {
                    GeoVector3 now = insert.ScaleFactors;
                    return relative
                        ? new GeoVector3(now.X * factors[0], now.Y * factors[1], now.Z * factors[2])
                        : new GeoVector3(factors[0], factors[1], factors[2]);
                });
            }
        }

        /// <summary>
        /// PSBSCALE: the scale of block references relative to paper space, kept in their extended data (Set), and applied
        /// for the current viewport (Set and Update). A block set at 1 and updated in a viewport at 1:50 is inserted at 50; an
        /// annotative one takes it at the current annotation scale alone.
        /// </summary>
        private static IEnumerable<CadPrompt> PsBScale(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), e =>
                    e is DxfBlockReference
                )
            )
            {
                yield return prompt;
            }

            List<DxfBlockReference> inserts = SelectedInserts(c);

            if (inserts.Count == 0)
            {
                yield break;
            }

            int mode = (int)c.Remembered(PsBScaleModeKey, 0.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.bscale.update-or-set-paper-space-scale"),
                PsScaleModes,
                PsScaleModes[mode]
            );
            mode = Chosen(c, PsScaleModes, mode);

            if (mode < 0)
            {
                yield break;
            }

            c.Remember(PsBScaleModeKey, mode);
            c.OpenUndoStep();

            if (mode == 0)
            {
                var factors = new double[3];

                foreach (
                    CadPrompt prompt in ScaleFactorPrompts(
                        c,
                        PsBScaleKey,
                        CadTexts.Get("cmd.bscale.x-scale-factor-relative-to-paper"),
                        CadTexts.Prompt("cmd.bscale.y-scale-factor-relative-to-paper", null, "<use X scale factor>"),
                        CadTexts.Prompt("cmd.bscale.z-scale-factor-relative-to-paper", null, "<use X scale factor>"),
                        factors
                    )
                )
                {
                    yield return prompt;
                }

                if (!(factors[0] > 0.0))
                {
                    yield break;
                }

                c.Apply(
                    inserts
                        .Select(i => new CadEditRecord(CadEditRecordKind.PropertyChanged, i.Handle, "XData"))
                        .ToList(),
                    s =>
                    {
                        foreach (DxfBlockReference insert in inserts)
                        {
                            insert.XData = new[]
                            {
                                new DxfTypedValue(1001, PsBScaleApplication),
                                new DxfTypedValue(1041, factors[0].ToString("R", CultureInfo.InvariantCulture)),
                                new DxfTypedValue(1041, factors[1].ToString("R", CultureInfo.InvariantCulture)),
                                new DxfTypedValue(1041, factors[2].ToString("R", CultureInfo.InvariantCulture)),
                            };
                        }
                    }
                );
            }

            if (!TryPaperScale(c, out double model))
            {
                yield break;
            }

            var updated = new Dictionary<string, GeoVector3>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockReference insert in inserts)
            {
                IReadOnlyList<DxfTypedValue> data = insert.GetXDataForApplication(PsBScaleApplication);
                List<double> stored = data
                    ?.Where(v => v.TypeCode == 1041)
                    .Select(v => Convert.ToDouble(v.Value, CultureInfo.InvariantCulture))
                    .ToList();

                if (stored != null && stored.Count >= 3 && stored.Take(3).All(f => f > 0.0))
                {
                    updated[insert.Handle] = new GeoVector3(stored[0] * model, stored[1] * model, stored[2] * model);
                }
            }

            ScaleInserts(c, inserts.Where(i => updated.ContainsKey(i.Handle)).ToList(), i => updated[i.Handle], true);
        }

        /// <summary>
        /// PSTSCALE: the height of texts on the sheet, kept in their extended data (Set), and applied for the current viewport
        /// (Set and Update) about the point named. A text set 2.5 high and updated in a viewport at 1:50 is 125 high.
        /// </summary>
        private static IEnumerable<CadPrompt> PsTScale(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(
                    CadPrompt.ForSelection().WhenFound(c.ReportLocked).LeavingOutLocked(),
                    IsText
                )
            )
            {
                yield return prompt;
            }

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            List<DxfEntity> texts = TextsOf(c, c.Input.Handles).Select(h => c.Document.FindEntity(h)).ToList();

            if (texts.Count == 0)
            {
                yield break;
            }

            int mode = (int)c.Remembered(PsTScaleModeKey, 0.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.bscale.update-or-set-paper-space-text"),
                PsScaleModes,
                PsScaleModes[mode]
            );
            mode = Chosen(c, PsScaleModes, mode);

            if (mode < 0)
            {
                yield break;
            }

            c.Remember(PsTScaleModeKey, mode);
            double height = 0.0;

            if (mode == 0)
            {
                double kept = c.Remembered(PsTScaleHeightKey, TextSize(c));

                do
                {
                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.bscale.specify-desired-text-height-in-paper"),
                            null,
                            null,
                            Length(c, kept)
                        )
                        .Refusing(CadTexts.Get("cmd.common.requires-distance-or-two-points"));
                } while (NotPositive(c));

                height = c.Input.Kind == CadInputKind.Number ? c.Input.Number : kept;

                if (!(height > 0.0))
                {
                    yield break;
                }

                c.Remember(PsTScaleHeightKey, height);
            }

            int chosen = (int)c.Remembered(PsTScaleBaseKey, 0.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.bscale.specify-justification-to-use-as-base"),
                PsTScaleBases,
                PsTScaleBases[chosen]
            );
            chosen = Chosen(c, PsTScaleBases, chosen);

            if (chosen < 0)
            {
                yield break;
            }

            c.Remember(PsTScaleBaseKey, chosen);
            string option = PsTScaleBases[chosen] == "Start" ? "Left" : PsTScaleBases[chosen];
            c.OpenUndoStep();

            if (mode == 0)
            {
                c.Apply(
                    texts.Select(t => new CadEditRecord(CadEditRecordKind.PropertyChanged, t.Handle, "XData")).ToList(),
                    s =>
                    {
                        foreach (DxfEntity text in texts)
                        {
                            text.XData = new[]
                            {
                                new DxfTypedValue(1001, PsTScaleApplication),
                                new DxfTypedValue(1041, height.ToString("R", CultureInfo.InvariantCulture)),
                            };
                        }
                    }
                );
            }

            if (!TryPaperScale(c, out double model))
            {
                yield break;
            }

            var jobs = new List<TextScaling>();

            foreach (DxfEntity text in texts)
            {
                DxfTypedValue? stored = text.GetXDataForApplication(PsTScaleApplication)
                    ?.Where(v => v.TypeCode == 1041)
                    .Select(v => (DxfTypedValue?)v)
                    .FirstOrDefault();
                // Of an annotative text the height the sheet sees is that of the words shown; the scaling moves every scale.
                double now = text is DxfMText words
                    ? ShownWords(c.Document, words).TextHeight
                    : ShownText(c.Document, (DxfDBText)text).Height;

                if (stored == null || !(now > 0.0))
                {
                    continue;
                }

                double wanted = Convert.ToDouble(stored.Value.Value, CultureInfo.InvariantCulture) * model;
                GeoPoint3? held = wanted > 0.0 ? ScaleBase(c, text, option) : null;

                if (held.HasValue)
                {
                    jobs.Add(
                        new TextScaling
                        {
                            Handle = text.Handle,
                            Base = held.Value,
                            Factor = wanted / now,
                        }
                    );
                }
            }

            ScaleTexts(c, jobs);
        }

        // The model units one unit of the sheet shows in the viewport worked through; 1 on the paper.
        private static bool TryPaperScale(CadCommandContext c, out double model)
        {
            DxfViewport viewport = c.Document.ActiveViewport;
            model = 1.0;

            if (viewport == null)
            {
                if (c.Document.CurrentSpace.IsModel)
                {
                    c.Write(CadTexts.Get("cmd.bscale.update-not-allowed-in-model-tab"));
                    return false;
                }

                return true;
            }

            if (viewport.PerspectiveOn)
            {
                c.Write(CadTexts.Get("cmd.bscale.update-cannot-be-performed-in-a"));
                return false;
            }

            model = viewport.ViewHeight / viewport.Height;
            return model > 0.0 && !double.IsInfinity(model);
        }

        // X, then Y and Z, or each of the three with XYZ; leaves factors[0] at nought where the command is to end.
        private static IEnumerable<CadPrompt> ScaleFactorPrompts(
            CadCommandContext c,
            string key,
            string first,
            string second,
            string third,
            double[] factors
        )
        {
            double kept = c.Remembered(key, 1.0);
            string places = "F" + Math.Max(0, Math.Min(8, (int)c.Database.Luprec));
            string offered = kept.ToString(places, CultureInfo.InvariantCulture);
            var each = new double[3];
            bool apart = false;

            for (int axis = 0; axis < 3; )
            {
                string message =
                    axis == 0 ? first
                    : axis == 1 ? second
                    : third;
                yield return CadPrompt.ForDistance(
                    message,
                    keywords: axis == 0 && !apart ? new[] { "Xyz" } : null,
                    defaultValue: axis == 0 ? offered : null
                );

                if (c.Input.IsNone)
                {
                    each[axis] = axis == 0 ? kept : each[0];
                }
                else if (c.Input.Is("Xyz"))
                {
                    apart = true;
                    continue;
                }
                else if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }
                else if (c.Input.Number > 0.0)
                {
                    each[axis] = c.Input.Number;
                }
                else
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                // Without XYZ Z is X, and only Y is asked after X.
                if (axis == 1 && !apart)
                {
                    each[2] = each[0];
                    break;
                }

                axis++;
            }

            c.Remember(key, each[0]);
            Array.Copy(each, factors, 3);
        }

        private static List<DxfBlockReference> SelectedInserts(CadCommandContext c) =>
            c.Selected.Select(h => c.Document.FindEntity(h)).OfType<DxfBlockReference>().ToList();

        // Writes each insert's new factors; the library carries its attributes by the same change about its insertion point.
        private static void ScaleInserts(
            CadCommandContext c,
            List<DxfBlockReference> inserts,
            Func<DxfBlockReference, GeoVector3> factorsOf,
            bool shownAlone = false
        )
        {
            if (inserts.Count == 0)
            {
                return;
            }

            c.Apply(
                inserts.Select(i => new CadEditRecord(CadEditRecordKind.PropertyChanged, i.Handle, "Scale")).ToList(),
                s =>
                {
                    using (new Lisp.LispActiveX.MeasuringScope(s.Document))
                    {
                        foreach (DxfBlockReference insert in inserts)
                        {
                            GeoVector3 factors = factorsOf(insert);

                            if (!shownAlone || !CadPropertyEditor.ScaleShownInsert(s.Document, insert, factors))
                            {
                                insert.ScaleFactors = factors;
                            }
                        }
                    }
                }
            );
        }
    }
}
