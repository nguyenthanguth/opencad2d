using System;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The fields that name the file, on a save, as AutoCAD 2021 works them out: after SAVEAS they name the file just written, in the
    /// drawing and in the file, and so do a copy (SAVE) and a WBLOCK in their own files.
    /// </summary>
    public sealed class FieldFileNameOnSaveTests : IDisposable
    {
        private const string Name = "%<\\AcVar Filename \\f \"%fn6\">%";

        private readonly ScratchFolders _folders = new ScratchFolders();
        private readonly string _folder;

        public FieldFileNameOnSaveTests() => _folder = _folders.Make("a5-field-");

        public void Dispose() => _folders.Dispose();

        private string At(string name) => Path.Combine(_folder, name);

        /// <summary>A drawing of a TEXT of the file's name in model space, one in a block and an attribute of an insert.</summary>
        private static CadDocument Drawing(string version)
        {
            var database = new DxfDatabase(version);
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfDBText { TextString = "b", Height = 2.5 });
            var definition = new DxfAttributeDefinition(new GeoPoint3(0, 10, 0), "a", "A", "A", null);
            block.AppendEntity(definition);
            database.ModelSpace.AppendEntity(new DxfDBText { TextString = "m", Height = 2.5 });
            var insert = new DxfBlockReference(new GeoPoint3(100, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            var attribute = new DxfAttributeReference();
            attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
            insert.AttributeCollection.AppendAttribute(attribute);
            CadDocument document = CadDocument.From(database, "plan.dxf");

            foreach (DxfEntity entity in Texts(document.Database))
            {
                Assert.True(CadFields.Set(entity, Name, new CadFieldContext(document)));
            }

            return document;
        }

        private static DxfEntity[] Texts(DxfDatabase database) =>
            new DxfEntity[]
            {
                database.ModelSpace.OfType<DxfDBText>().Single(),
                database.BlockTable["B"].OfType<DxfDBText>().Single(t => !(t is DxfAttributeDefinition)),
                database.ModelSpace.OfType<DxfBlockReference>().Single().AttributeCollection.Single(),
            };

        private static string[] Words(DxfDatabase database) =>
            Texts(database).Cast<DxfDBText>().Select(t => t.TextString).ToArray();

        private static string[] Three(string name) => new[] { name, name, name };

        /// <summary>The file read alone, no field of it worked out as opening it in a document would.</summary>
        private static DxfDatabase Read(string path) => CadDrawingFile.Open(path);

        private static string[] Stored(string path) => Words(Read(path));

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dwg")]
        public void SaveAs_ThenSaveAsAnother_NamesTheNewFile_InTheDrawingAndTheFile(string version, string type)
        {
            CadDocument document = Drawing(version);

            document.SaveAs(At("first" + type), version, null);
            Assert.Equal(Three("first" + type), Words(document.Database));
            Assert.Equal(Three("first" + type), Stored(At("first" + type)));

            document.SaveAs(At("second" + type), version, null);
            Assert.Equal(Three("second" + type), Words(document.Database));
            Assert.Equal(Three("second" + type), Stored(At("second" + type)));
        }

        [Fact]
        public void AFieldOfABlockDefinition_WorkedOutAgain_IsDrawnAgain_SoThatAPlotHasTheNewWords()
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "TITLE" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfDBText { TextString = "b", Height = 2.5 });
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 0, 0), block));
            CadDocument document = CadDocument.From(database, "p.dxf");
            DxfDBText text = document.Database.BlockTable["TITLE"].OfType<DxfDBText>().Single();
            Assert.True(CadFields.Set(text, "%<\\AcVar Filename \\f \"%fn2\">%", new CadFieldContext(document)));
            double before = document.GetDisplay(document.ModelSpace).Bounds.Width;

            document.SaveAs(At("a-much-longer-name.dxf"));

            Assert.Equal("a-much-longer-name", text.TextString);
            Assert.True(document.GetDisplay(document.ModelSpace).Bounds.Width > 5.0 * before);
        }

        [Fact]
        public void ACopy_HoldsItsOwnName_AndSoDoTheDrawingsFields_AsAutoCad()
        {
            CadDocument document = Drawing("AC1032");
            document.SaveAs(At("first.dxf"));

            document.SaveCopyAsSave(At("copy.dxf"), null, false);

            Assert.Equal(Three("copy.dxf"), Stored(At("copy.dxf")));
            // AutoCAD 2021: after SAVE to another name the drawing's fields show the copy's name; the file stays the drawing's.
            Assert.Equal(Three("copy.dxf"), Words(document.Database));
            Assert.Equal(At("first.dxf"), document.FileName);
        }

        [Fact]
        public void ASaveThatFails_LeavesTheWordsAndTheName()
        {
            CadDocument document = Drawing("AC1032");
            document.SaveAs(At("first.dxf"));
            Directory.CreateDirectory(At("taken.dxf"));

            Assert.ThrowsAny<Exception>(() => document.SaveAs(At("taken.dxf")));

            Assert.Equal(Three("first.dxf"), Words(document.Database));
            Assert.Equal(At("first.dxf"), document.FileName);
        }

        [Fact]
        public void TheSizeOfTheFile_IsThatOfTheFileBeforeTheSave_AndDwgnameTheNewOne()
        {
            CadDocument document = Drawing("AC1032");
            var size = new DxfDBText { TextString = "s", Height = 2.5 };
            var dwgname = new DxfDBText { TextString = "d", Height = 2.5 };
            document.Database.ModelSpace.AppendEntity(size);
            document.Database.ModelSpace.AppendEntity(dwgname);
            document.SaveAs(At("first.dxf"));
            Assert.True(CadFields.Set(size, "%<\\AcVar Filesize>%", new CadFieldContext(document)));
            Assert.True(CadFields.Set(dwgname, "%<\\AcDiesel $(getvar,dwgname)>%", new CadFieldContext(document)));
            long first = new FileInfo(At("first.dxf")).Length;

            document.SaveAs(At("second.dxf"));

            Assert.Equal(first.ToString(CultureInfo.InvariantCulture), size.TextString);
            Assert.Equal("second.dxf", dwgname.TextString);
        }

        [Theory]
        [InlineData("out.dxf")]
        [InlineData("out.dwg")]
        public void Wblock_OfTheWholeDrawing_NamesTheFileWritten(string file)
        {
            CadDocument document = Drawing("AC1032");
            document.SaveAs(At("first.dxf"));

            Run(Session(document), "-WBLOCK", At(file), "*");

            Assert.Equal(Three(file), Stored(At(file)));
            Assert.Equal(Three("first.dxf"), Words(document.Database));
        }

        [Fact]
        public void Wblock_OfObjects_NamesTheFileWritten()
        {
            CadDocument document = Drawing("AC1032");
            document.SaveAs(At("first.dxf"));
            string handle = document.Database.ModelSpace.OfType<DxfDBText>().Single().Handle;

            Run(Session(document), "-WBLOCK", At("part.dwg"), Enter, P(0, 0), new[] { handle }, Enter);

            DxfDatabase written = Read(At("part.dwg"));
            Assert.Equal("part.dwg", written.ModelSpace.OfType<DxfDBText>().Single().TextString);
        }
    }
}
