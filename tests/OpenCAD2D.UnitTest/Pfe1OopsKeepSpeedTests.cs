using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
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

        [Fact]
        public void Erase_TwentyTimesInAGroupThatAlreadyWrote_OfADrawingOfOneHundredThousandLines_DoesNotSaveTheDrawingEachTime()
        {
            // A group of edits, as a run of a program over Remote or the MCP server opens: each ERASE is made where the group has
            // written, so the undo list's state is not the drawing. Saving the 100 000 lines for OOPS at each of the twenty took
            // 2.2 s for the twenty where the small copy of the line erased takes 1.2 s (the rest is the twenty LINEs and the group).
            SpeedGuard.AssertWithin(
                1.6,
                () =>
                {
                    var db = new DxfDatabase("AC1027");

                    for (int i = 0; i < 100000; i++)
                    {
                        db.ModelSpace.AppendEntity(
                            new DxfLine(
                                new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0, 0),
                                new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 3.0, 0)
                            )
                        );
                    }

                    CadCommandSession session = Session(CadDocument.From(db, "pfe1-group.dxf"));
                    session.Document.GetDisplay(session.Document.ModelSpace);
                    Run(session, "LINE", P(0, -50), P(10, -50), Enter);
                    Run(session, "ERASE", "L", Enter);
                    return session;
                },
                session =>
                {
                    session.Document.BeginGroup("Twenty");

                    for (int i = 0; i < 20; i++)
                    {
                        Run(session, "LINE", P(0, -50 - i), P(10, -50 - i), Enter);
                        Run(session, "ERASE", "L", Enter);
                    }

                    Assert.True(session.Document.EndGroup(false));
                    Assert.Equal(100000, All<DxfLine>(session.Document.ModelSpace).Count);
                }
            );
        }
    }
}
