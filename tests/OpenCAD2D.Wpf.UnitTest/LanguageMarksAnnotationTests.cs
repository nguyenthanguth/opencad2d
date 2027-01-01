using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The windows of annotation, of layers, properties and selection, and the Properties palette, off the screen, in the
    /// made-up language: every text shown comes from a key.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageMarksAnnotationTests
    {
        private static readonly string[] Dialogs =
        {
            "spell",
            "spell-settings",
            "rename",
            "lweight",
            "filter",
            "find",
            "layerstate-new",
            "ptype",
            "linetype",
            "linetype-load",
            "select-linetype",
            "hatch",
            "hatch-gradient",
            "hatch-user",
            "hatch-solid",
            "field",
            "purge",
            "purge-nonpurgeable",
            "layerstate",
            "qleader",
            "qleader-line",
            "qleader-attach",
            "tolerance",
            "tolerance-full",
            "gdtsymbol",
            "gdtmaterial",
            "matchprop",
            "style",
            "style-new",
            "dimstyle",
            "dimstyle-new",
            "dimstyle-modify",
            "dimstyle-modify:Symbols and arrows",
            "dimstyle-modify:Text",
            "dimstyle-modify:Fit",
            "dimstyle-modify:Primary units",
            "dimstyle-modify:Alternate units",
            "dimstyle-modify:Tolerances",
            "dimstyle-override",
            "dimstyle-compare",
            "mleaderstyle",
            "mleaderstyle-modify",
            "mleaderstyle-modify:Leader Structure",
            "mleaderstyle-modify:Content",
        };

        // What a drawing, a file or AutoCAD names, which no language changes.
        private static readonly Regex Names = new Regex(
            @"^(WALLS|COLUMNS|GRID|Defpoints|Standard|Annotative|ISO-25|ByLayer|ByBlock|Continuous|0|txt|"
                + @"DASHDOT|GAS_LINE|acad\.lin|acadiso\.lin|.*\.(shx|ttf|lin|pat|mln|dxf|dwg)|ANSI\d+|AR-[A-Z0-9]+|"
                + @"SOLID|[A-Z_]{3,}|DIM[A-Z]+(, DIM[A-Z]+)*|Arial|Closed filled|Inter.*|<style overrides>|"
                + @"\d+(\.\d+)? mm|\d+:\d+|DIM[A-Z0-9]+( · DIM[A-Z0-9]+)*|DIMGAP<0|DIMPOST \\X|True|False)$"
        );

        // What other bundles word, and what a file or the screenshot's own sample holds, by the dialog that shows it.
        private static readonly (string Dialog, string Pattern)[] Elsewhere =
        {
            // The mode Find Non-Purgeable Items, which opens in every language: the engine's reasons and the object it names,
            // of the Purge command, still in the to-do list.
            ("purge-nonpurgeable", @"^(Layer WALLS|Layer WALLS is the current layer\.|Used by \d+ objects in .*\.)$"),
            // The fields' names and date formats: the engine's fields.
            ("field", @"."),
            // The filter's lines and names: the engine's selection filters.
            ("filter", @"^(Layer|Object|\*unnamed|(Layer|Object) +=.*)$"),
            // RENAME's kinds and SPELL's status: the engine's commands.
            ("rename", @"."),
            ("spell", @"^(Entire drawing|Spelling check complete\.)$"),
            // PURGE's kinds of objects and the name of the state no drawing is as: the engine's commands.
            ("purge", @"^[A-Z][a-z]+( [A-Z]?[a-z]+)?$"),
            ("purge-nonpurgeable", @"^[A-Z][a-z]+( [A-Z]?[a-z]+)?$"),
            ("layerstate", @"\*UNSAVED\*"),
            // The descriptions of linetypes and of hatch patterns, as their files hold them.
            ("linetype", @"."),
            ("linetype-load", @"."),
            ("select-linetype", @"^Solid line$"),
            ("hatch", @"^ANSI Iron, Brick, Stone masonry$"),
            // The symbols' names: the engine's glyphs.
            ("gdtsymbol", @"."),
            ("tolerance", @"^Blank$"),
            ("tolerance-full", @"^(Flatness|Position)$"),
            // The names of the samples the screenshot's maker gives its own windows.
            ("style-new", @"^New Text Style$"),
            ("dimstyle-new", @"^Create New Dimension Style$"),
        };

        private static void Lay(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        // A new view model over the room: a command one dialog leaves running keeps the next from opening.
        private static MainViewModel Opened(string room)
        {
            var model = new MainViewModel { ShowMissingShx = null };
            Assert.True(model.Open(room));
            return model;
        }

        private static void InTheMarks(Action<string> body)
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
                        body(room);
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

        // The dialog as --dialog makes it for a screenshot, never shown; null where the drawing lacks what it is made of.
        private static FrameworkElement Dialog(MainViewModel model, string name)
        {
            string run = null;

            if (CadAppDialogs.Knows(name))
            {
                return CadAppDialogs.TryCreate(model, name, ref run, out _, out FrameworkElement made) ? made : null;
            }

            if (name == "ptype")
            {
                return new PointStyleWindow(model.CreatePointStyle()).Body;
            }

            foreach (string maker in new[] { "LinetypeOrHatchDialog", "BlockDialog", "ManagerDialog", "StyleDialog" })
            {
                var arguments = new object[] { model, name, null, null, null };

                if (
                    (bool)
                        typeof(CadAppHost)
                            .GetMethod(maker, BindingFlags.NonPublic | BindingFlags.Static)
                            .Invoke(null, arguments)
                )
                {
                    return (FrameworkElement)arguments[4];
                }
            }

            return null;
        }

        private static IEnumerable<string> Unnamed(IEnumerable<string> found, string dialog = null) =>
            found.Where(line =>
            {
                string words = line.Substring(line.IndexOf(": ", StringComparison.Ordinal) + 2);
                return !Names.IsMatch(words)
                    && !Elsewhere.Any(e => e.Dialog == dialog && Regex.IsMatch(words, e.Pattern));
            });

        [Fact]
        public void TheDialogsOfAnnotationLayersAndSelectionSayTheirTextsByKey() =>
            InTheMarks(room =>
            {
                var found = new SortedSet<string>(StringComparer.Ordinal);

                foreach (string name in Dialogs)
                {
                    MainViewModel model = Opened(room);
                    FrameworkElement root;

                    try
                    {
                        root = Dialog(model, name);
                    }
                    catch (TargetInvocationException exception)
                    {
                        found.Add(name + ": " + exception.InnerException.Message);
                        continue;
                    }

                    if (root == null)
                    {
                        found.Add(name + ": not made");
                        continue;
                    }

                    Lay(root, 1100, 800);
                    found.UnionWith(Unnamed(LanguageMarks.Unmarked(root), name).Select(line => name + " | " + line));
                }

                Assert.True(found.Count == 0, found.Count + "\n" + string.Join(Environment.NewLine, found));
            });

        [Fact]
        public void YesNoAndNoneAreTakenAsTheyAreShownAndAsEnglish() =>
            InTheMarks(_ =>
            {
                string taken = null;

                string Typed(string value, string typed, IReadOnlyList<string> options = null)
                {
                    var row = new PropertyRowViewModel(new CadPropertyRow("Row", value, false), options, (r, text) =>
                    {
                        taken = text;
                        return true;
                    });
                    row.Value = typed;
                    return taken;
                }

                string none = CadTexts.Get("cmd.properties.none");
                Assert.Equal("None", Typed("Red", "⟦None⟧", new[] { none, "Red" }));
                Assert.Equal("Yes", Typed(CadTexts.Get("cmd.properties.no"), "⟦yes⟧"));
                Assert.Equal("Yes", Typed(CadTexts.Get("cmd.properties.no"), "Yes"));
                Assert.Equal("Red", Typed(none, "Red"));

                // Words the drawing holds are the user's: what is typed over them is kept as typed.
                Assert.Equal("⟦No⟧", Typed("No", "⟦No⟧"));
                Assert.Equal("⟦Yes⟧", Typed("A note", "⟦Yes⟧"));
            });

        [Fact]
        public void ThePropertiesPaletteSaysItsRowsByKey() =>
            InTheMarks(room =>
            {
                MainViewModel model = Opened(room);
                var found = new SortedSet<string>(StringComparer.Ordinal);
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    var handles = model
                        .Document.Database.ModelSpace.Cast<GeometryHelper.Dxf.DxfEntity>()
                        .Select(e => e.Handle)
                        .ToList();

                    // Nothing, each object of the room, and all of them.
                    var selections = new List<IReadOnlyList<string>> { Array.Empty<string>(), handles };
                    selections.AddRange(handles.Select(h => (IReadOnlyList<string>)new[] { h }));

                    foreach (IReadOnlyList<string> selection in selections)
                    {
                        model.Document.Selection.Set(selection);
                        Lay(workspace, 1920, 2400);
                        var holder = (FrameworkElement)workspace.FindName("PropertiesHolder");
                        found.UnionWith(Unnamed(LanguageMarks.Unmarked(holder)));
                    }
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }

                Assert.True(found.Count == 0, found.Count + "\n" + string.Join(Environment.NewLine, found));
            });
    }
}
