using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The windows of layouts, plot and views, and of sheet sets and publishing, off the screen, in the made-up language:
    /// every text shown comes from a key. With <c>C91_PICTURES</c> naming a folder each window is drawn there as well, in
    /// English or, where <c>C91_WORDS</c> is <c>long</c>, with every text half as long again.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageMarksLayoutTests
    {
        // What a drawing, a file, a sheet set or AutoCAD names, which no language changes: the samples' own names first.
        private static readonly Regex Names = new Regex(
            @"^(Layout\d|Model|Setup\d|Roof|Standard|STANDARD|ByLayer|None|World|\*.*\*|A\d+ (plan|sheet)|Plan|Sect|Cover|"
                + @".*\.(dwg|dxf|dst|dwt|pdf|png|jpg|log|pss|ctb|stb|shx|ttf|txt|zip|dsd)|[A-Za-z]:\\.*|\\\\.*|.*\\.*\\.*|"
                + @"(ISO|ANSI|ARCH|Letter|Legal|Tabloid|Super|Sun|XGA|VGA|Full HD|4K UHD).*|.*\((\d|\.| x )+ ?(MM|Inches|Pixels|mm)\)|"
                + @"AutoCAD \d{4}.*|OpenCAD2D.*|[A-Z_]{3,}( .*)?|[A-Z]+\d+|\d+(\.\d+)? ?(mm|px|MB|KB|B)|\d+:\d+|"
                + @"UCSICON \d|UCSVP|UCSORTHO|UCSFOLLOW|UCS[A-Z0-9]*|VIEWMODE|2D Wireframe|Inter.*|Arial|Segoe UI|Times New Roman)$"
        );

        private static readonly (string Window, string Pattern)[] Elsewhere =
        {
            // The sample sheet set of the screenshot's maker: its sheets, subsets, custom properties and headings.
            (
                "d-",
                @"^([A-Z]-\d+( - .*)?|Architectural|Structural|Details|Example Tower|S-\d+ .*|Checked By|Drawn By|Client|"
                    + @"Project Address|Northbank Developments|12 River Road, Riverside|Old issue|Pile layout|"
                    + @"A1 sheet, no title block|Drawn|Sheet No\.|Sheet Title|Plan and section|Quad|Level 2|Revision C)$"
            ),
            // The engine's refusal, shown as it is given, and the sheet of the sample view.
            ("ucs-notice", @"^(UCS - Text Length|The name must be at least one character long\.)$"),
            ("rename-view", @"^(Plan and section|S-101 - Plan)$"),
            ("sheet-set-", @"^([A-Z]-\d+( - .*| .*)?|Architectural|Structural|Details|Example Tower)$"),
            ("transmittal", @"^([A-Z]-\d+ - .*|Architectural|Structural|Details|Example Tower)$"),
            // The drawing's file and space under the plot dialog, the sheet's size and the unit before "=".
            ("plot", @"^(plan-level2\.dxf · Model|mm =|420 MM)$"),
            ("layout-wizard", @"420\.00 x 297\.00 mm|297\.00 mm|420\.00 mm"),
            // A list box's item is the text itself; what is drawn for it is asked by the same walk.
            ("move-copy-layout", @"^\(move to end\)$"),
            // The choices the test gives the window.
            ("page-setup-name", @"^<None>$"),
            // A package type, by the extension of its file.
            ("etransmit", @"^Zip \(\*\.zip\)$"),
            // The names of the engine's coordinate systems and of its viewport arrangements: other bundles' words.
            ("ucs-", @"^(Previous|Top|Bottom|Front|Back|Left|Right)$"),
            ("d-viewports", @"^(Single|(Two|Three|Four): \w+)$"),
            // The corner and the turn of a plot stamp: a view model of another bundle.
            ("d-plotstamp-advanced", @"^(Bottom Left|Horizontal)$"),
        };

        private static void Lay(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            element.UpdateLayout();
        }

        // Every window of the bundle over sample data made in the folder given, each made when it is asked for.
        private static IEnumerable<(string Name, Func<Window> Make)> Windows(string folder)
        {
            var database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            string plan = Saved(folder, "plan.dxf", database);
            var model = new MainViewModel
            {
                ShowMissingShx = null,
                SettingsPath = Path.Combine(folder, "settings.json"),
            };
            Assert.True(model.Open(plan));
            CadDocument document = PlotPdfTests.Plan();

            CadPlotJob Job(CadSpace space) =>
                new CadPlotJob(space, CadPlotSettings.Read(document, space), DisplayBox.Empty, null);

            yield return ("plot", () =>
                new PlotWindow(new PlotDialogViewModel(document, Job(document.ModelSpace), false, null))
            );
            yield return ("plot-page-setup", () =>
                new PlotWindow(new PlotDialogViewModel(document, Job(document.ModelSpace), true, null))
            );
            yield return ("plot-preview", () =>
                new PlotPreviewWindow(
                    new PlotPreviewViewModel(
                        document,
                        document.ModelSpace,
                        PlotPdfTests.AtOneToTwenty(),
                        DisplayBox.Empty
                    )
                )
            );
            yield return ("page-setups", () =>
                new PageSetupManagerWindow(
                    new PageSetupManagerViewModel(document, document.ModelSpace, new IPlotPrinter[0])
                )
            );
            yield return ("page-setup-name", () =>
                new PageSetupNameWindow(
                    new PageSetupNameViewModel(
                        Word("ui.page-setup-manager.title.new-page-setup", "New Page Setup"),
                        new[] { "A2 plan" },
                        new[] { "<None>", "*Model*" }
                    )
                )
            );
            yield return ("import-page-setups", () =>
                new ImportPageSetupsWindow(new ImportPageSetupsViewModel("plan.dxf", new[] { "Setup1", "Roof" }))
            );
            yield return ("publish-import", () =>
                new PublishImportWindow(new PublishImportChoiceViewModel("plan.dxf", new[] { "Setup1", "Roof" }))
            );
            yield return ("publish", () =>
            {
                var list = new CadPublishList(document);
                list.AddCurrentDrawing();
                return new PublishWindow(new PublishViewModel(list));
            });

            yield return ("layout-wizard", () =>
                new LayoutWizardWindow(
                    new LayoutWizardViewModel(new CadLayoutWizardRequest(model.Document), null, folder)
                )
            );

            foreach (LayoutWizardStep step in ((LayoutWizardStep[])Enum.GetValues(typeof(LayoutWizardStep))).Skip(1))
            {
                yield return ("layout-wizard-" + step, () =>
                {
                    var wizard = new LayoutWizardViewModel(new CadLayoutWizardRequest(model.Document), null, folder);

                    while (wizard.Step != step)
                    {
                        wizard.Next();
                    }

                    return new LayoutWizardWindow(wizard);
                });
            }

            yield return ("move-copy-layout", () =>
                new MoveCopyLayoutWindow(
                    new MoveCopyLayoutViewModel(new[] { "Layout1", "Layout2" }, new[] { "Layout1" })
                )
            );

            var ucs = new CadUcsDialogRequest(model.Document);
            var manager = new UcsManagerViewModel(ucs);

            foreach (string tab in new[] { "named", "orthographic", "settings" })
            {
                yield return ("ucs-" + tab, () =>
                {
                    var shown = new UcsManagerViewModel(ucs);

                    if (tab == "orthographic")
                    {
                        shown.IsOrthoTab = true;
                    }
                    else if (tab == "settings")
                    {
                        shown.IsSettingsTab = true;
                    }

                    return new UcsManagerWindow(shown);
                });
            }

            yield return ("ucs-details", () =>
            {
                UcsDetailsViewModel details = null;
                manager.DetailsRequested += (s, d) => details = d;
                manager.SelectedRow = manager.Rows[0];
                manager.DetailsCommand.Execute(null);
                return new UcsDetailsWindow(details);
            });
            yield return ("ucs-depth", () =>
            {
                UcsDepthViewModel depth = null;
                manager.SelectedOrtho = manager.OrthoRows[0];
                manager.DepthRequested += (s, d) => depth = d;
                manager.OrthoDepthCommand.Execute(null);
                return new UcsDepthWindow(depth);
            });
            yield return ("view-category", () =>
                new ViewCategoryWindow(new ViewCategoryDialogViewModel("Plans", _ => null))
            );
            yield return ("ucs-notice", () =>
                new UcsNoticeWindow(
                    new CadUcsDialogError(
                        "UCS - Text Length",
                        "The name must be at least one character long.",
                        string.Empty
                    )
                )
            );
            yield return ("rename-view", () =>
                new RenameRenumberViewWindow(
                    new RenameRenumberViewDialogViewModel(
                        new[] { new SheetViewEntry("1", "1", "Plan and section", "S-101 - Plan") },
                        0,
                        (id, number, title) => true
                    )
                )
            );

            string sheets = Path.Combine(folder, "sheets");
            CadAppSheetSetDialogs.TryCreate("sheetset", sheets, out _, out _);
            string dst = Path.Combine(sheets, "Example Tower", "Example Tower.dst");

            foreach (string name in CadAppSheetSetDialogs.Names)
            {
                yield return ("d-" + name, () =>
                {
                    CadAppSheetSetDialogs.TryCreate(
                        name,
                        Path.Combine(folder, "d-" + name),
                        out Window window,
                        out FrameworkElement root
                    );
                    window.Content = root;
                    return window;
                });
            }

            CadSheetSetFile file = CadSheetSetFile.Open(dst);

            foreach (string tab in new[] { "Sheet List", "Sheet Views", "Model Views" })
            {
                yield return ("sheet-set-manager-" + tab.Replace(' ', '-'), () =>
                {
                    var owner = new MainViewModel { ShowMissingShx = null };
                    Assert.True(owner.Open(plan));
                    Assert.True(owner.SheetSetManager.OpenSet(dst));
                    owner.SheetSetManager.Tab = tab;
                    var palette = new SheetSetManagerWindow(owner.SheetSetManager);
                    string button = tab == "Sheet List" ? "SheetListTab" : tab.Replace(" ", "") + "TabButton";
                    ((RadioButton)palette.FindName(button)).IsChecked = true;
                    // The tab chosen is known by its English name in every language.
                    Assert.Equal(tab, owner.SheetSetManager.Tab);
                    return palette;
                });
            }

            yield return ("publish-options", () =>
                new SheetSetPublishOptionsWindow(new SheetSetPublishOptionsViewModel(file, null))
            );
            yield return ("publish-progress", () =>
                new SheetSetPublishProgressWindow(new SheetSetPublishProgressViewModel("Tower", "tower.pdf"))
            );
            yield return ("transmittal", () =>
                new TransmittalWindow(
                    new TransmittalViewModel(new CadTransmittal(file, model.Settings.PlotStyleFolder, null), null)
                )
            );
            yield return ("transmittal-report", () => new TransmittalReportWindow("Tower", "Transmittal report"));
            yield return ("sheet-import-options", () =>
                new SheetImportOptionsWindow(new SheetImportOptionsViewModel(new CadSheetImportOptions()))
            );

            foreach (bool drawings in new[] { false, true })
            {
                foreach (int pages in new[] { 0, 1, 2 })
                {
                    yield return ("new-sheet-set-" + (drawings ? "drawings-" : "example-") + pages, () =>
                    {
                        var wizard = new NewSheetSetViewModel(model, sheets) { IsExistingDrawings = drawings };

                        for (int i = 0; i < pages; i++)
                        {
                            wizard.Next();
                        }

                        return new NewSheetSetWindow(wizard);
                    });
                }
            }

            CadTransmittalSetups setups = new CadTransmittalSetups();
            yield return ("etransmit", () =>
                new EtransmitWindow(new EtransmitViewModel(model.Document, setups, model.Settings.PlotStyleFolder))
            );
            yield return ("etransmit-setups", () =>
                new EtransmitSetupsWindow(new EtransmitSetupsViewModel(setups, plan))
            );
            yield return ("etransmit-setup", () =>
                new EtransmitSetupWindow(new EtransmitSetupViewModel(new CadTransmittalSetup(), plan))
            );

            foreach (
                string name in new[]
                {
                    "plotstamp",
                    "plotstamp-advanced",
                    "insertlayout",
                    "pdf-override",
                    "view",
                    "newview",
                    "viewports",
                    "viewports-named",
                    "units",
                }
            )
            {
                yield return ("d-" + name, () =>
                {
                    var other = new MainViewModel { ShowMissingShx = null };
                    Assert.True(other.Open(plan));

                    if (name == "insertlayout" || name == "pdf-override")
                    {
                        Assert.True(other.Open(Saved(folder, "room.dxf", TestFiles.Room(out _, out _))));
                    }

                    string run = null;
                    Window window;
                    FrameworkElement root;

                    if (name == "view" || name == "newview" || name == "units")
                    {
                        var arguments = new object[] { other, name, null, null, null };
                        Assert.True(
                            (bool)
                                typeof(CadAppHost)
                                    .GetMethod("ManagerDialog", BindingFlags.NonPublic | BindingFlags.Static)
                                    .Invoke(null, arguments),
                            name
                        );
                        window = (Window)arguments[3];
                        root = (FrameworkElement)arguments[4];
                    }
                    else
                    {
                        Assert.True(CadAppDialogs.TryCreate(other, name, ref run, out window, out root), name);
                    }
                    window.Content = root;
                    return window;
                });
            }
        }

        // The key's word; the English itself on a tree that has no such key yet, where the base pictures are drawn.
        private static string Word(string key, string english)
        {
            string word = CadTexts.Get(key);
            return word == key ? english : word;
        }

        private static string Saved(string folder, string name, DxfDatabase database)
        {
            string path = Path.Combine(folder, name);
            database.Save(path);
            return path;
        }

        // The window's content out of it, so that it is laid and drawn with no window shown.
        private static FrameworkElement Taken(Window window)
        {
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            var host = new Border
            {
                Child = content,
                Resources = window.Resources,
                Background = window.Background ?? Brushes.White,
                DataContext = window.DataContext,
            };
            TextElement.SetForeground(host, window.Foreground);
            TextElement.SetFontFamily(host, window.FontFamily);
            TextElement.SetFontSize(host, window.FontSize);
            TextOptions.SetTextFormattingMode(host, TextOptions.GetTextFormattingMode(window));
            host.UseLayoutRounding = window.UseLayoutRounding;
            double width =
                double.IsNaN(window.Width) || window.SizeToContent.HasFlag(SizeToContent.Width) ? 1000 : window.Width;
            double height =
                double.IsNaN(window.Height) || window.SizeToContent.HasFlag(SizeToContent.Height) ? 800 : window.Height;
            Lay(host, width, height);
            return host;
        }

        private static void Draw(FrameworkElement host, string path)
        {
            var bitmap = new RenderTargetBitmap(
                (int)host.ActualWidth,
                (int)host.ActualHeight,
                96,
                96,
                PixelFormats.Pbgra32
            );
            bitmap.Render(host);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (FileStream file = File.Create(path))
            {
                encoder.Save(file);
            }
        }

        // Makes every window; a window that cannot be made is told with the reason, and the others are made all the same.
        private static void Each(string folder, Action<string, FrameworkElement> body, ICollection<string> failed)
        {
            foreach ((string name, Func<Window> make) in Windows(folder))
            {
                try
                {
                    body(name, Taken(make()));
                }
                catch (Exception exception)
                {
                    failed.Add(name + ": " + (exception.InnerException ?? exception).Message);
                }
            }
        }

        private static void OnSta(Action body)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    body();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }

        // Every English text half as long again, in the language of the marks: what does not fit shows in the picture.
        private static void Longer()
        {
            byte[] english;

            using (Stream stream = typeof(CadTexts).Assembly.GetManifestResourceStream("OpenCAD2D.Languages.en.json"))
            {
                var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                english = bytes.ToArray();
            }

            string Json(string words) =>
                "\""
                + words.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r")
                + "\"";

            string Long(string words)
            {
                string plain = Regex.Replace(words, @"\{[^}]*\}|\[[^\]]*\]", "").Replace("_", "");
                int more = (plain.Length + 1) / 2;
                string tail = new string(Enumerable.Range(0, more).Select(i => i % 6 == 5 ? ' ' : 'e').ToArray());
                return words + tail.TrimEnd();
            }

            var file = CadTexts.ReadTable(english, null).Select(p => Json(p.Key) + ":" + Json(Long(p.Value)));
            CadTexts.Add(
                LanguageMarks.Language.Tag,
                new System.Text.UTF8Encoding(false).GetBytes("{" + string.Join(",", file) + "}")
            );
        }

        [Fact]
        public void TheWindowsOfLayoutsPlotViewsAndSheetSetsSayTheirTextsByKey() =>
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var found = new SortedSet<string>(StringComparer.Ordinal);

                    try
                    {
                        LanguageMarks.Load();
                        CadUiLanguage.Use(LanguageMarks.Language);
                        Each(
                            folder.FullPath,
                            (name, host) =>
                            {
                                foreach (string line in LanguageMarks.Unmarked(host))
                                {
                                    string words = line.Substring(line.IndexOf(": ", StringComparison.Ordinal) + 2);

                                    if (
                                        !Names.IsMatch(words)
                                        && !Elsewhere.Any(e =>
                                            name.StartsWith(e.Window, StringComparison.Ordinal)
                                            && Regex.IsMatch(words, e.Pattern)
                                        )
                                    )
                                    {
                                        found.Add(name + " | " + line);
                                    }
                                }
                            },
                            found
                        );
                    }
                    finally
                    {
                        LanguageMarks.Unload();
                    }

                    Assert.True(found.Count == 0, found.Count + "\n" + string.Join(Environment.NewLine, found));
                }
            });

        [Fact]
        public void TheWindowsOfLayoutsAndSheetSetsAreDrawnWhereAFolderIsNamed()
        {
            string pictures = Environment.GetEnvironmentVariable("C91_PICTURES");

            if (string.IsNullOrEmpty(pictures))
            {
                return;
            }

            OnSta(() =>
            {
                // The same folder every run, so that the paths a window shows are the same in every picture.
                string room = Path.Combine(Path.GetTempPath(), "c91-pictures");

                if (Directory.Exists(room))
                {
                    Directory.Delete(room, true);
                }

                Directory.CreateDirectory(pictures);
                var failed = new List<string>();

                try
                {
                    if (Environment.GetEnvironmentVariable("C91_WORDS") == "long")
                    {
                        Longer();
                        CadUiLanguage.Use(LanguageMarks.Language);
                    }

                    Directory.CreateDirectory(room);
                    Each(room, (name, host) => Draw(host, Path.Combine(pictures, name + ".png")), failed);
                }
                finally
                {
                    LanguageMarks.Unload();
                }

                File.WriteAllLines(Path.Combine(pictures, "failed.txt"), failed);
            });
        }
    }
}
