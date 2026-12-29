using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Texts and text styles as AutoCAD 2021 answers, measured; the boxes are those it gave for Arial 10 high.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class TextTests : Drawings
    {
        private ObjectId Arial(Transaction tr)
        {
            var table = (TextStyleTable)tr.GetObject(Db.TextStyleTableId, OpenMode.ForWrite);
            var style = new TextStyleTableRecord
            {
                Name = "Ar",
                Font = new FontDescriptor("Arial", false, false, 0, 34),
            };
            ObjectId id = table.Add(style);
            tr.AddNewlyCreatedDBObject(style, true);
            Assert.Equal("arial.ttf", style.FileName, ignoreCase: true);
            return id;
        }

        private DBText Text(Transaction tr, ObjectId style, AttachmentPoint justify)
        {
            var text = new DBText
            {
                TextString = "Hgx 12",
                Height = 10,
                Position = new Point3d(100, 100, 0),
            };
            text.TextStyleId = style;
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(text);
            tr.AddNewlyCreatedDBObject(text, true);

            if (justify != AttachmentPoint.BaseLeft)
            {
                text.Justify = justify;
                text.AlignmentPoint = new Point3d(100, 100, 0);
                text.AdjustAlignment(Db);
            }

            return text;
        }

        [Theory]
        [InlineData(AttachmentPoint.BaseLeft)]
        [InlineData(AttachmentPoint.MiddleCenter)]
        [InlineData(AttachmentPoint.TopRight)]
        public void TheBoxOfAText_IsOfItsWords(AttachmentPoint justify)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            DBText text = Text(tr, Arial(tr), justify);
            Extents3d box = text.GeometricExtents;
            double width = box.MaxPoint.X - box.MinPoint.X;

            Assert.InRange(width, 40.0, 50.0);
            Assert.InRange(box.MaxPoint.Y - box.MinPoint.Y, 12.0, 14.0);

            double left =
                justify == AttachmentPoint.BaseLeft ? 100.0
                : justify == AttachmentPoint.MiddleCenter ? 100.0 - (width / 2.0)
                : 100.0 - width;
            Assert.Equal(left, box.MinPoint.X, 0);
        }

        [Fact]
        public void TheAlignmentPointOfATextOnItsBaseline_IsNotSet()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            DBText text = Text(tr, Arial(tr), AttachmentPoint.BaseLeft);

            Assert.Equal(Point3d.Origin, text.AlignmentPoint);
            Assert.True(text.IsDefaultAlignment);
            Assert.Equal(
                Runtime.ErrorStatus.NotApplicable,
                Assert.Throws<Exception>(() => text.AlignmentPoint = new Point3d(1, 1, 0)).ErrorStatus
            );
            text.Justify = AttachmentPoint.BaseMid;
            Assert.True(text.IsDefaultAlignment);
            text.Oblique = -0.3;
            Assert.Equal((2 * Math.PI) - 0.3, text.Oblique, 9);
            Assert.Throws<Exception>(() => text.Oblique = 1.5);
            Assert.Throws<Exception>(() => text.Height = 0);
        }

        [Fact]
        public void AStyleGivenBeforeAppending_IsKept()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId arial = Arial(tr);
            DBText text = Text(tr, arial, AttachmentPoint.BaseLeft);
            var fresh = new DBText();

            Assert.Equal(arial, text.TextStyleId);
            Assert.Equal("Ar", text.TextStyleName);
            Assert.True(fresh.TextStyleId.IsNull);
            Assert.Equal(0.0, fresh.Height);
        }

        [Fact]
        public void AnMText_ReadsItsLines_ItsFrameAndItsFill()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var text = new MText
            {
                Location = new Point3d(10, 10, 0),
                TextHeight = 2,
                Width = 30,
                Contents = "Hello\nworld",
            };
            text.TextStyleId = Arial(tr);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(text);
            tr.AddNewlyCreatedDBObject(text, true);

            Assert.Equal("Hello\\Pworld", text.Contents);
            Assert.Equal("Hello\r\nworld", text.Text);
            Assert.True(text.ActualHeight > 4.0);
            Point3d[] corners = text.GetBoundingPoints().Cast<Point3d>().ToArray();
            Assert.Equal(new Point3d(10, 10, 0), corners[0]);
            Assert.Equal(new Point3d(40, 10, 0), corners[1]);
            Assert.Equal(10.0 - text.ActualHeight, corners[2].Y, 9);
            Assert.Equal(
                Runtime.ErrorStatus.NotApplicable,
                Assert.Throws<Exception>(() => text.BackgroundScaleFactor).ErrorStatus
            );
            text.BackgroundFill = true;
            Assert.True(text.UseBackgroundColor);
            Assert.Equal(
                Runtime.ErrorStatus.NotApplicable,
                Assert.Throws<Exception>(() => text.ColumnCount).ErrorStatus
            );
            Assert.Throws<Exception>(() => text.Attachment = AttachmentPoint.BaseLeft);
            Assert.Throws<Exception>(() => text.LineSpacingFactor = 5);
        }

        [Fact]
        public void AStyle_IsRenamed_AndTakesNoNameAnotherHas()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var style = (TextStyleTableRecord)tr.GetObject(Arial(tr), OpenMode.ForWrite);

            Assert.Equal("Arial", style.Font.TypeFace);
            Assert.Equal("(False,0,False,34,Arial)", style.Font.ToString());
            Assert.Throws<Exception>(() => style.Name = "Standard");
            Assert.Throws<Exception>(() => style.Name = "");
            style.Name = "Other";
            var table = (TextStyleTable)tr.GetObject(Db.TextStyleTableId, OpenMode.ForRead);
            Assert.True(table.Has("Other"));
            style.FileName = "txt";
            Assert.Equal(string.Empty, style.Font.TypeFace);
        }
    }
}
