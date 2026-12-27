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
    /// Words as AutoCAD 2021 treats them: an INSERT that mirrors mirrors its attributes; the angle of aligned and fitted
    /// words is read only; *file leaves no block named after the file.
    /// </summary>
    public sealed class MirroredAndFittedWordsTests
    {
        private static string Eval(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History.Last();
        }

        [Theory]
        [InlineData("-1", "1", -95.0, 100.0)]
        [InlineData("-2", "1", -90.0, 100.0)]
        public void Insert_ScaledToMirror_MirrorsItsAttributes(string x, string y, double atX, double atY)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "T1", "p", "VAL1", "J", "ML", "5,0", "10", "0");
            Run(session, "-BLOCK", "ATB", "0,0", new[] { document.ModelSpace.Block.Last().Handle }, Enter);
            Run(session, "-INSERT", "ATB", "100,100", x, y, "0", Enter);
            Assert.False(session.IsRunning);
            DxfAttributeReference attribute = document
                .ModelSpace.Block.OfType<DxfBlockReference>()
                .Single()
                .AttributeCollection.Single();

            // Seen from below, as AutoCAD writes it: its normal down, x of its own plane running towards -x.
            Assert.Equal(-1.0, attribute.Normal.Z, 9);
            Assert.Equal(atX, -attribute.AlignmentPoint.X, 9);
            Assert.Equal(atY, attribute.AlignmentPoint.Y, 9);
        }

        [Fact]
        public void Insert_ScaledToMirror_MirrorsStandingWordsInTheirOwnPlane()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "STAND" };
            document.Database.BlockTable.Add(block);

            // Words standing in the XZ plane, facing -Y.
            var definition = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "VAL", "T", "p", null)
            {
                Height = 10,
                Normal = new GeoVector3(0, -1, 0),
            };
            block.AppendEntity(definition);
            CadCommandSession session = Session(document);
            Run(session, "-INSERT", "STAND", "100,100", "-1", "1", "0", Enter);
            Assert.False(session.IsRunning);
            DxfAttributeReference attribute = document
                .ModelSpace.Block.OfType<DxfBlockReference>()
                .Single()
                .AttributeCollection.Single();

            // Seen from the other side, still standing on their baseline: not turned upside down.
            Assert.Equal(1.0, attribute.Normal.Y, 9);
            Assert.Equal(0.0, attribute.Rotation, 9);
        }

        [Theory]
        [InlineData("A")]
        [InlineData("F")]
        public void SetPropertyValue_RotationOfAlignedAndFittedWords_IsReadOnly(string justify)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            if (justify == "A")
            {
                Run(session, "TEXT", "J", "A", "0,0", "100,0", "ABC", Enter);
            }
            else
            {
                Run(session, "TEXT", "J", "F", "0,0", "100,0", "10", "ABC", Enter);
            }

            Assert.Equal("1", Eval(session, "(ispropertyreadonly (entlast) \"Rotation\")"));
            Eval(session, "(setpropertyvalue (entlast) \"Rotation\" 1.0)");
            Assert.Contains("error", session.History.Last());
            Eval(session, "(vl-load-com)");
            Eval(session, "(vla-put-rotation (vlax-ename->vla-object (entlast)) 1.0)");
            Assert.Contains("Automation Error", session.History.Last());
            Assert.Equal(0.0, ((DxfDBText)document.ModelSpace.Block.Last()).Rotation, 9);
        }

        [Fact]
        public void Insert_StarFile_LeavesNoBlockOfTheFilesName()
        {
            string path = Path.Combine(Path.GetTempPath(), "star" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                var other = new DxfDatabase("AC1027");
                other.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                other.Save(path);
                CadDocument document = Blank();
                CadCommandSession session = Session(document);

                Run(session, "-INSERT", "*" + path, "0,0", "1", "0");

                Assert.False(session.IsRunning);
                Assert.IsType<DxfLine>(Assert.Single(document.ModelSpace.Block));
                Assert.False(document.Database.BlockTable.Has(Path.GetFileNameWithoutExtension(path)));
                Run(session, "U");
                Assert.Empty(document.ModelSpace.Block);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void BackwardsFittedWords_AreFittedOnOpening()
        {
            string path = Path.Combine(Path.GetTempPath(), "fit-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                var database = new DxfDatabase("AC1027");

                // A font of Windows: a machine without AutoCAD's, as the one of CI, measures no txt.shx.
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "A", FileName = "arial.ttf" });

                foreach (bool backwards in new[] { false, true })
                {
                    var text = new DxfDBText
                    {
                        TextString = "ABCDEF",
                        Height = 10.0,
                        HorizontalMode = DxfTextHorizontalMode.TextFit,
                        AlignmentPoint = new GeoPoint3(100, 0, 0),
                        TextStyleName = "A",
                    };
                    database.ModelSpace.AppendEntity(text);
                    text.IsMirroredInX = backwards;
                    text.WidthFactor = 1.0;
                }

                database.Save(path);

                CadDocument document = CadDocument.Open(path);

                double[] widths = document.ModelSpace.Block.Cast<DxfDBText>().Select(t => t.WidthFactor).ToArray();
                Assert.NotEqual(1.0, widths[0], 6);
                Assert.Equal(widths[0], widths[1], 9);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
