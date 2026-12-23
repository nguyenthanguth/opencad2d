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
