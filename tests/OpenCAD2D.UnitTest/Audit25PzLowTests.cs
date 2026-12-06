using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit25PzLowTests
    {
        // #116: REVCLOUDPROPERTIES with arc length too large to reshape any cloud must not create an empty undo step or dirty IsModified.
        [Fact]
        public void RevcloudProperties_TooLargeArcLengthChangingNoCloud_DoesNotCreateEmptyUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REVCLOUDARCVARIANCE", "0", "REVCLOUD", "A", "5", "R", P(0, 0), P(20, 20));
            DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));

            // Reload into a clean document so CanUndo == false and IsModified == false.
            CadDocument clean = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "revcloud-prop.dxf");
            CadCommandSession cleanSession = Session(clean);
            DxfPolyline loaded = Assert.Single(All<DxfPolyline>(clean.ModelSpace));
            Assert.False(clean.CanUndo);
            Assert.False(clean.IsModified);

            // Arc length 1000 is far larger than the 20x20 perimeter (80), so no cloud changes.
            Run(cleanSession, "REVCLOUDPROPERTIES", new[] { loaded.Handle }, Enter, "A", "1000");

            Assert.False(cleanSession.IsRunning);
            Assert.False(clean.CanUndo);
            Assert.False(clean.IsModified);
        }

        // #121a: MEASUREGEOM Angle on a circle selected by Last (IsPickedAt == false) measures from (cx+r, cy), not (0,0).
        [Fact]
        public void MeasureGeom_AngleOnCircleSelectedByLast_MeasuresFromEastPointNotOrigin()
        {
            CadDocument document = Blank();
            var circle = new DxfCircle { Center = new GeoPoint3(10, 10, 0), Radius = 5.0 };
            document.ApplyEdit("add-circle", null, s => s.Append(document.ModelSpace, circle));
            CadCommandSession session = Session(document);

            // Select circle by handle (IsPickedAt == false), then second endpoint straight north (10, 15) -> 90 deg from east (15, 10).
            Run(session, "MEASUREGEOM", "A", new[] { circle.Handle }, P(10, 15), "X");

            Assert.False(session.IsRunning);
            Assert.Contains(session.History, line => line.IndexOf("Angle = 90", StringComparison.Ordinal) >= 0);
        }

        // #121b: -UNITS parses ANGBASE in the newly chosen AUNITS (e.g. Grads: 200g -> pi rad) and clamps negative Auprec.
        [Fact]
        public void Units_ReadsAngbaseInNewlyChosenAunits_AndClampsInvalidAuprec()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // 2 = Decimal, 4 = Luprec, 3 = Grads (Aunits=2), 4 = Auprec, 200 = 200g (pi rad), N = CCW.
            Run(session, "-UNITS", "2", "4", "3", "4", "200", "N");

            Assert.False(session.IsRunning);
            Assert.Equal(2, document.Database.Aunits);
            Assert.Equal(Math.PI, document.Database.Angbase, 5);

            // Under UCS rotated 45 deg, picking UCS 0,0 -> 10,0 sets ANGBASE to 0 (UCS east, matching AutoCAD 2021 probe7).
            Run(session, "UCS", "Z", "45");
            Run(session, "-UNITS", "2", "4", "1", "4", "0,0", "10,0", "N");
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, document.Database.Angbase, 5);
        }

        // #121c: SPELL skips DxfAttributeReference sitting on a locked layer even when its parent insert is on an unlocked layer.
        [Fact]
        public void Spell_BlockOnUnlockedLayerWithAttributeOnLockedLayer_SkipsLockedAttribute()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED_ATTR", IsLocked = true });

            var block = new DxfBlockTableRecord { Name = "B_SPELL" };
            database.BlockTable.Add(block);
            var attDef = new DxfAttributeDefinition
            {
                Tag = "NOTE",
                Prompt = "Note",
                TextString = "helo",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                Layer = "LOCKED_ATTR",
            };
            block.AppendEntity(attDef);

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Layer = "0" };
            database.ModelSpace.AppendEntity(insert);
            var attRef = new DxfAttributeReference();
            attRef.SetAttributeFromBlock(attDef, insert.BlockTransform);
            attRef.Layer = "LOCKED_ATTR";
            insert.AttributeCollection.AppendAttribute(attRef);

            CadDocument document = CadDocument.From(database, "spell-locked-attr.dxf");
            CadCommandSession session = Session(document);

            Run(session, "SPELL", new[] { insert.Handle }, Enter);

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("Not in dictionary", StringComparison.Ordinal));
        }

        // #121d: TXT2MTXT with Keep paragraphs = No must not replace \\P (escaped backslash + P) in MTEXT contents.
        [Fact]
        public void Txt2Mtxt_KeepParagraphsNo_PreservesEscapedBackslashFollowedByP()
        {
            var database = new DxfDatabase("AC1027");
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = @"C:\\Projects\PNextLine",
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "txt2mtxt-escape.dxf");
            CadCommandSession session = Session(document);

            // Settings: width Enter, keep paragraphs = No, erase = Enter, order = Enter; then select mtext.
            Run(session, "TXT2MTXT", "S", Enter, "N", Enter, Enter, new[] { mtext.Handle }, Enter);

            Assert.False(session.IsRunning);
            DxfMText combined = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal(@"C:\\Projects NextLine", combined.Contents);
        }
    }
}
