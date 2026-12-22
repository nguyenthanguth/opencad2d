using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Two transmittals into one folder at once are kept apart.</summary>
    public sealed class EtransmitTwoRunsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "etransmit-two-" + Guid.NewGuid().ToString("N")
        );

        public void Dispose() => Directory.Delete(_folder, true);

        private CadTransmittal Transmittal(string name)
        {
            string path = Path.Combine(_folder, name, name + ".dwg");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            CadDocument.From(CadTemplate.CreateMetric(), path).SaveAs(path);
            return CadTransmittal.ForDrawing(
                CadDocument.Open(path),
                new CadTransmittalSetup { PackageType = CadTransmittalPackageType.Folder },
                _folder
            );
        }

        private sealed class Told : IProgress<double>
        {
            public Action Once;

            public void Report(double value)
            {
                // Past the first half the copies are made and the folder is being written.
                Action run = value > 0.5 ? Once : null;
                Once = run == null ? Once : null;
                run?.Invoke();
            }
        }

        [Fact]
        public void AFileOfTheUsersNamedAsTheFolderWithDotLock_IsLeftAsItIs()
        {
            CadTransmittal transmittal = Transmittal("first");
            string mine = Path.Combine(_folder, "package.lock");
            File.WriteAllText(mine, "the user's own");

            transmittal.Write(transmittal.Gather(null), Path.Combine(_folder, "package"));

            Assert.Equal("the user's own", File.ReadAllText(mine));
        }

        [Fact]
        public void AFolderThatCannotBeHeldForAnotherReason_IsNotSaidToBeBeingWritten()
        {
            CadTransmittal transmittal = Transmittal("first");
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);

            // A name the lock's file makes longer than a file's name can be.
            Exception refused = Record.Exception(() =>
                transmittal.Write(files, Path.Combine(_folder, new string('n', 252)))
            );

            Assert.NotNull(refused);
            Assert.DoesNotContain("Another transmittal", refused.Message);
        }

        [Fact]
        public void ASecondRunIntoTheFolderOfOneStillWriting_IsRefused_AndPutsNothingThere()
        {
            CadTransmittal first = Transmittal("first");
            CadTransmittal second = Transmittal("second");
            IReadOnlyList<CadTransmittalFile> firstFiles = first.Gather(null);
            IReadOnlyList<CadTransmittalFile> secondFiles = second.Gather(null);
            string into = Path.Combine(_folder, "package");
            Exception refused = null;
            var progress = new Told { Once = () => refused = Record.Exception(() => second.Write(secondFiles, into)) };

            first.Write(firstFiles, into, progress, default);

            Assert.IsAssignableFrom<IOException>(refused);
            Assert.Contains("Another transmittal is being written into", refused.Message);
            Assert.True(File.Exists(Path.Combine(into, "first.dwg")));
            Assert.False(File.Exists(Path.Combine(into, "second.dwg")));

            // Once the first has ended the folder is free, and nothing of the lock stays.
            second.Write(secondFiles, into);
            Assert.True(File.Exists(Path.Combine(into, "second.dwg")));
            Assert.Empty(Directory.GetFiles(_folder, "*.~lock"));
        }
    }
}
