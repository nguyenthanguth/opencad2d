using System;
using System.IO;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the command line is told of the objects of a file that could not be read.</summary>
    public sealed class ReadLossTests
    {
        private const string NotRead = "its type is not read yet and it was left out.";

        [Fact]
        public void OfAnExternalReference_WhatItLostIsSaidOnce()
        {
            string path = Path.Combine(Path.GetTempPath(), "read-loss-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                DamagedDwg.Write(path);
                CadCommandSession session = EditingDrawings.Session(EditingDrawings.Blank());

                EditingDrawings.Run(session, "-XREF", "A", path);

                for (int i = 0; i < 6 && session.IsRunning; i++)
                {
                    EditingDrawings.Run(session, EditingDrawings.Enter);
                }

                string said = "1 object of " + Path.GetFileName(path) + " could not be read (damaged 1).";
                Assert.Single(session.History, line => line == said);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void TheTypesNotReadYet_AreCountedAndNamed_WithTheDamagedOnes()
        {
            Assert.Equal(
                new[]
                {
                    "7 objects of this drawing could not be read (ASSOCACTION 2, MY CLASS 1, damaged 4). "
                        + "Saving the drawing over the file loses them.",
                },
                CadReadLoss.Sentences(
                    new[]
                    {
                        ("MY CLASS", NotRead),
                        ("LINE", "a broken object was left out: what it belongs to is lost."),
                        ("ASSOCACTION", NotRead),
                        ("ASSOCACTION", NotRead),
                    },
                    4
                )
            );
        }

        [Fact]
        public void TheDataStoreOfTheSolids_IsSaid()
        {
            Assert.Equal(
                new[]
                {
                    "The data of this drawing's 3D solids could not be read. Saving the drawing over the file loses it.",
                },
                CadReadLoss.Sentences(new[] { ("ACDSDATA", "the data store of the ACIS data was left out: broken") }, 0)
            );
        }

        [Fact]
        public void OfAnotherFileReadIntoTheDrawing_NothingIsSaidOfSavingOverIt()
        {
            string path = Path.Combine(Path.GetTempPath(), "read-loss-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                DamagedDwg.Write(path);
                CadCommandSession session = EditingDrawings.Session(EditingDrawings.Blank());

                EditingDrawings.Run(session, "-INSERT", path);

                Assert.Contains(
                    "1 object of " + Path.GetFileName(path) + " could not be read (damaged 1).",
                    session.History
                );
                EditingDrawings.Run(session, EditingDrawings.Esc);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ADocumentOfADamagedDwg_KeepsWhatItLost()
        {
            string path = Path.Combine(Path.GetTempPath(), "read-loss-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                DamagedDwg.Write(path);

                Assert.Equal(
                    new[]
                    {
                        "1 object of this drawing could not be read (damaged 1). Saving the drawing over the file loses it.",
                    },
                    CadDocument.Open(path).ReadLosses
                );
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
