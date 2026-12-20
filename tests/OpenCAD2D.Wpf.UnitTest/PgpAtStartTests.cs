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
    }
}
