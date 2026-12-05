using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The modal dialogs of the styles, BATTMAN and FIND are one undo step each, as AutoCAD's dialog commands are, whatever buttons
    /// were pressed in them; the New of the Multileader and Table Style dialogs adds its style on OK only; the Override of the
    /// Dimension Style Manager sets the overrides of the current style where no dimension is selected; Replace takes one match at
    /// a time. The dialogs are driven through their view models, with no window shown.
    /// </summary>
    public sealed class DialogsOneUndoStepTests
    {
        private static MainViewModel Opened(out CadDocument document)
        {
            var model = new MainViewModel();
            document = CadDocument.From(new DxfDatabase("AC1027"), "u10.dxf");
            model.OpenDocument(document);
            return model;
        }

        private static void Run(string command, MainViewModel model, Func<Window, bool?> drive)
        {
            Func<Window, bool?> shown = StyleDialogs.ShowModal;
            EventHandler<string> asks = (s, name) => StyleDialogs.Show(null, model, name);
            model.StyleDialogRequested += asks;
            StyleDialogs.ShowModal = drive;

            try
            {
                model.Execute(command);
            }
            finally
            {
                StyleDialogs.ShowModal = shown;
                model.StyleDialogRequested -= asks;
            }
        }

        [Fact]
        public void TheTextStyleDialog_NewApplySetCurrentAndApplyAgain_IsOneUndoStep_AndCancelAfterApplyKeepsIt()
        {
            OnSta(() =>
            {
                MainViewModel model = Opened(out CadDocument document);
                string before = document.Database.ToText();

                Run("STYLE", model, window =>
                {
                    var dialog = (TextStyleViewModel)window.DataContext;
                    dialog.AskName = (title, name) => name;
                    dialog.NewCommand.Execute(null);
                    dialog.WidthFactor = "0.5";
                    Assert.True(dialog.Apply());
                    Assert.True(dialog.SetCurrent());
                    dialog.WidthFactor = "0.8";
                    Assert.True(dialog.Apply());
                    return false;
                });

                Assert.Equal(0.8, document.Database.TextStyleTable["style1"].XScale, 9);
                Assert.Equal("style1", document.Database.Textstyle);
                string after = document.Database.ToText();

                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
                Assert.False(document.CanUndo);
                Assert.True(document.Redo());
                Assert.Equal(after, document.Database.ToText());
            });
        }

        [Fact]
        public void TheMultileaderStyleManager_NewAndSetCurrent_IsOneUndoStep()
        {
            OnSta(() =>
            {
                MainViewModel model = Opened(out CadDocument document);
                string before = document.Database.ToText();

                Run("MLEADERSTYLE", model, window =>
                {
                    var manager = (MLeaderStyleManagerViewModel)window.DataContext;
                    manager.AskName = ask => ask.Name;
                    manager.ShowEditor = editor => editor.Ok();
                    Assert.True(manager.New());
                    Assert.True(manager.SetCurrent());
                    return true;
                });

                Assert.NotNull(CadMLeaderStyleEditor.Find(document.Database, "Copy of Standard"));
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
                Assert.False(document.CanUndo);
            });
        }

        [Fact]
        public void TheTableStyleDialog_NewAndSetCurrent_IsOneUndoStep()
        {
            OnSta(() =>
            {
                MainViewModel model = Opened(out CadDocument document);
                string before = document.Database.ToText();

                Run("TABLESTYLE", model, window =>
                {
                    var manager = (TableStyleManagerViewModel)window.DataContext;
                    manager.AskNewStyle = (offered, names) => Tuple.Create(offered, "Standard");
                    manager.ShowModify = editor =>
                    {
                        editor.Ok();
                        return true;
                    };
                    manager.New();
                    manager.SetCurrent();
                    return true;
                });

                Assert.NotNull(CadTableStyleEditor.Find(document.Database, "Copy of Standard"));
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
                Assert.False(document.CanUndo);
            });
        }

        [Fact]
        public void TheDimensionStyleManager_NewAndSetCurrent_IsOneUndoStep()
        {
            OnSta(() =>
            {
                MainViewModel model = Opened(out CadDocument document);
                string before = document.Database.ToText();
                string made = null;

                Run("DIMSTYLE", model, window =>
                {
                    var manager = (DimStyleManagerViewModel)window.DataContext;
                    manager.AskName = ask => ask.Name;
                    manager.ShowEditor = editor => editor.Ok();
                    manager.NewCommand.Execute(null);
                    Assert.True(manager.SetCurrent());
                    made = manager.SelectedStyle.Name;
                    return true;
                });

                Assert.StartsWith("Copy of ", made);
                Assert.True(document.Database.DimStyleTable.Has(made));
                Assert.Equal(made, CadDimStyleEditor.Current(document.Database));
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
                Assert.False(document.CanUndo);
            });
        }

        [Fact]
        public void NewOfTheMultileaderStyleManager_AddsTheStyleOnOkOnly_NotWhenItsModifyDialogIsCancelled()
        {
            MainViewModel model = Opened(out CadDocument document);
            MLeaderStyleManagerViewModel manager = model.CreateMLeaderStyleManager();
            string before = document.Database.ToText();
            manager.AskName = ask => ask.Name;
            manager.ShowEditor = editor => false;

            Assert.False(manager.New());

            Assert.Equal(new[] { "Standard" }, manager.Styles.Select(s => s.Name));
            Assert.Null(CadMLeaderStyleEditor.Find(document.Database, "Copy of Standard"));
            Assert.Equal(before, document.Database.ToText());

            manager.ShowEditor = editor =>
            {
                editor.FieldsOf("Content").Single(f => f.Label == "Text height").Text = "3.5";
                return editor.Ok();
            };

            Assert.True(manager.New());

            Assert.Equal(new[] { "Copy of Standard", "Standard" }, manager.Styles.Select(s => s.Name));
            Assert.Equal(3.5, CadMLeaderStyleEditor.Find(document.Database, "Copy of Standard").TextHeight);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void NewOfTheMultileaderStyleManager_RefusesAnameWithAnAcadLetter_BeforeTheModifyDialogIsShown()
        {
            MainViewModel model = Opened(out CadDocument document);
            MLeaderStyleManagerViewModel manager = model.CreateMLeaderStyleManager();
            bool shown = false;
            manager.AskName = ask => "a<b";
            manager.ShowEditor = editor =>
            {
                shown = true;
                return true;
            };

            Assert.False(manager.New());

            Assert.False(shown);
            Assert.Contains("has a letter AutoCAD does not take", manager.Notice);
        }

        [Fact]
        public void NewOfTheTableStyleDialog_AddsTheStyleOnOkOnly_NotWhenItsDialogIsCancelled()
        {
            MainViewModel model = Opened(out CadDocument document);
            TableStyleManagerViewModel manager = model.CreateTableStyleManager();
            Assert.True(CadTableStyleEditor.AddStandard(document).Succeeded);
            string before = document.Database.ToText();
            manager.AskNewStyle = (offered, names) => Tuple.Create(offered, "Standard");
            manager.ShowModify = editor => false;

            manager.New();

            Assert.Equal(new[] { "Standard" }, manager.Styles.Select(s => s.Name));
            Assert.Null(CadTableStyleEditor.Find(document.Database, "Copy of Standard"));
            Assert.Equal(before, document.Database.ToText());

            manager.ShowModify = editor =>
            {
                editor.TextHeight = "3.5";
                editor.Ok();
                return true;
            };

            manager.New();

            Assert.Equal(new[] { "Copy of Standard", "Standard" }, manager.Styles.Select(s => s.Name));
            Assert.Equal(
                3.5,
                CadTableStyleEditor.Find(document.Database, "Copy of Standard").TextHeight(DxfRowType.DataRow)
            );

            // One undo takes the new style away and leaves the Standard that was there.
            Assert.True(document.Undo());
            Assert.Null(CadTableStyleEditor.Find(document.Database, "Copy of Standard"));
            Assert.NotNull(CadTableStyleEditor.Find(document.Database, "Standard"));
        }

        [Fact]
        public void BattmanApplyThenOk_IsOneUndoStep_AndCancelAfterApplyKeepsWhatWasApplied()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Attributed(folder);
                CadDocument document = model.Document;
                string before = document.Database.ToText();
                model.ShowBlockAttributeManager = manager =>
                {
                    manager.ShowEditor = editor =>
                    {
                        editor.Tag = "AXIS";
                        return editor.Ok();
                    };
                    manager.Selected = manager.Rows[0];
                    Assert.True(manager.Edit());
                    manager.Apply();
                    manager.Selected = manager.Rows[0];
                    manager.MoveDown();
                    manager.Close(CadDialogAction.Ok);
                    return true;
                };

                model.Execute("BATTMAN");

                Assert.Equal(
                    new[] { "LEVEL", "AXIS" },
                    document.Database.BlockTable["GB"].OfType<DxfAttributeDefinition>().Select(a => a.Tag)
                );
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());

                model.ShowBlockAttributeManager = manager =>
                {
                    manager.ShowEditor = editor =>
                    {
                        editor.Tag = "ZED";
                        return editor.Ok();
                    };
                    manager.Selected = manager.Rows[0];
                    Assert.True(manager.Edit());
                    manager.Apply();
                    manager.Selected = manager.Rows[1];
                    manager.Remove();
                    manager.Close(CadDialogAction.Cancel);
                    return true;
                };

                model.Execute("BATTMAN");

                Assert.Equal(
                    new[] { "ZED", "LEVEL" },
                    document.Database.BlockTable["GB"].OfType<DxfAttributeDefinition>().Select(a => a.Tag)
                );
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
            }
        }

        [Fact]
        public void FindAndReplace_EveryButtonPressed_IsOneUndoStep()
        {
            MainViewModel model = Opened(out CadDocument document);
            Text(model, "0,0", "AA BB AA");
            Text(model, "0,10", "CC");
            string before = document.Database.ToText();
            model.ShowFindReplace = dialog =>
            {
                dialog.FindWhat = "AA";
                dialog.ReplaceWith = "XX";
                Assert.True(dialog.Replace().Succeeded);
                Assert.True(dialog.ReplaceAll().Succeeded);
                dialog.FindWhat = "CC";
                dialog.ReplaceWith = "DD";
                Assert.True(dialog.Replace().Succeeded);
            };

            model.Execute("FIND");

            Assert.Equal(new[] { "XX BB XX", "DD" }, Texts(document));
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ReplaceAll_OfAWordNotInTheDrawing_MakesNoUndoStep()
        {
            MainViewModel model = Opened(out CadDocument document);
            Text(model, "0,0", "AA BB AA");
            string nextUndo = document.NextUndo?.Name;
            bool? ok = null;
            model.ShowFindReplace = dialog =>
            {
                dialog.FindWhat = "ZZZ";
                dialog.ReplaceWith = "XX";
                ok = dialog.ReplaceAll()?.Succeeded;
            };

            model.Execute("FIND");

            Assert.True(ok);
            Assert.Equal(nextUndo, document.NextUndo?.Name);
            Assert.NotEqual("FIND", document.NextUndo?.Name);
            Assert.Equal(new[] { "AA BB AA" }, Texts(document));
        }

        [Fact]
        public void Replace_ReplacesOneMatchAtATime_AndGoesPastTheTextItPut()
        {
            MainViewModel model = Opened(out CadDocument document);
            Text(model, "0,0", "AA BB AA");
            var seen = new List<string>();
            model.ShowFindReplace = dialog =>
            {
                dialog.FindWhat = "AA";
                dialog.ReplaceWith = "XX";
                Assert.True(dialog.Replace().Succeeded);
                seen.Add(string.Join("|", Texts(document)));
                Assert.Single(dialog.Results);
                Assert.True(dialog.Replace().Succeeded);
                seen.Add(string.Join("|", Texts(document)));
                Assert.Empty(dialog.Results);

                // XX replaced by XXY once; what it put is not replaced again.
                dialog.FindWhat = "XX";
                dialog.ReplaceWith = "XXY";
                Assert.True(dialog.Replace().Succeeded);
                seen.Add(string.Join("|", Texts(document)));
                Assert.True(dialog.Replace().Succeeded);
                seen.Add(string.Join("|", Texts(document)));
                Assert.Null(dialog.Replace());
                seen.Add(string.Join("|", Texts(document)));
            };

            model.Execute("FIND");

            Assert.Equal(new[] { "XX BB AA", "XX BB XX", "XXY BB XX", "XXY BB XXY", "XXY BB XXY" }, seen);
        }

        [Fact]
        public void OverrideOfTheDimensionStyleManager_WithNothingSelected_SetsTheOverridesOfTheCurrentStyle()
        {
            MainViewModel model = Opened(out CadDocument document);
            string current = CadDimStyleEditor.Current(document.Database);
            double styleText = document.Database.DimStyleTable[current].Dimtxt;
            DimStyleManagerViewModel manager = model.CreateDimStyleManager();
            Assert.DoesNotContain(manager.Styles, s => s.IsOverrides);
            string before = document.Database.ToText();

            DimStyleEditViewModel editor = manager.CreateOverride();
            Assert.StartsWith("OK sets the changes as overrides of the current style", editor.Notice);
            editor.Tab = "Text";
            editor.Fields.Single(f => f.Variable == "DIMTXT").Text = "7";
            Assert.True(editor.Ok());

            Assert.Equal(7.0, document.Database.Dimtxt);
            Assert.Equal(styleText, document.Database.DimStyleTable[current].Dimtxt);
            manager.Reload(current);
            int at = manager.Styles.ToList().FindIndex(s => s.IsCurrent);
            Assert.Equal("<style overrides>", manager.Styles[at + 1].Name);
            Assert.True(manager.Styles[at + 1].IsOverrides);
            manager.SelectedStyle = manager.Styles[at + 1];
            Assert.Contains("DIMTXT 7", manager.Description);
            Assert.Null(manager.CreateModify());
            Assert.False(manager.Delete());

            // Another style made current says so first; Cancel keeps the overrides, OK discards them.
            Assert.True(CadDimStyleEditor.Add(document, "OC_25", current, null).Succeeded);
            manager.Reload(current);
            manager.SelectedStyle = manager.Styles.Single(s => s.Name == "OC_25");
            int asked = 0;
            manager.ConfirmDiscardOverrides = () =>
            {
                asked++;
                return false;
            };
            Assert.False(manager.SetCurrent());
            Assert.Equal(7.0, document.Database.Dimtxt);
            manager.ConfirmDiscardOverrides = () =>
            {
                asked++;
                return true;
            };
            Assert.True(manager.SetCurrent());

            Assert.Equal(2, asked);
            Assert.Equal(styleText, document.Database.Dimtxt);
            Assert.DoesNotContain(manager.Styles, s => s.IsOverrides);
            Assert.NotEqual(before, document.Database.ToText());
        }

        [Fact]
        public void RibbonDimStyleBox_AsksBeforeDiscardingStyleOverrides_AndCancelKeepsThem()
        {
            var model = new MainViewModel();
            var document = CadDocument.From(CadTemplate.CreateMetric(), "ribbon-overrides.dxf");
            model.OpenDocument(document);
            string initial = CadDimStyleEditor.Current(document.Database);
            double styleText = document.Database.DimStyleTable[initial].Dimtxt;
            Assert.True(CadDimStyleEditor.Add(document, "OC_25", initial, null).Succeeded);

            // Create a style override (DIMTXT = 7).
            model.Execute("DIMTXT");
            model.Execute("7");
            Assert.NotEmpty(CadDimStyleEditor.Overrides(document.Database));
            Assert.Equal(7.0, document.Database.Dimtxt);

            // Cancel keeps the current style and its overrides intact.
            int asked = 0;
            model.ConfirmDiscardDimStyleOverrides = () =>
            {
                asked++;
                return false;
            };
            model.CurrentDimStyle = "OC_25";

            Assert.Equal(1, asked);
            Assert.Equal(initial, model.CurrentDimStyle);
            Assert.Equal(7.0, document.Database.Dimtxt);
            Assert.NotEmpty(CadDimStyleEditor.Overrides(document.Database));

            // Confirming switches to OC_25 and discards overrides (matching AutoCAD -DIMSTYLE Restore).
            model.ConfirmDiscardDimStyleOverrides = () =>
            {
                asked++;
                return true;
            };
            model.CurrentDimStyle = "OC_25";

            Assert.Equal(2, asked);
            Assert.Equal("OC_25", model.CurrentDimStyle);
            Assert.Equal(styleText, document.Database.Dimtxt);
            Assert.Empty(CadDimStyleEditor.Overrides(document.Database));

            // Restyling a selected dimension does not change $DIMSTYLE or ask about overrides.
            model.Execute("DIMALIGNED");
            model.Execute("0,0");
            model.Execute("10,0");
            model.Execute("5,5");
            DxfDimension dim = document.ModelSpace.Block.OfType<DxfDimension>().Last();
            Assert.Equal("OC_25", dim.DimensionStyleName);
            model.Execute("DIMTXT");
            model.Execute("9");
            document.Selection.Set(new[] { dim.Handle });
            int askedBeforeSelect = asked;

            model.CurrentDimStyle = initial;

            Assert.Equal(askedBeforeSelect, asked);
            Assert.Equal(initial, dim.DimensionStyleName);
            Assert.Equal("OC_25", CadDimStyleEditor.Current(document.Database));
            Assert.Equal(9.0, document.Database.Dimtxt);
        }

        [Fact]
        public void ADrawingMadeFromTheTemplate_HasNoStyleOverrides_UntilADimensionVariableIsTyped()
        {
            var model = new MainViewModel();
            var document = CadDocument.From(CadTemplate.CreateMetric(), "template.dxf");
            model.OpenDocument(document);
            DimStyleManagerViewModel manager = model.CreateDimStyleManager();

            Assert.Empty(CadDimStyleEditor.Overrides(document.Database));
            Assert.DoesNotContain(manager.Styles, s => s.IsOverrides);

            model.Execute("DIMTXT");
            model.Execute("7");

            Assert.Equal(
                new[] { "DIMTXT" },
                CadDimStyleEditor.Overrides(document.Database).Select(o => o.Key.ToUpperInvariant())
            );
            Assert.Contains(model.CreateDimStyleManager().Styles, s => s.IsOverrides);
        }

        [Fact]
        public void OverrideTwice_OpensOnTheValuesInForce_AndTypingTheStyleValueBackRemovesTheOverride()
        {
            MainViewModel model = Opened(out CadDocument document);
            string current = CadDimStyleEditor.Current(document.Database);
            double styleText = document.Database.DimStyleTable[current].Dimtxt;
            DimStyleManagerViewModel manager = model.CreateDimStyleManager();

            DimStyleEditViewModel first = manager.CreateOverride();
            first.Tab = "Text";
            first.Fields.Single(f => f.Variable == "DIMTXT").Text = "7";
            Assert.True(first.Ok());

            DimStyleEditViewModel second = manager.CreateOverride();
            second.Tab = "Text";
            DimFieldViewModel field = second.Fields.Single(f => f.Variable == "DIMTXT");
            Assert.Equal(7.0, double.Parse(field.Text, System.Globalization.CultureInfo.InvariantCulture));
            field.Text = styleText.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(second.Ok());

            Assert.Equal(styleText, document.Database.Dimtxt);
            Assert.Empty(CadDimStyleEditor.Overrides(document.Database));
            Assert.DoesNotContain(model.CreateDimStyleManager().Styles, s => s.IsOverrides);
        }

        [Fact]
        public void OverrideCountsOnlyTheDimensionsOfTheSelection_ThreeTextsSelectedIsOverrideMode()
        {
            MainViewModel model = Opened(out CadDocument document);
            Text(model, "0,0", "AA");
            Text(model, "0,10", "BB");
            Text(model, "0,20", "CC");
            document.Selection.Add(document.ModelSpace.Block.OfType<DxfDBText>().Select(t => t.Handle).ToList());
            Assert.Equal(3, document.Selection.Handles.Count());
            DimStyleManagerViewModel manager = model.CreateDimStyleManager();

            DimStyleEditViewModel editor = manager.CreateOverride();
            Assert.StartsWith("OK sets the changes as overrides of the current style", editor.Notice);
            editor.Tab = "Text";
            editor.Fields.Single(f => f.Variable == "DIMTXT").Text = "7";
            Assert.True(editor.Ok());

            Assert.Equal(7.0, document.Database.Dimtxt);
        }

        [Fact]
        public void ARefusedNewOfTheMultileaderStyleManager_LeavesNoStyleNoStepAndTheDrawingUnmodified()
        {
            MainViewModel model = Opened(out CadDocument document);
            MLeaderStyleManagerViewModel manager = model.CreateMLeaderStyleManager();
            string before = document.Database.ToText();
            bool canUndo = document.CanUndo;
            bool modified = document.IsModified;
            string nextUndo = document.NextUndo?.Name;
            manager.AskName = ask => ask.Name;
            manager.ShowEditor = editor =>
            {
                // A text style the drawing has not makes Apply refuse after Add made the style.
                editor.Settings.TextStyle = "NoSuchTextStyle";
                Assert.False(editor.Ok());
                Assert.NotEqual(string.Empty, editor.Notice);
                return false;
            };

            Assert.False(manager.New());

            Assert.Null(CadMLeaderStyleEditor.Find(document.Database, "Copy of Standard"));
            Assert.Equal(canUndo, document.CanUndo);
            Assert.Equal(nextUndo, document.NextUndo?.Name);
            Assert.Equal(modified, document.IsModified);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ARefusedSecondApplyOfBattman_IsTakenBackAlone_AndTheDialogGoesOn()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Attributed(folder);
                CadDocument document = model.Document;
                string before = document.Database.ToText();
                model.ShowBlockAttributeManager = manager =>
                {
                    manager.ShowEditor = editor =>
                    {
                        editor.Tag = "AXIS";
                        return editor.Ok();
                    };
                    manager.Selected = manager.Rows[0];
                    Assert.True(manager.Edit());
                    manager.Apply();

                    // A text style the drawing has not makes the write throw: that Apply is taken back, the first stays.
                    manager.Request.Rows[1].TextStyle = "NoSuchTextStyle";
                    manager.Apply();
                    manager.Request.Rows[1].TextStyle = null;
                    manager.Request.Rows[1].Prompt = "Level of the floor";
                    manager.Apply();
                    manager.Close(CadDialogAction.Ok);
                    return true;
                };

                model.Execute("BATTMAN");

                DxfAttributeDefinition[] definitions = document
                    .Database.BlockTable["GB"]
                    .OfType<DxfAttributeDefinition>()
                    .ToArray();
                Assert.Equal(new[] { "AXIS", "LEVEL" }, definitions.Select(d => d.Tag));
                Assert.Equal("Level of the floor", definitions[1].Prompt);
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
            }
        }

        [Fact]
        public void AFailedEditIsNotAStepOfTheDialogItWasMadeIn_ParameterNamesStayWhereTheMessageNeedsThem()
        {
            Assert.DoesNotContain(
                "Parameter",
                CadEditResult.Fail(new ArgumentException("A name cannot have a letter.", "value")).Message
            );
            Assert.Contains("value", CadEditResult.Fail(new ArgumentNullException("value")).Message);
            Assert.Contains("value", CadEditResult.Fail(new ArgumentOutOfRangeException("value")).Message);
            Assert.Contains("value", CadEditResult.Fail(new ArgumentException(null, "value")).Message);
        }

        [Fact]
        public void ATextStyleNameTheDrawingRefuses_ShowsNoDotNetParameterTail()
        {
            MainViewModel model = Opened(out _);
            TextStyleViewModel dialog = model.CreateTextStyle();

            Assert.False(dialog.New("a<b"));

            Assert.DoesNotContain("Parameter name", dialog.Notice);
            Assert.DoesNotContain("Parameter '", dialog.Notice);
            Assert.StartsWith("A name cannot have a control character", dialog.Notice);
            Assert.False(dialog.Notice.EndsWith("\n", StringComparison.Ordinal));
            Assert.DoesNotContain("\n", dialog.Notice);
        }

        [Fact]
        public void TheWidthFactorOfATextStyle_IsFrom0Point01To100_AsAutoCadTakesIt()
        {
            MainViewModel model = Opened(out CadDocument document);
            TextStyleViewModel dialog = model.CreateTextStyle();

            foreach (string wrong in new[] { "0.005", "1000", "100.5", "0", "-1" })
            {
                dialog.WidthFactor = wrong;
                Assert.False(dialog.Apply());
                Assert.Equal("Invalid Width Factor, please enter a new value.", dialog.Notice);
            }

            Assert.Equal(1.0, document.Database.TextStyleTable["Standard"].XScale, 9);

            foreach (string right in new[] { "0.01", "100" })
            {
                dialog.WidthFactor = right;
                Assert.True(dialog.Apply());
            }

            Assert.Equal(100.0, document.Database.TextStyleTable["Standard"].XScale, 9);
            Assert.False(CadTextStyleEditor.Apply(document, "Standard", Settings(document, 1000.0)).Succeeded);
        }

        [Fact]
        public void ATextHeightOfNoughtOrLess_IsRefusedInTheAttributeDialogs_InAutoCadsWords()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Attributed(folder);
                CadDocument document = model.Document;
                string handle = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
                string words = "Text height must be set to a positive value.";

                // BATTMAN's Edit Attribute.
                model.ShowBlockAttributeManager = manager =>
                {
                    manager.ShowEditor = editor =>
                    {
                        editor.Height = "0";
                        Assert.False(editor.Ok());
                        Assert.Equal(words, editor.Message);
                        return false;
                    };
                    manager.Selected = manager.Rows[0];
                    manager.Edit();
                    manager.Close(CadDialogAction.Cancel);
                    return true;
                };
                model.Execute("BATTMAN");

                // The Enhanced Attribute Editor: the words in the dialog, nothing on the command line, nothing written.
                string before = document.Database.ToText();
                int lines = model.History.Count;
                AttributeEditorViewModel shown = null;
                model.ShowAttributeEditor = editor =>
                {
                    shown = editor;
                    editor.Rows[0].Height = "-2";
                    editor.Apply();
                    Assert.Equal(words, editor.Message);
                    Assert.True(editor.HasMessage);
                    Assert.False(editor.TryClose(CadDialogAction.Ok));
                    editor.Rows[0].Height = "3";
                    Assert.True(editor.TryClose(CadDialogAction.Ok));
                    Assert.Equal(string.Empty, editor.Message);
                    return true;
                };
                model.Execute("EATTEDIT");
                model.Session.FeedSelection(new[] { handle });

                Assert.NotNull(shown);
                Assert.DoesNotContain(words, model.History.Skip(lines));
                Assert.DoesNotContain("Value must be positive and nonzero.", model.History.Skip(lines));
                Assert.Equal(
                    3.0,
                    document
                        .ModelSpace.Block.OfType<DxfBlockReference>()
                        .Single()
                        .AttributeCollection.Cast<DxfAttributeReference>()
                        .First()
                        .Height,
                    9
                );
                Assert.NotEqual(before, document.Database.ToText());
            }
        }

        private static CadTextStyleSettings Settings(CadDocument document, double width)
        {
            CadTextStyleSettings settings = CadTextStyleSettings.Of(document.Database.TextStyleTable["Standard"]);
            settings.WidthFactor = width;
            return settings;
        }

        private static void Text(MainViewModel model, string at, string words)
        {
            model.Execute("TEXT");
            model.Execute(at);
            model.Execute("2.5");
            model.Execute("0");
            model.Execute(words);
            model.Execute(string.Empty);
        }

        private static IEnumerable<string> Texts(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfDBText>().Select(t => t.TextString);

        /// <summary>A drawing with a block GB of two attribute definitions, GRID and LEVEL, and one INSERT of it.</summary>
        private static MainViewModel Attributed(TestFolder folder)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(100, 100, 0), new GeoVector3(0, 0, 1), 10.0));
            database.ModelSpace.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(100, 100, 0), "A", "GRID", "Grid letter", null)
            );
            database.ModelSpace.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(100, 90, 0), "1", "LEVEL", "Level", null)
            );
            var model = new MainViewModel();
            Assert.True(model.Open(folder.WriteText("attributed.dxf", database.ToText())));
            model.ShowBlockDefinition = dialog =>
            {
                dialog.Name = "GB";
                dialog.BaseX = "100";
                dialog.BaseY = "70";
                dialog.Close(CadDialogAction.Ok);
                return true;
            };
            model.Execute("SELECTALL");
            model.Execute("B");
            return model;
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception e)
                {
                    failure = e;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(failure);
        }
    }
}
