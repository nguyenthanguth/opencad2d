using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of an MTEXT and of a MULTILEADER mirrored at MIRRTEXT 1 are drawn where AutoCAD 2021 draws them (probed in its
    /// console, ml1 m1 and m2): their normal points down (0, 0, -1), so their top is on the other side of the way they run, and
    /// the letters come out mirrored, over the mirror image of where they stood. An MTEXT held at its top left at (30, 20)
    /// mirrored across x = 100 reads leftwards from (170, 20) with its words below it, not above.
    /// </summary>
    public sealed class MirroredWordsDisplayTests : IDisposable
    {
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

        private static DisplayText2 Words(CadDocument document, string handle) =>
            Assert.Single(
                new DisplayBuilder(document.Database, document)
                    .Build(document.Database.ModelSpace, true)
                    .Items.OfType<DisplayText2>(),
                t => t.Handle == handle
            );

        /// <summary>Mirrors the entity across the line and checks its words lie over the mirror image of the source's.</summary>
        private static void AssertMirrored(CadDocument document, string source, bool upright)
        {
            string[] before = document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToArray();
            DisplayBox from = Words(document, source).Bounds;
            GeoPoint2 first = upright ? P(100, 0) : P(0, 100);
            GeoPoint2 second = upright ? P(100, 10) : P(10, 100);
            Run(Session(document), "MIRROR", new[] { source }, Enter, first, second, Enter);
            string copy = document
                .Database.ModelSpace.Cast<DxfEntity>()
                .Select(e => e.Handle)
                .Single(h => !before.Contains(h));
            DisplayText2 words = Words(document, copy);

            Assert.True(words.IsBackward);
            DisplayBox to = words.Bounds;
            Assert.Equal(upright ? 200.0 - from.MaxX : from.MinX, to.MinX, 6);
            Assert.Equal(upright ? 200.0 - from.MinX : from.MaxX, to.MaxX, 6);
            Assert.Equal(upright ? from.MinY : 200.0 - from.MaxY, to.MinY, 6);
            Assert.Equal(upright ? from.MaxY : 200.0 - from.MinY, to.MaxY, 6);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnMTextMirroredAtMirrtextOne_DrawsItsWordsOverTheMirrorImage(bool upright)
        {
            CadDocument document = Drawing();
            var mtext = new DxfMText
            {
                Contents = "II",
                Location = new GeoPoint3(30, 20, 0),
                TextHeight = 4,
            };
            document.Database.ModelSpace.AppendEntity(mtext);

            AssertMirrored(document, mtext.Handle, upright);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AMultileaderMirroredAtMirrtextOne_DrawsItsWordsOverTheMirrorImage(bool upright)
        {
            CadDocument document = Drawing();
            Run(Session(document), "MLD", P(10, 0), P(30, 20), "II");

            AssertMirrored(document, Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle, upright);
        }

        [Fact]
        public void AMirroredMTextInABlockStretchedAlongX_DrawsItsWordsOverTheMirrorImage()
        {
            CadDocument document = Drawing();
            var block = new DxfBlockTableRecord { Name = "WORDS" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(
                new DxfMText
                {
                    Contents = "II",
                    Location = new GeoPoint3(30, 20, 0),
                    TextHeight = 4,
                }
            );
            var mirrored = new DxfMText
            {
                Contents = "II",
                Location = new GeoPoint3(170, 20, 0),
                TextHeight = 4,
                Normal = new GeoVector3(0, 0, -1),
                Direction = new GeoVector3(-1, 0, 0),
            };
            block.AppendEntity(mirrored);
            document.Database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { ScaleFactors = new GeoVector3(2, 1, 1) }
            );

            DisplayText2[] words = new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.OfType<DisplayText2>()
                .ToArray();

            Assert.Equal(2, words.Length);
            DisplayBox from = words[0].Bounds;
            DisplayBox to = words[1].Bounds;
            Assert.Equal(400.0 - from.MaxX, to.MinX, 6);
            Assert.Equal(400.0 - from.MinX, to.MaxX, 6);
            Assert.Equal(from.MinY, to.MinY, 6);
            Assert.Equal(from.MaxY, to.MaxY, 6);
        }
    }
}
