using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Plot transparency kept with a layout and a page setup as AutoCAD 2021 keeps it (its console, PlotTransparency set through
    /// .NET): extended data PLOTTRANSPARENCY of the plot settings, 1071 holding 1, or 0 once switched off again; a layout never
    /// given it has none.
    /// </summary>
    public sealed class PlotTransparencyKeptTests : IDisposable
    {
        private readonly ScratchFolders _folders = new ScratchFolders();
        private readonly string _folder;

        public PlotTransparencyKeptTests() => _folder = _folders.Make("a5-plot-");

        public void Dispose() => _folders.Dispose();

        private static CadDocument Drawing(string version) => CadDocument.From(CadTemplate.CreateMetric(), "plot.dxf");

        private static CadSpace Sheet(CadDocument document) => document.Spaces[1];

        private static string Stored(DxfPlotSettings settings) =>
            string.Join(
                " ",
                settings.GetXDataForApplication("PLOTTRANSPARENCY")?.Select(g => g.TypeCode + "=" + g.Value.Trim())
                    ?? new string[0]
            );

        private CadDocument SavedAndOpened(CadDocument document, string version, string type)
        {
            string path = Path.Combine(_folder, "kept" + type);
            document.SaveAs(path, version, null);
            return CadDocument.Open(path);
        }

        private static void Apply(CadDocument document, bool transparency)
        {
            CadPlotSettings settings = CadPlotSettings.Read(document, Sheet(document));
            settings.PlotTransparency = transparency;
            Assert.True(settings.ApplyTo(document, Sheet(document)).Succeeded);
        }

        private static DxfLayout Layout(CadDocument document) =>
            document.Database.Layouts.Single(l => l.LayoutName == Sheet(document).Name);

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dwg")]
        public void ApplyToLayout_IsKeptThroughASave_OnAndThenOff(string version, string type)
        {
            CadDocument document = Drawing(version);
            Apply(document, false);
            Assert.Equal(string.Empty, Stored(Layout(document)));

            Apply(document, true);
            CadDocument opened = SavedAndOpened(document, version, type);
            Assert.True(CadPlotSettings.Read(opened, Sheet(opened)).PlotTransparency);
            Assert.EndsWith("1071=1", Stored(Layout(opened)));

            Apply(opened, false);
            CadDocument again = SavedAndOpened(opened, version, type);
            Assert.False(CadPlotSettings.Read(again, Sheet(again)).PlotTransparency);
            Assert.EndsWith("1071=0", Stored(Layout(again)));
        }

        [Fact]
        public void UndoOfApplyToLayout_TakesItBack_AndRedoGivesItAgain()
        {
            CadDocument document = Drawing("AC1032");
            Apply(document, true);

            document.Undo();
            Assert.False(CadPlotSettings.Read(document, Sheet(document)).PlotTransparency);

            document.Redo();
            Assert.True(CadPlotSettings.Read(document, Sheet(document)).PlotTransparency);
        }

        [Fact]
        public void APageSetup_KeepsIt_ThroughSetCurrentAndImport()
        {
            CadDocument document = Drawing("AC1032");
            CadPlotSettings settings = CadPlotSettings.Read(document, Sheet(document));
            settings.PlotTransparency = true;
            Assert.True(settings.SaveAsPageSetup(document, "Clear", false).Succeeded);
            Assert.True(CadPlotSettings.ReadPageSetup(document, Sheet(document), "Clear").PlotTransparency);

            Assert.True(CadPlotSettings.SetCurrentPageSetup(document, Sheet(document), "Clear").Succeeded);
            Assert.True(CadPlotSettings.Read(document, Sheet(document)).PlotTransparency);

            CadDocument other = Drawing("AC1032");
            Assert.True(CadPlotSettings.ImportPageSetups(other, document.Database, new[] { "Clear" }).Succeeded);
            Assert.True(CadPlotSettings.ReadPageSetup(other, Sheet(other), "Clear").PlotTransparency);
        }

        [Fact]
        public void ACopyOfALayout_AndOneTakenFromAnotherDrawing_KeepIt()
        {
            CadDocument document = Drawing("AC1032");
            Apply(document, true);

            EditingDrawings.Run(EditingDrawings.Session(document), "-LAYOUT", "Copy", Sheet(document).Name, "Copied");
            DxfLayout copy = document.Database.Layouts.Single(l => l.LayoutName == "Copied");
            Assert.EndsWith("1071=1", Stored(copy));

            var other = new DxfDatabase("AC1032");
            CadCommands.ImportLayout(other, document.Database, copy, "Taken");
            Assert.EndsWith("1071=1", Stored(other.Layouts.Single(l => l.LayoutName == "Taken")));
        }

        [Fact]
        public void SettingAPageSetupWithoutIt_TakesItOffTheLayout()
        {
            CadDocument document = Drawing("AC1032");
            CadPlotSettings settings = CadPlotSettings.Read(document, Sheet(document));
            Assert.True(settings.SaveAsPageSetup(document, "Opaque", false).Succeeded);
            Apply(document, true);

            Assert.True(CadPlotSettings.SetCurrentPageSetup(document, Sheet(document), "Opaque").Succeeded);

            Assert.False(CadPlotSettings.Read(document, Sheet(document)).PlotTransparency);
        }
    }
}
