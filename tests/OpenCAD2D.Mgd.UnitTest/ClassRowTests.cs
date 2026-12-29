using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// One class for each row of Tables/Classes.tsv: ObjectId.ObjectClass, RXObject.GetClass and the class dictionary give
    /// the same object, with what AutoCAD 2021's dictionary answers (Measured/Classes.txt).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ClassRowTests : Drawings
    {
        private sealed record Row(
            string Type,
            string Wrapper,
            string Name,
            string DxfName,
            string Parent,
            string Version,
            string App,
            int Flags
        );

        private static IEnumerable<Row> Rows() =>
            File.ReadLines(Path.Combine(GeneratedTests.Library, "Tables", "Classes.tsv"))
                .Where(l => l.Length > 0 && l[0] != '#')
                .Select(l => l.Split('\t'))
                .Select(c => new Row(c[0], c[1], c[2], c[3], c[4], c[5], c[6], int.Parse(c[7])));

        private static RXClass InDictionary(string name) => (RXClass)SystemObjects.ClassDictionary.At(name);

        private static string Said(RXClass c) =>
            string.Join("|", c.Name, c.DxfName, c.MyParent?.Name ?? "-", c.ClassVersion, c.ProxyFlags, c.AppName);

        [Fact]
        public void EveryRow_IsInTheDictionary_AsAutoCadHasIt()
        {
            using var measured = new StreamReader(
                typeof(ClassRowTests).Assembly.GetManifestResourceStream("Measured.Classes.txt")
            );
            var autoCad = measured
                .ReadToEnd()
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Where(l => l[0] != '#')
                .ToDictionary(l => l.Split('|')[0]);
            var wrong = new List<string>();

            foreach (Row row in Rows())
            {
                RXClass made = InDictionary(row.Name);
                string expected = autoCad.TryGetValue(row.Name, out string line)
                    ? line
                    // What the console does not load: the row alone says it.
                    : string.Join(
                        "|",
                        row.Name,
                        row.DxfName == "-" ? "" : row.DxfName,
                        row.Parent,
                        (row.Version == "-" ? "0.0" : row.Version) + ".0.0",
                        row.Flags,
                        row.App == "-" ? "" : row.App
                    );

                if (made == null || Said(made) != expected)
                {
                    wrong.Add(expected + " <> " + (made == null ? "nothing" : Said(made)));
                }
            }

            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            Assert.Equal(Rows().Count(), SystemObjects.ClassDictionary.Count);
        }

        [Fact]
        public void EveryRowOfAWrapper_IsTheClassOfTheWrapper()
        {
            var wrong = new List<string>();

            foreach (Row row in Rows().Where(r => r.Wrapper != "-"))
            {
                string name = row.Wrapper.Trim('(', ')');
                Type wrapper = typeof(DBObject)
                    .Assembly.GetTypes()
                    .Single(t =>
                        !t.IsNested
                        && (
                            // A wrapper of a namespace under DatabaseServices is named with it in its row.
                            t.FullName
                                == "OpenCAD2D." + name
                            || (t.Name == name && t.Namespace is "OpenCAD2D.DatabaseServices" or "OpenCAD2D.Runtime")
                        )
                    );

                if (!ReferenceEquals(RXObject.GetClass(wrapper), InDictionary(row.Name)))
                {
                    wrong.Add(row.Name + " " + name);
                }
            }

            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }

        // Every type of the library an object of a drawing can be, asked through its id as a tool does: twice the same object.
        [Fact]
        public void EveryRowOfAType_IsTheClassOfAnObjectOfTheDrawing()
        {
            DxfDatabase drawing = Db.Drawing;
            Dictionary<string, DxfDBObject> made = Objects(drawing);
            var wrong = new List<string>();
            DxfDatabase read = DxfDatabase.Parse(OfAFile);
            var ofFile = DatabaseServices.Database.Of(CadDocument.From(read));

            foreach (Row row in Rows().Where(r => r.Type != "-"))
            {
                Type type = typeof(DxfDBObject).Assembly.GetType("GeometryHelper.Dxf." + row.Type, true);

                DatabaseServices.Database owner = Db;

                if (!made.TryGetValue(row.Type, out DxfDBObject found))
                {
                    found = drawing.ModelSpace.SelectMany(Deep).FirstOrDefault(e => e.GetType() == type);

                    if (found == null)
                    {
                        found = read.ModelSpace.SelectMany(Deep).FirstOrDefault(e => e.GetType() == type);
                        owner = ofFile;
                    }
                }

                if (found == null)
                {
                    // An annotation scale and the sun are no objects of the library's, so no id names one.
                    if (type.IsAbstract || !typeof(DxfDBObject).IsAssignableFrom(type))
                    {
                        continue;
                    }

                    wrong.Add(row.Type + ": no object of it");
                    continue;
                }

                Assert.Equal(type, found.GetType());
                RXClass expected = InDictionary(row.Name);
                // What is in no drawing is asked the same way, but for the id.
                RXClass first = found.Handle == null ? RXClasses.Of(found) : owner.IdOf(found).ObjectClass;
                RXClass again = found.Handle == null ? RXClasses.Of(found) : owner.IdOf(found).ObjectClass;

                if (!ReferenceEquals(first, expected) || !ReferenceEquals(again, expected))
                {
                    wrong.Add(row.Type + ": " + Said(first));
                }
            }

            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }

        // An entity of a class the library has no type of is told by its DXF name, and a proxy is AutoCAD 2021's zombie.
        [Fact]
        public void EveryRowToldByItsDxfName_IsTheClassOfSuchAnEntityOfAFile()
        {
            Row[] rows = Rows().Where(r => r.Type == "-" && r.DxfName != "-" && IsEntity(r.Name)).ToArray();
            var text = new StringBuilder("0\nSECTION\n2\nENTITIES\n");
            int handle = 0x100;

            foreach (Row row in rows.Append(rows[0] with { DxfName = "LIGHT" }))
            {
                text.Append("0\n").Append(row.DxfName).Append("\n5\n").Append((handle++).ToString("X"));
                text.Append("\n100\nAcDbEntity\n8\n0\n");
            }

            DxfDatabase read = DxfDatabase.Parse(text.Append("0\nENDSEC\n0\nEOF\n").ToString());
            var drawing = DatabaseServices.Database.Of(CadDocument.From(read));
            var wrong = new List<string>();

            foreach (Row row in rows)
            {
                DxfEntity entity = read.ModelSpace.FirstOrDefault(e => e.DxfName == row.DxfName);

                if (entity == null)
                {
                    wrong.Add(row.DxfName + ": not read");
                }
                else if (!ReferenceEquals(drawing.IdOf(entity).ObjectClass, InDictionary(row.Name)))
                {
                    wrong.Add(row.DxfName + ": " + Said(drawing.IdOf(entity).ObjectClass));
                }
            }

            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            DxfEntity light = read.ModelSpace.Single(e => e.DxfName == "LIGHT");
            RXClass unnamed = drawing.IdOf(light).ObjectClass;
            Assert.Equal(("AcDbEntity", "LIGHT"), (unnamed.Name, unnamed.DxfName));
            Assert.Same(unnamed, drawing.IdOf(light).ObjectClass);
        }

        // As AutoCAD 2021 opens a proxy entity of a file: AcDbZombieEntity, derived from AcDbProxyEntity.
        [Fact]
        public void AProxyEntity_IsAZombie_AsAutoCadOpensIt()
        {
            DxfDatabase read = DxfDatabase.Parse(
                "0\nSECTION\n2\nENTITIES\n0\nACAD_PROXY_ENTITY\n5\nF1\n100\nAcDbEntity\n8\n0\n100\nAcDbProxyEntity\n"
                    + "90\n498\n91\n500\n95\n27\n70\n0\n93\n0\n94\n0\n0\nENDSEC\n0\nEOF\n"
            );
            var drawing = DatabaseServices.Database.Of(CadDocument.From(read));

            RXClass made = drawing.IdOf(read.ModelSpace.Single()).ObjectClass;

            Assert.Equal(
                ("AcDbZombieEntity", "ACAD_PROXY_ENTITY", "AcDbProxyEntity"),
                (made.Name, made.DxfName, made.MyParent.Name)
            );
            Assert.True(made.IsDerivedFrom(RXObject.GetClass(typeof(Entity))));
            Assert.Same(InDictionary("AcDbZombieEntity"), made);
        }

        [Fact]
        public void NullAndErasedIds_HaveTheClassesOfTheDictionary()
        {
            Assert.Same(InDictionary("AcRxObject"), ObjectId.Null.ObjectClass);
            Assert.Same(RXObject.GetClass(typeof(RXObject)), ObjectId.Null.ObjectClass);
        }

        // The types code has no constructor for, as the reader makes them of a file.
        private const string OfAFile =
            "0\nSECTION\n2\nENTITIES\n0\nMTEXT\n5\nA1\n8\n0\n10\n0\n20\n0\n40\n1\n1\nx\n"
            + "0\nHELIX\n5\nA2\n8\n0\n100\nAcDbEntity\n100\nAcDbSpline\n71\n3\n100\nAcDbHelix\n"
            + "0\nOLE2FRAME\n5\nA3\n8\n0\n0\nPDFUNDERLAY\n5\nA4\n8\n0\n"
            + "0\nINSERT\n5\nA5\n8\n0\n66\n1\n2\nB\n0\nATTRIB\n5\nA6\n8\n0\n2\nT\n1\nv\n0\nSEQEND\n5\nA7\n8\n0\n"
            + "0\nPOLYLINE\n5\nA8\n8\n0\n66\n1\n70\n64\n0\nVERTEX\n5\nB3\n8\n0\n70\n192\n10\n0\n20\n0\n0\nVERTEX\n5\nA9\n8\n0\n70\n128\n71\n1\n72\n2\n73\n3\n"
            + "0\nSEQEND\n5\nAA\n8\n0\n0\nENDSEC\n0\nEOF\n";

        // An entity and what follows it: the attributes of an INSERT and the vertices of a POLYLINE.
        private static IEnumerable<DxfEntity> Deep(DxfEntity entity)
        {
            yield return entity;

            if (entity is DxfBlockReference insert)
            {
                foreach (DxfEntity attribute in insert.AttributeCollection)
                {
                    yield return attribute;
                }
            }

            // The vertices of a POLYLINE and the faces of a mesh.
            if (entity is System.Collections.IEnumerable followers)
            {
                foreach (DxfEntity follower in followers.OfType<DxfEntity>())
                {
                    yield return follower;
                }
            }
        }

        private static bool IsEntity(string name)
        {
            for (RXClass at = InDictionary(name).MyParent; at != null; at = at.MyParent)
            {
                if (at.Name == "AcDbEntity")
                {
                    return true;
                }
            }

            return false;
        }

        // An object of each type that has a row, in the drawing where code can put one there.
        private static Dictionary<string, DxfDBObject> Objects(DxfDatabase drawing)
        {
            var found = new Dictionary<string, DxfDBObject>(StringComparer.Ordinal);
            var a = new GeoPoint3(0, 0, 0);
            var b = new GeoPoint3(10, 0, 0);
            var c = new GeoPoint3(10, 10, 0);
            var d = new GeoPoint3(0, 10, 0);
            var z = new GeoVector3(0, 0, 1);
            DxfDimStyleTableRecord dims = drawing.DimStyleTable["Standard"];
            DxfTextStyleTableRecord texts = drawing.TextStyleTable["Standard"];
            var block = new DxfBlockTableRecord { Name = "B" };
            drawing.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(a, b));

            void Put(DxfDBObject made) => found[made.GetType().Name] = made;
            void Draw(DxfEntity made)
            {
                if (made is DxfDimension dimension)
                {
                    dimension.DimBlock = block;
                }

                drawing.ModelSpace.AppendEntity(made);
                Put(made);
            }

            Draw(new DxfAlignedDimension(a, b, c, null, dims));
            Draw(new DxfArc(a, 5, 0, 1));
            Draw(new DxfArcDimension(a, b, c, d, null, dims));
            Draw(new DxfAttributeDefinition(a, "T", "P", "V", texts));
            Draw(new DxfBlockReference(a, block));
            Draw(new DxfCircle(a, z, 5));
            Draw(new DxfDBPoint(a));
            Draw(new DxfDBText());
            Draw(new DxfDiametricDimension(a, b, 5, null, dims));
            Draw(new DxfEllipse(a, z, new GeoVector3(5, 0, 0), 0.5, 0, 6));
            Draw(new DxfFace(a, b, c, false, false, false, false));
            Draw(new DxfHatch());
            var leader = new DxfLeader();
            leader.AppendVertex(a);
            leader.AppendVertex(c);
            Draw(leader);
            Draw(new DxfLine(a, b));
            Draw(new DxfLineAngularDimension2(a, b, c, d, a, null, dims));
            Draw(new DxfMInsertBlock(a, block, 2, 2, 5, 5));
            Draw(new DxfMLeader());
            Draw(new DxfOrdinateDimension(true, a, b, null, dims));
            Draw(new DxfPoint3AngularDimension(a, b, c, d, null, dims));
            Draw(new DxfPolyline(0));
            Draw(new DxfRadialDimension(a, b, 5, null, dims));
            Draw(new DxfRadialDimensionLarge(a, b, c, d, 1, null, dims));
            Draw(new DxfRay());
            Draw(new DxfRotatedDimension(0, a, b, c, null, dims));
            Draw(new DxfSolid(a, b, c));
            Draw(new DxfTable(a, 2, 2, 5, 20));
            Draw(new DxfTolerance());
            var viewport = new DxfViewport();
            drawing.BlockTable["*Paper_Space"].AppendEntity(viewport);
            Put(viewport);
            var wipeout = new DxfWipeout();
            wipeout.SetFrom(
                new[] { new GeoPoint2(0, 0), new GeoPoint2(5, 0), new GeoPoint2(5, 5), new GeoPoint2(0, 0) },
                z
            );
            Draw(wipeout);
            Draw(new DxfXline());
            Draw(
                new DxfSpline(
                    2,
                    false,
                    false,
                    false,
                    new[] { a, b, c },
                    new[] { 0.0, 0, 0, 1, 1, 1 },
                    null,
                    1e-10,
                    1e-10
                )
            );
            var picture = new DxfRasterImageDef("a.png", new GeoVector2(1, 1));
            drawing.NamedObjectsDictionary.SetAt("PICTURES", picture);
            Draw(new DxfRasterImage(picture));
            Draw(new DxfPolyline2d(DxfPoly2dType.SimplePoly, new[] { a, b, c }, 0, false, 0, 0, null));
            Draw(new DxfPolyline3d(DxfPoly3dType.SimplePoly, new[] { a, b, c }, false));
            Draw(new DxfPolygonMesh(DxfPolyMeshType.SimpleMesh, 2, 2, new[] { a, b, c, d }, false, false));

            // Those a drawing does not take as they are, or that code has no constructor for, are asked outside one.
            foreach (Row row in Rows().Where(r => r.Type != "-"))
            {
                Type type = typeof(DxfDBObject).Assembly.GetType("GeometryHelper.Dxf." + row.Type, true);

                if (
                    !found.ContainsKey(row.Type)
                    && !type.IsAbstract
                    && typeof(DxfDBObject).IsAssignableFrom(type)
                    && !typeof(DxfEntity).IsAssignableFrom(type)
                )
                {
                    Put((DxfDBObject)RuntimeHelpers.GetUninitializedObject(type));
                }
            }

            foreach (
                DxfDBObject table in new DxfDBObject[]
                {
                    drawing.BlockTable,
                    drawing.LayerTable,
                    drawing.TextStyleTable,
                    drawing.LinetypeTable,
                    drawing.DimStyleTable,
                    drawing.UcsTable,
                    drawing.ViewTable,
                    drawing.ViewportTable,
                    block,
                    drawing.LayerTable["0"],
                    texts,
                    dims,
                }
            )
            {
                Put(table);
            }

            return found;
        }
    }
}
