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
    /// HATCHSETORIGIN and the Hatch Editor's origin on a hatch whose pattern is not one of the presenter's own: a pattern of a
    /// file of its own name on the support path is read from it, so the origin its lines are laid from is worked back as for a
    /// built-in pattern and moving it moves the lines by the difference. A hatch of user pattern ZIGLINE (a line at 30 degrees based at
    /// (2, 1), 5 apart) laid from (10, 5) has its first line based at (12, 6) turned by nothing, scale 1.
    /// </summary>
    public class HatchOriginUserPatternTests
    {
        private const string PatternText = "*ZIGLINE,Zig line\n0, 2,1, 0,5\n";

        /// <summary>Runs a test with a folder holding ZIGLINE.pat that is gone afterwards.</summary>
        private static void InFolder(Action<string> test)
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                File.WriteAllText(Path.Combine(folder, "ZIGLINE.pat"), PatternText);
                test(folder);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        /// <summary>A square of four lines 100 by 60 hatched with ZIGLINE laid from (10, 5), the pattern picked from its file.</summary>
        private static CadDocument Hatched(string folder, out DxfHatch hatch)
        {
            var database = new DxfDatabase("AC1027");
            GeoPoint3[] corners =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(100, 60, 0),
                new GeoPoint3(0, 60, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            CadDocument document = CadDocument.From(database, "zig.dxf");
            document.SupportFolders = new[] { folder };
            document.HatchSettings.PatternName = "ZIGLINE";
            document.HatchSettings.PatternFile = Path.Combine(folder, "ZIGLINE.pat");
            document.HatchSettings.OriginX = 10;
            document.HatchSettings.OriginY = 5;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", P(5, 5), Enter);
            hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal("ZIGLINE", hatch.PatternName);
            Assert.Equal(12.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(6.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);
            return document;
        }

        [Fact]
        public void TheOriginOfAUserPattern_IsWorkedBackFromItsFile()
        {
            InFolder(folder =>
            {
                CadDocument document = Hatched(folder, out DxfHatch hatch);

                GeoPoint2 origin = CadHatchOrigin.Of(hatch, document);

                Assert.Equal(10.0, origin.X, 9);
                Assert.Equal(5.0, origin.Y, 9);
            });
        }

        [Fact]
        public void HatchSetOriginToTheWorldOrigin_MovesTheLinesOfAUserPatternByTheRealDifference()
        {
            InFolder(folder =>
            {
                CadDocument document = Hatched(folder, out DxfHatch hatch);
                CadCommandSession session = Session(document);
                session.Tolerance = Tolerance.Default;

                Run(session, "HATCHSETORIGIN", new[] { hatch.Handle }, Enter, P(0, 0));

                DxfPatternDefinition line = hatch.GetPatternDefinitionAt(0);
                Assert.Equal(2.0, line.BaseX, 9);
                Assert.Equal(1.0, line.BaseY, 9);
                Assert.Equal(5.0, line.OffsetY, 9);
            });
        }

        [Fact]
        public void HatchSetOrigin_OfAUserPatternWhoseFileIsNotFound_LaysItFromTheOriginOfThePlane_AsItDid()
        {
            InFolder(folder =>
            {
                CadDocument document = Hatched(folder, out DxfHatch hatch);
                document.SupportFolders = Array.Empty<string>();
                CadCommandSession session = Session(document);
                session.Tolerance = Tolerance.Default;

                Run(session, "HATCHSETORIGIN", new[] { hatch.Handle }, Enter, P(0, 0));

                Assert.Equal(12.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
                Assert.Equal(6.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);
            });
        }
    }
}
