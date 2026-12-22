using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Esc with a line of AutoLISP waiting for its closing parenthesis, under the prompt <c>(_&gt;</c>.</summary>
    public sealed class LispLineEscapeTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Waiting()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.Execute("(setq a");
            Assert.Equal("(_>", model.Session.PromptText);
            return model;
        }

        private static void AssertCancelled(MainViewModel model, int before)
        {
            Assert.Equal(string.Empty, model.Session.PromptText);
            Assert.Equal(new[] { "(_> *Cancel*", "; error: Function cancelled" }, model.History.Skip(before).ToArray());
        }

        [Fact]
        public void Esc_CancelsTheWaitingLine_WithNoCommandRunning()
        {
            MainViewModel model = Waiting();
            int before = model.History.Count;

            model.Escape();

            AssertCancelled(model, before);
        }

        [Fact]
        public void EscOnTheDrawing_CancelsTheWaitingLine() =>
            PythonWindowKit.OnWindowThread(() =>
            {
                MainViewModel model = Waiting();
                var canvas = new CadCanvas { Document = model.Document, Session = model.Session };

                try
                {
                    int before = model.Session.History.Count;

                    canvas.Cancel();

                    Assert.Equal(string.Empty, model.Session.PromptText);
                    Assert.Equal("(_> *Cancel*", model.Session.History.Skip(before).First());
                }
                finally
                {
                    canvas.Dispose();
                }
            });
    }
}
