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
        };

        // Data Extraction lists the types, properties and categories of objects as the engine names them, which are also
        // the columns the extraction writes.
        private static bool OfTheEngine(string window, string found) =>
            window.StartsWith("dataextraction-", StringComparison.Ordinal)
            && (
                found.StartsWith("CheckBox", StringComparison.Ordinal)
                || found.StartsWith("TextBlock", StringComparison.Ordinal)
            );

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
        };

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
                return CadAppUpdateDialogs.TryCreate(
                    model,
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
            root.Measure(new Size(width, double.IsNaN(window.Height) ? double.PositiveInfinity : window.Height));
            double height = double.IsNaN(window.Height) ? root.DesiredSize.Height : window.Height;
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

            foreach ((string name, Func<Window> make) in Others(model))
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
                                .Where(u => !OfTheEngine(name, u))
                                .Select(u => name + " | " + u)
                        );
                    },
                    none
                );
                Assert.True(walked > 40, walked + " windows; none for " + string.Join(", ", none));
                Assert.True(found.Count == 0, "none for " + string.Join(", ", none) + "\n" + string.Join("\n", found));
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
