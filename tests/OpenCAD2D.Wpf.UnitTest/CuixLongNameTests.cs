using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenCAD2D.Tests;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A long name of a menu (M32) ends with "..." after two lines on its drop-down button.</summary>
    public sealed class CuixLongNameTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m32l-" + Guid.NewGuid().ToString("N"));

        public CuixLongNameTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private static IEnumerable<T> Below<T>(DependencyObject parent)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T inner in Below<T>(child))
                {
                    yield return inner;
                }
            }
        }

        [Fact]
        public void ADropDownOfALongName_HasTwoLinesAtMost()
        {
            const string Name = "Renumber all the members of the whole steel frame";
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var model = new MainViewModel
                    {
                        SettingsPath = Path.Combine(_folder, "settings.json"),
                        ShowMissingShx = null,
                    };
                    GlobalSettings changed = model.Settings.Clone();
                    changed.SecureLoad = 0;
                    model.ApplySettings(changed);
                    var workspace = new CadWorkspace { DataContext = model };
                    string path = new CuixFiles("LONG")
                        .Macro("ID_A", "A", "^C^CLINE")
                        .Menu("PM", Name, null, CuixFiles.Item("A", "ID_A"))
                        .Write(Path.Combine(_folder, "long.cuix"));
                    Assert.True(model.LoadCustomization(path).Succeeded);
                    model.SelectedTab = model.PluginTabs.OfType<CadToolRibbonTab>().Single();
                    workspace.Measure(new Size(1600, 800));
                    workspace.Arrange(new Rect(0, 0, 1600, 800));
                    workspace.UpdateLayout();

                    TextBlock words = Below<TextBlock>(workspace)
                        .Single(t => t.Name == "Words" && t.Text == Name && t.ActualHeight > 0);

                    Assert.InRange(words.ActualHeight, 20, 33.5);
                    Assert.Equal(TextTrimming.CharacterEllipsis, words.TextTrimming);
                    workspace.DrawingCanvas.Dispose();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }
    }
}
