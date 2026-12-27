using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MIRROR with MIRRTEXT 0 of words the review of C16 found left unreadable or moved off: an attribute whose normal points
    /// down the Z axis (one of an INSERT scaled -1 by 1), a TEXT written backwards and an aligned TEXT held top left. The
    /// numbers are AutoCAD 2021's (accoreconsole, c16/review1/m/fix_ac_V.txt and fix_ac_H.txt).
    /// </summary>
    public sealed class NewLibraryMirrorTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c16r-" + Guid.NewGuid().ToString("N"));

        public NewLibraryMirrorTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private CadDocument Mirrored(bool upright, out string back, out string top, out string insert) =>
            Mirrored(upright, out back, out top, out insert, out _, out _);

        private CadDocument Mirrored(
            bool upright,
            out string back,
            out string top,
            out string insert,
            out string under,
            out string right
        )
        {
            var db = CadTemplate.CreateMetric();
            db.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var backwards = new DxfDBText
            {
                Position = new GeoPoint3(100, 10, 0),
                TextString = "Backwards",
                Height = 5,
            };
            db.ModelSpace.AppendEntity(backwards);
            backwards.IsMirroredInX = true;
            var aligned = new DxfDBText { TextString = "Aligned top", Height = 5 };
            db.ModelSpace.AppendEntity(aligned);
            aligned.HorizontalMode = DxfTextHorizontalMode.TextAlign;
            aligned.VerticalMode = DxfTextVerticalMode.TextTop;
            aligned.AlignmentPoint = new GeoPoint3(160, 50, 0);
            aligned.Position = new GeoPoint3(100, 40, 0);
            var upsideDown = new DxfDBText
            {
                Position = new GeoPoint3(100, 60, 0),
                TextString = "Upside",
                Height = 5,
            };
            db.ModelSpace.AppendEntity(upsideDown);
            upsideDown.IsMirroredInY = true;
            var corner = new DxfDBText { TextString = "BotRight", Height = 20 };
            db.ModelSpace.AppendEntity(corner);
            corner.HorizontalMode = DxfTextHorizontalMode.TextRight;
            corner.VerticalMode = DxfTextVerticalMode.TextBottom;
            corner.AlignmentPoint = new GeoPoint3(100, 200, 0);
            corner.Position = new GeoPoint3(-7.162347, 205.920873, 0);
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 1.0));
            var placed = new DxfBlockReference(new GeoPoint3(100, 100, 0), block);
            db.ModelSpace.AppendEntity(placed);
            placed.ScaleFactors = new GeoVector3(-1, 1, 1);
            var value = new DxfAttributeReference(new GeoPoint3(0, 0, 0), "Down value", "Q1", null);
            placed.AttributeCollection.AppendAttribute(value);
            value.Height = 5;
            value.Normal = new GeoVector3(0, 0, -1);
            value.Rotation = 30 * Math.PI / 180;
            value.Position = new GeoPoint3(90, 110, 0);
            string path = Path.Combine(_folder, "mirror.dxf");
            db.Save(path);
            CadDocument document = CadDocument.Open(path);
            (back, top, insert) = (backwards.Handle, aligned.Handle, placed.Handle);
            (under, right) = (upsideDown.Handle, corner.Handle);
            Run(
                Session(document),
                "MIRROR",
                new[] { back, top, insert, under, right },
                Enter,
                P(0, 0),
                upright ? P(0, 100) : P(100, 0),
                "Y"
            );
            return document;
        }

        [Theory]
        [InlineData(true, -65.596862, 10)]
        [InlineData(false, 100, -14.918145)]
        public void ABackwardsTextMirroredStandsWhereAutoCadPutsIt(bool upright, double x, double y)
        {
            CadDocument document = Mirrored(upright, out string back, out _, out _);

            var text = Entity<DxfDBText>(document, back);
            Near(new GeoPoint3(x, y, 0), text.Position, 1E-4);
        }

        [Theory]
        [InlineData(true, -160, 50, -100, 40)]
        [InlineData(false, 98.990047, -46.059719, 158.990047, -56.059719)]
        public void AnAlignedTextHeldTopLeftIsTurnedOverAboutItsPoints(
            bool upright,
            double x,
            double y,
            double ax,
            double ay
        )
        {
            CadDocument document = Mirrored(upright, out _, out string top, out _);

            var text = Entity<DxfDBText>(document, top);
            Near(new GeoPoint3(x, y, 0), text.Position, 1E-4);
            Near(new GeoPoint3(ax, ay, 0), text.AlignmentPoint, 1E-4);
        }

        [Theory]
        [InlineData(true, -122.002046, 60)]
        [InlineData(false, 100, -56.388131)]
        public void AnUpsideDownTextIsTurnedOverAboutItsInk(bool upright, double x, double y)
        {
            CadDocument document = Mirrored(upright, out _, out _, out _, out string under, out _);

            Near(new GeoPoint3(x, y, 0), Entity<DxfDBText>(document, under).Position, 1E-4);
        }

        [Theory]
        [InlineData(true, 5.3206, 200)]
        [InlineData(false, 100, -225.961801)]
        public void ATextHeldBottomRightIsTurnedOverAboutItsBaseline(bool upright, double x, double y)
        {
            CadDocument document = Mirrored(upright, out _, out _, out _, out _, out string right);

            Near(new GeoPoint3(x, y, 0), Entity<DxfDBText>(document, right).AlignmentPoint, 1E-3);
        }

        // The dump gives the points of a normal down the Z axis in its own system: (58.18, 128.37) there is (-58.18, 128.37).
        [Theory]
        [InlineData(true, -58.176815, 128.373124)]
        [InlineData(false, 92.459072, -114.259238)]
        public void AnAttributeDownTheZAxisStaysReadable(bool upright, double x, double y)
        {
            CadDocument document = Mirrored(upright, out _, out _, out string insert);

            var placed = Entity<DxfBlockReference>(document, insert);
            DxfAttributeReference value = null;

            foreach (DxfAttributeReference attribute in placed.AttributeCollection)
            {
                value = attribute;
            }

            Near(new GeoPoint3(x, y, 0), value.Position, 1E-4);
            Assert.Equal(-1.0, value.Normal.Z, 9);
            Assert.Equal(5.759587, value.Rotation, 5);
        }

        // AutoCAD 2021 (accoreconsole, c16/review1/m/fix_ac_S.txt): across the line through (0, 0) and (100, 57) a TEXT
        // reading straight up with its normal down the Z axis reads at 149.4 degrees afterwards, not at -30.6.
        [Fact]
        public void ATextSeenFromBelowReadingStraightUpIsHalvedTheOtherWay()
        {
            var db = new DxfDatabase("AC1027");
            var text = new DxfDBText
            {
                Position = new GeoPoint3(40, 70, 0),
                TextString = "Up",
                Height = 5,
            };
            db.ModelSpace.AppendEntity(text);
            text.Normal = new GeoVector3(0, 0, -1);
            text.Position = new GeoPoint3(40, 70, 0);
            text.Rotation = Math.PI / 2;
            db.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            CadDocument document = CadDocument.From(db, "up.dxf");

            Run(Session(document), "MIRROR", new[] { text.Handle }, Enter, P(0, 0), P(100, 57), "Y");

            var mirrored = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal(0.534659, mirrored.Rotation, 5);
            Near(new GeoPoint3(88.527654, -5.937736, 0), mirrored.Position, 1E-4);
        }

        // AutoCAD 2021 (fix_ac_V.txt, fix_ac_H.txt, fix_ac_S.txt): an attribute of several lines is mirrored as an MTEXT is,
        // its MTEXT staying in its plane and held on the other side.
        [Theory]
        [InlineData(0, 100, DxfAttachmentPoint.TopRight, -210, 30)]
        [InlineData(100, 0, DxfAttachmentPoint.BottomLeft, 210, -30)]
        [InlineData(100, 57, DxfAttachmentPoint.BottomLeft, 132.818326, 165.406446)]
        public void AnAttributeOfSeveralLinesIsMirroredByItsMText(
            double x,
            double y,
            DxfAttachmentPoint attachment,
            double atX,
            double atY
        )
        {
            var db = new DxfDatabase("AC1027");
            db.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 1.0));
            var insert = new DxfBlockReference(new GeoPoint3(200, 20, 0), block);
            db.ModelSpace.AppendEntity(insert);
            var value = new DxfAttributeReference(new GeoPoint3(210, 30, 0), "x", "M1", null);
            insert.AttributeCollection.AppendAttribute(value);
            value.Height = 5;
            value.MTextAttribute = new DxfMText
            {
                Contents = "first\\Psecond",
                Location = new GeoPoint3(210, 30, 0),
                TextHeight = 5,
                Width = 40,
            };
            CadDocument document = CadDocument.From(db, "several.dxf");

            Run(Session(document), "MIRROR", new[] { insert.Handle }, Enter, P(0, 0), P(x, y), "Y");

            var moved = Entity<DxfBlockReference>(document, insert.Handle);
            DxfAttributeReference attribute = null;

            foreach (DxfAttributeReference one in moved.AttributeCollection)
            {
                attribute = one;
            }

            DxfMText words = attribute.MTextAttribute;
            Assert.Equal(attachment, words.Attachment);
            Assert.Equal(1.0, words.Normal.Z, 9);
            Near(new GeoPoint3(atX, atY, 0), words.Location, 1E-4);
            Near(words.Location, attribute.AlignmentPoint, 1E-4);
            AssertReopens(document);
        }

        // AutoCAD 2021 (accoreconsole, c16/review1/m/t3d.txt): MIRROR3D across the upright YZ plane keeps words readable as
        // MIRROR does with MIRRTEXT 0: an MTEXT held top left at (10, 20) stands at (-10, 20) held top right.
        [Fact]
        public void Mirror3DAcrossAnUprightPlaneKeepsWordsReadable()
        {
            var db = new DxfDatabase("AC1027");
            db.Mirrtext = false;
            var words = new DxfMText
            {
                Location = new GeoPoint3(10, 20, 0),
                TextHeight = 5,
                Contents = "mtext",
            };
            db.ModelSpace.AppendEntity(words);
            CadDocument document = CadDocument.From(db, "three.dxf");

            Run(Session(document), "MIRROR3D", new[] { words.Handle }, Enter, "YZ", "0,0", "Y");

            var mirrored = Entity<DxfMText>(document, words.Handle);
            Assert.Equal(DxfAttachmentPoint.TopRight, mirrored.Attachment);
            Assert.Equal(1.0, mirrored.Normal.Z, 9);
            Near(new GeoPoint3(-10, 20, 0), mirrored.Location);
        }

        // FLATTEN leaves a level drawing's words as they stand: the library would turn a measured one over when mirroring
        // it through the XY plane, to keep it readable.
        [Fact]
        public void FlattenLeavesAnAttributeDownTheZAxisAsItStands()
        {
            var db = new DxfDatabase("AC1027");
            db.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 1.0));
            var insert = new DxfBlockReference(new GeoPoint3(300, 100, 0), block);
            db.ModelSpace.AppendEntity(insert);
            insert.ScaleFactors = new GeoVector3(-1, 1, 1);
            var value = new DxfAttributeReference(new GeoPoint3(0, 0, 0), "up insert", "Q3", null);
            insert.AttributeCollection.AppendAttribute(value);
            value.Height = 5;
            value.Normal = new GeoVector3(0, 0, -1);
            value.HorizontalMode = DxfTextHorizontalMode.TextCenter;
            value.AlignmentPoint = new GeoPoint3(320, 130, 0);
            value.Position = new GeoPoint3(330, 130, 0);
            CadDocument document = CadDocument.From(db, "flat.dxf");

            Run(Session(document), "FLATTEN", new[] { insert.Handle }, Enter, "N");

            foreach (
                DxfAttributeReference one in Entity<DxfBlockReference>(document, insert.Handle).AttributeCollection
            )
            {
                Near(new GeoPoint3(330, 130, 0), one.Position);
                Assert.Equal(-1.0, one.Normal.Z, 9);
            }
        }

        // AutoCAD 2021 (accoreconsole, c16/review1/mp/ac_en.txt): entnext of an object EXPLODE or JOIN took away gives the
        // one that follows where it stood.
        [Theory]
        [InlineData("(command \"_.EXPLODE\" pl)", "pl")]
        [InlineData("(command \"_.JOIN\" j1 j2 \"\")", "j2")]
        public void EntnextGoesOnFromAnObjectExplodeOrJoinTookAway(string command, string gone)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string[] made =
            {
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 3) (10 0.0 0.0) (10 10.0 0.0) (10 10.0 10.0)))",
                "(setq pl (entlast))",
                "(entmake '((0 . \"LINE\") (10 0.0 40.0 0.0) (11 100.0 40.0 0.0)))",
                "(setq j1 (entlast))",
                "(entmake '((0 . \"LINE\") (10 100.0 40.0 0.0) (11 200.0 40.0 0.0)))",
                "(setq j2 (entlast))",
                "(entmake '((0 . \"CIRCLE\") (10 0.0 90.0 0.0) (40 . 5.0)))",
                "(setq after (entlast))",
            };

            foreach (string line in made)
            {
                session.Feed(line);
            }

            session.Feed(command);

            // What follows the polyline is the first line, what follows the second line the circle.
            string expected =
                gone == "pl"
                    ? All<DxfLine>(document.ModelSpace)[0].Handle
                    : All<DxfCircle>(document.ModelSpace)[0].Handle;
            session.Feed("(cdr (assoc 5 (entget (entnext " + gone + "))))");
            Assert.Contains("\"" + expected + "\"", session.History[session.History.Count - 1]);
        }

        // AutoCAD 2021 (accoreconsole, c16/review1/mp/ac.txt): words of arial.ttf 5 high aligned over 60 and changed to a
        // longer line are given the height 3.4807; fitted ones keep the height and take the width factor 0.6961.
        [Theory]
        [InlineData(DxfTextHorizontalMode.TextAlign, 3.4807, 1.0)]
        [InlineData(DxfTextHorizontalMode.TextFit, 5.0, 0.6961)]
        public void TextEditFitsAlignedAndFittedWordsAgain(DxfTextHorizontalMode mode, double height, double width)
        {
            var db = new DxfDatabase("AC1027");
            db.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var text = new DxfDBText { TextString = "Words here", Height = 5 };
            db.ModelSpace.AppendEntity(text);
            text.HorizontalMode = mode;
            text.AlignmentPoint = new GeoPoint3(60, 0, 0);
            text.Position = GeoPoint3.Origin;
            CadDocument document = CadDocument.From(db, "edit.dxf");

            CadCommandSession session = Session(document);
            Run(session, "TEXTEDIT", P(0, 0), "A much longer line of words", Esc);

            var edited = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal("A much longer line of words", edited.TextString);
            Assert.Equal(height, edited.Height, 3);
            Assert.Equal(width, edited.WidthFactor, 3);
        }

        // NCOPY copies an object as it stands: out of a tilted reference mirrored by its X factor the words keep reading
        // backwards, from the image of their first point, as AutoCAD 2021 copies them out of a level one.
        [Fact]
        public void NCopyOutOfATiltedMirroredReferenceCopiesTheWordsAsTheyStand()
        {
            var db = new DxfDatabase("AC1027");
            db.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 0, 0),
                TextString = "IIII",
                Height = 10,
            };
            block.AppendEntity(text);
            var insert = new DxfBlockReference(new GeoPoint3(100, 50, 0), block);
            db.ModelSpace.AppendEntity(insert);
            insert.Normal = new GeoVector3(0, -0.6, 0.8);
            insert.ScaleFactors = new GeoVector3(-1, 1, 1);
            CadDocument document = CadDocument.From(db, "tilted.dxf");
            GeoTransform3 placing = insert.BlockTransform;
            GeoPoint3 stem = placing.Transform(new GeoPoint3(11.95, 3.5, 0));
            CadCommandSession session = Session(document);
            session.PickAperture = 2.0;

            Run(session, "NCOPY", P(stem.X, stem.Y), Enter, "0,0", "0,0");

            DxfDBText copy = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Near(placing.Transform(new GeoPoint3(10, 0, 0)), copy.Position, 1E-6);
            // The axes of the copy's own plane, as DXF finds them from a normal that is not near the Z axis.
            GeoVector3 ax = new GeoVector3(0, 0, 1).CrossProduct(copy.Normal).Normalize();
            GeoVector3 ay = copy.Normal.CrossProduct(ax);
            GeoPoint3 Seen(double x, double y) =>
                new GeoPoint3((ax.X * x) + (ay.X * y), (ax.Y * x) + (ay.Y * y), (ax.Z * x) + (ay.Z * y));
            double cos = Math.Cos(copy.Rotation);
            double sin = Math.Sin(copy.Rotation);
            double up = copy.IsMirroredInY ? -1.0 : 1.0;
            Assert.False(copy.IsMirroredInX);
            GeoVector3 along = placing.Transform(new GeoVector3(1, 0, 0));
            GeoVector3 above = placing.Transform(new GeoVector3(0, 1, 0));
            Near(new GeoPoint3(along.X, along.Y, along.Z), Seen(cos, sin), 1E-6);
            Near(new GeoPoint3(above.X, above.Y, above.Z), Seen(-sin * up, cos * up), 1E-6);
        }
    }
}
