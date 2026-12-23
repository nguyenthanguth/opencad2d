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
    /// AutoCAD 2021 places an attribute definition of a space by its tag and one of a block by its default value, and places
    /// it again when it goes from one to the other. Here a definition is held by its middle at (0, 0), 10 high, tag WWWWWWWW
    /// and default i in opencad2d.shx: by its tag it starts 43.7 left of that point, by its value about 1 left of it.
    /// </summary>
    public class AttributeDefinitionOwnerTests
    {
        private static readonly string Fonts = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fonts");

        // The drawing measures nothing by itself, as one the app has open: the app lends it the fonts.
        private static DxfDatabase Drawing()
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            return database;
        }

        private static DxfBlockTableRecord Block(DxfDatabase database, string name)
        {
            var block = new DxfBlockTableRecord { Name = name };
            database.BlockTable.Add(block);
            return block;
        }

        private static DxfAttributeDefinition Centred(
            DxfDatabase database,
            DxfBlockTableRecord owner,
            string value = "i"
        )
        {
            string path = database.FontSearchPath;
            database.FontSearchPath = Fonts;
            var definition = new DxfAttributeDefinition
            {
                Tag = "WWWWWWWW",
                Prompt = "p",
                TextString = value,
                Height = 10,
            };
            owner.AppendEntity(definition);
            definition.Justify = DxfAttachmentPoint.MiddleCenter;
            definition.AlignmentPoint = new GeoPoint3(0, 0, 0);
            database.FontSearchPath = path;
            return definition;
        }

        private static DxfAttributeDefinition Made(Func<DxfDatabase, DxfBlockTableRecord> owner, string value = "i")
        {
            DxfDatabase database = Drawing();
            return Centred(database, owner(database), value);
        }

        private static double InSpace => Made(d => d.ModelSpace).Position.X;

        private static double InBlock(string value = "i") => Made(d => Block(d, "B"), value).Position.X;

        private static DxfAttributeDefinition Only(DxfBlockTableRecord owner) =>
            owner.OfType<DxfAttributeDefinition>().Single(d => !d.IsErased);

        private static DxfAttributeDefinition Only(CadDocument document, string block) =>
            Only(document.Database.BlockTable[block]);

        private static CadDocument Open(DxfDatabase database) => CadDocument.From(database, "owner.dxf");

        private static DxfBlockReference Inserted(DxfDatabase database, DxfBlockTableRecord block)
        {
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            return insert;
        }

        [Fact]
        public void TheTwoPlacesAreApart()
        {
            Assert.InRange(InSpace, -44.0, -43.0);
            Assert.InRange(InBlock(), -3.0, 0.0);
        }

        [Fact]
        public void ABlockMadeOfADefinition_PlacesItByItsValue_AndUndoAndRedoGoWithIt()
        {
            DxfDatabase database = Drawing();
            string handle = Centred(database, database.ModelSpace).Handle;
            CadDocument document = Open(database);

            Run(Session(document), "-BLOCK", "MADE", P(0, 0), new[] { handle }, Enter);

            Assert.Equal(InBlock(), Only(document, "MADE").Position.X, 6);
            Assert.True(document.Undo());
            Assert.Equal(InSpace, Only(document.Database.ModelSpace).Position.X, 6);
            Assert.True(document.Redo());
            Assert.Equal(InBlock(), Only(document, "MADE").Position.X, 6);
        }

        [Fact]
        public void ExplodeIntoModelSpace_PlacesItByItsTag_AndUndoAndRedoGoWithIt()
        {
            DxfDatabase database = Drawing();
            DxfBlockTableRecord block = Block(database, "B");
            Centred(database, block);
            DxfBlockReference insert = Inserted(database, block);
            CadDocument document = Open(database);
            string before = database.ToText();

            Run(Session(document), "EXPLODE", new[] { insert.Handle }, Enter);

            Assert.Equal(InSpace, Only(document.Database.ModelSpace).Position.X, 6);
            string after = database.ToText();
            Assert.True(document.Undo());
            Assert.Equal(InBlock(), Only(document, "B").Position.X, 6);
            Assert.True(document.Redo());
            Assert.Equal(InSpace, Only(document.Database.ModelSpace).Position.X, 6);
            Assert.NotEqual(before, after);
        }

        [Fact]
        public void AnInsertOfAFile_PlacesItsDefinitionsByTheirValues()
        {
            DxfDatabase source = Drawing();
            Centred(source, source.ModelSpace);

            using var folder = new FontFolder();
            string path = Path.Combine(folder.FullPath, "PARTA.dxf");
            source.Save(path);
            CadDocument document = Open(Drawing());

            Run(Session(document), "-INSERT", path, P(0, 0), "1", "1", "0", Enter);

            Assert.Equal(InBlock(), Only(document, "PARTA").Position.X, 6);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AFileWrittenByWblock_PlacesTheDefinitionByWhereItStandsThere(bool ofBlock)
        {
            DxfDatabase database = Drawing();
            DxfAttributeDefinition loose = Centred(database, database.ModelSpace);
            Centred(database, Block(database, "B"));
            CadDocument document = Open(database);
            using var folder = new FontFolder();
            string path = Path.Combine(folder.FullPath, "out.dxf");

            if (ofBlock)
            {
                Run(Session(document), "-WBLOCK", path, "B");
            }
            else
            {
                Run(Session(document), "-WBLOCK", path, Enter, P(0, 0), new[] { loose.Handle }, Enter);
            }

            Assert.Equal(InSpace, Only(DxfDatabase.Open(path).ModelSpace).Position.X, 6);
        }

        [Fact]
        public void EntmakeInABlock_PlacesTheDefinitionByItsValue()
        {
            CadDocument document = Open(Drawing());
            CadCommandSession session = Session(document);

            LispEntityTests.Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"LISPED\") (70 . 2) (10 0.0 0.0 0.0)))");
            LispEntityTests.Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0.0 0.0 0.0) (40 . 10.0) (1 . \"i\") (3 . \"p\") (2 . \"WWWWWWWW\")"
                    + " (70 . 0) (72 . 4) (11 0.0 0.0 0.0)))"
            );
            LispEntityTests.Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal(InBlock(), Only(document, "LISPED").Position.X, 3);
        }

        [Theory]
        [InlineData("(entmod (subst (cons 1 \"iiii\") (assoc 1 (entget e)) (entget e)))")]
        [InlineData("(vla-put-TextString (vlax-ename->vla-object e) \"iiii\")")]
        public void AChangeOfTheDefaultInABlock_PlacesItByTheNewValue(string form)
        {
            DxfDatabase database = Drawing();
            Centred(database, Block(database, "B"));
            CadDocument document = Open(database);
            CadCommandSession session = Session(document);
            LispEntityTests.Value(session, "(vl-load-com)");
            LispEntityTests.Value(session, "(setq e (cdr (assoc -2 (tblsearch \"BLOCK\" \"B\"))))");

            LispEntityTests.Value(session, form);

            Assert.Equal("iiii", Only(document, "B").TextString);
            Assert.Equal(InBlock("iiii"), Only(document, "B").Position.X, 3);
        }

        [Fact]
        public void RefEditClosedWithNoChange_LeavesTheDefinitionWhereItStood()
        {
            DxfDatabase database = Drawing();
            DxfBlockTableRecord block = Block(database, "B");
            Centred(database, block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            Inserted(database, block);
            CadDocument document = Open(database);
            document.RefEditAttributeDefinitions = true;
            CadCommandSession session = Session(document);

            Run(session, "-REFEDIT", P(50, 50), "A", "Y");

            Assert.Equal(InSpace, Only(document.Database.ModelSpace).Position.X, 6);

            Run(session, "REFCLOSE", "Save");

            Assert.Equal(InBlock(), Only(document, "B").Position.X, 6);
        }

        [Fact]
        public void APasteAsABlock_PlacesTheDefinitionByItsValue()
        {
            DxfDatabase database = Drawing();
            string handle = Centred(database, database.ModelSpace).Handle;
            CadDocument document = Open(database);
            CadCommandSession session = Session(document);

            Run(session, "COPYCLIP", new[] { handle }, Enter);
            Run(session, "PASTEBLOCK", P(0, 200));

            DxfAttributeDefinition pasted = document
                .Database.BlockTable.Where(b => !b.IsLayout)
                .SelectMany(b => b.OfType<DxfAttributeDefinition>())
                .Single();
            Assert.Equal(InBlock(), pasted.Position.X - pasted.AlignmentPoint.X, 6);
        }

        // A definition held by the right at (-20, 0) in a block inserted mirrored, as AutoCAD 2021 explodes it: placed by its
        // tag and then mirrored, its words readable, so that it starts where the mirror of its end stands.
        private static DxfBlockReference Mirrored(DxfDatabase database, DxfBlockTableRecord block)
        {
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
            {
                ScaleFactors = new GeoVector3(-1, 1, 1),
            };
            database.ModelSpace.AppendEntity(insert);
            return insert;
        }

        private static DxfAttributeDefinition Right(DxfDatabase database, DxfBlockTableRecord owner)
        {
            DxfAttributeDefinition definition = Centred(database, owner);
            database.FontSearchPath = Fonts;
            definition.Justify = DxfAttachmentPoint.BaseRight;
            definition.AlignmentPoint = new GeoPoint3(-20, 0, 0);
            database.FontSearchPath = string.Empty;
            return definition;
        }

        // What a definition of model space held so stands at once mirrored: the answer of AutoCAD for the exploded one.
        private static DxfAttributeDefinition RightMirrored()
        {
            DxfDatabase database = Drawing();
            DxfAttributeDefinition definition = Right(database, database.ModelSpace);
            database.FontSearchPath = Fonts;
            definition.TransformBy(GeoTransform3.Scaling(-1, 1, 1));
            return definition;
        }

        [Theory]
        [InlineData("EXPLODE")]
        [InlineData("vla-Explode")]
        public void AnExplodeThroughAMirroredInsert_PlacesTheDefinitionFirstAndMirrorsAfter(string how)
        {
            DxfDatabase database = Drawing();
            DxfBlockTableRecord block = Block(database, "B");
            Right(database, block);
            DxfBlockReference insert = Mirrored(database, block);
            CadDocument document = Open(database);
            CadCommandSession session = Session(document);
            LispEntityTests.Value(session, "(vl-load-com)");

            switch (how)
            {
                case "EXPLODE":
                    Run(session, "EXPLODE", new[] { insert.Handle }, Enter);
                    break;
                case "vla-Explode":
                    LispEntityTests.Value(session, "(vla-Explode (vlax-ename->vla-object (entlast)))");
                    break;
                default:
                    Assert.Fail(how);
                    break;
            }

            DxfAttributeDefinition expected = RightMirrored();
            DxfAttributeDefinition made = Only(document.Database.ModelSpace);
            Assert.Equal(expected.Position.X, made.Position.X, 6);
            Assert.Equal(expected.AlignmentPoint.X, made.AlignmentPoint.X, 6);
        }

        [Fact]
        public void RefEditThroughAMirroredInsert_SavedUntouchedTwice_LeavesTheDefinitionWhereItStood()
        {
            DxfDatabase database = Drawing();
            DxfBlockTableRecord block = Block(database, "B");
            DxfAttributeDefinition held = Right(database, block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            double first = held.Position.X;
            double second = held.AlignmentPoint.X;
            Mirrored(database, block);
            CadDocument document = Open(database);
            document.RefEditAttributeDefinitions = true;
            CadCommandSession session = Session(document);

            for (int i = 0; i < 2; i++)
            {
                Run(session, "-REFEDIT", P(-50, 50), "A", "Y");
                Assert.Equal(RightMirrored().Position.X, Only(document.Database.ModelSpace).Position.X, 6);
                Run(session, "REFCLOSE", "Save");

                Assert.Equal(first, Only(document, "B").Position.X, 6);
                Assert.Equal(second, Only(document, "B").AlignmentPoint.X, 6);
            }
        }

        public static TheoryData<DxfAttachmentPoint, bool> Justifications()
        {
            var data = new TheoryData<DxfAttachmentPoint, bool>();

            foreach (DxfAttachmentPoint justify in Enum.GetValues(typeof(DxfAttachmentPoint)))
            {
                string name = justify.ToString();

                // A text is aligned and fitted on its baseline only.
                if (
                    name.StartsWith("Base", StringComparison.Ordinal)
                    || !(name.EndsWith("Align") || name.EndsWith("Fit"))
                )
                {
                    data.Add(justify, true);
                    data.Add(justify, false);
                }
            }

            return data;
        }

        [Theory]
        [MemberData(nameof(Justifications))]
        public void RefEditThroughAMirroredInsert_SavedUntouched_LeavesADefinitionOfAnyJustification(
            DxfAttachmentPoint justify,
            bool inX
        )
        {
            DxfDatabase database = Drawing();
            DxfBlockTableRecord block = Block(database, "B");
            DxfAttributeDefinition held = Right(database, block);
            database.FontSearchPath = Fonts;
            held.Justify = justify;
            database.FontSearchPath = string.Empty;
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            string before = Placed(held);
            Mirrored(database, block).ScaleFactors = inX ? new GeoVector3(-1, 1, 1) : new GeoVector3(1, -1, 1);
            CadDocument document = Open(database);
            document.RefEditAttributeDefinitions = true;
            CadCommandSession session = Session(document);

            Run(session, "-REFEDIT", inX ? P(-50, 50) : P(50, -50), "A", "Y");
            Run(session, "REFCLOSE", "Save");

            Assert.Equal(before, Placed(Only(document, "B")));
        }

        private static string Placed(DxfAttributeDefinition definition) =>
            FormattableString.Invariant(
                $"{definition.Position.X + 0.0:F4},{definition.Position.Y + 0.0:F4} {definition.AlignmentPoint.X + 0.0:F4},{definition.AlignmentPoint.Y + 0.0:F4} {definition.Normal.Z:F1} {definition.IsMirroredInX} {definition.IsMirroredInY}"
            );

        [Fact]
        public void TheBlockEditor_PlacesAChangedANewAndAPastedDefinitionByTheirValues()
        {
            DxfDatabase database = Drawing();
            Centred(database, Block(database, "B"));
            DxfAttributeDefinition loose = Centred(database, database.ModelSpace);
            CadDocument document = Open(database);
            CadCommandSession session = Session(document);
            LispEntityTests.Value(session, "(vl-load-com)");

            Run(session, "COPYCLIP", new[] { loose.Handle }, Enter);
            Run(session, "-BEDIT", "B");
            LispEntityTests.Value(session, "(setq e (cdr (assoc -2 (tblsearch \"BLOCK\" \"B\"))))");
            LispEntityTests.Value(session, "(entmod (subst (cons 1 \"iiii\") (assoc 1 (entget e)) (entget e)))");

            Assert.Equal(InBlock("iiii"), Only(document, "B").Position.X, 3);

            Run(session, "-ATTDEF", Enter, "WWWWWWWW", "p", "i", "J", "MC", "0,100", "10", "0");
            Run(session, "PASTECLIP", P(0, 200));
            DxfAttributeDefinition[] held = document
                .Database.BlockTable["B"]
                .OfType<DxfAttributeDefinition>()
                .Where(d => !d.IsErased && d.TextString == "i")
                .ToArray();

            Assert.Equal(2, held.Length);
            Assert.All(held, d => Assert.Equal(InBlock(), d.Position.X - d.AlignmentPoint.X, 3));

            Run(session, "BCLOSE", "S");

            Assert.All(document.Database.BlockTable["B"].OfType<DxfAttributeDefinition>().Where(d => !d.IsErased), d =>
                Assert.Equal(InBlock(d.TextString), d.Position.X - d.AlignmentPoint.X, 3)
            );
        }
    }
}
