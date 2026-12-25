using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// TEXTMASK and TEXTUNMASK, the Express Tools commands: what lies behind a text hidden, and shown again. A TEXT has a
    /// wipeout tied to it in an unnamed group, as AutoCAD 2021's Wipeout mask; an MTEXT its own background mask.
    /// </summary>
    internal static partial class CadCommands
    {
        private const string TextMaskOffsetKey = "textmask.offset";
        private const string TextMaskGroup = "In use by TEXTMASK";

        /// <summary>
        /// TEXTMASK: "Select text objects to mask or [Offset]:". The mask reaches beyond the words by the offset factor times
        /// their height (0.35 by default: 1.75 round a text 5 high). A text masked before is given the new mask.
        /// </summary>
        private static IEnumerable<CadPrompt> TextMask(CadCommandContext c)
        {
            while (true)
            {
                double offset = c.Remembered(TextMaskOffsetKey, 0.35);
                string shown = offset.ToString(
                    "F" + Math.Max(0, Math.Min(8, (int)c.Database.Luprec)),
                    CultureInfo.InvariantCulture
                );
                c.Write("Current settings: Offset factor = " + shown + ", Mask type = Wipeout");

                foreach (
                    CadPrompt prompt in c.SelectObjectsOf("Select text objects to mask", IsMaskable, new[] { "Offset" })
                )
                {
                    yield return prompt;
                }

                if (!c.Input.Is("Offset"))
                {
                    break;
                }

                yield return CadPrompt.ForDistance("Enter offset factor relative to text height", defaultValue: shown);

                if (c.Input.Kind == CadInputKind.Number && c.Input.Number >= 0.0)
                {
                    c.Remember(TextMaskOffsetKey, c.Input.Number);
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }
            }

            double factor = c.Remembered(TextMaskOffsetKey, 0.35);
            List<DxfEntity> texts = c.SelectedInOrder()
                .Select(h => c.Document.FindEntity(h))
                .Where(e => e != null)
                .ToList();

            if (texts.Count == 0)
            {
                yield break;
            }

            c.OpenUndoStep();

            foreach (DxfEntity text in texts)
            {
                Unmask(c, text);

                if (text is DxfMText words)
                {
                    MaskBackground(c, words, factor);
                }
            }

            // As one edit, and the draw order set once for all: a move for each text looks through the whole drawing, and 1 000
            // texts in a drawing of 20 000 objects take 40 s so.
            c.ApplyTogether(() =>
            {
                var wipeouts = new List<DxfEntity>();
                var masked = new List<DxfEntity>();

                foreach (DxfDBText text in texts.OfType<DxfDBText>())
                {
                    if (MaskByWipeout(c, text, factor) is DxfWipeout wipeout)
                    {
                        wipeouts.Add(wipeout);
                        masked.Add(text);
                    }
                }

                if (masked.Count > 0)
                {
                    // All the texts above all the masks, so that no mask hides the words of a neighbour.
                    c.Apply(null, s =>
                    {
                        DxfDrawOrderTable order = c.Space.Block.CreateDrawOrderTable();
                        order.MoveToTop(wipeouts.ToArray());
                        order.MoveToTop(masked.ToArray());
                    });
                }
            });
        }

        /// <summary>
        /// TEXTUNMASK: the masks taken off the texts selected: the wipeout, solid or 3D face a group ties to a TEXT, erased
        /// with the group, and an MTEXT's background mask turned off.
        /// </summary>
        private static IEnumerable<CadPrompt> TextUnmask(CadCommandContext c)
        {
            c.Write("Select text or MText object from which mask is to be removed.");

            foreach (CadPrompt prompt in c.SelectObjectsOf("Select objects", IsMaskable))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            int removed = 0;
            c.OpenUndoStep();

            foreach (string handle in c.Selected)
            {
                DxfEntity text = c.Document.FindEntity(handle);
                removed += text != null && Unmask(c, text) ? 1 : 0;
            }

            c.Write(
                removed == 0 ? "No masked text objects selected."
                : removed == 1 ? "Removed mask from one text object."
                : "Removed mask from " + removed.ToString(CultureInfo.InvariantCulture) + " text objects."
            );
        }

        private static bool IsMaskable(DxfEntity entity) =>
            entity is DxfMText || entity is DxfDBText && !(entity is DxfAttributeDefinition);

        // The mask of a text taken off; false where it had none.
        private static bool Unmask(CadCommandContext c, DxfEntity text)
        {
            bool removed = false;

            foreach (DxfGroup group in c.Document.Groups().ToList())
            {
                DxfEntity[] members = group.GetAllEntityIds();

                if (members.Length != 2 || !members.Any(m => m.Handle == text.Handle))
                {
                    continue;
                }

                DxfEntity mask = members.First(m => m.Handle != text.Handle);

                if (!(mask is DxfWipeout || mask is DxfSolid || mask is DxfFace))
                {
                    continue;
                }

                c.Apply(
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.Erased, mask.Handle),
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group", group.Name, null)
                        {
                            DrawsNothing = true,
                        },
                    },
                    s =>
                    {
                        group.Erase();
                        s.Document.FindEntity(mask.Handle).Erase();
                    }
                );
                removed = true;
            }

            if (text is DxfMText words && words.BackgroundFill)
            {
                c.Apply(
                    new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, words.Handle, "Background mask") },
                    _ => words.BackgroundFill = false
                );
                removed = true;
            }

            return removed;
        }

        // An MTEXT's border offset factor is 1 where the mask meets the words and 5 at most.
        private static void MaskBackground(CadCommandContext c, DxfMText words, double offset) =>
            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, words.Handle, "Background mask") },
                _ =>
                {
                    words.BackgroundFill = true;
                    words.UseBackgroundColor = true;
                    words.BackgroundScaleFactor = Math.Min(5.0, 1.0 + offset);
                }
            );

        // A wipeout on the text's layer, tied to the text in a group; null where none is made.
        private static DxfWipeout MaskByWipeout(CadCommandContext c, DxfDBText text, double offset)
        {
            if (!TryWordBox(c.Document, text, out WordBox frame))
            {
                return null;
            }

            double beyond = offset * frame.Height;
            DxfWipeout wipeout = WipeoutOf(frame.Corners(beyond, beyond), frame.Elevation);

            if (wipeout == null)
            {
                return null;
            }

            wipeout.Layer = text.Layer;
            if (!c.Apply(null, s => s.Append(c.Space, wipeout)).Succeeded)
            {
                return null;
            }

            MakeGroup(c, null, TextMaskGroup, new[] { wipeout.Handle, text.Handle }, announce: false);
            return wipeout;
        }
    }
}
