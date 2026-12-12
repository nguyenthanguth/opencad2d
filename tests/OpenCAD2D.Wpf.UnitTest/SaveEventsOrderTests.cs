using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Where the save events come between the command events in the window (EV-4): a saved drawing is written by the QSAVE that
    /// runs, as AutoCAD does it; the Save As of a drawing with no file yet is written by the window once the command has ended
    /// (SAVEAS) or has been ended (QSAVE: Esc ends it, so CommandCancelled comes), which the Save Drawing As dialog of the window needs.
    /// </summary>
    public sealed class SaveEventsOrderTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // Writes every command and save event of the drawing shown to the list, in order.
        private static void Record(MainViewModel model, List<string> events)
        {
            CadCommandSession session = model.Session;
            session.CommandWillStart += (s, e) => events.Add("CommandWillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => events.Add("CommandEnded:" + e.GlobalCommandName);
            session.CommandCancelled += (s, e) => events.Add("CommandCancelled:" + e.GlobalCommandName);
            session.Document.BeginSave += (s, e) => events.Add("BeginSave");
            session.Document.SaveComplete += (s, e) => events.Add("SaveComplete");
            session.Document.AbortSave += (s, e) => events.Add("AbortSave");
        }

        [Fact]
        public void QsaveOfADrawingWithAFile_SavesInsideTheCommand()
        {
            var model = new MainViewModel();
            model.StubDialogs();
            model.NewDrawing();
            Assert.True(model.SaveAs(Path.Combine(_folder.FullPath, "plan.dxf")));
            var events = new List<string>();
            Record(model, events);

            model.Execute("QSAVE");

            Assert.Equal(new[] { "CommandWillStart:QSAVE", "BeginSave", "SaveComplete", "CommandEnded:QSAVE" }, events);
        }

        [Fact]
        public void SaveAsTypedForADrawingWithNoFile_SavesOnceTheCommandHasEnded()
        {
            string path = Path.Combine(_folder.FullPath, "new.dxf");
            var model = new MainViewModel();
            model.StubDialogs();
            model.NewDrawing();
            model.SaveAsRequested += (s, e) => model.SaveAs(path);
            var events = new List<string>();
            Record(model, events);

            model.Execute("SAVEAS");

            Assert.True(File.Exists(path));
            Assert.Equal(
                new[] { "CommandWillStart:SAVEAS", "CommandEnded:SAVEAS", "BeginSave", "SaveComplete" },
                events
            );
        }

        [Fact]
        public void QsaveTypedForADrawingWithNoFile_IsEndedByEscBeforeTheWindowSaves()
        {
            string path = Path.Combine(_folder.FullPath, "new.dxf");
            var model = new MainViewModel();
            model.StubDialogs();
            model.NewDrawing();
            model.SaveAsRequested += (s, e) => model.SaveAs(path);
            var events = new List<string>();
            Record(model, events);

            model.Execute("QSAVE");

            Assert.True(File.Exists(path));
            Assert.Equal(
                new[] { "CommandWillStart:QSAVE", "CommandCancelled:QSAVE", "BeginSave", "SaveComplete" },
                events
            );
        }
    }
}
