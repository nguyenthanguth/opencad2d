using System;

namespace OpenCAD2D
{
    /// <summary>
    /// Truevision TGA (.tga): colour-mapped (type 1), true colour (2) and grey (3), plain or run-length coded (types 9, 10 and
    /// 11), of 8, 15, 16, 24 or 32 bits a pixel, from the top or the bottom, from the left or the right. A TGA has no
    /// signature, so a file is taken for one by its name or by a header that makes sense; it gives no resolution.
    /// </summary>
    internal static class CadTgaFile
    {
        /// <summary>Whether the 18 bytes of a TGA header describe a picture this reads.</summary>
        internal static bool LooksLikeTga(byte[] d)
        {
            if (d.Length < 18)
            {
                return false;
            }

            int mapType = d[1];
            int type = d[2];
            int bits = d[16];
            int width = d[12] | (d[13] << 8);
            int height = d[14] | (d[15] << 8);

            if (width <= 0 || height <= 0 || mapType > 1)
            {
                return false;
            }

            switch (type)
            {
                case 1:
                case 9:
                    return mapType == 1 && bits == 8 && IsMapDepth(d[7]);
                case 2:
                case 10:
                    return bits == 15 || bits == 16 || bits == 24 || bits == 32;
                case 3:
                case 11:
                    return bits == 8;
                default:
                    return false;
            }
        }

        /// <summary>Reads a TGA: its size, and its pixels where asked.</summary>
        /// <param name="d">The bytes of the file.</param>
        /// <param name="pixels">Whether to decode the pixels.</param>
        /// <param name="raster">The picture; null where the bytes are no TGA this reads.</param>
        internal static bool TryRead(byte[] d, bool pixels, out CadRaster raster)
        {
            raster = null;

            if (!LooksLikeTga(d))
            {
                return false;
            }

            int idLength = d[0];
            int type = d[2];
            int mapStart = d[3] | (d[4] << 8);
            int mapLength = d[5] | (d[6] << 8);
            int mapBits = d[7];
            int width = d[12] | (d[13] << 8);
            int height = d[14] | (d[15] << 8);
            int bits = d[16];
            int descriptor = d[17];
            bool top = (descriptor & 0x20) != 0;
            bool right = (descriptor & 0x10) != 0;
            bool alpha = bits == 32 && (descriptor & 0x0F) == 8;
            raster = new CadRaster { Width = width, Height = height };

            if (!pixels)
            {
                return true;
            }

            int perPixel = (bits + 7) / 8;
            int mapEntry = (mapBits + 7) / 8;
            int at = 18 + idLength;
            int[] map = null;
            byte[] mapA = null;

            if (d[1] == 1)
            {
                // A true colour or grey picture with a colour map (legal) has the map skipped, not looked its pixels up in.
                if (type == 1 || type == 9)
                {
                    int mapSize = Math.Max(256, mapStart + mapLength);
                    map = new int[mapSize];

                    if (mapBits == 32 && (descriptor & 0x0F) == 8)
                    {
                        mapA = new byte[mapSize];
                    }
                }

                for (int i = 0; map != null && i < mapLength && at + (i + 1) * mapEntry <= d.Length; i++)
                {
                    int entryAt = at + i * mapEntry;
                    map[mapStart + i] = Colour(d, entryAt, mapBits);

                    if (mapA != null)
                    {
                        mapA[mapStart + i] = d[entryAt + 3];
                    }
                }

                at += mapLength * mapEntry;
            }

            long total = (long)width * height;

            if (total > CadRasterReader.MostRawPixels || at >= d.Length)
            {
                raster = null;
                return false;
            }

            var row = new byte[width * 4];

            if (type >= 9)
            {
                var sink = new CadRasterSink(raster, !top);
                var rowRaw = new byte[width * perPixel];
                int runLeft = 0;
                bool runRepeat = false;
                int repeatAt = 0;

                for (int y = 0; y < height; y++)
                {
                    int decoded = 0;

                    while (decoded < width)
                    {
                        if (runLeft == 0)
                        {
                            if (at >= d.Length)
                            {
                                break;
                            }

                            int packet = d[at++];
                            runLeft = (packet & 0x7F) + 1;
                            runRepeat = (packet & 0x80) != 0;

                            if (runRepeat)
                            {
                                if (at + perPixel > d.Length)
                                {
                                    runLeft = 0;
                                    at = d.Length;
                                    break;
                                }

                                repeatAt = at;
                                at += perPixel;
                            }
                        }

                        int step = Math.Min(runLeft, width - decoded);

                        if (runRepeat)
                        {
                            for (int i = 0; i < step; i++)
                            {
                                Buffer.BlockCopy(d, repeatAt, rowRaw, (decoded + i) * perPixel, perPixel);
                            }

                            decoded += step;
                            runLeft -= step;
                        }
                        else
                        {
                            int available = Math.Min(step, (d.Length - at) / perPixel);

                            if (available > 0)
                            {
                                Buffer.BlockCopy(d, at, rowRaw, decoded * perPixel, available * perPixel);
                                at += available * perPixel;
                                decoded += available;
                                runLeft -= available;
                            }

                            if (available < step)
                            {
                                at = d.Length;
                                runLeft = 0;
                                break;
                            }
                        }
                    }

                    for (int x = 0; x < width; x++)
                    {
                        int src = right ? width - 1 - x : x;
                        WritePixel(
                            row,
                            x,
                            src < decoded ? rowRaw : null,
                            src * perPixel,
                            perPixel,
                            type,
                            bits,
                            alpha,
                            map,
                            mapA
                        );
                    }

                    sink.Add(row, 0);

                    if (at >= d.Length && runLeft == 0)
                    {
                        break;
                    }
                }

                raster = sink.Finish();
                return true;
            }

            var topSink = new CadRasterSink(raster);

            for (int y = 0; y < height; y++)
            {
                int source = top ? y : height - 1 - y;
                long start = (long)at + (long)source * width * perPixel;

                for (int x = 0; x < width; x++)
                {
                    long p = start + (long)(right ? width - 1 - x : x) * perPixel;
                    WritePixel(
                        row,
                        x,
                        p + perPixel <= d.Length ? d : null,
                        (int)p,
                        perPixel,
                        type,
                        bits,
                        alpha,
                        map,
                        mapA
                    );
                }

                topSink.Add(row, 0);
            }

            raster = topSink.Finish();
            return true;
        }

