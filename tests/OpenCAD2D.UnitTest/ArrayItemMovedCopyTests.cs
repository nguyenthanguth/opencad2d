using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// COPY within a drawing of an array with an item moved by itself (flag bit 2 of the item, the matrix it stands off its
    /// place by after it), which AutoCAD 2021 keeps: the copy is an array with the item where it was moved to.
    /// </summary>
    public class ArrayItemMovedCopyTests
    {
        // A circle arrayed 3 by 4, 6 apart, the second item of the first row moved 2 up, as AutoCAD 2021 writes and reads it.
        private static CadDocument Moved(string folder)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "2");
            Run(session, "ARRAYRECT", new[] { All<DxfCircle>(document.ModelSpace).Single().Handle }, Enter, "eXit");
            string path = Path.Combine(folder, "moved.dxf");
            document.SaveAs(path, "AC1032", null);

            var lines = File.ReadAllLines(path).ToList();
            var insert = (DxfBlockReference)All<DxfBlockReference>(document.ModelSpace).Single();
            DxfBlockReference item = insert
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Single(r => Math.Abs(r.Position.X - 6) < 1e-6 && Math.Abs(r.Position.Y) < 1e-6);

            int owner = Find(lines, "330", item.Handle, "100", "AcDbAssocArrayItem");
            Assert.Equal("8", lines[owner - 7].Trim());
            lines[owner - 7] = "10";
            var own = new List<string>();

            foreach (int value in new[] { 1, 0, 0, 0, 0, 1, 0, 2, 0, 0, 1, 0, 0, 0, 0, 1 })
            {
                own.Add(" 40");
                own.Add(value + ".0");
            }

            lines.InsertRange(owner, own);
            int drawn = Find(lines, "0", "INSERT", "5", item.Handle);
            int y = Find(lines, "20", "0", drawn);
            lines[y + 1] = "2.0";
            File.WriteAllLines(path, lines);
            return CadDocument.Open(path);
        }

        private static int Find(List<string> lines, string code, string value, int from = 0) =>
            Find(lines, new[] { code, value }, from);

        private static int Find(List<string> lines, string a, string b, string c, string d) =>
            Find(lines, new[] { a, b, c, d }, 0);

        private static int Find(List<string> lines, string[] wanted, int from)
        {
            for (int i = from; i + wanted.Length <= lines.Count; i++)
            {
                if (wanted.Select((w, k) => lines[i + k].Trim() == w).All(same => same))
                {
                    return i;
                }
            }

            throw new InvalidOperationException("Not found: " + string.Join(" ", wanted));
        }

        [Fact]
        public void Copy_OfAnArrayWithAnItemMovedByItself_IsAnArrayWithTheItemMoved()
        {
            string folder = Directory
                .CreateDirectory(Path.Combine(Path.GetTempPath(), "moved-" + Guid.NewGuid().ToString("N")))
                .FullName;

            try
            {
                CadDocument document = Moved(folder);
                CadCommandSession session = Session(document);
                string array = All<DxfBlockReference>(document.ModelSpace).Single().Handle;

                Run(session, "COPY", new[] { array }, Enter, P(0, 0), P(0, 100), Enter);

                DxfBlockReference copy = All<DxfBlockReference>(document.ModelSpace).Single(r => r.Handle != array);
                Assert.NotEmpty(copy.GetPersistentReactorIds());
                Assert.Contains(copy.BlockTableRecord.OfType<DxfBlockReference>(), r =>
                    Math.Abs(r.Position.X - 6) < 1e-6 && Math.Abs(r.Position.Y - 2) < 1e-6
                );
                string saved = Path.Combine(folder, "copied.dxf");
                document.SaveAs(saved, "AC1032", null);
                var lines = File.ReadAllLines(saved).Select(l => l.Trim()).ToList();
                int moved = Enumerable
                    .Range(0, lines.Count - 8)
                    .Count(i => lines[i] == "AcDbAssocArrayItem" && lines[i + 2] == "0" && lines[i + 10] == "10");
                Assert.Equal(2, moved);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
