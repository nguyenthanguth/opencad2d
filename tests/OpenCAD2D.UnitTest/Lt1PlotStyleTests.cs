using System;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The names -PLOT takes at "Enter plot style table name", measured in AutoCAD 2021's console (package lt1): a file by its
    /// full path with either slash, with or without its extension, a path to a folder that is not there with the name of a
    /// table that is known, and a table of the other kind than the drawing's.
    /// </summary>
    public class Lt1PlotStyleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "lt1ps-" + Guid.NewGuid().ToString("N"));

        private readonly string _elsewhere;

        public Lt1PlotStyleTests()
        {
            _elsewhere = Path.Combine(_folder, "elsewhere");
            Directory.CreateDirectory(_elsewhere);
            CadPlotStyleFolder.EnsureBuiltIns(_folder);
            Save(Path.Combine(_elsewhere, "site plots.ctb"), 0xFF0000);
            Save(Path.Combine(_folder, "office.ctb"), 0x00FF00);
        }

        public void Dispose() => Directory.Delete(_folder, true);

        private static void Save(string path, int rgb)
        {
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();

            foreach (CadPlotStyle style in sheet.Styles)
            {
                style.Rgb = rgb;
            }

            sheet.Save(path);
        }

        private CadCommandSession AtTheTable(CadDocument document)
        {
            document.PlotStyleFolder = _folder;
            CadCommandSession session = Session(document);
            Run(session, "-PLOT", "Y");
            Run(session, Enter, CadPlotSettings.PdfDevice, Enter, Enter, Enter, Enter, "Extents", "Fit", "Center", "Y");
            return session;
        }

        // What -PLOT holds for the layout once the name is taken and the setup saved, without plotting.
        private string Stored(string typed)
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = AtTheTable(document);
            Run(session, typed);
            Assert.StartsWith("Plot with lineweights?", session.PromptText);
            Run(session, Enter, Enter, Enter, "Y", "N");
            return CadPlotSettings.Read(document, document.ModelSpace).StyleSheet;
        }

        [Theory]
        [InlineData('/', true)]
        [InlineData('\\', true)]
        [InlineData('/', false)]
        public void AFileByItsFullPath_IsTaken_AndItsPathKept(char slash, bool extension)
        {
            string typed = (_elsewhere + "/site plots" + (extension ? ".ctb" : string.Empty))
                .Replace('\\', '/')
                .Replace('/', slash);
            string stored = Stored(typed);

            Assert.Equal(extension ? typed : typed + ".ctb", stored);

            // The plot reads the file at that path: its red, not a table of the folder.
            CadDocument document = PlotTests.Plan();
            document.PlotStyleFolder = _folder;
            Assert.Equal(0xFF0000, CadPlotStyleResolver.Create(document, stored).PlottedColor(0x0000FF));
        }

        [Fact]
        public void APathThatIsNotThere_WithTheNameOfAKnownTable_IsTaken_AndPlotsByThatTable()
        {
            string typed = _folder + "/no such folder/office.ctb";

            Assert.Equal(typed, Stored(typed));
            CadDocument document = PlotTests.Plan();
            document.PlotStyleFolder = _folder;
            Assert.Equal(0x00FF00, CadPlotStyleResolver.Create(document, typed).PlottedColor(0x0000FF));
        }

        [Fact]
        public void ATableOfTheOtherKind_IsTakenWhereItsExtensionIsGiven()
        {
            Assert.Equal("monochrome.stb", Stored("monochrome.stb"));
            Assert.Equal("monochrome.ctb", Stored("monochrome"));
        }

        [Theory]
        [InlineData("nosuch")]
        [InlineData("nosuch.stb")]
        [InlineData("office.txt")]
        [InlineData("\"office.ctb\"")]
        [InlineData("elsewhere/site plots.ctb")]
        [InlineData("D:/no such folder/nosuch.ctb")]
        public void AnUnknownName_AndARelativePath_AreRefused(string typed)
        {
            CadCommandSession session = AtTheTable(PlotTests.Plan());
            Run(session, typed);
            Assert.Equal("<" + typed + "> not found.", session.History.Last());
        }
    }
}
