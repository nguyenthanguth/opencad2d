using System;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MATCHPROP of a pattern onto an annotative solid hatch writes the lines at every scale, as the Properties palette and
    /// -HATCHEDIT write them: a hatch of ANSI31 lines 3.175 apart shown at 1:2 has them 6.35 apart. A solid or a gradient onto
    /// an annotative hatch writes the record alone, as AutoCAD 2021's own change to Solid does.
    /// </summary>
    public class MatchPropAnnotativeHatchTests
    {
        [Fact]
        public void APatternOntoAnAnnotativeSolid_IsLaidAtEveryScale()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "h.dxf");
            CadCommandSession session = Session(document);
            session.Feed("!(setvar \"CANNOSCALE\" \"1:2\")");
            session.Feed(
                "(progn (command \"_.CIRCLE\" \"0,0\" \"10\") (setq a (entlast)) (command \"_.CIRCLE\" \"40,0\" \"10\")"
                    + " (setq b (entlast)) (command \"_.-HATCH\" \"_AN\" \"_Y\" \"_P\" \"_SOLID\" \"_S\" a \"\" \"\")"
                    + " (setq s (entlast)) (command \"_.-HATCH\" \"_AN\" \"_N\" \"_P\" \"ANSI31\" \"1\" \"0\" \"_S\" b \"\" \"\")"
                    + " (setq p (entlast)) (command \"_.MATCHPROP\" p s \"\"))"
            );
            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().First();
            Assert.False(hatch.IsSolidFill);
            DxfPatternDefinition line = hatch.GetPatternDefinitionAt(0);
            Assert.Equal(6.35, Math.Sqrt(line.OffsetX * line.OffsetX + line.OffsetY * line.OffsetY), 6);

            // What the one scale of the hatch holds: a line, spaced as the record shows it.
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                document.Database.Save(path);
                string[] lines = File.ReadAllLines(path).Select(l => l.Trim()).ToArray();
                int context = Array.LastIndexOf(lines, "AcDbHatchObjectContextData");
                Assert.Equal("78", lines[context + 1]);
                Assert.Equal("1", lines[context + 2]);
                int offset = Array.IndexOf(lines, "46", context);
                Assert.Equal(line.OffsetY, double.Parse(lines[offset + 1], CultureInfo.InvariantCulture), 6);
            }
            finally
            {
                File.Delete(path);
            }
        }

        // The lines written at the scales go and come with the one step of U and REDO.
        [Fact]
        public void UTakesTheLinesAtEveryScaleBackAndRedoGivesThem()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "h.dxf");
            CadCommandSession session = Session(document);
            session.Feed("!(setvar \"CANNOSCALE\" \"1:2\")");
            session.Feed(
                "(progn (command \"_.CIRCLE\" \"0,0\" \"10\") (setq a (entlast)) (command \"_.CIRCLE\" \"40,0\" \"10\")"
                    + " (setq b (entlast)) (command \"_.-HATCH\" \"_AN\" \"_Y\" \"_P\" \"_SOLID\" \"_S\" a \"\" \"\")"
                    + " (setq s (entlast)) (command \"_.-HATCH\" \"_AN\" \"_N\" \"_P\" \"ANSI31\" \"1\" \"0\" \"_S\" b \"\" \"\")"
                    + " (setq p (entlast)))"
            );
            string before = document.Database.ToText();
            session.Feed("(command \"_.MATCHPROP\" p s \"\")");
            string after = document.Database.ToText();
            Assert.NotEqual(before, after);

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
        }
    }
}
