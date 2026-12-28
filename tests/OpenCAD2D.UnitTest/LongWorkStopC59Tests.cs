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
    /// CHPROP, MATCHPROP, COPYCLIP, CUTCLIP, -WBLOCK and FIND's Replace All stopped by Esc leave the drawing as it was, to the
    /// byte, with no undo step and no file written.
    /// </summary>
    public sealed class LongWorkStopC59Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c59-" + Guid.NewGuid().ToString("N"));

        public LongWorkStopC59Tests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose() => Directory.Delete(_folder, true);

        private static DxfDatabase Texts()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "NOW" });

            for (int i = 0; i < 40; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, i * 3, 0),
                        TextString = "abc " + i,
                        Height = 1.0,
                        Layer = i == 0 ? "NOW" : "0",
                    }
                );
            }

            return database;
        }

        private static string[] All(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        // The drawing as a DXF writes it, but for the dates, the GUIDs and the next handle of its header.
        private string Written(CadDocument document)
        {
            string path = Path.Combine(_folder, "written.dxf");
            document.SaveCopy(path, null);
            string[] lines = File.ReadAllLines(path);
            var kept = new List<string>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (
                    lines[i].Trim() == "9"
                    && (
                        lines[i + 1].StartsWith("$TD", StringComparison.Ordinal)
                        || lines[i + 1] == "$HANDSEED"
                        || lines[i + 1] == "$VERSIONGUID"
                        || lines[i + 1] == "$FINGERPRINTGUID"
                    )
                )
                {
                    i += 2;
                    continue;
                }

                kept.Add(lines[i] + "|" + lines[i + 1]);
            }

            File.Delete(path);
            return string.Join("\n", kept);
        }

        // Runs the work on a fresh drawing, Esc pressed at the given ask (never for 0); how often it was asked.
        private int Run59(string name, CadDocument document, string file, int escapeAt)
        {
            CadCommandSession session = Session(document);
            int now = 0;
            int asked = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => ++asked == escapeAt;
            string[] all = All(document);

            if (name == "FIND")
            {
                using (session.Progress.Start("Finding", "objects", true).MakeCurrent())
                {
                    try
                    {
                        IReadOnlyList<CadFindResult> found = CadFind.Find(
                            document,
                            "abc",
                            null,
                            CadFindScope.EntireDrawing
                        );
                        CadFind.ReplaceAll(document, found, "abc", "xyz", null);
                    }
                    catch (OperationCanceledException)
                    {
                        // Stopped while finding: nothing was replaced.
                    }
                }

                return asked;
            }

            object[] inputs =
                name == "CHPROP" ? new object[] { "CHPROP", all, Enter, "LA", "NOW", Enter }
                : name == "MATCHPROP" ? new object[] { "MATCHPROP", new[] { all[0] }, all, Enter }
                : name == "WBLOCK" ? new object[] { "-WBLOCK", file, Enter, new GeoPoint2(0, 0), all, Enter }
                : new object[] { name, all, Enter };

            foreach (object input in inputs)
            {
                EditingDrawings.Run(session, input);

                // What is left over after a stop would start another command.
                if (escapeAt > 0 && asked >= escapeAt)
                {
                    break;
                }
            }

            return asked;
        }

        [Theory]
        [InlineData("CHPROP")]
        [InlineData("MATCHPROP")]
        [InlineData("COPYCLIP")]
        [InlineData("CUTCLIP")]
        [InlineData("WBLOCK")]
        [InlineData("FIND")]
        public void StoppedByEsc_TheDrawingIsAsBefore(string name)
        {
            string file = Path.Combine(_folder, "block.dwg");
            var counted = CadDocument.From(Texts(), "stop.dxf");
            string before = Written(counted);
            int all = Run59(name, counted, file, 0);
            Assert.True(all >= 2, name + " asked " + all + " times.");

            if (name != "COPYCLIP")
            {
                Assert.NotEqual(before, Written(counted));
            }

            // Early, in the middle and late: the last asks of CUTCLIP and -WBLOCK come before anything is erased or written.
            foreach (int moment in new[] { 1, all / 4, all / 2, all * 3 / 4 }.Where(m => m > 0).Distinct())
            {
                File.Delete(file);
                var document = CadDocument.From(Texts(), "stop.dxf");
                string untouched = Written(document);

                Run59(name, document, file, moment);

                Assert.Equal(untouched, Written(document));
                Assert.False(document.CanUndo, name + " left a step, stopped at " + moment);
                Assert.False(File.Exists(file), name + " wrote its file, stopped at " + moment);
            }
        }
    }
}
