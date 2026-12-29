using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using Color = OpenCAD2D.Colors.Color;
using ColorMethod = OpenCAD2D.Colors.ColorMethod;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Sixty leaders and sixty multileaders at random: made, changed, taken back and saved.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LeaderReviewTests : Drawings
    {
        public LeaderReviewTests()
        {
            HostApplicationServices.WorkingDatabase = Db;
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (DimStyleTable)tr.GetObject(Db.DimStyleTableId, OpenMode.ForRead);
            var standard = (DimStyleTableRecord)tr.GetObject(table["Standard"], OpenMode.ForWrite);
            standard.Dimtxsty = Db.Textstyle;
            tr.Commit();
        }

        private static Point3d At(Random random, int i) =>
            new((i % 10 * 300) + random.Next(-60, 60), (i / 10 * 300) + random.Next(-60, 60), 0);

        private List<ObjectId> Make(Random random, ObjectId block)
        {
            var ids = new List<ObjectId>();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);

            ObjectId Put(Entity entity)
            {
                ObjectId id = space.AppendEntity(entity);
                tr.AddNewlyCreatedDBObject(entity, true);
                return id;
            }

            for (int i = 0; i < 60; i++)
            {
                var leader = new Leader();

                for (int v = random.Next(2, 5); v > 0; v--)
                {
                    leader.AppendVertex(At(random, i));
                }

                leader.IsSplined = i % 7 == 0;
                leader.HasArrowHead = i % 3 != 0;
                ids.Add(Put(leader));

                if (i % 4 == 1)
                {
                    var note = new MText
                    {
                        Contents = "N" + i,
                        Location = At(random, i),
                        TextHeight = 3,
                    };
                    Put(note);
                    leader.Annotation = note.ObjectId;
                }
                else if (i % 4 == 2)
                {
                    var reference = new BlockReference(At(random, i), block);
                    Put(reference);
                    leader.Annotation = reference.ObjectId;
                }
                else if (i % 4 == 3)
                {
                    var frame = new FeatureControlFrame { Text = "{\\Fgdt;j}%%v0." + i };
                    frame.Location = At(random, i);
                    Put(frame);
                    leader.Annotation = frame.ObjectId;
                }

                var many = new MLeader();

                if (i % 5 == 0)
                {
                    ids.Add(Put(many));
                    many.ContentType = ContentType.MTextContent;
                    many.BlockContentId = block;
                    many.ContentType = ContentType.BlockContent;
                    many.BlockPosition = At(random, i) + new Vector3d(1500, 0, 0);
                    many.AddLeaderLine(At(random, i));
                }
                else
                {
                    many.MText = new MText
                    {
                        Contents = "M" + i,
                        Location = At(random, i) + new Vector3d(0, 2000, 0),
                        TextHeight = 2.5,
                    };
                    many.AddLeaderLine(At(random, i) + new Vector3d(0, 2000, 0));
                    ids.Add(Put(many));
                }
            }

            tr.Commit();
            return ids;
        }

        private void Change(Random random, List<ObjectId> ids, bool commit)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();

            for (int i = 0; i < ids.Count; i++)
            {
                var found = (Entity)tr.GetObject(ids[i], OpenMode.ForWrite);
                int at = i / 2;

                if (found is Leader leader)
                {
                    leader.SetVertexAt(0, At(random, at));
                    leader.Dimscale = 1 + (at % 3);
                    leader.Dimasz = at % 6;
                    leader.Dimclrd = Color.FromColorIndex(ColorMethod.ByAci, (short)(1 + (at % 6)));

                    if (at % 6 == 0)
                    {
                        leader.AppendVertex(At(random, at));
                        leader.RemoveLastVertex();
                    }

                    if (leader.Annotation != ObjectId.Null)
                    {
                        leader.EvaluateLeader();
                    }

                    if (at % 9 == 1)
                    {
                        leader.Annotation = ObjectId.Null;
                    }
                }
                else
                {
                    var many = (MLeader)found;
                    int line = many.AddLeaderLine(At(random, at) + new Vector3d(0, 2000, 0));
                    many.SetFirstVertex(line, At(random, at) + new Vector3d(0, 2100, 0));
                    many.MoveMLeader(new Vector3d(at % 5, at % 7, 0), MoveType.MoveAllPoints);
                    many.Scale = 1 + (at % 2);
                    many.ArrowSize = 2 + (at % 4);
                    many.LeaderLineColor = Color.FromColorIndex(ColorMethod.ByAci, (short)(1 + (at % 6)));

                    if (many.ContentType == ContentType.MTextContent)
                    {
                        many.TextLocation = At(random, at) + new Vector3d(0, 2200, 0);
                        many.TextHeight = 2 + (at % 3);
                    }

                    if (at % 4 == 0)
                    {
                        many.RemoveLeaderLine(line);
                    }
                }
            }

            if (commit)
            {
                tr.Commit();
            }
        }

        private string Read(List<ObjectId> ids)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            string F(Point3d p) => FormattableString.Invariant($"{p.X:F3},{p.Y:F3}");
            return string.Join(
                "\n",
                ids.Select(id =>
                    tr.GetObject(id, OpenMode.ForRead) switch
                    {
                        Leader l => "L "
                            + string.Join(" ", Enumerable.Range(0, l.NumVertices).Select(v => F(l.VertexAt(v))))
                            + " "
                            + l.AnnoType
                            + " "
                            + l.Dimscale.ToString(CultureInfo.InvariantCulture),
                        MLeader m => "M "
                            + m.ContentType
                            + " "
                            + m.LeaderLineCount
                            + " "
                            + string.Join(
                                " ",
                                m.GetLeaderIndexes()
                                    .Cast<int>()
                                    .SelectMany(k => m.GetLeaderLineIndexes(k).Cast<int>())
                                    .Select(k => F(m.GetFirstVertex(k)))
                            ),
                        _ => "?",
                    }
                )
            );
        }

        private ObjectId Block()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = "B" };
            ObjectId id = table.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            var round = new Circle(Point3d.Origin, Vector3d.ZAxis, 4);
            block.AppendEntity(round);
            tr.AddNewlyCreatedDBObject(round, true);
            tr.Commit();
            return id;
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void SixtyOfEachAreChangedTakenBackAndReadBack(int seed)
        {
            var random = new Random(seed);
            ObjectId block = Block();
            string empty = StateButTheSeed();
            List<ObjectId> ids = Make(random, block);
            string made = StateButTheSeed();
            string read = Read(ids);

            Change(random, ids, commit: false);
            Assert.Equal(read, Read(ids));
            Assert.Equal(made, StateButTheSeed());

            Change(random, ids, commit: true);
            string changed = StateButTheSeed();
            string after = Read(ids);
            Assert.NotEqual(made, changed);

            Assert.True(Document.Undo());
            Assert.Equal(made, StateButTheSeed());
            Assert.True(Document.Undo());
            Assert.Equal(empty, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.True(Document.Redo());
            Assert.Equal(changed, StateButTheSeed());
            Assert.Equal(after, Read(ids));

            string folder = Path.Combine(
                Path.GetTempPath(),
                "mgd-leaders-" + seed + "-" + Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                foreach (DwgVersion version in new[] { DwgVersion.AC1024, DwgVersion.AC1032 })
                {
                    foreach (bool dxf in new[] { false, true })
                    {
                        string file = Path.Combine(folder, version + (dxf ? ".dxf" : ".dwg"));

                        if (dxf)
                        {
                            Db.DxfOut(file, 16, version);
                        }
                        else
                        {
                            Db.SaveAs(file, version);
                        }

                        using var back = new Database(false, true);

                        if (dxf)
                        {
                            back.DxfIn(file, null);
                        }
                        else
                        {
                            back.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, false, null);
                        }

                        using Transaction tr = back.TransactionManager.StartTransaction();
                        List<DBObject> kept = Space(tr, back, OpenMode.ForRead)
                            .Cast<ObjectId>()
                            .Select(id => tr.GetObject(id, OpenMode.ForRead))
                            .ToList();
                        Assert.Equal(60, kept.OfType<Leader>().Count());
                        Assert.Equal(60, kept.OfType<MLeader>().Count());
                    }
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void SixtyDimensionsOfEachKindAreTakenBackAndDoneAgain()
        {
            var random = new Random(7);
            string empty = StateButTheSeed();
            var ids = new List<ObjectId>();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);

                for (int i = 0; i < 60; i++)
                {
                    Point3d a = At(random, i);
                    Point3d b = a + new Vector3d(random.Next(20, 90), random.Next(-30, 30), 0);
                    Point3d c = a + new Vector3d(random.Next(-30, 30), random.Next(40, 90), 0);
                    Dimension[] made =
                    {
                        new AlignedDimension(a, b, c, "", Db.Dimstyle),
                        new RadialDimension(a, b, 8, "", Db.Dimstyle),
                        new Point3AngularDimension(a, b, c, a + new Vector3d(20, 20, 0), "", Db.Dimstyle),
                        new OrdinateDimension(i % 2 == 0, b, c, "", ObjectId.Null),
                    };

                    foreach (Dimension d in made)
                    {
                        ids.Add(space.AppendEntity(d));
                        tr.AddNewlyCreatedDBObject(d, true);
                    }
                }

                tr.Commit();
            }

            string placed = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in ids)
                {
                    var d = (Dimension)tr.GetObject(id, OpenMode.ForWrite);
                    d.Dimtxt = 5;
                    d.TransformBy(Matrix3d.Rotation(0.4, Vector3d.ZAxis, Point3d.Origin));
                    d.RecomputeDimensionBlock(true);
                }

                tr.Commit();
            }

            string changed = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(placed, StateButTheSeed());
            Assert.True(Document.Undo());
            Assert.Equal(empty, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.True(Document.Redo());
            Assert.Equal(changed, StateButTheSeed());
        }
    }
}
