using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A save puts in what AutoCAD 2021 refuses a file without; opening a drawing, and copying one to read it back, puts in
    /// nothing.
    /// </summary>
    public sealed class OpeningCompletesNothingTests
    {
        // A drawing that writes no handles is read anew with them, from its own text and not from a save of it: a drawing a
        // program hands over keeps what it holds, and has no more sections than it came with.
        [Fact]
        public void ADrawingWithoutHandles_IsGivenThemWithNothingElsePutIn()
        {
            DxfDatabase handed = DxfDatabase.Parse(
                (
                    "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|100|21|0|"
                    + "0|ENDSEC|0|EOF|"
                ).Replace('|', '\n')
            );

            CadDocument document = CadDocument.From(handed, "bare");

            Assert.NotNull(document.Database.ModelSpace.Single().Handle);
            Assert.DoesNotContain("OBJECTS", document.Database.ToText());
        }

        // SAVE, QSAVE and SAVEAS print these sentences: a drawing that lacked nothing gets none.
        [Theory]
        [InlineData(null)]
        [InlineData("AC1032")]
        public void ASaveThatPutsInWhatAutoCadNeeds_SaysSo(string version)
        {
            string folder = Path.Combine(Path.GetTempPath(), "OpenCAD2D-saysaid-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument lacking = CadDocument.From(
                    DxfDatabase.Parse(
                        "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|100|21|0|0|ENDSEC|0|EOF|".Replace(
                            '|',
                            '\n'
                        )
                    ),
                    "bare"
                );
                CadDocument whole = CadDocument.From(new DxfDatabase("AC1032"), "whole");

                lacking.SaveAs(Path.Combine(folder, "lacking.dxf"), version, null);
                whole.SaveAs(Path.Combine(folder, "whole.dxf"), version, null);

                Assert.StartsWith("The file lacked what AutoCAD needs", Assert.Single(lacking.LeftOutOfDxf));
                Assert.Empty(whole.LeftOutOfDxf);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
