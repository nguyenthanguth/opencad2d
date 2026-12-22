using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What reads the place of words mirrored at MIRRTEXT 1, whose normal points down (0, 0, -1): a TEXT of that normal is
    /// drawn mirrored as AutoCAD 2021 draws it, and EXPLODE, JUSTIFYTEXT, SCALETEXT, TXT2MTXT, MIRROR, the double-click and
    /// the hatch island all take the words where they are drawn. Each result is checked against the mirror image, across
    /// x = 100, of what the same step gives on the words that are not mirrored.
    /// </summary>
    public sealed class MirroredWordsToolsTests : IDisposable
    {
        private const string Stacked = "II{\\H2x;I}\\P\\LIII\\l {\\C1;I\\S1/2;}";

        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        private CadDocument Drawing()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.Mirrtext = true;
            _folder.Write("ghtest.shx", ShxFiles.Unifont());
            document.Database.TextStyleTable["Standard"].FileName = "ghtest.shx";
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, null, null);
            return document;
        }

        private static string[] Handles(CadDocument document) =>
            document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToArray();

        /// <summary>The box of the words drawn for the entities.</summary>
        private static DisplayBox Drawn(CadDocument document, params string[] handles)
        {
            DisplayBox[] boxes = new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.OfType<DisplayText2>()
                .Where(t => handles.Contains(t.Handle))
                .Select(t => t.Bounds)
                .ToArray();
            Assert.NotEmpty(boxes);
            return new DisplayBox(
                boxes.Min(b => b.MinX),
                boxes.Min(b => b.MinY),
                boxes.Max(b => b.MaxX),
                boxes.Max(b => b.MaxY)
            );
        }

        private static string Mirror(CadDocument document, string source)
        {
            string[] before = Handles(document);
            Run(Session(document), "MIRROR", new[] { source }, Enter, P(100, 0), P(100, 10), Enter);
            return Handles(document).Single(h => !before.Contains(h));
        }

        private static void AssertMirrorImage(DisplayBox from, DisplayBox to)
        {
            Assert.Equal(200.0 - from.MaxX, to.MinX, 6);
            Assert.Equal(200.0 - from.MinX, to.MaxX, 6);
            Assert.Equal(from.MinY, to.MinY, 6);
            Assert.Equal(from.MaxY, to.MaxY, 6);
        }

        private static string Add(CadDocument document, DxfEntity entity)
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity.Handle;
        }

        private static string MText(CadDocument document, string contents, double rotation = 0.0) =>
            Add(
                document,
                new DxfMText
                {
                    Contents = contents,
                    Location = new GeoPoint3(30, 20, 0),
                    TextHeight = 4,
                    Rotation = rotation,
                }
            );

        private static string Text(CadDocument document) =>
            Add(
                document,
                new DxfDBText
                {
                    TextString = "IIII",
                    Position = new GeoPoint3(30, 17.5, 0),
                    Height = 4,
                }
            );

        /// <summary>The TEXT AutoCAD makes of exploded mirrored words: at (170, 17.5), reading leftwards, upright.</summary>
        private static string DownText(CadDocument document) =>
            Add(
                document,
                new DxfDBText
                {
                    TextString = "IIII",
                    Normal = new GeoVector3(0, 0, -1),
                    Position = new GeoPoint3(170, 17.5, 0),
                    Height = 4,
                }
            );

        [Fact]
        public void ATextWithItsNormalDown_IsDrawnMirrored()
        {
            CadDocument document = Drawing();
            string text = Text(document);
            string down = DownText(document);
            Assert.Equal(170.0, Entity<DxfDBText>(document, down).Position.X, 6);

            DisplayText2 words = Assert.Single(
                new DisplayBuilder(document.Database, document)
                    .Build(document.Database.ModelSpace, true)
                    .Items.OfType<DisplayText2>(),
                t => t.Handle == down
            );

            Assert.True(words.IsBackward);
            AssertMirrorImage(Drawn(document, text), words.Bounds);
        }

        [Theory]
        [InlineData("III\\PII", 0.0)]
        [InlineData(Stacked, 0.5)]
        public void ExplodingAMirroredMText_LeavesItsWordsWhereTheyWereDrawn(string contents, double rotation)
        {
            CadDocument document = Drawing();
            string mtext = MText(document, contents, rotation);
            string copy = Mirror(document, mtext);

            string[] Explode(string handle)
            {
                string[] before = Handles(document);
                Run(Session(document), "EXPLODE", new[] { handle }, Enter);
                return Handles(document).Where(h => !before.Contains(h)).ToArray();
            }

            string[] upright = Explode(mtext);
            string[] mirrored = Explode(copy);

            AssertMirrorImage(Drawn(document, upright), Drawn(document, mirrored));
        }

        [Theory]
        [InlineData(true, "BL")]
        [InlineData(true, "TR")]
        [InlineData(false, "BL")]
        [InlineData(false, "TR")]
        public void Justifytext_LeavesMirroredWordsWhereTheyWereDrawn(bool mtext, string justification)
        {
            CadDocument document = Drawing();
            string source = mtext ? MText(document, "III\\PII") : Text(document);
            string copy = mtext ? Mirror(document, source) : DownText(document);

            Run(Session(document), "JUSTIFYTEXT", new[] { source }, Enter, justification);
            Run(Session(document), "JUSTIFYTEXT", new[] { copy }, Enter, justification);

            AssertMirrorImage(Drawn(document, source), Drawn(document, copy));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ScaletextAboutABasePoint_ScalesMirroredWordsInPlace(bool mtext)
        {
            CadDocument document = Drawing();
            string source = mtext ? MText(document, "III\\PII") : Text(document);
            string copy = mtext ? Mirror(document, source) : DownText(document);

            Run(Session(document), "SCALETEXT", new[] { source }, Enter, "BL", "S", "2");
            Run(Session(document), "SCALETEXT", new[] { copy }, Enter, "BL", "S", "2");

            AssertMirrorImage(Drawn(document, source), Drawn(document, copy));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Txt2mtxt_MakesAMirroredMTextOfMirroredTextsInPlace(bool mtext)
        {
            CadDocument document = Drawing();
            string source = mtext ? MText(document, "III\\PII") : Text(document);
            string copy = mtext ? Mirror(document, source) : DownText(document);

            string Combine(string handle)
            {
                string[] before = Handles(document);
                Run(Session(document), "TXT2MTXT", new[] { handle }, Enter);
                return Handles(document).Single(h => !before.Contains(h));
            }

            string upright = Combine(source);
            string mirrored = Combine(copy);

            Assert.True(Entity<DxfMText>(document, mirrored).Normal.Z < 0.0);
            AssertMirrorImage(Drawn(document, upright), Drawn(document, mirrored));
        }

        [Fact]
        public void MirroringATextWithItsNormalDown_AtMirrtextOne_GivesBackTheUprightWords()
        {
            CadDocument document = Drawing();
            string text = Text(document);
            string down = DownText(document);

            string copy = Mirror(document, down);

            // As AutoCAD 2021: the normal stays (0, 0, -1) and the words are written backwards, at (30, 17.5).
            DxfDBText kept = Entity<DxfDBText>(document, copy);
            Assert.True(kept.Normal.Z < 0.0);
            Assert.True(kept.IsMirroredInX);
            Assert.Equal(30.0, kept.Position.X, 6);
            Assert.Equal(0.0, kept.Rotation, 6);

            DisplayBox from = Drawn(document, text);
            DisplayBox to = Drawn(document, copy);
            Assert.Equal(from.MinX, to.MinX, 6);
            Assert.Equal(from.MaxX, to.MaxX, 6);
            Assert.Equal(from.MinY, to.MinY, 6);
            Assert.Equal(from.MaxY, to.MaxY, 6);
        }

        [Fact]
        public void MirroringATextWithItsNormalDown_AtMirrtextZero_KeepsItBackwardsOverTheMirrorImage()
        {
            CadDocument document = Drawing();
            string down = DownText(document);
            document.Database.Mirrtext = false;

            string copy = Mirror(document, down);

            // AutoCAD 2021 keeps the normal (0, 0, -1) and moves the text so that it covers the mirror image.
            Assert.True(Entity<DxfDBText>(document, copy).Normal.Z < 0.0);
            DisplayBox from = Drawn(document, down);
            DisplayBox to = Drawn(document, copy);
            // The ink is what is mirrored, and the box drawn reaches a letter's side bearing past it.
            Assert.InRange(to.MinX - (200.0 - from.MaxX), -1.0, 1.0);
            Assert.InRange(to.MaxX - (200.0 - from.MinX), -1.0, 1.0);
            Assert.Equal(from.MinY, to.MinY, 6);
            Assert.Equal(from.MaxY, to.MaxY, 6);
        }

        [Fact]
        public void ADoubleClickOnMirroredMultileaderWordsTurned30Degrees_HitsThem()
        {
            CadDocument document = Drawing();
            Run(Session(document), "MLD", P(10, 0), P(30, 20), "IIIIIIIIIIII");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.True(CadPropertyEditor.Set(document, new[] { mleader.Handle }, "Rotation", "30").Succeeded);
            string copy = Mirror(document, mleader.Handle);
            DisplayBox box = Drawn(document, copy);

            Assert.True(
                CadCommands.IsOnMLeaderWords(
                    document,
                    Entity<DxfMLeader>(document, copy),
                    P((box.MinX + box.MaxX) / 2, (box.MinY + box.MaxY) / 2),
                    0.5
                )
            );
        }

        [Theory]
        [InlineData(true, 0.0)]
        [InlineData(true, 0.5)]
        [InlineData(false, 0.0)]
        public void TheHatchIslandOfMirroredWords_IsTheMirrorImage(bool mtext, double rotation)
        {
            CadDocument document = Drawing();
            string source = mtext ? MText(document, Stacked, rotation) : Text(document);
            string copy = mtext ? Mirror(document, source) : DownText(document);

            (double MinX, double MinY, double MaxX, double MaxY) Island(string handle)
            {
                DxfEntity entity = Entity<DxfEntity>(document, handle);
                IReadOnlyList<GeoPoint2> outline = CadBoundaryFinder
                    .TextBoxLoop(document, entity, handle, Tolerance.Default)
                    .Outline;
                return (outline.Min(p => p.X), outline.Min(p => p.Y), outline.Max(p => p.X), outline.Max(p => p.Y));
            }

            var from = Island(source);
            var to = Island(copy);

            Assert.Equal(200.0 - from.MaxX, to.MinX, 6);
            Assert.Equal(200.0 - from.MinX, to.MaxX, 6);
            Assert.Equal(from.MinY, to.MinY, 6);
            Assert.Equal(from.MaxY, to.MaxY, 6);
        }
    }
}
