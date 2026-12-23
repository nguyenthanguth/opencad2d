using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ETRANSMIT: a drawing and what it needs in one zip or folder, written from copies, whose references are found again
    /// wherever it is opened. Every drawing is built in code in a temporary folder.
    /// </summary>
    public sealed class EtransmitTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "etransmit-" + Guid.NewGuid().ToString("N")
        );

        public EtransmitTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(CadSettingsFile.LongDirectoryIfNeeded(_folder), true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private string Project => Path.Combine(_folder, "Projects", "Tower");

        private string Outside => Path.Combine(_folder, "Outside");

        private string Fonts => Path.Combine(_folder, "Fonts");

        private string Styles => Path.Combine(_folder, "PlotStyles");

        private static string Bytes(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
            return path;
        }

        private static string Save(DxfDatabase database, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            CadDocument.From(database, Path.GetFileName(path)).SaveAs(path);
            return path;
        }

        private static void Xref(DxfDatabase database, string path, string name) =>
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), database.AttachXref(path, name))
            );

        private static void Image(DxfDatabase database, string path, string name)
        {
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(database);
            var definition = new DxfRasterImageDef(path, new GeoVector2(40, 30));
            images.SetAt(name, definition);
            database.ModelSpace.AppendEntity(new DxfRasterImage(definition));
        }

        private static void Underlay(DxfDatabase database, string path, string name)
        {
            var definition = new DxfPdfDefinition(path, "1");
            DxfPdfDefinition.CreatePdfDictionary(database).SetAt(name, definition);
            database.ModelSpace.AppendEntity(new DxfPdfUnderlay(definition));
        }

        /// <summary>
        /// plan.dwg of the project, plotted with tower.ctb, in custom.shx, attaching Model\grid.dwg (which attaches
        /// axes\axes.dwg and shows its own logo.png), showing Outside\logo.png and underlaying Outside\site.pdf.
        /// </summary>
        private string Plan()
        {
            Bytes(Path.Combine(Project, "Model", "logo.png"), "the grid's logo");
            Bytes(Path.Combine(Outside, "logo.png"), "the plan's logo");
            Bytes(Path.Combine(Outside, "site.pdf"), "%PDF-1.4\n");
            Bytes(Path.Combine(Fonts, "custom.shx"), "font bytes");
            Bytes(Path.Combine(Styles, "tower.ctb"), "plot style bytes");

            DxfDatabase axes = SheetSetTestDrawings.Build("Sheet");
            Save(axes, Path.Combine(Project, "Model", "axes", "axes.dwg"));

            DxfDatabase grid = SheetSetTestDrawings.Build("Sheet");
            grid.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            grid.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(9, 0, 0)) { Layer = "WALL" }
            );
            Xref(grid, "axes\\axes.dwg", "axes");
            Image(grid, ".\\logo.png", "gridlogo");
            Save(grid, Path.Combine(Project, "Model", "grid.dwg"));

            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            DxfLayout sheet = plan.Layouts.Single(l => l.LayoutName == "Sheet");
            sheet.CurrentStyleSheet = "tower.ctb";
            sheet.PlotConfigurationName = "DWG To PDF.pc3";
            plan.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Custom", FileName = "custom.shx" });
            plan.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Windows", FileName = "arial.ttf" });
            Xref(plan, Path.Combine(Project, "Model", "grid.dwg"), "grid");
            Image(plan, Path.Combine(Outside, "logo.png"), "logo");
            DxfPdfDefinition
                .CreatePdfDictionary(plan)
                .SetAt("site", new DxfPdfDefinition(Path.Combine(Outside, "site.pdf"), "1"));
            return Save(plan, Path.Combine(Project, "plan.dwg"));
        }

        private CadDocument Open(string path)
        {
            CadDocument document = CadDocument.Open(path);
            document.SupportFolders = new[] { Fonts };
            return document;
        }

        private CadTransmittal Transmittal(string path, CadTransmittalSetup setup = null) =>
            CadTransmittal.ForDrawing(Open(path), setup ?? new CadTransmittalSetup(), Styles);

        private static List<string> Entries(string zip)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zip))
            {
                return archive.Entries.Select(e => e.FullName).ToList();
            }
        }

        private static void Extract(string zip, string into)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zip))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string path = Path.Combine(into, entry.FullName.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    entry.ExtractToFile(path, true);
                }
            }
        }

        /// <summary>Every path each drawing under a folder names, written relative, is a file from that drawing's folder; gives their number.</summary>
        private static int Resolved(string folder)
        {
            int count = 0;

            foreach (string drawing in Directory.GetFiles(folder, "*.dwg", SearchOption.AllDirectories))
            {
                foreach (CadTransmittalScan.Reference reference in CadTransmittalScan.Read(drawing).References)
                {
                    Assert.False(Path.IsPathRooted(reference.Text), drawing + " names " + reference.Text);
                    Assert.True(
                        File.Exists(Path.Combine(Path.GetDirectoryName(drawing), reference.Text)),
                        drawing + " names " + reference.Text
                    );
                    count++;
                }
            }

            return count;
        }

        private Dictionary<string, string> Snapshot() =>
            Directory
                .GetFiles(_folder, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(f => f, f => Convert.ToBase64String(File.ReadAllBytes(f)));

        private string Zip => Path.Combine(_folder, "out", "package.zip");

        private static string[] Found(IEnumerable<CadTransmittalFile> files) =>
            files.Where(f => f.IsFound).Select(f => f.Kind + " " + f.Name).ToArray();

        // ----- the list -----

        [Fact]
        public void TheList_HoldsNestedReferencesImagesUnderlaysTablesAndFonts_NotWindowsFonts()
        {
            IReadOnlyList<CadTransmittalFile> files = Transmittal(Plan()).Gather(null);

            Assert.Equal(
                new[]
                {
                    "Sheet plan.dwg",
                    "ExternalReference axes.dwg",
                    "ExternalReference grid.dwg",
                    "Image logo (2).png",
                    "Image logo.png",
                    "PdfUnderlay site.pdf",
                    "PlotStyleTable tower.ctb",
                    "Font custom.shx",
                },
                files
                    .Where(f => f.IsFound && f.Name != "txt.shx")
                    .Select(f => f.Kind + " " + f.PathInZip)
                    .Select(s => s)
                    .ToArray()
            );
            Assert.DoesNotContain(files, f => f.Name.Equals("arial.ttf", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void AFileNamedTwiceAndACircularPair_AreListedOnce()
        {
            string a = Path.Combine(Project, "a.dwg");
            string b = Path.Combine(Project, "b.dwg");
            DxfDatabase second = SheetSetTestDrawings.Build("Sheet");
            Xref(second, "a.dwg", "a");
            Save(second, b);
            DxfDatabase first = SheetSetTestDrawings.Build("Sheet");
            Xref(first, "b.dwg", "one");
            Xref(first, b, "two");
            Save(first, a);

            IReadOnlyList<CadTransmittalFile> files = Transmittal(a).Gather(null);

            Assert.Equal(new[] { "Sheet a.dwg", "ExternalReference b.dwg" }, Found(files));
            Transmittal(a).Write(files, Zip);
        }

        [Fact]
        public void AMissingFile_IsListedUnticked_NamedInTheReport_AndStopsNothing()
        {
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Xref(plan, "Survey 2024.dwg", "survey");
            plan.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Gone", FileName = "nowhere" });
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            CadTransmittal transmittal = Transmittal(path);

            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            CadTransmittalResult result = transmittal.Write(files, Zip);

            CadTransmittalFile[] missing = files.Where(f => !f.IsFound).ToArray();
            Assert.Equal(new[] { "Survey 2024.dwg", "nowhere.shx" }, missing.Select(f => f.Reference).ToArray());
            Assert.All(missing, f => Assert.False(f.IsIncluded));
            Assert.Contains(
                "The following files could not be located:\r\n  nowhere.shx\r\n  Survey 2024.dwg\r\n\r\nNot sent, supplied with AutoCAD: txt.shx\r\n",
                result.Report
            );
            Assert.Equal(new[] { "package.txt", "plan.dwg" }, Entries(Zip).OrderBy(e => e).ToArray());
        }

        [Fact]
        public void AnUnloadedReference_IsLeftOut_UntilTheSetupIncludesIt()
        {
            string path = Plan();
            CadDocument document = CadDocument.Open(path);
            var session = new CadCommandSession(document);
            session.Start("-XREF");
            session.Feed("Unload");
            session.Feed("grid");
            session.Escape();
            document.Save();

            Assert.DoesNotContain(Transmittal(path).Gather(null), f => f.Name == "grid.dwg");
            Assert.Contains(Transmittal(path, new CadTransmittalSetup { IncludeUnloaded = true }).Gather(null), f =>
                f.Name == "grid.dwg"
            );
        }

        [Fact]
        public void WithoutFonts_NoFontIsListed_AndAnAddedFileIs()
        {
            string path = Plan();
            string note = Bytes(Path.Combine(Outside, "note.txt"), "a note");
            CadTransmittal transmittal = Transmittal(path, new CadTransmittalSetup { IncludeFonts = false });
            transmittal.AddFile(note);

            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            CadTransmittalResult result = transmittal.Write(files, Zip);

            Assert.DoesNotContain(files, f => f.Kind == CadTransmittalFileKind.Font);
            Assert.Contains("note.txt", Entries(Zip));
            Assert.Contains("The transmitter added the following files:\r\n  .\\note.txt\r\n", result.Report);
        }

        // ----- the path options -----

        [Theory]
        [InlineData(CadTransmittalPathOption.OrganizedFolders)]
        [InlineData(CadTransmittalPathOption.OneFolder)]
        [InlineData(CadTransmittalPathOption.KeepAsIs)]
        public void EachPathOption_OpensElsewhereWithItsReferencesFound_AndNothingOnDiskChanges(
            CadTransmittalPathOption option
        )
        {
            string path = Plan();
            Dictionary<string, string> before = Snapshot();
            CadDocument document = Open(path);
            CadTransmittal transmittal = CadTransmittal.ForDrawing(
                document,
                new CadTransmittalSetup { PathOption = option },
                Styles
            );

            transmittal.Write(transmittal.Gather(null), Zip);

            Assert.Equal(before, Snapshot());
            Assert.False(document.IsModified);
            Assert.False(document.CanUndo);
            string elsewhere = Path.Combine(_folder, "Elsewhere");
            Extract(Zip, elsewhere);
            Directory.Delete(Project, true);
            Directory.Delete(Outside, true);
            Assert.Equal(5, Resolved(elsewhere));
        }

        [Fact]
        public void TheLayouts_AreAsTheirOptionsSay()
        {
            string path = Plan();
            string drive = Path.GetFullPath(Project).Replace(":", string.Empty).Replace('\\', '/');

            string[] Places(CadTransmittalPathOption option)
            {
                CadTransmittal transmittal = Transmittal(
                    path,
                    new CadTransmittalSetup { PathOption = option, IncludeFonts = false }
                );
                transmittal.Write(transmittal.Gather(null), Zip);
                return Entries(Zip).OrderBy(e => e, StringComparer.Ordinal).ToArray();
            }

            Assert.Equal(
                new[]
                {
                    "axes.dwg",
                    "grid.dwg",
                    "logo (2).png",
                    "logo.png",
                    "package.txt",
                    "plan.dwg",
                    "site.pdf",
                    "tower.ctb",
                },
                Places(CadTransmittalPathOption.OneFolder)
            );
            Assert.Equal(
                new[]
                {
                    "Files/logo.png",
                    "Files/site.pdf",
                    "Files/tower.ctb",
                    "Model/axes/axes.dwg",
                    "Model/grid.dwg",
                    "Model/logo.png",
                    "package.txt",
                    "plan.dwg",
                },
                Places(CadTransmittalPathOption.OrganizedFolders)
            );
            Assert.Contains(drive + "/Model/axes/axes.dwg", Places(CadTransmittalPathOption.KeepAsIs));
        }

        // ----- package types and actions -----

        [Fact]
        public void AFolder_HoldsTheFilesAndTheReport_AndKeepsWhatElseIsThere()
        {
            string path = Plan();
            var setup = new CadTransmittalSetup { PackageType = CadTransmittalPackageType.Folder };
            CadTransmittal transmittal = Transmittal(path, setup);
            string folder = transmittal.PackagePath();
            Assert.Equal(Path.Combine(Project, "plan - Standard"), folder);

            transmittal.Write(transmittal.Gather(null), folder);
            string mine = Bytes(Path.Combine(folder, "mine.txt"), "mine");
            transmittal.Write(transmittal.Gather(null), folder);

            Assert.True(File.Exists(mine));
            Assert.True(File.Exists(Path.Combine(folder, "plan - Standard.txt")));
            Assert.Equal(5, Resolved(folder));
            Assert.Equal(
                new[] { "plan - Standard" },
                Directory.GetDirectories(Project, "plan*").Select(Path.GetFileName)
            );
        }

        [Fact]
        public void AVersion_IsWhatEveryDrawingOfThePackageIsSavedIn()
        {
            string path = Plan();
            CadTransmittal transmittal = Transmittal(path, new CadTransmittalSetup { FileVersion = "AC1015" });

            transmittal.Write(transmittal.Gather(null), Zip);

            string elsewhere = Path.Combine(_folder, "Elsewhere");
            Extract(Zip, elsewhere);
            string[] drawings = Directory.GetFiles(elsewhere, "*.dwg");
            Assert.Equal(3, drawings.Length);
            Assert.All(drawings, d => Assert.Equal("AC1015", Encoding.ASCII.GetString(File.ReadAllBytes(d), 0, 6)));
        }

        [Theory]
        [InlineData(false, "grid$0$WALL")]
        [InlineData(true, "WALL")]
        public void Bind_TakesTheReferencesIntoTheDrawing_WhichThenGoesWithoutThem(bool insert, string layer)
        {
            string path = Plan();
            Dictionary<string, string> before = Snapshot();
            var setup = new CadTransmittalSetup { BindExternalReferences = true, BindAsInsert = insert };
            CadTransmittal transmittal = Transmittal(path, setup);

            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), Zip);

            Assert.Equal(before, Snapshot());
            Assert.DoesNotContain("grid.dwg", Entries(Zip));
            Assert.DoesNotContain("axes.dwg", Entries(Zip));
            string elsewhere = Path.Combine(_folder, "Elsewhere");
            Extract(Zip, elsewhere);
            DxfDatabase plan = CadDrawingFile.Open(Path.Combine(elsewhere, "plan.dwg"));
            Assert.DoesNotContain(plan.BlockTable, b => b.IsFromExternalReference);
            Assert.True(plan.BlockTable.Has("grid") && plan.BlockTable.Has("axes"));
            Assert.True(
                plan.LayerTable.Has(layer),
                string.Join("|", plan.LayerTable.Select(l => l.Name)) + " / " + string.Join("|", result.Changes)
            );
            Assert.Equal(3, Resolved(elsewhere));
            Assert.Contains("was bound", string.Join("\n", result.Changes));
        }

        [Fact]
        public void PurgeAndThePlotter_AreDoneOnTheCopyOnly()
        {
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            plan.LayerTable.Add(new DxfLayerTableRecord { Name = "UNUSED" });
            plan.Layouts.Single(l => l.LayoutName == "Sheet").PlotConfigurationName = "DWG To PDF.pc3";
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            byte[] before = File.ReadAllBytes(path);
            CadTransmittal transmittal = Transmittal(path, new CadTransmittalSetup { Purge = true });

            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), Zip);

            Assert.Equal(before, File.ReadAllBytes(path));
            string elsewhere = Path.Combine(_folder, "Elsewhere");
            Extract(Zip, elsewhere);
            DxfDatabase copy = CadDrawingFile.Open(Path.Combine(elsewhere, "plan.dwg"));
            Assert.True(!copy.LayerTable.Has("UNUSED"), string.Join("|", result.Changes));
            Assert.Equal(
                "none_device",
                copy.Layouts.Single(l => l.LayoutName == "Sheet").PlotConfigurationName,
                ignoreCase: true
            );
        }

        [Fact]
        public void VietnameseNames_AreKeptInTheZip()
        {
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Image(plan, "ảnh mặt đứng.png", "anh");
            Bytes(Path.Combine(Project, "ảnh mặt đứng.png"), "anh");
            string path = Save(plan, Path.Combine(Project, "Mặt bằng tầng trệt.dwg"));
            CadTransmittal transmittal = Transmittal(path, new CadTransmittalSetup { IncludeFonts = false });

            transmittal.Write(transmittal.Gather(null), Zip);

            Assert.Contains("Mặt bằng tầng trệt.dwg", Entries(Zip));
            Assert.Contains("ảnh mặt đứng.png", Entries(Zip));
        }

        [Fact]
        public void APathOfMoreThan260Characters_IsSentAndWrittenAsAFolder()
        {
            string deep = Path.Combine(Project, new string('a', 100), new string('b', 100), new string('c', 60));
            string picture = Path.Combine(deep, "picture.png");
            Directory.CreateDirectory(CadSettingsFile.LongDirectoryIfNeeded(deep));
            File.WriteAllText(CadSettingsFile.LongIfNeeded(picture), "picture");
            Assert.True(picture.Length > 260);
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Image(plan, picture, "picture");
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            var setup = new CadTransmittalSetup
            {
                PackageType = CadTransmittalPackageType.Folder,
                PathOption = CadTransmittalPathOption.OrganizedFolders,
            };
            CadTransmittal transmittal = Transmittal(path, setup);
            string folder = Path.Combine(_folder, "out", "deep");

            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            transmittal.Write(files, folder);

            CadTransmittalFile sent = Assert.Single(files, f => f.Name == "picture.png");
            Assert.True(sent.IsFound);
            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(Path.Combine(folder, sent.PathInZip))));
        }

        // ----- nothing left behind -----

        private string Work => Path.Combine(_folder, "work");

        private int Temporaries() => Directory.Exists(Work) ? Directory.GetFileSystemEntries(Work).Length : 0;

        private sealed class StopAt : IProgress<double>
        {
            internal CancellationTokenSource Source = new CancellationTokenSource();
            internal double Share;

            public void Report(double value)
            {
                if (value >= Share)
                {
                    Source.Cancel();
                }
            }
        }

        [Theory]
        [InlineData(CadTransmittalPackageType.Zip, 0.2)]
        [InlineData(CadTransmittalPackageType.Zip, 0.7)]
        [InlineData(CadTransmittalPackageType.Folder, 0.7)]
        public void Cancel_LeavesNoPackageAndNoTemporaryFile(CadTransmittalPackageType type, double share)
        {
            string path = Plan();
            CadTransmittal transmittal = Transmittal(path, new CadTransmittalSetup { PackageType = type });
            Directory.CreateDirectory(Work);
            transmittal.WorkFolder = Work;
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            int temporaries = Temporaries();
            var stop = new StopAt { Share = share };
            string target = Path.Combine(_folder, "out", "new", "package.zip");

            Assert.ThrowsAny<OperationCanceledException>(() =>
                transmittal.Write(files, target, stop, stop.Source.Token)
            );

            Assert.False(Directory.Exists(Path.Combine(_folder, "out")));
            Assert.Equal(temporaries, Temporaries());
        }

        [Theory]
        [InlineData(CadTransmittalPackageType.Zip)]
        [InlineData(CadTransmittalPackageType.Folder)]
        public void AFolderThatCannotBeWritten_FailsWithNothingLeft(CadTransmittalPackageType type)
        {
            string path = Plan();
            CadTransmittal transmittal = Transmittal(path, new CadTransmittalSetup { PackageType = type });
            Directory.CreateDirectory(Work);
            transmittal.WorkFolder = Work;
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            string file = Bytes(Path.Combine(_folder, "afile"), "not a folder");
            int temporaries = Temporaries();

            Assert.ThrowsAny<IOException>(() => transmittal.Write(files, Path.Combine(file, "package.zip")));

            Assert.Equal(temporaries, Temporaries());
            Assert.Equal("not a folder", File.ReadAllText(file));
        }

        [Fact]
        public void TheName_IsIncrementedWhereOneIsThere()
        {
            string path = Plan();
            var setup = new CadTransmittalSetup { NameRule = CadTransmittalNameRule.Increment };

            Assert.Equal(Path.Combine(Project, "plan - Standard.zip"), Transmittal(path, setup).PackagePath());
            Bytes(Path.Combine(Project, "plan - Standard.zip"), "x");
            Assert.Equal(Path.Combine(Project, "plan - Standard1.zip"), Transmittal(path, setup).PackagePath());
        }

        // ----- setups -----

        [Fact]
        public void Standard_IsNeverRenamedNorDeleted_AndTheSetupsAreKeptInTheSettings()
        {
            var settings = new GlobalSettings();
            CadTransmittalSetups setups = settings.TransmittalSetups;
            Assert.False(setups.Rename("Standard", "Mine"));
            Assert.False(setups.Remove("Standard"));
            setups.Put(
                new CadTransmittalSetup
                {
                    Name = "For the steel shop",
                    PackageType = CadTransmittalPackageType.Folder,
                    PathOption = CadTransmittalPathOption.KeepAsIs,
                    FileVersion = "AC1024",
                    Purge = true,
                    IncludeFonts = false,
                    Description = "steel",
                }
            );
            setups.Current = setups.Find("for the steel shop");
            string file = Path.Combine(_folder, "settings.json");

            settings.Save(file);
            CadTransmittalSetups read = GlobalSettings.Load(file).TransmittalSetups;

            Assert.Equal(new[] { "Standard", "For the steel shop" }, read.All.Select(s => s.Name).ToArray());
            CadTransmittalSetup steel = read.Current;
            Assert.Equal("For the steel shop", steel.Name);
            Assert.Equal(CadTransmittalPackageType.Folder, steel.PackageType);
            Assert.Equal(CadTransmittalPathOption.KeepAsIs, steel.PathOption);
            Assert.Equal("AC1024", steel.FileVersion);
            Assert.True(steel.Purge);
            Assert.False(steel.IncludeFonts);
            Assert.Equal("steel", steel.Description);
        }

        // ----- the command -----

        private static CadCommandSession Run(CadDocument document, params string[] answers)
        {
            var session = new CadCommandSession(document);
            session.Start(answers[0]);

            foreach (string answer in answers.Skip(1))
            {
                if (answer.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(answer);
                }
            }

            return session;
        }

        [Fact]
        public void TypedEtransmit_CreatesThePackage_InTheWordsOfAutoCad()
        {
            string path = Plan();

            CadCommandSession session = Run(Open(path), "-ETRANSMIT", "C", "");

            string said = string.Join("\n", session.History);
            Assert.Contains("Current transmittal setup: Standard", said);
            Assert.Contains(
                "Enter an option [Create transmittal package/Report only/CUrrent setup/CHoose setup]",
                said
            );
            Assert.Contains("Transmittal name and location:", said);
            Assert.Contains("Transmittal created: " + Path.Combine(Project, "plan - Standard.zip") + ".", said);
            Assert.True(File.Exists(Path.Combine(Project, "plan - Standard.zip")));
        }

        [Fact]
        public void TypedEtransmit_ReportOnly_WritesTheReportAlone()
        {
            string path = Plan();
            string report = Path.Combine(_folder, "r.txt");

            Run(Open(path), "-ETRANSMIT", "", report);

            Assert.StartsWith("Transmittal Report:\r\n", File.ReadAllText(report));
            Assert.Empty(Directory.GetFiles(Project, "*.zip"));
        }

        [Fact]
        public void TypedEtransmit_ChoosesASetup()
        {
            string path = Plan();
            var session = new CadCommandSession(Open(path));
            session.TransmittalSetups.Put(new CadTransmittalSetup { Name = "Shop" });

            session.Start("-ETRANSMIT");
            session.Feed("CH");
            session.Feed("?");
            session.Feed("nobody");
            session.Feed("shop");
            session.Feed("C");
            session.Enter();

            string said = string.Join("\n", session.History);
            Assert.Contains("Transmittal setup not found.", said);
            Assert.True(File.Exists(Path.Combine(Project, "plan - Shop.zip")), said);
        }

        [Fact]
        public void ADrawingWithChanges_IsAskedToBeSaved_AndNoEndsTheCommand()
        {
            string path = Plan();
            CadDocument document = Open(path);
            var session = new CadCommandSession(document);
            session.Start("LINE");
            session.Feed("0,0");
            session.Feed("10,0");
            session.Enter();
            byte[] before = File.ReadAllBytes(path);

            session.Start("-ETRANSMIT");
            Assert.Contains(
                "You must save changes before continuing with eTransmit.  Save changes to " + document.FileName,
                session.Prompt.Text
            );
            session.Feed("No");

            Assert.False(session.IsRunning);
            Assert.True(document.IsModified);
            Assert.Equal(before, File.ReadAllBytes(path));

            session.Start("-ETRANSMIT");
            session.Enter();
            session.Feed("C");
            session.Enter();

            Assert.False(document.IsModified);
            Assert.True(File.Exists(Path.Combine(Project, "plan - Standard.zip")));
        }

        [Fact]
        public void Etransmit_AsksTheWindow_ButNotForARoutine()
        {
            string path = Plan();
            var session = new CadCommandSession(Open(path));
            int windows = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "ETRANSMIT")
                {
                    windows++;
                    e.Handled = true;
                }
            };

            session.Start("ETRANSMIT");
            Assert.Equal(1, windows);

            string report = Path.Combine(_folder, "lisp.txt").Replace('\\', '/');
            session.Feed("(command \"-ETRANSMIT\" \"R\" \"" + report + "\")");

            Assert.Equal(1, windows);
            Assert.True(File.Exists(report), string.Join("\n", session.History));
        }

        // ----- round 1: the user's files -----

        private static CadCommandSession With(CadDocument document, CadTransmittalSetup setup, params string[] answers)
        {
            var session = new CadCommandSession(document);
            setup.Name = "S";
            session.TransmittalSetups.Put(setup);
            session.TransmittalSetups.Current = session.TransmittalSetups.Find("S");
            session.Start(answers[0]);

            foreach (string answer in answers.Skip(1))
            {
                if (answer.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(answer);
                }
            }

            return session;
        }

        private static string Said(CadCommandSession session) => string.Join("\n", session.History);

        private static CadTransmittalSetup AsFolder(CadTransmittalNameRule rule = CadTransmittalNameRule.Prompt) =>
            new CadTransmittalSetup
            {
                PackageType = CadTransmittalPackageType.Folder,
                NameRule = rule,
                IncludeFonts = false,
            };

        private Dictionary<string, string> Under(string folder) =>
            Directory
                .GetFiles(folder, "*", SearchOption.AllDirectories)
                .ToDictionary(f => f, f => Convert.ToBase64String(File.ReadAllBytes(f)));

        /// <summary>plan.dwg showing img\logo.png, and a logo.png of its own folder that it does not show.</summary>
        private string Logos()
        {
            Bytes(Path.Combine(Project, "img", "logo.png"), "shown");
            Bytes(Path.Combine(Project, "logo.png"), "not in the drawing");
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Image(plan, "img\\logo.png", "logo");
            return Save(plan, Path.Combine(Project, "plan.dwg"));
        }

        [Fact]
        public void TypedIntoTheDrawingsOwnFolder_IsRefused_AndNothingChanges()
        {
            string path = Logos();
            Dictionary<string, string> before = Under(Project);

            CadCommandSession session = With(Open(path), AsFolder(), "-ETRANSMIT", "C", Project);

            Assert.Equal(before, Under(Project));
            Assert.Contains("Transmittal creation failed. The package would overwrite", Said(session));
        }

        [Theory]
        [InlineData("own")]
        [InlineData("upper case")]
        [InlineData("closing slash")]
        [InlineData("dots")]
        [InlineData("above, organized")]
        public void AFolderPackage_NeverWritesOverAFileItIsMadeOf(string where)
        {
            string path = Logos();
            CadTransmittalSetup setup = AsFolder();
            string folder =
                where == "upper case" ? Project.ToUpperInvariant()
                : where == "closing slash" ? Project + "\\"
                : where == "dots" ? Path.Combine(Project, "img", "..")
                : Project;

            if (where == "above, organized")
            {
                setup.PathOption = CadTransmittalPathOption.OrganizedFolders;
                setup.RootFolder = Path.GetDirectoryName(Project);
                folder = Path.GetDirectoryName(Project);
            }

            CadTransmittal transmittal = Transmittal(path, setup);
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            Dictionary<string, string> before = Under(_folder);

            Assert.Throws<IOException>(() => transmittal.Write(files, folder));

            Assert.Equal(before, Under(_folder));
        }

        [Fact]
        public void AJunctionToTheDrawingsFolder_IsNoWayRound()
        {
            string path = Logos();
            string link = Path.Combine(_folder, "link");
            var start = new System.Diagnostics.ProcessStartInfo(
                "cmd.exe",
                "/c mklink /J \"" + link + "\" \"" + Project + "\""
            )
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };

            using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(start))
            {
                process.WaitForExit(10000);
                Assert.Equal(0, process.ExitCode);
            }

            try
            {
                CadTransmittal transmittal = Transmittal(path, AsFolder(CadTransmittalNameRule.Overwrite));
                IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
                byte[] before = File.ReadAllBytes(path);

                Assert.Throws<IOException>(() => transmittal.Write(files, link));

                Assert.Equal(before, File.ReadAllBytes(path));
            }
            finally
            {
                Directory.Delete(link);
            }
        }

        [Fact]
        public void TheSourceOfAFileLeftOut_IsNotWrittenOverEither()
        {
            string path = Logos();
            string issued = Path.Combine(Outside, "Issued");
            string note = Bytes(Path.Combine(issued, "Issued.txt"), "my own note");
            CadTransmittal transmittal = Transmittal(path, AsFolder());
            transmittal.AddFile(note);
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            files.Single(f => f.Name == "Issued.txt").IsIncluded = false;

            Assert.Throws<IOException>(() => transmittal.Write(files, issued));

            Assert.Equal("my own note", File.ReadAllText(note));
        }

        [Fact]
        public void AFolderInsideTheDrawingsFolder_IsWritten()
        {
            string path = Logos();
            string folder = Path.Combine(Project, "Issued");
            byte[] before = File.ReadAllBytes(path);
            CadTransmittal transmittal = Transmittal(path, AsFolder());

            transmittal.Write(transmittal.Gather(null), folder);

            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.True(File.Exists(Path.Combine(folder, "plan.dwg")));
        }

        /// <summary>A folder holding someone's plan.dwg and logo.png.</summary>
        private string Theirs(out string plan, out string logo)
        {
            string folder = Path.Combine(Outside, "theirs");
            plan = Bytes(Path.Combine(folder, "plan.dwg"), "their plan");
            logo = Bytes(Path.Combine(folder, "logo.png"), "their logo");
            return folder;
        }

        [Fact]
        public void FilesThatAreThere_AreAskedAboutOneByOne_InAutoCadsWords()
        {
            string path = Logos();
            string folder = Theirs(out string plan, out string logo);

            CadCommandSession session = With(Open(path), AsFolder(), "-ETRANSMIT", "C", folder);

            Assert.Equal(
                "Overwrite file "
                    + logo
                    + " with file "
                    + Path.Combine(Project, "img", "logo.png")
                    + "? [Yes/No/yes to All/Cancel] <Yes>:",
                session.Prompt?.Text
            );
            session.Feed("No");
            Assert.Contains("Overwrite file " + plan + " with file " + path + "?", session.Prompt.Text);
            session.Feed("Yes");

            Assert.False(session.IsRunning, Said(session));
            Assert.Equal("their logo", File.ReadAllText(logo));
            Assert.NotEqual("their plan", File.ReadAllText(plan));
            Assert.Contains("logo.png: not written, the file already there was kept.", Said(session));
        }

        [Theory]
        [InlineData("A")]
        [InlineData("All")]
        [InlineData("_All")]
        [InlineData("yes to All")]
        public void All_AnswersForEveryFile_InAutoCadsKeywordToo(string answer)
        {
            string path = Logos();
            string folder = Theirs(out string plan, out string logo);
            CadCommandSession session = With(Open(path), AsFolder(), "-ETRANSMIT", "C", folder);

            session.Feed(answer);

            Assert.False(session.IsRunning, Said(session));
            Assert.NotEqual("their logo", File.ReadAllText(logo));
            Assert.NotEqual("their plan", File.ReadAllText(plan));
        }

        [Theory]
        [InlineData("C", "out.zip")]
        [InlineData("R", "out.txt")]
        public void ALinkOfAnotherNameToTheDrawing_IsRefused(string option, string name)
        {
            string path = Logos();
            string link = Path.Combine(Directory.CreateDirectory(Outside).FullName, name);

            if (!SettingsFileSafetyTests.MakeFileLink(link, path))
            {
                // No Developer Mode or privilege to make a link on this machine: nothing to check here.
                return;
            }

            byte[] before = File.ReadAllBytes(path);
            CadCommandSession session = With(Open(path), new CadTransmittalSetup(), "-ETRANSMIT", option, link);

            if (session.IsRunning)
            {
                session.Feed("Yes");
            }

            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Contains("The package would overwrite a file it is made of: " + path, Said(session));
        }

        [Theory]
        [InlineData("Cancel")]
        [InlineData("escape")]
        public void CancelAtTheQuestion_LeavesTheFolderAsItWas(string answer)
        {
            string path = Logos();
            string folder = Theirs(out _, out _);
            Dictionary<string, string> before = Under(folder);
            CadCommandSession session = With(Open(path), AsFolder(), "-ETRANSMIT", "C", folder);
            Assert.True(session.IsRunning, Said(session));

            if (answer == "escape")
            {
                session.Escape();
            }
            else
            {
                session.Feed(answer);
            }

            Assert.False(session.IsRunning);
            Assert.Equal(before, Under(folder));
        }

        [Fact]
        public void YesToAll_AsksNoFurther()
        {
            string path = Logos();
            string folder = Theirs(out string plan, out string logo);

            CadCommandSession session = With(Open(path), AsFolder(), "-ETRANSMIT", "C", folder, "A");

            Assert.False(session.IsRunning, Said(session));
            Assert.Equal("shown", File.ReadAllText(logo));
            Assert.NotEqual("their plan", File.ReadAllText(plan));
        }

        [Fact]
        public void OverwriteIfNecessary_StillAsksForAReadOnlyFile_AndTheEngineNeverReplacesOneUnasked()
        {
            string path = Logos();
            string folder = Theirs(out string plan, out string logo);
            File.SetAttributes(logo, FileAttributes.ReadOnly);

            try
            {
                CadTransmittal transmittal = Transmittal(path, AsFolder(CadTransmittalNameRule.Overwrite));
                IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
                Assert.Throws<IOException>(() => transmittal.Write(files, folder));
                Assert.Equal("their plan", File.ReadAllText(plan));

                CadTransmittalSetup setup = AsFolder(CadTransmittalNameRule.Overwrite);
                setup.Folder = folder;
                Directory.Move(folder, Path.Combine(Project, "plan - S"));
                folder = Path.Combine(Project, "plan - S");
                logo = Path.Combine(folder, "logo.png");
                setup.Folder = string.Empty;
                CadCommandSession session = With(Open(path), setup, "-ETRANSMIT", "C");

                Assert.StartsWith("Overwrite read-only file " + logo + " with file ", session.Prompt?.Text);
                session.Feed("No");

                Assert.Equal("their logo", File.ReadAllText(logo));
                Assert.NotEqual("their plan", File.ReadAllText(Path.Combine(folder, "plan.dwg")));
            }
            finally
            {
                foreach (string file in Directory.GetFiles(_folder, "logo.png", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
            }
        }

        [Fact]
        public void ARollBackThatCannotPutAFileBack_KeepsTheOldOnes_AndSaysWhere()
        {
            Save(SheetSetTestDrawings.Build("Sheet"), Path.Combine(Project, "a.dwg"));
            Save(SheetSetTestDrawings.Build("Sheet"), Path.Combine(Project, "z.dwg"));
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Xref(plan, "a.dwg", "a");
            Xref(plan, "z.dwg", "z");
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            string folder = Path.Combine(Outside, "old");
            Bytes(Path.Combine(folder, "a.dwg"), "OLD a");
            Bytes(Path.Combine(folder, "plan.dwg"), "OLD plan");
            string locked = Bytes(Path.Combine(folder, "z.dwg"), "OLD z");
            CadTransmittal transmittal = Transmittal(path, AsFolder());
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            FileStream held = null;
            transmittal.Placed = name =>
                held = held
                    ?? new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.Read);
            IOException failure;

            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                failure = Assert.ThrowsAny<IOException>(() => transmittal.Write(files, folder));
            }

            held.Dispose();
            string kept = Assert.Single(Directory.GetDirectories(Outside, "old.~old*"));
            Assert.Contains(kept, failure.Message);
            Assert.Equal("OLD a", File.ReadAllText(Path.Combine(kept, "a.dwg")));
            Assert.Equal("OLD plan", File.ReadAllText(Path.Combine(folder, "plan.dwg")));
            Assert.Equal("OLD z", File.ReadAllText(locked));
            Assert.Empty(Directory.GetDirectories(Outside, "old.~new*"));
        }

        [Fact]
        public void ARollBackThatPutsEverythingBack_LeavesNoFolderBehind()
        {
            string path = Logos();
            string folder = Theirs(out string plan, out string logo);
            CadTransmittal transmittal = Transmittal(path, AsFolder());
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            Dictionary<string, string> before = Under(folder);

            using (new FileStream(plan, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.ThrowsAny<IOException>(() => transmittal.Write(files, folder));
            }

            Assert.Equal(before, Under(folder));
            Assert.Single(Directory.GetDirectories(Outside));
        }

        [Theory]
        [InlineData("D:\\", "D:\\")]
        [InlineData("D:\\out\\", "D:\\out")]
        public void APackageAtTheRootOfADrive_IsNamedFromTheRoot(string typed, string full)
        {
            Assert.Equal(full, CadTransmittal.PackageFullPath(typed));
            Assert.Equal(
                full.TrimEnd('\\') + "\\plan.dwg",
                Path.Combine(CadTransmittal.PackageFullPath(typed), "plan.dwg")
            );
        }

        [Fact]
        public void ASecondProgramHoldingASource_StopsThePackage_AndNothingThereChanges()
        {
            string path = Logos();
            string folder = Theirs(out _, out _);
            CadTransmittal transmittal = Transmittal(path, AsFolder());
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            Dictionary<string, string> before = Under(folder);
            string picture = Path.Combine(Project, "img", "logo.png");

            using (new FileStream(picture, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.ThrowsAny<IOException>(() => transmittal.Write(files, folder));
            }

            Assert.Equal(before, Under(folder));
        }

        // ----- round 1: versions, Bind and what is told -----

        private static string Version(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 6);

        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1024")]
        public void KeepExistingFormats_WritesAChangedDrawingInItsOwnVersion(string version)
        {
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            plan.Layouts.Single(l => l.LayoutName == "Sheet").PlotConfigurationName = "DWG To PDF.pc3";
            string path = Path.Combine(Project, "plan.dwg");
            Directory.CreateDirectory(Project);
            CadDocument.From(plan, "plan.dwg").SaveAs(path, version, null);
            CadTransmittal transmittal = Transmittal(path, AsFolder());
            string folder = Path.Combine(_folder, "out");

            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), folder);

            Assert.Contains("plan.dwg: the default plotter is None.", result.Changes);
            Assert.Equal(version, Version(Path.Combine(folder, "plan.dwg")));
        }

        [Fact]
        public void AVersionThatIsRefused_LeavesTheOwnVersion_WithTheNewPaths()
        {
            string axes = Path.Combine(_folder, "far", "axes.dxf");
            Directory.CreateDirectory(Path.GetDirectoryName(axes));
            CadDocument.From(SheetSetTestDrawings.Build("Sheet"), "axes.dxf").SaveAs(axes, "AC1009", null);
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Xref(plan, axes, "axes");
            string path = Path.Combine(Project, "plan.dxf");
            Directory.CreateDirectory(Project);
            CadDocument.From(plan, "plan.dxf").SaveAs(path, "AC1009", null);

            // An R14 drawing, which no save writes: the plan of R12, its header naming R14.
            File.WriteAllText(path, File.ReadAllText(path).Replace("AC1009", "AC1014"));
            CadTransmittalSetup setup = AsFolder();
            setup.FileVersion = "AC1018";
            CadTransmittal transmittal = Transmittal(path, setup);
            string folder = Path.Combine(_folder, "out");

            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), folder);

            string copy = Path.Combine(folder, "plan.dxf");
            Assert.Equal(".\\axes.dxf", Assert.Single(CadTransmittalScan.Read(copy).References).Text);
            Assert.Equal(DxfDatabase.Open(path).Version, DxfDatabase.Open(copy).Version);
            Assert.Contains(result.Changes, c =>
                c.StartsWith("plan.dxf: not saved in the version AC1018", StringComparison.Ordinal)
            );
        }

        [Theory]
        [InlineData(false, CadTransmittalPathOption.OneFolder)]
        [InlineData(true, CadTransmittalPathOption.OneFolder)]
        [InlineData(false, CadTransmittalPathOption.OrganizedFolders)]
        public void Bind_KeepsEachPictureAndUnderlayOnItsOwnFile(bool insert, CadTransmittalPathOption option)
        {
            Bytes(Path.Combine(Project, "logo.png"), "PLAN PICTURE");
            Bytes(Path.Combine(Project, "Model", "logo.png"), "GRID PICTURE");
            Bytes(Path.Combine(Project, "site.pdf"), "%PDF PLAN");
            Bytes(Path.Combine(Project, "Model", "site.pdf"), "%PDF GRID");
            DxfDatabase grid = SheetSetTestDrawings.Build("Sheet");
            Image(grid, "logo.png", "gridlogo");
            Underlay(grid, "site.pdf", "gridsite");
            Save(grid, Path.Combine(Project, "Model", "grid.dwg"));
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Image(plan, "logo.png", "logo");
            Underlay(plan, "site.pdf", "site");
            Xref(plan, "Model\\grid.dwg", "grid");
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            CadTransmittalSetup setup = AsFolder();
            setup.PathOption = option;
            setup.BindExternalReferences = true;
            setup.BindAsInsert = insert;
            CadTransmittal transmittal = Transmittal(path, setup);
            string folder = Path.Combine(_folder, "out");

            transmittal.Write(transmittal.Gather(null), folder);

            DxfDatabase copy = CadDrawingFile.Open(Path.Combine(folder, "plan.dwg"));
            Assert.DoesNotContain(copy.BlockTable, b => b.IsFromExternalReference);
            string Read(string relative) => File.ReadAllText(Path.Combine(folder, relative));
            string Picture(string name) => Read(((DxfRasterImageDef)CadXrefManager.Images(copy)[name]).SourceFileName);
            string Shown(string name) => Read(((DxfPdfDefinition)CadXrefManager.Pdfs(copy)[name]).SourceFileName);
            Assert.Equal("PLAN PICTURE", Picture("logo"));
            Assert.Equal("%PDF PLAN", Shown("site"));

            // Bound, a definition of the reference has the reference's name before its own; inserted, its own.
            string bound = insert ? string.Empty : "grid$0$";
            Assert.Equal("GRID PICTURE", Picture(bound + "gridlogo"));
            Assert.Equal("%PDF GRID", Shown(bound + "gridsite"));
        }

        [Fact]
        public void Bind_FindsAReferenceOfTheSupportFolders()
        {
            Save(SheetSetTestDrawings.Build("Sheet"), Path.Combine(Fonts, "sup.dwg"));
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Xref(plan, "sup.dwg", "sup");
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            CadTransmittalSetup setup = AsFolder();
            setup.BindExternalReferences = true;
            CadTransmittal transmittal = Transmittal(path, setup);

            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), Path.Combine(_folder, "out"));

            Assert.Contains("plan.dwg: the external reference sup was bound.", result.Changes);
        }

        [Fact]
        public void WhatWasChanged_IsSaidAtTheCommandLine_AndStandsInTheReport()
        {
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            plan.Layouts.Single(l => l.LayoutName == "Sheet").PlotConfigurationName = "DWG To PDF.pc3";
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));

            CadCommandSession session = With(Open(path), AsFolder(), "-ETRANSMIT", "C", "");

            Assert.Contains("plan.dwg: the default plotter is None.", Said(session));
            Assert.Contains(
                "Changes made in the copies:\r\n  plan.dwg: the default plotter is None.\r\n",
                File.ReadAllText(Path.Combine(Project, "plan - S", "plan - S.txt"))
            );
        }

        [Fact]
        public void APackageWithoutTheDrawing_IsRefused()
        {
            string path = Logos();
            CadTransmittal transmittal = Transmittal(path, AsFolder());
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            files.Single(f => f.Name == "plan.dwg").IsIncluded = false;
            Assert.Throws<IOException>(() => transmittal.Write(files, Path.Combine(_folder, "out")));

            CadDocument document = Open(path);
            File.Move(path, Path.Combine(Project, "moved.dwg"));
            CadCommandSession session = With(document, AsFolder(), "-ETRANSMIT", "C");

            Assert.Contains("Not found: " + path, Said(session));
            Assert.False(session.IsRunning);
            Assert.False(Directory.Exists(Path.Combine(Project, "plan - S")));
            Assert.False(Directory.Exists(Path.Combine(_folder, "out")));
        }

        [Fact]
        public void DuringRefedit_EtransmitSaysSo()
        {
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            var block = new DxfBlockTableRecord { Name = "BLK" };
            plan.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            plan.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(20, 20, 0), block));
            CadDocument document = Open(Save(plan, Path.Combine(Project, "plan.dwg")));
            var session = new CadCommandSession(document);
            session.Start("-REFEDIT");
            session.Feed("20.5,20");
            session.Feed("OK");
            session.Feed("All");
            session.Feed("No");
            Assert.NotNull(document.RefEdit);

            foreach (string command in new[] { "-ETRANSMIT", "ETRANSMIT" })
            {
                session.Start(command);

                Assert.False(session.IsRunning);
                Assert.Equal("Please finish reference editing before using eTransmit.", session.History.Last());
            }
        }

        [Fact]
        public void ADotInTheDrawingsName_StaysInTheNamesOfThePackageAndTheReport()
        {
            string path = Save(SheetSetTestDrawings.Build("Sheet"), Path.Combine(Project, "Rev 1.2.dwg"));

            With(Open(path), AsFolder(), "-ETRANSMIT", "C", "");
            With(Open(path), AsFolder(), "-ETRANSMIT", "R", "");

            Assert.True(File.Exists(Path.Combine(Project, "Rev 1.2 - S", "Rev 1.2 - S.txt")));
            Assert.True(File.Exists(Path.Combine(Project, "Rev 1.2 - S.txt")));
        }

        [Fact]
        public void AnOverlayOfAReference_IsLeftOut_UnlessTheDrawingNeedsTheFileItself()
        {
            Save(SheetSetTestDrawings.Build("Sheet"), Path.Combine(Project, "over.dwg"));
            DxfDatabase grid = SheetSetTestDrawings.Build("Sheet");
            grid.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), grid.OverlayXref("over.dwg", "over"))
            );
            Save(grid, Path.Combine(Project, "grid.dwg"));
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Xref(plan, "grid.dwg", "grid");
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            CadTransmittal transmittal = Transmittal(path, AsFolder());

            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);

            Assert.DoesNotContain(files, f => f.Name == "over.dwg");
            Assert.Contains(
                "eTransmit does not include files required by xrefs unless they are also required by the root drawing.",
                transmittal.Report(files, Path.Combine(_folder, "out"))
            );

            plan.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), plan.OverlayXref("over.dwg", "over"))
            );
            Save(plan, path);
            Assert.Contains(Transmittal(path, AsFolder()).Gather(null), f => f.Name == "over.dwg");
        }

        [Fact]
        public void AShapeFontAutoCadSupplies_IsNotCountedAsMissing()
        {
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            plan.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Gone", FileName = "nowhere.shx" });
            plan.TextStyleTable["Standard"].FileName = "monotxt";
            string path = Save(plan, Path.Combine(Project, "plan.dwg"));
            CadTransmittal transmittal = Transmittal(path);

            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);

            Assert.Equal(new[] { "nowhere.shx" }, files.Where(f => !f.IsFound).Select(f => f.Reference).ToArray());
            Assert.Contains("Not sent, supplied with AutoCAD: monotxt.shx", transmittal.Report(files, Zip));
        }
    }
}
