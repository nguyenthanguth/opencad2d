using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;
using Xunit;
using OleObjects = OpenCAD2D.UnitTest.OleObjects;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the window does when something goes wrong around a save: an OLE object saved in its application waits while the
    /// drawing is published, an autosave copy that could not be written is tried again and said once, and the copy written
    /// before the app ends does not depend on SAVETIME or on a command running.
    /// </summary>
    public sealed class SaveAndWatchFaultWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public SaveAndWatchFaultWindowTests()
        {
            CadOleFrames.OpenFolder = Path.Combine(_folder.FullPath, "ole");
            CadOleWatch.PollMilliseconds = 20;
        }

        public void Dispose()
        {
            CadOleFrames.OpenFolder = null;
            CadOleWatch.PollMilliseconds = 500;
            _folder.Dispose();
        }

        private static byte[] Package(byte seed)
        {
            var bytes = new byte[1024];
            bytes[0] = (byte)'P';
            bytes[1] = (byte)'K';
            bytes[2] = 3;
            bytes[3] = 4;
            bytes[4] = seed;
            return bytes;
        }

        private static List<DxfLine> Lines(CadDocument document)
        {
            return document.ModelSpace.Block.OfType<DxfLine>().ToList();
        }

        [Fact]
        public void AWorkbookSavedWhileTheDrawingIsPublished_WaitsAndIsPutInOnceThePublishEnded()
        {
            // A drawing of one Excel sheet and a sheet to publish: the frame is copied into the metric template's model space.
            CadDocument seed = OleObjects.Drawing(OleObjects.ExcelSheet(null, Package(1)), out DxfOle2Frame seedFrame);
            DxfDatabase database = CadTemplate.CreateMetric();
            seed.Database.WblockCloneObjects(new DxfEntity[] { seedFrame }, database.ModelSpace);
            database.Layouts.Single(l => l.LayoutName == "Layout1").LayoutName = "Sheet";
            string drawingPath = Path.Combine(_folder.FullPath, "ole.dwg");
            CadDocument.From(database, drawingPath).SaveAs(drawingPath);

            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(drawingPath));
            DxfOle2Frame frame = model.Document.ModelSpace.Block.OfType<DxfOle2Frame>().Single();
            string opened = null;
            model.OpenLink = address =>
            {
                opened = address;
                return true;
            };
            model.Document.Selection.Set(new[] { frame.Handle });
            model.Execute("OLEOPEN");
            Assert.NotNull(opened);

            CadSheetSetFile setFile = CadSheetSetFile.Create(Path.Combine(_folder.FullPath, "Set.dst"), "Set", null);
            setFile.Change(set =>
            {
                set.PublishOptions.PromptForName = false;
                set.NewSubset("Sub", null, false).ImportLayouts(drawingPath, new[] { "Sheet" }, false);
            });

            bool ran = false;
            bool changedWhilePublishing = true;
            bool stillPending = false;
            model.RunSheetSetPublish = (list, printers) =>
            {
                ran = true;
                Assert.True(model.IsPublishing);
                File.WriteAllBytes(opened + ".tmp", Package(2));
                File.Delete(opened);
                File.Move(opened + ".tmp", opened);
                File.SetLastWriteTimeUtc(opened, DateTime.UtcNow.AddSeconds(5));
                DateTime end = DateTime.UtcNow.AddSeconds(10);

                while (!model.Document.OleWatch.HasPending && DateTime.UtcNow < end)
                {
                    Thread.Sleep(10);
                }

                Assert.True(model.Document.OleWatch.HasPending);

                // What the window's thread runs from its queue while the progress window of the publish is up.
                model.ApplyOleChanges(model.Document);
                changedWhilePublishing =
                    ((DxfOle2Frame)model.Document.FindEntity(frame.Handle)).GetEmbeddedDocument(out _)[4] == 2;
                stillPending = model.Document.OleWatch.HasPending;
                return new CadPublishResult();
            };

            model.PublishSheetSet(setFile, null, CadPublishTo.Pdf, null);

            Assert.True(ran);
            Assert.False(changedWhilePublishing);
            Assert.True(stillPending);

            model.ApplyOleChanges(model.Document);

            Assert.Equal(2, ((DxfOle2Frame)model.Document.FindEntity(frame.Handle)).GetEmbeddedDocument(out _)[4]);
            Assert.False(model.Document.OleWatch.HasPending);
        }

        private MainViewModel WithAFile(int minutes, out string drawingPath, out string settingsFolder)
        {
            settingsFolder = Path.Combine(_folder.FullPath, "settings");
            Directory.CreateDirectory(settingsFolder);
            drawingPath = Path.Combine(_folder.FullPath, "plan.dxf");
            CadDocument.From(new DxfDatabase("AC1027"), drawingPath).SaveAs(drawingPath);
            var model = new MainViewModel { SettingsPath = Path.Combine(settingsFolder, "settings.json") };
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = minutes });
            Assert.True(model.Open(drawingPath));
            return model;
        }

        [Fact]
        public void AnAutosaveThatCouldNotBeWritten_IsSaidOnce_AndTriedAgainWithoutAnotherEdit()
        {
            MainViewModel model = WithAFile(1, out string drawingPath, out string settingsFolder);
            model.Execute("LINE");
            model.Session.Feed("0,0");
            model.Session.Feed("10,0");
            model.Session.Enter();
            string beside = Path.Combine(_folder.FullPath, "plan.autosave.dxf");

            // The copy beside the drawing is held open, and the folder the copy falls back to is a file: both fail.
            string fallback = Path.Combine(settingsFolder, "Autosave");
            File.WriteAllText(fallback, "busy");

            using (new FileStream(beside, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Empty(model.Autosave());
                Assert.Empty(model.Autosave());
            }

            Assert.Equal(
                1,
                model.History.Count(l => l.StartsWith("Autosave could not write", StringComparison.Ordinal))
            );

            File.Delete(beside);
            File.Delete(fallback);

            Assert.Contains(beside, model.Autosave());
            Assert.True(File.Exists(beside));
        }

        [Fact]
        public void TheAutosaveBeforeTheEnd_WritesADrawingInACommand_WhateverSavetimeIs()
        {
            MainViewModel model = WithAFile(0, out string drawingPath, out _);
            model.Execute("LINE");
            model.Session.Feed("0,0");
            model.Session.Feed("10,0");
            Assert.True(model.Session.IsRunning);
            string beside = Path.Combine(_folder.FullPath, "plan.autosave.dxf");

            // The one the timer runs keeps its rules: nothing for SAVETIME 0, and nothing for a drawing in a command.
            Assert.Empty(model.Autosave());
            Assert.False(File.Exists(beside));

            IReadOnlyList<string> written = model.AutosaveBeforeEnd();

            Assert.Contains(beside, written);
            Assert.True(File.Exists(beside));
            Assert.Single(Lines(CadDocument.Open(beside)));
        }

        [Fact]
        public void TheAutosaveBeforeTheEnd_LeavesADrawingInADryRun_AsItsTrialEditsAreMeantToBeThrownAway()
        {
            MainViewModel model = WithAFile(0, out _, out _);
            model.Execute("LINE");
            model.Session.Feed("0,0");
            model.Session.Feed("10,0");
            model.Session.Enter();
            string beside = Path.Combine(_folder.FullPath, "plan.autosave.dxf");
            model.Document.BeginDryRun();

            try
            {
                Assert.Empty(model.AutosaveBeforeEnd());
                Assert.False(File.Exists(beside));
            }
            finally
            {
                model.Document.EndDryRun();
            }

            Assert.Contains(beside, model.AutosaveBeforeEnd());
        }
    }
}
