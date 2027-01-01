using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The windows of blocks, references and data, and the other windows, say their texts by key: each is built off the
    /// screen in the made-up language of <see cref="LanguageMarks"/> and walked for words outside the marks. With
    /// OPENCAD2D_LONG_PICTURES naming a folder, the same windows are drawn there with every text half as long again.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageMarksBlockTests
    {
        // What these windows show as it is, beside LanguageMarks' own list, and why.
        private static readonly (string Pattern, string Why)[] Allowed =
        {
            (@"^(DOOR|MARK|TAG|WIDTH|Door tag|D1|style1|GRID|Grid letter|A)$", "names and words of the sample drawing"),
            (@"(^|\W)(DOOR|MARK)($|\W)|^c90-[0-9a-f]{32}", "a block or the file of the sample drawing"),
            (
                @"^[A-Za-z]:\\|\\|\.(dxf|dwg|dwt|dws|png|csv|xlsx|txt|dxe|pgp|shx|exe|py|dll|cuix|log|ghtp)\b|^https://",
                "a file or an address"
            ),
            (@"^\d{4}-\d\d-\d\d( \d\d:\d\d)?$|^\d+ KB$", "a date or a size"),
            (@"^BPARAMETER \w+$|^[A-Z0-9_]{2,}( \d)?$", "a command, alone or with its keyword"),
            (@"^<Current Drawing>$", "the engine's name of model space in BEDIT: the engine's bundle"),
            (@"^(Desktop|Documents)$", "a folder of Windows, by its name"),
            (@"^DesignCenter$", "a name of AutoCAD's"),
            (@"^\d{1,2} [A-Z][a-z]{2} \d{4} \d\d:\d\d$|^c90-[a-z]+(\.lsp)?$", "a date, or a file of the test"),
            (@"^[0-9a-f]{8}…[0-9a-f]{8}$", "the digest of a download"),
            (@"^\d+ px$", "a length of the screen"),
            (@"^PolarSnap$", "a name of AutoCAD's"),
            (@"^(Draw|Modify|Annotation|Hatches|ISO Hatches|Architectural Hatches)$", "a tool palette, by its name"),
        };

        // Data Extraction lists the types, properties and categories of objects as the engine names them, which are also
        // the columns the extraction writes.
        private static bool OfTheEngine(string window, string found) =>
            window.StartsWith("dataextraction-", StringComparison.Ordinal)
            && (
                found.StartsWith("CheckBox", StringComparison.Ordinal)
                || found.StartsWith("TextBlock", StringComparison.Ordinal)
            );

        // The notes of the sample release are the release's own, the values and descriptions of the system variables the
        // engine's, which the bundles of the engine translate.
        private static bool AsItIs(MainViewModel model, string window, string found)
        {
            string text = found.Substring(found.IndexOf(": ", StringComparison.Ordinal) + 2);
            return window == "updates:available" && found.StartsWith("TextBlock", StringComparison.Ordinal)
                || window == "sysvar"
                    && (
                        text.StartsWith("\"", StringComparison.Ordinal)
                        || new SystemVariablesViewModel(model).Rows.Any(r => r.Description == text)
                    );
        }

        private const string Drawing =
            "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n9\n$HANDLING\n70\n1\n0\nENDSEC\n0\nSECTION\n2\nBLOCKS\n"
            + "0\nBLOCK\n8\n0\n2\nDOOR\n70\n2\n10\n0\n20\n0\n3\nDOOR\n0\nLINE\n8\n0\n10\n0\n20\n0\n11\n9\n21\n0\n"
            + "0\nATTDEF\n8\n0\n10\n0\n20\n3\n40\n2.5\n1\nD1\n3\nDoor tag\n2\nTAG\n70\n0\n0\nENDBLK\n8\n0\n"
            + "0\nBLOCK\n8\n0\n2\nMARK\n70\n0\n10\n0\n20\n0\n3\nMARK\n0\nCIRCLE\n8\n0\n10\n0\n20\n0\n40\n3\n0\nENDBLK\n8\n0\n"
            + "0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nINSERT\n8\n0\n66\n1\n2\nDOOR\n10\n10\n20\n10\n"
            + "0\nATTRIB\n8\n0\n10\n10\n20\n13\n40\n2.5\n1\nD1\n2\nTAG\n70\n0\n0\nSEQEND\n8\n0\n"
            + "0\nINSERT\n8\n0\n2\nMARK\n10\n40\n20\n10\n0\nLINE\n8\n0\n10\n0\n20\n0\n11\n100\n21\n60\n0\nENDSEC\n0\nEOF\n";

        // The dialogs of --screenshot that are of this bundle. The states of Check for Updates that download are not among
        // them: under a test they are not reached.
        private static readonly string[] Dialogs =
        {
            "block",
            "insert",
            "wblock",
            "attdef",
            "bedit",
            "bsaveas",
            "battman",
            "battman-edit",
            "battman-edit:Text",
            "battman-edit:Properties",
            "battman-settings",
            "attdia",
            "eattedit",
            "eattedit:Text",
            "eattedit:Properties",
            "bvstate",
            "battorder",
            "blookuptable",
            "baddproperties",
            "bcycleorder",
            "bauthorpalette",
            "bclose",
            "xref",
            "xref-tree",
            "inputsearch",
            "selectarrow",
            "mledit",
            "attext",
            "insertobject",
            "recovery",
            "templateoptions",
            "saveaspdf",
            "pdf-options",
            "boundary",
            "attach",
            "updates:checking",
            "updates:up-to-date",
            "updates:available",
            "updates:no-connection",
            "updates:downloading",
            "updates:ready",
            "updates:digest-mismatch",
            "updates:setup-failed",
            "updates:programs-open",
        };

        // The settings of a plugin as its author writes them: their labels and descriptions are the plugin's own words.
        private sealed class SampleSettings
        {
            [CadSetting("DOOR", Description = "DOOR")]
            public double Width { get; set; } = 900;

            [CadSetting("MARK")]
            public string Prefix { get; set; } = "A";

            [CadSetting("TAG")]
            public bool Grid { get; set; } = true;
        }

        private static IReadOnlyList<CadPluginSetting> Settings()
        {
            var target = new SampleSettings();
            CadSettingKind[] kinds = { CadSettingKind.Number, CadSettingKind.Text, CadSettingKind.Boolean };
            return typeof(SampleSettings)
                .GetProperties()
                .Select(
                    (p, i) => new CadPluginSetting(p, target, p.GetCustomAttribute<CadSettingAttribute>(), kinds[i])
                )
                .ToArray();
        }

        private static CadDocument Standards(string folder)
        {
            var standard = new DxfDatabase("AC1027");
            var database = new DxfDatabase("AC1027");
            standard.LayerTable.Add(new DxfLayerTableRecord { Name = "GRID", ColorIndex = 1 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "DOOR", ColorIndex = 3 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "GRID", ColorIndex = 3 });
            string dws = Path.Combine(folder, "c90-office.dws");
            CadDrawingFile.Save(standard, dws);
            CadDocument document = CadDocument.From(database, Path.Combine(folder, "c90-plan.dxf"));
            Assert.True(CadDwsCheck.SetFiles(document, new[] { dws }).Succeeded);
            return document;
        }

        private static GlobalSettingsViewModel Begun(MainViewModel model, OptionsSubDialog dialog)
        {
            GlobalSettingsViewModel settings = model.CreateGlobalSettings("System");
            settings.BeginSubDialog(dialog);
            return settings;
        }

        // The windows a command opens over what it asks, and those reached from another window.
        private static IEnumerable<(string Name, Func<Window> Make)> Asked(MainViewModel model)
        {
            string folder = Path.GetTempPath();
            CadDocument checkedDrawing = Standards(folder);
            var check = new CheckStandardsViewModel(new CadCheckStandardsRequest(checkedDrawing), new GlobalSettings());
            check.Start();

            yield return ("standards-configure", () =>
                new ConfigureStandardsWindow(
                    new ConfigureStandardsViewModel(
                        new CadStandardsConfigureRequest(checkedDrawing),
                        new GlobalSettings()
                    )
                )
            );
            yield return ("standards-check", () => new CheckStandardsWindow(check));
            yield return ("standards-complete", () => new CheckStandardsCompleteWindow(check));
            yield return ("standards-settings", () =>
                new StandardsSettingsWindow(
                    new StandardsSettingsViewModel(new GlobalSettings(), new[] { @"C:\x\office.dws" })
                )
            );
            yield return ("standards-alert", () =>
                new StandardsAlertWindow(
                    new StandardsAlertViewModel(
                        new[] { new CadDwsProblem(CadDwsKind.Layer, "DOOR", new List<CadDwsReplacement>(), -1) }
                    )
                )
            );
            yield return ("sysvar", () =>
            {
                var variables = new SystemVariablesViewModel(model);
                variables.Selected = variables.Rows.First(r => r.Name == "LTSCALE");
                return new SystemVariablesWindow(variables);
            });
            yield return ("constraintsettings", () =>
                new ConstraintSettingsWindow(
                    new ConstraintSettingsViewModel(new CadConstraintSettingsRequest(new CadConstraintSettings(), 0))
                )
            );

            foreach (string tab in model.CreateDraftingSettings().Tabs)
            {
                string at = tab;
                yield return ("drafting-" + at, () => new DraftingSettingsWindow(model.CreateDraftingSettings(at)));
            }

            yield return ("question-readonly", () => CadQuestionWindow.ForOpenReadOnly("DOOR"));
            yield return ("question-save", () => CadQuestionWindow.ForSave(new[] { model.Document }));
            yield return ("question-etransmit", () => CadQuestionWindow.ForEtransmitSave(model.Document));
            yield return ("question-folder", () => CadQuestionWindow.ForWritableTrustedFolder(@"C:\x"));
            yield return ("question-layouts", () => CadQuestionWindow.ForDeleteLayouts(new[] { "GRID" }));
            yield return ("question-publish", () => CadQuestionWindow.ForPublishInProgress(null));
            yield return ("question-redefine", () => CadQuestionWindow.ForRedefineBlock("DOOR"));
            yield return ("question-purge", () => CadQuestionWindow.ForPurgeItem("DOOR"));
            yield return ("pastespecial", () =>
                new PasteSpecialWindow(new PasteSpecialViewModel(new CadClipboardData(null, "A")))
            );
            yield return ("hiddenmessages", () =>
                new HiddenMessagesWindow(Begun(model, OptionsSubDialog.HiddenMessages))
            );
            yield return ("security", () => new SecurityOptionsWindow(model.CreateGlobalSettings("Security")));
            yield return ("fieldupdate", () =>
                new FieldUpdateSettingsWindow(Begun(model, OptionsSubDialog.FieldUpdateSettings))
            );
            yield return ("gripcolors", () => new GripColorsWindow(Begun(model, OptionsSubDialog.GripColors)));
            yield return ("loadsecurity", () =>
            {
                string code = Path.Combine(folder, "c90-tool.lsp");
                File.WriteAllText(code, "(princ)");
                return new LoadSecurityWindow(new LoadSecurityViewModel(code));
            });
            yield return ("missingshx", () =>
                new MissingShxWindow(
                    new MissingShxViewModel(
                        model.Document,
                        new[] { new CadMissingFont("A", false, "A", "style1", true) },
                        new[] { "Arial" },
                        "Arial"
                    )
                )
            );
            yield return ("pluginsettings", () =>
                new PluginSettingsWindow(new PluginSettingsViewModel(model, "DOOR", "MARK", Settings()))
            );
            yield return ("overkill", () =>
                new OverkillWindow(new OverkillViewModel(new CadOverkillRequest(new CadOverkillSettings(), 2)))
            );
            yield return ("toolpalettes", () => new ToolPalettesWindow(new ToolPalettesViewModel(model)));
            yield return ("toolpalettename", () =>
                new ToolPaletteNameWindow(new ToolPaletteNameViewModel("GRID", "DOOR", "A"))
            );
            yield return ("toolpaletteview", () =>
                new ToolPaletteViewOptionsWindow(new ToolPaletteViewOptionsViewModel(CadToolViewStyle.IconWithText, 40))
            );
            yield return ("scaleedit", () => new ScaleEditWindow(new ScaleEditViewModel(new[] { "1:1" })));
            yield return ("paragraph", () =>
                new ParagraphWindow(
                    new ParagraphViewModel(new CadMTextEditor("A", 2.5, CadMTextFrame.Of(55.0)), 55.0, 4, true)
                )
            );

            foreach (
                DxfDataType kind in new[]
                {
                    DxfDataType.Double,
                    DxfDataType.General,
                    DxfDataType.String,
                    DxfDataType.Date,
                    DxfDataType.Point,
                }
            )
            {
                DxfDataType of = kind;
                yield return ("dataformat-" + of, () =>
                    new DataFormatWindow(new DataFormatViewModel("A", of, DxfUnitType.Unitless, string.Empty))
                );
            }

            yield return ("cellborders", () =>
                new CellBordersWindow(new CellBordersViewModel("A", new[] { "Continuous" }))
            );
            yield return ("xbind", () =>
                new XbindWindow(
                    new XbindViewModel(
                        new CadXbindRequest(
                            new[]
                            {
                                new CadXbindReference(
                                    "GRID",
                                    new[]
                                    {
                                        new KeyValuePair<string, IReadOnlyList<string>>("Block", new[] { "DOOR" }),
                                        new KeyValuePair<string, IReadOnlyList<string>>("Layer", new[] { "MARK" }),
                                    }
                                ),
                            }
                        )
                    )
                )
            );
            yield return ("xrefbind", () => new XrefBindWindow(new XrefBindViewModel(new[] { "GRID" }, 0)));
            yield return ("xrefbindrefused", () =>
                new XrefBindRefusedWindow(new XrefBindRefusedViewModel(new[] { "DOOR" }, "MARK"))
            );
            yield return ("imageadjust-alone", () =>
                new ImageAdjustWindow(new ImageAdjustViewModel(new CadImageAdjustRequest(1, 50, 50, 0, null)))
            );
            yield return ("datalinkname", () => new DataLinkNameWindow("GRID"));
            yield return ("userdefinedfields", () =>
                new UserDefinedFieldsWindow(new UserDefinedFieldsViewModel(new[] { "DOOR" }))
            );
            yield return ("pdfimportsettings", () => new PdfImportSettingsWindow(new PdfImportSettings()));
            yield return ("pdflayers", () =>
                new PdfLayersWindow(
                    new PdfLayersViewModel(
                        new CadPdfLayersRequest(
                            "GRID",
                            new[] { "DOOR" },
                            new Dictionary<string, bool>(),
                            new PdfLayer[0]
                        )
                    )
                )
            );
        }

        private static void InTheMarks(bool longer, Action<MainViewModel> body)
        {
            string file = Path.Combine(Path.GetTempPath(), "c90-" + Guid.NewGuid().ToString("N") + ".dxf");
            File.WriteAllText(file, Drawing);
            Exception failure = null;

            try
            {
                Thread thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                        LanguageMarks.Load();

                        if (longer)
                        {
                            Longer();
                        }

                        CadUiLanguage.Use(LanguageMarks.Language);
                        var model = new MainViewModel { ShowMissingShx = null };
                        Assert.True(model.Open(file));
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
            }
            finally
            {
                File.Delete(file);
            }

            Assert.True(failure == null, failure?.ToString());
        }

        // Every English text half as long again, as German is.
        private static void Longer()
        {
            var bytes = new MemoryStream();

            using (Stream stream = typeof(CadTexts).Assembly.GetManifestResourceStream("OpenCAD2D.Languages.en.json"))
            {
                stream.CopyTo(bytes);
            }

            string Json(string words) =>
                "\"" + words.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
            IEnumerable<string> table = CadTexts
                .ReadTable(bytes.ToArray(), null)
                .Select(p => Json(p.Key) + ":" + Json("⟦" + p.Value + More(p.Value) + "⟧"));
            CadTexts.Add(
                LanguageMarks.Language.Tag,
                new UTF8Encoding(false).GetBytes("{" + string.Join(",", table) + "}")
            );
        }

        private static string More(string words) =>
            words.Contains("|*")
                ? string.Empty
                : " " + string.Concat(Enumerable.Repeat("ww ", Math.Max(1, words.Length / 6))).TrimEnd();

        // The window of a dialog as --screenshot makes it, null where the sample drawing gives it none.
        private static (Window Window, FrameworkElement Root) Make(MainViewModel model, string name)
        {
            foreach (string maker in new[] { "BlockDialog", "ManagerDialog", "StyleDialog", "LinetypeOrHatchDialog" })
            {
                var given = new object[] { model, name, null, null, null };

                if (
                    (bool)
                        typeof(CadAppHost)
                            .GetMethod(maker, BindingFlags.Static | BindingFlags.NonPublic)
                            .Invoke(null, given)
                )
                {
                    return ((Window)given[3], (FrameworkElement)given[4]);
                }
            }

            string run = null;

            if (CadAppDialogs.Knows(name))
            {
                return CadAppDialogs.TryCreate(model, name, ref run, out Window window, out FrameworkElement root)
                    ? (window, root)
                    : default;
            }

            if (CadAppUpdateDialogs.Knows(name))
            {
                // A model of its own for each state: one check runs at a time, and "checking" never ends.
                return CadAppUpdateDialogs.TryCreate(
                    new MainViewModel
                    {
                        ShowMissingShx = null,
                        SettingsPath = Path.Combine(
                            Path.GetTempPath(),
                            "c90-update-" + Guid.NewGuid().ToString("N"),
                            "settings.json"
                        ),
                    },
                    name,
                    "OpenCAD2D",
                    out Window update,
                    out FrameworkElement content,
                    out _
                )
                    ? (update, content)
                    : default;
            }

            return default;
        }

        // The windows --screenshot has no name for.
        private static IEnumerable<(string Name, Func<Window> Make)> Others(MainViewModel model)
        {
            yield return ("appload", () => new AppLoadWindow(new AppLoadViewModel(model)));
            yield return ("dataextraction", () =>
                new DataExtractionWindow(new DataExtractionViewModel(new CadDataExtractionRequest(model.Document)))
            );

            for (int page = 1; page <= 7; page++)
            {
                int at = page;
                yield return ("dataextraction-" + at, () =>
                    new DataExtractionWindow(
                        new DataExtractionViewModel(new CadDataExtractionRequest(model.Document) { Page = at })
                    )
                );
            }

            yield return ("datalink", () => new DataLinkManagerWindow(new DataLinkManagerViewModel(model.Document)));
            yield return ("exceldatalink", () =>
                new ExcelDataLinkWindow(new ExcelDataLinkViewModel(model.Document, null))
            );
            yield return ("externalreferences", () =>
                new ExternalReferencesWindow(new ExternalReferencesViewModel(model))
            );
            yield return ("designcenter", () => new DesignCenterWindow(new DesignCenterViewModel(model)));
            yield return ("attach-xref", () =>
                new AttachReferenceWindow(
                    new AttachReferenceViewModel(new CadAttachRequest(model.Document, CadAttachKind.Xref))
                )
            );
            yield return ("share", () => new ShareDownloadWindow(new ShareDownloadViewModel(model)));
            yield return ("aliases", () => new CommandAliasesWindow(model.CreateGlobalSettings("Shortcuts")));
            yield return ("toolproperties", () =>
                new ToolPropertiesWindow(new ToolPropertiesViewModel(CadTool.ForHatch("Steel", "ANSI32"), null, null))
            );
            yield return ("workspaces", () => new WorkspaceSettingsWindow(new WorkspaceSettingsViewModel(model)));
        }

        private static void Lay(FrameworkElement root, double width)
        {
            root.Measure(new Size(width, double.PositiveInfinity));
            root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
            root.UpdateLayout();
            root.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static void Draw(Window window, FrameworkElement root, string file)
        {
            double width = double.IsNaN(window.Width) ? 640 : window.Width;
            Lay(root, width);
            double height = Height(window, root, width);
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            root.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var picture = new RenderTargetBitmap(
                (int)Math.Max(1, width),
                (int)Math.Max(1, height),
                96,
                96,
                PixelFormats.Pbgra32
            );
            var back = new DrawingVisual();

            using (DrawingContext context = back.RenderOpen())
            {
                context.DrawRectangle(window.Background ?? Brushes.Black, null, new Rect(0, 0, width, height));
            }

            picture.Render(back);
            picture.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));

            using (FileStream stream = File.Create(file))
            {
                png.Save(stream);
            }
        }

        private static void Walk(MainViewModel model, Action<string, Window, FrameworkElement> take, List<string> none)
        {
            foreach (string name in Dialogs)
            {
                (Window window, FrameworkElement root) = Make(model, name);

                if (window == null)
                {
                    none.Add(name);
                }
                else
                {
                    take(name, window, root);
                }
            }

            foreach ((string name, Func<Window> make) in Others(model).Concat(Asked(model)))
            {
                Window window = make();
                take(name, window, (FrameworkElement)window.Content);
            }
        }

        [Fact]
        public void TheWindowsOfBlocksReferencesDataAndTheRestSayTheirTextsByKey() => InTheMarks(false, model =>
            {
                var found = new List<string>();
                var none = new List<string>();
                int walked = 0;
                Walk(
                    model,
                    (name, window, root) =>
                    {
                        walked++;
                        Lay(root, double.IsNaN(window.Width) ? 640 : window.Width);
                        IEnumerable<string> unmarked = LanguageMarks.Unmarked(root);

                        if (!string.IsNullOrEmpty(window.Title) && !window.Title.StartsWith("⟦"))
                        {
                            unmarked = unmarked.Concat(new[] { "Window title: " + window.Title });
                        }

                        found.AddRange(
                            unmarked
                                .Where(u =>
                                    !Allowed.Any(a =>
                                        Regex.IsMatch(
                                            u.Substring(u.IndexOf(": ", StringComparison.Ordinal) + 2),
                                            a.Pattern
                                        )
                                    )
                                )
                                .Where(u => !OfTheEngine(name, u) && !AsItIs(model, name, u))
                                .Select(u => name + " | " + u)
                        );
                    },
                    none
                );
                Assert.True(walked > 40, walked + " windows; none for " + string.Join(", ", none));
                Assert.True(found.Count == 0, "none for " + string.Join(", ", none) + "\n" + string.Join("\n", found));
            });

        // The words the app offers in a box or a list are shown in the language, and what is kept for them is as before.
        [Fact]
        public void TheDefaultValueOfABlockTable_ShowsItsWord_AndKeepsTheValue() => InTheMarks(false, model =>
            {
                BlockTableViewModel table = null;
                model.ShowBlockTable = dialog => table = dialog;

                foreach (
                    string line in new[] { "-BEDIT", "DOOR", "BPARAMETER", "Linear", "0,0", "9,0", "4,-5", "" }.Concat(
                        new[] { "BTABLE", "3,-3", "1" }
                    )
                )
                {
                    model.Execute(line);
                }

                table.Add(table.Available);
                table.Paste(0, 0, "9");
                var window = new BlockTableWindow(table);
                var box = (System.Windows.Controls.TextBox)window.FindName("DefaultBox");
                Lay(window.Body, 900);
                Assert.DoesNotContain(LanguageMarks.Unmarked(window.Body), u =>
                    !Regex.IsMatch(u, "DOOR|TAG|Distance|Block Table1|: 9$")
                );
                Assert.Equal("⟦Last Value⟧", box.Text);

                table.SetDefault(0, "9");
                Assert.Equal("9", table.DefaultOf(0));
                table.SetDefault(0, box.Text == "9" ? "⟦Last Value⟧" : box.Text);
                Assert.Equal(BlockTableViewModel.LastValue, table.DefaultOf(0));
            });

        [Fact]
        public void TheUserArrowEntryOfEveryArrowheadList_IsShownInTheLanguage() => InTheMarks(false, model =>
            {
                var shown = new List<string>();
                var values = new List<string>();
                model.ShowLeaderSettings = dialog =>
                {
                    shown.Add(CadUiLanguage.Show(dialog.ArrowChoices.Last().Name));
                    shown.Add(CadUiLanguage.Show(dialog.Arrows.Last()));
                    values.Add(dialog.Arrows.Last());
                    dialog.Arrow = LeaderSettingsViewModel.UserArrowEntry;
                    shown.Add(CadUiLanguage.Show(dialog.IsChoosingUserArrow ? "⟦chosen⟧" : "not chosen"));
                    dialog.DropUserArrow();
                    return false;
                };
                model.StartCommand("QLEADER");
                model.Execute("S");
                model.Escape();

                DimStyleEditViewModel edit = model.CreateDimStyleManager().CreateModify();
                DimChoice last = edit.FieldsOf("Symbols and arrows")
                    .First(f => f.Label == "First" && f.Kind == DimFieldKind.Choice)
                    .Choices.Last();
                shown.Add(CadUiLanguage.Show(last.Label));
                values.Add(last.Label);
                MLeaderChoice symbol = model
                    .CreateMLeaderStyleManager()
                    .CreateModify()
                    .FieldsOf("Leader Format")
                    .First(f => f.Label == "Symbol")
                    .Choices.Last();
                shown.Add(CadUiLanguage.Show(symbol.Label));
                values.Add(symbol.Label);

                Assert.Equal(
                    new[] { "⟦User Arrow...⟧", "⟦User Arrow...⟧", "⟦chosen⟧", "⟦User Arrow...⟧", "⟦User Arrow...⟧" },
                    shown
                );
                Assert.All(values, v => Assert.Equal(LeaderSettingsViewModel.UserArrowEntry, v));
            });

        [Fact]
        public void TheRedLineOfAFailedLoadIsShownWholeInTheLanguage() => InTheMarks(false, model =>
            {
                string folder = Path.Combine(Path.GetTempPath(), "c90-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);

                try
                {
                    string lsp = Path.Combine(folder, "bad.lsp");
                    File.WriteAllText(lsp, "(car 5)");
                    model.LoadSecurity.SecureLoad = 0;

                    using (var dialog = new AppLoadViewModel(model))
                    {
                        dialog.Load(new[] { lsp });

                        Assert.Contains("⟦failed to load: ", CadUiLanguage.Show(dialog.LoadErrorText));
                        Assert.Contains("⟦failed to load: ", CadUiLanguage.Show(dialog.LoadError));
                        Assert.StartsWith("bad.lsp failed to load: ", dialog.LoadError);
                    }
                }
                finally
                {
                    Directory.Delete(folder, true);
                }
            });

        // The height a window takes: its own, or for one that grows with what it holds, no less than its least.
        private static double Height(Window window, FrameworkElement root, double width)
        {
            if (window.SizeToContent != SizeToContent.Height && !double.IsNaN(window.Height))
            {
                return window.Height;
            }

            root.Measure(new Size(width, double.PositiveInfinity));
            return Math.Max(window.MinHeight, root.DesiredSize.Height);
        }

        // The texts of which a part is outside what their panels show: those a ScrollViewer can bring into view, and those
        // that end in an ellipsis on purpose, aside.
        private static IEnumerable<string> Cut(FrameworkElement root)
        {
            var left = new Queue<DependencyObject>();
            left.Enqueue(root);

            while (left.Count > 0)
            {
                DependencyObject element = left.Dequeue();

                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                {
                    left.Enqueue(VisualTreeHelper.GetChild(element, i));
                }

                if (
                    !(element is System.Windows.Controls.TextBlock text)
                    || !text.IsVisible && !Shows(text, root)
                    || text.TextTrimming != TextTrimming.None
                    || string.IsNullOrWhiteSpace(text.Text) && text.Inlines.Count < 2
                )
                {
                    continue;
                }

                Rect whole = text.TransformToAncestor(root).TransformBounds(new Rect(text.RenderSize));
                Rect seen = Rect.Intersect(whole, new Rect(root.RenderSize));

                for (DependencyObject at = text; at != root; at = VisualTreeHelper.GetParent(at))
                {
                    if (at is System.Windows.Controls.ScrollContentPresenter scrolled)
                    {
                        // Up and down, what is outside is scrolled to; across only where the bar across is shown.
                        Rect shown = scrolled.TransformToAncestor(root).TransformBounds(new Rect(scrolled.RenderSize));
                        var viewer = scrolled.TemplatedParent as System.Windows.Controls.ScrollViewer;

                        if (viewer?.ComputedHorizontalScrollBarVisibility == Visibility.Visible)
                        {
                            seen = whole;
                        }
                        else if (!seen.IsEmpty)
                        {
                            seen.Intersect(new Rect(shown.X, seen.Y, shown.Width, seen.Height));
                        }

                        if (!seen.IsEmpty)
                        {
                            seen = new Rect(seen.X, whole.Y, seen.Width, whole.Height);
                        }

                        break;
                    }

                    var framework = (FrameworkElement)at;
                    Geometry clip = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(framework);

                    if (clip != null && !seen.IsEmpty)
                    {
                        seen.Intersect(framework.TransformToAncestor(root).TransformBounds(clip.Bounds));
                    }
                }

                if (
                    whole.Width > 1
                    && (seen.IsEmpty || seen.Width < whole.Width - 1.5 || seen.Height < whole.Height - 1.5)
                )
                {
                    yield return text.Text;
                }
            }
        }

        // Off the screen nothing is "visible": no element up to the root is collapsed or hidden.
        private static bool Shows(DependencyObject element, DependencyObject root)
        {
            for (DependencyObject at = element; at != null && at != root; at = VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement ui && ui.Visibility != Visibility.Visible)
                {
                    return false;
                }
            }

            return true;
        }

        // The windows in which the coder of the bundle, or its review, saw a longer text cut.
        private static readonly string[] Longest =
        {
            "battman",
            "battman-settings",
            "bauthorpalette",
            "bedit",
            "bsaveas",
            "insert",
            "boundary",
            "eattedit",
            "insertobject",
            "saveaspdf",
            "dataextraction-1",
            "dataextraction-4",
            "exceldatalink",
        };

        [Fact]
        public void NoTextOfTheseWindowsIsCutWhereEveryTextIsHalfAsLongAgain() => InTheMarks(true, model =>
            {
                var found = new List<string>();
                int walked = 0;
                Walk(
                    model,
                    (name, window, root) =>
                    {
                        if (!Longest.Contains(name))
                        {
                            return;
                        }

                        walked++;
                        double width = double.IsNaN(window.Width) ? 640 : window.Width;
                        // Laid out once first: the items of a list are made then, and they are a part of the height.
                        Lay(root, width);
                        double height = Height(window, root, width);
                        root.Measure(new Size(width, height));
                        root.Arrange(new Rect(0, 0, width, height));
                        root.UpdateLayout();
                        root.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        found.AddRange(Cut(root).Select(c => name + " | " + c));
                    },
                    new List<string>()
                );
                Assert.Equal(Longest.Length, walked);
                Assert.True(found.Count == 0, string.Join("\n", found));
            });

        [Fact]
        public void ThePythonsPassedOverSayWhyInTheLanguage() => InTheMarks(false, model =>
            {
                // The rows of Python are there once the window runs tools.
                model.UsePython(Dispatcher.CurrentDispatcher);
                GlobalSettingsViewModel settings = model.CreateGlobalSettings("Files");
                string reason = CadTexts.Join(
                    "3.12",
                    ": ",
                    CadTexts.Format("ui.python-installation.did-not-run-as-python", "python.exe")
                );
                ((List<string>)settings.PythonPassedOver).Add(reason);
                var left = new Queue<OptionsFileNode>(settings.FileNodes);
                var helps = new List<string>();

                while (left.Count > 0)
                {
                    OptionsFileNode node = left.Dequeue();
                    helps.Add(node.Help);

                    foreach (OptionsFileNode child in node.Children)
                    {
                        left.Enqueue(child);
                    }
                }

                string help = helps.First(h => h.Contains(reason));

                Assert.StartsWith("3.12: ⟦", CadUiLanguage.Show(reason));
                Assert.Contains(CadUiLanguage.Show(reason), CadUiLanguage.Show(help));
                model.DisposePython();
            });

        // A tab's button shows its words in the language, and the window goes to its page by the English.
        [Theory]
        [InlineData("eattedit", "Attribute|Text Options|Properties")]
        [InlineData("battman-edit", "Attribute|Text Options|Properties")]
        [InlineData("insert", "Current drawing|Recent|Favorites|Other drawing")]
        [InlineData("designcenter", "Folders|Open Drawings|History")]
        public void EachTabClickedShowsItsPageInAnyLanguage(string name, string tabs) => InTheMarks(false, model =>
            {
                Window window =
                    name == "designcenter"
                        ? new DesignCenterWindow(new DesignCenterViewModel(model))
                        : Make(model, name).Window;
                var radios = new List<System.Windows.Controls.RadioButton>();
                var left = new Queue<object>(new object[] { window });

                while (left.Count > 0)
                {
                    if (left.Dequeue() is DependencyObject element)
                    {
                        if (element is System.Windows.Controls.RadioButton radio)
                        {
                            radios.Add(radio);
                        }

                        foreach (object child in LogicalTreeHelper.GetChildren(element))
                        {
                            left.Enqueue(child);
                        }
                    }
                }

                object shown = window.GetType().GetProperty("Model").GetValue(window);
                PropertyInfo tab = shown.GetType().GetProperty("Tab");
                string[] english = tabs.Split('|');

                // From the last to the first: the first is the one the window opens on.
                foreach (string wanted in Enumerable.Reverse(english))
                {
                    radios.Single(r => (r.Content as string) == "⟦" + wanted + "⟧").IsChecked = true;
                    Assert.Equal(wanted, (string)tab.GetValue(shown));
                }
            });

        [Fact]
        public void TheLongerTextsAreDrawnWhereAFolderIsNamed()
        {
            string folder = Environment.GetEnvironmentVariable("OPENCAD2D_LONG_PICTURES");

            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            Directory.CreateDirectory(folder);
            InTheMarks(true, model =>
                Walk(
                    model,
                    (name, window, root) => Draw(window, root, Path.Combine(folder, name.Replace(':', '-') + ".png")),
                    new List<string>()
                )
            );
        }
    }
}
