using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An associative array pasted into another drawing stays one: its INSERT moved as MOVE moves it, a path array pasted
    /// with its path written again on the pasted path, and UNDO and REDO give the drawing's text back.
    /// </summary>
    public class ArrayCopiedAcrossTests
    {
        private static CadDocument Blank27() => CadDocument.From(new DxfDatabase("AC1027"), "target.dxf");

        /// <summary>A line from (0, 0) to (10, 0) arrayed in 3 rows by 4 columns.</summary>
        private static CadDocument Rectangular()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(db, "source.dxf");
            Run(Session(document), "ARRAYRECT", new[] { line.Handle }, Enter, Enter);
            Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            return document;
        }

        /// <summary>A line from (0, 0) to (10, 0) arrayed along a path from (0, 0) to (200, 0).</summary>
        private static CadDocument OnPath()
        {
            var db = new DxfDatabase("AC1027");
            var item = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(200, 0, 0));
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "source.dxf");
            Run(Session(document), "ARRAYPATH", new[] { item.Handle }, Enter, P(20, 0), "I", "30", Enter, Enter);
            Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            return document;
        }

        private static CadCommandSession Copied(CadDocument source, CadDocument target)
        {
            var clipboard = new CadMemoryClipboard();
            CadCommandSession from = Session(source);
            from.Clipboard = clipboard;
            string[] all = source.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            Run(from, "COPYBASE", P(0, 0), all, Enter);
            CadCommandSession to = Session(target);
            to.Clipboard = clipboard;
            return to;
        }

        private static DxfBlockReference Array(CadDocument document) =>
            Assert.Single(All<DxfBlockReference>(document.ModelSpace));

        /// <summary>The start points of the items as they are drawn, sorted.</summary>
        private static List<string> Drawn(DxfBlockReference insert)
        {
            var points = new List<string>();

            foreach (DxfBlockReference item in insert.BlockTableRecord.OfType<DxfBlockReference>())
            {
                GeoTransform3 move = insert.BlockTransform * item.BlockTransform;

                foreach (DxfLine line in item.BlockTableRecord.OfType<DxfLine>())
                {
                    GeoPoint3 p = move.Transform(line.StartPoint);
                    points.Add(Math.Round(p.X, 6) + "," + Math.Round(p.Y, 6));
                }
            }

            points.Sort(StringComparer.Ordinal);
            return points;
        }

        private static List<string> Moved(List<string> points, double x, double y) =>
            points
                .Select(p => p.Split(','))
                .Select(p => (double.Parse(p[0]) + x).ToString() + "," + (double.Parse(p[1]) + y).ToString())
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void APastedRectangularArray_KeepsItsNewPlaceInTheBodyAsMoveDoes()
        {
            CadDocument source = Rectangular();
            CadDocument target = Blank27();
            List<string> before = Drawn(Array(source));

            Run(Copied(source, target), "PASTECLIP", P(1000, 500));

            DxfBlockReference pasted = Array(target);
            CadArrays.Record record = CadArrays.Find(target.Database, pasted);
            Assert.NotNull(record);
            Assert.True(
                CadArrays
                    .StoredTransform(record)
                    .Transform(GeoPoint3.Origin)
                    .IsEqualTo(pasted.BlockTransform.Transform(GeoPoint3.Origin), Tolerance.Default)
            );
            Assert.Equal(Moved(before, 1000, 500), Drawn(pasted));
        }

        [Fact]
        public void APathArrayPastedWithItsPath_IsWrittenOnThePastedPath()
        {
            CadDocument source = OnPath();
            CadDocument target = Blank27();
            DxfBlockReference original = Array(source);
            List<string> before = Drawn(original);
            GeoPoint3 origin = original.BlockTransform.Transform(GeoPoint3.Origin);

            Run(Copied(source, target), "PASTECLIP", P(0, 500));

            DxfBlockReference pasted = Array(target);
            CadArrays.Record record = CadArrays.Find(target.Database, pasted);
            Assert.NotNull(record);
            Assert.Equal(Assert.Single(All<DxfLine>(target.ModelSpace)).Handle, record.PathHandle);
            Assert.True(pasted.BlockTransform.Transform(GeoPoint3.Origin).IsEqualTo(origin, Tolerance.Default));
            Assert.Equal(Moved(before, 0, 500), Drawn(pasted));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APasteUndoneAndRedone_GivesTheTextBack(bool path)
        {
            CadDocument source = path ? OnPath() : Rectangular();
            CadDocument target = Blank27();
            CadCommandSession session = Copied(source, target);
            string before = target.Database.ToText();

            Run(session, "PASTECLIP", P(1000, 500));
            string pasted = target.Database.ToText();

            Assert.True(target.Undo());
            Assert.Equal(before, target.Database.ToText());
            Assert.True(target.Redo());
            Assert.Equal(pasted, target.Database.ToText());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnArrayWrittenByWblock_IsMovedByTheBasePointAsMoveDoes(bool path)
        {
            CadDocument source = path ? OnPath() : Rectangular();
            DxfBlockReference original = Array(source);
            List<string> before = Drawn(original);
            GeoPoint3 origin = original.BlockTransform.Transform(GeoPoint3.Origin);
            string[] all = source.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            string file = Path.Combine(Path.GetTempPath(), "wblock-array-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                Run(Session(source), "-WBLOCK", file, Enter, P(0, -500), all, Enter);

                var written = CadDocument.From(DxfDatabase.Open(file), "written.dxf");
                DxfBlockReference array = Array(written);
                CadArrays.Record record = CadArrays.Find(written.Database, array);
                Assert.NotNull(record);
                GeoPoint3 kept = CadArrays.StoredTransform(record).Transform(GeoPoint3.Origin);
                GeoPoint3 now = array.BlockTransform.Transform(GeoPoint3.Origin);
                Assert.True(kept.IsEqualTo(now, Tolerance.Default));
                Assert.Equal(path, record.PathHandle != null);
                // A path array's INSERT stands where the original's did, its items written on the moved path.
                Assert.Equal(path, now.IsEqualTo(origin, Tolerance.Default));
                Assert.Equal(Moved(before, 0, 500), Drawn(array));
            }
            finally
            {
                File.Delete(file);
            }
        }

        // Makes the drawing keep an array's dependency unread, as one read from a DWG with associative surfaces does.
        private static void KeepDependenciesUnread(CadDocument document)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object file = typeof(DxfDatabase).GetProperty("File", Any).GetValue(document.Database);
            Type type = typeof(DxfDatabase).Assembly.GetType("GeometryHelper.Dwg.DwgRawObject");
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));

            foreach (string reactor in Array(document).GetPersistentReactorIds())
            {
                object raw = Activator.CreateInstance(type, true);
                type.GetField("Name", Any).SetValue(raw, "ACDBASSOCDEPENDENCY");
                type.GetField("Handle", Any).SetValue(raw, Convert.ToUInt64(reactor, 16));
                list.Add(raw);
            }

            file.GetType().GetProperty("RawObjects", Any).SetValue(file, list);
        }

        private const string Plain =
            "Associative arrays copied as plain blocks, beside associative records of a DWG that are not read: 1.";

        [Fact]
        public void CopyClip_SaysWhichArraysCameAsPlainBlocks()
        {
            CadDocument source = Rectangular();
            KeepDependenciesUnread(source);
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(source);
            session.Clipboard = clipboard;

            Run(session, "COPYCLIP", new[] { Array(source).Handle }, Enter);

            Assert.Single(session.History, line => line == Plain);
        }

        [Fact]
        public void Wblock_SaysWhichArraysCameAsPlainBlocks()
        {
            CadDocument source = Rectangular();
            KeepDependenciesUnread(source);
            CadCommandSession session = Session(source);
            string file = Path.Combine(Path.GetTempPath(), "wblock-array-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                Run(session, "-WBLOCK", file, Enter, P(0, 0), new[] { Array(source).Handle }, Enter);
                Assert.Single(session.History, line => line == Plain);
            }
            finally
            {
                File.Delete(file);
            }
        }

        private static int Records(DxfDatabase database, string type)
        {
            string[] lines = database.ToText().Replace("\r", string.Empty).Split('\n');
            int count = 0;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "0" && lines[i + 1] == type)
                {
                    count++;
                }
            }

            return count;
        }

        private static CadArrays.Record InBlock(CadDocument document, string block) =>
            CadArrays.Find(
                document.Database,
                Assert.Single(document.Database.BlockTable[block].OfType<DxfBlockReference>(), i => !i.IsErased)
            );

        [Theory]
        [InlineData("Save")]
        [InlineData("Discard")]
        public void RefEditOfABlockHoldingAnArray_KeepsItOneArrayOnItsPath(string close)
        {
            CadDocument target = Blank27();
            Run(Copied(OnPath(), target), "PASTEBLOCK", P(100, 100));
            string block = Array(target).Name;
            string before = InBlock(target, block).PathHandle;

            Run(Session(target), "-REFEDIT", P(105, 100), "O", "A", "REFCLOSE", close);

            Assert.Null(target.RefEdit);
            Assert.Equal(1, Records(target.Database, "ACDBASSOCACTION"));
            Assert.Equal(4, Records(target.Database, "ACDBASSOCDEPENDENCY"));
            CadArrays.Record record = InBlock(target, block);
            Assert.NotNull(record);
            DxfLine path = Assert.Single(target.Database.BlockTable[block].OfType<DxfLine>(), l => !l.IsErased);
            Assert.Equal(path.Handle, record.PathHandle);
            Assert.Equal(close == "Save", path.Handle != before);
            Assert.Single(path.GetPersistentReactorIds());
        }

        [Theory]
        [InlineData("Save")]
        [InlineData("Discard")]
        public void RefEditOfAReferenceHoldingAnArray_LeavesNoSecondActionBehind(string close)
        {
            string folder = Path.Combine(Path.GetTempPath(), "refarray-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string site = Path.Combine(folder, "site.dxf");
                File.WriteAllText(site, OnPath().Database.ToText());
                var database = new DxfDatabase("AC1027");
                var insert = new DxfBlockReference(new GeoPoint3(0, 500, 0), database.AttachXref("site.dxf", "SITE"));
                database.ModelSpace.AppendEntity(insert);
                CadDocument host = CadDocument.From(database, Path.Combine(folder, "host.dxf"), true);
                string[] handles = { insert.Handle };
                Assert.True(host.OpenRefEdit(handles, null).Succeeded);

                // The copies stand where the reference draws them, tied to each other.
                DxfBlockReference copy = Assert.Single(All<DxfBlockReference>(host.ModelSpace), i =>
                    i.Handle != insert.Handle
                );
                CadArrays.Record copied = CadArrays.Find(host.Database, copy);
                Assert.NotNull(copied);
                Assert.True(
                    copy.BlockTransform.Transform(GeoPoint3.Origin).IsEqualTo(GeoPoint3.Origin, Tolerance.Default)
                );

                Run(Session(host), "REFCLOSE", close);

                Assert.Equal(0, Records(host.Database, "ACDBASSOCACTION"));
                DxfDatabase written = DxfDatabase.Open(site);
                Assert.Equal(1, Records(written, "ACDBASSOCACTION"));
                var reread = CadDocument.From(written, "site.dxf");
                CadArrays.Record record = CadArrays.Find(reread.Database, Array(reread));
                Assert.NotNull(record);
                Assert.Equal(Assert.Single(All<DxfLine>(reread.ModelSpace)).Handle, record.PathHandle);
                Assert.Equal(Drawn(Array(OnPath())), Drawn(Array(reread)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static (DxfBlockReference Insert, CadArrays.Record Record) Copy(CadDocument document, string original)
        {
            DxfBlockReference copy = Assert.Single(All<DxfBlockReference>(document.ModelSpace), i =>
                i.Handle != original
            );
            CadArrays.Record record = CadArrays.Find(document.Database, copy);
            Assert.NotNull(record);
            return (copy, record);
        }

        public static TheoryData<string> Copying() => new TheoryData<string> { "COPY", "ROTATE", "MIRROR", "-ARRAY" };

        // AutoCAD 2021, measured: each of these ties the new array to the copy of the path; ROTATE with Copy and COPY
        // write its items again on that path, its INSERT where the original's stands.
        [Theory]
        [MemberData(nameof(Copying))]
        public void APathArrayCopiedWithItsPath_IsTiedToTheCopyOfThePath(string command)
        {
            CadDocument document = OnPath();
            DxfBlockReference original = Array(document);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            string[] both = { original.Handle, line };
            List<string> before = Drawn(original);
            string handle = original.Handle;

            switch (command)
            {
                case "COPY":
                    Run(Session(document), "COPY", both, Enter, P(0, 0), P(0, 300), Enter);
                    break;
                case "ROTATE":
                    Run(Session(document), "ROTATE", both, Enter, P(0, 0), "C", "90");
                    break;
                case "MIRROR":
                    Run(Session(document), "MIRROR", both, Enter, P(0, -100), P(100, -100), Enter);
                    break;
                default:
                    Run(Session(document), "-ARRAY", both, Enter, "R", "2", "1", "300");
                    break;
            }

            (DxfBlockReference copy, CadArrays.Record record) = Copy(document, handle);
            DxfLine path = Assert.Single(All<DxfLine>(document.ModelSpace), l => l.Handle != line);
            Assert.Equal(path.Handle, record.PathHandle);
            Assert.Single(path.GetPersistentReactorIds());
            Assert.Equal(line, CadArrays.Find(document.Database, document.FindEntity(handle)).PathHandle);

            if (command != "MIRROR")
            {
                Assert.True(
                    copy.BlockTransform.Transform(GeoPoint3.Origin).IsEqualTo(GeoPoint3.Origin, Tolerance.Default)
                );
            }

            List<string> want =
                command == "ROTATE"
                    ? before
                        .Select(p => p.Split(','))
                        .Select(p => (0 - Number(p[1])).ToString() + "," + Number(p[0]))
                        .OrderBy(p => p, StringComparer.Ordinal)
                        .ToList()
                : command == "MIRROR"
                    ? before
                        .Select(p => p.Split(','))
                        .Select(p => Number(p[0]) + "," + (-200 - Number(p[1])))
                        .OrderBy(p => p, StringComparer.Ordinal)
                        .ToList()
                : Moved(before, 0, 300);
            Assert.Equal(want, Drawn(copy));
        }

        private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

        [Fact]
        public void APathArrayCopiedAlone_KeepsNoPath()
        {
            CadDocument document = OnPath();
            string handle = Array(document).Handle;

            Run(Session(document), "COPY", new[] { handle }, Enter, P(0, 0), P(0, 300), Enter);

            Assert.Null(Copy(document, handle).Record.PathHandle);
        }

        [Fact]
        public void APastedPathArray_TakesArrayEditAsTheOriginalDoes()
        {
            CadDocument target = Blank27();
            Run(Copied(OnPath(), target), "PASTECLIP", P(0, 500));
            DxfBlockReference pasted = Array(target);

            CadEditResult edited = CadArrays.Edit(target, pasted.Handle, a => a.Rows = 3, false);

            Assert.True(edited.Succeeded);
            Assert.Equal(
                3 * Array(OnPath()).BlockTableRecord.Count(),
                Array(target).BlockTableRecord.Count(e => !e.IsErased)
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AFileInsertedOrAReferenceBound_BringsItsArray_AndUndoGivesTheTextBack(bool bound)
        {
            string folder = Path.Combine(Path.GetTempPath(), "insarray-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string site = Path.Combine(folder, "site.dxf");
                File.WriteAllText(site, OnPath().Database.ToText());
                var database = new DxfDatabase("AC1027");

                if (bound)
                {
                    var insert = new DxfBlockReference(GeoPoint3.Origin, database.AttachXref("site.dxf", "SITE"));
                    database.ModelSpace.AppendEntity(insert);
                }

                CadDocument host = CadDocument.From(database, Path.Combine(folder, "host.dxf"), true);
                // AutoCAD 2021 makes the records of a reference's styles as it opens: here they are made when first looked for.
                host.EnsureReferenceStyles();
                string before = host.Database.ToText();

                if (bound)
                {
                    Run(Session(host), "-XREF", "B", "SITE");
                }
                else
                {
                    Run(Session(host), "-INSERT", site, P(0, 0), Enter, Enter, Enter);
                }

                DxfBlockTableRecord block = Array(host).BlockTableRecord;
                DxfBlockReference inside = Assert.Single(block.OfType<DxfBlockReference>(), i => !i.IsErased);
                Assert.NotNull(CadArrays.Find(host.Database, inside));
                string after = host.Database.ToText();

                Assert.True(host.Undo());
                Assert.Equal(before, host.Database.ToText());
                Assert.True(host.Redo());
                Assert.Equal(after, host.Database.ToText());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void PasteBlock_KeepsTheArrayInTheBlock()
        {
            CadDocument source = OnPath();
            CadDocument target = Blank27();

            Run(Copied(source, target), "PASTEBLOCK", P(100, 100));

            DxfBlockReference block = Array(target);
            DxfBlockReference inside = Assert.Single(block.BlockTableRecord.OfType<DxfBlockReference>());
            Assert.NotNull(CadArrays.Find(target.Database, inside));
        }
    }
}
