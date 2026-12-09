using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 MEDIUM WPF findings (#9, #10, #11).
    /// </summary>
    public sealed class Audit35MediumWpfIoTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // Row #9
        [Fact]
        public void Row09_ExportPdf_on_locked_file_writes_plot_error_without_false_missing_writer_message()
        {
            string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
            string outPdf = Path.Combine(_folder.FullPath, "locked.pdf");
            File.WriteAllBytes(outPdf, new byte[] { 1, 2, 3 });

            var model = new MainViewModel();
            Assert.True(model.Open(room));
            model.Execute("FILEDIA");
            model.Execute("0");

            using (new FileStream(outPdf, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                model.Execute("-EXPORT");
                model.Execute("PDF");
                model.Execute("Extents");
                model.Execute("No");
                model.Execute(outPdf);
                model.Execute("Y");
            }

            Assert.Contains(model.History, line =>
                line.StartsWith("The plot was not written:", StringComparison.Ordinal)
            );
            Assert.DoesNotContain(model.History, line =>
                line.IndexOf("needs the window's PDF writer", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.DoesNotContain(model.History, line => line.StartsWith("Plot written to ", StringComparison.Ordinal));
        }

        // Row #10
        [Fact]
        public void Row10_Autosave_falls_back_to_autosave_folder_when_beside_copy_cannot_be_written()
        {
            string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
            string besideCopy = Path.Combine(_folder.FullPath, "room.autosave.dxf");
            File.WriteAllText(besideCopy, "BLOCKED");
            File.SetAttributes(besideCopy, FileAttributes.ReadOnly);
            string settingsFile = Path.Combine(_folder.FullPath, "settings.json");
            string autosaveDir = Path.Combine(_folder.FullPath, "Autosave");

            try
            {
                var model = new MainViewModel { SettingsPath = settingsFile };
                model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
                Assert.True(model.Open(room));
                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("10,0");
                model.Execute("");

                IReadOnlyList<string> written = model.Autosave();

                Assert.Single(written);
                Assert.StartsWith(autosaveDir, written[0], StringComparison.OrdinalIgnoreCase);
                Assert.True(File.Exists(written[0]));

                // Closing the titled drawing without saving must also remove its fallback autosave copy.
                model.AskSaveChanges = _ => CadSaveChoice.DontSave;
                Assert.True(model.CloseDocument());
                Assert.False(
                    File.Exists(written[0]),
                    "Fallback autosave copy must be deleted when the titled drawing closes without saving."
                );
            }
            finally
            {
                File.SetAttributes(besideCopy, FileAttributes.Normal);
            }
        }

        // Row #11
        [Fact]
        public void Row11_OfferRecoveryAtStart_keeps_session_lock_when_autosave_is_on_unreachable_unc_share()
        {
            string settingsFile = Path.Combine(_folder.FullPath, "settings-row11.json");
            string autosaveDir = Path.Combine(_folder.FullPath, "Autosave");
            Directory.CreateDirectory(autosaveDir);
            string marker = Path.Combine(autosaveDir, "session-dead11.lock");
            File.WriteAllText(marker, @"\\127.0.0.1\nonexistent_a35io_share\plan.autosave.dxf" + "\n");

            var model = new MainViewModel { SettingsPath = settingsFile, ShowDrawingRecovery = _ => { } };

            Assert.False(model.OfferRecoveryAtStart());
            Assert.True(
                File.Exists(marker),
                "Dead session lock file must be kept when its autosave path is on an inaccessible network share."
            );
        }
    }
}
