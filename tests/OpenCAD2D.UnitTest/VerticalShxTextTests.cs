using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Vertical SHX text styles (<see cref="DxfTextStyleTableRecord.IsVertical"/>): display stroke stacking, ink box matching
    /// <c>TextInk</c>/<c>GeometricExtents</c>, justifications, multi-column stepping, picking on vertical letters, and
    /// <c>MIRROR</c> under <c>MIRRTEXT</c> 0 and 1, all checked against AutoCAD 2021 headless <c>accoreconsole</c> numbers.
    /// </summary>
    public sealed class VerticalShxTextTests : IDisposable
    {
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        // Synthetic txt.shx-equivalent unifont (above=6, below=2, modes=2) with opcode 14 vertical commands:
        // Horizontal: 'A'/'B'/'H' ink [0..4] x [0..6] advance (6,0); '1' ink [0..2] x [0..6] advance (4,0); ' ' advance (6,0).
        // Vertical (opcode 14 applied): 'A'/'B'/'H' ink [-2..2] x [-6..0] advance (0,-9); '1' ink [-1..1] x [-6..0] advance (0,-9);
        // ' ' advance (0,-8); '\n' (10) vertical column step (+9, 0).
        private static byte[] TxtVerticalFont()
        {
            var letters = new SortedDictionary<int, byte[]>
            {
                ['\n'] = new byte[] { 2, 14, 8, 9, 0, 0 },
                [' '] = new byte[] { 2, 0x60, 14, 8, 0xFA, 0xF8, 0 },
                ['?'] = new byte[] { 2, 14, 8, 0xFE, 0xFA, 1, 0x64, 0x30, 2, 0x6C, 0x20, 14, 8, 0xFD, 0xFD, 0 },
                ['1'] = new byte[]
                {
                    2,
                    14,
                    8,
                    0xFF,
                    0xFA,
                    8,
                    1,
                    0,
                    1,
                    8,
                    0,
                    6,
                    2,
                    8,
                    0xFF,
                    0xFA,
                    1,
                    8,
                    2,
                    0,
                    2,
                    8,
                    2,
                    0,
                    14,
                    8,
                    0xFD,
                    0xFD,
                    0,
                },
                ['A'] = new byte[]
                {
                    2,
                    14,
                    8,
                    0xFE,
                    0xFA,
                    1,
                    8,
                    0,
                    2,
                    8,
                    2,
                    4,
                    8,
                    2,
                    0xFC,
                    8,
                    0,
                    0xFE,
                    2,
                    8,
                    2,
                    0,
                    14,
                    8,
                    0xFC,
                    0xFD,
                    0,
                },
                ['B'] = new byte[] { 2, 14, 8, 0xFE, 0xFA, 1, 0x64, 0x40, 2, 0x6C, 0x20, 14, 8, 0xFC, 0xFD, 0 },
                ['H'] = new byte[]
                {
                    2,
                    14,
                    8,
                    0xFE,
                    0xFA,
                    1,
                    8,
                    0,
                    6,
                    2,
                    8,
                    4,
                    0,
                    1,
                    8,
                    0,
                    0xFA,
                    2,
                    8,
                    2,
                    0,
                    14,
                    8,
                    0xFC,
                    0xFD,
                    0,
                },
            };
            return BuildUnifont(6, 2, 2, letters);
        }

        // Synthetic romans.shx-equivalent unifont (above=21, below=7, modes=2):
        // Vertical '1' is asymmetric: ink [-4..1] x [-21..0] (at h=10: [-40/21..10/21] x [-10..0]), advance (0,-30);
        // 'A' ink [-8..8] x [-21..0], advance (0,-30); '\n' (10) vertical column step (+30, 0).
        private static byte[] RomansVerticalFont()
        {
            var letters = new SortedDictionary<int, byte[]>
            {
                ['\n'] = new byte[] { 2, 14, 8, 30, 0, 0 },
                [' '] = new byte[] { 2, 8, 21, 0, 14, 8, 0xEB, 0xE2, 0 },
                ['1'] = new byte[]
                {
                    2,
                    14,
                    8,
                    0xF8,
                    0xEB,
                    14,
                    5,
                    8,
                    4,
                    0,
                    1,
                    8,
                    5,
                    21,
                    2,
                    8,
                    12,
                    0xEB,
                    14,
                    6,
                    14,
                    8,
                    8,
                    0xF7,
                    0,
                },
                ['A'] = new byte[]
                {
                    2,
                    14,
                    8,
                    0xF7,
                    0xEB,
                    14,
                    5,
                    8,
                    1,
                    0,
                    1,
                    8,
                    16,
                    21,
                    2,
                    8,
                    1,
                    0xEB,
                    14,
                    6,
                    14,
                    8,
                    9,
                    0xF7,
                    0,
                },
            };
            return BuildUnifont(21, 7, 2, letters);
        }

        private static byte[] BuildUnifont(byte above, byte below, byte modes, SortedDictionary<int, byte[]> letters)
        {
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 unifont 1.0\r\n\x1A"));
            byte[] info = Encoding
                .ASCII.GetBytes("VERT\0")
                .Concat(new byte[] { above, below, modes, 0, 0, 0 })
                .ToArray();
            U16(bytes, letters.Count + 1);
            U16(bytes, 0);
            U16(bytes, info.Length);
            bytes.AddRange(info);

            foreach (KeyValuePair<int, byte[]> letter in letters)
            {
                byte[] record = new byte[] { (byte)'n', 0 }
                    .Concat(letter.Value)
                    .ToArray();
                U16(bytes, letter.Key);
                U16(bytes, record.Length);
                bytes.AddRange(record);
            }

            return bytes.ToArray();
        }

        private static void U16(List<byte> bytes, int value)
        {
            bytes.Add((byte)(value & 0xFF));
            bytes.Add((byte)((value >> 8) & 0xFF));
        }

        private CadDocument MakeDocument(bool setDatabaseFontPath = true)
        {
            _folder.Write("vtxt.shx", TxtVerticalFont());
            _folder.Write("vrom.shx", RomansVerticalFont());
            var database = new DxfDatabase("AC1032");

            if (setDatabaseFontPath)
            {
                database.FontSearchPath = _folder.FullPath;
            }

            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "SV_TXT",
                    FileName = "vtxt.shx",
                    IsVertical = true,
                }
            );
            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "SH_TXT",
                    FileName = "vtxt.shx",
                    IsVertical = false,
                }
            );
            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "SV_ROM",
                    FileName = "vrom.shx",
                    IsVertical = true,
                }
            );
            CadDocument document = CadDocument.From(database);
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, null, null, f => f == "Arial");
            return document;
        }

        // AutoCAD 2021 gives 323.13 degrees; GeometryHelper reads an aligned text's angle from its points, here -36.87,
        // the same direction.
        private static double FullTurn(double angle) => angle < 0.0 ? angle + 2.0 * Math.PI : angle;

        private static DxfDBText AddText(
            CadDocument document,
            string style,
            string words,
            double height = 10.0,
            DxfTextHorizontalMode horizontal = DxfTextHorizontalMode.TextLeft,
            DxfTextVerticalMode vertical = DxfTextVerticalMode.TextBase,
            GeoPoint3? anchor = null,
            double rotation = 0.0,
            double widthFactor = 1.0,
            double oblique = 0.0,
            bool backward = false,
            bool upsideDown = false
        )
        {
            GeoPoint3 at = anchor ?? new GeoPoint3(0.0, 0.0, 0.0);
            var text = new DxfDBText
            {
                TextStyleName = style,
                TextString = words,
                Height = height,
                Rotation = rotation,
                WidthFactor = widthFactor,
                Oblique = oblique,
                IsMirroredInX = backward,
                IsMirroredInY = upsideDown,
                HorizontalMode = horizontal,
                VerticalMode = vertical,
            };

            if (horizontal != DxfTextHorizontalMode.TextLeft || vertical != DxfTextVerticalMode.TextBase)
            {
                text.AlignmentPoint = at;
            }
            else
            {
                text.Position = at;
            }

            document.Database.ModelSpace.AppendEntity(text);
            return text;
        }

        private static DisplayBox StrokeBox(DisplayText2 item)
        {
            Assert.NotNull(item.Strokes);
            Assert.NotEmpty(item.Strokes);
            DisplayBox box = DisplayBox.Empty;

            foreach (double[] stroke in item.Strokes)
            {
                for (int i = 0; i + 1 < stroke.Length; i += 2)
                {
                    box = box.Add(stroke[i], stroke[i + 1]);
                }
            }

            return box;
        }

        private static void AssertBox(
            DisplayBox actual,
            double minX,
            double minY,
            double maxX,
            double maxY,
            int digits = 5
        )
        {
            Assert.Equal(minX, actual.MinX, digits);
            Assert.Equal(minY, actual.MinY, digits);
            Assert.Equal(maxX, actual.MaxX, digits);
            Assert.Equal(maxY, actual.MaxY, digits);
        }

        [Fact]
        public void DisplayInkBox_EqualsTextInkVerticalBox_AndMatchesAutoCad()
        {
            CadDocument document = MakeDocument();
            DxfDBText ab1 = AddText(document, "SV_TXT", "AB1");
            DxfDBText rom1 = AddText(document, "SV_ROM", "1", anchor: new GeoPoint3(100.0, 0.0, 0.0));

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            DisplayText2 shownAb1 = list.Items.OfType<DisplayText2>().Single(i => i.Handle == ab1.Handle);
            DisplayText2 shownRom1 = list.Items.OfType<DisplayText2>().Single(i => i.Handle == rom1.Handle);

            // AutoCAD 2021: txt.shx "AB1" h=10 -> (-3.333333, -40) .. (3.333333, 0).
            Assert.True(document.TextInk(ab1, out double startAb1, out double leftAb1, out double rightAb1));
            Assert.True(document.TextInkHeight(ab1, out double bottomAb1, out double topAb1));
            Assert.Equal(0.0, startAb1, 6);
            Assert.Equal(-10.0 / 3.0, leftAb1, 6);
            Assert.Equal(10.0 / 3.0, rightAb1, 6);
            Assert.Equal(-40.0, bottomAb1, 6);
            Assert.Equal(0.0, topAb1, 6);

            AssertBox(StrokeBox(shownAb1), leftAb1, bottomAb1, rightAb1, topAb1);
            AssertBox(shownAb1.Bounds, leftAb1, bottomAb1, rightAb1, topAb1);

            // AutoCAD 2021: romans.shx "1" h=10 -> (-1.904762, -10) .. (0.476190, 0).
            Assert.True(document.TextInk(rom1, out double startRom1, out double leftRom1, out double rightRom1));
            Assert.True(document.TextInkHeight(rom1, out double bottomRom1, out double topRom1));
            Assert.Equal(0.0, startRom1, 6);
            Assert.Equal(-40.0 / 21.0, leftRom1, 6);
            Assert.Equal(10.0 / 21.0, rightRom1, 6);
            Assert.Equal(-10.0, bottomRom1, 6);
            Assert.Equal(0.0, topRom1, 6);

            AssertBox(StrokeBox(shownRom1), 100.0 + leftRom1, bottomRom1, 100.0 + rightRom1, topRom1);
            AssertBox(shownRom1.Bounds, 100.0 + leftRom1, bottomRom1, 100.0 + rightRom1, topRom1);
        }

        [Fact]
        public void VerticalText_WidthFactorObliqueRotationAndFlags_MatchAutoCadExtents()
        {
            CadDocument document = MakeDocument();
            double obl15 = Math.PI / 12.0;
            DxfDBText wf15 = AddText(document, "SV_TXT", "AB1", widthFactor: 1.5);
            DxfDBText slanted = AddText(document, "SV_TXT", "AB1", oblique: obl15);
            DxfDBText rot90 = AddText(document, "SV_TXT", "AB1", rotation: Math.PI / 2.0);
            DxfDBText backward = AddText(document, "SV_ROM", "1", backward: true);
            DxfDBText upsideDown = AddText(document, "SV_ROM", "1", upsideDown: true);
            DxfDBText underlined = AddText(document, "SV_TXT", "%%uAB");

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            DisplayText2 ItemOf(DxfDBText t) => list.Items.OfType<DisplayText2>().Single(i => i.Handle == t.Handle);

            // Width factor 1.5 scales X only: (-5, -40) .. (5, 0).
            AssertBox(ItemOf(wf15).Bounds, -5.0, -40.0, 5.0, 0.0);
            AssertBox(StrokeBox(ItemOf(wf15)), -5.0, -40.0, 5.0, 0.0);

            // Oblique 15 deg: (-12.384634, -40) .. (1.547005, 0).
            AssertBox(ItemOf(slanted).Bounds, -12.384634363911576, -40.0, 1.5470053837925157, 0.0);
            AssertBox(StrokeBox(ItemOf(slanted)), -12.384634363911576, -40.0, 1.5470053837925157, 0.0);

            // Rotation +90 deg: (0, -3.333333) .. (40, 3.333333).
            AssertBox(ItemOf(rot90).Bounds, 0.0, -10.0 / 3.0, 40.0, 10.0 / 3.0);
            AssertBox(StrokeBox(ItemOf(rot90)), 0.0, -10.0 / 3.0, 40.0, 10.0 / 3.0);

            // Backward (71=2) on romans "1": X negated (-0.476190, -10) .. (1.904762, 0).
            AssertBox(ItemOf(backward).Bounds, -10.0 / 21.0, -10.0, 40.0 / 21.0, 0.0);
            AssertBox(StrokeBox(ItemOf(backward)), -10.0 / 21.0, -10.0, 40.0 / 21.0, 0.0);

            // Upside-down (71=4) on romans "1": Y negated (-1.904762, 0) .. (0.476190, 10).
            AssertBox(ItemOf(upsideDown).Bounds, -40.0 / 21.0, 0.0, 10.0 / 21.0, 10.0);
            AssertBox(StrokeBox(ItemOf(upsideDown)), -40.0 / 21.0, 0.0, 10.0 / 21.0, 10.0);

            // %%u on vertical SHX draws no horizontal underline bar: box stays (-3.333333, -25) .. (3.333333, 0).
            AssertBox(ItemOf(underlined).Bounds, -10.0 / 3.0, -25.0, 10.0 / 3.0, 0.0);
            AssertBox(StrokeBox(ItemOf(underlined)), -10.0 / 3.0, -25.0, 10.0 / 3.0, 0.0);
        }

        [Fact]
        public void VerticalTextJustifications_ShiftAlongLocalY_AndIgnoreVerticalMode()
        {
            CadDocument document = MakeDocument();
            GeoPoint3 pt = new GeoPoint3(100.0, 50.0, 0.0);

            DxfDBText center = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextCenter,
                DxfTextVerticalMode.TextBase,
                pt
            );
            DxfDBText right = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextRight,
                DxfTextVerticalMode.TextBase,
                pt
            );
            DxfDBText middle = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextMid,
                DxfTextVerticalMode.TextBase,
                pt
            );
            DxfDBText tl = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextLeft,
                DxfTextVerticalMode.TextTop,
                pt
            );
            DxfDBText mc = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextCenter,
                DxfTextVerticalMode.TextVerticalMid,
                pt
            );
            DxfDBText br = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextRight,
                DxfTextVerticalMode.TextBottom,
                pt
            );

            // Aligned vertical text from (10, 50) to (10, -10) fits height to 15 -> box (5, -10) .. (15, 50).
            var aligned = new DxfDBText
            {
                TextStyleName = "SV_TXT",
                TextString = "AB1",
                Height = 10.0,
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                Position = new GeoPoint3(10.0, 50.0, 0.0),
                AlignmentPoint = new GeoPoint3(10.0, -10.0, 0.0),
            };
            document.Database.ModelSpace.AppendEntity(aligned);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            DisplayText2 ItemOf(DxfDBText t) => list.Items.OfType<DisplayText2>().Single(i => i.Handle == t.Handle);

            double halfW = 10.0 / 3.0;
            // Center / Middle / MC: ink spans y = 30 .. 70.
            AssertBox(ItemOf(center).Bounds, 100.0 - halfW, 30.0, 100.0 + halfW, 70.0);
            AssertBox(ItemOf(middle).Bounds, 100.0 - halfW, 30.0, 100.0 + halfW, 70.0);
            AssertBox(ItemOf(mc).Bounds, 100.0 - halfW, 30.0, 100.0 + halfW, 70.0);

            // Right / BR: ink spans y = 50 .. 90.
            AssertBox(ItemOf(right).Bounds, 100.0 - halfW, 50.0, 100.0 + halfW, 90.0);
            AssertBox(ItemOf(br).Bounds, 100.0 - halfW, 50.0, 100.0 + halfW, 90.0);

            // TL (72=0, 73=3): vertical mode ignored, ink spans y = 10 .. 50.
            AssertBox(ItemOf(tl).Bounds, 100.0 - halfW, 10.0, 100.0 + halfW, 50.0);

            // Aligned: ink spans x = 5 .. 15, y = -10 .. 50.
            AssertBox(ItemOf(aligned).Bounds, 5.0, -10.0, 15.0, 50.0);
            AssertBox(StrokeBox(ItemOf(aligned)), 5.0, -10.0, 15.0, 50.0);
        }

        [Fact]
        public void VerticalText_MultiColumnNewlines_PlaceEachLineInAColumnToTheRight()
        {
            ShxFont font = ShxFont.Read(TxtVerticalFont());
            var face = new CadFontFace("vtxt.shx", font, null, null);

            // Two lines on txt.shx (LF vertical advance = 9 -> 15.0 at h=10, wf=1.0; 22.5 at wf=1.5):
            // column 0 at x=0, column 1 at x=15 (or 22.5).
            List<double[]> strokes = ShxText.Strokes(
                face,
                "AB\nAB",
                0.0,
                0.0,
                10.0,
                0.0,
                1.0,
                0,
                0,
                0.0,
                false,
                0.0,
                out double width,
                out bool hasFrame,
                out double fx0,
                out double fy0,
                out double fx1,
                out double fy1,
                null,
                verticalStyle: true
            );

            Assert.True(hasFrame);
            double halfW = 10.0 / 3.0;
            Assert.Equal(-halfW, fx0, 5);
            Assert.Equal(-25.0, fy0, 5);
            Assert.Equal(15.0 + halfW, fx1, 5);
            Assert.Equal(0.0, fy1, 5);
            Assert.Equal(15.0 + (2.0 * halfW), width, 5);

            DisplayBox strokeBox = DisplayBox.Empty;

            foreach (double[] stroke in strokes)
            {
                for (int i = 0; i + 1 < stroke.Length; i += 2)
                {
                    strokeBox = strokeBox.Add(stroke[i], stroke[i + 1]);
                }
            }

            AssertBox(strokeBox, -halfW, -25.0, 15.0 + halfW, 0.0);

            // Width factor 1.5 steps the second column to x = 22.5 (AutoCAD 2021 COL2_WF15).
            ShxText.Strokes(
                face,
                "AB\nAB",
                0.0,
                0.0,
                10.0,
                0.0,
                1.5,
                0,
                0,
                0.0,
                false,
                0.0,
                out _,
                out bool hasWfFrame,
                out double wfx0,
                out double wfy0,
                out double wfx1,
                out double wfy1,
                null,
                verticalStyle: true
            );
            Assert.True(hasWfFrame);
            Assert.Equal(-5.0, wfx0, 5);
            Assert.Equal(-25.0, wfy0, 5);
            Assert.Equal(27.5, wfx1, 5);
            Assert.Equal(0.0, wfy1, 5);
        }

        [Fact]
        public void DisplayAndTextInk_StayConsistent_WithoutDatabaseFontSearchPath()
        {
            // When FontSearchPath is unset on DxfDatabase, ShxBox cannot measure via GeometryHelper directly and
            // DisplayBuilder falls back to ShxText.Strokes; display, TextInk, picking and MIRROR must still match.
            CadDocument document = MakeDocument(setDatabaseFontPath: false);
            DxfDBText text = AddText(document, "SV_TXT", "AB1", anchor: new GeoPoint3(20.0, 40.0, 0.0));

            Assert.True(document.TextInk(text, out double start, out double left, out double right));
            Assert.True(document.TextInkHeight(text, out double bottom, out double top));
            Assert.Equal(0.0, start, 6);
            Assert.Equal(-10.0 / 3.0, left, 6);
            Assert.Equal(10.0 / 3.0, right, 6);
            Assert.Equal(-40.0, bottom, 6);
            Assert.Equal(0.0, top, 6);

            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
            AssertBox(shown.Bounds, 20.0 + left, 40.0 + bottom, 20.0 + right, 40.0 + top);

            PickIndex index = document.GetPickIndex(document.ModelSpace);
            Assert.Contains(text.Handle, index.Pick(20.0, 20.0, 1.0));
            Assert.DoesNotContain(text.Handle, index.Pick(35.0, 45.0, 1.0));

            document.Database.Mirrtext = false;
            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { text.Handle });
            Run(session, "MIRROR", new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0), "No");
            DxfDBText mirrored = document.Database.ModelSpace.OfType<DxfDBText>().Last();
            Assert.Equal(20.0, mirrored.Position.X, 5);
            Assert.Equal(60.0, mirrored.Position.Y, 5);
        }

        [Fact]
        public void Picking_HitsVerticalLetters_AndMissesHorizontalArea()
        {
            CadDocument document = MakeDocument();
            DxfDBText text = AddText(document, "SV_TXT", "AB1");

            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // Vertical column runs x in [-3.333, 3.333], y in [-40, 0].
            Assert.Contains(text.Handle, index.Pick(0.0, -5.0, 1.0));
            Assert.Contains(text.Handle, index.Pick(0.0, -20.0, 1.0));
            Assert.Contains(text.Handle, index.Pick(0.0, -35.0, 1.0));

            // Old horizontal area (x in [10..25], y in [0..10]) must NOT pick the vertical text.
            Assert.DoesNotContain(text.Handle, index.Pick(15.0, 5.0, 1.0));
            Assert.DoesNotContain(text.Handle, index.Pick(20.0, 5.0, 1.0));

            // Crossing and window selection around the vertical column hit; box over horizontal area misses.
            Assert.Contains(text.Handle, index.Crossing(new DisplayBox(-5.0, -38.0, 5.0, -32.0)));
            Assert.DoesNotContain(text.Handle, index.Crossing(new DisplayBox(10.0, 2.0, 25.0, 8.0)));
            Assert.Contains(text.Handle, index.Window(new DisplayBox(-5.0, -42.0, 5.0, 2.0)));
            Assert.DoesNotContain(text.Handle, index.Window(new DisplayBox(-1.0, -1.0, 30.0, 12.0)));
        }

        [Fact]
        public void Mirror_VerticalShxText_MirrtextZero_MatchesAutoCad2021Numbers()
        {
            CadDocument document = MakeDocument();
            document.Database.Mirrtext = false;

            DxfDBText leftTxt = AddText(document, "SV_TXT", "AB1", anchor: new GeoPoint3(20.0, 40.0, 0.0));
            DxfDBText centerTxt = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextCenter,
                DxfTextVerticalMode.TextBase,
                new GeoPoint3(20.0, 40.0, 0.0)
            );
            DxfDBText rightTxt = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextRight,
                DxfTextVerticalMode.TextBase,
                new GeoPoint3(20.0, 40.0, 0.0)
            );
            DxfDBText tlTxt = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextLeft,
                DxfTextVerticalMode.TextTop,
                new GeoPoint3(20.0, 40.0, 0.0)
            );
            DxfDBText rot30Txt = AddText(
                document,
                "SV_TXT",
                "AB1",
                anchor: new GeoPoint3(20.0, 40.0, 0.0),
                rotation: Math.PI / 6.0
            );
            DxfDBText rom1 = AddText(document, "SV_ROM", "1", anchor: new GeoPoint3(20.0, 40.0, 0.0));
            DxfDBText middleTxt = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextMid,
                DxfTextVerticalMode.TextBase,
                new GeoPoint3(20.0, 40.0, 0.0)
            );
            DxfDBText brTxt = AddText(
                document,
                "SV_TXT",
                "AB1",
                10.0,
                DxfTextHorizontalMode.TextRight,
                DxfTextVerticalMode.TextBottom,
                new GeoPoint3(20.0, 40.0, 0.0)
            );
            var alignedDiag = new DxfDBText
            {
                TextStyleName = "SV_TXT",
                TextString = "AB1",
                Height = 12.5,
                Rotation = Math.Atan2(-40.0, 30.0) + (Math.PI / 2.0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                Position = new GeoPoint3(10.0, 50.0, 0.0),
                AlignmentPoint = new GeoPoint3(40.0, 10.0, 0.0),
            };
            document.Database.ModelSpace.AppendEntity(alignedDiag);
            var fitVert = new DxfDBText
            {
                TextStyleName = "SV_TXT",
                TextString = "AB1",
                Height = 10.0,
                HorizontalMode = DxfTextHorizontalMode.TextFit,
                Position = new GeoPoint3(10.0, 50.0, 0.0),
                AlignmentPoint = new GeoPoint3(10.0, -10.0, 0.0),
            };
            document.Database.ModelSpace.AppendEntity(fitVert);

            CadCommandSession session = Session(document);

            DxfDBText MirrorCopy(DxfDBText src, GeoPoint2 p1, GeoPoint2 p2)
            {
                document.Selection.Set(new[] { src.Handle });
                Run(session, "MIRROR", p1, p2, "No");
                return document.Database.ModelSpace.OfType<DxfDBText>().Last();
            }

            // Mirror across x = 40:
            DxfDBText lX = MirrorCopy(leftTxt, new GeoPoint2(40.0, 0.0), new GeoPoint2(40.0, 100.0));
            Assert.Equal(60.0, lX.Position.X, 5);
            Assert.Equal(40.0, lX.Position.Y, 5);
            Assert.Equal(0.0, lX.Rotation, 5);

            // Asymmetric romans.shx "1" across x = 40 stays at x = 60 (no horizontal ink-center shift).
            DxfDBText romX = MirrorCopy(rom1, new GeoPoint2(40.0, 0.0), new GeoPoint2(40.0, 100.0));
            Assert.Equal(60.0, romX.Position.X, 5);
            Assert.Equal(40.0, romX.Position.Y, 5);
            Assert.Equal(0.0, romX.Rotation, 5);

            // Mirror across y = 30:
            // AutoCAD M0_TXT_L_Y30: 10 = (20, 60)
            DxfDBText lY = MirrorCopy(leftTxt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, lY.Position.X, 5);
            Assert.Equal(60.0, lY.Position.Y, 5);
            Assert.Equal(0.0, lY.Rotation, 5);

            // AutoCAD M0_TXT_C_Y30: 10 = (20, 40), 11 = (20, 20)
            DxfDBText cY = MirrorCopy(centerTxt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, cY.Position.X, 5);
            Assert.Equal(40.0, cY.Position.Y, 5);
            Assert.Equal(20.0, cY.AlignmentPoint.X, 5);
            Assert.Equal(20.0, cY.AlignmentPoint.Y, 5);

            // AutoCAD M0_TXT_R_Y30: 10 = (20, 20), 11 = (20, -20)
            DxfDBText rY = MirrorCopy(rightTxt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, rY.Position.X, 5);
            Assert.Equal(20.0, rY.Position.Y, 5);
            Assert.Equal(20.0, rY.AlignmentPoint.X, 5);
            Assert.Equal(-20.0, rY.AlignmentPoint.Y, 5);

            // AutoCAD M0_TXT_TL_Y30: 10 = (20, 60), 11 = (20, 60)
            DxfDBText tlY = MirrorCopy(tlTxt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, tlY.Position.X, 5);
            Assert.Equal(60.0, tlY.Position.Y, 5);
            Assert.Equal(20.0, tlY.AlignmentPoint.X, 5);
            Assert.Equal(60.0, tlY.AlignmentPoint.Y, 5);

            // AutoCAD M0_TXT_ROT30_Y30: 10 = (40, 54.641016), 50 = 330 deg
            DxfDBText rotY = MirrorCopy(rot30Txt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(40.0, rotY.Position.X, 5);
            Assert.Equal(54.641016, rotY.Position.Y, 5);
            Assert.Equal(330.0 * Math.PI / 180.0, rotY.Rotation, 5);

            // AutoCAD M0_TXT_L_DIAG (across y = x): 10 = (0, 20), 50 = 90 deg
            DxfDBText diag = MirrorCopy(leftTxt, new GeoPoint2(0.0, 0.0), new GeoPoint2(100.0, 100.0));
            Assert.Equal(0.0, diag.Position.X, 5);
            Assert.Equal(20.0, diag.Position.Y, 5);
            Assert.Equal(Math.PI / 2.0, diag.Rotation, 5);

            // AutoCAD M0_ROM1_L_Y30: 10 = (20, 30)
            DxfDBText romY = MirrorCopy(rom1, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, romY.Position.X, 5);
            Assert.Equal(30.0, romY.Position.Y, 5);

            // AutoCAD M0_TXT_M_Y30: 10 = (20, 40), 11 = (20, 20); M0_TXT_BR_Y30: 10 = (20, 20), 11 = (20, -20).
            DxfDBText mY = MirrorCopy(middleTxt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, mY.Position.X, 5);
            Assert.Equal(40.0, mY.Position.Y, 5);
            Assert.Equal(20.0, mY.AlignmentPoint.X, 5);
            Assert.Equal(20.0, mY.AlignmentPoint.Y, 5);

            DxfDBText brY = MirrorCopy(brTxt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, brY.Position.X, 5);
            Assert.Equal(20.0, brY.Position.Y, 5);
            Assert.Equal(20.0, brY.AlignmentPoint.X, 5);
            Assert.Equal(-20.0, brY.AlignmentPoint.Y, 5);

            // AutoCAD M0_AD_X40 & M0_AD_Y30: diagonal Aligned vertical text (10,50)->(40,10), h=12.5, rot=36.869898 deg.
            DxfDBText adX = MirrorCopy(alignedDiag, new GeoPoint2(40.0, 0.0), new GeoPoint2(40.0, 100.0));
            Assert.Equal(70.0, adX.Position.X, 5);
            Assert.Equal(50.0, adX.Position.Y, 5);
            Assert.Equal(40.0, adX.AlignmentPoint.X, 5);
            Assert.Equal(10.0, adX.AlignmentPoint.Y, 5);
            Assert.Equal(323.130102 * Math.PI / 180.0, FullTurn(adX.Rotation), 5);

            DxfDBText adY = MirrorCopy(alignedDiag, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(40.0, adY.Position.X, 5);
            Assert.Equal(50.0, adY.Position.Y, 5);
            Assert.Equal(10.0, adY.AlignmentPoint.X, 5);
            Assert.Equal(10.0, adY.AlignmentPoint.Y, 5);
            Assert.Equal(323.130102 * Math.PI / 180.0, FullTurn(adY.Rotation), 5);

            // AutoCAD M0_FIT_X40 & M0_FIT_Y30: vertical Fit (10,50)->(10,-10), h=10.
            DxfDBText fitX = MirrorCopy(fitVert, new GeoPoint2(40.0, 0.0), new GeoPoint2(40.0, 100.0));
            Assert.Equal(70.0, fitX.Position.X, 5);
            Assert.Equal(50.0, fitX.Position.Y, 5);
            Assert.Equal(70.0, fitX.AlignmentPoint.X, 5);
            Assert.Equal(-10.0, fitX.AlignmentPoint.Y, 5);

            DxfDBText fitY = MirrorCopy(fitVert, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(10.0, fitY.Position.X, 5);
            Assert.Equal(50.0, fitY.Position.Y, 5);
            Assert.Equal(10.0, fitY.AlignmentPoint.X, 5);
            Assert.Equal(-10.0, fitY.AlignmentPoint.Y, 5);
        }

        [Fact]
        public void Mirror_VerticalShxText_MirrtextOne_MatchesAutoCad2021Numbers()
        {
            CadDocument document = MakeDocument();
            document.Database.Mirrtext = true;

            DxfDBText leftTxt = AddText(document, "SV_TXT", "AB1", anchor: new GeoPoint3(20.0, 40.0, 0.0));
            CadCommandSession session = Session(document);

            DxfDBText MirrorCopy(DxfDBText src, GeoPoint2 p1, GeoPoint2 p2)
            {
                document.Selection.Set(new[] { src.Handle });
                Run(session, "MIRROR", p1, p2, "No");
                return document.Database.ModelSpace.OfType<DxfDBText>().Last();
            }

            // AutoCAD M1_TXT_L_X40: 10 = (60, 40), 50 = 0, 71 = 2 (backward)
            DxfDBText mX = MirrorCopy(leftTxt, new GeoPoint2(40.0, 0.0), new GeoPoint2(40.0, 100.0));
            Assert.Equal(60.0, mX.Position.X, 5);
            Assert.Equal(40.0, mX.Position.Y, 5);
            Assert.Equal(0.0, mX.Rotation, 5);
            Assert.True(mX.IsMirroredInX);
            Assert.False(mX.IsMirroredInY);

            // AutoCAD M1_TXT_L_Y30: 10 = (20, 20), 50 = 180 deg, 71 = 2
            DxfDBText mY = MirrorCopy(leftTxt, new GeoPoint2(0.0, 30.0), new GeoPoint2(100.0, 30.0));
            Assert.Equal(20.0, mY.Position.X, 5);
            Assert.Equal(20.0, mY.Position.Y, 5);
            Assert.Equal(Math.PI, mY.Rotation, 5);
            Assert.True(mY.IsMirroredInX);
            Assert.False(mY.IsMirroredInY);
        }

        [Fact]
        public void HorizontalStyle_WithDualOpcode14Font_RemainsHorizontalAndUnchanged()
        {
            CadDocument document = MakeDocument();
            DxfDBText horiz = AddText(document, "SH_TXT", "AB1");
            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();

            // Horizontal 'A' (0..4, adv 6), 'B' (6..10, adv 12), '1' (12..14, adv 16) at scale 10/6 -> ink X in [0, 70/3], Y in [0, 10].
            AssertBox(StrokeBox(shown), 0.0, 0.0, 70.0 / 3.0, 10.0);
        }

        [Theory]
        [InlineData("Center", DxfTextHorizontalMode.TextCenter, DxfTextVerticalMode.TextBase, 0.0, -20.0)]
        [InlineData("Right", DxfTextHorizontalMode.TextRight, DxfTextVerticalMode.TextBase, 0.0, -40.0)]
        [InlineData("MC", DxfTextHorizontalMode.TextCenter, DxfTextVerticalMode.TextVerticalMid, 0.0, -20.0)]
        [InlineData("TL", DxfTextHorizontalMode.TextLeft, DxfTextVerticalMode.TextTop, 0.0, 0.0)]
        [InlineData("BR", DxfTextHorizontalMode.TextRight, DxfTextVerticalMode.TextBottom, 0.0, -40.0)]
        public void JustifyText_VerticalShxText_KeepsLettersInPlace_AndMatchesAutoCad2021(
            string option,
            DxfTextHorizontalMode expectedHorizontal,
            DxfTextVerticalMode expectedVertical,
            double expectedAlignX,
            double expectedAlignY
        )
        {
            CadDocument document = MakeDocument();
            DxfDBText text = AddText(document, "SV_TXT", "AB1");
            DisplayBox before = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single().Bounds;

            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { text.Handle });
            Run(session, "JUSTIFYTEXT", option);

            Assert.Equal(expectedHorizontal, text.HorizontalMode);
            Assert.Equal(expectedVertical, text.VerticalMode);
            Assert.Equal(0.0, text.Position.X, 5);
            Assert.Equal(0.0, text.Position.Y, 5);
            Assert.Equal(expectedAlignX, text.AlignmentPoint.X, 5);
            Assert.Equal(expectedAlignY, text.AlignmentPoint.Y, 5);

            DisplayText2 after = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
            AssertBox(after.Bounds, before.MinX, before.MinY, before.MaxX, before.MaxY);
            AssertBox(after.Bounds, -10.0 / 3.0, -40.0, 10.0 / 3.0, 0.0);
        }

        [Fact]
        public void PropertiesJustifyHoldsVerticalTextByItsPoint_AndJustifyTextKeepsTurnedAndAsymmetricInPlace()
        {
            CadDocument document = MakeDocument();
            DxfDBText text = AddText(document, "SV_TXT", "AB1");
            DxfDBText rot30 = AddText(document, "SV_TXT", "AB1", rotation: Math.PI / 6.0);
            DxfDBText rom1 = AddText(document, "SV_ROM", "1");

            DisplayBox beforeText = document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(i => i.Handle == text.Handle)
                .Bounds;
            DisplayBox beforeRot = document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(i => i.Handle == rot30.Handle)
                .Bounds;
            DisplayBox beforeRom = document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(i => i.Handle == rom1.Handle)
                .Bounds;

            // Properties Justify row: Center -> Middle center -> Top left -> Bottom right -> Right. The point the text is held by
            // stays (setpropertyvalue Justify in AutoCAD 2021: Center leaves 11 = (0, 0)) and 10 is 20 up the column, (0, 20),
            // as AutoCAD writes it.
            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Justify", "Center").Succeeded);
            Assert.Equal(DxfAttachmentPoint.BaseCenter, text.Justify);
            Assert.Equal(DxfTextHorizontalMode.TextCenter, text.HorizontalMode);
            Assert.Equal(DxfTextVerticalMode.TextBase, text.VerticalMode);
            Assert.Equal(0.0, text.Position.X, 5);
            Assert.Equal(20.0, text.Position.Y, 5);
            Assert.Equal(0.0, text.AlignmentPoint.X, 5);
            Assert.Equal(0.0, text.AlignmentPoint.Y, 5);

            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Justify", "Middle center").Succeeded);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, text.Justify);
            Assert.Equal(DxfTextHorizontalMode.TextCenter, text.HorizontalMode);
            Assert.Equal(DxfTextVerticalMode.TextVerticalMid, text.VerticalMode);
            Assert.Equal(0.0, text.Position.X, 5);
            Assert.Equal(20.0, text.Position.Y, 5);
            Assert.Equal(0.0, text.AlignmentPoint.X, 5);
            Assert.Equal(0.0, text.AlignmentPoint.Y, 5);

            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Justify", "Top left").Succeeded);
            Assert.Equal(DxfAttachmentPoint.TopLeft, text.Justify);
            Assert.Equal(DxfTextHorizontalMode.TextLeft, text.HorizontalMode);
            Assert.Equal(DxfTextVerticalMode.TextTop, text.VerticalMode);
            Assert.Equal(0.0, text.Position.X, 5);
            Assert.Equal(0.0, text.Position.Y, 5);
            Assert.Equal(0.0, text.AlignmentPoint.X, 5);
            Assert.Equal(0.0, text.AlignmentPoint.Y, 5);

            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Justify", "Bottom right").Succeeded);
            Assert.Equal(DxfAttachmentPoint.BottomRight, text.Justify);
            Assert.Equal(DxfTextHorizontalMode.TextRight, text.HorizontalMode);
            Assert.Equal(DxfTextVerticalMode.TextBottom, text.VerticalMode);
            Assert.Equal(0.0, text.Position.X, 5);
            Assert.Equal(40.0, text.Position.Y, 5);
            Assert.Equal(0.0, text.AlignmentPoint.X, 5);
            Assert.Equal(0.0, text.AlignmentPoint.Y, 5);

            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Justify", "Right").Succeeded);
            Assert.Equal(DxfAttachmentPoint.BaseRight, text.Justify);
            Assert.Equal(DxfTextHorizontalMode.TextRight, text.HorizontalMode);
            Assert.Equal(DxfTextVerticalMode.TextBase, text.VerticalMode);
            Assert.Equal(0.0, text.Position.X, 5);
            Assert.Equal(40.0, text.Position.Y, 5);
            Assert.Equal(0.0, text.AlignmentPoint.X, 5);
            Assert.Equal(0.0, text.AlignmentPoint.Y, 5);

            // Rotated 30 deg Center: 11 = (10, -17.320508) (AutoCAD JT_ROT30_Center).
            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { rot30.Handle });
            Run(session, "JUSTIFYTEXT", "Center");
            Assert.Equal(0.0, rot30.Position.X, 5);
            Assert.Equal(0.0, rot30.Position.Y, 5);
            Assert.Equal(10.0, rot30.AlignmentPoint.X, 5);
            Assert.Equal(-17.320508, rot30.AlignmentPoint.Y, 5);

            // Asymmetric romans.shx "1" Right: 11 = (0, -10) on column axis x=0 (AutoCAD JT_ROM1_Right).
            document.Selection.Set(new[] { rom1.Handle });
            Run(session, "JUSTIFYTEXT", "Right");
            Assert.Equal(0.0, rom1.Position.X, 5);
            Assert.Equal(0.0, rom1.Position.Y, 5);
            Assert.Equal(0.0, rom1.AlignmentPoint.X, 5);
            Assert.Equal(-10.0, rom1.AlignmentPoint.Y, 5);

            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            AssertBox(
                after.Items.OfType<DisplayText2>().Single(i => i.Handle == text.Handle).Bounds,
                beforeText.MinX,
                beforeText.MinY + 40.0,
                beforeText.MaxX,
                beforeText.MaxY + 40.0
            );
            AssertBox(
                after.Items.OfType<DisplayText2>().Single(i => i.Handle == rot30.Handle).Bounds,
                beforeRot.MinX,
                beforeRot.MinY,
                beforeRot.MaxX,
                beforeRot.MaxY
            );
            AssertBox(
                after.Items.OfType<DisplayText2>().Single(i => i.Handle == rom1.Handle).Bounds,
                beforeRom.MinX,
                beforeRom.MinY,
                beforeRom.MaxX,
                beforeRom.MaxY
            );
        }

        [Theory]
        [InlineData("Aligned")]
        [InlineData("Fit")]
        public void PropertiesJustifyLevelsTurnedVerticalTextMadeAlignedOrFitted(string choice)
        {
            CadDocument document = MakeDocument();
            DxfDBText text = AddText(document, "SV_TXT", "AB1", rotation: 3.0 * Math.PI / 2.0);

            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Justify", choice).Succeeded);

            Assert.Equal(0.0, text.Rotation, 9);
            Assert.Equal(0.0, text.AlignmentPoint.X, 5);
            Assert.Equal(-40.0, text.AlignmentPoint.Y, 5);
        }

        [Theory]
        [InlineData("Existing", 0.0, 0.0, -80.0, 0.0)]
        [InlineData("Left", 0.0, 0.0, -80.0, 0.0)]
        [InlineData("Center", 0.0, 20.0, -60.0, 20.0)]
        [InlineData("Middle", 0.0, 20.0, -60.0, 20.0)]
        [InlineData("Right", 0.0, 40.0, -40.0, 40.0)]
        [InlineData("TL", 0.0, 0.0, -80.0, 0.0)]
        [InlineData("MC", 0.0, 20.0, -60.0, 20.0)]
        [InlineData("BR", 0.0, 40.0, -40.0, 40.0)]
        public void ScaleText_VerticalShxText_ScalesAboutColumnAxis_MatchingAutoCad2021(
            string baseOption,
            double expectedPosX,
            double expectedPosY,
            double expectedMinY,
            double expectedMaxY
        )
        {
            CadDocument document = MakeDocument();
            DxfDBText text = AddText(document, "SV_TXT", "AB1");
            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { text.Handle });
            Run(session, "SCALETEXT", baseOption, "20");

            Assert.Equal(20.0, text.Height, 5);
            Assert.Equal(expectedPosX, text.Position.X, 5);
            Assert.Equal(expectedPosY, text.Position.Y, 5);

            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
            AssertBox(shown.Bounds, -20.0 / 3.0, expectedMinY, 20.0 / 3.0, expectedMaxY);
        }

        [Fact]
        public void ScaleText_RotatedAndAsymmetricVerticalShxText_MatchesAutoCad2021()
        {
            CadDocument document = MakeDocument();
            DxfDBText rot30 = AddText(document, "SV_TXT", "AB1", rotation: Math.PI / 6.0);
            DxfDBText rom1 = AddText(document, "SV_ROM", "1");

            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { rot30.Handle });
            Run(session, "SCALETEXT", "Center", "20");
            // AutoCAD ST_ROT30_Center: 10 = (-10, 17.320508).
            Assert.Equal(-10.0, rot30.Position.X, 5);
            Assert.Equal(17.320508, rot30.Position.Y, 5);

            document.Selection.Set(new[] { rom1.Handle });
            Run(session, "SCALETEXT", "BR", "20");
            // AutoCAD ST_ROM1_BR: 10 = (0, 10) (column axis x=0, not horizontal ink edge).
            Assert.Equal(0.0, rom1.Position.X, 5);
            Assert.Equal(10.0, rom1.Position.Y, 5);
        }

        [Theory]
        [InlineData("C", 10.0, 40.0, 10.0, 20.0, 0.0, 40.0)]
        [InlineData("R", 10.0, 60.0, 10.0, 20.0, 20.0, 60.0)]
        [InlineData("M", 10.0, 40.0, 10.0, 20.0, 0.0, 40.0)]
        public void DrawTextRealign_VerticalShxText_SetsPositionAlongColumnAxis(
            string justify,
            double expectedPosX,
            double expectedPosY,
            double expectedAlignX,
            double expectedAlignY,
            double expectedMinY,
            double expectedMaxY
        )
        {
            // Force RealignDbText's FrameOf fallback (Database.FontSearchPath has no SHX file, while document.Fonts has vtxt.shx).
            using (var emptyFolder = new FontFolder())
            {
                CadDocument document = MakeDocument(setDatabaseFontPath: false);
                document.Database.FontSearchPath = emptyFolder.FullPath;
                document.Database.Textstyle = "SV_TXT";

                CadCommandSession session = Session(document);
                Run(session, "-TEXT", "Justify", justify, new GeoPoint2(10.0, 20.0), "10", "0", "AB1");

                DxfDBText made = document.Database.ModelSpace.OfType<DxfDBText>().Single();
                Assert.Equal(expectedPosX, made.Position.X, 5);
                Assert.Equal(expectedPosY, made.Position.Y, 5);
                Assert.Equal(expectedAlignX, made.AlignmentPoint.X, 5);
                Assert.Equal(expectedAlignY, made.AlignmentPoint.Y, 5);

                DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
                AssertBox(shown.Bounds, 10.0 - (10.0 / 3.0), expectedMinY, 10.0 + (10.0 / 3.0), expectedMaxY);
            }
        }

        [Fact]
        public void TextBoxFallback_VerticalShxText_PreservesObliqueAngle()
        {
            // Empty FontSearchPath prevents GeometryHelper.GeometricExtents from finding vtxt.shx so
            // LispActiveX.TryMeasureTextLocalBox runs its built-in fallback while document.Fonts loads vtxt.shx.
            using (var emptyFolder = new FontFolder())
            {
                CadDocument document = MakeDocument(setDatabaseFontPath: false);
                document.Database.FontSearchPath = emptyFolder.FullPath;

                double obl15 = Math.PI / 12.0;
                DxfDBText left = AddText(
                    document,
                    "SV_TXT",
                    "AB1",
                    anchor: new GeoPoint3(10.0, 20.0, 0.0),
                    oblique: obl15
                );
                DxfDBText center = AddText(
                    document,
                    "SV_TXT",
                    "AB1",
                    horizontal: DxfTextHorizontalMode.TextCenter,
                    anchor: new GeoPoint3(10.0, 20.0, 0.0),
                    oblique: obl15
                );

                // AutoCAD 2021 textbox for txt.shx "AB1" h=10 oblique 15 deg: (-12.384634, -40) .. (1.547005, 0).
                Assert.True(
                    Lisp.LispActiveX.TryMeasureTextLocalBox(document, left, out GeoAabb3 leftBox, out _, out _, out _)
                );
                Assert.Equal(10.0 - 12.384634363911576, leftBox.Min.X, 5);
                Assert.Equal(20.0 - 40.0, leftBox.Min.Y, 5);
                Assert.Equal(10.0 + 1.5470053837925157, leftBox.Max.X, 5);
                Assert.Equal(20.0, leftBox.Max.Y, 5);

                // Centered vertical text keeps the same oblique X range and shifts Y to [-20, +20] around pivot.
                Assert.True(
                    Lisp.LispActiveX.TryMeasureTextLocalBox(
                        document,
                        center,
                        out GeoAabb3 centerBox,
                        out _,
                        out _,
                        out _
                    )
                );
                Assert.Equal(10.0 - 12.384634363911576, centerBox.Min.X, 5);
                Assert.Equal(20.0 - 20.0, centerBox.Min.Y, 5);
                Assert.Equal(10.0 + 1.5470053837925157, centerBox.Max.X, 5);
                Assert.Equal(20.0 + 20.0, centerBox.Max.Y, 5);
            }
        }
    }
}
