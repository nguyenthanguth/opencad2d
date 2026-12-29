using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool's command in the app: ended by a click on a layout tab, or by the closing of its drawing.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class AppEndingTests
    {
        // The view model with one drawing open and the sample tool loaded; the folder is taken away afterwards.
        private static void InApp(params Action<MainViewModel, string>[] steps)
        {
            string folder = Path.Combine(Path.GetTempPath(), "mgd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "tool.dxf");
            new DxfDatabase("AC1032").Save(file);
            MainViewModel model = null;
            Action open = () =>
            {
                Hosting.MgdHost.Register();
                model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
                CadCodeHost.ActiveSession = () => model.Session;
                model.Open(file);
                CadPlugin
                    .FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly })
                    .AddTo(model.Session.Registry);
            };

            try
            {
                WindowTests.InWindow(
                    steps
                        .Select(step => (Action)(() => step(model, file)))
                        .Prepend(open)
                        .Append(() => CadCodeHost.ActiveSession = null)
                        .ToArray()
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static void Type(MainViewModel model, string line)
        {
            model.CommandText = line;
            model.SubmitCommand();
        }

        private static int Lines(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased);

        private static CadSpace Layout(MainViewModel model) =>
            model.Document.Spaces.First(s => s != model.Document.CurrentSpace);

        [Fact]
        public void AClickOnALayoutTab_AbortsWhatTheWaitingToolHoldsOpen()
        {
            CadDocument document = null;

            InApp(
                (model, _) => Type(model, "WWAIT"),
                (model, _) =>
                {
                    document = model.Document;
                    Assert.Equal("Second:", model.Session.Prompt.Text);
                    model.SelectSpace(Layout(model));
                },
                (model, _) => { },
                (model, _) =>
                {
                    Assert.Equal("NotOpenForWrite Cancel", SampleTool.Writing.Committed);
                    Assert.False(model.Session.IsRunning);
                    Assert.Equal(0, Lines(document));
                }
            );
        }

        // The click ends what runs; a command started afterwards is as any other.
        [Fact]
        public void AfterAClickOnALayoutTab_EscapeStillAnswersTheNextToolCancel()
        {
            InApp(
                (model, _) =>
                {
                    model.SelectSpace(Layout(model));
                    Type(model, "WWAIT");
                },
                (model, _) =>
                {
                    Assert.Equal("Second:", model.Session.Prompt.Text);
                    model.Session.Escape();
                },
                (model, _) => { },
                (model, _) =>
                {
                    Assert.Equal("OK Cancel", SampleTool.Writing.Committed);
                    Assert.Equal(2, Lines(model.Document));
                }
            );
        }

        [Theory]
        [InlineData(CadSaveChoice.DontSave)]
        [InlineData(CadSaveChoice.Save)]
        public void ADrawingClosedWhileItsToolWaits_HasNothingOfTheOpenTransaction_HereOrInItsFile(CadSaveChoice choice)
        {
            CadDocument document = null;

            InApp(
                (model, _) =>
                {
                    model.AskSaveChanges = d => choice;
                    Type(model, "WONE");
                },
                (model, _) => Type(model, "WWAIT"),
                (model, _) =>
                {
                    document = model.Document;
                    Assert.Equal("Second:", model.Session.Prompt.Text);
                    Assert.True(model.CloseDocument(document));
                },
                (model, _) => { },
                (model, file) =>
                {
                    Assert.Equal("NotOpenForWrite Cancel", SampleTool.Writing.Committed);
                    Assert.Equal(1, Lines(document));
                    var saved = CadDocument.Open(file).Database;
                    Assert.Equal(
                        choice == CadSaveChoice.Save ? 1 : 0,
                        saved.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased)
                    );
                }
            );
        }
    }
}
