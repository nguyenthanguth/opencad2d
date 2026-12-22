using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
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
    /// ETRANSMIT's four windows, laid out with none shown (drawn to PNG files where <c>UICD_SHOTS_DIR</c> is set), their
    /// view models, the command in the window and the work Esc stops. Every drawing is built in code.
    /// </summary>
    public sealed class EtransmitWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string Project => Path.Combine(_folder.FullPath, "Projects", "Tower");

        private string Styles => Path.Combine(_folder.FullPath, "PlotStyles");

        private string Drawing(string file, Action<DxfDatabase> edit = null)
        {
            string path = Path.Combine(Project, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            DxfDatabase database = CadTemplate.CreateMetric();
            edit?.Invoke(database);
            CadDocument.From(database, path).SaveAs(path);
            return path;
        }

        /// <summary>Ground floor.dwg attaching Axes.dwg and Survey 2024.dwg, which is not there, with a picture, a PDF, a plot style table and a font.</summary>
        private CadDocument Ground()
        {
            Directory.CreateDirectory(Styles);
            Drawing("Axes.dwg");
            File.WriteAllBytes(Path.Combine(Project, "logo.png"), new byte[22000]);
            File.WriteAllBytes(Path.Combine(Project, "Site plan.pdf"), Encoding.ASCII.GetBytes("%PDF-1.4\n"));
            File.WriteAllBytes(Path.Combine(Project, "vntime.shx"), new byte[38000]);
            File.WriteAllBytes(Path.Combine(Styles, "monochrome.ctb"), new byte[5000]);
            string path = Drawing("Ground floor.dwg", d =>
            {
                d.Layouts.Single(l => l.LayoutName == "Layout1").CurrentStyleSheet = "monochrome.ctb";
                d.TextStyleTable["Standard"].FileName = "vntime.shx";

                foreach (string name in new[] { "Axes", "Survey 2024" })
                {
                    d.ModelSpace.AppendEntity(
                        new DxfBlockReference(new GeoPoint3(0, 0, 0), d.AttachXref(name + ".dwg", name))
                    );
                }

                DxfRasterImageDef
                    .CreateImageDictionary(d)
                    .SetAt("logo", new DxfRasterImageDef("logo.png", new GeoVector2(40, 30)));
                DxfPdfDefinition.CreatePdfDictionary(d).SetAt("site", new DxfPdfDefinition("Site plan.pdf", "1"));
            });
            return CadDocument.Open(path);
        }

        private static CadTransmittalSetups Setups()
        {
            var setups = new CadTransmittalSetups();
            setups.Put(new CadTransmittalSetup { Name = "For the steel shop" });
            return setups;
        }

        private EtransmitViewModel Dialog() => new EtransmitViewModel(Ground(), Setups(), Styles);

        [Fact]
        public void CreateTransmittal_ShowsTheTreeOfTheDesign_AndABoxClearedLeavesTheFileOut()
        {
            OnSta(() =>
            {
                EtransmitViewModel dialog = Dialog();

                Assert.Equal(
                    new[]
                    {
                        "Current drawing: Ground floor.dwg",
                        "External References",
                        "Axes.dwg",
                        "Survey 2024.dwg",
                        "Image Attachments",
                        "logo.png",
                        "PDF Underlays",
                        "Site plan.pdf",
                        "Plot Style Tables",
                        "monochrome.ctb",
                        "Fonts",
                        "vntime.shx",
                    },
                    dialog.Rows.Select(r => r.Text).ToArray()
                );
                EtransmitNode missing = dialog.Rows.Single(r => r.Text == "Survey 2024.dwg");
                Assert.False(missing.IsEnabled);
                Assert.False(missing.IsChecked);
                Assert.Equal("Missing", missing.SizeText);
                Assert.StartsWith("6 files, ", dialog.FooterText);
                Assert.EndsWith(". 1 not found", dialog.FooterText);

                dialog.Rows.Single(r => r.Text == "Image Attachments").IsChecked = false;

                Assert.StartsWith("5 files, ", dialog.FooterText);
                Assert.Null(dialog.Rows[0].IsChecked);
                Assert.False(dialog.FileRows.Single(r => r.Name == "logo.png").IsIncluded);
                Assert.Equal("2018", dialog.FileRows.Single(r => r.Name == "Axes.dwg").Version);

                // Another setup lists the files again and keeps the box cleared.
                dialog.SelectedSetup = "For the steel shop";
                Assert.False(dialog.FileRows.Single(r => r.Name == "logo.png").IsIncluded);

                dialog.Notes = "Revision B, for tender.";
                Assert.Contains("Revision B, for tender.", dialog.ViewReport());
            });
        }

        [Fact]
        public void TheSetupDialogs_ChangeTheSetups_AndLeaveStandardItsName()
        {
            var setups = new CadTransmittalSetups();
            var dialog = new EtransmitSetupsViewModel(setups, @"D:\Projects\Tower\Ground floor.dwg")
            {
                AskName = ask => "Shop",
                ShowModify = modify =>
                {
                    Assert.Equal("Modify Transmittal Setup: Shop", modify.Title);
                    Assert.Equal(@"D:\Projects\Tower", modify.Folder);
                    Assert.Equal("Ground floor - Shop.zip", modify.NameShown);
                    modify.PackageTypeIndex = 1;
                    modify.FormatIndex = 3;
                    modify.IsAsIs = true;
                    modify.Bind = true;
                    modify.IsInsert = true;
                    return true;
                },
            };
            Assert.False(dialog.CanChange);
            dialog.Delete();
            Assert.Equal(new[] { "Standard" }, dialog.Names);

            dialog.New();

            CadTransmittalSetup shop = setups.Find("Shop");
            Assert.Equal(CadTransmittalPackageType.Folder, shop.PackageType);
            Assert.Equal("AC1024", shop.FileVersion);
            Assert.Equal(CadTransmittalPathOption.KeepAsIs, shop.PathOption);
            Assert.True(shop.BindExternalReferences);
            Assert.True(shop.BindAsInsert);
            Assert.True(dialog.CanChange);

            dialog.AskName = ask => "Works";
            dialog.Rename();
            Assert.Equal(new[] { "Standard", "Works" }, dialog.Names);
            string asked = null;
            dialog.ConfirmDelete = name =>
            {
                asked = name;
                return false;
            };
            dialog.Delete();
            Assert.Equal("Works", asked);
            Assert.Equal(new[] { "Standard", "Works" }, dialog.Names);
            dialog.ConfirmDelete = name => true;
            dialog.Delete();
            Assert.Equal(new[] { "Standard" }, dialog.Names);
        }

        [Fact]
        public void TheFourWindows_AreLaidOutAsTheDesignDrawsThem()
        {
            OnSta(() =>
            {
                EtransmitViewModel dialog = Dialog();
                dialog.Notes = "Revision B, for tender.\r\nSurvey to follow.";
                var create = new EtransmitWindow(dialog);
                Words(
                    create.Body,
                    create,
                    720,
                    468,
                    "etransmit-create",
                    "Create Transmittal",
                    "Files Tree",
                    "Files Table",
                    "Current drawing: Ground floor.dwg",
                    "Missing",
                    "Select a transmittal setup",
                    "Notes to include with this transmittal package"
                );

                var table = new EtransmitWindow(Dialog());
                ((RadioButton)table.FindName("TableTab")).IsChecked = true;
                Words(table.Body, table, 720, 468, "etransmit-table", "Name", "Path", "Version", "Size", "Date");

                var modify = new EtransmitSetupWindow(
                    new EtransmitSetupViewModel(new CadTransmittalSetup(), @"D:\Projects\Tower\Ground floor.dwg")
                );
                Words(
                    modify.Body,
                    modify,
                    640,
                    468,
                    "etransmit-modify",
                    "Modify Transmittal Setup: Standard",
                    "Transmittal package type",
                    "File format",
                    "Transmittal file folder",
                    "Path options",
                    "Actions",
                    "Include options"
                );

                var setups = new EtransmitSetupsWindow(new EtransmitSetupsViewModel(Setups(), null));
                Words(setups.Body, setups, 360, 232, "etransmit-setups", "Transmittal Setups", "For the steel shop");

                TransmittalReportWindow report = TransmittalReportWindow.ForTransmittal(
                    Dialog().ViewReport(),
                    @"D:\Projects\Tower\Ground floor - Standard.txt"
                );
                Words(report.Body, report, 640, 480, "etransmit-report", "View Transmittal Report");
            });
        }

        [Fact]
        public void Etransmit_InTheWindow_AsksToSaveFirst_AndWritesThePackage()
        {
            OnSta(() =>
            {
                Ground();
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                Assert.True(model.Open(Path.Combine(Project, "Ground floor.dwg")));
                string zip = Path.Combine(_folder.FullPath, "out.zip");
                int asked = 0;
                model.ConfirmEtransmitSave = document =>
                {
                    asked++;
                    return false;
                };
                model.ShowEtransmit = dialog =>
                {
                    dialog.AskPackagePath = offered => zip;
                    return dialog.Accept();
                };

                model.StartCommand("ETRANSMIT");

                Assert.Equal(0, asked);
                Assert.True(File.Exists(zip));
                Assert.Contains("Transmittal created: " + zip + ".", model.History);
                Assert.Contains("Not found: Survey 2024.dwg", model.History);

                File.Delete(zip);
                model.StartCommand("LINE");
                model.Session.Feed("0,0");
                model.Session.Feed("10,0");
                model.Session.Enter();
                model.StartCommand("ETRANSMIT");

                Assert.Equal(1, asked);
                Assert.False(File.Exists(zip));
                Assert.Contains("The transmittal was canceled.", model.History);
            });
        }

        [Fact]
        public void TheVersionColumn_IsReadOfADrawingAnotherProgramHoldsOpen()
        {
            OnSta(() =>
            {
                CadDocument document = Ground();
                using (new FileStream(document.FileName, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    var dialog = new EtransmitViewModel(document, Setups(), Styles);

                    Assert.Equal("2018", dialog.FileRows.Single(r => r.Name == "Ground floor.dwg").Version);
                }
            });
        }

        [Fact]
        public void TheWindow_AsksOnceBeforeItOverwrites_AndSaysWhatItChanged()
        {
            OnSta(() =>
            {
                Ground();
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                Assert.True(model.Open(Path.Combine(Project, "Ground floor.dwg")));
                string folder = Path.Combine(_folder.FullPath, "theirs");
                Directory.CreateDirectory(folder);
                string theirs = Path.Combine(folder, "logo.png");
                File.WriteAllText(theirs, "theirs");
                File.WriteAllText(Path.Combine(folder, "Axes.dwg"), "theirs");
                model.ShowEtransmit = dialog =>
                {
                    dialog.SelectedSetup = "Standard";
                    dialog.Setups.Current.PackageType = CadTransmittalPackageType.Folder;
                    dialog.Setups.Current.FileVersion = "AC1024";
                    dialog.SetupsChanged();
                    dialog.AskPackagePath = offered => folder;
                    return dialog.Accept();
                };
                var asked = new List<string>();
                bool answer = false;
                model.ConfirmEtransmitOverwrite = names =>
                {
                    asked.Add(string.Join("|", names.Select(Path.GetFileName)));
                    return answer;
                };

                model.StartCommand("ETRANSMIT");

                Assert.Equal(new[] { "Axes.dwg|logo.png" }, asked);
                Assert.Equal("theirs", File.ReadAllText(theirs));
                Assert.Contains("The transmittal was canceled.", model.History);

                answer = true;
                model.StartCommand("ETRANSMIT");

                Assert.NotEqual("theirs", File.ReadAllText(theirs));
                Assert.Contains(model.History, l => l.StartsWith("Ground floor.dwg: ", StringComparison.Ordinal));
            });
        }

        [Fact]
        public void ASetupChosenAtTheCommandLine_IsKeptAtOnce_AndADrawingThatIsGoneIsNotFound()
        {
            OnSta(() =>
            {
                Ground();
                string settings = Path.Combine(_folder.FullPath, "settings.json");
                var model = new MainViewModel { SettingsPath = settings };
                string path = Path.Combine(Project, "Ground floor.dwg");
                Assert.True(model.Open(path));
                model.Session.TransmittalSetups.Put(new CadTransmittalSetup { Name = "Shop" });

                model.StartCommand("-ETRANSMIT");
                model.Session.Feed("CH");
                model.Session.Feed("Shop");

                Assert.Equal("Shop", GlobalSettings.Load(settings).TransmittalSetups.Current.Name);
                model.Session.Escape();

                int dialogs = 0;
                model.ShowEtransmit = dialog =>
                {
                    dialogs++;
                    return false;
                };
                File.Move(path, path + ".gone");
                model.StartCommand("ETRANSMIT");

                Assert.Equal(0, dialogs);
                Assert.Contains("Not found: " + path, model.History);
            });
        }

        [Fact]
        public void AFolderPackage_IsPickedWithTheFolderDialog()
        {
            OnSta(() =>
            {
                CadTransmittalSetups setups = Setups();
                setups.Current.PackageType = CadTransmittalPackageType.Folder;
                var dialog = new EtransmitViewModel(Ground(), setups, Styles);
                var window = new EtransmitWindow(dialog);
                string picked = Path.Combine(_folder.FullPath, "picked");
                window.PickFolder = (owner, title, start) =>
                {
                    Assert.Equal(Project, start);
                    return picked;
                };

                Assert.True(dialog.Accept());

                Assert.Equal(picked, dialog.PackagePath);
                window.Close();
            });
        }

        [Fact]
        public void TheDrawingsOwnFolderPicked_TakesAFolderOfThePackagesNameInIt()
        {
            OnSta(() =>
            {
                CadTransmittalSetups setups = Setups();
                setups.Current.PackageType = CadTransmittalPackageType.Folder;
                var dialog = new EtransmitViewModel(Ground(), setups, Styles);

                // The folder the picker starts in, taken as it stands.
                dialog.AskPackagePath = offered => Project;

                Assert.True(dialog.Accept());

                Assert.Equal(Path.Combine(Project, dialog.Transmittal.PackageName), dialog.PackagePath);
                dialog.Transmittal.Write(dialog.Files, dialog.PackagePath);
                Assert.True(File.Exists(Path.Combine(dialog.PackagePath, "Ground floor.dwg")));
            });
        }

        [Fact]
        public void Esc_StopsTheWork_AndAnErrorOfTheWorkComesThrough()
        {
            OnSta(() =>
            {
                Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
                var meter = new Progress<double>();

                Assert.Throws<OperationCanceledException>(() =>
                    StoppableWork.Run(
                        (share, stop) =>
                        {
                            dispatcher.Invoke(() =>
                            {
                                var escape = new MSG { message = 0x0100, wParam = new IntPtr(0x1B) };
                                ComponentDispatcher.RaiseThreadMessage(ref escape);
                            });
                            stop.ThrowIfCancellationRequested();
                        },
                        meter
                    )
                );
                Assert.Throws<IOException>(() =>
                    StoppableWork.Run((share, stop) => throw new IOException("no"), meter)
                );
            });
        }

        private static void Words(
            FrameworkElement body,
            Window window,
            double width,
            double height,
            string name,
            params string[] expected
        )
        {
            try
            {
                object context = window.DataContext;
                CadAppHost.TakeOut(window, body);
                body.DataContext = context;
                body.Width = width;
                body.Height = height;

                for (int pass = 0; pass < 2; pass++)
                {
                    body.Measure(new Size(width, height));
                    body.Arrange(new Rect(0, 0, width, height));
                    body.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                }

                Png(body, name);
                List<string> words = Descendants(body)
                    .Select(d => d is TextBlock text ? text.Text : (d as RadioButton)?.Content as string)
                    .Where(w => w != null)
                    .ToList();

                foreach (string word in expected)
                {
                    Assert.Contains(word, words);
                }
            }
            finally
            {
                window.Close();
            }
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }

        private static void Png(FrameworkElement element, string name)
        {
            string folder = Environment.GetEnvironmentVariable("UICD_SHOTS_DIR");

            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            Directory.CreateDirectory(folder);
            var bitmap = new RenderTargetBitmap(
                (int)Math.Ceiling(element.ActualWidth),
                (int)Math.Ceiling(element.ActualHeight),
                96,
                96,
                PixelFormats.Pbgra32
            );
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (FileStream stream = File.Create(Path.Combine(folder, name + ".png")))
            {
                encoder.Save(stream);
            }
        }

        // The one place this file makes a thread: its dispatcher is shut down at its end.
        private static void OnSta(Action test)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }
    }
}
