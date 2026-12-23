using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing that keeps an entity of its DWG the library does not read, of the class GBSURFACE, on the layer S in the block
    /// PART beside a line, and an INSERT of PART in model space. The entity is not among the block's: the commands that replace
    /// the block, erase its layer or copy it to another drawing must not leave it behind unsaid.
    /// </summary>
    public class KeptEntitiesTests
    {
        private const string Name = "GBSURFACE";

        [Fact]
        public void ADxfSavedWithNoVersionChosen_SaysWhatIsLeftOut()
        {
            CadDocument document = Drawing(out _);

            using (var files = new Files())
            {
                document.SaveAs(files.Path("saved.dxf"), null);

                Assert.Contains(document.LeftOutOfDxf, s => s.Contains(Name + " 1"));
            }
        }

        [Fact]
        public void ABlockDefinedAgain_DropsIt_AndUndoAndRedoFollow()
        {
            CadDocument document = Drawing(out DxfLine other);
            CadCommandSession session = Session(document);

            Run(session, "-BLOCK", "PART", "Yes", P(0, 0), new[] { other.Handle }, Enter);
            Assert.Equal(0, Kept(document));
            Assert.False(SaysLeftOut(document));

            Run(session, "U");
            Assert.Equal(1, Kept(document));
            Assert.True(SaysLeftOut(document));

            Run(session, "REDO");
            Assert.Equal(0, Kept(document));
            Assert.False(SaysLeftOut(document));

            Run(session, "U");
            Assert.Equal(1, Kept(document));
            Assert.True(SaysLeftOut(document));
        }

        [Fact]
        public void ABlockDefinedAgainByEntmake_DropsIt()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);

            Run(
                session,
                "(progn (entmake '((0 . \"BLOCK\") (2 . \"PART\") (10 0 0 0) (70 . 0)))"
                    + " (entmake '((0 . \"LINE\") (10 0 0 0) (11 1 1 0))) (entmake '((0 . \"ENDBLK\"))))"
            );

            Assert.True(Kept(document) == 0, string.Join("\n", session.History));
            Assert.False(SaysLeftOut(document));
        }

        [Fact]
        public void ABlockDefinedAgainFromAFile_DropsIt()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);

            using (var files = new Files())
            {
                var other = new DxfDatabase("AC1032");
                other.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0)));
                other.Save(files.Path("other.dxf"));

                Run(session, "-INSERT", "PART=" + files.Path("other.dxf"), "Yes", Esc);

                Assert.True(Kept(document) == 0, string.Join("\n", session.History));
            }
        }

        [Fact]
        public void TheReferenceCopiedToTheClipboard_SaysWhatIsNotCopied()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);
            session.Clipboard = new CadMemoryClipboard();
            string insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "COPYCLIP", new[] { insert }, Enter);

            Assert.Contains(session.History, line => line.Contains("not copied: " + Name + " 1"));
        }

        [Fact]
        public void TheLayerDeletedTakesIt_AndUndoBringsItBack()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);

            Run(session, "-LAYDEL", "Name", "S", Enter, "Yes");

            Assert.False(document.Database.LayerTable.Has("S"), string.Join("\n", session.History));
            Assert.Equal(0, Kept(document));

            Run(session, "U");

            Assert.True(document.Database.LayerTable.Has("S"));
            Assert.Equal(1, Kept(document));
        }

        [Fact]
        public void TheLayerMergedMovesIt()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);

            Run(session, "-LAYMRG", "Name", "S", Enter, "Name", "0", "Yes");

            Assert.False(document.Database.LayerTable.Has("S"), string.Join("\n", session.History));
            Assert.Equal(1, Kept(document));
        }

        [Fact]
        public void TheApplicationItsExtendedDataNames_IsNotPurged()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);

            Run(session, "-PURGE", "Regapps", "*", "No");

            Assert.True(AppHandle(document.Database, "OWNAPP") != null, string.Join("\n", session.History));
            Assert.True(AppHandle(document.Database, "SPAREAPP") == null, string.Join("\n", session.History));
        }

        [Fact]
        public void AnInsertOfTheBlock_IsNotExploded_AndItSaysWhy()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);
            string insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "EXPLODE", new[] { insert }, Enter);

            Assert.Single(document.Database.ModelSpace.OfType<DxfBlockReference>());
            Assert.Contains(session.History, line =>
                line.Contains("1 object of the block \"PART\" cannot be exploded")
            );
        }

        [Fact]
        public void TheBlockCopiedToAnotherDrawing_SaysWhatIsNotCopied()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);

            using (var files = new Files())
            {
                Run(session, "-WBLOCK", files.Path("part.dxf"), "PART");

                Assert.Contains(session.History, line => line.Contains("not copied: " + Name + " 1"));
            }
        }

        [Fact]
        public void TheWholeDrawingWrittenAsADxf_SaysWhatIsLeftOut()
        {
            CadDocument document = Drawing(out _);
            CadCommandSession session = Session(document);

            using (var files = new Files())
            {
                Run(session, "-WBLOCK", files.Path("all.dxf"), "*");

                Assert.Contains(session.History, line => line.Contains("left out of the DXF: " + Name + " 1"));
            }
        }

        [Fact]
        public void ADwgCopyOfTheDrawing_HoldsItStill()
        {
            CadDocument document = Drawing(out _);

            using (var files = new Files())
            {
                IReadOnlyList<string> left = CadCopyWriter.Write(document, files.Path("copy.dwg"), "dwg", null);

                Assert.DoesNotContain(left, s => s.Contains(Name));
                Assert.Equal(1, Kept(CadDocument.Open(files.Path("copy.dwg"))));
            }
        }

        [Fact]
        public void TheSheetOfPaperSpaceDeleted_LeavesTheNextSheetItsOwn()
        {
            CadDocument document = Drawing(out _);
            DxfDatabase database = document.Database;
            CadCommandSession session = Session(document);

            if (!database.BlockTable.Has("*Paper_Space0"))
            {
                Run(session, "-LAYOUT", "New", "Two");
            }

            Keep(database, 0xFFF1, database.BlockTable["*Paper_Space"]);
            Keep(database, 0xFFF2, database.BlockTable["*Paper_Space0"]);
            string first = database.Layouts.Single(l => l.BlockTableRecord.Name == "*Paper_Space").LayoutName;

            // Opened as it now stands, so that the step undone to holds what was put in.
            document = CadDocument.From(database, "kept.dxf");
            database = document.Database;
            session = Session(document);

            Run(session, "-LAYOUT", "Delete", first);

            Assert.Equal(new[] { 0xFFF0UL, 0xFFF2UL }, KeptHandles(database));
            Assert.Equal(1, Kept(document, "*Paper_Space"));

            Run(session, "U");

            Assert.Equal(new[] { 0xFFF0UL, 0xFFF1UL, 0xFFF2UL }, KeptHandles(document.Database));
            Assert.Equal(1, Kept(document, "*Paper_Space"));
            Assert.Equal(1, Kept(document, "*Paper_Space0"));
        }

        [Fact]
        public void ASheetCopied_SaysWhatIsNotCopied()
        {
            CadDocument document = Drawing(out _);
            DxfDatabase database = document.Database;
            Keep(database, 0xFFF1, database.BlockTable["*Paper_Space"]);
            string first = database.Layouts.Single(l => l.BlockTableRecord.Name == "*Paper_Space").LayoutName;
            CadCommandSession session = Session(document);

            Run(session, "-LAYOUT", "Copy", first, "Copied");

            Assert.True(
                session.History.Any(line => line.Contains("not copied: " + Name + " 1")),
                string.Join("\n", session.History)
            );
        }

        [Fact]
        public void ALayerOnlyNamedByIt_IsDeleted_ButNotPurged()
        {
            CadDocument document = Drawing(out _);
            DxfDatabase database = document.Database;
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "T" });
            object raw = Raws(database)[0];
            var data = (IList)raw.GetType().GetField("ExtendedData").GetValue(raw);
            byte[] values = new byte[9];
            values[0] = 3;
            Array.Copy(
                Enumerable.Reverse(BitConverter.GetBytes(Hex(database.LayerTable["T"].Handle))).ToArray(),
                0,
                values,
                1,
                8
            );
            data.Add(new KeyValuePair<ulong, byte[]>(Hex(AppHandle(database, "OWNAPP")), values));
            CadCommandSession session = Session(document);

            Run(session, "-PURGE", "Layers", "*", "No");
            Assert.True(document.Database.LayerTable.Has("T"), string.Join("\n", session.History));

            Run(session, "-LAYDEL", "Name", "T", Enter, "Yes");

            Assert.False(document.Database.LayerTable.Has("T"), string.Join("\n", session.History));
            Assert.Equal(1, Kept(document));
        }

        [Fact]
        public void ADwgCopyOfTheDrawing_HoldsAnObjectNotReadThatADictionaryNames()
        {
            CadDocument document = Drawing(out _);
            document.Database.GroupDictionary.SetAt("G", new DxfGroup());
            string text = document.Database.ToText().Replace("\r\n", "\n");

            // An object not read, as a DWG read one has it: of the named object dictionary, under the name GB.
            string at = "\nACAD_GROUP\n350\n";
            Assert.Contains(at, text);
            int entry = text.LastIndexOf("\n  3\nACAD_GROUP\n", StringComparison.Ordinal);
            entry = entry >= 0 ? entry : text.LastIndexOf("\n3\nACAD_GROUP\n", StringComparison.Ordinal);
            Assert.True(entry >= 0, "The dictionary of the named objects is wanted.");
            text = text.Insert(entry, "\n  3\nGB\n350\nFFF1");
            string thingClass =
                "\n0\nCLASS\n1\nGBOBJECT\n2\nGbObject\n3\nObjectDBX Classes\n90\n0\n91\n1\n280\n0\n281\n0";
            DxfDatabase back = DxfDatabase.Parse(
                text.Insert(text.IndexOf("\nCLASSES\n", StringComparison.Ordinal) + 8, thingClass)
            );
            var raws = (IList)Activator.CreateInstance(Raws(document.Database).GetType());
            object kept = Raws(document.Database)[0];
            raws.Add(kept);
            object thing = kept.GetType()
                .GetMethod("OwnedBy", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(kept, new object[] { Hex(Root(text)) });
            thing.GetType().GetField("Handle").SetValue(thing, 0xFFF1UL);
            thing.GetType().GetField("Entity").SetValue(thing, null);
            thing.GetType().GetField("Name").SetValue(thing, "GBOBJECT");
            raws.Add(thing);
            Unread(back, raws);

            using (var files = new Files())
            {
                // Written by a save, so that the drawing copied is one read from a DWG.
                CadDocument.From(back, "kept.dxf").SaveAs(files.Path("kept.dwg"), null);
                CadCopyWriter.Write(CadDocument.Open(files.Path("kept.dwg")), files.Path("copy.dwg"), "dwg", null);

                Assert.Equal(
                    new[] { 0xFFF0UL, 0xFFF1UL },
                    KeptHandles(CadDocument.Open(files.Path("copy.dwg")).Database)
                );
            }
        }

        // The handle of the named object dictionary: the first object of the section OBJECTS.
        private static string Root(string text)
        {
            int objects = text.IndexOf("\nOBJECTS\n", StringComparison.Ordinal);
            int handle = text.IndexOf("\n5\n", objects, StringComparison.Ordinal);
            handle =
                handle >= 0 && handle < objects + 80
                    ? handle + 3
                    : text.IndexOf("\n  5\n", objects, StringComparison.Ordinal) + 5;
            return text.Substring(handle, text.IndexOf('\n', handle) - handle).Trim();
        }

        [Fact]
        public void APropertyOfADynamicBlockChanged_SaysWhatItsCopyDoesNotShow()
        {
            DxfDatabase database = Drawing(out _).Database;
            var block = new DxfBlockTableRecord { Name = "OC_DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            var leaf = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(90, 0, 0));
            block.AppendEntity(leaf);
            DxfBlockFlipParameter hand = block.AddFlipParameter(
                "Hand",
                "Which way the door opens",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 50, 0)
            );
            block.AddFlipAction(hand, new[] { leaf });
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            Keep(database, 0xFFF3, block);
            CadDocument document = CadDocument.From(database, "door.dxf");

            CadEditResult result = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Hand", "1");

            Assert.True(result.Succeeded, result.Message);
            Assert.Contains(
                (IReadOnlyList<string>)
                    typeof(CadEditResult)
                        .GetProperty("Notices", BindingFlags.NonPublic | BindingFlags.Instance)
                        .GetValue(result),
                notice => notice.Contains("1 object of the block \"OC_DOOR\"")
            );
        }

        [Fact]
        public void ASolidInABlock_LeavesItsReferenceWhole_AndSaysWhy()
        {
            CadDocument document = Solid();
            CadCommandSession session = Session(document);
            string insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "EXPLODE", new[] { insert }, Enter);
            Run(session, "BURST", new[] { insert }, Enter);

            Assert.Single(document.Database.ModelSpace);
            Assert.Equal(
                2,
                session.History.Count(line =>
                    line.Contains("1 object of the block \"B\" cannot be exploded (3DSOLID 1)")
                )
            );
        }

        [Fact]
        public void ASolidInABlock_IsAskedAboutBeforeItIsInsertedExploded()
        {
            CadDocument document = Solid();
            CadCommandSession session = Session(document);

            Run(session, "-INSERT", "*B", "No");

            Assert.True(
                session.History.Any(line => line.Contains("Block cannot be exploded. Insert as block?")),
                string.Join("\n", session.History)
            );
            Assert.Single(document.Database.ModelSpace);
        }

        [Fact]
        public void ASolidInABlock_MakesVlaExplodeRefuse()
        {
            CadDocument document = Solid();
            CadCommandSession session = Session(document);

            Run(session, "(progn (vl-load-com) (vla-explode (vlax-ename->vla-object (entlast))))");

            Assert.True(
                session.History.Any(line => line.Contains("cannot be exploded (3DSOLID 1)")),
                string.Join("\n", session.History)
            );
            Assert.Single(document.Database.ModelSpace);
        }

        [Theory]
        [InlineData("HELIX")]
        [InlineData("MESH")]
        [InlineData("LIGHT")]
        [InlineData("SECTIONOBJECT")]
        public void WhatADxfHoldsUnread_LeavesItsReferenceWhole_ByEveryWayOfExploding(string type)
        {
            CadDocument document = Holding(type);
            CadCommandSession session = Session(document);
            string insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single().Handle;
            string said = "1 object of the block \"B\" cannot be exploded (" + type + " 1)";

            Run(session, "EXPLODE", new[] { insert }, Enter);
            Run(session, "BURST", new[] { insert }, Enter);
            Run(session, "(progn (vl-load-com) (vla-explode (vlax-ename->vla-object (entlast))))");
            Run(session, "-INSERT", "*B", "No");

            Assert.True(session.History.Count(line => line.Contains(said)) == 4, string.Join("\n", session.History));
            Assert.Single(document.Database.ModelSpace);
        }

        // A block B of a solid and a line, and an INSERT of it.
        private static CadDocument Solid() => Holding("3DSOLID");

        // A block B of an object of the type and a line, and an INSERT of it, read from a DXF.
        private static CadDocument Holding(string type) =>
            CadDocument.From(
                DxfDatabase.Parse(
                    "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nB\n70\n0\n10\n0\n20\n0\n"
                        + "0\n"
                        + type
                        + "\n8\n0\n"
                        + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n9\n21\n0\n"
                        + "0\nENDBLK\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nINSERT\n8\n0\n2\nB\n10\n0\n20\n0\n"
                        + "0\nENDSEC\n0\nEOF\n"
                ),
                "solid.dxf"
            );

        private static IList Raws(DxfDatabase database) =>
            (IList)
                typeof(DxfDatabase)
                    .GetProperty("UnreadState", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(database);

        private static void Unread(DxfDatabase database, object raws) =>
            typeof(DxfDatabase)
                .GetProperty("UnreadState", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(database, raws);

        private static ulong[] KeptHandles(DxfDatabase database) =>
            Raws(database)
                .Cast<object>()
                .Select(raw => (ulong)raw.GetType().GetField("Handle").GetValue(raw))
                .OrderBy(handle => handle)
                .ToArray();

        // A copy of the kept entity of the handle given, in the block.
        private static void Keep(DxfDatabase database, ulong handle, DxfBlockTableRecord block)
        {
            IList now = Raws(database);
            var list = (IList)Activator.CreateInstance(now.GetType());

            foreach (object raw in now)
            {
                list.Add(raw);
            }

            object copy = now[0]
                .GetType()
                .GetMethod("OwnedBy", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(now[0], new object[] { Hex(block.Handle) });
            copy.GetType().GetField("Handle").SetValue(copy, handle);
            list.Add(copy);
            Unread(database, list);
        }

        private static int Kept(CadDocument document, string block) =>
            (int)
                typeof(DxfDatabase)
                    .GetMethod("UnreadEntityCount", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(document.Database, new object[] { document.Database.BlockTable[block] });

        // Whether a DXF saved of the drawing as it stands says the entity is left out.
        private static bool SaysLeftOut(CadDocument document)
        {
            using (var files = new Files())
            {
                return document.SaveCopy(files.Path("state.dxf"), null).Any(s => s.Contains(Name));
            }
        }

        private static GeoPoint2 P(double x, double y) => new GeoPoint2(x, y);

        private static int Kept(CadDocument document) =>
            (int)
                typeof(DxfDatabase)
                    .GetMethod("UnreadEntityCount", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(document.Database, new object[] { document.Database.BlockTable["PART"] });

        // The library reads no such entity and gives no way to make one: it is put in as its reader keeps it.
        private static CadDocument Drawing(out DxfLine other)
        {
            var blank = new DxfDatabase("AC1032");
            blank.LayerTable.Add(new DxfLayerTableRecord { Name = "S" });
            var part = new DxfBlockTableRecord { Name = "PART", Origin = new GeoPoint3(0, 0, 0) };
            blank.BlockTable.Add(part);
            part.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(9, 0, 0)));
            blank.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(50, 0, 0), part));
            var line = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(9, 5, 0));
            blank.ModelSpace.AppendEntity(line);

            // Two applications in the table that nothing of the drawing names.
            foreach (string app in new[] { "OWNAPP", "SPAREAPP" })
            {
                line.XData = new[] { new DxfTypedValue(1001, app), new DxfTypedValue(1070, "1") };

                // An application named alone takes its data off the object again, its record staying.
                line.XData = new[] { new DxfTypedValue(1001, app) };
            }

            var text = new List<string>();
            string[] lines = blank.ToText().Replace("\r\n", "\n").Split('\n');

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                text.Add(lines[i]);
                text.Add(lines[i + 1]);

                if (lines[i].Trim() == "2" && lines[i + 1].Trim() == "CLASSES")
                {
                    text.AddRange(new[] { "0", "CLASS", "1", Name, "2", "GbSurface", "3", "ObjectDBX Classes" });
                    text.AddRange(new[] { "90", "0", "91", "1", "280", "0", "281", "1" });
                }
            }

            DxfDatabase database = DxfDatabase.Parse(string.Join("\r\n", text) + "\r\n");
            Assembly library = typeof(DxfDatabase).Assembly;
            Type kept = library.GetType("GeometryHelper.Dwg.DwgRawObject", true);
            Type entity = library.GetType("GeometryHelper.Dwg.DwgRawEntity", true);
            ulong inside = Hex(database.BlockTable["PART"].Single().Handle);
            object common = Made(
                entity,
                ("Order", new[] { inside, 0xFFF0UL }),
                ("ColourAt", 96),
                ("ColourBits", 2),
                ("Layer", Hex(database.LayerTable["S"].Handle)),
                ("LinetypeScale", 1.0),
                ("LineWeight", (byte)29)
            );
            object raw = Made(
                kept,
                ("Name", Name),
                ("Version", 1032),
                ("Handle", 0xFFF0UL),
                ("Owner", Hex(database.BlockTable["PART"].Handle)),
                ("Bytes", new byte[] { 0xA5, 0x3C, 0x0F, 0x91, 0xB0, 0x12, 0x34, 0x56, 0x78, 0, 0x41, 0x0C, 0xC0 }),
                ("DataBits", 36),
                ("StringsAt", 40),
                ("StringBits", 32),
                ("HandlesAt", 80),
                ("HandleBits", 16),
                (
                    "ExtendedData",
                    new List<KeyValuePair<ulong, byte[]>>
                    {
                        new KeyValuePair<ulong, byte[]>(Hex(AppHandle(database, "OWNAPP")), new byte[] { 70, 1, 0 }),
                    }
                ),
                ("Entity", common)
            );
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(kept));
            list.Add(raw);
            typeof(DxfDatabase)
                .GetProperty("UnreadState", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(database, list);
            other = database.ModelSpace.OfType<DxfLine>().Single();
            return CadDocument.From(database, "kept.dxf");
        }

        // The handle of the record of the application in the APPID table, null where the table has none of the name.
        private static string AppHandle(DxfDatabase database, string name)
        {
            string[] lines = database.ToText().Replace("\r\n", "\n").Split('\n');
            string handle = null;
            bool record = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "0")
                {
                    record = lines[i + 1].Trim() == "APPID";
                }
                else if (record && code == "5")
                {
                    handle = lines[i + 1].Trim();
                }
                else if (record && code == "2" && lines[i + 1].Trim() == name)
                {
                    return handle;
                }
            }

            return null;
        }

        private static object Made(Type type, params (string Name, object Value)[] values)
        {
            object made = Activator.CreateInstance(type, true);

            foreach ((string name, object value) in values)
            {
                const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                FieldInfo field = type.GetField(name, any);

                if (field != null)
                {
                    field.SetValue(made, Convert(value, field.FieldType));
                }
                else
                {
                    PropertyInfo property = type.GetProperty(name, any);
                    property.SetValue(made, Convert(value, property.PropertyType));
                }
            }

            return made;
        }

        private static object Convert(object value, Type to) =>
            value is IConvertible && !to.IsInstanceOfType(value)
                ? System.Convert.ChangeType(value, Nullable.GetUnderlyingType(to) ?? to)
                : value;

        private static ulong Hex(string handle) => System.Convert.ToUInt64(handle, 16);

        // A folder of the test's own for the files it writes.
        private sealed class Files : IDisposable
        {
            private readonly string _folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "kept-" + Guid.NewGuid().ToString("N")
            );

            public Files() => Directory.CreateDirectory(_folder);

            public string Path(string name) => System.IO.Path.Combine(_folder, name);

            public void Dispose()
            {
                try
                {
                    Directory.Delete(_folder, true);
                }
                catch (IOException) { }
            }
        }
    }
}
