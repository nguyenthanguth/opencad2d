using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BCLOSE with Discard takes back the block's definition alone, as AutoCAD 2021's window does: styles, layers and
    /// variables changed in the Block Editor stay.
    /// </summary>
    public sealed class BlockEditorDiscardKeepsTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument Door()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var door = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), door));
            return CadDocument.From(database, "door.dxf");
        }

        private static string Block(CadDocument document) =>
            string.Join(
                ";",
                document
                    .Database.BlockTable["DOOR"]
                    .Where(e => !e.IsErased)
                    .OfType<DxfLine>()
                    .Select(l => l.Handle + " " + l.StartPoint + " " + l.EndPoint)
            );

        private static void Change(CadCommandSession session) =>
            Run(
                session,
                "MOVE",
                P(450, 0),
                Enter,
                P(0, 0),
                P(0, 100),
                "LINE",
                P(0, 0),
                P(0, 2100),
                Enter,
                "DIMTXT",
                "7",
                "-LAYER",
                "M",
                "L1",
                Enter,
                "-STYLE",
                "NEWTS",
                "txt",
                "9",
                "0.8",
                "0",
                "N",
                "N",
                "N"
            );

        private static void AssertKept(CadDocument document)
        {
            Assert.True(document.Database.LayerTable.Has("L1"));
            Assert.True(document.Database.TextStyleTable.Has("NEWTS"));
            Assert.Equal(7.0, document.Database.Dimtxt, 6);
            Assert.Equal("L1", document.Database.Clayer);
            Assert.Equal("NEWTS", document.Database.Textstyle);
        }

        [Fact]
        public void TheBlockGoesBackAndTheRestStays()
        {
            CadDocument document = Door();
            string block = Block(document);
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");
            Change(session);

            Run(session, "BCLOSE", "D");

            Assert.Null(document.BlockEditor);
            Assert.Equal(block, Block(document));
            AssertKept(document);
            Assert.True(document.IsModified);
            AssertReopens(document);
        }

        [Fact]
        public void UTakesBackWhatStayedAndRedoPutsItAgain()
        {
            CadDocument document = Door();
            string block = Block(document);
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");
            Change(session);
            Run(session, "BCLOSE", "D");

            Run(session, "U");

            Assert.False(document.Database.LayerTable.Has("L1"));
            Assert.False(document.Database.TextStyleTable.Has("NEWTS"));
            Assert.Equal(block, Block(document));
            Run(session, "REDO");
            AssertKept(document);
            Assert.Equal(block, Block(document));
        }

        [Fact]
        public void AfterABsaveTheSavedBlockStaysAndWhatCameLaterGoes()
        {
            CadDocument document = Door();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR", "LINE", P(0, 0), P(0, 2100), Enter, "BSAVE");
            string saved = Block(document);
            Run(session, "ERASE", P(450, 0), Enter, "-LAYER", "M", "L1", Enter);

            Run(session, "BCLOSE", "D");

            Assert.Equal(saved, Block(document));
            Assert.True(document.Database.LayerTable.Has("L1"));
            AssertReopens(document);
        }

        [Fact]
        public void ADimensionAddedOrMovedInTheEditorGoesBackWithItsPicture()
        {
            CadDocument document = Door();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR", "DIMLINEAR", P(0, 0), P(900, 0), P(450, 200));
            Run(session, "BSAVE");
            DxfDimension dimension = document.Database.BlockTable["DOOR"].OfType<DxfDimension>().Single();
            string picture = Picture(document, dimension);

            Run(session, "MOVE", new[] { dimension.Handle }, Enter, P(0, 0), P(0, 300), "-LAYER", "M", "L1", Enter);
            Run(session, "BCLOSE", "D");

            DxfDimension back = document.Database.BlockTable["DOOR"].OfType<DxfDimension>().Single(d => !d.IsErased);
            Assert.Equal(picture, Picture(document, back));
            Assert.True(document.Database.LayerTable.Has("L1"));
            AssertReopens(document);
        }

        private static string Picture(CadDocument document, DxfDimension dimension)
        {
            string picture = string.Join(
                ";",
                dimension
                    .DimBlock.Where(e => !e.IsErased)
                    .OfType<DxfLine>()
                    .Select(l => l.StartPoint + " " + l.EndPoint)
            );
            Assert.NotEmpty(picture);
            return picture;
        }

        [Fact]
        public void ANewBlockNeverSavedIsNotMadeAndTheLayerStays()
        {
            CadDocument document = Door();
            CadCommandSession session = Start(document, "-BEDIT", "NEWB", "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "-LAYER", "M", "L1", Enter);

            Run(session, "BCLOSE", "D");

            Assert.False(document.Database.BlockTable.Has("NEWB"));
            Assert.True(document.Database.LayerTable.Has("L1"));
            AssertReopens(document);
        }

        // A block DOOR of a line on a layer, in a linetype, a text in a style, a dimension in a style, a multileader in a
        // style and a reference to a block PANE, none of them used by anything else.
        private static CadCommandSession DoorOfNamedThings()
        {
            CadDocument document = Door();
            DxfDatabase database = document.Database;
            CadCommandSession session = Start(document);
            Run(session, "-LAYER", "M", "LX", Enter, "-BEDIT", "DOOR", "BCLOSE", "D");
            Run(
                session,
                "-LINETYPE",
                "L",
                "DASHED",
                "acadiso.lin",
                Enter,
                "-STYLE",
                "TSX",
                "txt",
                "0",
                "1",
                "0",
                "N",
                "N",
                "N",
                "-DIMSTYLE",
                "S",
                "DSX",
                "-BEDIT",
                "DOOR",
                "(entmake '((0 . \"LINE\") (8 . \"LX\") (6 . \"DASHED\") (10 0.0 10.0 0.0) (11 9.0 10.0 0.0)))",
                "(entmake '((0 . \"TEXT\") (8 . \"LX\") (7 . \"TSX\") (10 0.0 20.0 0.0) (40 . 2.5) (1 . \"word\")))",
                "DIMLINEAR",
                P(0, 0),
                P(900, 0),
                P(450, 200),
                "-BLOCK",
                "PANE",
                P(0, 10),
                "L",
                Enter,
                "-INSERT",
                "PANE",
                P(0, 30),
                "1",
                "1",
                "0",
                "BCLOSE",
                "S"
            );
            Assert.True(database.BlockTable.Has("PANE"));
            Assert.Contains(database.BlockTable["DOOR"], e => e.Linetype == "DASHED" && !e.IsErased);
            Run(session, "-DIMSTYLE", "R", "ISO-25", "(setvar \"TEXTSTYLE\" \"Standard\")", "-LAYER", "S", "0", Enter);
            return session;
        }

        private static string Named(CadDocument document) =>
            string.Join(
                ";",
                document
                    .Database.BlockTable["DOOR"]
                    .Where(e => !e.IsErased)
                    .Select(e =>
                        e.GetType().Name
                        + " "
                        + e.Layer
                        + " "
                        + (e as DxfDBText)?.TextStyleName
                        + " "
                        + (e as DxfDimension)?.DimensionStyleName
                        + " "
                        + (e as DxfBlockReference)?.BlockTableRecord?.Name
                    )
            );

        [Fact]
        public void WhatWasPurgedInTheEditorAndTheOpenedBlockNeedsStays()
        {
            CadCommandSession session = DoorOfNamedThings();
            CadDocument document = session.Document;
            string named = Named(document);

            Run(session, "-BEDIT", "DOOR", "ERASE", "ALL", Enter, "-PURGE", "A", "*", "N", "-PURGE", "A", "*", "N");
            Assert.False(document.Database.LayerTable.Has("LX"));
            Run(session, "BCLOSE", "D");

            Assert.Equal(named, Named(document));
            Assert.True(document.Database.LayerTable.Has("LX"), "LX");
            Assert.True(document.Database.LinetypeTable.Has("DASHED"), "DASHED");
            Assert.True(document.Database.TextStyleTable.Has("TSX"), "TSX");
            Assert.True(document.Database.DimStyleTable.Has("DSX"), "DSX");
            Assert.True(document.Database.BlockTable.Has("PANE"), "PANE");
            AssertReopens(document);
        }

        [Fact]
        public void WhatWasRenamedInTheEditorKeepsItsNewNameInTheBlockPutBack()
        {
            CadCommandSession session = DoorOfNamedThings();
            CadDocument document = session.Document;
            string named = Named(document);

            Run(session, "-BEDIT", "DOOR", "ERASE", "ALL", Enter);
            Run(session, "-RENAME", "LA", "LX", "LY", "-RENAME", "S", "TSX", "TSY", "-RENAME", "D", "DSX", "DSY");
            Run(session, "-RENAME", "B", "PANE", "SASH", "BCLOSE", "D");

            Assert.Equal(
                named.Replace("LX", "LY").Replace("TSX", "TSY").Replace("DSX", "DSY").Replace("PANE", "SASH"),
                Named(document)
            );
            Assert.False(document.Database.LayerTable.Has("LX"));
            Assert.False(document.Database.BlockTable.Has("PANE"));
            AssertReopens(document);
        }

        [Fact]
        public void AMultileaderStylePurgedInTheEditorComesBackWithItsBlock()
        {
            CadDocument document = Door();
            document.Database.MLeaderStyleDictionary.SetAt("BIGM", new DxfMLeaderStyle { TextHeight = 8.0 });
            CadCommandSession session = Start(document, "(setvar \"CMLEADERSTYLE\" \"BIGM\")", "-BEDIT", "DOOR");
            Run(session, "MLEADER", P(0, 0), P(100, 100), "abc", "BSAVE", "BCLOSE");
            Run(session, "(setvar \"CMLEADERSTYLE\" \"Standard\")", "-BEDIT", "DOOR", "ERASE", "ALL", Enter);
            Run(session, "-PURGE", "A", "*", "N");

            Run(session, "BCLOSE", "D");

            DxfMLeader mleader = document.Database.BlockTable["DOOR"].OfType<DxfMLeader>().Single(m => !m.IsErased);
            Assert.Equal("BIGM", mleader.MLeaderStyle);
            AssertReopens(document);
        }

        private const string Members =
            "(vl-remove nil (mapcar '(lambda (p) (if (= (car p) 340) (cdr (assoc 0 (entget (cdr p)))))) "
            + "(dictsearch (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_GROUP\"))) \"G1\")))";

        private static string Say(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        // A group of the block's line and a line added to it: the editor's session erases both and makes a layer. Another group,
        // made in the editor of a line drawn there, loses the line with the discard.
        [Fact]
        public void AGroupOfTheBlocksObjectsComesBackWithThem()
        {
            CadDocument document = Door();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR", "LINE", P(0, 5), P(9, 5), Enter);
            Run(session, "(command \"_.-GROUP\" \"_C\" \"G1\" \"\" \"_ALL\" \"\")", "BSAVE");
            Assert.Equal("(\"LINE\" \"LINE\")", Say(session, Members));

            Run(session, "ERASE", "ALL", Enter, "-LAYER", "M", "L1", Enter, "BCLOSE", "D");
            Assert.Equal("(\"LINE\" \"LINE\")", Say(session, Members));
            AssertReopens(document);

            Run(session, "-BEDIT", "DOOR", "LINE", P(0, 7), P(9, 7), Enter);
            Run(session, "(command \"_.-GROUP\" \"_C\" \"G2\" \"\" (entlast) \"\")", "-LAYER", "M", "L2", Enter);
            Run(session, "BCLOSE", "D");

            Assert.Equal("(\"LINE\" \"LINE\")", Say(session, Members));
            Assert.Equal("nil", Say(session, Members.Replace("G1", "G2")));
            AssertReopens(document);
        }

        [Fact]
        public void BsaveasKeepsWhatWasMadeInTheEditor()
        {
            CadDocument document = Door();
            string block = Block(document);
            CadCommandSession session = Start(document, "-BEDIT", "DOOR", "LINE", P(0, 0), P(0, 2100), Enter);
            Run(session, "-LAYER", "M", "L1", Enter);

            Run(session, "BSAVEAS", "DOOR2", "BCLOSE", "D");

            Assert.Equal(block, Block(document));
            Assert.True(document.Database.BlockTable.Has("DOOR2"));
            Assert.True(document.Database.LayerTable.Has("L1"));
            AssertReopens(document);
        }
    }
}
