using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>TEXTEDIT and MLEADERCONTENTEDIT on the words of a multileader, edited in the MTEXT editor as an MTEXT's are.</summary>
    public class Fp7dMultileaderTextTests
    {
        private static DxfMLeader Leader(CadDocument document, string words = "Hello")
        {
            Run(Session(document), "MLEADER", P(0, 0), P(30, 20), words);
            return Assert.Single(All<DxfMLeader>(document.ModelSpace));
        }

        [Theory]
        [InlineData("TEXTEDIT")]
        [InlineData("MLEADERCONTENTEDIT")]
        public void TheWordsOfAMultileader_AreAskedForInPlace_WhereTheyStand_AndWrittenInOneUndoStep(string command)
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeader mleader = Leader(document);
            string handle = mleader.Handle;
            DxfMText words = mleader.MText;

            CadCommandSession session = Run(Session(document), command, new[] { handle });

            CadInPlaceEdit edit = session.Prompt.InPlace;
            Assert.NotNull(edit);
            Assert.Equal(CadInPlaceKind.MText, edit.Kind);
            Assert.Equal(handle, edit.Handle);
            Assert.Equal("Hello", edit.Value);
            Near(new GeoPoint2(words.Location.X, words.Location.Y), edit.Location);
            Assert.Equal(words.TextHeight, edit.Height);
            Assert.Equal(words.Rotation, edit.Rotation);
            Assert.Equal(words.Width, edit.Width);
            Assert.Equal(words.TextStyleName, edit.StyleName);
            Assert.Equal((int)words.Attachment, edit.Attachment);

            Run(session, @"Good\Pbye", Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(@"Good\Pbye", Entity<DxfMLeader>(document, handle).MText.Contents);
            Assert.True(document.Undo());
            Assert.Equal("Hello", Entity<DxfMLeader>(document, handle).MText.Contents);
        }

        [Fact]
        public void AnEditCancelled_LeavesTheMultileaderUntouched()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeader mleader = Leader(document);
            string before = document.Database.ToText();

            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { mleader.Handle }, Enter, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(before, document.Database.ToText());
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void TheWidthAndJustificationOfTheEditor_AreWritten_TheHeightOfTheJustificationBeingLeft()
        {
            CadDocument document = BlankWithMLeaderStyle();
            string handle = Leader(document).Handle;
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { handle });

            session.Prompt.InPlace.NewWidth = 40.0;
            session.Prompt.InPlace.NewAttachment = 8;
            Run(session, "Hello", Enter);

            DxfMText words = Entity<DxfMLeader>(document, handle).MText;
            Assert.Equal(40.0, words.Width);
            Assert.Equal(DxfAttachmentPoint.TopCenter, words.Attachment);
        }

        [Fact]
        public void WordsDrawnByBlock_StayByBlock()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeader mleader = Leader(document);
            mleader.TextColor = DxfColor.ByBlock;

            Run(Session(document), "TEXTEDIT", new[] { mleader.Handle }, "Bye", Enter);

            Assert.Equal("Bye", mleader.MText.Contents);
            Assert.True(mleader.TextColor.IsByBlock);
        }

        [Fact]
        public void AMultileaderOnALockedLayer_IsRefused_InAutoCADsWords()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeader mleader = Leader(document);
            Run(Session(document), "-LAYER", "LOCK", "0", Enter);

            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { mleader.Handle });

            Assert.Null(session.Prompt.InPlace);
            Assert.Contains("The object is on a locked layer.", session.History);
        }

        [Fact]
        public void AMultileaderWithoutWords_OpensNoEditor_AndTheNextObjectIsAsked()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeader mleader = Leader(document);
            mleader.ContentType = DxfContentType.NoneContent;

            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { mleader.Handle });

            Assert.True(session.IsRunning);
            Assert.Null(session.Prompt.InPlace);
            Assert.StartsWith("Select an annotation object", session.PromptText, System.StringComparison.Ordinal);
        }

        /// <summary>An annotative multileader shown at 1:50, the scale it is made at, and at 1:100, with 1:50 current.</summary>
        private static CadDocument TwoScales(out DxfMLeader mleader)
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 50.0, 100.0 })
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

            CadMLeaderStyleEditor.Find(document.Database, CadMLeaderStyleEditor.Current(document.Database)).Annotative =
                DxfAnnotativeStates.True;
            document.Database.Cannoscale = "1:50";
            mleader = Leader(document);
            Run(Session(document), "-OBJECTSCALE", new[] { mleader.Handle }, Enter, "A", "1:100", Enter);
            return document;
        }

        [Fact]
        public void ContentsTypedInProperties_AreTakenByEveryScaleOfAnAnnotativeMultileader_InOneUndoStep()
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            string handle = mleader.Handle;

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Contents", "Typed").Succeeded);

            Assert.Equal("Typed", Entity<DxfMLeader>(document, handle).MText.Contents);
            document.Database.Cannoscale = "1:100";
            Assert.Equal("Typed", DrawnWords(document));
            Assert.True(document.Undo());
            Assert.Equal("Hello", DrawnWords(document));
            document.Database.Cannoscale = "1:50";
            Assert.Equal("Hello", DrawnWords(document));
        }

        [Fact]
        public void AnAnnotativeMultileader_IsEditedAsTheCurrentScaleShowsIt_AndEveryScaleTakesTheWords()
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            string handle = mleader.Handle;
            double at50 = mleader.MText.TextHeight;

            // At 1:100, the context that is not the record's, the words are twice as high.
            document.Database.Cannoscale = "1:100";
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { handle });
            CadInPlaceEdit edit = session.Prompt.InPlace;
            Assert.Equal(at50 * 2.0, edit.Height, 6);
            Assert.Equal(mleader.MText.TextStyleName, edit.StyleName);

            Run(session, "Both", Enter);

            Assert.Equal("Both", mleader.MText.Contents);
            session = Run(Session(document), "TEXTEDIT", new[] { handle });
            Assert.Equal(at50 * 2.0, session.Prompt.InPlace.Height, 6);
            Assert.Equal("Both", DrawnWords(document));
            Run(session, Enter, Enter);

            document.Database.Cannoscale = "1:50";
            Assert.Equal("Both", DrawnWords(document));
        }

        [Theory]
        [InlineData("Contents", "Typed")]
        [InlineData("Text style", "Standard")]
        [InlineData("Rotation", "30")]
        [InlineData("Defined width", "40")]
        public void WordsDrawnByBlock_StayByBlock_WhenARowOfPropertiesChangesThem(string label, string value)
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeader mleader = Leader(document);
            mleader.TextColor = DxfColor.ByBlock;

            CadEditResult result = CadPropertyEditor.Set(document, new[] { mleader.Handle }, label, value);

            Assert.True(result.Succeeded, result.Message);
            Assert.True(Entity<DxfMLeader>(document, mleader.Handle).TextColor.IsByBlock);
        }

        [Fact]
        public void TheEditor_ShowsTheWordsOfTheScaleShown_AndClosingThemUnchangedWritesNothing()
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            DxfMText record = mleader.MText;
            record.Contents = "Record";
            mleader.MText = record;
            document.Database.Cannoscale = "1:100";
            string before = document.Database.ToText();

            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { mleader.Handle });

            Assert.Equal(DrawnWords(document), session.Prompt.InPlace.Value);
            Run(session, Enter, Enter);
            Assert.Equal(before, document.Database.ToText());
            UndoSteps.AssertNoEdit(document);
        }

        private static string DrawnWords(CadDocument document) =>
            string.Concat(
                new DisplayBuilder(document.Database)
                    .Build(document.Database.ModelSpace, true)
                    .Items.OfType<DisplayText2>()
                    .Select(t => t.Text)
            );
    }
}
