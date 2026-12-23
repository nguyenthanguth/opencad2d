using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The Dim style a dimension has, picked again in the palette, takes its overrides off, as AutoCAD 2021 does.</summary>
    public sealed class DimStylePickedAgainTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void ThePaletteAndQuickProperties_TellTheirRowsOfAValuePickedAgain()
        {
            foreach (string file in new[] { "CadWorkspace.xaml", "QuickPropertiesWindow.xaml" })
            {
                Assert.Contains("local:CadPickAgain.IsEnabled=\"True\"", File.ReadAllText(Source(file)));
            }
        }

        [Theory]
        [InlineData("LEADER")]
        [InlineData("TOLERANCE")]
        [InlineData("DIMENSION")]
        public void PickingTheStyleAgain_WhereNoDimensionHasAnOverride_IsNoUndoStep(string kind) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                var database = CadTemplate.CreateMetric();
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

                if (kind == "TOLERANCE")
                {
                    database.ModelSpace.AppendEntity(
                        new DxfTolerance { Text = "{\\Fgdt;j}%%v0.1", DimensionStyleName = "Standard" }
                    );
                }

                model.OpenDocument(CadDocument.From(database, "dim.dxf"), "dim.dxf");
                string[] typed =
                    kind == "LEADER" ? new[] { "0,0", "10,10", "20,10", "A", "", "N" }
                    : kind == "DIMENSION" ? new[] { "0,0", "100,0", "50,20" }
                    : null;

                if (typed != null)
                {
                    model.StartCommand(kind == "LEADER" ? "LEADER" : "DIMLINEAR");

                    foreach (string line in typed)
                    {
                        model.Execute(line);
                    }
                }

                DxfEntity Entity() => model.Document.ModelSpace.Block.Single();
                string[] one = { Entity().Handle };

                // A leader and a frame keep their overrides: the list is theirs to leave alone.
                if (kind != "DIMENSION")
                {
                    string row0 = kind == "LEADER" ? "Arrow size" : "Text height";
                    Assert.True(CadPropertyEditor.Set(model.Document, one, row0, "9").Succeeded);
                }

                model.Document.Selection.Set(one);
                PropertyRowViewModel row = model
                    .PropertyGroups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Dim style");
                object step = model.Document.NextUndo;

                row.PickAgain();

                Assert.Same(step, model.Document.NextUndo);
            });

        private static string Source(string file, [CallerFilePath] string here = null) =>
            Path.Combine(Path.GetDirectoryName(here), "..", "..", "src", "OpenCAD2D.Wpf", "Controls", file);

        [Fact]
        public void ClickingTheStyleItHasInTheList_TakesTheOverridesOff() =>
            PythonWindowKit.OnWindowThread(() =>
            {
                var database = CadTemplate.CreateMetric();
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                model.OpenDocument(CadDocument.From(database, "dim.dxf"), "dim.dxf");
                model.StartCommand("DIMLINEAR");
                model.Execute("0,0");
                model.Execute("100,0");
                model.Execute("50,20");
                DxfDimension Dimension() => model.Document.ModelSpace.Block.OfType<DxfDimension>().Single();
                double plain = Dimension().Dimtxt;
                model.Document.Selection.Set(new[] { Dimension().Handle });
                Assert.True(model.Document.Selection.Count == 1);
                Assert.True(
                    CadPropertyEditor.Set(model.Document, new[] { Dimension().Handle }, "Text height", "7").Succeeded
                );
                Assert.Equal(7.0, Dimension().Dimtxt);
                PropertyRowViewModel row = model
                    .PropertyGroups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Dim style");

                var item = new ComboBoxItem { Content = row.Value };
                var box = new ComboBox { DataContext = row };
                box.Items.Add(item);
                item.IsSelected = true;
                CadPickAgain.SetIsEnabled(box, true);

                item.RaiseEvent(
                    new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                    {
                        RoutedEvent = Mouse.PreviewMouseUpEvent,
                    }
                );

                Assert.Equal(plain, Dimension().Dimtxt);
            });
    }
}
