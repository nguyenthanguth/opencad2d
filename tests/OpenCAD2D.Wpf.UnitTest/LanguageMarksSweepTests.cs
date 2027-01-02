using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What no other check of the marks walks: the palette of Properties over objects of several kinds, Drawing Properties,
    /// the lines of a selection filter and the reasons of PURGE for an object in use.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageMarksSweepTests
    {
        private static void InTheMarks(Action<MainViewModel> body)
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                Exception failure = null;
                Thread thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        _ = PackUriHelper.UriSchemePack;
                        LanguageMarks.Load();
                        CadUiLanguage.Use(LanguageMarks.Language);
                        var model = new MainViewModel { ShowMissingShx = null };
                        Assert.True(model.Open(room));
                        body(model);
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
        }

        private static void Lay(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static string[] Words(IEnumerable<string> found) =>
            found
                .Select(line => line.Substring(line.IndexOf(": ", StringComparison.Ordinal) + 2))
                .Distinct()
                .OrderBy(w => w, StringComparer.Ordinal)
                .ToArray();

        private static void Marked(IEnumerable<string> texts)
        {
            string[] bare = texts.Where(t => !CadUiLanguage.Show(t).Contains("⟦")).ToArray();
            Assert.True(bare.Length == 0, string.Join(Environment.NewLine, bare));
        }

        [Fact]
        public void DrawingPropertiesNamesItsRowsByKey() =>
            InTheMarks(model =>
            {
                DrawingPropertiesViewModel asked = null;
                model.ShowDrawingProperties = dialog =>
                {
                    asked = dialog;
                    return false;
                };
                model.Execute("DWGPROPS");
                Assert.NotNull(asked);

                Marked(
                    asked
                        .Request.General.Select(p => p.Key)
                        .Concat(asked.Request.Statistics.Select(p => p.Key))
                        .Concat(new[] { asked.Request.WindowTitle })
                );
            });

        [Fact]
        public void TheLinesAndTheChoicesOfASelectionFilterAreByKey()
        {
            InTheMarks(model =>
            {
                Marked(new[] { new CadFilterLine(CadFilterProperty.Layer, "WALLS").Text });
                Marked(new[] { new CadFilterLine(CadFilterProperty.ArcCenter, "0,0,0", "=", "=", "=").Text });
                Marked(
                    CadSelectionFilter.Choices.Where(c => c.Property == CadFilterProperty.Layer).Select(c => c.Name)
                );
            });
        }

        [Fact]
        public void TheSymbolsTheOrientationsAndTheCategoriesAreByKey() =>
            InTheMarks(model =>
            {
                Marked("jrifbagceund".Select(CadGdtGlyphs.NameOf));
                Marked(CadFieldRequest.CategoryNames);
                Marked(CadTiledViewports.StandardNames);
            });

        [Fact]
        public void ThePropertiesPaletteOverAKindSaysItsListByKey() =>
            InTheMarks(model =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    model.Execute("SELECT");
                    model.Execute("ALL");
                    model.Execute("");
                    model.Execute("PROPERTIES");
                    Lay(workspace, 1920, 1080);
                    Assert.NotEmpty(model.SelectionKinds);
                    Marked(model.SelectionKinds);
                    string[] found = LanguageMarks.Unmarked(workspace).Where(f => f.Contains("All (")).ToArray();
                    Assert.True(found.Length == 0, string.Join(Environment.NewLine, found));
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });

        [Fact]
        public void VariesIsTypedOverInTheLanguageShownAndGoesBackAsTheEnginesWord() =>
            InTheMarks(model =>
            {
                var converter = (System.Windows.Data.IValueConverter)
                    new CadWorkspace { DataContext = model }.Resources["Varies"];
                object shown = converter.Convert(CadPropertyRow.VariesText, typeof(string), null, null);

                Assert.Equal("⟦*VARIES*⟧", shown);
                Assert.Equal(CadPropertyRow.VariesText, converter.ConvertBack(shown, typeof(string), null, null));
                Assert.Equal("12", converter.ConvertBack("12", typeof(string), null, null));
            });

        [Theory]
        [InlineData("ISOPLANE")]
        [InlineData("-INPUTSEARCHOPTIONS")]
        public void TheKeywordsOfACommandAreNoTextsOfTheLanguageFiles(string command) =>
            InTheMarks(model =>
            {
                model.Execute(command);
                CadPrompt prompt = model.Document == null ? null : model.Session.Prompt;

                Assert.NotEmpty(prompt.Keywords);
                Assert.All(prompt.Keywords, keyword => Assert.False(CadTexts.HasSource(keyword), keyword));
            });

        [Fact]
        public void AChoiceTypedAsItIsShownGoesBackAsTheEnginesWord() =>
            InTheMarks(model =>
            {
                string taken = null;
                string left = CadTexts.Get("cmd.properties.left");
                var row = new PropertyRowViewModel(
                    new CadPropertyRow("Row", "Right", false),
                    new[] { left, "Right" },
                    (r, text) =>
                    {
                        taken = text;
                        return true;
                    }
                );

                row.Value = "⟦Left⟧";

                Assert.Equal("Left", taken);
            });
    }
}
