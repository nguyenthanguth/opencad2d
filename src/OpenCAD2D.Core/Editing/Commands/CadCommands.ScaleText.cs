using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    internal static partial class CadCommands
    {
        /// <summary>A text SCALETEXT scales: its handle, the point it is scaled about and the factor.</summary>
        private sealed class TextScaling
        {
            public string Handle { get; set; }

            public GeoPoint3 Base { get; set; }

            public double Factor { get; set; }
        }

        /// <summary>
        /// SCALETEXT: "Select objects:", "Enter a base point option for scaling [Existing/Left/Center/Middle/Right/TL/TC/TR/ML/MC/MR/BL/BC/BR]
        /// &lt;Existing&gt;:", then "Specify new model height or [Paper height/Match object/Scale factor] &lt;2.5000&gt;:". Each
        /// text is scaled about its own base point to the height asked, to the height of the text picked by Match object, or
        /// by the factor of Scale factor (with Reference); Paper height asks the height on the sheet of an annotative text and
        /// leaves the others alone, as "n non-annotative objects ignored". The base point and the height are kept for the
        /// next run, as AutoCAD keeps them. Ends with "n objects changed", all of it one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ScaleText(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(
                    CadPrompt
                        .ForSelection()
                        .WhenFound(c.ReportLocked)
                        .LeavingOutLocked()
                        .Filtering(IsTextOrAttributed, gather: true),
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

            List<string> texts = TextsOf(c, c.Input.Handles);

            if (texts.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.scale-text.enter-a-base-point-option-for"),
                ScaleTextBases,
                ScaleTextBases[(int)c.Remembered("scaletext.base", 0.0)]
            );

            int chosen = Array.IndexOf(ScaleTextBases, c.Input.Text);

            if (chosen < 0)
            {
                yield break;
            }

            c.Remember("scaletext.base", chosen);
            string option = ScaleTextBases[chosen];

            // How the new size is given: a model height (1), a paper height (2), the height of a text picked (3) or a factor (4).
            int how;
            double value;

            while (true)
            {
                yield return CadPrompt
                    .ForDistance(
                        CadTexts.Get("cmd.scale-text.specify-new-model-height"),
                        null,
                        new[] { "Paper height", "Match object", "Scale factor" },
                        Length(c, c.Remembered("scaletext.height", TextSize(c)))
                    )
                    .Refusing(CadTexts.Get("cmd.common.requires-distance-points-or-option"));

                if (c.Input.Is("Paper height"))
                {
                    do
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.scale-text.specify-new-paper-height"),
                                null,
                                null,
                                Length(c, c.Remembered("scaletext.height", TextSize(c)))
                            )
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-two-points"));
                    } while (NotPositive(c));

                    how = 2;
                    value =
                        c.Input.Kind == CadInputKind.Number
                            ? c.Input.Number
                            : c.Remembered("scaletext.height", TextSize(c));

                    if (value > 0.0)
                    {
                        c.Remember("scaletext.height", value);
                        break;
                    }
                }
                else if (c.Input.Is("Match object"))
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.scale-text.select-a-text-object-with-the"));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                    if (!IsText(picked))
                    {
                        c.Write(CadTexts.Get("cmd.scale-text.invalid-selection"));
                        yield break;
                    }

                    how = 3;
                    value = picked is DxfMText words ? words.TextHeight : ((DxfDBText)picked).Height;

                    if (value > 0.0)
                    {
                        c.Write("Height=" + Length(c, value));
                        c.Remember("scaletext.height", value);
                        break;
                    }
                }
                else if (c.Input.Is("Scale factor"))
                {
                    var asked = new System.Runtime.CompilerServices.StrongBox<double>(0.0);

                    foreach (CadPrompt prompt in AskTextFactor(c, asked))
                    {
                        yield return prompt;
                    }

                    value = asked.Value;
                    how = 4;

                    if (value > 0.0)
                    {
                        c.Remember("scaletext.factor", value);
                        break;
                    }
                }
                else
                {
                    if (NotPositive(c))
                    {
                        continue;
                    }

                    how = 1;
                    value =
                        c.Input.Kind == CadInputKind.Number
                            ? c.Input.Number
                            : c.Remembered("scaletext.height", TextSize(c));

                    if (value > 0.0)
                    {
                        c.Remember("scaletext.height", value);
                        break;
                    }
                }

                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            }

            DxfAnnotationScale scale = null;
            var jobs = new List<TextScaling>();
            int ignored = 0;

            foreach (string handle in texts)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                double height = entity is DxfMText mtext ? mtext.TextHeight : ((DxfDBText)entity).Height;

                if (!(height > 0.0))
                {
                    continue;
                }

                if (how == 2)
                {
                    // The drawing's list of scales is looked at only when an annotative text asks for it.
                    scale = scale
                        ?? (
                            entity.Annotative == DxfAnnotativeStates.True
                                ? CurrentScale(c.Database, c.Space.IsModel)
                                : null
                        );

                    if (scale == null || entity.Annotative != DxfAnnotativeStates.True)
                    {
                        ignored++;
                        continue;
                    }
                }

                GeoPoint3? held = ScaleBase(c, entity, option);

                if (!held.HasValue)
                {
                    continue;
                }

                jobs.Add(
                    new TextScaling
                    {
                        Handle = handle,
                        Base = held.Value,
                        Factor =
                            how == 4 ? value
                            : how == 2 ? value / scale.Scale / height
                            : value / height,
                    }
                );
            }

            if (ignored > 0)
            {
                c.Write(CadTexts.Plural("cmd.scale-text.non-annotative-objects-ignored", ignored));
            }

            if (jobs.Count == 0)
            {
                yield break;
            }

            if (ScaleTexts(c, jobs))
            {
                c.Write(CadTexts.Plural("cmd.scale-text.objects-changed", jobs.Count));
            }
        }

        // Scales each text about its base point by its factor, as one edit; PSTSCALE's height on the sheet is not scaled.
        private static bool ScaleTexts(CadCommandContext c, List<TextScaling> jobs)
        {
            if (jobs.Count == 0)
            {
                return false;
            }

            var planned = jobs.Select(j => new CadEditRecord(
                    CadEditRecordKind.Transformed,
                    j.Handle,
                    "Scale",
                    null,
                    Values(j.Base.X, j.Base.Y, j.Factor)
                ))
                .ToList();
            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (TextScaling job in jobs)
                {
                    if (!s.IsHandled(job.Handle))
                    {
                        DxfEntity target = s.Document.FindEntity(job.Handle);
                        string contents = target is DxfMText mtext ? mtext.Contents : null;
                        List<DxfTypedValue> sheet = target.GetXDataForApplication(PsTScaleApplication)?.ToList();
                        target.TransformBy(GeoTransform3.Scaling(job.Base, job.Factor));

                        if (sheet != null && sheet.Count > 0)
                        {
                            if (sheet[0].TypeCode != 1001)
                            {
                                sheet.Insert(0, new DxfTypedValue(1001, PsTScaleApplication));
                            }

                            target.XData = sheet;
                        }

                        // AutoCAD 2021: SCALETEXT scales MTEXT height, box and location without altering inline \H codes.
                        if (
                            target is DxfMText scaled
                            && !string.Equals(scaled.Contents, contents, StringComparison.Ordinal)
                        )
                        {
                            scaled.Contents = contents;
                        }
                    }
                }
            });

            return result.Succeeded;
        }

        /// <summary>
        /// "Specify scale factor or [Reference]:", a reference length and a new length giving it as their ratio; the computed
        /// factor is written to <paramref name="factor"/> (nought where refused) without overwriting the remembered default until
        /// validated positive.
        /// </summary>
        private static IEnumerable<CadPrompt> AskTextFactor(
            CadCommandContext c,
            System.Runtime.CompilerServices.StrongBox<double> factor
        )
        {
            while (true)
            {
                yield return CadPrompt
                    .ForDistance(
                        CadTexts.Get("cmd.common.specify-scale-factor"),
                        null,
                        new[] { "Reference" },
                        Length(c.Remembered("scaletext.factor", 2.0))
                    )
                    .Refusing(CadTexts.Get("cmd.common.requires-distance-points-or-option"));

                if (c.Input.Is("Reference"))
                {
                    do
                    {
                        yield return CadPrompt
                            .ForDistance(CadTexts.Get("cmd.scale-text.specify-reference-length"), null, null, "1")
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-two-points"));
                    } while (NotPositive(c));

                    double reference = c.Input.Kind == CadInputKind.Number ? c.Input.Number : 1.0;

                    do
                    {
                        yield return CadPrompt
                            .ForDistance(CadTexts.Get("cmd.scale-text.specify-new-length"), null, null, null)
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-two-points"));
                    } while (NotPositive(c, 0.0, CadTexts.Get("cmd.common.requires-distance-or-two-points")));

                    double length = c.Input.Number;
                    factor.Value = reference > c.Session.Tolerance.EqualPoint ? length / reference : 0.0;
                    yield break;
                }

                if (NotPositive(c))
                {
                    continue;
                }

                factor.Value =
                    c.Input.Kind == CadInputKind.Number ? c.Input.Number : c.Remembered("scaletext.factor", 2.0);
                yield break;
            }
        }

        /// <summary>
        /// The point a text is scaled about: where it is held for Existing (its first point, its second where it is
        /// justified, an MTEXT's attachment point), else the point of its box the option names; null for a text drawn nowhere.
        /// </summary>
        private static GeoPoint3? ScaleBase(CadCommandContext c, DxfEntity entity, string option)
        {
            if (option == "Existing")
            {
                if (entity is DxfMText mtext)
                {
                    return mtext.Location;
                }

                var text = (DxfDBText)entity;
                DxfTextHorizontalMode mode = text.HorizontalMode;
                return
                    text.IsDefaultAlignment
                    || (
                        text.VerticalMode == DxfTextVerticalMode.TextBase
                        && (mode == DxfTextHorizontalMode.TextAlign || mode == DxfTextHorizontalMode.TextFit)
                    )
                    ? text.Position
                    : text.AlignmentPoint;
            }

            TextFrame frame = FrameOf(c, entity);

            if (frame == null)
            {
                return null;
            }

            TextHold(option, out int across, out int level);
            GeoPoint2 at = frame.At(across, level);
            double z = entity is DxfMText words ? words.Location.Z : ((DxfDBText)entity).Position.Z;
            return new GeoPoint3(at.X, at.Y, z);
        }
    }
}
