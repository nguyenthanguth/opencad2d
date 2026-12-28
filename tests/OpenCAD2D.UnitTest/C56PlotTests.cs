using System;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A plot style table beside the drawing is listed by -PLOT's "?" after the plot style folder's, as AutoCAD 2021 lists it
    /// (package c56).
    /// </summary>
    public sealed class C56PlotTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c56ps-" + Guid.NewGuid().ToString("N"));

        public C56PlotTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "drawings"));
            CadPlotStyleFolder.EnsureBuiltIns(Path.Combine(_folder, "styles"));
            CadPlotStyleSheet.NewColorDependent().Save(Path.Combine(_folder, "drawings", "beside.ctb"));
            // One the folder has of the same name is listed once.
            CadPlotStyleSheet.NewColorDependent().Save(Path.Combine(_folder, "drawings", "Monochrome.ctb"));
        }

        public void Dispose() => Directory.Delete(_folder, true);

        [Fact]
        public void TheListHasTheTableBesideTheDrawingLast()
        {
            CadDocument document = PlotTests.Plan();
            document.SaveAs(Path.Combine(_folder, "drawings", "plan.dxf"));
            document.PlotStyleFolder = Path.Combine(_folder, "styles");
            CadCommandSession session = Session(document);
            Run(session, "-PLOT", "Y");
            Run(session, Enter, CadPlotSettings.PdfDevice, Enter, Enter, Enter, Enter, "Extents", "Fit", "Center", "Y");
            int before = session.History.Count;

            Run(session, "?");

            string[] listed = session
                .History.Skip(before)
                .Where(l => l.StartsWith("  \"", StringComparison.Ordinal))
                .Select(l => l.Trim().Trim('"'))
                .ToArray();
            Assert.Equal("beside.ctb", listed.Last());
            Assert.Single(listed, l => l.Equals("monochrome.ctb", StringComparison.OrdinalIgnoreCase));
        }

        // AutoCAD 2021 (c56, W1): "?" lists the named tables and the colour-dependent ones both, whichever the drawing plots by.
        [Fact]
        public void TheListHasTheTablesOfBothKinds_TheNamedOnesFirst()
        {
            CadPlotStyleSheet.NewNamed().Save(Path.Combine(_folder, "drawings", "beside.stb"));
            CadDocument document = PlotTests.Plan();
            document.SaveAs(Path.Combine(_folder, "drawings", "plan.dxf"));
            document.PlotStyleFolder = Path.Combine(_folder, "styles");
            CadCommandSession session = Session(document);
            Run(session, "-PLOT", "Y");
            Run(session, Enter, CadPlotSettings.PdfDevice, Enter, Enter, Enter, Enter, "Extents", "Fit", "Center", "Y");
            int before = session.History.Count;

            Run(session, "?");

            string[] listed = session
                .History.Skip(before)
                .Where(l => l.StartsWith("  \"", StringComparison.Ordinal))
                .Select(l => l.Trim().Trim('"').ToLowerInvariant())
                .ToArray();
            Assert.Equal(
                new[] { "monochrome.stb", "acad.ctb", "beside.stb", "beside.ctb" },
                listed.Where(l =>
                    l == "monochrome.stb" || l == "acad.ctb" || l.StartsWith("beside", StringComparison.Ordinal)
                )
            );
        }
    }
}
