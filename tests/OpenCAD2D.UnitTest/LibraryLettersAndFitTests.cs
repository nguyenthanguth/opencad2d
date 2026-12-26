using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the drawing does with GeometryHelper's MTEXT of neither an x axis (11) nor an angle (50), whose <c>Direction</c>
    /// is the world x axis whatever its normal, and with its letters of linked fonts, as AutoCAD 2021 has both.
    /// </summary>
    public sealed class LibraryLettersAndFitTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c7-fit-" + Guid.NewGuid().ToString("N"));

        public LibraryLettersAndFitTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // The world x axis put into the plane of the normal (1, 1, 1) is (2, -1, -1), which heads -26.565 degrees in plan.
        [Fact]
        public void AnMTextOfNeitherAxisNorAngleOnATiltedNormalIsDrawnAlongTheWorldXAxisPutIntoItsPlane()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            double third = 1.0 / Math.Sqrt(3.0);
            var words = new DxfMText
            {
                Contents = "ABC",
                TextHeight = 5.0,
                Normal = new GeoVector3(third, third, third),
            };
            database.ModelSpace.AppendEntity(words);
            string path = Path.Combine(_folder, "tilted.dxf");
            database.Save(path);
            WithoutAxisAndAngle(path);
            CadDocument document = CadDocument.Open(path);
            DxfMText read = Assert.Single(document.Database.ModelSpace.OfType<DxfMText>());
            Assert.Equal(1.0, read.Direction.X, 9);
            Assert.Equal(0.0, read.Direction.Y, 9);

            Assert.Equal(-Math.Atan(0.5), Heading(Assert.Single(Texts(document))), 6);

            // What reads the direction without projecting it (the drawing as JSON, MIRRTEXT, the grips) has it too.
            string json = CadDrawingJson.Write(document, "Model");
            double degrees = double.Parse(
                System.Text.RegularExpressions.Regex.Match(json, "\"rotation\":\\s*(-?[0-9.]+)").Groups[1].Value,
                System.Globalization.CultureInfo.InvariantCulture
            );
            Assert.Equal(-Math.Atan(0.5), Math.IEEERemainder(degrees * Math.PI / 180.0, 2.0 * Math.PI), 4);
        }

        // AutoCAD 2021 stores 11 = (1, 0, 0) and 50 = 1.5708 for the normal (0.6, 0, -0.8), and writes both.
        [Fact]
        public void EntmakeOfAnMTextOfANormalAloneTakesTheWorldXAxis()
        {
            CadCommandSession session = Session(Blank());

            session.Lisp.Run(
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0.0 0.0 0.0) (40 . 5.0) "
                    + "(1 . \"ABC\") (210 0.6 0.0 -0.8)))"
            );

            DxfMText made = Assert.Single(session.Document.Database.ModelSpace.OfType<DxfMText>());
            Assert.Equal(1.0, made.Direction.X, 9);
            Assert.Equal(0.0, made.Direction.Y, 9);
            Assert.Equal(Math.PI / 2.0, made.Rotation, 6);
            Assert.Equal(0.0, Heading(Assert.Single(Texts(session.Document))), 6);
            string path = Path.Combine(_folder, "made.dxf");
            session.Document.Database.Save(path);
            Assert.Contains("11", MTextCodes(path));
        }

        // As AutoCAD 2021 remakes a fitted ATTRIB's width factor and an aligned one's height on opening, as a TEXT's.
        [Theory]
        [InlineData(DxfTextHorizontalMode.TextFit)]
        [InlineData(DxfTextHorizontalMode.TextAlign)]
        public void AFittedAttributeOfADxfIsOpenedWithTheNumbersThatFillItsPoints(DxfTextHorizontalMode mode)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "TAGGED" };
            database.BlockTable.Add(block);
            var reference = new DxfBlockReference(GeoPoint3.Origin, block);
            database.ModelSpace.AppendEntity(reference);
            var attribute = new DxfAttributeReference
            {
                Tag = "MARK",
                TextString = "ABC",
                Height = 5.0,
            };
            reference.AttributeCollection.AppendAttribute(attribute);
            attribute.HorizontalMode = mode;
            attribute.AlignmentPoint = new GeoPoint3(100, 0, 0);
            attribute.Position = GeoPoint3.Origin;
            double height = attribute.Height;
            double width = attribute.WidthFactor;
            Assert.True(Math.Abs(height - 5.0) > 1.0 || Math.Abs(width - 1.0) > 0.5, height + " " + width);

            // As another program leaves them.
            database.FontSearchPath = string.Empty;
            attribute.Height = 5.0;
            attribute.WidthFactor = 1.0;
            string path = Path.Combine(_folder, "attribute.dxf");
            database.Save(path);

            CadDocument document = CadDocument.Open(path);

            DxfAttributeReference read = Assert.Single(
                Assert.Single(document.Database.ModelSpace.OfType<DxfBlockReference>()).AttributeCollection
            );
            Assert.Equal(height, read.Height, 6);
            Assert.Equal(width, read.WidthFactor, 6);
        }

        // AutoCAD 2021 gives "%%c25" of tahoma.ttf aligned over 100 a height of 45.6748, whatever the file says.
        [Fact]
        public void ADiameterSignOfTahomaIsFittedOnOpeningADxf()
        {
            DxfDBText read = Opened("tahoma.ttf", 5.0);

            Assert.Equal(45.674846625766868, read.Height, 2);
        }

        // Ebrima's list of linked fonts opens with a scaled entry, whose letters the library does not measure.
        [Fact]
        public void ADiameterSignOfAFontOfScaledLinksKeepsTheHeightTheFileGives() =>
            Assert.Equal(5.0, Opened("ebrima.ttf", 5.0).Height, 9);

        // MS UI Gothic's diameter sign, which Windows links to Tahoma: AutoCAD 2021's textbox of it 100 high is from (0, 0)
        // to (68.771, 60.175), where Tahoma's own U+00D8 reaches from -7.8 to 106.2.
        [Fact]
        public void TheTextBoxOfADiameterSignInTahomaIsThatOfTheLinkedFont()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Tahoma", FileName = "tahoma.ttf" });
            var text = new DxfDBText
            {
                TextString = "%%c",
                Height = 100.0,
                TextStyleName = "Tahoma",
            };
            database.ModelSpace.AppendEntity(text);
            CadCommandSession session = Session(CadDocument.From(database, "linked.dxf"));

            string box = LispEntityTests.Value(session, "(textbox (entget (entlast)))");

            Assert.Equal("((0.0 0.0 0.0) (68.771 60.1746 0.0))", box);
        }

        private DxfDBText Opened(string font, double height)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "F", FileName = font });
            var text = new DxfDBText
            {
                TextString = "%%c25",
                Height = height,
                TextStyleName = "F",
            };
            database.ModelSpace.AppendEntity(text);
            text.HorizontalMode = DxfTextHorizontalMode.TextAlign;
            text.AlignmentPoint = new GeoPoint3(100, 0, 0);
            text.Position = GeoPoint3.Origin;
            text.Height = height;
            string path = Path.Combine(_folder, "diameter.dxf");
            database.Save(path);
            return Assert.Single(CadDocument.Open(path).Database.ModelSpace.OfType<DxfDBText>());
        }

        private static DisplayText2[] Texts(CadDocument document) =>
            new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.OfType<DisplayText2>()
                .ToArray();

        // The way the letters run in plan: a text seen from behind runs against its rotation.
        private static double Heading(DisplayText2 text)
        {
            double angle = text.Rotation + (text.IsBackward ? Math.PI : 0.0);
            return Math.Atan2(Math.Sin(angle), Math.Cos(angle));
        }

        private static System.Collections.Generic.List<string> MTextCodes(string path)
        {
            string[] lines = File.ReadAllLines(path);
            var codes = new System.Collections.Generic.List<string>();
            bool inMText = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                inMText = code == "0" ? lines[i + 1].Trim() == "MTEXT" : inMText;

                if (inMText)
                {
                    codes.Add(code);
                }
            }

            return codes;
        }

        // Takes groups 11, 21, 31 and 50 out of the MTEXT of an ASCII DXF.
        private static void WithoutAxisAndAngle(string path)
        {
            string[] lines = File.ReadAllLines(path);
            var kept = new System.Collections.Generic.List<string>(lines.Length);
            bool inMText = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                inMText = code == "0" ? lines[i + 1].Trim() == "MTEXT" : inMText;

                if (!inMText || !(code == "11" || code == "21" || code == "31" || code == "50"))
                {
                    kept.Add(lines[i]);
                    kept.Add(lines[i + 1]);
                }
            }

            File.WriteAllLines(path, kept);
        }
    }
}
