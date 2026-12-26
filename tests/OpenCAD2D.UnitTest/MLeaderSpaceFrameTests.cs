using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame of a multileader whose words are a space alone, as AutoCAD 2021 explodes it: round the space's advance, the
    /// landing gap off it on every side. txt.shx 0.18 high with a gap of 0.09 gives a box 0.36 square (a space advances by
    /// the height there).
    /// </summary>
    public sealed class MLeaderSpaceFrameTests : IDisposable
    {
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void ASpaceAlone_IsFramedByItsAdvanceAndTheLandingGap()
        {
            CadDocument document = BlankWithMLeaderStyle();
            _folder.Write("ghtest.shx", ShxFiles.Unifont());
            document.Database.TextStyleTable["Standard"].FileName = "ghtest.shx";
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, null, null);
            Run(Session(document), "MLEADER", P(10, 0), P(30, 20), "I");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            DxfMText words = mleader.MText;
            words.Contents = " ";
            mleader.MText = words;
            mleader.EnableFrameText = true;

            DisplayPolyline2 frame = Assert.Single(
                new DisplayBuilder(document.Database, document)
                    .Build(document.Database.ModelSpace, true)
                    .Items.OfType<DisplayPolyline2>(),
                p => p.Count == 5 && p.Bounds.Width > 0.0 && p.Bounds.Height > 0.0
            );

            // The space of the test font advances by half the height.
            double gap = mleader.LandingGap * mleader.Scale;
            Assert.Equal((0.5 * words.TextHeight) + (2.0 * gap), frame.Bounds.Width, 6);
            Assert.Equal(words.TextHeight + (2.0 * gap), frame.Bounds.Height, 6);
        }
    }
}
