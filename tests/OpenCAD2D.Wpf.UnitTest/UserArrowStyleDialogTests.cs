using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// "User Arrow..." at the end of the arrowhead lists of the Dimension Style dialog (First, Second, Leader) and of the Multileader
    /// Style dialog (Symbol), as AutoCAD 2021 has it: it opens Select Custom Arrow Block over the drawing's blocks, OK makes the
    /// block the arrow (and lists it), Cancel leaves the arrow as it was, and the name is written as DIMBLK, DIMBLK1, DIMBLK2,
    /// DIMLDRBLK or the multileader style's arrow block, and survives a save and a reopen. Driven through the view models.
    /// </summary>
    public sealed class UserArrowStyleDialogTests
    {
        private const string Entry = "User Arrow...";

        /// <summary>A metric drawing, with a block TICK of one line and a block Gate of two where asked.</summary>
        private static MainViewModel Opened(out CadDocument document, bool blocks = true)
        {
            var model = new MainViewModel();
            document = CadDocument.From(CadTemplate.CreateMetric(), "user-arrows.dxf");
            model.OpenDocument(document);

            if (blocks)
            {
                document.ApplyEdit("blocks", null, s =>
                {
                    foreach (string name in new[] { "TICK", "Gate" })
                    {
                        var block = new DxfBlockTableRecord { Name = name, Origin = new GeoPoint3(0, 0, 0) };
                        s.Database.BlockTable.Add(block);
                        block.AppendEntity(new DxfLine(new GeoPoint3(-0.5, -0.5, 0), new GeoPoint3(0.5, 0.5, 0)));
                    }
                });
            }

            return model;
        }

        private static DimFieldViewModel DimArrow(DimStyleEditViewModel editor, string list) =>
            editor.FieldsOf("Symbols and arrows").Single(f => f.Label == list && f.Kind == DimFieldKind.Choice);

        private static string Name(DxfBlockTableRecord block) => block?.Name;

        /// <summary>The first and the second arrowhead of a dimension style by DIMSAH, as the name of the block each draws.</summary>
        private static (string First, string Second, string Leader, bool Separate) Arrows(
            CadDocument document,
            string style
        )
        {
            DxfDimStyleTableRecord record = document.Database.DimStyleTable[style];
            return (
                Name(record.Dimsah ? record.Dimblk1 : record.Dimblk),
                Name(record.Dimsah ? record.Dimblk2 : record.Dimblk),
                Name(record.Dimldrblk),
                record.Dimsah
            );
        }

        [Fact]
        public void TheDimensionStyleArrowheadLists_EndWithUserArrow_WhichHasNoPicture()
        {
            MainViewModel model = Opened(out _);
            DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();

            foreach (string list in new[] { "First", "Second", "Leader" })
            {
                DimFieldViewModel field = DimArrow(editor, list);
                Assert.Equal(Entry, field.Choices.Last().Label);
                Assert.True(field.Choices.Last().IsUserArrowEntry);
                Assert.Null(field.Choices.Last().Picture);
                Assert.Equal("None", field.Choices[field.Choices.Count - 2].Label);
                Assert.Equal(1, field.Choices.Count(c => c.IsUserArrowEntry));
                Assert.NotNull(field.Choices.First().Picture);
            }

            Assert.All(
                editor.FieldsOf("Lines").Where(f => f.Kind == DimFieldKind.Choice).SelectMany(f => f.Choices),
                c => Assert.False(c.IsUserArrowEntry)
            );
        }

        [Fact]
        public void UserArrowOfFirst_AsksForABlock_OkSetsItInDimblkDimblk1AndDimblk2_AndListsIt()
        {
            MainViewModel model = Opened(out CadDocument document);
            DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();
            DimFieldViewModel first = DimArrow(editor, "First");
            UserArrowChooser chooser = editor.ArrowChooser;
            Assert.False(chooser.IsChoosingUserArrow);

            // Chosen from the list, it asks; the arrow stays as it was until a block is kept, the blocks A to Z.
            first.SelectedChoice = first.Choices.Last();
            Assert.True(chooser.IsChoosingUserArrow);
            Assert.Equal("Closed filled", first.SelectedChoice.Label);
            Assert.Equal(new[] { "Gate", "TICK" }, chooser.UserArrowBlocks);
            Assert.Equal("Gate", chooser.UserArrowBlock);
            Assert.True(chooser.CanKeepUserArrow);
            Assert.Equal(string.Empty, chooser.UserArrowMessage);

            // A name the drawing has none of is refused and said; letters of either case name a block.
            chooser.UserArrowBlock = "NOPE";
            Assert.False(chooser.KeepUserArrow());
            Assert.True(chooser.IsChoosingUserArrow);
            Assert.Equal("The drawing has no block NOPE.", chooser.UserArrowMessage);
            Assert.True(chooser.IsUserArrowNotFound);
            chooser.UserArrowBlock = "tick";
            Assert.True(chooser.KeepUserArrow());
            Assert.False(chooser.IsChoosingUserArrow);

            // The block is the arrow of both ends, and listed in each arrowhead list before User Arrow....
            Assert.Equal("TICK", first.SelectedChoice.Label);
            Assert.Equal("TICK", DimArrow(editor, "Second").SelectedChoice.Label);
            Assert.Equal("Closed filled", DimArrow(editor, "Leader").SelectedChoice.Label);

            foreach (string list in new[] { "First", "Second", "Leader" })
            {
                IReadOnlyList<DimChoice> choices = DimArrow(editor, list).Choices;
                Assert.Equal(Entry, choices.Last().Label);
                Assert.Equal("TICK", choices[choices.Count - 2].Label);
                Assert.NotNull(choices[choices.Count - 2].Picture);
            }

            Assert.True(editor.Ok());
            (string One, string Two, string Leader, bool Separate) written = Arrows(
                document,
                document.Database.Dimstyle
            );
            Assert.Equal(("TICK", "TICK", null, false), (written.One, written.Two, written.Leader, written.Separate));
            DxfDimStyleTableRecord style = document.Database.DimStyleTable[document.Database.Dimstyle];
            Assert.Equal("TICK", Name(style.Dimblk));
            Assert.Equal("TICK", Name(style.Dimblk1));
            Assert.Equal("TICK", Name(style.Dimblk2));
        }

        [Fact]
        public void UserArrowOfSecond_SetsDimblk2AloneAndPartsTheEnds_AndOfLeaderSetsDimldrblk()
        {
            MainViewModel model = Opened(out CadDocument document);
            DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();
            DimFieldViewModel second = DimArrow(editor, "Second");
            second.SelectedChoice = second.Choices.Last();
            editor.ArrowChooser.UserArrowBlock = "Gate";
            Assert.True(editor.ArrowChooser.KeepUserArrow());

            DimFieldViewModel leader = DimArrow(editor, "Leader");
            leader.SelectedChoice = leader.Choices.Last();
            Assert.True(editor.ArrowChooser.IsChoosingUserArrow);
            editor.ArrowChooser.UserArrowBlock = "TICK";
            Assert.True(editor.ArrowChooser.KeepUserArrow());

            Assert.Equal("Closed filled", DimArrow(editor, "First").SelectedChoice.Label);
            Assert.Equal("Gate", second.SelectedChoice.Label);
            Assert.Equal("TICK", leader.SelectedChoice.Label);
            Assert.True(editor.Ok());
            Assert.Equal((null, "Gate", "TICK", true), Arrows(document, document.Database.Dimstyle));
        }

        [Fact]
        public void CancelOfSelectCustomArrowBlock_KeepsThePreviousArrow()
        {
            MainViewModel model = Opened(out CadDocument document);
            DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();
            DimFieldViewModel first = DimArrow(editor, "First");
            first.SelectedChoice = first.Choices.First(c => c.Label == "Dot");
            first.SelectedChoice = first.Choices.Last();
            editor.ArrowChooser.UserArrowBlock = "TICK";
            editor.ArrowChooser.DropUserArrow();

            Assert.False(editor.ArrowChooser.IsChoosingUserArrow);
            Assert.Equal("Dot", first.SelectedChoice.Label);
            Assert.DoesNotContain(first.Choices, c => c.Label == "TICK");
            Assert.True(editor.Ok());
            Assert.Equal(("_Dot", "_Dot", null, false), Arrows(document, document.Database.Dimstyle));
        }

        [Fact]
        public void UserArrowAskedAgain_OffersTheBlockInUse_ThenTheOneKept()
        {
            MainViewModel model = Opened(out _);
            DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();
            DimFieldViewModel first = DimArrow(editor, "First");
            first.SelectedChoice = first.Choices.Last();
            editor.ArrowChooser.UserArrowBlock = "TICK";
            Assert.True(editor.ArrowChooser.KeepUserArrow());

            // TICK is in use as the arrow, so it is offered, not the first block.
            first.SelectedChoice = first.Choices.Last();
            Assert.Equal("TICK", editor.ArrowChooser.UserArrowBlock);
            editor.ArrowChooser.DropUserArrow();

            // With Dot in use, the block kept before is offered.
            first.SelectedChoice = first.Choices.First(c => c.Label == "Dot");
            first.SelectedChoice = first.Choices.Last();
            Assert.Equal("TICK", editor.ArrowChooser.UserArrowBlock);
            editor.ArrowChooser.DropUserArrow();
            Assert.Equal("Dot", first.SelectedChoice.Label);
        }

        [Fact]
        public void UserArrow_InADrawingOfNoBlock_OpensEmptySaysSo_AndCancelKeepsTheArrow()
        {
            MainViewModel model = Opened(out CadDocument document, false);
            DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();
            DimFieldViewModel leader = DimArrow(editor, "Leader");
            leader.SelectedChoice = leader.Choices.Last();
            UserArrowChooser chooser = editor.ArrowChooser;

            Assert.True(chooser.IsChoosingUserArrow);
            Assert.False(chooser.HasUserArrowBlocks);
            Assert.Equal(string.Empty, chooser.UserArrowBlock);
            Assert.False(chooser.CanKeepUserArrow);
            Assert.Equal(
                "The drawing has no block to use as an arrow. Make one with BLOCK first, or Cancel.",
                chooser.UserArrowMessage
            );
            Assert.False(chooser.KeepUserArrow());
            chooser.DropUserArrow();
            Assert.False(chooser.IsChoosingUserArrow);
            Assert.Equal(string.Empty, chooser.UserArrowMessage);
            Assert.Equal("Closed filled", leader.SelectedChoice.Label);
        }

        [Fact]
        public void TheUserArrowOfADimensionStyle_SurvivesASaveAndAReopen_ListedInTheNextDialog()
        {
            MainViewModel model = Opened(out CadDocument document);
            DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();
            DimFieldViewModel first = DimArrow(editor, "First");
            first.SelectedChoice = first.Choices.Last();
            editor.ArrowChooser.UserArrowBlock = "Gate";
            Assert.True(editor.ArrowChooser.KeepUserArrow());
            DimFieldViewModel leader = DimArrow(editor, "Leader");
            leader.SelectedChoice = leader.Choices.Last();
            editor.ArrowChooser.UserArrowBlock = "TICK";
            Assert.True(editor.ArrowChooser.KeepUserArrow());
            Assert.True(editor.Ok());

            var reopened = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "reopened.dxf");
            Assert.Equal(("Gate", "Gate", "TICK", false), Arrows(reopened, reopened.Database.Dimstyle));

            var next = new MainViewModel();
            next.OpenDocument(reopened);
            DimStyleEditViewModel again = next.CreateDimStyleManager().CreateModify();
            Assert.Equal("Gate", DimArrow(again, "First").SelectedChoice.Label);
            Assert.Equal("TICK", DimArrow(again, "Leader").SelectedChoice.Label);
            Assert.Contains(DimArrow(again, "Second").Choices, c => c.Label == "Gate");
            Assert.Equal(Entry, DimArrow(again, "Second").Choices.Last().Label);
        }

        [Fact]
        public void TheMultileaderStyleSymbolList_EndsWithUserArrow_WhichHasNoPicture()
        {
            MainViewModel model = Opened(out _);
            MLeaderStyleEditViewModel editor = model.CreateMLeaderStyleManager().CreateModify();
            MLeaderFieldViewModel symbol = editor.FieldsOf("Leader Format").Single(f => f.Label == "Symbol");

            Assert.Equal(Entry, symbol.Choices.Last().Label);
            Assert.True(symbol.Choices.Last().IsUserArrowEntry);
            Assert.Null(symbol.Choices.Last().Picture);
            Assert.Equal("None", symbol.Choices[symbol.Choices.Count - 2].Label);
            Assert.Equal(1, symbol.Choices.Count(c => c.IsUserArrowEntry));
            Assert.All(
                editor
                    .FieldsOf("Leader Format")
                    .Where(f => f.Kind == MLeaderFieldKind.Choice && f.Label != "Symbol")
                    .SelectMany(f => f.Choices),
                c => Assert.False(c.IsUserArrowEntry)
            );
        }

        [Fact]
        public void UserArrowOfTheMultileaderStyle_AsksForABlock_OkWritesItAsTheArrow_CancelKeepsThePreviousOne()
        {
            MainViewModel model = Opened(out CadDocument document);
            MLeaderStyleEditViewModel editor = model.CreateMLeaderStyleManager().CreateModify();
            MLeaderFieldViewModel symbol = editor.FieldsOf("Leader Format").Single(f => f.Label == "Symbol");
            UserArrowChooser chooser = editor.ArrowChooser;

            // Cancel first: the arrow stays Closed filled and nothing is listed.
            symbol.SelectedChoice = symbol.Choices.Last();
            Assert.True(chooser.IsChoosingUserArrow);
            Assert.Equal("Closed filled", symbol.SelectedChoice.Label);
            Assert.Equal(new[] { "Gate", "TICK" }, chooser.UserArrowBlocks);
            chooser.DropUserArrow();
            Assert.False(chooser.IsChoosingUserArrow);
            Assert.Equal("Closed filled", symbol.SelectedChoice.Label);
            Assert.DoesNotContain(symbol.Choices, c => c.Label == "TICK");

            // Then OK: the block is the arrow, listed before User Arrow..., with its picture.
            symbol.SelectedChoice = symbol.Choices.Last();
            chooser.UserArrowBlock = "NOPE";
            Assert.False(chooser.KeepUserArrow());
            Assert.Equal("The drawing has no block NOPE.", chooser.UserArrowMessage);
            chooser.UserArrowBlock = "tick";
            Assert.True(chooser.KeepUserArrow());
            Assert.False(chooser.IsChoosingUserArrow);
            Assert.Equal("TICK", symbol.SelectedChoice.Label);
            Assert.Equal(Entry, symbol.Choices.Last().Label);
            Assert.Equal("TICK", symbol.Choices[symbol.Choices.Count - 2].Label);
            Assert.NotNull(symbol.Choices[symbol.Choices.Count - 2].Picture);

            Assert.True(editor.Ok());
            Assert.Equal("TICK", Name(CadMLeaderStyleEditor.Find(document.Database, "Standard").ArrowSymbol));

            // Saved and reopened, the next dialog shows it as the arrow and lists it.
            var reopened = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "reopened.dxf");
            Assert.Equal("TICK", Name(CadMLeaderStyleEditor.Find(reopened.Database, "Standard").ArrowSymbol));
            var next = new MainViewModel();
            next.OpenDocument(reopened);
            MLeaderFieldViewModel again = next.CreateMLeaderStyleManager()
                .CreateModify()
                .FieldsOf("Leader Format")
                .Single(f => f.Label == "Symbol");
            Assert.Equal("TICK", again.SelectedChoice.Label);
            Assert.Equal(Entry, again.Choices.Last().Label);
        }

        [Fact]
        public void UserArrowOfTheMultileaderStyle_InADrawingOfNoBlock_SaysSo()
        {
            MainViewModel model = Opened(out _, false);
            MLeaderStyleEditViewModel editor = model.CreateMLeaderStyleManager().CreateModify();
            MLeaderFieldViewModel symbol = editor.FieldsOf("Leader Format").Single(f => f.Label == "Symbol");
            symbol.SelectedChoice = symbol.Choices.Last();

            Assert.True(editor.ArrowChooser.IsChoosingUserArrow);
            Assert.False(editor.ArrowChooser.HasUserArrowBlocks);
            Assert.False(editor.ArrowChooser.CanKeepUserArrow);
            Assert.Equal(UserArrowChooser.NoBlocks, editor.ArrowChooser.UserArrowMessage);
            editor.ArrowChooser.DropUserArrow();
            Assert.Equal("Closed filled", symbol.SelectedChoice.Label);
        }
    }
}
