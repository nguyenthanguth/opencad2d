using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>What the review of C89 found: lists, titles, rows and cut texts the marks of the windows did not reach.</summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageMarksAnnotationReviewTests
    {
        private static void Lay(FrameworkElement element, double width = 1100, double height = 800)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        /// <summary>
        /// A row that differs (*VARIES*) is no row that holds Yes or No: a text typed into it, or a name picked from its
        /// list, that reads as one of them in the language shown is the user's and is written as it is.
        /// </summary>
        [Fact]
        public void WhatReadsAsYesOrNoneIsTheUsersWhereTheRowDoesNotOfferTheWord()
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    LanguageMarks.Load();
                    CadUiLanguage.Use(LanguageMarks.Language);
                    string taken = null;

                    string Typed(string value, string typed, IReadOnlyList<string> options = null)
                    {
                        var row = new PropertyRowViewModel(
                            new CadPropertyRow("Row", value, false),
                            options,
                            (r, text) =>
                            {
                                taken = text;
                                return true;
                            }
                        );
                        row.Value = typed;
                        return taken;
                    }

                    string varies = CadTexts.Get("prop.properties.varies");
                    string none = CadTexts.Get("cmd.properties.none");
                    string yes = CadTexts.Get("cmd.properties.yes");

                    // The contents of two texts that differ, and a layer the user named as the word is shown.
                    Assert.Equal("⟦Yes⟧", Typed(varies, "⟦Yes⟧"));
                    Assert.Equal("⟦Yes⟧", Typed(varies, "⟦Yes⟧", new[] { "0", "⟦Yes⟧" }));
                    Assert.Equal("⟦None⟧", Typed("0", "⟦None⟧", new[] { none, "0", "⟦None⟧" }));

                    // A row that differs and offers the word takes it as shown.
                    Assert.Equal("Yes", Typed(varies, "⟦Yes⟧", new[] { yes, "No" }));
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    LanguageMarks.Unload();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }

        private static void OnStaInTheMarks(Action body)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    LanguageMarks.Load();
                    CadUiLanguage.Use(LanguageMarks.Language);
                    body();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    LanguageMarks.Unload();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }

        private static void Said(string text) => Assert.StartsWith("⟦", CadUiLanguage.Show(text));

        /// <summary>The root of the Layer manager's filter tree, All, is shown in the language chosen.</summary>
        [Fact]
        public void TheFilterTreeOfTheLayerManagerSaysAllByKey() =>
            OnStaInTheMarks(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { ShowMissingShx = null };
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                    var window = new LayerManagerWindow(model.CreateLayerManager());
                    Lay(window.Body, 1300, 700);

                    Assert.DoesNotContain(LanguageMarks.Unmarked(window.Body), line =>
                        line.EndsWith(": All", StringComparison.Ordinal)
                    );
                }
            });

        /// <summary>
        /// The windows no bundle owns whose view models stand in files of several: Rename, Lineweight Settings and the
        /// Multiline Style dialogs say their titles and messages by key.
        /// </summary>
        [Fact]
        public void RenameLineweightAndMultilineStyleSayTheirTextsByKey() =>
            OnStaInTheMarks(() =>
            {
                var model = new MainViewModel { ShowMissingShx = null };
                model.NewDrawing();
                Exception inside = null;
                var rename = new RenameViewModel(
                    new CadRenameRequest(
                        model.Document,
                        new Dictionary<string, IReadOnlyList<string>> { ["Layers"] = new[] { "A", "B" } }
                    )
                );
                Assert.False(rename.RenameTo());
                Said(rename.Message);
                rename.OldName = "zz";
                Assert.False(rename.RenameTo());
                Said(rename.Message);
                rename.Item = "A";
                rename.NewName = "B";
                Assert.False(rename.RenameTo());
                Said(rename.Message);
                rename.NewName = "x<";
                Assert.False(rename.RenameTo());
                Said(rename.Message);

                var lineweight = new LineweightSettingsViewModel(
                    GeometryHelper.Dxf.DxfLineWeight.ByLineWeightDefault,
                    true,
                    false,
                    25,
                    1.0
                );
                Said(lineweight.Title);
                Said(lineweight.CurrentText);
                Said(lineweight.Items[2].Text);
                Assert.Equal("Current Lineweight: Default", lineweight.CurrentText);

                bool shown = false;
                model.ShowMlineStyle = dialog =>
                {
                    shown = true;

                    // What the hook throws the command would keep.
                    try
                    {
                        Said(dialog.PreviewCaption);
                        dialog.BeginRename();
                        Said(dialog.Message);
                        dialog.Delete();
                        Said(dialog.Message);
                        dialog.AskNewStyle = naming =>
                        {
                            naming.Name = "wall";
                            return true;
                        };
                        dialog.EditStyle = page =>
                        {
                            Said(page.Title);

                            while (page.Add()) { }

                            Said(page.Message);
                            page.StartAngle = "1";
                            Assert.False(page.TryAccept());
                            Said(page.Message);
                            return false;
                        };
                        dialog.New();
                    }
                    catch (Exception exception)
                    {
                        inside = exception;
                    }

                    return false;
                };
                model.Execute("MLSTYLE");
                Assert.True(shown);
                Assert.True(inside == null, inside?.ToString());
            });

        private static IEnumerable<T> Under<T>(DependencyObject root)
            where T : DependencyObject
        {
            var left = new Queue<DependencyObject>();
            var seen = new HashSet<DependencyObject>();
            left.Enqueue(root);

            while (left.Count > 0)
            {
                DependencyObject element = left.Dequeue();

                if (!seen.Add(element))
                {
                    continue;
                }

                if (element is T wanted)
                {
                    yield return wanted;
                }

                if (element is Visual)
                {
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                    {
                        left.Enqueue(VisualTreeHelper.GetChild(element, i));
                    }
                }

                foreach (DependencyObject child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
                {
                    left.Enqueue(child);
                }
            }
        }

        private static MainViewModel OpenedRoom(TestFolder folder)
        {
            var model = new MainViewModel { ShowMissingShx = null };
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        private static void Shows(FrameworkElement body, string text) =>
            Assert.Contains(Under<TextBlock>(body), block => block.Text == text);

        /// <summary>
        /// The lists whose items are no strings of the drop-down style: the properties of Quick Select, the contexts and the
        /// elements of Drawing Window Colors, the lineweights of Layer Translator's Edit Layer.
        /// </summary>
        [Fact]
        public void TheListsShowTheirTextsInTheLanguage() =>
            OnStaInTheMarks(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenedRoom(folder);
                    FrameworkElement quick = null;

                    // What the hook throws the command would keep: the window is checked after the command.
                    model.ShowQuickSelect = dialog =>
                    {
                        dialog.ObjectType = "Line";
                        quick = new QuickSelectWindow(dialog).Body;
                        Lay(quick);
                        return false;
                    };
                    model.Execute("QSELECT");
                    Shows(quick, "\u27e6Layer\u27e7");

                    GlobalSettingsViewModel settings = model.CreateGlobalSettings("Display");
                    settings.BeginDrawingWindowColors(null);
                    var colors = new DrawingWindowColorsWindow(settings);
                    Lay(colors.Body);
                    Shows(colors.Body, "\u27e62D model space\u27e7");
                    Shows(colors.Body, "\u27e6Uniform background\u27e7");

                    var layer = new TranslateLayerViewModel(model.Document, new CadTranslateLayer("A"), true, _ =>
                        false
                    );
                    var edit = new TranslateLayerWindow(layer);
                    Lay(edit.Body);
                    string weight = CadUiLanguage.Show(layer.SelectedWeight.Text);
                    Assert.StartsWith("\u27e6", weight);
                    Shows(edit.Body, weight);
                }
            });

        /// <summary>A text that is cut in a longer language has the whole of it at hand, or is not cut.</summary>
        [Fact]
        public void ATextCutShortIsReadWholeInItsToolTip() =>
            OnStaInTheMarks(() =>
            {
                void Headings(FrameworkElement body, ResourceDictionary resources, string key)
                {
                    var style = (Style)resources[key];
                    TextBlock[] heads = Under<TextBlock>(body)
                        .Where(b => b.Style != null && (b.Style == style || b.Style.BasedOn == style))
                        .Where(b => !string.IsNullOrEmpty(b.Text))
                        .ToArray();
                    Assert.NotEmpty(heads);
                    Assert.All(heads, b => Assert.StartsWith(b.Text.TrimEnd('\u27e7'), (string)b.ToolTip));
                }

                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenedRoom(folder);
                    var manager = new LayerManagerWindow(model.CreateLayerManager());
                    Lay(manager.Body, 1300, 700);
                    LayerManagerPanel panel = Under<LayerManagerPanel>(manager.Body).Single();
                    Headings(panel, panel.Resources, "HeadCell");

                    bool asked = false;
                    model.ShowLayerTranslator = dialog =>
                    {
                        var window = new LayerTranslatorWindow(dialog);
                        Lay((FrameworkElement)window.Content);
                        Headings((FrameworkElement)window.Content, window.Resources, "ColumnHead");
                        asked = true;
                        return false;
                    };
                    model.Execute("LAYTRANS");
                    Assert.True(asked);

                    var material = new GdtMaterialWindow(default);
                    TextBlock title = Under<TextBlock>(material).First(b => b.Text.Contains("Material Condition"));
                    Assert.NotEqual(TextTrimming.None, title.TextTrimming);
                    Assert.Equal(title.Text, title.ToolTip);
                }
            });

        /// <summary>The labels of Modify Multiline Style are as wide as their words, not held to the width of the English.</summary>
        [Fact]
        public void TheLabelsOfTheMultilineStyleAreNotHeldToAWidth() =>
            OnStaInTheMarks(() =>
            {
                var window = new MlineStyleEditWindow(
                    new MlineStyleEditViewModel(
                        "x",
                        new GeometryHelper.Dxf.DxfMlineStyleSettings(),
                        false,
                        new[] { "BYLAYER" }
                    )
                );
                var body = (FrameworkElement)window.Content;
                Lay(body);
                Assert.All(Under<TextBlock>(body).Where(b => b.Text.EndsWith(":\u27e7", StringComparison.Ordinal)), b =>
                    Assert.True(double.IsNaN(b.Width), b.Text)
                );
            });

        /// <summary>
        /// A point's three coordinates, Position X to Position Z, and Fit/Smooth of a polyline are labels of the language
        /// files, and the English they are found and edited by stays.
        /// </summary>
        [Fact]
        public void TheCoordinateRowsOfPropertiesSayTheirLabelsByKey() =>
            OnStaInTheMarks(() =>
            {
                var model = new MainViewModel { ShowMissingShx = null };
                model.NewDrawing();

                foreach (string line in new[] { "POINT", "5,5", "3DPOLY", "0,700", "100,700", "100,800", "" })
                {
                    model.Execute(line);
                }

                var labels = new List<string>();

                foreach (string handle in model.Document.CurrentSpace.Block.Select(e => e.Handle).ToList())
                {
                    model.Document.Selection.Set(new[] { handle });
                    labels.AddRange(model.PropertyGroups.SelectMany(g => g.Rows).Select(r => r.Label));
                }

                foreach (string english in new[] { "Position X", "Position Y", "Position Z", "Vertex X", "Fit/Smooth" })
                {
                    string label = Assert.Single(labels, l => l == english);
                    Assert.StartsWith("\u27e6", CadUiLanguage.Show(label));
                }
            });
    }
}
