using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The text rows of an annotative TEXT of several scales that write the current one (accoreconsole, package tx3: 1:1 the
    /// default, 1:2 current).
    /// </summary>
    public static partial class CadPropertyEditor
    {
        // The rows that move the current scale's representation alone, and those that change the text itself, after which the
        // current scale's words are placed again.
        private static bool IsShownPlaceRow(DxfDBText stands, string label) =>
            label == "Justify"
            || label == "Rotation"
            || label == "Text alignment X"
            || label == "Text alignment Y"
            || ((label == "Position X" || label == "Position Y") && CadCommands.IsSpanned(stands));

        private static bool IsShownTextRow(CadDocument document, DxfDBText text, string label) =>
            CadCommands.CurrentContext(document, text) != null
            && (
                label == "Style"
                || label == "Backward"
                || label == "Upside down"
                || label == "Width factor"
                || label == "Obliquing"
                || label == "Contents"
                || label == "Height"
                || label == "Paper text height"
                || label == "Model text height"
                || IsShownPlaceRow(CadCommands.ShownText(document, text), label)
            );

        /// <summary>
        /// Gives <paramref name="place"/> an annotative TEXT of several scales as the current one shows it, and keeps what it
        /// does to the place there alone; false, and nothing done, for any other text. A width factor it gives is not kept:
        /// every scale shares it, so the caller sets it after.
        /// </summary>
        internal static bool PlaceShownText(CadDocument document, DxfDBText text, Action<DxfEntity> place) =>
            WriteShownText(document, text, "Justify", place);

        /// <summary>
        /// A TEXT justified with its words left where they are, as JUSTIFYTEXT does, at the current scale alone where it is
        /// annotative of several: at 1:2 current, "Plate 10" 5 high justified Center from (30, 100) is held at (42.815, 100)
        /// there, and its record and context of 1:1 stay.
        /// </summary>
        internal static void Rejustify(CadDocument document, DxfDBText text, DxfAttachmentPoint target)
        {
            DxfDBText shown = CadCommands.ShownText(document, text);

            // Nothing to do leaves the contexts as they were written.
            if (shown.Justify == target || CadCommands.CannotSpan(shown, target))
            {
                return;
            }

            if (
                !WriteShownText(
                    document,
                    text,
                    "Justify",
                    e => CadCommands.RejustifyDbText(document, (DxfDBText)e, target),
                    true
                )
            )
            {
                CadCommands.RejustifyDbText(document, text, target);
            }
        }

        /// <summary>
        /// Writes a row of an annotative text into the context of the current scale, the record too where that is the default:
        /// at 1:2 current, "Plate 10" justified Center has its context of 1:2 centred on its old place, and its record and
        /// context of 1:1 stay. The way up (73) is the text's own: where a justification changes it, every other scale is held
        /// by its own place, where AutoCAD 2021 throws those of no alignment point to (0, 0). With
        /// <paramref name="wordsStay"/> their words stay where they are instead.
        /// </summary>
        private static bool WriteShownText(
            CadDocument document,
            DxfDBText text,
            string label,
            Action<DxfEntity> each,
            bool wordsStay = false
        )
        {
            List<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands.ReadAnnotationScaleContexts(text);

            if (
                !(
                    CadCommands.CurrentContext(document, text, contexts)
                    is CadCommands.AnnotationScaleContextInfo current
                )
            )
            {
                return false;
            }

            bool place = IsShownPlaceRow(CadCommands.ShownText(document, text), label);

            if (!place)
            {
                each(text);
                CadCommands.RealignDbText(document, text);
            }

            DxfTextVerticalMode vertical = text.VerticalMode;
            var stands = contexts
                .Select(c => (Context: c, Stand: CadCommands.TextStand.Read(document, text, c)))
                .ToList();
            List<Kept> others = Keep(contexts, current);
            var own = CadCommands.TextStand.Of(text);
            var shown = stands.First(s => s.Context.Item == current.Item);

            shown.Stand.Give(text, shown.Stand.Height, shown.Stand.WidthFactor);

            if (place)
            {
                each(text);
            }

            if (!place || (label == "Rotation" && !CadCommands.IsSpanned(text)))
            {
                CadCommands.RealignDbText(document, text);
            }

            var record = current.IsDefault ? CadCommands.TextStand.Of(text) : own;
            var written = new List<(DxfItem Context, DxfDBText Words)> { (current.Item, (DxfDBText)text.Clone()) };

            DxfTextVerticalMode way = text.VerticalMode;

            if (way != vertical)
            {
                foreach (var other in stands.Where(s => s.Context.Item != current.Item))
                {
                    // The place is taken the old way up, for a text left on its baseline has no alignment point, and the same
                    // justification across is then taken the new way up.
                    text.VerticalMode = vertical;
                    other.Stand.Give(text, other.Stand.Height, other.Stand.WidthFactor);
                    text.VerticalMode = way;
                    DxfAttachmentPoint taken = text.Justify;
                    text.VerticalMode = vertical;

                    if (wordsStay)
                    {
                        CadCommands.RejustifyDbText(document, text, taken);
                    }
                    else
                    {
                        CadCommands.MoveDbTextJustify(document, text, taken);
                    }

                    text.VerticalMode = way;
                    written.Add((other.Context.Item, (DxfDBText)text.Clone()));

                    if (other.Context.IsDefault)
                    {
                        record = CadCommands.TextStand.Of(text);
                    }
                }
            }

            // A Style row may have given the text another height, which the record keeps at its own scale. The contexts are
            // written last, for the library writes what the record is given into the context of the current scale.
            record.Give(text, own.Height, place ? own.WidthFactor : text.WidthFactor);
            others.ForEach(o => o.Restore());
            written.ForEach(w => CadCommands.WriteTextContext(w.Context, w.Words));
            return true;
        }
    }
}
