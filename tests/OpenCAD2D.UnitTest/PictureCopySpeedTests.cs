using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MIRROR of 1 000 dimensions drew the picture of each twice (it copied the original's and drew it anew over it), an
    /// associative ARRAYRECT found the box of its objects twice, and a copy of an OLE frame read the picture of the frame out of
    /// its binary again to be drawn. The times of the commands: 1 000 dimensions, 200 INSERTs of blocks of blocks, and the
    /// drawing of 100 copies of frames of 360 kilobytes. The array's time is a limit that guards against a slow array, as the
    /// array's other work takes most of it: that the box is found once is <see cref="ArrayKeepsBoxTests"/>'s.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PictureCopySpeedTests
    {
        /// <summary>A drawing of <paramref name="count"/> level dimensions, each on a picture block of its own.</summary>
        private static CadDocument Dimensions(int count, out List<string> handles)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension first = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            DxfDatabase database = document.Database;
            var made = new List<string>();

            document.ApplyEdit("dimensions", null, s =>
            {
                for (int i = 1; i < count; i++)
                {
                    var next = (DxfRotatedDimension)first.Clone();
                    next.TransformBy(GeoTransform3.Translation(new GeoVector3(0, 60.0 * i, 0)));
                    CadCommands.CopyPicture(database, next, first.DimBlock);
                    s.Append(document.ModelSpace, next);
                    made.Add(next.Handle);
                }
            });

            made.Insert(0, first.Handle);
            handles = made;
            return document;
        }

        /// <summary>A drawing of <paramref name="count"/> INSERTs of 20 blocks, each of 40 INSERTs of a block of 30 lines (a block of a block takes the longest to find the box of), turned about their points.</summary>
        private static CadDocument Inserts(int count, out List<string> handles)
        {
            var database = new DxfDatabase("AC1027");
            var blocks = new List<DxfBlockTableRecord>();

            for (int b = 0; b < 20; b++)
            {
                var inner = new DxfBlockTableRecord { Name = "I" + b };
                database.BlockTable.Add(inner);

                for (int i = 0; i < 30; i++)
                {
                    inner.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i + 1 + b, 2, 0)));
                }

                var block = new DxfBlockTableRecord { Name = "B" + b };
                database.BlockTable.Add(block);

                for (int i = 0; i < 40; i++)
                {
                    block.AppendEntity(
                        new DxfBlockReference(new GeoPoint3(i % 10 * 40, i / 10 * 5, 0), inner) { Rotation = i * 0.1 }
                    );
                }

                blocks.Add(block);
            }

            var made = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var insert = new DxfBlockReference(
                    new GeoPoint3(100.0 * (i % 50), 100.0 * (i / 50), 0),
                    blocks[i % 20]
                );
                database.ModelSpace.AppendEntity(insert);
                insert.Rotation = (i % 7) * 0.2;
                made.Add(insert.Handle);
            }

            handles = made;
            return CadDocument.From(database, "inserts.dxf");
        }

        /// <summary>A bitmap file of 24 bits, <paramref name="width"/> across and <paramref name="height"/> up, of one grey.</summary>
        private static byte[] Bitmap(int width, int height)
        {
            int row = (width * 3 + 3) & ~3;
            var file = new List<byte>(14 + 40 + row * height);
            file.AddRange(new byte[] { (byte)'B', (byte)'M' });
            file.AddRange(BitConverter.GetBytes(14 + 40 + row * height));
            file.AddRange(new byte[4]);
            file.AddRange(BitConverter.GetBytes(14 + 40));
            file.AddRange(BitConverter.GetBytes(40));
            file.AddRange(BitConverter.GetBytes(width));
            file.AddRange(BitConverter.GetBytes(height));
            file.AddRange(BitConverter.GetBytes((short)1));
            file.AddRange(BitConverter.GetBytes((short)24));
            file.AddRange(new byte[24]);

            for (int i = 0; i < row * height; i++)
            {
                file.Add((byte)(i % 251));
            }

            return file.ToArray();
        }

        /// <summary>A drawing of <paramref name="count"/> frames of a bitmap of 360 kilobytes, drawn once.</summary>
        private static CadDocument Frames(int count, out List<string> handles)
        {
            var database = new DxfDatabase("AC1027");
            byte[] picture = Bitmap(400, 300);
            var made = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var frame = new DxfOle2Frame(picture);
                database.ModelSpace.AppendEntity(frame);
                frame.Position3d = new DxfRectangle3d(
                    new GeoPoint3(100.0 * i, 40, 0),
                    new GeoPoint3(100.0 * i + 40, 40, 0),
                    new GeoPoint3(100.0 * i, 20, 0),
                    new GeoPoint3(100.0 * i + 40, 20, 0)
                );
                made.Add(frame.Handle);
            }

            handles = made;
            CadDocument document = CadDocument.From(database, "frames.dxf");
            document.GetDisplay(document.ModelSpace);
            return document;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void MirrorOfAThousandDimensions_TakesLessThanASecond()
        {
            SpeedGuard.AssertWithin(
                1.0,
                () =>
                {
                    CadDocument document = Dimensions(1000, out List<string> handles);
                    return (document, handles);
                },
                state =>
                {
                    CadCommandSession session = Session(state.document);
                    session.Tolerance = Tolerance.Default;
                    Run(session, "MIRROR", state.handles.ToArray(), Enter, P(-300, -100), P(-300, 100), "N");
                    Assert.False(session.IsRunning);
                    Assert.Equal(2000, All<DxfDimension>(state.document.ModelSpace).Count);
                },
                attempts: 3
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AnAssociativeArrayrectOfTwoHundredInserts_TakesLessThanThreeSeconds()
        {
            SpeedGuard.AssertWithin(
                3.0,
                () =>
                {
                    CadDocument document = Inserts(200, out List<string> handles);
                    return (document, handles);
                },
                state =>
                {
                    CadCommandSession session = Session(state.document);
                    session.Tolerance = Tolerance.Default;
                    Run(
                        session,
                        "ARRAYRECT",
                        state.handles.ToArray(),
                        Enter,
                        "COL",
                        "2",
                        Enter,
                        "R",
                        "1",
                        Enter,
                        Enter,
                        Enter
                    );
                    Assert.False(session.IsRunning);
                    Assert.Single(All<DxfBlockReference>(state.document.ModelSpace));
                },
                attempts: 3
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void CopyOfOneHundredFramesOfAThirdOfAMegabyteEach_IsDrawnInLessThanAThirdOfASecond()
        {
            SpeedGuard.AssertWithin(
                0.3,
                () =>
                {
                    CadDocument document = Frames(100, out List<string> handles);
                    CadCommandSession session = Session(document);
                    Run(session, "COPY", handles.ToArray(), Enter, P(0, 0), P(0, 100), Enter);
                    return document;
                },
                document =>
                {
                    Assert.Equal(200, document.GetDisplay(document.ModelSpace).Items.OfType<DisplayImage2>().Count());
                },
                attempts: 3
            );
        }
    }
}
