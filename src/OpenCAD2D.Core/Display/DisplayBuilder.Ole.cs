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
        /// in place keeps the old picture on the screen until the drawing is opened again. The app has no edit that does so, and a
        /// corner, a layer or a colour changed is not a change of the picture. Undo and redo read the drawing again, and so make
        /// new frames, which find their picture by the content of their binary instead (<see cref="BinaryKeyOf"/>) in the store
        /// the drawing keeps (<see cref="OlePictureStore"/>): a frame whose binary is the same is not decoded again, one whose
        /// binary changed is.
        /// </remarks>
        private static readonly ConditionalWeakTable<DxfOle2Frame, OlePicture> Pictures =
            new ConditionalWeakTable<DxfOle2Frame, OlePicture>();

        /// <summary>The pictures found by the binary of a frame, for each drawing, weakly, so that a closed drawing lets its pictures go.</summary>
        private static readonly ConditionalWeakTable<CadDocument, OlePictureStore> Stores =
            new ConditionalWeakTable<CadDocument, OlePictureStore>();

        /// <summary>How many bytes of pictures a drawing's store holds: the 910 sheets of Excel of a drawing of 188 MB are 45 MB of metafiles.</summary>
        private const long StoreLimit = 128L * 1024 * 1024;

        /// <summary>The bitmap a frame holds and its name; the bytes are null where it holds none.</summary>
        internal sealed class OlePicture
        {
            public byte[] Bytes;
            public string Key;

            /// <summary>Whether reading the picture threw (a machine short of memory, a damaged file): the frame is drawn bare for now, and a new frame of the same binary reads it again.</summary>
            public bool Failed;
        }

        /// <summary>The picture of a frame: the one kept for the frame object, else the one the drawing's store keeps for its binary, else read out of the binary and kept in both.</summary>
        private OlePicture PictureOf(DxfOle2Frame frame)
        {
            if (Pictures.TryGetValue(frame, out OlePicture kept))
            {
                return kept;
            }

            OlePictureStore store =
                _document == null ? null : Stores.GetValue(_document, _ => new OlePictureStore(StoreLimit));
            return Pictures.GetValue(frame, f => PictureFound(f, store));
        }

        private static OlePicture PictureFound(DxfOle2Frame frame, OlePictureStore store)
        {
            string key = store == null ? null : BinaryKeyOf(frame);

            if (key != null && store.TryGet(key, out OlePicture found))
            {
                return found;
            }

            OlePicture read = PictureFor(frame);

            if (key != null)
            {
                store.Add(key, read);
            }

            return read;
        }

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
                return new OlePicture { Failed = true };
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

        /// <summary>How many hexadecimal digits the first 124 bytes of a binary are: the head the picture is not read from (the corners, the sizes and scales, the signature, the fields MFC keeps), in front of the length of its compound file. The key leaves them out.</summary>
        private const int HeadDigits = 2 * 124;

        /// <summary>The value of each byte as a hexadecimal digit, as the binary of an OLE2FRAME is read (0 to 9, A to F, a to f); -1 for any other.</summary>
        private static readonly sbyte[] HexValue = MakeHexValue();

        private static sbyte[] MakeHexValue()
        {
            var values = new sbyte[256];

            for (int i = 0; i < values.Length; i++)
            {
                char c = (char)i;
                values[i] = (sbyte)(
                    c >= '0' && c <= '9' ? c - '0'
                    : c >= 'A' && c <= 'F' ? c - 'A' + 10
                    : c >= 'a' && c <= 'f' ? c - 'a' + 10
                    : -1
                );
            }

            return values;
        }

        /// <summary>
        /// A name for the binary of a frame, worked out from the bytes of its record with no group read and no string made: the
        /// groups 310 of the part of the record that is the type's own, as they are written, from the digit after the 124 bytes
        /// of the head the picture is not read from on, which hold the length of the compound file and the compound file and so
        /// all a picture is made from, in a 64-bit hash with their number. A frame moved, turned or scaled keeps its name;
        /// one whose compound file differs by a byte has another; two that write the same binary in other letters or lines have
        /// two, and the picture is read for each. A file with carriage returns and one without name the same binary alike.
        /// Naming the 910 frames of a drawing of 188 MB (556 MB of text) takes 0.27 s, where reading their pictures takes 4.4 s.
        /// </summary>
        /// <param name="frame">The frame.</param>
        /// <returns>The name; null where the record cannot be read this way (a group code of an unusual shape, no subclass of its
        /// own, as in a file of R12, a line of the head with an odd number of digits, as a file damaged by hand has, where the
        /// reader's pairs of digits and the count of the head differ), so that its picture is read out of it as it is without being looked for by name.</returns>
        internal static string BinaryKeyOf(DxfOle2Frame frame)
        {
            try
            {
                DxfItem item = frame.Item;

                if (item == null)
                {
                    return null;
                }

                DxfFile.Rec record = item.File.RecordAt(item, 0);
                byte[] bytes = record.Bytes;

                if (bytes == null || !DxfFile.TryPlainCode(bytes, record.Start, record.End, out _, out int at))
                {
                    return null;
                }

                // The group 0 that names the record: its value line is the first thing skipped.
                at = LineAfter(bytes, at, record.End, out _);
                ulong hash = 14695981039346656037UL;
                int skipped = 0;
                long hashed = 0;
                bool started = false;
                bool braced = false;

                while (at < record.End)
                {
                    if (!DxfFile.TryPlainCode(bytes, at, record.End, out int code, out int valueStart))
                    {
                        return null;
                    }

                    if (code == 310 && started && !braced)
                    {
                        int i = valueStart;
                        int lineDigits = 0;

                        // The digits of the head are told one by one; what follows them is taken as it is written, eight bytes at a
                        // time up to the word that holds the end of the line.
                        for (; i < record.End && skipped < HeadDigits && bytes[i] != (byte)'\n'; i++)
                        {
                            if (HexValue[bytes[i]] >= 0)
                            {
                                skipped++;
                                lineDigits++;
                            }
                        }

                        // The reader pairs the digits of each line and drops the last of an odd line, so a line of the head with an odd
                        // number of them puts the 124th byte one digit off where it is counted here.
                        if (skipped < HeadDigits && (lineDigits & 1) != 0)
                        {
                            return null;
                        }

                        int from = i;

                        for (; i + 8 <= record.End; i += 8)
                        {
                            ulong word = BitConverter.ToUInt64(bytes, i);
                            ulong lineFeed = word ^ 0x0A0A0A0A0A0A0A0AUL;
                            ulong carriage = word ^ 0x0D0D0D0D0D0D0D0DUL;

                            if (
                                (
                                    (
                                        ((lineFeed - 0x0101010101010101UL) & ~lineFeed)
                                        | ((carriage - 0x0101010101010101UL) & ~carriage)
                                    ) & 0x8080808080808080UL
                                ) != 0
                            )
                            {
                                break;
                            }

                            hash = (hash ^ word) * 1099511628211UL;
                            hash ^= hash >> 29;
                        }

                        long length = i - from;

                        // A carriage return before the line feed is no part of the line, as a file written with LF and one with CRLF
                        // hold the same binary.
                        for (; i < record.End && bytes[i] != (byte)'\n'; i++)
                        {
                            if (bytes[i] == (byte)'\r' && i + 1 < record.End && bytes[i + 1] == (byte)'\n')
                            {
                                continue;
                            }

                            hash = (hash ^ bytes[i]) * 1099511628211UL;
                            length++;
                        }

                        // The length of each line is part of the name: the reader drops the last digit of a line of an odd length, so
                        // the same digits cut in other lines can be another binary.
                        hash = (hash ^ (ulong)length) * 1099511628211UL;
                        hashed += length;
                        at = i < record.End ? i + 1 : record.End;
                        continue;
                    }

                    at = LineAfter(bytes, valueStart, record.End, out int valueEnd);

                    if (code == 1001)
                    {
                        break;
                    }

                    if (code == 102)
                    {
                        braced = StartsWithBrace(bytes, valueStart, valueEnd);
                    }
                    else if (code == 100 && !braced)
                    {
                        started |= !IsAcDbEntity(bytes, valueStart, valueEnd);
                    }
                }

                if (!started)
                {
                    return null;
                }

                hash = (hash ^ (ulong)hashed) * 1099511628211UL;
                return "ole2:"
                    + hashed.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ":"
                    + hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Where the line that begins at a point ends (a carriage return before its line feed left out) and where the next begins.</summary>
        private static int LineAfter(byte[] bytes, int at, int length, out int lineEnd)
        {
            int feed = at < length ? Array.IndexOf(bytes, (byte)'\n', at, length - at) : -1;
            lineEnd = feed < 0 ? length : feed;

            if (lineEnd > at && bytes[lineEnd - 1] == (byte)'\r')
            {
                lineEnd--;
            }

            return feed < 0 ? length : feed + 1;
        }

        /// <summary>Whether the value of a group, ignoring white space at its start, opens with a brace: the group 102 that begins a block of an application's groups.</summary>
        private static bool StartsWithBrace(byte[] bytes, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                if (bytes[i] != (byte)' ' && (bytes[i] < 9 || bytes[i] > 13))
                {
                    return bytes[i] == (byte)'{';
                }
            }

            return false;
        }

        /// <summary>Whether the value of a group is the name of the first subclass of an entity, AcDbEntity, white space at either end ignored.</summary>
        private static bool IsAcDbEntity(byte[] bytes, int start, int end)
        {
            while (start < end && (bytes[start] == (byte)' ' || bytes[start] == (byte)'\t'))
            {
                start++;
            }

            while (end > start && (bytes[end - 1] == (byte)' ' || bytes[end - 1] == (byte)'\t'))
            {
                end--;
            }

            const string name = "AcDbEntity";

            if (end - start != name.Length)
            {
                return false;
            }

            for (int i = 0; i < name.Length; i++)
            {
                if (bytes[start + i] != (byte)name[i])
                {
                    return false;
                }
            }

            return true;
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
