using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TEXTEDIT on an attribute definition: the Edit Attribute Definition dialog, and where no dialog may show the prompts
    /// AutoCAD 2021's accoreconsole asks.
    /// </summary>
    public class EditAttributeDefinitionTests
    {
        private static DxfAttributeDefinition Definition(
            CadDocument document,
            string tag = "GRID",
            string prompt = "Grid letter",
            string value = "A"
        )
        {
            var definition = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), value, tag, prompt, null)
            {
                Height = 2.5,
            };
            document.Database.ModelSpace.AppendEntity(definition);
            return definition;
        }

        /// <summary>Answers the dialog as a window does: <paramref name="type"/> fills it, and it closes with OK or Cancel.</summary>
        private static CadCommandSession Window(
            CadDocument document,
            Action<CadAttributeDefinitionEditRequest> type,
            CadDialogAction action = CadDialogAction.Ok
        )
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (s, e) =>
            {
                if (e.Payload is CadAttributeDefinitionEditRequest request)
                {
                    type(request);
                    request.Action = action;
                    e.Handled = true;
                }
            };
            return session;
        }

        private static void Holds(DxfAttributeDefinition definition, string tag, string prompt, string value)
        {
            Assert.Equal(tag, definition.Tag);
            Assert.Equal(prompt, definition.Prompt);
            Assert.Equal(value, definition.TextString);
        }

        [Fact]
        public void TheDialogIsFilledFromTheDefinition_AndOkWritesTagPromptAndDefault_InOneUndoStep()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            string filled = null;
            CadCommandSession session = Window(document, r =>
            {
                filled = r.Tag + "|" + r.Prompt + "|" + r.Default;
                r.Tag = "axis!2";
                r.Prompt = "Axis";
                r.Default = "%%c5 B";
            });

            Run(session, "TEXTEDIT", new[] { definition.Handle });

            Assert.Equal("GRID|Grid letter|A", filled);
            Holds(definition, "AXIS!2", "Axis", "%%c5 B");
            Assert.Equal("Select an annotation object or [Undo/Mode]:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("TEXTEDIT", document.NextUndo.Name);
            Assert.True(document.Undo());
            Holds((DxfAttributeDefinition)document.FindEntity(definition.Handle), "GRID", "Grid letter", "A");
            Assert.False(document.CanUndo);
        }

        [Theory]
        [InlineData(CadDialogAction.Ok, false)]
        [InlineData(CadDialogAction.Cancel, true)]
        public void CancelOrOkWithNothingChanged_MakesNoUndoStep(CadDialogAction action, bool typing)
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            int asked = 0;
            CadCommandSession session = Window(
                document,
                r =>
                {
                    asked++;

                    if (typing)
                    {
                        r.Tag = "OTHER";
                        r.Prompt = "Other";
                        r.Default = "Z";
                    }
                },
                action
            );

            Run(session, "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal(1, asked);
            Holds(definition, "GRID", "Grid letter", "A");
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void ATagOfTwoWords_IsNotWritten()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            CadCommandSession session = Window(document, r => r.Tag = "TWO WORDS");

            Run(session, "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal("GRID", definition.Tag);
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void InModeSingle_TheCommandEndsAfterTheDialog_AndUndoInModeMultipleTakesItBack()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            CadCommandSession session = Window(document, r => r.Default = "B");

            Run(session, "TEXTEDIT", new[] { definition.Handle }, "U", Enter);
            Assert.Equal("A", ((DxfAttributeDefinition)document.FindEntity(definition.Handle)).TextString);

            Run(session, "TEXTEDIT", "M", "S", new[] { definition.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal("B", ((DxfAttributeDefinition)document.FindEntity(definition.Handle)).TextString);
        }

        [Fact]
        public void WithNoWindow_AutoCadsThreePromptsAreAsked_EnterKeeping_AndASpaceInATagRefused()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { definition.Handle });

            Assert.Equal("Enter attribute tag <GRID>:", session.PromptText);
            Run(session, "new tag");
            Assert.Contains("The tag cannot contain spaces.", session.History);
            Assert.Equal("Enter attribute tag <GRID>:", session.PromptText);
            Run(session, "low");
            Assert.Equal("Enter attribute prompt <Grid letter>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter attribute default value <A>:", session.PromptText);
            Run(session, "two words");

            Holds(definition, "LOW", "Grid letter", "two words");
            Assert.Equal("Select an annotation object or [Undo/Mode]:", session.PromptText);
            Run(session, Enter);
            Assert.True(document.Undo());
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void AnEmptyPrompt_IsShownAsAngleBrackets_AndEnterAtAllThree_MakesNoUndoStep()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document, prompt: string.Empty, value: string.Empty);
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal("Enter attribute prompt <>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter attribute default value <>:", session.PromptText);
            Run(session, Enter, Enter);

            Assert.False(session.IsRunning);
            Holds(definition, "GRID", string.Empty, string.Empty);
            UndoSteps.AssertNoEdit(document);
        }

        [Theory]
        [InlineData("CMDDIA")]
        [InlineData("FILEDIA")]
        public void WithCmdDiaOrFileDiaZero_ThePromptsAreAsked_AndNoDialog(string variable)
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            bool shown = false;
            CadCommandSession session = Window(document, r => shown = true);

            Run(session, variable, "0", "TEXTEDIT", new[] { definition.Handle });

            Assert.False(shown);
            Assert.Equal("Enter attribute tag <GRID>:", session.PromptText);
        }

        [Fact]
        public void ARoutinesCommand_AsksOnTheCommandLine_AndInitDiaBringsTheDialog()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            int shown = 0;
            CadCommandSession session = Window(document, r =>
            {
                shown++;
                r.Default = "C";
            });
            string pick = "(handent \"" + definition.Handle + "\")";

            session.Lisp.Run("(command \"_.TEXTEDIT\" " + pick + " \"T2\" \"P2\" \"V2\" \"\")");

            Assert.Equal(0, shown);
            Holds(definition, "T2", "P2", "V2");

            session.Lisp.Run("(initdia) (command \"_.TEXTEDIT\" " + pick + " \"\")");

            Assert.Equal(1, shown);
            Assert.Equal("C", definition.TextString);
        }

        [Fact]
        public void ADefinitionOnALockedLayer_IsRefused_AsATextIs()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            bool shown = false;
            CadCommandSession session = Window(document, r => shown = true);
            Run(session, "-LAYER", "LO", "0", Enter);

            Run(session, "TEXTEDIT", new[] { definition.Handle });

            Assert.Contains("The object is on a locked layer.", session.History);
            Assert.False(shown);
            Assert.Equal("Select an annotation object or [Undo/Mode]:", session.PromptText);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void AConstantOrPresetDefinition_IsEditedAsAnyOther_ItsModesKept(bool constant, bool preset)
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);
            definition.Constant = constant;
            definition.Preset = preset;
            definition.Invisible = true;
            CadCommandSession session = Window(document, r => r.Default = "B");

            Run(session, "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal("B", definition.TextString);
            Assert.Equal(constant, definition.Constant);
            Assert.Equal(preset, definition.Preset);
            Assert.True(definition.Invisible);
            Assert.Equal(2.5, definition.Height);
        }

        [Fact]
        public void ARightJustifiedDefinition_IsLaidOutAgainForItsNewTag()
        {
            CadDocument document = Blank();
            Run(Session(document), "-ATTDEF", Enter, "A", "", "", "J", "R", P(100, 0), "2.5", "0");
            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            double start = definition.Position.X;
            CadCommandSession session = Window(document, r => r.Tag = "AAAAAAAA");

            Run(session, "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal("AAAAAAAA", definition.Tag);
            Assert.Equal(DxfAttachmentPoint.BaseRight, definition.Justify);
            Assert.Equal(100.0, definition.AlignmentPoint.X, 6);
            Assert.True(definition.Position.X < start - 5.0, start + " then " + definition.Position.X);
        }

        // Numbers as AutoCAD 2021 fits WWWWWWWW in opencad2d.shx.
        [Theory]
        [InlineData("F", 10.0, 2.2989)]
        [InlineData("A", 22.9885, 1.0)]
        public void AFittedOrAlignedDefinition_FillsItsTwoPointsWithItsNewTag(
            string justify,
            double height,
            double widthFactor
        )
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            object[] tail = justify == "F" ? new object[] { "10" } : new object[0];
            Run(
                Session(document),
                new object[] { "-ATTDEF", Enter, "WWWW", "", "i", "J", justify, P(0, 0), P(200, 0) }
                    .Concat(tail)
                    .ToArray()
            );
            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            CadCommandSession session = Window(document, r => r.Tag = "WWWWWWWW");

            Run(session, "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal("WWWWWWWW", definition.Tag);
            Assert.Equal("i", definition.TextString);
            Assert.Equal(height, definition.Height, 4);
            Assert.Equal(widthFactor, definition.WidthFactor, 4);
        }

        [Fact]
        public void AMultilineDefinition_ShowsItsLinesWithTheirBreaks_AndWritesThemBack()
        {
            CadDocument document = Blank();
            Run(Session(document), "-ATTDEF", "M", Enter, "ML", "mp", "line1", "line2", Enter, P(0, 10), P(20, 8));
            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.True(definition.IsMTextAttributeDefinition);
            string filled = null;
            CadCommandSession session = Window(document, r =>
            {
                filled = r.Default;
                r.Default = "one\\Ptwo\nthree";
            });

            Run(session, "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal("line1\\Pline2", filled);
            Assert.Equal("one\\Ptwo\\Pthree", definition.MTextAttributeDefinition.Contents);
            Assert.True(document.Undo());
            Assert.Equal(
                "line1\\Pline2",
                ((DxfAttributeDefinition)document.FindEntity(definition.Handle)).MTextAttributeDefinition.Contents
            );
        }

        [Fact]
        public void AMultilineDefinition_WithNoWindow_AsksForEachNextLine_AsAutoCadDoes()
        {
            CadDocument document = Blank();
            Run(Session(document), "-ATTDEF", "M", Enter, "ML", "mp", "line1", "line2", Enter, P(0, 10), P(20, 8));
            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { definition.Handle }, Enter, Enter);

            Assert.Equal("Enter attribute default value <line1 line2>:", session.PromptText);
            Run(session, "n1");
            Assert.Equal("Enter next line:", session.PromptText);
            Run(session, "n 2", Enter);

            Assert.Equal("n1\\Pn 2", definition.MTextAttributeDefinition.Contents);
        }

        [Fact]
        public void ADefaultWithAField_ShowsItsWords_KeepsTheFieldUntouched_AndLosesItWhereTypedOver()
        {
            CadDocument document = Blank();
            Run(Session(document), "-ATTDEF", Enter, "F", "", "%<\\AcVar Filename \\f \"%tc4\">%", P(0, 0), "2.5", "0");
            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.True(CadFields.Has(definition));
            string words = definition.TextString;
            string filled = null;

            Run(Window(document, r =>
                {
                    filled = r.Default;
                    r.Prompt = "File";
                }), "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.Equal(words, filled);
            Assert.DoesNotContain("%<", filled);
            Assert.Equal("File", definition.Prompt);
            Assert.True(CadFields.Has(definition));

            Run(Window(document, r => r.Default = "plain"), "TEXTEDIT", new[] { definition.Handle }, Enter);

            Assert.False(CadFields.Has(definition));
            Assert.Equal("plain", definition.TextString);
        }

        [Fact]
        public void AFieldPutInTheDefault_IsMadeAField()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Definition(document);

            Run(
                Window(document, r => r.Default = "%<\\AcVar Filename \\f \"%tc4\">%"),
                "TEXTEDIT",
                new[] { definition.Handle },
                Enter
            );

            Assert.True(CadFields.Has(definition));
            Assert.DoesNotContain("%<", definition.TextString);
        }
    }
}
