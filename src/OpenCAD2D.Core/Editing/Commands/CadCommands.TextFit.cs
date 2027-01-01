using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>TEXTFIT, the Express Tools command: a TEXT stretched or shrunk to the distance between two points.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// TEXTFIT: the width factor of one TEXT made to fill the distance from its start, or a new start, to the point given.
        /// "AB" 5 high of arial.ttf, 8.956 of ink, fitted over 20 has a width factor of 2.233. A point picked counts along
        /// the text's baseline only, as AutoCAD's ortho along the text holds it; a point typed counts by its distance.
        /// </summary>
        private static IEnumerable<CadPrompt> TextFit(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectOneFirst(
                    CadPrompt.ForEntity(CadTexts.Get("cmd.text-fit.select-text-to-stretch-or-shrink"))
                )
            )
            {
                yield return prompt;
            }

            DxfEntity entity =
                c.Input.Kind == CadInputKind.Selection ? c.Document.FindEntity(c.Input.Handles[0]) : null;

            if (entity == null)
            {
                c.Write(CadTexts.Get("cmd.text-fit.no-object-selected"));
                yield break;
            }

            if (!(entity is DxfDBText text) || entity is DxfAttributeDefinition)
            {
                c.Write(CadTexts.Get("cmd.text-fit.selected-object-is-not-text"));
                yield break;
            }

            if (CadLayerEditor.IsLocked(c.Database, text.Layer))
            {
                c.Write(CadTexts.Get("cmd.text-fit.selected-object-is-on-a-locked"));
                yield break;
            }

            // Of an annotative text the words shown are the ones fitted.
            DxfDBText shown = ShownText(c.Document, text);
            var start = new GeoPoint2(shown.Position.X, shown.Position.Y);
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.text-fit.specify-end-point"),
                start,
                new[] { "Start point" }
            );

            if (c.Input.Is("Start point"))
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.text-fit.specify-new-starting-point"))
                    .RefusingEmpty();

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                start = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.text-fit.ending-point"), start);
            }

            if (!c.Input.IsPoint || !TryWordBox(c.Document, text, out WordBox frame) || !(frame.Width > 0.0))
            {
                yield break;
            }

            GeoPoint2 end = c.Input.Point;

            if (c.Input.Text == null)
            {
                var along = new GeoVector2(Math.Cos(frame.Angle), Math.Sin(frame.Angle));
                end = start + along * (end - start).DotProduct(along);
            }

            double length = (end - start).Length;

            if (length <= c.Session.Tolerance.EqualPoint)
            {
                yield break;
            }

            double factor = (text.WidthFactor > 0.0 ? text.WidthFactor : 1.0) * length / frame.Width;
            double z = shown.Position.Z;
            // not translated: the name of an edit, read by programs
            c.Apply(new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, text.Handle, "Width factor") }, s =>
            {
                void Fit(DxfEntity entity)
                {
                    var words = (DxfDBText)entity;
                    words.WidthFactor = factor;
                    words.Position = new GeoPoint3(start.X, start.Y, z);

                    if (!words.IsDefaultAlignment)
                    {
                        words.AlignmentPoint = new GeoPoint3(end.X, end.Y, z);
                    }

                    if (
                        words.HorizontalMode == DxfTextHorizontalMode.TextAlign
                        || words.HorizontalMode == DxfTextHorizontalMode.TextFit
                    )
                    {
                        RefitSpanned(s.Document, words);
                    }
                    else
                    {
                        RealignMade(s.Document, words);
                    }
                }

                if (CadPropertyEditor.PlaceShownText(s.Document, text, Fit))
                {
                    text.WidthFactor = factor;
                }
                else
                {
                    Fit(text);
                }
            });
        }
    }
}
