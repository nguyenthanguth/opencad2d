using System;
using System.Collections;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>DBDictionary and Xrecord as measured in AutoCAD 2021 (m07's probes p1 and p4).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DictionaryTests
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private static DBDictionary Make(Transaction tr, Database db, string name)
        {
            var named = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForWrite);
            var made = new DBDictionary();
            named.SetAt(name, made);
            tr.AddNewlyCreatedDBObject(made, true);
            return made;
        }

        private static ObjectId Put(Transaction tr, DBDictionary dictionary, string name, params TypedValue[] data)
        {
            var record = new Xrecord();

            if (data.Length > 0)
            {
                record.Data = new ResultBuffer(data);
            }

            ObjectId id = dictionary.SetAt(name, record);
            tr.AddNewlyCreatedDBObject(record, true);
            return id;
        }

        [Fact]
        public void AnXrecordsPointerAtNothing_IsReadAsANullId_AndWrittenBack()
        {
            var groups = new[]
            {
                new DxfTypedValue(1, "A"),
                new DxfTypedValue(330, "0"),
                new DxfTypedValue(340, "0"),
                new DxfTypedValue(70, "3"),
            };

            using var db = new Database(true, true);
            using Transaction tr = db.TransactionManager.StartTransaction();
            ResultBuffer read = Groups.Read(groups, db);
            Assert.Equal(new short[] { 1, 330, 340, 70 }, read.AsArray().Select(v => v.TypeCode));
            Assert.Equal(ObjectId.Null, read.AsArray()[1].Value);

            ObjectId id = Put(tr, Make(tr, db, "HELD"), "A");
            var record = (Xrecord)tr.GetObject(id, OpenMode.ForWrite);
            record.Data = read;
            Assert.Equal(read.AsArray(), record.Data.AsArray());
        }

        [Fact]
        public void NamesAreTakenWithoutCase_AndWalkedInTheirOrder()
        {
            using var db = new Database();
            using Transaction tr = db.TransactionManager.StartTransaction();
            DBDictionary mine = Make(tr, db, "M07");

            foreach (string name in new[] { "B", "a", "C c", "10", "9" })
            {
                Put(tr, mine, name);
            }

            Assert.Equal(
                new[] { "10", "9", "a", "B", "C c" },
                mine.Cast<object>().Select(e => (string)((DictionaryEntry)e).Key)
            );
            Assert.True(mine.Contains("b"));
            Assert.False(mine.Contains(string.Empty));
            Assert.Equal(5, mine.Count);
            Assert.Equal("a", mine.NameAt(mine.GetAt("A")));
            Assert.Equal(mine.GetAt("a"), mine["a"]);

            foreach (string name in new[] { "x<y", "x*y", "x|y", "", " " })
            {
                Refused(ErrorStatus.InvalidKey, () => Put(tr, mine, name));
            }

            Assert.Equal("*A1", mine.NameAt(Put(tr, mine, "*A")));
            Refused(ErrorStatus.KeyNotFound, () => mine.GetAt("nope"));
            Refused(ErrorStatus.KeyNotFound, () => mine.Remove("nope"));
            Refused(ErrorStatus.KeyNotFound, () => mine.NameAt(db.LayerZero));
            Assert.Throws<InvalidOperationException>(() => mine.SetName("nope", "y"));
            Assert.Throws<InvalidOperationException>(() => mine.SetName("a", "B"));
            mine.SetName("a", "z");
            Assert.True(mine.Contains("z"));
        }

        [Fact]
        public void ANameTakenAgain_ErasesWhatStoodThere()
        {
            using var db = new Database();
            using Transaction tr = db.TransactionManager.StartTransaction();
            DBDictionary mine = Make(tr, db, "M07");
            ObjectId first = Put(tr, mine, "A");
            ObjectId second = Put(tr, mine, "a");

            Assert.True(first.IsErased);
            Assert.Equal(second, mine.GetAt("A"));
            // AutoCAD 2021 leaves the object of a name removed; an object of a DXF is owned by something (Differences).
            Assert.Equal(second, mine.Remove("A"));
            Assert.True(second.IsErased);
            Assert.True(mine.Count == 0);
        }

        [Fact]
        public void AnXrecordKeepsItsValues()
        {
            using var db = new Database();
            using Transaction tr = db.TransactionManager.StartTransaction();
            DBDictionary mine = Make(tr, db, "M07");
            ObjectId id = Put(tr, mine, "A");
            var record = (Xrecord)tr.GetObject(id, OpenMode.ForWrite);
            Assert.Null(record.Data);
            record.Data = new ResultBuffer(
                new TypedValue(1, "s"),
                new TypedValue(10, new Point3d(1, 2, 3)),
                new TypedValue(40, 2.5),
                new TypedValue(70, 3),
                new TypedValue(90, 100000),
                new TypedValue(330, db.LayerZero),
                new TypedValue(310, new byte[] { 1, 2 }),
                new TypedValue(290, true)
            );

            TypedValue[] read = record.Data.AsArray();
            Assert.Equal(new[] { 1, 10, 40, 70, 90, 330, 310, 290 }, read.Select(v => (int)v.TypeCode));
            Assert.Equal(new Point3d(1, 2, 3), read[1].Value);
            Assert.Equal((short)3, read[3].Value);
            Assert.Equal(db.LayerZero, read[5].Value);
            Assert.Equal(new byte[] { 1, 2 }, (byte[])read[6].Value);
            Assert.Equal((short)1, read[7].Value);

            Assert.Throws<NullReferenceException>(() => record.Data = null);
            record.Data = new ResultBuffer();
            Assert.Null(record.Data);
            record.Append(new ResultBuffer(new TypedValue(1, "a")));
            record.Append(new ResultBuffer(new TypedValue(1, "b")));
            Assert.Equal(new object[] { "a", "b" }, record.Select(v => v.Value));

            XrecordEnumerator walk = record.GetEnumerator();
            walk.MoveNext();
            walk.RemoveCurrent();
            walk.MoveNext();
            walk.InsertAtCurrent(new ResultBuffer(new TypedValue(1, "0")));
            Assert.Equal(new object[] { "0", "b" }, record.Select(v => v.Value));
        }

        [Theory]
        [InlineData("dxf", "AC1024")]
        [InlineData("dxf", "AC1032")]
        [InlineData("dwg", "AC1024")]
        [InlineData("dwg", "AC1032")]
        public void WhatIsWritten_IsReadBackFromTheFile(string extension, string version)
        {
            string path = Path.Combine(Path.GetTempPath(), "m07-" + Guid.NewGuid().ToString("N") + "." + extension);

            try
            {
                using (var db = new Database())
                {
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var apps = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForWrite);
                        var app = new RegAppTableRecord { Name = "M07" };
                        apps.Add(app);
                        tr.AddNewlyCreatedDBObject(app, true);
                        DBDictionary mine = Make(tr, db, "M07");
                        Put(tr, mine, "A", new TypedValue(1, "kept"), new TypedValue(40, 2.5));
                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        var line = new Line(new Point3d(0, 0, 0), new Point3d(1, 0, 0))
                        {
                            LineWeight = LineWeight.LineWeight050,
                        };
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        line.XData = new ResultBuffer(
                            new TypedValue(1001, "M07"),
                            new TypedValue(1010, new Point3d(1, 2, 3))
                        );
                        line.CreateExtensionDictionary();
                        tr.Commit();
                    }

                    var v = version == "AC1024" ? DwgVersion.AC1024 : DwgVersion.AC1032;

                    if (extension == "dxf")
                    {
                        db.DxfOut(path, 16, v);
                    }
                    else
                    {
                        db.SaveAs(path, v);
                    }
                }

                using var read = new Database(false, true);

                if (extension == "dxf")
                {
                    read.DxfIn(path, null);
                }
                else
                {
                    read.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, false, null);
                }

                using Transaction open = read.TransactionManager.StartTransaction();
                var named = (DBDictionary)open.GetObject(read.NamedObjectsDictionaryId, OpenMode.ForRead);
                var dictionary = (DBDictionary)open.GetObject(named.GetAt("M07"), OpenMode.ForRead);
                var record = (Xrecord)open.GetObject(dictionary.GetAt("A"), OpenMode.ForRead);
                Assert.Equal("kept", record.Data.AsArray()[0].Value);
                var model = (BlockTableRecord)open.GetObject(read.CurrentSpaceId, OpenMode.ForRead);
                var entity = (Line)open.GetObject(model.Cast<ObjectId>().Single(), OpenMode.ForRead);
                Assert.Equal(new Point3d(1, 2, 3), entity.XData.AsArray()[1].Value);
                Assert.Equal(LineWeight.LineWeight050, entity.LineWeight);
                Assert.False(entity.ExtensionDictionary.IsNull);
                Assert.Equal(version == "AC1024" ? DwgVersion.AC1024 : DwgVersion.AC1032, read.OriginalFileVersion);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
