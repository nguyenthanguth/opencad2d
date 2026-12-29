using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Color = OpenCAD2D.Colors.Color;
using ColorMethod = OpenCAD2D.Colors.ColorMethod;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Dimensions, their styles, leaders and multileaders, with what AutoCAD 2021 answered to the same calls
    /// (one source built twice).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DimensionTests : Drawings
    {
        // As AutoCAD's own drawings: Standard names a text style.
        public DimensionTests()
        {
            HostApplicationServices.WorkingDatabase = Db;
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (DimStyleTable)tr.GetObject(Db.DimStyleTableId, OpenMode.ForRead);
            var standard = (DimStyleTableRecord)tr.GetObject(table["Standard"], OpenMode.ForWrite);
            standard.Dimtxsty = Db.Textstyle;
            tr.Commit();
        }

        private static List<Func<Dimension>> Kinds(ObjectId style) =>
            new()
            {
                () =>
                    new AlignedDimension(
                        new Point3d(0, 0, 0),
                        new Point3d(100, 50, 0),
                        new Point3d(40, 80, 0),
                        "",
                        style
                    ),
                () =>
                    new RotatedDimension(
                        0.0,
                        new Point3d(0, 0, 0),
                        new Point3d(100, 50, 0),
                        new Point3d(40, 80, 0),
                        "",
                        style
                    ),
                () =>
                    new ArcDimension(
                        new Point3d(0, 0, 0),
                        new Point3d(50, 0, 0),
                        new Point3d(0, 50, 0),
                        new Point3d(45, 45, 0),
                        "",
                        style
                    ),
                () => new RadialDimension(new Point3d(0, 0, 0), new Point3d(30, 40, 0), 12.0, "", style),
                () =>
                    new RadialDimensionLarge(
                        new Point3d(0, 0, 0),
                        new Point3d(300, 400, 0),
                        new Point3d(150, 150, 0),
                        new Point3d(220, 260, 0),
                        Math.PI / 4,
                        "",
                        style
                    ),
                () => new DiametricDimension(new Point3d(30, 40, 0), new Point3d(-30, -40, 0), 12.0, "", style),
                () =>
                    new LineAngularDimension2(
                        new Point3d(0, 0, 0),
                        new Point3d(100, 0, 0),
                        new Point3d(0, 0, 0),
                        new Point3d(70, 70, 0),
                        new Point3d(50, 20, 0),
                        "",
                        style
                    ),
                () =>
                    new Point3AngularDimension(
                        new Point3d(0, 0, 0),
                        new Point3d(100, 0, 0),
                        new Point3d(70, 70, 0),
                        new Point3d(50, 20, 0),
                        "",
                        style
                    ),
                () => new OrdinateDimension(true, new Point3d(100, 50, 0), new Point3d(110, 80, 0), "", style),
            };

        private ObjectId Aligned(double length = 100) =>
            Append(
                Db,
                new AlignedDimension(
                    new Point3d(0, 0, 0),
                    new Point3d(length, 0, 0),
                    new Point3d(40, 20, 0),
                    "",
                    Db.Dimstyle
                )
            );

        private T Look<T>(ObjectId id, Func<Dimension, T> read)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return read((Dimension)tr.GetObject(id, OpenMode.ForRead));
        }

        private void Edit(ObjectId id, Action<Dimension> change, bool commit = true)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            change((Dimension)tr.GetObject(id, OpenMode.ForWrite));

            if (commit)
            {
                tr.Commit();
            }
        }

        private string Words(ObjectId id) =>
            Look(id, d =>
                string.Join(
                    "|",
                    ((DxfBlockTableRecord)d.DimBlockId.Database.Find((ulong)d.DimBlockId.Handle.Value))
                        .Where(e => !e.IsErased)
                        .OfType<DxfMText>()
                        .Select(t => t.Contents)
                )
            );

        private static void Has(Action code, ErrorStatus status) =>
            Assert.Equal(status, Assert.Throws<Exception>(code).ErrorStatus);

        [Fact]
        public void EveryKind_IsDrawnByItsOwnBlockWhenItIsCommitted()
        {
            double[] measured = { 111.803398875, 100, 78.53981634, 50, 500, 100, 0.785398163, 0.785398163, 100 };
            int at = 0;

            foreach (Func<Dimension> make in Kinds(Db.Dimstyle))
            {
                Dimension dimension = make();
                Assert.Equal(measured[at++], dimension.Measurement, 6);
                Assert.True(dimension.DimBlockId.IsNull);

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    Space(tr, Db, OpenMode.ForWrite).AppendEntity(dimension);
                    tr.AddNewlyCreatedDBObject(dimension, true);
                    Assert.True(dimension.DimBlockId.IsNull);
                    tr.Commit();
                }

                ObjectId id = dimension.ObjectId;
                Assert.False(Look(id, d => d.DimBlockId.IsNull));
                Assert.NotEmpty(Words(id));
                Extents3d box = Look(id, d => d.GeometricExtents);
                Assert.True(box.MaxPoint.X > box.MinPoint.X);
            }
        }

        [Fact]
        public void APointMoved_TheWordsAreDrawnAgainAtCommit()
        {
            ObjectId id = Aligned();
            Edit(id, d => ((AlignedDimension)d).XLine2Point = new Point3d(200, 0, 0));
            Assert.Equal(100, Look(id, d => d.TextPosition).X, 8);
            Assert.Contains("200", Words(id));
            Edit(id, d => d.DimensionText = "<> mm");
            Assert.Contains("mm", Words(id));
        }

        [Fact]
        public void TheLinePoint_GoesToTheFootOfTheSecondExtensionLine()
        {
            ObjectId id = Aligned();
            Assert.Equal(new Point3d(100, 20, 0), Look(id, d => ((AlignedDimension)d).DimLinePoint));
        }

        [Fact]
        public void TheVariables_RefuseAsAutoCadRefuses()
        {
            var d = new AlignedDimension();
            Has(() => d.Dimdec = 9, ErrorStatus.MustBe0to8);
            Has(() => d.Dimtxt = 0, ErrorStatus.MustBePositive);
            Has(() => d.Dimasz = -1, ErrorStatus.MustBeNonNegative);
            Has(() => d.Dimlfac = 0, ErrorStatus.MustBeNonZero);
            Has(() => d.Dimzin = 16, ErrorStatus.MustBe1to15);
            Has(() => d.Dimlunit = 7, ErrorStatus.MustBe1to6);
            Has(() => d.Dimlwd = LineWeight.ByDIPs, ErrorStatus.BadLineWeightValue);
            Has(() => d.Normal = default, ErrorStatus.DegenerateGeometry);
            d.Dimatfit = 70000;
            Assert.Equal(70000, d.Dimatfit);
            var style = new DimStyleTableRecord();
            Has(() => style.Dimatfit = 4, ErrorStatus.MustBe0to3);
        }

        [Fact]
        public void TheWords_AreAutoCadsForEachKind()
        {
            ObjectId style = Db.Dimstyle;

            // As AutoCAD's own Standard, measured: this drawing's Standard is metric, with a comma and no zeros.
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var standard = (DimStyleTableRecord)tr.GetObject(style, OpenMode.ForWrite);
                standard.Dimzin = 0;
                standard.Dimdec = 4;
                standard.Dimdsep = '.';
                standard.Dimadec = 0;
                tr.Commit();
            }

            Func<Dimension>[] make = Kinds(style).ToArray();
            Assert.Equal(@"\A1;R50.0000", make[3]().FormatMeasurement(50, ""));
            Assert.Equal(@"\A1;∅100.0000", make[5]().FormatMeasurement(100, ""));
            Assert.Equal(@"\A1;45\U+00B0", make[7]().FormatMeasurement(Math.PI / 4, ""));
            Assert.Equal(@"\A1;x12.3457y", make[0]().FormatMeasurement(12.34567, "x<>y"));
            Assert.Equal(" ", make[0]().FormatMeasurement(12.34567, " "));
        }

        [Fact]
        public void AStyleMadeByTheTool_IsGivenAndItsOverrideKept()
        {
            ObjectId made;
            ObjectId id = Aligned();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var table = (DimStyleTable)tr.GetObject(Db.DimStyleTableId, OpenMode.ForWrite);
                var style = new DimStyleTableRecord
                {
                    Name = "T1",
                    Dimasz = 7,
                    Dimtxt = 5,
                    Dimdec = 1,
                };
                made = table.Add(style);
                tr.AddNewlyCreatedDBObject(style, true);
                tr.Commit();
                Assert.False(style.Dimtxsty.IsNull);
            }

            Edit(id, d => d.DimensionStyle = made);
            Assert.Equal("T1", Look(id, d => d.DimensionStyleName));
            Assert.Equal(7, Look(id, d => d.Dimasz));
            Assert.Contains("100", Words(id));
            Edit(id, d => d.Dimscale = 10);
            Assert.Equal(10, Look(id, d => d.Dimscale));
            Assert.Equal(made, Look(id, d => d.DimensionStyle));
            Assert.Equal(10, Look(id, d => d.GetDimstyleData().Dimscale));
        }

        [Fact]
        public void TheCurrentStyleAndTheVariables_AreReadAndWrittenAsData()
        {
            DimStyleTableRecord data = Db.GetDimstyleData();
            Assert.Equal(string.Empty, data.Name);
            data.Dimasz = 2.5;
            Db.SetDimstyleData(data);
            Assert.Equal(2.5, Db.Dimasz);
            Assert.Equal(Db.Dimstyle, Db.GetDimensionStyleParentId(Db.Dimstyle));
            Assert.Equal(
                Db.Dimstyle,
                Db.GetDimensionStyleChildId(RXObject.GetClass(typeof(RadialDimension)), Db.Dimstyle)
            );
        }

        [Fact]
        public void ColourOfRedGreenAndBlue_IsKeptAsTheIndexOnADimension()
        {
            ObjectId id = Aligned();
            Edit(id, d => d.Dimclrd = Color.FromRgb(10, 20, 30));
            Color kept = Look(id, d => d.Dimclrd);
            Assert.Equal(ColorMethod.ByAci, kept.ColorMethod);
            Assert.Equal(168, kept.ColorIndex);
        }

        [Fact]
        public void UndoRedoAndAbort_TakeThePictureBackWithTheDimension()
        {
            ObjectId id = Aligned();
            string drawn = Words(id);
            Edit(id, d => ((AlignedDimension)d).XLine2Point = new Point3d(200, 0, 0), commit: false);
            Assert.Equal(drawn, Words(id));
            string before = StateButTheSeed();
            Edit(id, d => ((AlignedDimension)d).XLine2Point = new Point3d(200, 0, 0));
            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.Equal(drawn, Words(id));
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
            Assert.True(Document.Undo());
            Assert.True(Document.Undo());
            Assert.Empty(Entities());
        }

        [Fact]
        public void CopyTransformAndExplode_KeepTheDimension()
        {
            ObjectId id = Aligned();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var d = (AlignedDimension)tr.GetObject(id, OpenMode.ForWrite);
            var copy = (AlignedDimension)d.GetTransformedCopy(Matrix3d.Scaling(2, Point3d.Origin));
            Assert.Equal(200, copy.Measurement, 8);
            var pieces = new DBObjectCollection();
            d.Explode(pieces);
            Assert.Contains(pieces.Cast<DBObject>(), p => p is Line);
            d.TransformBy(Matrix3d.Displacement(new Vector3d(0, 10, 0)));
            Assert.Equal(new Point3d(100, 10, 0), d.XLine2Point);
            var met = new Point3dCollection();
            d.IntersectWith(
                new Line(new Point3d(50, -100, 0), new Point3d(50, 100, 0)),
                Intersect.OnBothOperands,
                met,
                IntPtr.Zero,
                IntPtr.Zero
            );
            Assert.Contains(met.Cast<Point3d>(), p => Math.Abs(p.Y - 30) < 1e-8);
            tr.Commit();
        }

        [Theory]
        [InlineData(DwgVersion.AC1015, false)]
        [InlineData(DwgVersion.AC1024, false)]
        [InlineData(DwgVersion.AC1032, false)]
        [InlineData(DwgVersion.AC1015, true)]
        [InlineData(DwgVersion.AC1024, true)]
        [InlineData(DwgVersion.AC1032, true)]
        public void Saved_EveryKindIsReadBack(DwgVersion version, bool dxf)
        {
            foreach (Func<Dimension> make in Kinds(Db.Dimstyle))
            {
                Append(Db, make());
            }

            var leader = new Leader();
            leader.AppendVertex(new Point3d(0, 0, 0));
            leader.AppendVertex(new Point3d(10, 10, 0));
            Append(Db, leader);
            Append(
                Db,
                new FeatureControlFrame("{\\Fgdt;j}%%v0.5", new Point3d(20, 20, 0), Vector3d.ZAxis, Vector3d.XAxis)
            );

            string file = Path.Combine(Path.GetTempPath(), $"m11-{Guid.NewGuid():N}.{(dxf ? "dxf" : "dwg")}");

            try
            {
                if (dxf)
                {
                    Db.DxfOut(file, 16, version);
                }
                else
                {
                    Db.SaveAs(file, version);
                }

                using var read = new Database(false, true);

                if (dxf)
                {
                    read.DxfIn(file, null);
                }
                else
                {
                    read.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, true, null);
                }

                using Transaction tr = read.TransactionManager.StartTransaction();
                DBObject[] back = Space(tr, read, OpenMode.ForRead)
                    .Cast<ObjectId>()
                    .Select(i => tr.GetObject(i, OpenMode.ForRead))
                    .ToArray();

                // R2000 has no class for an arc length or a jogged radius, which are written as AutoCAD writes them there.
                if (version != DwgVersion.AC1015)
                {
                    Assert.Equal(9, back.OfType<Dimension>().Count());
                    Assert.Equal(
                        new[] { 111.803399, 100 },
                        back.OfType<Dimension>().Take(2).Select(d => Math.Round(d.Measurement, 6))
                    );
                }

                Assert.Single(back.OfType<Leader>());
                Assert.Single(back.OfType<FeatureControlFrame>());
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void ALeader_HasItsVerticesAsAutoCadCountsThem()
        {
            var leader = new Leader();
            Assert.True(leader.AppendVertex(new Point3d(0, 0, 0)));
            Assert.False(leader.AppendVertex(new Point3d(0, 0, 0)));
            leader.AppendVertex(new Point3d(10, 10, 0));
            leader.AppendVertex(new Point3d(30, 10, 5));
            Assert.Equal(3, leader.NumVertices);
            Assert.Equal(new Point3d(30, 10, 0), leader.LastVertex);
            Assert.True(leader.SetVertexAt(9, new Point3d(1, 1, 0)));
            Assert.Equal(default, leader.VertexAt(9));
            ObjectId id = Append(Db, leader);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (Leader)tr.GetObject(id, OpenMode.ForRead);
            var pieces = new DBObjectCollection();
            read.Explode(pieces);
            Assert.IsType<Polyline>(Assert.Single(pieces.Cast<DBObject>()));
        }

        [Fact]
        public void AMultileader_WithALineIsAppendedAndItsVerticesMoved()
        {
            var leader = new MLeader();
            int side = leader.AddLeader();
            int line = leader.AddLeaderLine(side);
            leader.AddFirstVertex(line, new Point3d(0, 0, 0));
            leader.AddLastVertex(line, new Point3d(10, 10, 0));
            ObjectId id = Append(Db, leader);
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var m = (MLeader)tr.GetObject(id, OpenMode.ForWrite);
                Assert.Equal(1, m.LeaderLineCount);
                m.SetFirstVertex(line, new Point3d(2, 2, 0));
                Has(() => m.GetFirstVertex(7), ErrorStatus.InvalidIndex);
                tr.Commit();
            }

            using Transaction look = Db.TransactionManager.StartTransaction();
            var read = (MLeader)look.GetObject(id, OpenMode.ForRead);
            Assert.Equal(new Point3d(2, 2, 0), read.GetFirstVertex(line));
        }

        [Fact]
        public void AMultileaderStyle_IsPostedUnderItsName()
        {
            var style = new MLeaderStyle();
            Has(() => _ = style.Name, ErrorStatus.OwnerNotSet);
            ObjectId id = style.PostMLeaderStyleToDb(Db, "S1");
            Has(() => new MLeaderStyle().PostMLeaderStyleToDb(Db, "S1"), ErrorStatus.DuplicateKey);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (MLeaderStyle)tr.GetObject(id, OpenMode.ForWrite);
            Assert.Equal("S1", read.Name);
            read.Name = "S2";
            Assert.Equal("S2", read.Name);
        }

        [Fact]
        public void ARowOfRotatedDimensionsAlongAPolyline_IsOneUndoStep()
        {
            var points = new[] { new Point3d(0, 0, 0), new Point3d(100, 0, 0), new Point3d(100, 80, 0) };

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);

                for (int i = 0; i + 1 < points.Length; i++)
                {
                    var d = new AlignedDimension(
                        points[i],
                        points[i + 1],
                        points[i] + new Vector3d(-15, -15, 0),
                        "<> mm",
                        Db.Dimstyle
                    )
                    {
                        Layer = "0",
                    };
                    space.AppendEntity(d);
                    tr.AddNewlyCreatedDBObject(d, true);
                }

                tr.Commit();
            }

            Assert.Equal(2, Entities().Count);
            Assert.True(Document.Undo());
            Assert.Empty(Entities());
        }
    }
}