        private static void WritePixel(
            byte[] row,
            int x,
            byte[] source,
            int p,
            int perPixel,
            int type,
            int bits,
            bool alpha,
            int[] map,
            byte[] mapA
        )
        {
            int c;
            int a = 255;

            if (source == null || p + perPixel > source.Length)
            {
                // A file cut short: what it lacks is transparent.
                c = 0;
                a = 0;
            }
            else if (map != null)
            {
                int index = source[p];
                c = map[index];

                if (mapA != null)
                {
                    a = mapA[index];
                }
            }
            else if (type == 3 || type == 11)
            {
                c = (source[p] << 16) | (source[p] << 8) | source[p];
            }
            else
            {
                c = Colour(source, p, bits);

                if (alpha)
                {
                    a = source[p + 3];
                }
            }

            row[4 * x] = (byte)(c >> 16);
            row[4 * x + 1] = (byte)(c >> 8);
            row[4 * x + 2] = (byte)c;
            row[4 * x + 3] = (byte)a;
        }

        private static bool IsMapDepth(int bits) => bits == 15 || bits == 16 || bits == 24 || bits == 32;

        /// <summary>A colour of 15 or 16 bits (5 each of blue, green and red, the top bit of 16 an attribute), 24 or 32 bits (blue, green, red, then alpha), as RGB.</summary>
        private static int Colour(byte[] d, int at, int bits)
        {
            if (bits == 15 || bits == 16)
            {
                int v = d[at] | (d[at + 1] << 8);
                int b = v & 31;
                int g = (v >> 5) & 31;
                int r = (v >> 10) & 31;
                return (((r * 255 + 15) / 31) << 16) | (((g * 255 + 15) / 31) << 8) | ((b * 255 + 15) / 31);
            }

            return (d[at + 2] << 16) | (d[at + 1] << 8) | d[at];
        }
    }
}
