using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// CLIP and ADJUST, the two commands of the Insert tab's Reference panel that take whatever the user picks and hand it to the
    /// command of its kind, as AutoCAD 2021's do: CLIP to XCLIP, IMAGECLIP or PDFCLIP, ADJUST to IMAGEADJUST or PDFADJUST.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// CLIP: "Select Object to clip:", one pick, which goes to the clip command of its kind with its own prompts after the
        /// pick: a block reference or an external reference to XCLIP, an image to IMAGECLIP, a PDF underlay to PDFCLIP, a viewport to VPCLIP. Any other
        /// object is "The object is ineligible for clipping." and the command ends.
        /// </summary>
        private static IEnumerable<CadPrompt> Clip(CadCommandContext c)
        {
            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.clip-adjust.select-object-to-clip"));

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);
            Func<CadCommandContext, IEnumerable<CadPrompt>> clip =
                picked is DxfPdfUnderlay ? PdfClip
                : picked is DxfBlockReference ? XClip
                : picked is DxfRasterImage && !(picked is DxfWipeout) ? ImageClip
                : picked is DxfViewport ? ViewportClip
                : (Func<CadCommandContext, IEnumerable<CadPrompt>>)null;

            if (clip == null)
            {
                c.Write(CadTexts.Get("cmd.clip-adjust.the-object-is-ineligible-for-clipping"));
                yield break;
            }

            foreach (CadPrompt prompt in AfterPick(clip(c)))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// ADJUST: "Select image or underlay:" (objects selected before it are taken), the selection going to IMAGEADJUST where it
        /// holds images, whose dialog the window shows, or to PDFADJUST where it holds PDF underlays. Images and underlays
        /// together are "Invalid selection set. Select underlay objects of the same file type only."; a selection of neither is
        /// "Invalid selection", and none at all "Nothing selected."; objects of other kinds picked along with the right ones are
        /// left out.
        /// </summary>
        private static IEnumerable<CadPrompt> Adjust(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(
                    CadPrompt.ForSelection(CadTexts.Get("cmd.clip-adjust.select-image-or-underlay")),
                    e => e is DxfPdfUnderlay || (e is DxfRasterImage && !(e is DxfWipeout))
                )
            )
            {
                yield return prompt;
            }

            IReadOnlyList<string> selected =
                c.Input.Kind == CadInputKind.Selection
                    ? c.Input.Handles ?? Array.Empty<string>()
                    : Array.Empty<string>();

            if (selected.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.common.nothing-selected"));
                yield break;
            }

            List<string> images = selected
                .Where(h => c.Document.FindEntity(h) is DxfRasterImage image && !(image is DxfWipeout))
                .ToList();
            List<string> underlays = selected.Where(h => c.Document.FindEntity(h) is DxfPdfUnderlay).ToList();

            if (images.Count == 0 && underlays.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.clip-adjust.invalid-selection"));
                yield break;
            }

            if (images.Count > 0 && underlays.Count > 0)
            {
                c.Write(CadTexts.Get("cmd.clip-adjust.invalid-selection-set-select-underlay-objects"));
                yield break;
            }

            // The selection is what the command of the kind reads as the answer to its own "Select" prompt, which is not asked.
            c.Input = new CadInput(CadInputKind.Selection, default, 0.0, null, images.Count > 0 ? images : underlays);

            foreach (CadPrompt prompt in AfterPick(images.Count > 0 ? ImageAdjust(c) : PdfAdjust(c)))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// The prompts of a command whose first prompt asks for what the command in front of it has picked already, <see
        /// cref="CadCommandContext.Input"/> being that pick: the first prompt is not yielded.
        /// </summary>
        private static IEnumerable<CadPrompt> AfterPick(IEnumerable<CadPrompt> body)
        {
            bool first = true;

            foreach (CadPrompt prompt in body)
            {
                if (first)
                {
                    first = false;
                    continue;
                }

                yield return prompt;
            }
        }
    }
}
