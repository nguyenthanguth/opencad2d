using System;
using System.Linq;
using GeometryHelper;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Four: Right and Four: Left of the Viewport Configuration list, tiled as AutoCAD 2021's ribbon tiles them. The tiles' corners,
    /// their numbers and the order they are listed in were read from accoreconsole by running the ribbon's own macro,
    /// <c>(ai_tiledvp 4 "_R")</c> (SIngle, 2, 2, Join, 3 Horizontal, in acad2021doc.lsp), from six starting states in a row, then
    /// <c>-VPORTS ?</c> and <c>(vports)</c>: the large tile three quarters wide, the three others a quarter wide and a third high,
    /// the middle one of them current.
    /// </summary>
    public class ViewportFourRightLeftTests
    {
        private const double Third = 1.0 / 3.0;

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        /// <summary>The tiles as -VPORTS ? lists them: number and corners, the current tile first.</summary>
        private static string[] Listed(CadDocument document) =>
            document.TiledViewports.Tiles.Select(t => t.Id + " " + t.Corners).ToArray();

        /// <summary>Runs one of the ribbon's items on the document: -VPORTS and its answer, as the list sends them.</summary>
        private static void Pick(CadDocument document, string answer)
        {
            CadCommandSession session = Start(document, "-VPORTS", answer);
            Assert.False(session.IsRunning);
        }

        private static void Rect(CadTiledViewport tile, int id, double l, double b, double r, double t)
        {
            Assert.Equal(id, tile.Id);
            Assert.Equal(l, tile.Left, 9);
            Assert.Equal(b, tile.Bottom, 9);
            Assert.Equal(r, tile.Right, 9);
            Assert.Equal(t, tile.Top, 9);
        }

        [Fact]
        public void FourRight_FromOneViewport_MakesTheLargeTileOnTheLeft_AsAutoCADsRibbonDoes()
        {
            CadDocument document = Plan();

            Pick(document, "4Right");

            // AutoCAD 2021: (5 (0.75 0.333333) (1.0 0.666667)) (2 (0.75 0.666667) (1.0 1.0)) (4 (0.0 0.0) (0.75 1.0)) (3 (0.75 0.0) (1.0 0.333333))
            Assert.Equal(
                new[]
                {
                    "5 0.7500,0.3333 1.0000,0.6667",
                    "2 0.7500,0.6667 1.0000,1.0000",
                    "4 0.0000,0.0000 0.7500,1.0000",
                    "3 0.7500,0.0000 1.0000,0.3333",
                },
                Listed(document)
            );
            Assert.Equal(5, document.TiledViewports.Current.Id);
        }

        [Fact]
        public void FourLeft_AfterFourRight_MakesTheLargeTileOnTheRight_AsAutoCADsRibbonDoes()
        {
            CadDocument document = Plan();
            Pick(document, "4Right");

            Pick(document, "4Left");

            // AutoCAD 2021: (5 (0.0 0.333333) (0.25 0.666667)) (4 (0.0 0.666667) (0.25 1.0)) (3 (0.25 0.0) (1.0 1.0)) (2 (0.0 0.0) (0.25 0.333333))
            Assert.Equal(
                new[]
                {
                    "5 0.0000,0.3333 0.2500,0.6667",
                    "4 0.0000,0.6667 0.2500,1.0000",
                    "3 0.2500,0.0000 1.0000,1.0000",
                    "2 0.0000,0.0000 0.2500,0.3333",
                },
                Listed(document)
            );
        }

        [Fact]
        public void FourRight_FromFourEqualTiles_NumbersTheTilesAsAutoCADDoes()
        {
            CadDocument document = Plan();
            Start(document, "-VPORTS", "4");
            Assert.Equal(
                new[]
                {
                    "2 0.5000,0.0000 1.0000,0.5000",
                    "3 0.5000,0.5000 1.0000,1.0000",
                    "4 0.0000,0.5000 0.5000,1.0000",
                    "5 0.0000,0.0000 0.5000,0.5000",
                },
                Listed(document)
            );

            Pick(document, "4Right");

            // AutoCAD 2021: (5 (0.75 0.333333) (1.0 0.666667)) (3 (0.75 0.666667) (1.0 1.0)) (4 (0.0 0.0) (0.75 1.0)) (2 (0.75 0.0) (1.0 0.333333))
            Assert.Equal(
                new[]
                {
                    "5 0.7500,0.3333 1.0000,0.6667",
                    "3 0.7500,0.6667 1.0000,1.0000",
                    "4 0.0000,0.0000 0.7500,1.0000",
                    "2 0.7500,0.0000 1.0000,0.3333",
                },
                Listed(document)
            );
        }

        [Fact]
        public void FourLeft_FromThreeRightWithAnotherTileCurrent_NumbersTheTilesAsAutoCADDoes()
        {
            CadDocument document = Plan();
            Start(document, "-VPORTS", "3", "R");
            document.TiledViewports.MakeCurrent(document.TiledViewports.Tiles[2].Id);
            Assert.Equal(
                new[]
                {
                    "4 0.0000,0.0000 0.5000,0.5000",
                    "2 0.5000,0.0000 1.0000,1.0000",
                    "3 0.0000,0.5000 0.5000,1.0000",
                },
                Listed(document)
            );

            Pick(document, "4Left");

            Assert.Equal(
                new[]
                {
                    "5 0.0000,0.3333 0.2500,0.6667",
                    "4 0.0000,0.6667 0.2500,1.0000",
                    "3 0.2500,0.0000 1.0000,1.0000",
                    "2 0.0000,0.0000 0.2500,0.3333",
                },
                Listed(document)
            );
        }

        [Fact]
        public void FourRight_FromTwoHorizontal_NumbersTheTilesAsAutoCADDoes_AndFourLeftFromTheSingleViewportThatFollowsTilesAsItDoes()
        {
            CadDocument document = Plan();
            Start(document, "-VPORTS", "2", "H");
            Assert.Equal(new[] { "2 0.0000,0.5000 1.0000,1.0000", "3 0.0000,0.0000 1.0000,0.5000" }, Listed(document));

            Pick(document, "4Right");

            Assert.Equal(
                new[]
                {
                    "5 0.7500,0.3333 1.0000,0.6667",
                    "3 0.7500,0.6667 1.0000,1.0000",
                    "4 0.0000,0.0000 0.7500,1.0000",
                    "2 0.7500,0.0000 1.0000,0.3333",
                },
                Listed(document)
            );

            Start(document, "-VPORTS", "SI");
            Assert.Equal(new[] { "2 0.0000,0.0000 1.0000,1.0000" }, Listed(document));

            Pick(document, "4Left");

            // AutoCAD 2021 numbered the large tile 2 and the one low on the left 3 here (ours: 3 and 2): the number it gives the
            // tile SIngle leaves alone alternated 2 and 3 in a probe (3, 2, 3, 2, 3, 2 in a row, from six different states), which
            // the SIngle of ours, that follows the current tile's number, does not, so the corners are compared and not the numbers.
            Assert.Equal(
                new[]
                {
                    "0.0000,0.3333 0.2500,0.6667",
                    "0.0000,0.6667 0.2500,1.0000",
                    "0.2500,0.0000 1.0000,1.0000",
                    "0.0000,0.0000 0.2500,0.3333",
                },
                document.TiledViewports.Tiles.Select(t => t.Corners).ToArray()
            );
            Assert.Equal(5, document.TiledViewports.Current.Id);
        }

        [Fact]
        public void TheFourOfAutoCAD_StaysAsItIs_AskingNothingMore_AndTheHiddenKeywordsAreNotShown()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document, "-VPORTS");
            Assert.Equal(
                "Enter an option [Save/Restore/Delete/Join/SIngle/?/2/3/4/Toggle/MOde] <3>:",
                session.PromptText
            );

            Run(session, "4");

            Assert.False(session.IsRunning);
            Assert.Equal(4, document.TiledViewports.Tiles.Count);
            Assert.Equal("0.5000,0.0000 1.0000,0.5000", document.TiledViewports.Tiles[0].Corners);
        }

        [Theory]
        [InlineData("4R", "4 0.0000,0.0000 0.7500,1.0000")]
        [InlineData("4Right", "4 0.0000,0.0000 0.7500,1.0000")]
        [InlineData("4l", "3 0.2500,0.0000 1.0000,1.0000")]
        [InlineData("4LEFT", "3 0.2500,0.0000 1.0000,1.0000")]
        public void TheHiddenKeywords_TakeTheirCapitalsAndEitherCase(string typed, string large)
        {
            CadDocument document = Plan();

            Pick(document, typed);

            Assert.Equal(4, document.TiledViewports.Tiles.Count);
            Assert.Contains(large, Listed(document));
        }

        [Fact]
        public void FourRight_IsOneUndoStep_AndUndoPutsTheViewportsBack()
        {
            CadDocument document = Plan();
            Start(document, "-VPORTS", "2", "V");
            string[] before = Listed(document);

            Pick(document, "4Right");
            Assert.Equal(4, document.TiledViewports.Tiles.Count);

            Start(document, "U");

            Assert.Equal(before, Listed(document));
        }

        [Fact]
        public void FourRight_RedoneAfterUndo_EndsWithTheMiddleTileCurrentAndTheListedOrderOfAutoCAD()
        {
            CadDocument document = Plan();
            Pick(document, "4Right");
            string[] made = Listed(document);

            Start(document, "U");
            Assert.Single(document.TiledViewports.Tiles);
            Assert.True(document.Redo());

            Assert.Equal(made, Listed(document));
            Assert.Equal(5, document.TiledViewports.Current.Id);
            Assert.Equal(new[] { 5, 2, 4, 3 }, document.TiledViewports.Tiles.Select(t => t.Id).ToArray());
        }

        [Fact]
        public void FourLeft_RedoneAfterUndo_EndsWithTheMiddleTileCurrentAndTheListedOrderOfAutoCAD()
        {
            CadDocument document = Plan();
            Pick(document, "4Left");
            string[] made = Listed(document);

            Start(document, "U");
            Assert.Single(document.TiledViewports.Tiles);
            Assert.True(document.Redo());

            Assert.Equal(made, Listed(document));
            Assert.Equal(5, document.TiledViewports.Current.Id);
            Assert.Equal(new[] { 5, 4, 3, 2 }, document.TiledViewports.Tiles.Select(t => t.Id).ToArray());
        }

        [Fact]
        public void TheDialogsFourRight_HasTheLargeTileOnTheLeft_TheTopOfTheThreeCurrent()
        {
            CadDocument document = Plan();
            Start(document, "-VPORTS", "2", "H");

            Assert.Null(document.TiledViewports.SplitAs("Four: Right", true));

            // AutoCAD 2021's dialog (W1): the large tile three quarters wide on the left, the current one the top of the
            // three on the right.
            Assert.Equal(
                new[]
                {
                    "2 0.7500,0.6667 1.0000,1.0000",
                    "3 0.0000,0.0000 0.7500,1.0000",
                    "4 0.7500,0.0000 1.0000,0.3333",
                    "5 0.7500,0.3333 1.0000,0.6667",
                },
                Listed(document)
            );
        }

        // Review of W1: the ribbon's (and -VPORTS') Four: Right and Left and the dialog's are the same tiles; they differ in which
        // is current, as AutoCAD 2021 leaves them. U takes the dialog's back in one step, and Redo gives its current tile back.
        [Theory]
        [InlineData("4Right", "Four: Right")]
        [InlineData("4Left", "Four: Left")]
        public void TheRibbonsAndTheDialogsFour_AreTheSameTiles_AndOneUndoStep(string answer, string name)
        {
            CadDocument ribbon = Plan();
            Pick(ribbon, answer);
            CadDocument dialog = Plan();

            Assert.Null(dialog.TiledViewports.SplitAs(name, true));
            string[] made = Listed(dialog);

            Assert.Equal(
                ribbon.TiledViewports.Tiles.Select(t => t.Corners).OrderBy(c => c, StringComparer.Ordinal),
                dialog.TiledViewports.Tiles.Select(t => t.Corners).OrderBy(c => c, StringComparer.Ordinal)
            );

            Start(dialog, "U");
            Assert.Single(dialog.TiledViewports.Tiles);
            Assert.True(dialog.Redo());
            Assert.Equal(made, Listed(dialog));

            // Two of the narrow tiles one above the other join into one.
            int top = dialog.TiledViewports.Current.Id;
            CadTiledViewport below = dialog.TiledViewports.Tiles.Single(t =>
                Math.Abs(t.Right - t.Left - 0.25) < 1E-9 && t.Bottom > 0.3 && t.Bottom < 0.4
            );
            Assert.Null(dialog.TiledViewports.Join(top, below.Id));
            Assert.Equal(3, dialog.TiledViewports.Tiles.Count);
        }
    }
}
