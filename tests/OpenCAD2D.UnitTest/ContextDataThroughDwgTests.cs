using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The context record of an annotative object, one for each of its scales, written into a DWG and read back: an annotative
    /// feature control frame keeps them in ACDB_FCFOBJECTCONTEXTDATA_CLASS objects, as AutoCAD 2021 writes them. A text's
    /// record goes the same way as a control.
    /// </summary>
    public class ContextDataThroughDwgTests
    {
        private const string TextRecord =
            "ACDB_TEXTOBJECTCONTEXTDATA_CLASS\n  5\n{0}\n330\n{1}\n100\nAcDbObjectContextData\n 70\n4\n290\n1\n"
            + "100\nAcDbAnnotScaleObjectContextData\n340\n{2}\n 70\n0\n 50\n0.0\n 10\n450.0\n 20\n220.0\n 11\n0.0\n 21\n0.0\n  0\n";

        private const string FrameRecord =
            "ACDB_FCFOBJECTCONTEXTDATA_CLASS\n  5\n{0}\n330\n{1}\n100\nAcDbObjectContextData\n 70\n4\n290\n1\n"
            + "100\nAcDbAnnotScaleObjectContextData\n340\n{2}\n 10\n450.0\n 20\n220.0\n 30\n0.0\n 11\n1.0\n 21\n0.0\n 31\n0.0\n  0\n";

        [Theory]
        [InlineData("ACDB_TEXTOBJECTCONTEXTDATA_CLASS", TextRecord)]
        [InlineData("ACDB_FCFOBJECTCONTEXTDATA_CLASS", FrameRecord)]
        public void TheContextRecordOfAScale_IsReadBackFromADwg(string type, string record)
        {
            string dxf = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dxf");
            string dwg = Path.ChangeExtension(dxf, ".dwg");

            try
            {
                File.WriteAllText(dxf, Drawing(record, out string frame), new UTF8Encoding(false));
                CadDocument document = CadDocument.Open(dxf);
                Assert.Equal(type, ClassOfScaleRecord(document, frame));

                document.SaveAs(dwg);

                Assert.Equal(type, ClassOfScaleRecord(CadDocument.Open(dwg), frame));
            }
            finally
            {
                File.Delete(dxf);
                File.Delete(dwg);
            }
        }

        /// <summary>The DXF of a drawing of one feature control frame whose scale 1:1 has the record given.</summary>
        private static string Drawing(string record, out string frame)
        {
            CadDocument document = Blank();
            var tolerance = new DxfTolerance { Location = new GeoPoint3(450, 220, 0), Text = "A" };
            document.Database.ModelSpace.AppendEntity(tolerance);
            tolerance.CreateExtensionDictionary();
            var manager = new DxfDBDictionary();
            tolerance.ExtensionDictionary.SetAt("AcDbContextDataManager", manager);
            var scales = new DxfDBDictionary();
            manager.SetAt("ACDB_ANNOTATIONSCALES", scales);
            scales.SetAt("*A1", new DxfXrecord());
            CadAnnotationScale.EnsureList(document.Database);
            var list = (DxfDBDictionary)document.Database.NamedObjectsDictionary.GetAt("ACAD_SCALELIST");
            string scale = ((DxfDBObject)list.First().Value).Handle;
            frame = tolerance.Handle;
            string entry = scales.GetAt("*A1").Handle;

            // The entry, an XRECORD so far, becomes the record of the class asked for, its handle kept.
            string text = document.Database.ToText().Replace("\r\n", "\n");
            int handle = text.IndexOf("XRECORD\n  5\n" + entry + "\n", StringComparison.Ordinal);
            Assert.True(handle > 0);

            int end = text.IndexOf("\n  0\n", handle, StringComparison.Ordinal) + "\n  0\n".Length;
            return text.Substring(0, handle) + string.Format(record, entry, scales.Handle, scale) + text.Substring(end);
        }

        private static string ClassOfScaleRecord(CadDocument document, string frame)
        {
            var tolerance = (DxfEntity)document.Database.GetObject(frame);
            var manager = (DxfDBDictionary)tolerance.ExtensionDictionary.GetAt("AcDbContextDataManager");
            var scales = (DxfDBDictionary)manager.GetAt("ACDB_ANNOTATIONSCALES");
            Assert.Equal(new[] { "*A1" }, scales.Select(e => e.Key).ToArray());
            // An object says its class and handle, "TEXT 1F"; an entry that names nothing has none.
            object entry = scales.Single().Value;
            Assert.True(entry != null && entry.ToString().Length > 0, "The entry *A1 names no object.");
            return entry.ToString().Split(' ')[0];
        }
    }
}
