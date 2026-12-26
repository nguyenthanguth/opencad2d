using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The lines Inherit Properties carries from a hatch whose pattern is not built in, under a turned UCS: they are turned by
    /// the UCS once. MYPAT runs at 0 and 45 degrees.
    /// </summary>
    public sealed class HatchCarriedTurnTests
    {
        // With the .pat file beside the drawing the source's own turn is told and the lines take that of the current UCS, as
        // AutoCAD 2021's MATCHPROP lays them; with no file they are copied as the source has them.
        [Theory]
        [InlineData(45, 45, true, 45)]
        [InlineData(45, 0, true, 0)]
        [InlineData(0, 45, true, 45)]
        [InlineData(45, 45, false, 45)]
        [InlineData(45, 0, false, 45)]
        [InlineData(0, 45, false, 0)]
        public void TheCarriedLinesAreTurnedByTheUcsOnce(int madeAt, int inheritedAt, bool file, double firstLine)
        {
            Carried(madeAt, inheritedAt, file, (document, session, source) =>
            {
                Run(session, "HATCH", "Inherit properties");
                Run(session, (object)new[] { source.Handle });
                Run(session, P(230, 30), Enter);

                DxfHatch made = document.ModelSpace.Block.OfType<DxfHatch>().Single(h => h != source);
                Assert.Equal(firstLine, Degrees(made, 0), 9);
                Assert.Equal(firstLine + 45.0, Degrees(made, 1), 9);
            });
        }

        [Fact]
        public void TheLinesOfAHatchMadeAnnotativeUnderItsUcsStayAsTheyAre()
        {
            Carried(45, 45, false, (document, session, source) =>
            {
                Run(session, "-HATCHEDIT");
                Run(session, (object)new[] { source.Handle });
                Run(session, "AN", "Y");

                DxfHatch edited = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
                Assert.Equal(DxfAnnotativeStates.True, edited.Annotative);
                Assert.Equal(45.0, Degrees(edited, 0), 9);
            });
        }

        private static double Degrees(DxfHatch hatch, int line) =>
            hatch.GetPatternDefinitionAt(line).Angle * 180.0 / Math.PI;

        /// <summary>A square hatched MYPAT under one UCS and a second square beside it, the session then under another.</summary>
        private static void Carried(
            int madeAt,
            int nowAt,
            bool file,
            Action<CadDocument, CadCommandSession, DxfHatch> then
        )
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-c6-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string pattern = Path.Combine(folder, "MYPAT.pat");
                File.WriteAllText(pattern, "*MYPAT,Mine\n0, 0,0, 0,5\n45, 0,0, 0,7\n");
                var database = new DxfDatabase("AC1027");

                foreach (double x in new[] { 0.0, 200.0 })
                {
                    database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(x + 30, 30, 0), GeoVector3.ZAxis, 30));
                }

                CadDocument document = CadDocument.From(database, Path.Combine(folder, "carried.dxf"));
                document.SupportFolders = new[] { folder };
                document.HatchSettings = new CadHatchSettings { PatternName = "MYPAT", PatternFile = pattern };
                CadCommandSession session = Session(document);
                session.Tolerance = Tolerance.Default;
                Turn(session, madeAt);

                Run(session, "HATCH", P(30, 30), Enter);
                DxfHatch source = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
                Turn(session, 0);
                Turn(session, nowAt);

                if (!file)
                {
                    File.Delete(pattern);
                }

                then(document, session, source);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static void Turn(CadCommandSession session, int degrees)
        {
            if (degrees == 0)
            {
                Run(session, "UCS", "W");
            }
            else
            {
                Run(session, "UCS", "Z", degrees.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }
}
