using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Two and three running apps over one settings file, saving in turns: what one did not change stays as the others
    /// wrote it, and what it added, removed or changed is applied to the file. Every file is in a temporary folder.
    /// </summary>
    public sealed class SharedSettingsTests : IDisposable
    {
        private static readonly DateTime Monday = new DateTime(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc);

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "st-" + Guid.NewGuid().ToString("N"));

        public SharedSettingsTests() => Directory.CreateDirectory(_folder);

        private string File_ => Path.Combine(_folder, "settings.json");

        public void Dispose() => Directory.Delete(_folder, true);

        // Two apps that read the file a first app wrote.
        private void TwoApps(out GlobalSettings here, out GlobalSettings there, Action<GlobalSettings> first = null)
        {
            var settings = new GlobalSettings();
            first?.Invoke(settings);
            settings.Save(File_);
            here = GlobalSettings.Load(File_);
            there = GlobalSettings.Load(File_);
        }

        private GlobalSettings Saved() => GlobalSettings.Load(File_);

        private static string Join(IEnumerable<string> entries) => string.Join("|", entries);

        private static string Recent(GlobalSettings settings) =>
            Join(settings.RecentFiles.Select(f => Path.GetFileName(f.Path) + (f.IsPinned ? "*" : string.Empty)));

        [Fact]
        public void RecentCommandsOfBothAppsAreKeptNewestFirst()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s => s.NoteRecentCommand("ARC"));
            there.NoteRecentCommand("LINE");
            there.SaveChanged(File_);

            here.NoteRecentCommand("CIRCLE");
            here.SaveChanged(File_);
            Assert.Equal("CIRCLE|LINE|ARC", Join(Saved().RecentCommands));

            there.NoteRecentCommand("ARC");
            there.SaveChanged(File_);
            Assert.Equal("ARC|CIRCLE|LINE", Join(Saved().RecentCommands));
        }

        [Fact]
        public void RecentCommandsStopAtTwenty_TheOldestGoing()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);

            for (int i = 0; i < 15; i++)
            {
                there.NoteRecentCommand("T" + i);
                here.NoteRecentCommand("H" + i);
            }

            there.SaveChanged(File_);
            here.SaveChanged(File_);

            IReadOnlyList<string> saved = Saved().RecentCommands;
            Assert.Equal(20, saved.Count);
            Assert.Equal("H14", saved[0]);
            Assert.Equal("T14", saved[15]);
            Assert.Equal("T10", saved[19]);
        }

        [Fact]
        public void RecentSheetSetsAndImageSizesOfBothAppsAreKept()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.NoteRecentSheetSet(@"C:\jobs\there.dst");
            there.NoteCustomPixelSize(CadPaper.Pixels(1000, 500));
            there.SaveChanged(File_);

            here.NoteRecentSheetSet(@"C:\jobs\here.dst");
            here.NoteCustomPixelSize(CadPaper.Pixels(2000, 900));
            here.SaveChanged(File_);

            Assert.Equal(@"C:\jobs\here.dst|C:\jobs\there.dst", Join(Saved().RecentSheetSets));
            Assert.Equal(new[] { 2000.0, 1000.0 }, Saved().CustomPixelSizes.Select(p => p.Width));
        }

        [Fact]
        public void RecentFilesOfBothAppsAreKeptByDate()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.NoteFileOpened(@"C:\jobs\there.dwg", Monday.AddHours(1));
            there.SaveChanged(File_);

            here.NoteFileOpened(@"C:\jobs\here.dwg", Monday.AddHours(2));
            here.SaveChanged(File_);

            Assert.Equal("here.dwg|there.dwg", Recent(Saved()));
        }

        [Fact]
        public void ARecentFileRemovedInOneAppDoesNotComeBackFromTheOther()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                s.NoteFileOpened(@"C:\jobs\gone.dwg", Monday);
                s.NoteFileOpened(@"C:\jobs\kept.dwg", Monday.AddHours(1));
            });
            here.RemoveRecentFile(@"C:\jobs\gone.dwg");
            here.SaveChanged(File_);

            there.NoteFileOpened(@"C:\jobs\new.dwg", Monday.AddHours(2));
            there.SaveChanged(File_);

            Assert.Equal("new.dwg|kept.dwg", Recent(Saved()));
        }

        [Fact]
        public void APinStaysWhereTheOtherAppOpensTheFileAgain()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                s.NoteFileOpened(@"C:\jobs\a.dwg", Monday);
                s.NoteFileOpened(@"C:\jobs\b.dwg", Monday.AddHours(1));
            });
            here.SetFilePinned(@"C:\jobs\a.dwg", true);
            here.SaveChanged(File_);

            there.NoteFileOpened(@"C:\jobs\a.dwg", Monday.AddHours(2));
            there.SaveChanged(File_);

            GlobalRecentFile a = Saved().RecentFiles[0];
            Assert.True(a.IsPinned);
            Assert.Equal(Monday.AddHours(2), a.Opened);
        }

        [Fact]
        public void AFileOpenedByTheOtherAppIsNotDroppedWhereThisOneFullListLetsItGo()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                for (int i = 0; i < 9; i++)
                {
                    s.NoteFileOpened(@"C:\jobs\" + i + ".dwg", Monday.AddMinutes(i));
                }
            });
            there.NoteFileOpened(@"C:\jobs\0.dwg", Monday.AddHours(1));
            there.SaveChanged(File_);

            here.NoteFileOpened(@"C:\jobs\new.dwg", Monday.AddHours(2));
            here.SaveChanged(File_);

            Assert.Equal("new.dwg|0.dwg|8.dwg|7.dwg|6.dwg|5.dwg|4.dwg|3.dwg|2.dwg", Recent(Saved()));
        }

        [Fact]
        public void CorrectionsOfBothAppsAreKept()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.NoteCorrection("LIEN", "LINE");
            there.SaveChanged(File_);

            here.NoteCorrection("CRICLE", "CIRCLE");
            here.SaveChanged(File_);

            Assert.Equal(
                new[] { "CRICLE", "LIEN" },
                Saved().AutoCorrections.Select(c => c.Typed).OrderBy(t => t, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void PluginSettingsAreMergedByPluginAndSetting()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
                s.PluginSettings = new List<string> { "Circles/radius=1", "Circles/layer=A", "Bolts/size=8" }
            );
            there.PluginSettings = new List<string>
            {
                "Circles/radius=1",
                "Circles/layer=B",
                "Bolts/size=8",
                "Bolts/n=2",
            };
            there.SaveChanged(File_);

            // Here radius changes and size goes back to its default, which takes its entry away.
            here.PluginSettings = new List<string> { "Circles/layer=A", "circles/radius=5" };
            here.SaveChanged(File_);

            Assert.Equal(
                new[] { "Bolts/n=2", "Circles/layer=B", "circles/radius=5" },
                Saved().PluginSettings.OrderBy(e => e, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void PluginSnapsAreMergedByKeyword()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s => s.PluginSnaps.Add("CTOP=1"));
            there.PluginSnaps.Add("BOLT=0");
            there.SaveChanged(File_);

            here.PluginSnaps.Clear();
            here.PluginSnaps.Add("CTOP=0");
            here.SaveChanged(File_);

            Assert.Equal("BOLT=0|CTOP=0", Join(Saved().PluginSnaps.OrderBy(e => e, StringComparer.Ordinal)));
        }

        [Fact]
        public void ListsKeepWhatEachAppAddedAndLetGoWhatOneRemoved()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                s.FontSearchFolders = new[] { @"C:\fonts\old" };
                s.SupportSearchFolders = new[] { @"C:\support\old" };
                s.LispStartupSuite = new[] { @"C:\lisp\old.lsp" };
                s.PythonStartupSuite = new[] { @"C:\py\old.py" };
                s.AlwaysLoadedFiles = new[] { @"aa|C:\lisp\old.lsp" };
                s.StatusBarItems = new[] { "Grid" };
                s.OpenPalettes = new[] { "DesignCenter" };
            });

            foreach ((GlobalSettings app, string name) in new[] { (there, "there"), (here, "here") })
            {
                app.FontSearchFolders = app.FontSearchFolders.Append(@"C:\fonts\" + name).ToList();
                app.SupportSearchFolders = app.SupportSearchFolders.Append(@"C:\support\" + name).ToList();
                app.LispStartupSuite = app.LispStartupSuite.Append(@"C:\lisp\" + name + ".lsp").ToList();
                app.PythonStartupSuite = app.PythonStartupSuite.Append(@"C:\py\" + name + ".py").ToList();
                app.AlwaysLoadedFiles = app.AlwaysLoadedFiles.Append(@"bb|C:\lisp\" + name + ".lsp").ToList();
                app.StatusBarItems = app.StatusBarItems.Append(name).ToList();
            }

            there.OpenPalettes = new[] { "DesignCenter", "ToolPalettes" };
            here.OpenPalettes = new[] { "DesignCenter", "SheetSetManager" };
            here.FontSearchFolders = here.FontSearchFolders.Where(f => !f.EndsWith("old")).ToList();

            there.SaveChanged(File_);
            here.SaveChanged(File_);
            GlobalSettings saved = Saved();

            Assert.Equal(@"C:\fonts\here|C:\fonts\there", Join(saved.FontSearchFolders));
            Assert.Equal(@"C:\support\old|C:\support\here|C:\support\there", Join(saved.SupportSearchFolders));
            Assert.Equal(3, saved.LispStartupSuite.Count);
            Assert.Equal(3, saved.PythonStartupSuite.Count);
            Assert.Equal(3, saved.AlwaysLoadedFiles.Count);
            Assert.Equal("Grid|here|there", Join(saved.StatusBarItems));
            Assert.Equal(
                new[] { "DesignCenter", "SheetSetManager", "ToolPalettes" },
                saved.OpenPalettes.OrderBy(p => p, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void TakingTheLastVariableAwayLeavesTheOtherAppsVariables()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s => s.SavedVariables["PSTYLEPOLICY"] = "0");
            there.SavedVariables["APBOX"] = "1";
            there.SetWindowColor(GlobalSettings.WindowColorKeys[0], 0x112233);
            there.SaveChanged(File_);

            here.SavedVariables.Remove("PSTYLEPOLICY");
            here.SaveChanged(File_);

            Assert.Equal("APBOX", Join(Saved().SavedVariables.Keys));
            Assert.Single(Saved().WindowColors);
        }

        [Fact]
        public void AVariableTakenAwayByOneAppDoesNotComeBackWithTheOthersNext()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s => s.SavedVariables["PSTYLEPOLICY"] = "0");
            here.SavedVariables.Remove("PSTYLEPOLICY");
            here.SaveChanged(File_);

            there.SavedVariables["APBOX"] = "1";
            there.SaveChanged(File_);

            Assert.Equal("APBOX", Join(Saved().SavedVariables.Keys));
        }

        [Fact]
        public void AFileHeldForAMomentIsStillMerged_AndOneHeldOnIsLeftAsItIs()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.NoteRecentCommand("LINE");
            there.SaveChanged(File_);
            here.NoteRecentCommand("ARC");
            var held = new FileStream(File_, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            Assert.Throws<IOException>(() => here.SaveChanged(File_));

            var released = new Thread(() =>
            {
                Thread.Sleep(200);
                held.Dispose();
            });
            released.Start();
            here.SaveChanged(File_);
            released.Join();

            Assert.Equal("ARC|LINE", Join(Saved().RecentCommands));
        }

        [Fact]
        public void AFileCutOffIsKeptAsideAndTheSettingsInUseWritten()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.NoteRecentCommand("LINE");
            there.SaveChanged(File_);
            string whole = File.ReadAllText(File_);
            File.WriteAllText(File_, whole.Substring(0, whole.Length / 2));

            here.NoteRecentCommand("ARC");
            here.SaveChanged(File_);

            Assert.Equal("ARC", Join(Saved().RecentCommands));
            Assert.Equal(whole.Substring(0, whole.Length / 2), File.ReadAllText(File_ + ".bad"));
        }

        [Fact]
        public void APluginNamedWithAnEqualsSignKeepsEverySetting()
        {
            TwoApps(out GlobalSettings here, out _, s =>
                s.PluginSettings = new List<string> { "A=B/size=1", "A=B/layer=x", "A=C/size=3" }
            );
            here.PluginSettings = here.PluginSettings.Append("Z/n=1").ToList();
            here.SaveChanged(File_);

            Assert.Equal("A=B/size=1|A=B/layer=x|A=C/size=3|Z/n=1", Join(Saved().PluginSettings));
        }

        private static string Approved(char version, string file) => new string(version, 64) + @"|C:\lisp\" + file;

        [Fact]
        public void ForgettingAnAlwaysLoadedFileForgetsTheVersionTheOtherAppApprovedSince()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
                s.AlwaysLoadedFiles = new[] { Approved('1', "x.lsp") }
            );
            there.AlwaysLoadedFiles = new[] { Approved('2', "x.lsp") };
            there.SaveChanged(File_);

            here.AlwaysLoadedFiles = new string[0];
            here.SaveChanged(File_);

            Assert.Empty(Saved().AlwaysLoadedFiles);
        }

        [Fact]
        public void OfTwoApprovalsOfOneFileTheLaterSaveWins()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
                s.AlwaysLoadedFiles = new[] { Approved('1', "x.lsp") }
            );
            here.AlwaysLoadedFiles = new[] { Approved('2', "x.lsp") };
            here.SaveChanged(File_);

            there.AlwaysLoadedFiles = new[] { Approved('3', "X.LSP") };
            there.SaveChanged(File_);

            Assert.Equal(Approved('3', "X.LSP"), Join(Saved().AlwaysLoadedFiles));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ARecentFileTakenOffByHandGoesThoughTheOtherAppOpenedOrPinnedItSince(bool pinned)
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                s.NoteFileOpened(@"C:\jobs\x.dwg", Monday);
                s.NoteFileOpened(@"C:\jobs\y.dwg", Monday.AddHours(1));
            });

            if (pinned)
            {
                there.SetFilePinned(@"C:\jobs\x.dwg", true);
            }
            else
            {
                there.NoteFileOpened(@"C:\jobs\x.dwg", Monday.AddHours(2));
            }

            there.SaveChanged(File_);
            here.RemoveRecentFile(@"C:\jobs\x.dwg");
            here.SaveChanged(File_);

            Assert.Equal("y.dwg", Recent(Saved()));
        }

        [Fact]
        public void AnAppWithAShorterListTakesNoFileTheSettingsHaveRoomFor()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                for (int i = 0; i < 9; i++)
                {
                    s.NoteFileOpened(@"C:\jobs\" + i + ".dwg", Monday.AddMinutes(i));
                }
            });
            there.RecentFilesInMenu = 50;
            there.NoteFileOpened(@"C:\jobs\there.dwg", Monday.AddHours(1));
            there.SaveChanged(File_);

            here.NoteFileOpened(@"C:\jobs\here.dwg", Monday.AddHours(2));
            here.SaveChanged(File_);

            Assert.Equal(11, Saved().RecentFiles.Count);
        }

        [Fact]
        public void PinsKeepTheOrderTheyWereGivenWhileFilesAreOpened()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                s.NoteFileOpened(@"C:\jobs\p1.dwg", Monday.AddHours(2));
                s.NoteFileOpened(@"C:\jobs\p2.dwg", Monday.AddHours(1));
            });
            here.SetFilePinned(@"C:\jobs\p2.dwg", true);
            here.SetFilePinned(@"C:\jobs\p1.dwg", true);
            here.SaveChanged(File_);
            Assert.Equal("p2.dwg*|p1.dwg*", Recent(Saved()));

            there.NoteFileOpened(@"C:\jobs\new.dwg", Monday.AddHours(3));
            there.SaveChanged(File_);
            there.NoteFileOpened(@"C:\jobs\p1.dwg", Monday.AddHours(4));
            there.SaveChanged(File_);

            Assert.Equal("p2.dwg*|p1.dwg*|new.dwg", Recent(Saved()));
        }

        [Fact]
        public void APinGivenLaterStandsAfterThePinsOfTheOtherApp()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s =>
            {
                s.NoteFileOpened(@"C:\jobs\x.dwg", Monday.AddHours(2));
                s.NoteFileOpened(@"C:\jobs\y.dwg", Monday.AddHours(1));
            });
            there.SetFilePinned(@"C:\jobs\y.dwg", true);
            there.SaveChanged(File_);

            here.SetFilePinned(@"C:\jobs\x.dwg", true);
            here.SaveChanged(File_);

            Assert.Equal("y.dwg*|x.dwg*", Recent(Saved()));
        }

        [Fact]
        public void TrustedFoldersAreMergedFolderByFolder()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there, s => s.TrustedPaths = @"D:\share;D:\own");
            here.TrustedPaths = @"D:\own;D:\Tools";
            here.SaveChanged(File_);
            Assert.Equal(@"D:\own;D:\Tools", Saved().TrustedPaths);

            // The same folder in other letters and with a backslash is one entry, written as the later save has it.
            there.TrustedPaths = @"D:\share;D:\own;D:\new\...;d:\TOOLS\";
            there.SaveChanged(File_);

            Assert.Equal(@"D:\own;D:\new\...;d:\TOOLS\", Saved().TrustedPaths);
        }

        [Fact]
        public void CorrectionsWithSpacesAreNotTakenForOneAnother()
        {
            TwoApps(out GlobalSettings here, out _);
            here.NoteCorrection("A B", "C");
            here.SaveChanged(File_);
            here.NoteCorrection("A", "B C");
            here.SaveChanged(File_);

            Assert.Equal("A B>C|A>B C", Join(Saved().AutoCorrections.Select(c => c.Typed + ">" + c.Command)));
        }

        // Three apps do things and save in random turns. What the file should then hold is worked out here by a rule of its
        // own: sets as sets, maps key by key, a list of last used as what was used at its head followed by the file's.
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void ThreeAppsInRandomTurnsGiveWhatASecondRuleGives(int seed)
        {
            var random = new Random(seed);
            new GlobalSettings().Save(File_);
            GlobalSettings[] apps = { Saved(), Saved(), Saved() };
            Model[] read = apps.Select(Model.Of).ToArray();
            Model file = Model.Of(Saved());
            DateTime now = Monday;

            for (int step = 0; step < 300; step++)
            {
                int a = random.Next(3);
                GlobalSettings app = apps[a];

                if (random.Next(3) == 0)
                {
                    app.SaveChanged(File_);
                    Model mine = Model.Of(app);
                    file.Apply(read[a], mine);
                    read[a] = mine;
                    Model found = Model.Of(Saved());
                    Assert.Equal(file.ToString(), found.ToString());
                    continue;
                }

                now = now.AddMinutes(1);
                Change(app, random, now);
            }
        }

        private static void Change(GlobalSettings app, Random random, DateTime now)
        {
            string Pick(string stem, int of) => stem + random.Next(of).ToString(CultureInfo.InvariantCulture);
            string file = @"C:\jobs\" + Pick("f", 14) + ".dwg";

            switch (random.Next(11))
            {
                case 0:
                    app.NoteRecentCommand(Pick("CMD", 30));
                    break;
                case 1:
                    app.NoteRecentSheetSet(@"C:\jobs\" + Pick("s", 14) + ".dst");
                    break;
                case 2:
                    app.NoteFileOpened(file, now);
                    break;
                case 3:
                    app.RemoveRecentFile(file);
                    break;
                case 4:
                    app.SetFilePinned(file, random.Next(2) == 0);
                    break;
                case 5:
                    app.FontSearchFolders = Toggle(app.FontSearchFolders, @"C:\fonts\" + Pick("d", 6));
                    break;
                case 6:
                    app.StatusBarItems = Toggle(app.StatusBarItems, Pick("item", 6));
                    break;
                case 7:
                    string key = Pick("P", 2) + "/" + Pick("s", 3);
                    var entries = app.PluginSettings.Where(e => !e.StartsWith(key + "=", StringComparison.Ordinal));
                    app.PluginSettings = (
                        random.Next(3) == 0 ? entries : entries.Append(key + "=" + random.Next(4))
                    ).ToList();
                    break;
                case 8:
                    string name = Pick("VAR", 3);

                    if (!app.SavedVariables.Remove(name))
                    {
                        app.SavedVariables[name] = Pick(string.Empty, 4);
                    }

                    break;
                case 9:
                    app.NoteCorrection(Pick("LIN", 5), "LINE");
                    break;
                default:
                    app.PickboxPixels = random.Next(10);
                    break;
            }
        }

        private static List<string> Toggle(IReadOnlyList<string> list, string entry) =>
            (list.Contains(entry) ? list.Where(e => e != entry) : list.Append(entry)).ToList();

        // What the file holds, or an app sees, as plain maps and lists.
        private sealed class Model
        {
            private readonly Dictionary<string, string> _values = new Dictionary<string, string>(
                StringComparer.Ordinal
            );
            private Dictionary<string, (DateTime Opened, bool Pinned)> _files;
            private List<string> _commands;
            private List<string> _sheetSets;
            private int _pickbox;

            public static Model Of(GlobalSettings settings)
            {
                var model = new Model
                {
                    _files = settings.RecentFiles.ToDictionary(f => f.Path, f => (f.Opened, f.IsPinned)),
                    _commands = settings.RecentCommands.ToList(),
                    _sheetSets = settings.RecentSheetSets.ToList(),
                    _pickbox = settings.PickboxPixels,
                };

                foreach (string folder in settings.FontSearchFolders)
                {
                    model._values["font " + folder] = string.Empty;
                }

                foreach (string item in settings.StatusBarItems)
                {
                    model._values["item " + item] = string.Empty;
                }

                foreach (string entry in settings.PluginSettings)
                {
                    model._values["plugin " + entry.Split('=')[0]] = entry.Split('=')[1];
                }

                foreach (KeyValuePair<string, string> pair in settings.SavedVariables)
                {
                    model._values["variable " + pair.Key] = pair.Value;
                }

                foreach (GlobalAutoCorrection correction in settings.AutoCorrections)
                {
                    model._values["typed " + correction.Typed] = correction.Count.ToString(
                        CultureInfo.InvariantCulture
                    );
                }

                return model;
            }

            public void Apply(Model read, Model mine)
            {
                _pickbox = mine._pickbox != read._pickbox ? mine._pickbox : _pickbox;

                foreach (string key in read._values.Keys.Union(mine._values.Keys).ToList())
                {
                    bool was = read._values.TryGetValue(key, out string before);

                    if (!mine._values.TryGetValue(key, out string value))
                    {
                        // A correction is never removed by hand: it stays where another app counted it since.
                        if (!key.StartsWith("typed ") || (_values.TryGetValue(key, out string c) && c == before))
                        {
                            _values.Remove(key);
                        }
                    }
                    else if (!was || before != value)
                    {
                        _values[key] = value;
                    }
                }

                // A file is pushed out of an app's list only when it was not pinned, the app's list is full (9) and it is
                // older than every unpinned file still in it: that leaves the file as it is. Any other that is gone from the
                // app's list was taken off by hand and goes.
                List<DateTime> unpinned = mine._files.Values.Where(f => !f.Pinned).Select(f => f.Opened).ToList();

                foreach (string path in read._files.Keys.Union(mine._files.Keys).ToList())
                {
                    bool was = read._files.TryGetValue(path, out (DateTime Opened, bool Pinned) before);
                    bool there = _files.TryGetValue(path, out (DateTime Opened, bool Pinned) theirs);

                    if (!mine._files.TryGetValue(path, out (DateTime Opened, bool Pinned) value))
                    {
                        if (before.Pinned || unpinned.Count < 9 || unpinned.Any(o => o < before.Opened))
                        {
                            _files.Remove(path);
                        }
                    }
                    else if (!was || !before.Equals(value))
                    {
                        _files[path] =
                            !was || !there
                                ? value
                                : (
                                    value.Opened != before.Opened ? value.Opened : theirs.Opened,
                                    value.Pinned != before.Pinned ? value.Pinned : theirs.Pinned
                                );
                    }
                }

                // The file is cut to its own length.
                foreach (
                    string old in _files
                        .Where(f => !f.Value.Pinned)
                        .OrderByDescending(f => f.Value.Opened)
                        .Skip(9)
                        .Select(f => f.Key)
                        .ToList()
                )
                {
                    _files.Remove(old);
                }

                _commands = LastUsed(read._commands, mine._commands, _commands, 20);
                _sheetSets = LastUsed(read._sheetSets, mine._sheetSets, _sheetSets, 10);
            }

            private static List<string> LastUsed(List<string> read, List<string> mine, List<string> file, int cap)
            {
                // The shortest head of mine after which the rest stands as it was read.
                int head = Enumerable
                    .Range(0, mine.Count + 1)
                    .First(n => mine.Skip(n).SequenceEqual(read.Where(mine.Skip(n).Contains)));
                return mine.Take(head).Concat(file.Except(mine.Take(head))).Take(cap).ToList();
            }

            public override string ToString() =>
                string.Join(
                    "\n",
                    _values
                        .Select(v => v.Key + "=" + v.Value)
                        .Concat(_files.Select(f => f.Key + " " + f.Value.Opened.ToString("o") + " " + f.Value.Pinned))
                        .OrderBy(v => v, StringComparer.Ordinal)
                        .Concat(_commands)
                        .Concat(_sheetSets)
                        .Append("pickbox " + _pickbox)
                );
        }
    }
}
