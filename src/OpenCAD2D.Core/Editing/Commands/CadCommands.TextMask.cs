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

        // not translated: the name of a group written into the drawing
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
                c.Write(CadTexts.Format("cmd.text-mask.current-settings-offset-factor-mask-type", shown));

                foreach (
                    CadPrompt prompt in c.SelectObjectsOf(
                        CadTexts.Get("cmd.text-mask.select-text-objects-to-mask"),
                        IsMaskable,
                        new[] { "Offset" }
                    )
                )
                {
                    yield return prompt;
                }

                if (!c.Input.Is("Offset"))
                {
                    break;
                }

                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.text-mask.enter-offset-factor-relative-to-text"),
                    defaultValue: shown
                );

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
            Unmask(c, texts);

            foreach (DxfEntity text in texts)
            {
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
            c.Write(CadTexts.Get("cmd.text-mask.select-text-or-mtext-object-from"));

            foreach (CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), IsMaskable))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            c.OpenUndoStep();
            int removed = Unmask(c, c.Selected.Select(h => c.Document.FindEntity(h)).Where(e => e != null).ToList());

            c.Write(
                removed == 0 ? CadTexts.Get("cmd.text-mask.no-masked-text-objects-selected")
                : removed == 1 ? CadTexts.Get("cmd.text-mask.removed-mask-from-one-text-object")
                : CadTexts.Plural("cmd.text-mask.removed-mask-from-text-objects", removed)
            );
        }

        private static bool IsMaskable(DxfEntity entity) =>
            entity is DxfMText || entity is DxfDBText && !(entity is DxfAttributeDefinition);

        // The masks of texts taken off, all in one edit and with one look through the groups: an edit and a look for each text
        // took 2.7 s for 1 000. Gives how many of the texts had one.
        private static int Unmask(CadCommandContext c, IReadOnlyList<DxfEntity> texts)
        {
            var wanted = new HashSet<string>(texts.Select(t => t.Handle), StringComparer.OrdinalIgnoreCase);
            var unmasked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var records = new List<CadEditRecord>();
            var groups = new List<DxfGroup>();
            var masks = new List<DxfEntity>();

            foreach (DxfGroup group in c.Document.Groups())
            {
                DxfEntity[] members = group.GetAllEntityIds();

                if (members.Length != 2)
                {
                    continue;
                }

                // Of two texts wanted in one group neither is a mask, so the first found that is one decides.
                for (int i = 0; i < 2; i++)
                {
                    DxfEntity mask = members[1 - i];

                    if (
                        wanted.Contains(members[i].Handle)
                        && (mask is DxfWipeout || mask is DxfSolid || mask is DxfFace)
                        && taken.Add(mask.Handle)
                    )
                    {
                        records.Add(new CadEditRecord(CadEditRecordKind.Erased, mask.Handle));
                        records.Add(
                            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group", group.Name, null)
                            {
                                DrawsNothing = true,
                            }
                        );
                        groups.Add(group);
                        masks.Add(mask);
                        unmasked.Add(members[i].Handle);
                        break;
                    }
                }
            }

            var backgrounds = texts.OfType<DxfMText>().Where(t => t.BackgroundFill).ToList();

            foreach (DxfMText words in backgrounds)
            {
                // not translated: the name of an edit, read by programs
                records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, words.Handle, "Background mask"));
                unmasked.Add(words.Handle);
            }

            if (records.Count == 0)
            {
                return 0;
            }

            CadEditResult result = c.Apply(records, s =>
            {
                groups.ForEach(g => g.Erase());
                masks.ForEach(m => s.Document.FindEntity(m.Handle).Erase());
                backgrounds.ForEach(t => t.BackgroundFill = false);
            });
            return result.Succeeded ? unmasked.Count : 0;
        }

        // An MTEXT's border offset factor is 1 where the mask meets the words and 5 at most.
        private static void MaskBackground(CadCommandContext c, DxfMText words, double offset) =>
            c.Apply(
                // not translated: the name of an edit, read by programs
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
