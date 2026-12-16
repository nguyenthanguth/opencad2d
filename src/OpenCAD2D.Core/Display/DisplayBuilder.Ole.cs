using System;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The OLE frames of a drawing, drawn as AutoCAD 2021 shows them: the picture a frame holds, then its frame.</summary>
    internal sealed partial class DisplayBuilder
    {
        /// <summary>
        /// An OLE frame: the picture it holds where it is a bitmap or a metafile (<see cref="DisplayImage2"/>, the bytes of the
        /// picture in place of a path, a metafile played into a bitmap when it is drawn, on Windows), then its frame as the
        /// document's OLEFRAME says (0 none, 1 shown and plotted, 2 shown and left off a plot). A frame whose picture cannot be drawn, an object with no picture or one GDI cannot play, is drawn as its frame
        /// alone with its kind, as <see cref="DxfOle2Frame.UserType"/> names it, written in its corner, however OLEFRAME is set;
        /// such a frame is left off a plot unless OLEFRAME is 1. The document's OLEHIDE leaves out the frames of one space or
        /// both: 1 those of model space, 2 those of paper space, 3 all.
        /// </summary>
        private void DrawOle(
            DxfOle2Frame frame,
            Frame placement,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            int hide = _document?.OleHide ?? 0;
            string block = SpaceName ?? frame.BlockName ?? string.Empty;
            bool model = string.Equals(block, "*Model_Space", StringComparison.OrdinalIgnoreCase);
            bool paper = block.StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase);

            if (hide == 3 || (hide == 1 && model) || (hide == 2 && paper))
            {
                return;
            }

            int shown = _document?.OleFrame ?? 2;
            Affine2 m = placement.Matrix;
            DxfRectangle3d corners = frame.Position3d;
            double x = m.X(corners.LowerLeft.X, corners.LowerLeft.Y);
            double y = m.Y(corners.LowerLeft.X, corners.LowerLeft.Y);
            double ux = m.X(corners.LowerRight.X, corners.LowerRight.Y) - x;
            double uy = m.Y(corners.LowerRight.X, corners.LowerRight.Y) - y;
            double vx = m.X(corners.UpperLeft.X, corners.UpperLeft.Y) - x;
            double vy = m.Y(corners.UpperLeft.X, corners.UpperLeft.Y) - y;
            OlePicture picture = PictureOf(frame);
            byte[] bitmap = picture.Bytes;

            if (bitmap != null)
            {
                list.Add(
                    new DisplayImage2(x, y, ux, uy, vx, vy, null, false, null, string.Empty, style, handle, layerName)
                    {
                        Picture = bitmap,
                        PictureKey = picture.Key,
                        IsMonochrome = frame.OutputQuality == 0,
                        IsPickedInside = true,
                    }
                );
            }

            if (bitmap != null && shown == 0)
            {
                return;
            }

            int before = list.Count;

            foreach (object shape in frame.GetGeometry())
            {
                AddShape(shape, m, list, style, handle, layerName, false, false);
            }

            if (bitmap == null)
            {
                AddKind(frame, ux, uy, vx, vy, x, y, list, style, handle, layerName);
            }

            if (shown != 1)
            {
                for (int i = before; i < list.Count; i++)
                {
                    list.Items[i].IsNotPlotted = true;
                }
            }
        }

        /// <summary>The picture of each OLE frame, found once while the frame is: reading it out of the frame's binary (1.8 s for the frames of a drawing of 10 000 entities) and naming it by a hash took 2.9 of the 11 s a whole drawing took to draw again, once for each INSERT of a block that holds a frame, and again by each builder a table change made.</summary>
        /// <remarks>
        /// The picture is kept for the frame object and not looked for again: an entmod that rewrites the 310 groups of an OLE2FRAME
        /// in place keeps the old picture on the screen until the drawing is opened again (undo and redo read the drawing again, and
        /// so make new frames). The app has no edit that does so, and a corner, a layer or a colour changed is not a change of the
        /// picture. Reading the binary to see whether it changed would cost what the cache saves.
        /// </remarks>
        private static readonly ConditionalWeakTable<DxfOle2Frame, OlePicture> Pictures =
            new ConditionalWeakTable<DxfOle2Frame, OlePicture>();

        /// <summary>The bitmap a frame holds and its name; the bytes are null where it holds none.</summary>
        private sealed class OlePicture
        {
            public byte[] Bytes;
            public string Key;
        }

        private static OlePicture PictureOf(DxfOle2Frame frame) => Pictures.GetValue(frame, PictureFor);

        /// <summary>
        /// Gives a copy of a frame the picture its original is drawn as, where the original has found it, so that the copy is
        /// not read out of its binary again: a copy made by a transformation has the binary of the original but for its head,
        /// where the corners are, which the picture does not come from. The binary of 910 sheets of Excel holds 800 MB of text, and
        /// reading the copies of them all took 3.7 s. A copy that has a picture of its own is left with it.
        /// </summary>
        /// <param name="original">The frame the copy was made of.</param>
        /// <param name="copy">The copy.</param>
        internal static void ShareOlePicture(DxfOle2Frame original, DxfOle2Frame copy)
        {
            if (Pictures.TryGetValue(original, out OlePicture kept))
            {
                Pictures.GetValue(copy, _ => kept);
            }
        }

        /// <summary>Whether a picture was found for a frame already, and is kept for it.</summary>
        /// <param name="frame">The frame.</param>
        /// <returns>True when the frame is drawn without reading its binary again.</returns>
        internal static bool KeepsOlePicture(DxfOle2Frame frame) => Pictures.TryGetValue(frame, out _);

        /// <summary>
        /// The picture a frame is drawn as: the bytes of the bitmap file a static picture holds, or the bytes of a metafile (a
        /// static one, or the presentation an object embedded or linked keeps, which is what AutoCAD 2021 shows of a sheet of
        /// Excel) with a key that tells the renderer's cache to play it into a bitmap when the picture is drawn
        /// (<see cref="CadMetafileBitmap"/>): a drawing of 911 sheets of Excel kept 1.6 GB of bitmaps when each was played at
        /// once, and keeps 40 MB of metafiles this way. Null where there is none a picture can be made of: an object with no
        /// presentation, a damaged file, a platform GDI is not on.
        /// </summary>
        private static OlePicture PictureFor(DxfOle2Frame frame)
        {
            try
            {
                byte[] data = frame.GetPictureData(out DxfOlePictureFormat format);

                if (data == null)
                {
                    data = frame.GetPresentationData(out format);
                }

                if (format == DxfOlePictureFormat.Dib)
                {
                    return new OlePicture { Bytes = data, Key = PictureKeyOf(data) };
                }

                if (data == null || format == DxfOlePictureFormat.None)
                {
                    return new OlePicture();
                }

                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                {
                    GeometryHelperLog.Debug(
                        "DisplayBuilder: the OLE2FRAME "
                            + (frame.Handle ?? string.Empty)
                            + " is drawn as its frame: a metafile is drawn through GDI, which only Windows has."
                    );
                    return new OlePicture();
                }

                return new OlePicture { Bytes = data, Key = PictureKeyOf(data, CadMetafileBitmap.KeyPrefix) };
            }
            catch (Exception)
            {
                return new OlePicture();
            }
        }

        /// <summary>A name for the bytes of a picture: a prefix, their length and a 64-bit hash of them, so that equal pictures share one decoded image.</summary>
        private static string PictureKeyOf(byte[] bytes, string prefix = "ole:")
        {
            ulong hash = 14695981039346656037UL;

            foreach (byte b in bytes)
            {
                hash = (hash ^ b) * 1099511628211UL;
            }

            return prefix
                + bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ":"
                + hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The kind of an object that cannot be drawn, written in the corner of its frame a tenth of its shorter side high, as the name of a picture not found is.</summary>
        private void AddKind(
            DxfOle2Frame frame,
            double ux,
            double uy,
            double vx,
            double vy,
            double x,
            double y,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            string kind;

            try
            {
                kind = frame.UserType;
            }
            catch (Exception)
            {
                kind = null;
            }

            AddCornerLabel(kind, x, y, ux, uy, vx, vy, list, style, handle, layerName);
        }
    }
}
