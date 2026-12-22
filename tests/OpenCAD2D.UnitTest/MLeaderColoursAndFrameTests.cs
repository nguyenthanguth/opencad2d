using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The colour of a multileader's words and its text frame, as AutoCAD 2021 explodes them (probed in its console, ml1 frm to
    /// frm4): words of the text colour BYBLOCK or BYLAYER take the multileader's own colour, else the text colour; a framed
    /// multileader has a frame round its words, the landing gap off their ink, drawn after them.
    /// </summary>
    public sealed class MLeaderColoursAndFrameTests : IDisposable
    {
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        private CadDocument Drawing(bool annotative = false)
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.Mirrtext = true;
            _folder.Write("ghtest.shx", ShxFiles.Unifont());
            document.Database.TextStyleTable["Standard"].FileName = "ghtest.shx";
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, null, null);
            document.Database.LayerTable.Add(
                new DxfLayerTableRecord { Name = "GREEN", Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3) }
            );

            if (annotative)
            {
                DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                    "ACDB_ANNOTATIONSCALES"
                );

                foreach (double d in new[] { 1.0, 100.0 })
                {
                    scales.AddContext(
                        new DxfAnnotationScale
                        {
                            Name = "1:" + d.ToString("0"),
                            PaperUnits = 1,
                            DrawingUnits = d,
                        }
                    );
                }

                CadMLeaderStyleEditor
                    .Find(document.Database, CadMLeaderStyleEditor.Current(document.Database))
                    .Annotative = DxfAnnotativeStates.True;
            }

            return document;
        }

        private static DxfMLeader Make(CadDocument document)
        {
            Run(Session(document), "MLEADER", P(10, 0), P(30, 20), "II");
            return Assert.Single(All<DxfMLeader>(document.ModelSpace));
        }

        private static List<DisplayItem2> Drawn(CadDocument document) =>
            new DisplayBuilder(document.Database, document).Build(document.Database.ModelSpace, true).Items.ToList();

        private static DisplayText2 Words(List<DisplayItem2> items) => Assert.Single(items.OfType<DisplayText2>());

        /// <summary>The frame: the one closed run of five points, the last the first, among what is drawn.</summary>
        private static List<DisplayPolyline2> Frames(List<DisplayItem2> items) =>
            items
                .OfType<DisplayPolyline2>()
                .Where(p => p.Bounds.Width > 0.0 && p.Bounds.Height > 0.0 && p.Count == 5)
                .ToList();

        public static IEnumerable<object[]> OwnColours() =>
            new[]
            {
                new object[] { "layer", 0x00FF00 },
                new object[] { "index", 0xFF0000 },
                new object[] { "true", 0x0A141E },
            };

        private static void Own(DxfMLeader mleader, string own)
        {
            if (own == "layer")
            {
                mleader.Layer = "GREEN";
                mleader.Color = DxfColor.ByLayer;
            }
            else if (own == "index")
            {
                mleader.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            }
            else
            {
                mleader.Color = DxfColor.FromRgb(10, 20, 30);
            }
        }

        [Theory]
        [MemberData(nameof(OwnColours))]
        public void TheWordsOfTheTextColourByBlock_AreDrawnInTheMultileadersOwnColour(string own, int rgb)
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Make(document);
            mleader.TextColor = DxfColor.ByBlock;
            Own(mleader, own);

            Assert.Equal(rgb, Words(Drawn(document)).Style.Rgb);
        }

        [Fact]
        public void TheWordsOfAByBlockMultileaderInABlock_AreDrawnInTheColourOfTheInsert()
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Make(document);
            mleader.TextColor = DxfColor.ByBlock;
            mleader.Color = DxfColor.ByBlock;
            Run(Session(document), "-BLOCK", "NOTE", P(0, 0), new[] { mleader.Handle }, Enter);
            Run(Session(document), "-INSERT", "NOTE", P(0, 0), "1", "1", "0");
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            insert.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5);

            Assert.Equal(0x0000FF, Words(Drawn(document)).Style.Rgb);
        }

        [Theory]
        [InlineData("1:1")]
        [InlineData("1:100")]
        public void TheWordsAtEachScale_AreDrawnInTheMultileadersOwnColour(string scale)
        {
            CadDocument document = Drawing(annotative: true);
            DxfMLeader mleader = Make(document);
            Run(Session(document), "-OBJECTSCALE", new[] { mleader.Handle }, Enter, "A", "1:100", Enter);
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            mleader.TextColor = DxfColor.ByBlock;
            Own(mleader, "index");
            document.Database.Cannoscale = scale;

            Assert.Equal(0xFF0000, Words(Drawn(document)).Style.Rgb);
        }

        [Theory]
        [InlineData("layer")]
        [InlineData("index")]
        [InlineData("true")]
        public void ExplodedWordsOfTheTextColourByBlock_TakeTheMultileadersOwnColour(string own)
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Make(document);
            mleader.TextColor = DxfColor.ByBlock;
            Own(mleader, own);
            DxfColor expected = mleader.Color;

            Run(Session(document), "EXPLODE", new[] { mleader.Handle }, Enter);

            Assert.Equal(expected, Assert.Single(All<DxfMText>(document.ModelSpace)).Color);
        }

        private DxfMLeader Framed(CadDocument document)
        {
            DxfMLeader mleader = Make(document);
            mleader.EnableFrameText = true;
            return mleader;
        }

        /// <summary>The strokes of the letters: the text's own, or those of the runs it is made of.</summary>
        private static IEnumerable<double[]> Ink(DisplayText2 words) =>
            words.Strokes
            ?? words.Parts.SelectMany(part =>
                part is DisplayText2 run ? Ink(run)
                : part is DisplayPolyline2 line ? new[] { line.Xy.ToArray() }
                : Enumerable.Empty<double[]>()
            );

        /// <summary>
        /// The frame stands one gap off the ink of the words on each of its four sides, measured along its own first side and
        /// across it, and is drawn after the words.
        /// </summary>
        private static void AssertRound(List<DisplayItem2> items)
        {
            DisplayText2 words = Words(items);
            DisplayPolyline2 frame = Assert.Single(Frames(items));
            double dx = frame.Xy[2] - frame.Xy[0];
            double dy = frame.Xy[3] - frame.Xy[1];
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            var along = new GeoVector2(dx / length, dy / length);
            var across = new GeoVector2(-along.Y, along.X);
            List<double> ink = Ink(words).SelectMany(s => s).ToList();
            (double Low, double High) Span(IReadOnlyList<double> xy, GeoVector2 way)
            {
                IEnumerable<int> at = Enumerable.Range(0, xy.Count / 2);
                List<double> d = at.Select(i => (xy[2 * i] * way.X) + (xy[(2 * i) + 1] * way.Y)).ToList();
                return (d.Min(), d.Max());
            }

            var u = Span(ink, along);
            var v = Span(ink, across);
            var fu = Span(frame.Xy, along);
            var fv = Span(frame.Xy, across);
            double gap = u.Low - fu.Low;

            Assert.True(gap > 1e-3, "a gap of " + gap);
            Assert.Equal(gap, fu.High - u.High, 3);
            Assert.Equal(gap, v.Low - fv.Low, 3);
            Assert.Equal(gap, fv.High - v.High, 3);
            Assert.True(items.IndexOf(frame) > items.IndexOf(words), "the frame is drawn after the words");
        }

        [Fact]
        public void AFramedMultileader_IsDrawnWithItsFrameRoundTheWords()
        {
            CadDocument document = Drawing();
            Framed(document);

            AssertRound(Drawn(document));
        }

        [Fact]
        public void AMultileaderWithNoFrame_IsDrawnWithNone()
        {
            CadDocument document = Drawing();
            Make(document);

            Assert.Empty(Frames(Drawn(document)));
        }

        [Fact]
        public void TheFrameOfRotatedWords_TurnsWithThem()
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            Run(Session(document), "ROTATE", new[] { mleader.Handle }, Enter, P(30, 20), "30");
            List<DisplayItem2> items = Drawn(document);

            AssertRound(items);
            DisplayPolyline2 frame = Assert.Single(Frames(items));
            GeoPoint2 first = P(frame.Xy[0], frame.Xy[1]);
            GeoPoint2 second = P(frame.Xy[2], frame.Xy[3]);
            double angle = Math.Atan2(second.Y - first.Y, second.X - first.X) * 180.0 / Math.PI;
            Assert.Equal(30.0, ((angle % 90.0) + 90.0) % 90.0, 3);
        }

        [Fact]
        public void TheFrameOfMirroredWords_GoesWithThem()
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            Run(Session(document), "MIRROR", new[] { mleader.Handle }, Enter, P(100, 0), P(100, 10), "Y");

            List<DisplayItem2> items = Drawn(document);

            Assert.True(Words(items).IsBackward);
            Assert.True(Words(items).Bounds.MinX > 100.0);
            AssertRound(items);
        }

        [Theory]
        [InlineData("1:1")]
        [InlineData("1:100")]
        public void TheFrameAtEachScale_IsRoundTheWordsOfThatScale(string scale)
        {
            CadDocument document = Drawing(annotative: true);
            DxfMLeader mleader = Make(document);
            Run(Session(document), "-OBJECTSCALE", new[] { mleader.Handle }, Enter, "A", "1:100", Enter);
            Entity<DxfMLeader>(document, mleader.Handle).EnableFrameText = true;
            document.Database.Cannoscale = scale;

            AssertRound(Drawn(document));
        }

        [Fact]
        public void TheFrameOfAMultileaderInABlock_IsDrawn()
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            Run(Session(document), "-BLOCK", "NOTE", P(0, 0), new[] { mleader.Handle }, Enter);
            Run(Session(document), "-INSERT", "NOTE", P(0, 0), "2", "2", "0");

            AssertRound(Drawn(document));
        }

        [Fact]
        public void ExplodingAFramedMultileader_GivesItsFrame()
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);

            Run(Session(document), "EXPLODE", new[] { mleader.Handle }, Enter);

            Assert.Contains(All<DxfPolyline>(document.ModelSpace), p => p.Color.Equals(DxfColor.ByBlock));
        }

        [Fact]
        public void APdfOfAFramedMultileader_StrokesTheFourSidesOfTheFrame()
        {
            CadDocument plain = Drawing();
            Make(plain);
            int without = Lines(plain);
            CadDocument framed = Drawing();
            Framed(framed);

            Assert.Equal(without + 4, Lines(framed));
        }

        /// <summary>The straight segments the PDF of model space draws.</summary>
        private static int Lines(CadDocument document)
        {
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 80, 40),
                FitToPaper = true,
            };

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, document.ModelSpace, settings, DisplayBox.Empty);
                byte[] pdf = memory.ToArray();
                Encoding latin = Encoding.GetEncoding("iso-8859-1");
                int count = 0;

                foreach (Match stream in Regex.Matches(latin.GetString(pdf), @"stream\r?\n"))
                {
                    int from = stream.Index + stream.Length;

                    try
                    {
                        // The two bytes of the zlib header, then the deflated data.
                        using (var data = new MemoryStream(pdf, from + 2, pdf.Length - from - 2))
                        using (var inflate = new DeflateStream(data, CompressionMode.Decompress))
                        using (var reader = new StreamReader(inflate, latin))
                        {
                            count += Regex.Matches(reader.ReadToEnd(), @"-?[\d.]+ -?[\d.]+ l\b").Count;
                        }
                    }
                    catch (InvalidDataException)
                    {
                        // A stream that is not deflated draws nothing counted here.
                    }
                }

                return count;
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AFramedMultileader_IsPickedByItsWordsAndByItsFrame(bool onTheFrame)
        {
            CadDocument document = Drawing();
            Framed(document);
            List<DisplayItem2> items = Drawn(document);
            DisplayBox words = Words(items).Bounds;
            DisplayBox frame = Assert.Single(Frames(items)).Bounds;
            GeoPoint2 at = onTheFrame
                ? P(frame.MaxX, (frame.MinY + frame.MaxY) / 2.0)
                : P(words.MinX, (words.MinY + words.MaxY) / 2.0);

            Run(Session(document), "ERASE", at, Enter);

            Assert.Empty(All<DxfMLeader>(document.ModelSpace));
        }

        [Fact]
        public void ADoubleClickInTheFrameOfAMultileader_HitsItsWords()
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            List<DisplayItem2> items = Drawn(document);
            DisplayBox words = Words(items).Bounds;
            DisplayBox frame = Assert.Single(Frames(items)).Bounds;

            Assert.True(
                CadCommands.IsOnMLeaderWords(
                    document,
                    mleader,
                    P((words.MaxX + frame.MaxX) / 2.0, (words.MinY + words.MaxY) / 2.0),
                    0.01
                )
            );
        }

        [Theory]
        [InlineData(256, 0xFF0000)]
        [InlineData(0, 0xFF0000)]
        [InlineData(5, 0x0000FF)]
        public void TheFrameIsDrawnInTheColourOfTheLeaderLines_AlsoInABlock(int lines, int rgb)
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            mleader.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            mleader.TextColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
            mleader.LeaderLineColor =
                lines == 256 ? DxfColor.ByLayer
                : lines == 0 ? DxfColor.ByBlock
                : DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5);

            Assert.Equal(rgb, Assert.Single(Frames(Drawn(document))).Style.Rgb);

            Run(Session(document), "-BLOCK", "NOTE", P(0, 0), new[] { mleader.Handle }, Enter);
            Run(Session(document), "-INSERT", "NOTE", P(0, 0), "1", "1", "0");
            Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Color = DxfColor.FromColorIndex(
                DxfColorMethod.ByAci,
                6
            );

            Assert.Equal(rgb, Assert.Single(Frames(Drawn(document))).Style.Rgb);
        }

        [Fact]
        public void TheFrameOfAByBlockMultileaderInABlock_TakesTheColourOfTheInsert()
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            mleader.Color = DxfColor.ByBlock;
            Run(Session(document), "-BLOCK", "NOTE", P(0, 0), new[] { mleader.Handle }, Enter);
            Run(Session(document), "-INSERT", "NOTE", P(0, 0), "1", "1", "0");
            Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Color = DxfColor.FromColorIndex(
                DxfColorMethod.ByAci,
                6
            );

            Assert.Equal(0xFF00FF, Assert.Single(Frames(Drawn(document))).Style.Rgb);
        }

        private static void Words(DxfMLeader mleader, string contents)
        {
            DxfMText words = mleader.MText;
            words.Contents = contents;
            mleader.MText = words;
        }

        /// <summary>Words the library measures no frame for: their frame is round the ink drawn, the gap off it.</summary>
        [Theory]
        [InlineData("I\\SI/I;I", 1.0, 0.0)]
        [InlineData("I{\\H2x;II}I", 1.0, 0.0)]
        [InlineData("{\\Q15;II}", 1.0, 0.0)]
        [InlineData("\\pi1,l2;II", 1.0, 0.0)]
        [InlineData("{\\Fghtest.shx;II}", 1.0, 0.0)]
        [InlineData("{\\W2;II}", 1.0, 0.0)]
        [InlineData("{\\T2;II}", 1.0, 0.0)]
        [InlineData("{\\C1;I}I", 1.0, 0.0)]
        [InlineData("II", 0.8, 0.0)]
        [InlineData("II", 1.0, 15.0)]
        public void WordsOfEveryKind_AreFramedRoundTheirInk(string contents, double width, double oblique)
        {
            CadDocument document = Drawing();
            DxfTextStyleTableRecord style = document.Database.TextStyleTable["Standard"];
            style.XScale = width;
            style.ObliquingAngle = oblique * Math.PI / 180.0;
            Words(Framed(document), contents);

            AssertRound(Drawn(document));
        }

        [Theory]
        [InlineData("nosuchfont.shx", "II")]
        [InlineData("ghtest.shx", "{\\fArial|b0|i0;II}")]
        [InlineData("arial.ttf", "{\\H2x;II}")]
        [InlineData("ghtest.shx", "{\\LII}")]
        public void WordsInAnyFont_HaveOneFrame(string font, string contents)
        {
            CadDocument document = Drawing();
            document.Database.TextStyleTable["Standard"].FileName = font;
            Words(Framed(document), contents);
            List<DisplayItem2> items = Drawn(document);

            DisplayPolyline2 frame = Assert.Single(Frames(items));
            DisplayText2 words = Assert.Single(items.OfType<DisplayText2>());
            Assert.True(frame.Bounds.Width > 0.0 && frame.Bounds.Height > 0.0);
            Assert.True(items.IndexOf(frame) > items.IndexOf(words));
        }

        [Fact]
        public void TheFrameIsDrawnOnce_WhereTheDrawingHasFontsOfItsOwn()
        {
            CadDocument document = Drawing();
            Framed(document);
            document.Database.FontSearchPath = _folder.FullPath;

            AssertRound(Drawn(document));
            Assert.Equal(_folder.FullPath, document.Database.FontSearchPath);
        }

        [Theory]
        [InlineData("II")]
        [InlineData("{\\Q15;II}")]
        public void ExplodingFramedWords_GivesOneFrameByBlock(string contents)
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            Words(mleader, contents);

            Run(Session(document), "EXPLODE", new[] { mleader.Handle }, Enter);

            DxfPolyline frame = Assert.Single(All<DxfPolyline>(document.ModelSpace), p => p.NumberOfVertices == 5);
            Assert.Equal(DxfColor.ByBlock, frame.Color);
        }

        /// <summary>AutoCAD 2021 (probed): " Hello " of txt 0.18 high is framed from 30.36 to 31.38, "Hello" from 30.36 to 31.2.</summary>
        [Theory]
        [InlineData(" II ", false)]
        [InlineData("{\\LII}", false)]
        [InlineData("{\\Q15;II}", true)]
        public void ExplodeGivesTheFrameDrawn_FromTheSpacesBeforeTheWords(string contents, bool mirrored)
        {
            CadDocument document = Drawing();
            DxfMLeader mleader = Framed(document);
            double left = Assert.Single(Frames(Drawn(document))).Bounds.MinX;
            Words(mleader, contents);

            if (mirrored)
            {
                Run(Session(document), "MIRROR", new[] { mleader.Handle }, Enter, P(100, 0), P(100, 10), "Y");
                mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            }

            DisplayBox drawn = Assert.Single(Frames(Drawn(document))).Bounds;

            if (!mirrored)
            {
                Assert.Equal(left, drawn.MinX, 6);
            }

            Run(Session(document), "EXPLODE", new[] { mleader.Handle }, Enter);

            DxfPolyline frame = Assert.Single(All<DxfPolyline>(document.ModelSpace), p => p.NumberOfVertices == 5);
            GeoAabb3 box = frame.GeometricExtents;
            Assert.Equal(drawn.MinX, box.Min.X, 6);
            Assert.Equal(drawn.MaxX, box.Max.X, 6);
            Assert.Equal(drawn.MinY, box.Min.Y, 6);
            Assert.Equal(drawn.MaxY, box.Max.Y, 6);
            Assert.Equal(1.0, frame.Normal.Z, 6);
        }

        [Fact]
        public void TheStylePreviewOfFrameText_ShowsTheFrame()
        {
            CadDocument document = Drawing();
            var settings = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, CadMLeaderStyleEditor.Current(document.Database))
            );
            settings.FrameText = true;

            CadStyleSample sample = CadMLeaderStyleEditor.PreviewSample(document.Database, settings);

            Assert.Single(sample.Database.ModelSpace.OfType<DxfPolyline>(), p => p.NumberOfVertices == 5);
        }
    }
}
