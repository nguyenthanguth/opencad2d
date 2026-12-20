using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The user's acad.pgp works as in AutoCAD 2021: it is read for every drawing opened, REINIT reads it again into every open
    /// drawing, and the aliases editor writes the changes back so that they survive a restart. The file is a support folder's
    /// or <see cref="MainViewModel.PgpPath"/>, which a test puts in a folder of its own.
    /// </summary>
    public sealed class PgpAtStartTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string Pgp => Path.Combine(_folder.FullPath, "acad.pgp");

        private MainViewModel Model(bool pgpBesideSettings = true)
        {
            string settingsFile = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = settingsFile };

            if (pgpBesideSettings)
            {
                model.PgpPath = Pgp;
            }

            // As the app starts: the settings of the last run, the defaults at the first.
            model.ApplySettings(GlobalSettings.Load(settingsFile));
            return model;
        }

        private static CadDocument Drawing(string title)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return CadDocument.From(db, title);
        }

        private static string Typed(MainViewModel model, string alias)
        {
            model.Execute(alias);
            string started = model.Session.Current?.Name;
            model.Escape();
            return started;
        }

        [Fact]
        public void APgpInASupportFolder_IsReadForEveryDrawingOpened()
        {
            File.WriteAllText(Pgp, "; mine\nQQ, *LINE\n");
            var settings = new GlobalSettings { SupportSearchFolders = new[] { _folder.FullPath } };
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(settings);
            CadDocument first = Drawing("first.dxf");
            CadDocument second = Drawing("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);

            Assert.True(model.ShowDocument(second));
            Assert.Equal("LINE", Typed(model, "QQ"));
            Assert.True(model.ShowDocument(first));
            Assert.Equal("LINE", Typed(model, "QQ"));
        }

        [Fact]
        public void TheFileBesideTheSettings_IsReadAtStart_WhereNoSupportFolderHasOne()
        {
            File.WriteAllText(Pgp, "QQ, *CIRCLE\n");
            MainViewModel model = Model();

            model.OpenDocument(Drawing("first.dxf"));

            Assert.Equal("CIRCLE", Typed(model, "QQ"));
        }

        [Fact]
        public void APgpAliasOfADefaultAlias_SurvivesApplyingSettings()
        {
            File.WriteAllText(Pgp, "L, *CIRCLE\n");
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            Assert.Equal("CIRCLE", Typed(model, "L"));

            var changed = model.Settings.Clone();
            changed.AutosaveMinutes = 15;
            model.ApplySettings(changed);

            Assert.Equal("CIRCLE", Typed(model, "L"));
        }

        [Fact]
        public void Reinit_InOneDrawing_ReadsTheFileIntoTheOtherOpenDrawingsToo()
        {
            MainViewModel model = Model();
            CadDocument first = Drawing("first.dxf");
            CadDocument second = Drawing("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);
            Assert.True(model.ShowDocument(second));
            Assert.Null(Typed(model, "QQ"));

            File.WriteAllText(Pgp, "QQ, *ARC\n");
            Assert.True(model.ShowDocument(first));
            model.Execute("REINIT");
            Assert.False(model.IsCommandRunning);

            Assert.True(model.ShowDocument(second));
            Assert.Equal("ARC", Typed(model, "QQ"));
        }

        [Fact]
        public void ReInitSixteen_ReachesTheOtherDrawingsToo()
        {
            MainViewModel model = Model();
            CadDocument first = Drawing("first.dxf");
            model.OpenDocument(first);
            model.OpenDocument(Drawing("second.dxf"));

            File.WriteAllText(Pgp, "QQ, *ARC\n");
            model.Execute("RE-INIT");
            model.Execute("16");

            Assert.Equal("ARC", Typed(model, "QQ"));
            Assert.True(model.ShowDocument(first));
            Assert.Equal("ARC", Typed(model, "QQ"));
        }

        [Fact]
        public void AnAliasChangedInTheEditor_IsWrittenToThePgp_AndOutlivesARestart()
        {
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "CIRCLE").Aliases = "C, CC";
            dialog.Shortcuts.Single(r => r.Command == "MOVE").Aliases = string.Empty;
            Assert.True(dialog.Ok());

            string[] lines = File.ReadAllLines(Pgp);
            Assert.Contains("CC, *CIRCLE", lines);
            Assert.DoesNotContain("M, *MOVE", lines);
            Assert.Null(Typed(model, "M"));

            // A new run reads the settings and acad.pgp again.
            MainViewModel again = Model();
            again.OpenDocument(Drawing("again.dxf"));
            Assert.Equal("CIRCLE", Typed(again, "CC"));
            Assert.Null(Typed(again, "M"));
        }

        [Fact]
        public void TheEditor_LeavesTheCommentsExternalCommandsAndOtherAliasesOfTheFileAlone()
        {
            File.WriteAllText(
                Pgp,
                "; mine\nNOTEPAD, START NOTEPAD, 1,*File to edit: ,\nQQ, *LINE\nUNKNOWN1, *NOSUCHCOMMAND\n"
            );
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            Assert.Equal("LINE", Typed(model, "QQ"));

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "CIRCLE").Aliases = "C, CC";
            Assert.True(dialog.Ok());

            string[] lines = File.ReadAllLines(Pgp);
            Assert.Equal("; mine", lines[0]);
            Assert.Equal("NOTEPAD, START NOTEPAD, 1,*File to edit: ,", lines[1]);
            Assert.Contains("QQ, *LINE", lines);
            Assert.Contains("UNKNOWN1, *NOSUCHCOMMAND", lines);
            Assert.Contains("CC, *CIRCLE", lines);
        }

        [Fact]
        public void AnAliasOfThePgpTheEditorDeletes_IsTakenOutOfTheFile()
        {
            File.WriteAllText(Pgp, "QQ, *LINE\nWW, *ARC\n");
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "LINE").Aliases = "L";
            Assert.True(dialog.Ok());

            string[] lines = File.ReadAllLines(Pgp);
            Assert.DoesNotContain("QQ, *LINE", lines);
            Assert.Contains("WW, *ARC", lines);
            Assert.Null(Typed(model, "QQ"));
        }

        [Fact]
        public void SettingsAppliedWithNoAliasChanged_DoNotMakeOrTouchTheFile()
        {
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));

            var changed = model.Settings.Clone();
            changed.AutosaveMinutes = 15;
            model.ApplySettings(changed);

            Assert.False(File.Exists(Pgp));
        }

        [Fact]
        public void WhereTheModelKeepsNoPgp_NothingIsWritten()
        {
            MainViewModel model = Model(pgpBesideSettings: false);
            model.OpenDocument(Drawing("first.dxf"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "CIRCLE").Aliases = "C, CC";

            Assert.True(dialog.Ok());

            Assert.False(File.Exists(Pgp));
            Assert.Equal("CIRCLE", Typed(model, "CC"));
        }

        [Fact]
        public void APgpThatCannotBeWritten_IsSaidOnTheCommandLine_AndTheSettingsKeepTheAlias()
        {
            File.WriteAllText(Pgp, "QQ, *LINE\n");
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "CIRCLE").Aliases = "C, CC";

            using (new FileStream(Pgp, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.True(dialog.Ok());
            }

            Assert.Contains(model.Session.History, h =>
                h.StartsWith("acad.pgp was not saved", StringComparison.Ordinal)
            );
            Assert.Equal("CIRCLE", Typed(model, "CC"));
        }

        [Fact]
        public void TheFirstWrite_HoldsTheChangedAliasesAndAHeaderAlone_AndTheCommandLineSaysWhichFile()
        {
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "CIRCLE").Aliases = "C, CC";
            Assert.True(dialog.Ok());

            string[] lines = File.ReadAllLines(Pgp);
            Assert.StartsWith("; acad.pgp", lines[0]);
            Assert.Contains(lines, l => l.Contains("User Defined Command Aliases"));
            Assert.Equal("CC, *CIRCLE", lines.Last());
            Assert.Equal(1, lines.Count(l => !l.StartsWith(";", StringComparison.Ordinal) && l.Contains("*")));
            Assert.Contains("The command aliases were written to " + Pgp, model.Session.History);
        }

        [Fact]
        public void WithNoDrawingOpen_TheEditorWritesToo_AndSaysWhichFileInTheHistory()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "CIRCLE").Aliases = "C, CC";

            Assert.True(dialog.Ok());

            Assert.Contains("CC, *CIRCLE", File.ReadAllLines(Pgp));
            Assert.Contains("The command aliases were written to " + Pgp, model.History);
        }

        [Fact]
        public void AnAcadPgpOfASupportFolder_IsReadButNeverWritten_TheEditorWritesTheFileBesideTheSettings()
        {
            string support = Path.Combine(_folder.FullPath, "support");
            Directory.CreateDirectory(support);
            string theirs = Path.Combine(support, "acad.pgp");
            File.WriteAllText(theirs, "QQ, *LINE\n");
            var settings = new GlobalSettings { SupportSearchFolders = new[] { support } };
            var model = new MainViewModel
            {
                SettingsPath = Path.Combine(_folder.FullPath, "settings.json"),
                PgpPath = Pgp,
            };
            model.ApplySettings(settings);
            model.OpenDocument(Drawing("first.dxf"));
            Assert.Equal("LINE", Typed(model, "QQ"));

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "LINE").Aliases = "L";
            dialog.Shortcuts.Single(r => r.Command == "ARC").Aliases = "A, QQ";
            Assert.True(dialog.Ok());

            Assert.Equal("QQ, *LINE\n", File.ReadAllText(theirs));
            Assert.Contains("QQ, *ARC", File.ReadAllLines(Pgp));
            Assert.Equal("ARC", Typed(model, "QQ"));
        }

        [Fact]
        public void TheDrawingsOwnFolder_IsNotLookedInForAnAcadPgp()
        {
            string drawings = Path.Combine(_folder.FullPath, "drawings");
            Directory.CreateDirectory(drawings);
            File.WriteAllText(Path.Combine(drawings, "acad.pgp"), "QQ, *LINE\n");
            string support = Path.Combine(_folder.FullPath, "support");
            Directory.CreateDirectory(support);
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings { SupportSearchFolders = new[] { support } });
            string path = Path.Combine(drawings, "plan.dxf");
            Drawing("plan.dxf").Database.Save(path);
            Assert.True(model.Open(path));

            Assert.Null(Typed(model, "QQ"));
        }

        [Fact]
        public void AnAliasAcadPgpOverridesADefaultOne_IsShownOnItsNewCommand_AndGivenBackWritesTheFile()
        {
            File.WriteAllText(Pgp, "L, *CIRCLE\n");
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            Assert.Contains("L", dialog.Shortcuts.Single(r => r.Command == "CIRCLE").AliasList);
            Assert.DoesNotContain("L", dialog.Shortcuts.Single(r => r.Command == "LINE").AliasList);

            ShortcutRowViewModel line = dialog.Shortcuts.Single(r => r.Command == "LINE");
            line.Aliases = line.Aliases + ", L";
            ShortcutRowViewModel circle = dialog.Shortcuts.Single(r => r.Command == "CIRCLE");
            circle.Aliases = string.Join(", ", circle.AliasList.Where(a => a != "L"));
            Assert.True(dialog.Ok());

            Assert.Contains("L, *LINE", File.ReadAllLines(Pgp));
            Assert.DoesNotContain("L, *CIRCLE", File.ReadAllLines(Pgp));
            Assert.Equal("LINE", Typed(model, "L"));
        }

        [Fact]
        public void AnAliasOnlyAcadPgpHolds_IsNotKeptInTheSettings_SoTakingItOutOfTheFileTakesItOut()
        {
            File.WriteAllText(Pgp, "QQ, *LINE\nL, *CIRCLE\n");
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "MOVE").Aliases = "M, MM";
            Assert.True(dialog.Ok());

            GlobalSettings saved = GlobalSettings.Load(model.SettingsPath);
            Assert.False(saved.Aliases.ContainsKey("QQ"));
            Assert.Equal("LINE", saved.Aliases["L"]);
            Assert.False(saved.Aliases.ContainsKey("MM"));
            Assert.Contains("MM, *MOVE", File.ReadAllLines(Pgp));

            // By hand: the line of QQ goes, and the line that took L from LINE.
            File.WriteAllText(Pgp, "MM, *MOVE\n");
            model.Execute("REINIT");
            Assert.Null(Typed(model, "QQ"));
            Assert.Equal("LINE", Typed(model, "L"));

            MainViewModel again = Model();
            again.OpenDocument(Drawing("again.dxf"));
            Assert.Null(Typed(again, "QQ"));
            Assert.Equal("LINE", Typed(again, "L"));
            Assert.Equal("MOVE", Typed(again, "MM"));
        }

        [Fact]
        public void ReinitTakesBackWhatTheFileNoLongerHolds_InEveryOpenDrawing()
        {
            File.WriteAllText(Pgp, "QQ, *LINE\n");
            MainViewModel model = Model();
            CadDocument first = Drawing("first.dxf");
            model.OpenDocument(first);
            model.OpenDocument(Drawing("second.dxf"));
            Assert.Equal("LINE", Typed(model, "QQ"));

            File.WriteAllText(Pgp, "WW, *ARC\n");
            model.Execute("REINIT");

            Assert.Null(Typed(model, "QQ"));
            Assert.Equal("ARC", Typed(model, "WW"));
            Assert.True(model.ShowDocument(first));
            Assert.Null(Typed(model, "QQ"));
            Assert.Equal("ARC", Typed(model, "WW"));
        }

        [Fact]
        public void RemovingAUserOverrideOfAWindowAlias_StillRestoresItWhereAcadPgpIsKept()
        {
            MainViewModel model = Model();
            model.NewDrawing();
            CadCommandRegistry first = model.Session.Registry;
            model.NewDrawing();
            CadCommandRegistry second = model.Session.Registry;
            Assert.Equal("DSETTINGS", first.Shortcuts.Aliases["DS"]);

            GlobalSettingsViewModel overrideDialog = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel dsettings = overrideDialog.Shortcuts.Single(r => r.Command == "DSETTINGS");
            ShortcutRowViewModel dist = overrideDialog.Shortcuts.Single(r => r.Command == "DIST");
            dsettings.Aliases = string.Join(", ", dsettings.AliasList.Where(a => a != "DS"));
            dist.Aliases = dist.Aliases + ", DS";
            Assert.True(overrideDialog.Ok());
            Assert.Equal("DIST", first.Shortcuts.Aliases["DS"]);
            Assert.Equal("DIST", second.Shortcuts.Aliases["DS"]);
            Assert.Contains("DS, *DIST", File.ReadAllLines(Pgp));

            GlobalSettingsViewModel removeDialog = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel distRemove = removeDialog.Shortcuts.Single(r => r.Command == "DIST");
            distRemove.Aliases = string.Join(", ", distRemove.AliasList.Where(a => a != "DS"));
            Assert.True(removeDialog.Ok());

            Assert.Equal("DSETTINGS", first.Shortcuts.Aliases["DS"]);
            Assert.Equal("DSETTINGS", second.Shortcuts.Aliases["DS"]);
            Assert.DoesNotContain("DS, *DIST", File.ReadAllLines(Pgp));
        }

        [Fact]
        public void ClearingAnAliasOfASupportFoldersAcadPgp_SaysItCanOnlyBeRemovedThere()
        {
            string support = Path.Combine(_folder.FullPath, "support");
            Directory.CreateDirectory(support);
            string theirs = Path.Combine(support, "acad.pgp");
            File.WriteAllText(theirs, "QQ, *LINE\n");
            var model = new MainViewModel
            {
                SettingsPath = Path.Combine(_folder.FullPath, "settings.json"),
                PgpPath = Pgp,
            };
            model.ApplySettings(new GlobalSettings { SupportSearchFolders = new[] { support } });
            model.OpenDocument(Drawing("first.dxf"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel line = dialog.Shortcuts.Single(r => r.Command == "LINE");
            Assert.Contains("QQ", line.AliasList);
            line.Aliases = string.Join(", ", line.AliasList.Where(a => a != "QQ"));
            Assert.True(dialog.Ok());

            Assert.Contains(
                "The alias QQ comes from " + theirs + " and can only be removed there.",
                model.Session.History
            );
            Assert.Equal("QQ, *LINE\n", File.ReadAllText(theirs));
            Assert.Equal("LINE", Typed(model, "QQ"));
        }

        [Fact]
        public void AResetToAutoCadsAliases_DoesNotPinTheDefaultsInTheFile()
        {
            string settingsFile = Path.Combine(_folder.FullPath, "settings.json");
            var custom = new GlobalSettings();
            var aliases = custom.Aliases.ToDictionary(p => p.Key, p => p.Value);
            aliases["M"] = "COPY";
            custom.SetShortcuts(aliases, custom.Keys);
            custom.Save(settingsFile);
            MainViewModel model = Model();
            model.OpenDocument(Drawing("first.dxf"));
            Assert.Equal("COPY", model.Settings.Aliases["M"]);

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.ResetShortcutsCommand.Execute(null);
            Assert.True(dialog.Ok());

            Assert.False(File.Exists(Pgp));
            Assert.Equal("MOVE", model.Settings.Aliases["M"]);

            Assert.Equal("MOVE", Typed(model, "M"));
        }
    }
}
