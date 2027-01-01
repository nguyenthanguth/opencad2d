using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    internal static partial class CadCommands
    {
        /// <summary>
        /// JUSTIFYTEXT: "Select objects:", then "Enter a justification option [Left/Align/Fit/Center/Middle/Right/TL/TC/TR/ML/MC/MR/BL/BC/BR]
        /// &lt;Left&gt;:". Each text is given the justification and stays where it is drawn: a TEXT keeps its first point and is
        /// held by the point the option names of the words as its fonts measure them (<see cref="RejustifyDbText"/>; Right by
        /// the end of its baseline, Align and Fit by it too, with the first point as the other end); an MTEXT is attached by the matching corner of its words, Left, Align and Fit by the
        /// bottom left, Center by the bottom middle, Middle by the centre and Right by the bottom right, as AutoCAD 2021's
        /// console attaches it. The option is kept for the next run.
        /// </summary>
        private static IEnumerable<CadPrompt> JustifyText(CadCommandContext c)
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
                CadTexts.Get("cmd.justify-text.enter-a-justification-option"),
                JustifyTextOptions,
                JustifyTextOptions[(int)c.Remembered("justifytext.option", 0.0)]
            );

            int chosen = Array.IndexOf(JustifyTextOptions, c.Input.Text);

            if (chosen < 0)
            {
                yield break;
            }

            c.Remember("justifytext.option", chosen);
            string option = JustifyTextOptions[chosen];
            TextHold(option, out int across, out int level);
            DxfAttachmentPoint text = TextPoints[Array.IndexOf(DTextJustifications, option)];
            int row = 3 - level;
            int attachment =
                option == "Left" || option == "Align" || option == "Fit" ? 7
                : option == "Center" ? 8
                : option == "Right" ? 9
                : option == "Middle" ? 5
                : row * 3 + across + 1;
            var planned = new List<CadEditRecord>();
            var moves = new List<KeyValuePair<string, Action<DxfEntity>>>();

            // Esc stops it from here on: nothing is written before the one edit, which takes itself back.
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.justify-text.justifying-text"));
            meter.SetLimit(texts.Count);

            // Every box is measured before any text moves.
            var pictures = new TextPictures();

            foreach (string handle in texts)
            {
                meter.ThrowIfCancelled();
                meter.MeterProgress();
                DxfEntity entity = c.Document.FindEntity(handle);

                // An annotative text is not aligned or fitted, so it has no change to record.
                if (entity is DxfDBText words && CannotSpan(ShownText(c.Document, words), text))
                {
                    continue;
                }

                TextFrame frame = FrameOf(c, entity, pictures);

                if (frame == null)
                {
                    continue;
                }

                GeoPoint2 held = frame.At(across, level);
                GeoPoint2 mtextHeld = frame.At((attachment - 1) % 3, level);
                planned.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Justify", null, option));
                moves.Add(new KeyValuePair<string, Action<DxfEntity>>(handle, target =>
                    {
                        if (target is DxfMText mtext)
                        {
                            mtext.Attachment = (DxfAttachmentPoint)attachment;
                            mtext.Location = new GeoPoint3(mtextHeld.X, mtextHeld.Y, mtext.Location.Z);
                            return;
                        }

                        CadPropertyEditor.Rejustify(c.Document, (DxfDBText)target, text);
                    }));
            }

            if (moves.Count == 0)
            {
                yield break;
            }

            CadEditResult applied = c.Apply(planned, s =>
            {
                // Each text is worked out again from the picture measured above: the display is not looked through anew.
                _heldPictures = pictures;

                try
                {
                    foreach (KeyValuePair<string, Action<DxfEntity>> move in moves)
                    {
                        meter.ThrowIfCancelled();

                        if (!s.IsHandled(move.Key))
                        {
                            move.Value(s.Document.FindEntity(move.Key));
                        }
                    }
                }
                finally
                {
                    _heldPictures = null;
                }
            });

            if (!applied.Succeeded)
            {
                meter.Token.ThrowIfCancellationRequested();
            }
        }
    }
}
