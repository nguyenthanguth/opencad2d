using System;
using System.IO;
using System.Threading;
using GeometryHelper;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the command line is told of the objects of a file that could not be read.</summary>
    public sealed class ReadLossTests
    {
        [Fact]
        public void TheTypesNotReadYet_AreCountedAndNamed_WithTheDamagedOnes()
        {
            using (var loss = new CadReadLoss())
            {
                GeometryHelperLog.Debug("DwgReader: types that are not read yet were left out: ASSOCACTION 2 PROXY 1");
                GeometryHelperLog.Warn("DwgReader: 4 broken objects were left out; the first is object 1F");
                GeometryHelperLog.Warn("DwgReader: the DWG file has no VPORT table; continuing without it.");

                Assert.Equal(
                    new[]
                    {
                        "7 objects of this drawing could not be read (ASSOCACTION 2, PROXY 1, damaged 4). "
                            + "Saving the drawing over the file loses them.",
                    },
                    loss.Sentences()
                );
            }
        }

        [Fact]
        public void ATypeWhoseNameHasASpace_IsCountedAndNamed()
        {
            using (var loss = new CadReadLoss())
            {
                GeometryHelperLog.Debug("DwgReader: types that are not read yet were left out: MY CLASS 3 PROXY 2");

                Assert.Equal(
                    new[]
                    {
                        "5 objects of this drawing could not be read (MY CLASS 3, PROXY 2). "
                            + "Saving the drawing over the file loses them.",
                    },
                    loss.Sentences()
                );
            }
        }

        [Fact]
        public void ALossTheReaderWordsAnotherWay_IsGivenAsItIsWorded()
        {
            using (var loss = new CadReadLoss())
            {
                GeometryHelperLog.Warn("DwgReader: the thumbnail was left out: broken");
                GeometryHelperLog.Warn("DwgReader: the file of shapes a.shx could not be read: denied");

                Assert.Equal(
                    new[] { "the thumbnail was left out: broken. Saving the drawing over the file loses it." },
                    loss.Sentences()
                );
            }
        }

        [Fact]
        public void TheDataStoreOfTheSolids_IsSaid()
        {
            using (var loss = new CadReadLoss())
            {
                GeometryHelperLog.Warn("DwgReader: the data store of the ACIS data was left out: broken");

                Assert.Equal(
                    new[]
                    {
                        "The data of this drawing's 3D solids could not be read. "
                            + "Saving the drawing over the file loses it.",
                    },
                    loss.Sentences()
                );
            }
        }

        [Fact]
        public void WhatAnotherThreadReads_IsNotHeard()
        {
            using (var loss = new CadReadLoss())
            {
                var other = new Thread(() =>
                    GeometryHelperLog.Warn("DwgReader: 4 broken objects were left out; the first is object 1F")
                );
                other.Start();
                other.Join();

                Assert.Empty(loss.Sentences());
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
