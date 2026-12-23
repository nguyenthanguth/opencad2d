using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing opened from a DWG keeps what the library does not read, such as the records of <c>vlax-ldata-put</c>, for a DWG
    /// saved of it. An undo reads the drawing back from the step the list kept, which holds its DXF alone: the objects and the
    /// pointers to them are handed on to it, so that they are saved still.
    /// </summary>
    public class UndoKeptObjectsTests
    {
        [Fact]
        public void TwoRecordsOfLdata_AreSavedStill_AfterALineUndoRedoUndo()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gb1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string opened = Path.Combine(folder, "opened.dwg");
                string saved = Path.Combine(folder, "saved.dwg");
                WithTwoRecords().SaveAs(opened);
                CadDocument document = CadDocument.Open(opened);
                Assert.Equal(2, Kept(document));

                Assert.True(
                    document
                        .ApplyEdit("LINE", null, s =>
                            s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)))
                        )
                        .Succeeded
                );
                Assert.True(document.Undo());
                Assert.Equal(2, Kept(document));
                Assert.True(document.Redo());
                Assert.True(document.Undo());
                document.SaveAs(saved);

                Assert.Equal(2, Kept(CadDocument.Open(saved)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData("SAVE")]
        [InlineData("WBLOCK")]
        [InlineData("TEMPLATE")]
        public void ACopyWrittenToAFile_KeepsTheObjects(string written)
        {
            string folder = Path.Combine(Path.GetTempPath(), "gb1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string opened = Path.Combine(folder, "opened.dwg");
                string saved = Path.Combine(folder, written == "TEMPLATE" ? "saved.dwt" : "saved.dwg");
                // SAVE has a name of an external reference that AutoCAD does not take: what is written is a copy rid of it.
                WithTwoRecords(written == "SAVE").SaveAs(opened);
                CadDocument document = CadDocument.Open(opened);

                if (written == "SAVE")
                {
                    document.SaveAs(saved);
                }
                else if (written == "WBLOCK")
                {
                    Run(Session(document), "-WBLOCK", saved, "*");
                }
                else
                {
                    Run(Session(document), "-LAYOUT", "SA", "Layout1", saved);
                }

                Assert.Equal(2, Kept(CadDocument.Open(saved)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ACopyRidOfARefusedName_NamesTheSameObjectsLeftOut()
        {
            CadDrawingFile.EncodeDwg(WithTwoRecords().Database, "AC1021", null, null, out string leftOut);
            Assert.NotEmpty(leftOut);

            CadDrawingFile.EncodeDwg(WithTwoRecords(true).Database, "AC1021", null, null, out string ofTheCopy);

            Assert.Equal(leftOut, ofTheCopy);
        }

        // How many objects the drawing keeps as its DWG held them.
        private static int Kept(CadDocument document) =>
            ((ICollection)RawObjects(document)?.GetValue(File(document)))?.Count ?? 0;

        private static object File(CadDocument document) =>
            typeof(DxfDatabase)
                .GetProperty("File", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(document.Database);

        private static PropertyInfo RawObjects(CadDocument document) =>
            File(document).GetType().GetProperty("RawObjects", BindingFlags.NonPublic | BindingFlags.Instance);

        // A new drawing whose named object dictionary holds two objects of the class of vlax-ldata-put, each with 8 bits of data;
        // where asked for, with a layer xr|A, a name of an external reference that is not one's.
        private static CadDocument WithTwoRecords(bool refusedName = false)
        {
            var blank = new DxfDatabase("AC1032");

            if (refusedName)
            {
                blank.LayerTable.Add(new DxfLayerTableRecord { Name = "xrZZA" });
            }

            string root = blank.NamedObjectsDictionary.Handle;
            string[] lines = blank.ToText().Replace("\r\n", "\n").Split('\n');
            var text = new List<string>();
            bool inRoot = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();
                inRoot = code != "0" && (inRoot || (code == "5" && value == root));
                text.Add(lines[i]);
                text.Add(lines[i + 1]);

                if (code == "2" && value == "CLASSES")
                {
                    text.AddRange(new[] { "0", "CLASS", "1", "VLO-VL_U", "2", "vlo_VL_U", "3", "ObjectDBX Classes" });
                    text.AddRange(new[] { "90", "0", "91", "2", "280", "0", "281", "0" });
                }

                if (inRoot && code == "281")
                {
                    text.AddRange(new[] { "3", "GB_A", "350", "FFF0", "3", "GB_B", "350", "FFF1" });
                }
            }

            CadDocument document = CadDocument.Open(
                new MemoryStream(
                    System.Text.Encoding.UTF8.GetBytes(string.Join("\r\n", text).Replace("xrZZA", "xr|A") + "\r\n")
                ),
                "ldata.dxf"
            );
            PropertyInfo property = RawObjects(document);
            Type type = property.PropertyType.GetGenericArguments()[0];
            var list = (IList)Activator.CreateInstance(property.PropertyType);

            foreach (ulong handle in new[] { 0xFFF0UL, 0xFFF1UL })
            {
                object one = Activator.CreateInstance(type, true);
                Set(one, "Name", "VLO-VL_U");
                Set(one, "Version", 1032);
                Set(one, "Handle", handle);
                Set(one, "Owner", Convert.ToUInt64(root, 16));
                Set(one, "Bytes", new byte[] { 0xA5 });
                Set(one, "DataBits", 8);
                list.Add(one);
            }

            property.SetValue(File(document), list);
            return document;
        }

        private static void Set(object one, string field, object value) =>
            one.GetType().GetField(field).SetValue(one, value);
    }
}
