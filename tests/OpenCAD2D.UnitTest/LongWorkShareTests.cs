using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AUDIT and RECOVER tell how far the library has got and are stopped inside its call: the meter shows a percent, and a
    /// stop at the first of them leaves the drawing as it was, or opens nothing.
    /// </summary>
    public sealed class LongWorkShareTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c30-" + Guid.NewGuid().ToString("N"));

        public LongWorkShareTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private static DxfDatabase Lines(int count)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)) { Layer = "0" }
                );
            }

            return database;
        }

        // A number that is not one, which AUDIT fixes, among 20,000 lines.
        private static DxfDatabase Damaged()
        {
            DxfDatabase database = Lines(20000);
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, -5, 0), new GeoPoint3(123.456, -5, 0)));
            return DxfDatabase.Parse(database.ToText().Replace("123.456", "NaN"));
        }

        // The percent of every change of the meter, and the meter stopped at the first one where asked.
        private static List<int> Watch(CadCommandSession session, bool stop)
        {
            var percents = new List<int>();
            session.Progress.Changed += (sender, e) =>
            {
                CadProgressMeter shown = session.Progress.Shown;

                if (shown != null && shown.Percent > 0)
                {
                    percents.Add(shown.Percent);

                    if (stop && shown.Percent < 90)
                    {
                        shown.Cancel();
                    }
                }
            };
            return percents;
        }

        [Theory]
        [InlineData("N")]
        [InlineData("Y")]
        public void AuditShowsItsPercent(string fix)
        {
            CadCommandSession session = Session(CadDocument.From(Damaged(), "a.dxf"));
            List<int> percents = Watch(session, stop: false);

            Run(session, "AUDIT", fix);

            Assert.Contains(percents, p => p > 0 && p < 50);
            Assert.Equal(percents.OrderBy(p => p), percents);
            Assert.Contains(session.History, l => l.StartsWith("Total errors found 1", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("N")]
        [InlineData("Y")]
        public void AuditStoppedInsideTheLibraryLeavesTheDrawingAsItWas(string fix)
        {
            CadDocument document = CadDocument.From(Damaged(), "a.dxf");
            CadCommandSession session = Session(document);
            string before = document.Database.ToText();
            List<int> percents = Watch(session, stop: true);

            Run(session, "AUDIT", fix);

            Assert.Single(percents.Distinct());
            Assert.Contains("*Cancel*", session.History);
            Assert.DoesNotContain("Auditing Header", session.History);
            Assert.Equal(before, document.Database.ToText());
            // As any command Esc ends, a step of no edits may be left.
            Assert.True(!document.CanUndo || document.NextUndo.Records.Count == 0);
            Assert.False(document.CanRedo);
        }

        // Esc asked of the keyboard, as a routine hears it: the meter is stopped from inside the library's call.
        [Fact]
        public void AuditHearsEscFromInsideTheLibrarysCall()
        {
            CadDocument document = CadDocument.From(Damaged(), "a.dxf");
            CadCommandSession session = Session(document);
            int now = 0;
            int at = -1;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () =>
            {
                if (at < 0 && session.Progress.Shown?.Percent > 0)
                {
                    at = session.Progress.Shown.Percent;
                    return true;
                }

                return false;
            };

            Run(session, "AUDIT", "Y");

            Assert.InRange(at, 1, 49);
            Assert.Contains("*Cancel*", session.History);
            Assert.True(!document.CanUndo || document.NextUndo.Records.Count == 0);
        }

        private string DamagedFile(string extension)
        {
            string path = Path.Combine(_folder, "damaged." + extension);

            if (extension == "dxf")
            {
                File.WriteAllText(path, Lines(20000).ToText().Replace("\nEOF", "\n"));
            }
            else
            {
                CadDocument.From(Lines(20000), "a.dxf").SaveAs(path);
                byte[] bytes = File.ReadAllBytes(path);

                // A stretch in the middle of the file overwritten: the strict reading fails and the salvage starts.
                for (int i = bytes.Length / 2; i < bytes.Length / 2 + 64; i++)
                {
                    bytes[i] ^= 0x5A;
                }

                File.WriteAllBytes(path, bytes);
            }

            return path;
        }

        [Theory]
        [InlineData("dxf", false)]
        [InlineData("dwg", false)]
        [InlineData("dxf", true)]
        [InlineData("dwg", true)]
        public void RecoverShowsItsPercentAndStoppedOpensNothing(string extension, bool stop)
        {
            string path = DamagedFile(extension);
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadDocument shown = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "RECOVER")
                {
                    shown = e.Document;
                    e.Handled = true;
                }
            };
            List<int> percents = Watch(session, stop);

            Run(session, "RECOVER", path);

            Assert.NotEmpty(percents);
            Assert.Equal(percents.OrderBy(p => p), percents);

            if (stop)
            {
                Assert.Single(percents.Distinct());
                Assert.Null(shown);
                Assert.Contains("*Cancel*", session.History);
            }
            else
            {
                Assert.NotNull(shown);
                Assert.Contains(percents, p => p < 90);
            }
        }
    }
}
