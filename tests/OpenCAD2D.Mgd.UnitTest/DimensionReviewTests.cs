using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Color = OpenCAD2D.Colors.Color;
using ColorMethod = OpenCAD2D.Colors.ColorMethod;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the review of the dimensions and leaders found, with what AutoCAD 2021 answered to the same calls.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DimensionReviewTests : Drawings
    {
        public DimensionReviewTests()
        {
            HostApplicationServices.WorkingDatabase = Db;
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (DimStyleTable)tr.GetObject(Db.DimStyleTableId, OpenMode.ForWrite);
            var standard = (DimStyleTableRecord)tr.GetObject(table["Standard"], OpenMode.ForWrite);
            standard.Dimtxsty = Db.Textstyle;
            var tool = new DimStyleTableRecord
            {
                Name = "TOOL",
                Dimasz = 2.0,
                Dimtxt = 3.0,
                Dimdec = 1,
                Dimpost = "<> u",
                Dimjogang = 0.6,
                Dimtxsty = Db.Textstyle,
            };
            table.Add(tool);
            tr.AddNewlyCreatedDBObject(tool, true);
            tr.Commit();
        }

        private ObjectId Style(string name)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return ((DimStyleTable)tr.GetObject(Db.DimStyleTableId, OpenMode.ForRead))[name];
        }

        private AlignedDimension Aligned(ObjectId style, double y = 0.0) =>
            new(new Point3d(0, y, 0), new Point3d(100, y, 0), new Point3d(0, y + 30, 0), "", style);

        private T Open<T>(ObjectId id)
            where T : DBObject => Read<T>(Db, id, x => x);

        private static string Words(Database db, Dimension dimension)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var block = (BlockTableRecord)tr.GetObject(dimension.DimBlockId, OpenMode.ForRead);
            return block
                .Cast<ObjectId>()
                .Select(id => tr.GetObject(id, OpenMode.ForRead))
                .OfType<MText>()
                .Single()
                .Contents;
        }

        private int Pictures() => Document.Database.BlockTable.Count(b => b.Name.StartsWith("*D"));

        [Fact]
        public void WhatIsWrittenOnADimensionOfTheNullStyleBeforeItIsAppendedIsKept()
        {
            Db.Dimscale = 3;
            Db.Dimasz = 7;
            AlignedDimension d = Aligned(ObjectId.Null);
            Assert.Equal((3.0, 7.0), (d.Dimscale, d.Dimasz));
            d.Dimtxt = 9;
            d.Dimclrt = Color.FromColorIndex(ColorMethod.ByAci, 1);

            ObjectId id = Append(Db, d);

            var saved = Open<AlignedDimension>(id);
            Assert.Equal((3.0, 7.0, 9.0, 1), (saved.Dimscale, saved.Dimasz, saved.Dimtxt, saved.Dimclrt.ColorIndex));
        }

        [Fact]
        public void ADimensionInNoDrawingReadsTheValuesOfItsStyleAndKeepsNoOverrideOfThem()
        {
            AlignedDimension given = Aligned(Style("TOOL"));
            AlignedDimension restyled = Aligned(Style("Standard"), 100);
            restyled.DimensionStyle = Style("TOOL");

            foreach (AlignedDimension d in new[] { given, restyled })
            {
                Assert.Equal((2.0, 3.0, 1, "<> u"), (d.Dimasz, d.Dimtxt, d.Dimdec, d.Dimpost));
                Assert.Equal("\\A1;100.0 u", d.FormatMeasurement(100, ""));
            }

            given.Dimdec = 4;
            Append(Db, given);
            Append(Db, restyled);

            // What the style says itself is no override of the dimension, as AutoCAD 2021 writes it.
            var own = (DxfDimension)Document.Database.ModelSpace.First(e => e is DxfDimension);
            own.SetFromStyle();
            Assert.Equal(1, own.Dimdec);
            var other = (DxfDimension)Document.Database.ModelSpace.Last(e => e is DxfDimension);
            Assert.DoesNotContain(other.XData ?? new List<DxfTypedValue>(), v => v.Value == "DSTYLE");
        }

        [Fact]
        public void ACloneInADrawingReadsItsStyle()
        {
            ObjectId id = Append(Db, Aligned(Style("TOOL")));

            var copy = (AlignedDimension)Open<AlignedDimension>(id).Clone();

            Assert.Equal((2.0, 1, "<> u"), (copy.Dimasz, copy.Dimdec, copy.Dimpost));
        }

        [Fact]
        public void TheJogAngleIsDimjogangAndAnAngleOfNoJogIsPassedOver()
        {
            var jog = new RadialDimensionLarge(
                new Point3d(0, 0, 0),
                new Point3d(300, 400, 0),
                new Point3d(150, 150, 0),
                new Point3d(220, 260, 0),
                1.0,
                "",
                Style("TOOL")
            );
            Assert.Equal((1.0, 1.0), (jog.JogAngle, jog.Dimjogang));

            foreach (double none in new[] { -1.0, 0.0, 2.0, 7.0 })
            {
                jog.JogAngle = none;
                Assert.Equal(1.0, jog.JogAngle);
            }

            jog.JogAngle = Math.PI / 4;
            ObjectId id = Append(Db, jog);
            var saved = Open<RadialDimensionLarge>(id);
            Assert.Equal(Math.PI / 4, saved.JogAngle, 9);

            // AutoCAD 2021 writes the words half way from the point measured to the far end of the jog.
            Assert.True(
                saved.TextPosition.DistanceTo(new Point3d(245.946, 327.928, 0)) < 0.15,
                $"{saved.TextPosition}"
            );
            Assert.Equal(0.0, ((DxfRadialDimensionLarge)Document.Database.ModelSpace.Last()).JogAngle);
        }

        [Fact]
        public void ThePointsOfADimensionInATiltedPlaneArePlacedInItsPlane()
        {
            Matrix3d tilt = Matrix3d.Rotation(0.7, Vector3d.XAxis, Point3d.Origin);
            var aligned = new AlignedDimension(
                new Point3d(0, 0, 0),
                new Point3d(100, 40, 0),
                new Point3d(20, 90, 0),
                "",
                Style("Standard")
            )
            {
                Oblique = 1.2,
            };
            var angle = new Point3AngularDimension(
                new Point3d(0, 0, 0),
                new Point3d(100, 0, 0),
                new Point3d(70, 70, 0),
                new Point3d(50, 20, 0),
                "",
                Style("Standard")
            );
            aligned.TransformBy(tilt);
            angle.TransformBy(tilt);

            var line = Open<AlignedDimension>(Append(Db, aligned));
            var arc = Open<Point3AngularDimension>(Append(Db, angle));

            Assert.True(
                line.DimLinePoint.DistanceTo(new Point3d(99.207, 93.068, 78.39)) < 0.01,
                $"{line.DimLinePoint}"
            );
            Assert.True(arc.ArcPoint.DistanceTo(new Point3d(52.017, 10.66, 8.979)) < 0.01, $"{arc.ArcPoint}");
        }

        [Fact]
        public void TheWordsOfAMultileaderAndOfItsStyleAreCopies()
        {
            var leader = new MLeader();
            Assert.Throws<InvalidOperationException>(() =>
                _ = new MLeaderStyle().DefaultMText is null ? null : NoWords()
            );
            var words = new MText
            {
                Contents = "PART 1",
                Location = new Point3d(60, 40, 0),
                TextHeight = 3,
            };
            leader.MText = words;
            words.Contents = "CHANGED";
            MText read = leader.MText;
            read.Contents = "OTHER";
            Assert.Equal(("PART 1", 3.0), (leader.MText.Contents, leader.MText.TextHeight));
            Assert.Equal(new Point3d(60, 40, 0), leader.TextLocation);
            Assert.Equal(0, leader.AddLeaderLine(new Point3d(10, 10, 0)));
            ObjectId id = Append(Db, leader);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var saved = (MLeader)tr.GetObject(id, OpenMode.ForWrite);
                MText edited = saved.MText;
                edited.Contents = "EDITED";
                saved.MText = edited;
                tr.Commit();
            }

            Assert.Equal("EDITED", Open<MLeader>(id).MText.Contents);

            var style = new MLeaderStyle { TextHeight = 5 };
            Assert.Equal(("", 5.0), (style.DefaultMText.Contents, style.DefaultMText.TextHeight));
            style.DefaultMText = new MText { Contents = "DEF" };
            Assert.Equal(("DEF", 5.0), (style.DefaultMText.Contents, style.DefaultMText.TextHeight));

            MText NoWords() => new MLeader { ContentType = ContentType.NoneContent }.MText;
        }

        [Fact]
        public void TheAttributesOfAMultileadersBlockAreReadWhereTheBlockPlacesThem()
        {
            ObjectId block,
                attribute,
                circle,
                id;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                var tag = new BlockTableRecord { Name = "TAG" };
                block = table.Add(tag);
                tr.AddNewlyCreatedDBObject(tag, true);
                var round = new Circle(Point3d.Origin, Vector3d.ZAxis, 5);
                circle = tag.AppendEntity(round);
                tr.AddNewlyCreatedDBObject(round, true);
                var definition = new AttributeDefinition(new Point3d(3, 4, 0), "DEF", "NO", "Number?", Db.Textstyle)
                {
                    Height = 2.5,
                };
                attribute = tag.AppendEntity(definition);
                tr.AddNewlyCreatedDBObject(definition, true);
                tr.Commit();
            }

            var leader = new MLeader { MText = new MText { Contents = "x" } };
            leader.AddLeaderLine(new Point3d(10, 210, 0));
            id = Append(Db, leader);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var saved = (MLeader)tr.GetObject(id, OpenMode.ForWrite);
                Assert.Equal(
                    ErrorStatus.NullObjectId,
                    Assert.Throws<Exception>(() => saved.GetBlockAttribute(attribute)).ErrorStatus
                );
                saved.BlockContentId = block;
                saved.ContentType = ContentType.BlockContent;
                saved.BlockPosition = new Point3d(60, 240, 0);

                AttributeReference read = saved.GetBlockAttribute(attribute);
                Assert.Equal(("DEF", "NO", 2.5), (read.TextString, read.Tag, read.Height));
                Assert.True(read.Position.DistanceTo(saved.BlockPosition + new Vector3d(3, 4, 0)) < 1e-6);

                saved.SetBlockAttribute(attribute, new AttributeReference(Point3d.Origin, "A77", "X", Db.Textstyle));
                saved.BlockScale = new Scale3d(2);
                saved.BlockRotation = Math.PI / 2;
                read = saved.GetBlockAttribute(attribute);
                Assert.Equal(("A77", "NO", 5.0), (read.TextString, read.Tag, read.Height));
                Assert.True(read.Position.DistanceTo(saved.BlockPosition + new Vector3d(-8, 6, 0)) < 1e-6);

                Assert.Equal(
                    ErrorStatus.KeyNotFound,
                    Assert.Throws<Exception>(() => saved.GetBlockAttribute(circle)).ErrorStatus
                );
                Assert.Equal(
                    ErrorStatus.InvalidInput,
                    Assert.Throws<Exception>(() => saved.GetBlockAttribute(ObjectId.Null)).ErrorStatus
                );
                tr.Commit();
            }
        }

        [Fact]
        public void TheFieldOfADimensionsWordsGoesToATextAndBack()
        {
            var note = new MText { Contents = "n" };
            var other = new MText { Contents = "o" };
            ObjectId noteId = Append(Db, note);
            ObjectId otherId = Append(Db, other);
            ObjectId id = Append(Db, Aligned(Style("TOOL")));
            ErrorStatus Refused(Action act) => Assert.Throws<Exception>(act).ErrorStatus;

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var from = (MText)tr.GetObject(noteId, OpenMode.ForWrite);
            var to = (MText)tr.GetObject(otherId, OpenMode.ForWrite);
            var dimension = (Dimension)tr.GetObject(id, OpenMode.ForWrite);
            Assert.Equal(ErrorStatus.KeyNotFound, Refused(() => dimension.FieldToMText(to)));
            Assert.Equal(ErrorStatus.KeyNotFound, Refused(() => dimension.FieldFromMText(from)));
            Assert.Equal(ErrorStatus.NotApplicable, Refused(dimension.RemoveTextField));

            var field = new Field("%<\\AcExpr 1+1>%", false);
            field.Evaluate();
            from.SetField(field);
            tr.AddNewlyCreatedDBObject(field, true);
            dimension.FieldFromMText(from);
            Assert.True(dimension.HasFields);
            Assert.Equal(from.Contents, dimension.DimensionText);
            dimension.FieldToMText(to);
            Assert.True(to.HasFields);
            Assert.Equal(from.Contents, to.Contents);
            Assert.Equal(ErrorStatus.NoDatabase, Refused(() => dimension.FieldToMText(new MText())));
            dimension.RemoveTextField();
            Assert.False(dimension.HasFields);
            Assert.Equal(from.Contents, dimension.DimensionText);
        }

        [Fact]
        public void AnOuterAbortTakesBackWhatInnerTransactionsDrewAndAnInnerAbortKeepsTheOutersWork()
        {
            ObjectId id = Append(Db, Aligned(Style("TOOL")));
            byte[] before = State();
            int pictures = Pictures();

            using (Transaction outer = Db.TransactionManager.StartTransaction())
            {
                using (Transaction inner = Db.TransactionManager.StartTransaction())
                {
                    var added = Aligned(Style("TOOL"), 200);
                    Space(inner, Db, OpenMode.ForWrite).AppendEntity(added);
                    inner.AddNewlyCreatedDBObject(added, true);
                    var changed = (AlignedDimension)inner.GetObject(id, OpenMode.ForWrite);
                    changed.XLine2Point = new Point3d(60, 0, 0);
                    changed.RecomputeDimensionBlock(true);
                    inner.Commit();
                }
            }

            Assert.Equal(pictures, Pictures());
            Assert.Equal("\\A1;100.0 u", Words(Db, Open<AlignedDimension>(id)));

            using (Transaction outer = Db.TransactionManager.StartTransaction())
            {
                var changed = (AlignedDimension)outer.GetObject(id, OpenMode.ForWrite);
                changed.XLine2Point = new Point3d(40, 0, 0);

                using (Transaction inner = Db.TransactionManager.StartTransaction())
                {
                    var again = (AlignedDimension)inner.GetObject(id, OpenMode.ForWrite);
                    again.XLine2Point = new Point3d(90, 0, 0);
                    again.RecomputeDimensionBlock(true);
                }

                outer.Commit();
            }

            Assert.Equal("\\A1;40.0 u", Words(Db, Open<AlignedDimension>(id)));
        }

        [Fact]
        public void ADimensionThatDrawsWithAnothersPictureGetsItsOwnAsItIsDrawn()
        {
            ObjectId one = Append(Db, Aligned(Style("TOOL")));
            ObjectId two = Append(Db, Aligned(Style("TOOL"), 100));
            ObjectId three = Append(Db, Aligned(Style("TOOL"), 200));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ObjectId shared = ((Dimension)tr.GetObject(one, OpenMode.ForRead)).DimBlockId;
                var second = (AlignedDimension)tr.GetObject(two, OpenMode.ForWrite);
                second.DimBlockId = shared;
                second.XLine2Point = new Point3d(60, 100, 0);
                second.RecomputeDimensionBlock(true);
                var third = (AlignedDimension)tr.GetObject(three, OpenMode.ForWrite);
                third.XLine2Point = new Point3d(70, 200, 0);
                third.RecomputeDimensionBlock(true);
                third.DimBlockId = shared;
                third.RecomputeDimensionBlock(true);
                tr.Commit();
            }

            Assert.Equal("\\A1;100.0 u", Words(Db, Open<AlignedDimension>(one)));
            Assert.Equal("\\A1;60.0 u", Words(Db, Open<AlignedDimension>(two)));
            Assert.Equal("\\A1;70.0 u", Words(Db, Open<AlignedDimension>(three)));
        }

        [Fact]
        public void ClonesAppendedToAnotherDrawingAndDrawingsWithNoWorkingOneAreDrawn()
        {
            ObjectId id = Append(Db, Aligned(Style("TOOL")));
            var clone = (AlignedDimension)Open<AlignedDimension>(id).Clone();

            foreach (bool working in new[] { true, false })
            {
                HostApplicationServices.WorkingDatabase = working ? Db : null;
                using var other = new Database(true, true);
                var made = new AlignedDimension(
                    new Point3d(0, 0, 0),
                    new Point3d(50, 0, 0),
                    new Point3d(0, 30, 0),
                    "",
                    ObjectId.Null
                );
                var copied = (AlignedDimension)clone.Clone();
                Append(other, made);
                Append(other, copied);

                Assert.NotEqual(made.DimBlockId, copied.DimBlockId);
                Assert.Contains("50", Words(other, Read<AlignedDimension>(other, made.ObjectId, x => x)));
                Assert.Contains("100", Words(other, Read<AlignedDimension>(other, copied.ObjectId, x => x)));
            }

            HostApplicationServices.WorkingDatabase = Db;
        }

        [Theory]
        [InlineData('\n')]
        [InlineData('\0')]
        public void ADimensionNoPictureCanBeDrawnForDoesNotFailTheCommit(char separator)
        {
            ObjectId one = Append(Db, Aligned(Style("TOOL")));
            ObjectId bad;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var changed = (AlignedDimension)tr.GetObject(one, OpenMode.ForWrite);
                changed.XLine2Point = new Point3d(60, 0, 0);
                var odd = Aligned(Style("TOOL"), 100);
                odd.Dimdsep = separator;
                bad = Space(tr, Db, OpenMode.ForWrite).AppendEntity(odd);
                tr.AddNewlyCreatedDBObject(odd, true);
                tr.Commit();
            }

            Assert.Equal("\\A1;60.0 u", Words(Db, Open<AlignedDimension>(one)));
            Assert.NotNull(Open<AlignedDimension>(bad));
            Assert.Equal(0, Db.TransactionManager.NumberOfActiveTransactions);
        }

        // Every kind with points that fall together, lines that are parallel and sizes near nought or huge.
        [Fact]
        public void DegenerateDimensionsAreCommittedAndReadBack()
        {
            ObjectId style = Style("TOOL");
            var o = Point3d.Origin;
            var x = new Point3d(100, 0, 0);
            var near = new Point3d(1e-9, 0, 0);
            var far = new Point3d(1e9, 1e9, 0);
            var made = new List<Func<Dimension>>();

            foreach (Point3d second in new[] { o, near, x, far })
            {
                foreach (Point3d place in new[] { o, x, new Point3d(0, 30, 0) })
                {
                    made.Add(() => new AlignedDimension(o, second, place, "", style));
                    made.Add(() => new RotatedDimension(Math.PI / 2, o, second, place, "", style));
                    made.Add(() => new ArcDimension(o, x, second, place, "", style));
                    made.Add(() => new RadialDimension(o, second, 0.0, "", style));
                    made.Add(() => new RadialDimensionLarge(o, second, place, place, 0.7, "", style));
                    made.Add(() => new DiametricDimension(o, second, -5.0, "", style));
                    made.Add(() => new LineAngularDimension2(o, second, o, x, place, "", style));
                    made.Add(() => new Point3AngularDimension(o, second, x, place, "", style));
                    made.Add(() => new OrdinateDimension(true, second, place, "", style));
                }
            }

            int appended = 0;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);

                foreach (Func<Dimension> make in made)
                {
                    Dimension dimension;

                    try
                    {
                        dimension = make();
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    space.AppendEntity(dimension);
                    tr.AddNewlyCreatedDBObject(dimension, true);
                    appended++;
                }

                tr.Commit();
            }

            Assert.True(appended > 90, $"{appended}");
            Assert.Equal(appended, Document.Database.ModelSpace.OfType<DxfDimension>().Count());

            foreach (string format in new[] { "AC1024", "AC1032" })
            {
                using var saved = new System.IO.MemoryStream();
                Document.Database.Save(saved);
                Assert.True(saved.Length > 0, format);
            }
        }
    }
}
