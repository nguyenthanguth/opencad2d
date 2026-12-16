using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An entity <c>entdel</c> brings back (the second <c>entdel</c>) gets the extension dictionary it was erased with, and the
    /// clip and the records in it with it, as the same objects: the copy of the drawing it was kept in brings a dictionary of
    /// its own, which is let go of, not left in the drawing owned by the entity.
    /// </summary>
    public sealed class LispUndeleteExtensionTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static int Count(CadDocument document, string type) =>
            document
                .Database.ToText()
                .Replace("\r\n", "\n")
                .Split('\n')
                .Where((line, i) => i % 2 == 1 && line.Trim() == type)
                .Count();

        [Fact]
        public void AClippedInsertWithARecordBroughtBackByEntdel_LeavesNoDictionaryOfItsOwnBehind()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var block = new DxfBlockTableRecord { Name = "TB" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(10, 20, 0), block);
            db.ModelSpace.AppendEntity(insert);
            insert.ClipTo(
                new[] { new GeoPoint2(0, 0), new GeoPoint2(50, 0), new GeoPoint2(50, 50), new GeoPoint2(0, 50) },
                GeoTransform3.Identity
            );
            var note = new DxfXrecord();
            note.Append(new[] { new DxfTypedValue(1, "checked") });
            insert.ExtensionDictionary.SetAt("GH_NOTE", note);
            CadCommandSession session = Session(document);
            Value(session, "(setq e (handent \"" + insert.Handle + "\"))");
            int dictionaries = Count(document, "DICTIONARY");
            int records = Count(document, "XRECORD");
            int filters = Count(document, "SPATIAL_FILTER");

            Value(session, "(entdel e)");
            Value(session, "(entdel e)");

            DxfBlockReference back = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.NotNull(back.SpatialFilter);
            Assert.IsType<DxfXrecord>(back.ExtensionDictionary.GetAt("GH_NOTE"));
            Assert.Equal(dictionaries, Count(document, "DICTIONARY"));
            Assert.Equal(records, Count(document, "XRECORD"));
            Assert.Equal(filters, Count(document, "SPATIAL_FILTER"));
        }
    }
}
