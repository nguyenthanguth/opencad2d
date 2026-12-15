using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ERASE, BLOCK and -WBLOCK keep what they take out of the drawing for OOPS without cloning it into a drawing of its own,
    /// blocks and all (that clone took 20 s at an ERASE of 1 000 objects of a big plan): counted by the clones the core logs,
    /// which a global writer hears, so the tests run alone, in the speed collection.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Pfe1OopsKeepSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>Runs the work and says how many times it copied entities together into another drawing, which is how the core logs a deep clone.</summary>
        private static int Clones(Action work)
        {
            Action<GeometryHelperLogLevel, string, Exception> before = GeometryHelperLog.Writer;
            int clones = 0;
            GeometryHelperLog.Writer = (level, text, exception) =>
            {
                if (text.Contains("entities were copied together"))
                {
                    clones++;
                }
            };

            try
            {
                work();
            }
            finally
            {
                GeometryHelperLog.Writer = before;
            }

            return clones;
        }

        [Fact]
        public void Erase_OfInsertsADimensionAndALine_ClonesNothingForOops()
        {
            CadDocument document = Pfe1OopsKeepTests.Parts(
                out string assembly,
                out string nut,
                out string dimension,
                out string line
            );
            CadCommandSession session = Session(document);

            int clones = Clones(() => Run(session, "ERASE", new[] { assembly, nut, dimension, line }, Enter));

            Assert.Equal(0, clones);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
        }

        [Fact]
        public void Block_OfObjectsTakenIn_ClonesThemOnceForTheBlock_NotAgainForOops()
        {
            CadDocument document = Pfe1OopsKeepTests.Parts(
                out string assembly,
                out string nut,
                out string dimension,
                out string line
            );
            CadCommandSession session = Session(document);

            int clones = Clones(() => Run(session, "-BLOCK", "PFE_MADE", P(0, 0), new[] { line, nut }, Enter));

            Assert.Equal(1, clones);
            Assert.True(document.Database.BlockTable.Has("PFE_MADE"));
        }

        [Fact]
        public void Wblock_OfObjectsDeletedFromTheDrawing_ClonesThemOnceForTheFile_NotAgainForOops()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-pfe1-wblock-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = Pfe1OopsKeepTests.Parts(
                    out string assembly,
                    out string nut,
                    out string dimension,
                    out string line
                );
                CadCommandSession session = Session(document);

                int clones = Clones(() =>
                    Run(session, "-W", Path.Combine(folder, "out"), Enter, P(0, 0), new[] { assembly, nut }, Enter)
                );

                Assert.Equal(1, clones);
                Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
                Run(session, "OOPS");
                Assert.Equal(2, All<DxfBlockReference>(document.ModelSpace).Count);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }
}
