using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What was left of the acad.pgp gap list in round 3, item R3.2, that the drawing alone can do: IMAGEADJUST (and
    /// -IMAGEADJUST), which sets the brightness, contrast and fade of images, ATTEXT (and -ATTEXT, in
    /// CadCommands.Attext.cs), and CTABLESTYLE, the table style new tables take. OPEN, DRAWINGRECOVERY and the QV* views
    /// are the window's, in MainViewModel.PgpR32.cs.
    /// </summary>
    internal static partial class CadCommands
    {
        // The options IMAGEADJUST offers, in the order AutoCAD 2021 writes them.
        private static readonly string[] ImageAdjustChoices = { "Contrast", "Fade", "Brightness" };

        private static void AddPgpR32To(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("IMAGEADJUST", ImageAdjust, true));
            registry.Add(new CadCommand("-IMAGEADJUST", ImageAdjust, true));
            registry.Add(new CadCommand("ATTEXT", AttributeExtractDialog));
            registry.Add(new CadCommand("-ATTEXT", AttributeExtract));
            registry.AddVariable(
                CadSystemVariable.Text(
                    "CTABLESTYLE",
                    true,
                    s => CadTableStyleEditor.Current(s.Document.Database),
                    CurrentTableStyle
                )
            );
        }

        /// <summary>
        /// CTABLESTYLE: a table style of the drawing made current, letters of either case alike, as Set Current makes it, one
        /// undo step; a name the drawing has no style of is refused as AutoCAD 2021 refuses it: "Cannot set CTABLESTYLE to
        /// that value." followed by "*Invalid*". Standard is no such name: AutoCAD's drawing always has it (one read with none
        /// is given it on opening), and it is made here in the same undo step where the drawing has none, as AutoCAD's
        /// Standard of the drawing's units.
        /// </summary>
        private static string CurrentTableStyle(CadCommandContext c, string typed)
        {
            bool missing = CadTableStyleEditor.Find(c.Database, typed) == null;

            if (missing && !IsStandardStyleName(typed))
            {
                return RefuseInvalidValue(c, "CTABLESTYLE");
            }

            c.OpenUndoStep();

            if (missing && !CadTableStyleEditor.AddStandard(c.Document).Succeeded)
            {
                return RefuseInvalidValue(c, "CTABLESTYLE");
            }

            CadEditResult result = CadTableStyleEditor.SetCurrent(c.Document, typed);
            return result.Succeeded ? null : result.Message;
        }

        /// <summary>
        /// IMAGEADJUST and -IMAGEADJUST (no dialog is built, so both ask on the command line, as AutoCAD 2021's -IMAGEADJUST
        /// does): "Select image(s):", then "Enter image option [Contrast/Fade/Brightness] &lt;Brightness&gt;:" and the value of
        /// the option, "Enter brightness value (0-100) &lt;50&gt;:", a whole number from 0 to 100, asked again with "Value
        /// must be an integer between 0 and 100." for any other; Enter takes the value offered, which is the image's own where
        /// one is selected and the factory's (50 for brightness and contrast, 0 for fade) where several are. Objects that are no
        /// image are not counted; an image on a locked layer is left as it is, "The image is on a locked layer." The change is
        /// one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ImageAdjust(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(
                    CadPrompt.ForSelection(CadTexts.Get("cmd.pgp-r32.select-image-s")),
                    e => e is DxfRasterImage && !(e is DxfWipeout)
                )
            )
            {
                yield return prompt;
            }

            var handles = new List<string>();

            foreach (string handle in c.Input.Handles ?? Array.Empty<string>())
            {
                if (c.Document.FindEntity(handle) is DxfRasterImage image && !(image is DxfWipeout))
                {
                    handles.Add(handle);
                }
            }

            if (handles.Count == 0)
            {
                yield break;
            }

            // A bitonal picture (one bit a pixel: a scanned drawing) has no brightness, contrast or fade to adjust. Said once
            // for all of them; the others of the selection go on, and where there are none the command ends.
            int before = handles.Count;
            handles.RemoveAll(h => IsBitonalImage(c, (DxfRasterImage)c.Document.FindEntity(h)));

            if (handles.Count < before)
            {
                c.Write(CadTexts.Get("cmd.pgp-r32.bitonal-images-cannot-be-adjusted"));

                if (handles.Count == 0)
                {
                    yield break;
                }
            }

            IEnumerable<CadPrompt> asked =
                c.Command.Name != "-IMAGEADJUST" ? ImageAdjustDialog(c, handles) : ImageAdjustOptions(c, handles);

            foreach (CadPrompt prompt in asked)
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// Whether the picture an image shows is bitonal, read from the file its definition names where it is found; false for
        /// a picture not found, which AutoCAD cannot tell either.
        /// </summary>
        internal static bool IsBitonalImage(CadCommandContext c, DxfRasterImage image)
        {
            string saved = image?.Path;
            string found = string.IsNullOrEmpty(saved) ? null : c.Document.Xrefs.Locate(saved);
            return found != null && CadImageFile.IsBitonal(found);
        }

        /// <summary>The option and its value, asked of the images selected as -IMAGEADJUST asks them, then given them.</summary>
        private static IEnumerable<CadPrompt> ImageAdjustOptions(CadCommandContext c, List<string> handles)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.pgp-r32.enter-image-option"),
                ImageAdjustChoices,
                "Brightness"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;
            int factory = option == "Fade" ? 0 : 50;
            int offered =
                handles.Count == 1 ? ImageLevel((DxfRasterImage)c.Document.FindEntity(handles[0]), option) : factory;
            int value = offered;

            while (true)
            {
                yield return CadPrompt.ForString(
                    option == "Brightness" ? CadTexts.Get("cmd.pgp-r32.enter-brightness-value")
                        : option == "Contrast" ? CadTexts.Get("cmd.pgp-r32.enter-contrast-value")
                        : CadTexts.Get("cmd.pgp-r32.enter-fade-value"),
                    offered.ToString(CultureInfo.InvariantCulture)
                );

                if (c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                if (
                    int.TryParse(
                        c.Input.Text.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int parsed
                    )
                    && parsed >= 0
                    && parsed <= 100
                )
                {
                    value = parsed;
                    break;
                }

                c.Write(CadTexts.Get("cmd.pgp-r32.value-must-be-an-integer-between"));
            }

            var changed = new List<string>();
            var planned = new List<CadEditRecord>();
            int locked = 0;

            foreach (string handle in handles)
            {
                var image = (DxfRasterImage)c.Document.FindEntity(handle);

                if (CadLayerEditor.IsLocked(c.Database, image.Layer))
                {
                    locked++;
                    continue;
                }

                int was = ImageLevel(image, option);

                if (was != value)
                {
                    changed.Add(handle);
                    planned.Add(
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            handle,
                            option,
                            was.ToString(CultureInfo.InvariantCulture),
                            value.ToString(CultureInfo.InvariantCulture)
                        )
                    );
                }
            }

            if (locked > 0)
            {
                c.Write(CadTexts.Get("cmd.common.image-on-locked-layer"));
            }

            if (changed.Count == 0)
            {
                yield break;
            }

            c.Apply(planned, s =>
            {
                foreach (string handle in changed)
                {
                    SetImageLevel((DxfRasterImage)s.Document.FindEntity(handle), option, (byte)value);
                }
            });
        }

        private static int ImageLevel(DxfRasterImage image, string option) =>
            option == "Contrast" ? image.Contrast
            : option == "Fade" ? image.Fade
            : image.Brightness;

        private static void SetImageLevel(DxfRasterImage image, string option, byte value)
        {
            if (option == "Contrast")
            {
                image.Contrast = value;
            }
            else if (option == "Fade")
            {
                image.Fade = value;
            }
            else
            {
                image.Brightness = value;
            }
        }
    }
}
