using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -LINETYPE Load with the names of AutoCAD's two files, which the presenter does not ship: acad.lin means its own linetypes
    /// in inches and acadiso.lin in millimetres, as AutoCAD 2021's two files have them.
    /// </summary>
    public class Lt1LinetypeFileTests
    {
        private static double LengthOf(CadDocument document, string name) =>
            document.Database.LinetypeTable[name].PatternLength;

        private static string Load(CadDocument document, params string[] answers)
        {
            CadCommandSession session = Session(document);
            Run(
                session,
                new object[] { "-LINETYPE", "L" }
                    .Concat(answers)
                    .Concat(new object[] { "" })
                    .ToArray()
            );
            return string.Join("\n", session.History);
        }

        [Theory]
        [InlineData("acad.lin", DxfMeasurementValue.Metric, 1.25)]
        [InlineData("ACAD", DxfMeasurementValue.Metric, 1.25)]
        [InlineData("acadiso.lin", DxfMeasurementValue.English, 31.75)]
        [InlineData("acadiso", DxfMeasurementValue.Metric, 31.75)]
        [InlineData("C:/no/such/folder/acadiso.lin", DxfMeasurementValue.Metric, 31.75)]
        public void TheNamesOfAutoCadsFiles_MeanTheOwnSetInTheirUnits(
            string file,
            DxfMeasurementValue units,
            double length
        )
        {
            CadDocument document = Blank();
            document.Database.Measurement = units;

            string said = Load(document, "DIVIDE", file);

            Assert.Contains("Linetype \"DIVIDE\" loaded.", said);
            Assert.Equal(length, LengthOf(document, "DIVIDE"), 9);
        }

        [Fact]
        public void ALoadedOneIsReloadedFromTheOtherFile()
        {
            CadDocument document = Blank();
            Load(document, "DIVIDE", "acad.lin");

            string said = Load(document, "DIVIDE", "acadiso.lin", "Y");

            Assert.Contains("Linetype \"DIVIDE\" reloaded.", said);
            Assert.Equal(31.75, LengthOf(document, "DIVIDE"), 9);
        }

        [Fact]
        public void AFileOfThatNameOnTheSearchPath_Wins()
        {
            string folder = Path.Combine(Path.GetTempPath(), "lt1-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                File.WriteAllText(Path.Combine(folder, "acad.lin"), "*DIVIDE,mine\nA,3,-1\n");
                CadDocument document = Blank();
                document.SupportFolders = new[] { folder };

                Load(document, "DIVIDE", "acad.lin");

                Assert.Equal(4.0, LengthOf(document, "DIVIDE"), 9);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AFileThatIsNotThere_IsSaidAsAutoCadSaysIt()
        {
            string said = Load(Blank(), "DIVIDE", "nofile.lin");

            Assert.Contains("\"nofile.lin\": Can't find file.", said);
        }
    }
}
