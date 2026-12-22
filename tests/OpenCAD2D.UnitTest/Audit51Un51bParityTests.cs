using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for audit51 package un51b (rows 3, 4, 5 OpenCAD2D side, 11, 12 and 13), each checked against
    /// AutoCAD 2021 headless accoreconsole transcripts.
    /// </summary>
    public sealed class Audit51Un51bParityTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = new Tolerance(1E-6, 1E-5);
            return Run(session, inputs);
        }

        #region Row 3: -PURGE All (zero-length/empty text), Mlinestyles, anonymous blocks and Defpoints

        [Fact]
        public void Row03_PurgeAll_PurgesZeroLengthGeometryAndEmptyTextObjects()
        {
            // Measured in AutoCAD 2021 (04-purge-all-nested.utf8.txt:184-189, 232, 237):
            // -PURGE All deletes zero-length geometry and empty text objects before asking name(s) and verify.
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_ONLY_ZLINE" });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 0, 0)) { Layer = "L_ONLY_ZLINE" }
            );
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(5, 0, 0),
                    Height = 2.5,
                    TextString = "   ",
                }
            );
            var keptLine = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(20, 10, 0));
            db.ModelSpace.AppendEntity(keptLine);
            CadDocument document = CadDocument.From(db, "purge-all-z.dxf");

            CadCommandSession session = Start(document, "-PURGE", "A", "*", "N");

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { keptLine.Handle }, All<DxfLine>(document.ModelSpace).Select(l => l.Handle));
            Assert.Empty(All<DxfDBText>(document.ModelSpace));
            Assert.False(document.Database.LayerTable.Has("L_ONLY_ZLINE"));
            Assert.Contains("1 zero-length geometry object deleted.", session.History);
            Assert.Contains("1 empty text object deleted.", session.History);
            Assert.True(document.Undo());
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.True(document.Database.LayerTable.Has("L_ONLY_ZLINE"));
        }

        [Fact]
        public void Row03_PurgeMlinestyles_AndPurgeDialog_DeleteUnusedAndKeepCurrentUsedAndStandard()
        {
            // Measured in AutoCAD 2021 (07-purge-deep.utf8.txt:56-68; un51b probe2:168-180):
            // -PURGE M * N deletes ML_FREE ("Deleting mlinestyle \"ML_FREE\"." / "1 mlinestyle deleted.") and
            // keeps Standard, CMLSTYLE (ML_CUR) and styles referenced by an MLINE (ML_USED).
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            db.AddMlineStyle("ML_CUR", new DxfMlineStyleSettings());
            db.AddMlineStyle("ML_USED", new DxfMlineStyleSettings());
            db.AddMlineStyle("ML_FREE", new DxfMlineStyleSettings());

            CadCommandSession setup = Start(document, "CMLSTYLE", "ML_USED", "MLINE", P(0, 0), P(10, 0), Enter);
            Run(setup, "CMLSTYLE", "ML_CUR");

            // Check PURGE dialog lists Multiline Styles properly (ML_FREE purgeable; Standard, ML_CUR, ML_USED in use).
            CadPurgeRequest shown = null;
            CadCommandSession dialogSession = Session(document);
            dialogSession.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    shown = (CadPurgeRequest)e.Payload;
                    e.Handled = true;
                }
            };
            Run(dialogSession, "PURGE");
            Assert.NotNull(shown);
            CadPurgeCategory purgeableMl = Assert.Single(shown.Purgeable, k => k.Name == "Multiline Styles");
            Assert.Equal(new[] { "ML_FREE" }, purgeableMl.Items.Select(i => i.Name));
            CadPurgeCategory inUseMl = Assert.Single(shown.InUse, k => k.Name == "Multiline Styles");
            Assert.Contains(inUseMl.Items, i => string.Equals(i.Name, "Standard", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(inUseMl.Items, i => string.Equals(i.Name, "ML_CUR", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(inUseMl.Items, i => string.Equals(i.Name, "ML_USED", StringComparison.OrdinalIgnoreCase));

            // Now run -PURGE M * N.
            CadCommandSession session = Start(document, "-PURGE", "M", "*", "N");
            Assert.False(session.IsRunning);
            Assert.Contains("Deleting mlinestyle \"ML_FREE\".", session.History);
            Assert.Contains("1 mlinestyle deleted.", session.History);
            Assert.False(db.MLStyleDictionary.Contains("ML_FREE"));
            Assert.True(db.MLStyleDictionary.Contains("ML_CUR"));
            Assert.True(db.MLStyleDictionary.Contains("ML_USED"));
            Assert.True(db.MLStyleDictionary.Contains("Standard"));

            Assert.True(document.Undo());
            Assert.True(document.Database.MLStyleDictionary.Contains("ML_FREE"));
        }

        [Fact]
        public void Row03_PurgeBlocksAndLayers_PurgeUnreferencedAnonymousBlocksAndDefpoints()
        {
            // Measured in AutoCAD 2021 (10b-final-checks.utf8.txt:66-87; un51b probe2:123-136):
            // -PURGE B * N deletes unused anonymous blocks (*D0, *U2) while keeping referenced anonymous blocks;
            // once nothing references Defpoints, -PURGE LA Defpoints N deletes Defpoints.
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Defpoints" });
            var freeDim = new DxfBlockTableRecord { Name = "D_FREE_TMP" };
            db.BlockTable.Add(freeDim);
            freeDim.AppendEntity(new DxfDBPoint(new GeoPoint3(0, 0, 0)) { Layer = "Defpoints" });
            var used = new DxfBlockTableRecord { Name = "U_USED_TMP" };
            db.BlockTable.Add(used);
            used.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), used));
            // Make *D0 an unreferenced anonymous dim block (holding a point on Defpoints) and *U1 a referenced anonymous block.
            db = DxfDatabase.Parse(db.ToText().Replace("D_FREE_TMP", "*D0").Replace("U_USED_TMP", "*U1"));
            CadDocument document = CadDocument.From(db, "anon-defpoints.dxf");
            string dimBlockName = "*D0";

            // PURGE dialog stays as base and excludes anonymous blocks (*D0, *U1) from both Purgeable and InUse.
            CadPurgeRequest dialogShown = null;
            CadCommandSession dialogSession = Session(document);
            dialogSession.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    dialogShown = (CadPurgeRequest)e.Payload;
                    e.Handled = true;
                }
            };
            Run(dialogSession, "PURGE");
            Assert.NotNull(dialogShown);
            CadPurgeCategory purgeableBlocks = Assert.Single(dialogShown.Purgeable, k => k.Name == "Blocks");
            Assert.DoesNotContain(purgeableBlocks.Items, i => i.Name.StartsWith("*", StringComparison.Ordinal));
            CadPurgeCategory inUseBlocks = Assert.Single(dialogShown.InUse, k => k.Name == "Blocks");
            Assert.DoesNotContain(inUseBlocks.Items, i => i.Name.StartsWith("*", StringComparison.Ordinal));

            // While *D0 holds points on Defpoints, Defpoints cannot be purged.
            CadCommandSession session = Start(document, "-PURGE", "LA", "Defpoints", "N");
            Assert.Equal("No unreferenced layers found.", session.History.Last());
            Assert.True(db.LayerTable.Has("Defpoints"));

            // -PURGE B * N purges *D... and keeps *U1.
            Run(session, "-PURGE", "B", "*", "N");
            Assert.Contains("Deleting block \"" + dimBlockName + "\".", session.History);
            Assert.Contains("1 block deleted.", session.History);
            Assert.False(db.BlockTable.Has(dimBlockName));
            Assert.True(db.BlockTable.Has("*U1"));

            // Now Defpoints is unreferenced and is purged.
            Run(session, "-PURGE", "LA", "Defpoints", "N");
            Assert.Contains("Deleting layer \"Defpoints\".", session.History);
            Assert.Contains("1 layer deleted.", session.History);
            Assert.False(db.LayerTable.Has("Defpoints"));
            AssertReopens(document);

            Assert.True(document.Undo());
            Assert.True(document.Database.LayerTable.Has("Defpoints"));
        }

        #endregion

        #region Row 4: -PURGE Zero-length geometry for ELLIPSE, 2D/3D POLYLINE, SPLINE

        [Fact]
        public void Row04_PurgeZeroLength_PurgesEllipseHeavyPolyline2dPolyline3dAndSpline()
        {
            // Measured in AutoCAD 2021 (10b-final-checks.utf8.txt:125-183; un51b probe2:191-285):
            // -PURGE Z erases zero-length ELLIPSE, heavy 2D POLYLINE, 3D POLYLINE and SPLINE while keeping
            // non-zero-length curves (and circles/ellipses whose perimeter exceeds the 1e-6 threshold).
            var db = new DxfDatabase("AC1027");

            // Zero-length curves (to be deleted under tolerance 1e-6):
            var tinyEllipse = new DxfEllipse(
                new GeoPoint3(1, 0, 0),
                Up,
                new GeoVector3(1E-9, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            db.ModelSpace.AppendEntity(tinyEllipse);

            var zeroPl2d = new DxfPolyline2d();
            db.ModelSpace.AppendEntity(zeroPl2d);
            zeroPl2d.AppendVertex(new DxfVertex2d { Position = new GeoPoint3(2, 0, 0) });
            zeroPl2d.AppendVertex(new DxfVertex2d { Position = new GeoPoint3(2, 0, 0) });

            var zeroPl3d = new DxfPolyline3d();
            db.ModelSpace.AppendEntity(zeroPl3d);
            zeroPl3d.AppendVertex(new DxfPolylineVertex3d { Position = new GeoPoint3(3, 0, 0) });
            zeroPl3d.AppendVertex(new DxfPolylineVertex3d { Position = new GeoPoint3(3, 0, 0) });

            var zeroSpline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(4, 0, 0),
                    new GeoPoint3(4, 0, 0),
                    new GeoPoint3(4, 0, 0),
                    new GeoPoint3(4, 0, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                Array.Empty<double>(),
                1E-10,
                1E-10
            );
            db.ModelSpace.AppendEntity(zeroSpline);

            // Non-zero-length curves (to be kept under tolerance 1e-6):
            var keptCircle = new DxfCircle(new GeoPoint3(10, 0, 0), Up, 1E-6); // circumference ~6.28e-6 > 1e-6
            db.ModelSpace.AppendEntity(keptCircle);
            var keptEllipse = new DxfEllipse(
                new GeoPoint3(11, 0, 0),
                Up,
                new GeoVector3(1E-6, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            db.ModelSpace.AppendEntity(keptEllipse);
            var keptPl2d = new DxfPolyline2d();
            db.ModelSpace.AppendEntity(keptPl2d);
            keptPl2d.AppendVertex(new DxfVertex2d { Position = new GeoPoint3(12, 0, 0) });
            keptPl2d.AppendVertex(new DxfVertex2d { Position = new GeoPoint3(12.01, 0, 0) });
            var keptPl3d = new DxfPolyline3d();
            db.ModelSpace.AppendEntity(keptPl3d);
            keptPl3d.AppendVertex(new DxfPolylineVertex3d { Position = new GeoPoint3(13, 0, 0) });
            keptPl3d.AppendVertex(new DxfPolylineVertex3d { Position = new GeoPoint3(13, 0, 0.01) });
            var keptSpline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(14, 0, 0),
                    new GeoPoint3(14.01, 0, 0),
                    new GeoPoint3(14.02, 0, 0),
                    new GeoPoint3(14.03, 0, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                Array.Empty<double>(),
                1E-10,
                1E-10
            );
            db.ModelSpace.AppendEntity(keptSpline);

            CadDocument document = CadDocument.From(db, "zero-curves.dxf");
            CadCommandSession session = Start(document, "-PURGE", "Z");

            Assert.False(session.IsRunning);
            Assert.Equal("4 zero-length geometry objects deleted.", session.History.Last());
            Assert.Single(All<DxfCircle>(document.ModelSpace));
            Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Assert.Single(All<DxfPolyline2d>(document.ModelSpace));
            Assert.Single(All<DxfPolyline3d>(document.ModelSpace));
            Assert.Single(All<DxfSpline>(document.ModelSpace));
        }

        #endregion

        #region Row 5 (OpenCAD2D side): AUDIT Erased N objects

        [Fact]
        public void Row05_AuditYes_ReportsActualErasedObjectCountForNonFiniteEntity()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(123.456, 0, 0), new GeoPoint3(20, 0, 0)));
            string bad = db.ToText().Replace("123.456", "NaN");
            Assert.Contains("NaN", bad);

            CadDocument document = CadDocument.Open(new MemoryStream(Encoding.UTF8.GetBytes(bad)), "nan.dxf");
            CadCommandSession session = Start(document, "AUDIT", "Yes");

            Assert.Contains("Total errors found 1 fixed 1", session.History);
            Assert.Equal("Erased 1 objects", session.History.Last());
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        #endregion

        #region Row 11: -PURGE Verify output, single pass, refusal wording, alphabetical order, silent zero

        [Fact]
        public void Row11_PurgeVerifyYes_IsSilentOnDeletesSinglePassAndInlineNoUnreferenced()
        {
            // Measured in AutoCAD 2021 (03:406-411, 07:149-166, 10b:199-230, un51b probe2:54-95):
            // Verify = Yes does NOT print "Deleting ..." or "N ... deleted.", runs only ONE pass (does not ask
            // newly exposed nested blocks or layers), and in -PURGE All prints "No unreferenced ... found." inline.
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_NESTED" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_OTHER" });
            var inner = new DxfBlockTableRecord { Name = "B_IN" };
            db.BlockTable.Add(inner);
            inner.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var outer = new DxfBlockTableRecord { Name = "B_OUT" };
            db.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            outer.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)) { Layer = "L_NESTED" });
            CadDocument document = CadDocument.From(db, "verify-all.dxf");

            CadCommandSession session = Start(document, "-PURGE", "A", "*", "Y");
            Assert.Equal("Purge block \"B_OUT\"? <N>", session.PromptText);
            Run(session, "Y");
            Assert.Equal("Purge layer \"L_OTHER\"? <N>", session.PromptText);
            Run(session, "N");

            // ISO-25 is current in this drawing, so the unused dimension style Standard is offered too (AutoCAD 2021, ms2).
            Assert.Equal("Purge dimension style \"Standard\"? <N>", session.PromptText);
            Run(session, "N");

            Assert.False(session.IsRunning);
            Assert.False(db.BlockTable.Has("B_OUT"));
            Assert.True(db.BlockTable.Has("B_IN"));
            Assert.True(db.LayerTable.Has("L_NESTED"));
            Assert.True(db.LayerTable.Has("L_OTHER"));
            Assert.DoesNotContain(session.History, l => l.StartsWith("Deleting ", StringComparison.Ordinal));
            Assert.DoesNotContain(session.History, l => l.EndsWith(" deleted.", StringComparison.Ordinal));
            Assert.Contains("No unreferenced linetypes found.", session.History);
            Assert.DoesNotContain("No unreferenced blocks found.", session.History);
            Assert.DoesNotContain("No unreferenced layers found.", session.History);
        }

        [Fact]
        public void Row11_PurgeVerifyAndItemPrompts_RefuseInvalidKeywordWithYesOrNoPlease()
        {
            // Measured in AutoCAD 2021 (07-purge-deep.utf8.txt:84-90).
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_V1" });
            CadDocument document = CadDocument.From(db, "verify-refusal.dxf");

            CadCommandSession session = Start(document, "-PURGE", "LA", "L_V*", "abc");
            Assert.Contains("Yes or No, please.", session.History);
            Assert.Equal("Verify each name to be purged? [Yes/No] <Y>:", session.PromptText);

            int before = session.History.Count(l => l == "Yes or No, please.");
            Run(session, "Y", "abc");
            Assert.Equal(before + 1, session.History.Count(l => l == "Yes or No, please."));
            Assert.Equal("Purge layer \"L_V1\"? <N>", session.PromptText);
            Run(session, "N");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row11_PurgeNestedBlocksVerifyNo_PrintsDeletedNamesInAlphabeticalOrder()
        {
            // Measured in AutoCAD 2021 (03-purge-options.utf8.txt:343-347):
            // B_OUTER -> B_MID -> B_INNER2 alongside B_INNER prints B_INNER, B_INNER2, B_MID, B_OUTER.
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "B_INNER" };
            var inner2 = new DxfBlockTableRecord { Name = "B_INNER2" };
            var mid = new DxfBlockTableRecord { Name = "B_MID" };
            var outer = new DxfBlockTableRecord { Name = "B_OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(inner2);
            db.BlockTable.Add(mid);
            db.BlockTable.Add(outer);
            inner.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            inner2.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            mid.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner2));
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), mid));
            CadDocument document = CadDocument.From(db, "nested-alpha.dxf");

            CadCommandSession session = Start(document, "-PURGE", "B", "*", "N");
            List<string> lines = session
                .History.SkipWhile(l => !l.StartsWith("Deleting block ", StringComparison.Ordinal))
                .ToList();

            Assert.Equal(
                new[]
                {
                    "Deleting block \"B_INNER\".",
                    "Deleting block \"B_INNER2\".",
                    "Deleting block \"B_MID\".",
                    "Deleting block \"B_OUTER\".",
                    "4 blocks deleted.",
                },
                lines
            );
        }

        [Fact]
        public void Row11_PurgeZeroLengthAndEmptyText_AreSilentWhenZeroObjectsFound()
        {
            // Measured in AutoCAD 2021 (03-purge-options.utf8.txt:533-537, 544-548).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-PURGE", "Z");
            Assert.DoesNotContain(session.History, l => l.Contains("deleted."));

            Run(session, "-PURGE", "E");
            Assert.DoesNotContain(session.History, l => l.Contains("deleted."));
        }

        #endregion

        #region Row 12: -RENAME Material/dEtailviewstyle/seCtionviewstyle, empty Enter, RENAME dialog Core

        [Fact]
        public void Row12_RenameTyped_MaterialDetailAndSectionViewStyles_PromptAndExitOnEmptyEnter()
        {
            // Measured in AutoCAD 2021 (06b-rename-all-types.utf8.txt:484-510; un51b probe2:287-337).
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "-RENAME", "M");
            Assert.Equal("Enter old material name:", session.PromptText);
            Run(session, "Global");
            Assert.Contains("Cannot rename material \"Global\".", session.History);
            Assert.Equal("Enter old material name:", session.PromptText);
            Run(session, "ByLayer");
            Assert.Contains("Cannot rename material \"ByLayer\".", session.History);
            Run(session, "ByBlock");
            Assert.Contains("Cannot rename material \"ByBlock\".", session.History);
            Run(session, "NO_MAT");
            Assert.Contains("Cannot find material \"NO_MAT\"", session.History);
            Assert.DoesNotContain("Cannot find material \"NO_MAT\".", session.History);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            session = Start(document, "-RENAME", "E");
            Assert.Equal("Enter old detail view style name:", session.PromptText);
            Run(session, "NO_DE");
            Assert.Contains("Cannot find detail view style \"NO_DE\"", session.History);
            Assert.DoesNotContain("Cannot find detail view style \"NO_DE\".", session.History);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            session = Start(document, "-RENAME", "C");
            Assert.Equal("Enter old section view style name:", session.PromptText);
            Run(session, "NO_SE");
            Assert.Contains("Cannot find section view style \"NO_SE\"", session.History);
            Assert.DoesNotContain("Cannot find section view style \"NO_SE\".", session.History);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row12_RenameTyped_MaterialDetailAndSectionViewStyles_FindAndRenameExistingObjectsWithUndo()
        {
            // Measured in AutoCAD 2021 (un51b probe_r2 / probe_r2b / probe_r3):
            // -RENAME Material renames entries in ACAD_MATERIAL (updating group 1) and ends on collisions without *Invalid*;
            // dEtailviewstyle and seCtionviewstyle rename non-built-in entries in ACAD_DETAILVIEWSTYLE / ACAD_SECTIONVIEWSTYLE
            // (preserving group 3 description, updating the AcDbModelDocViewStyle group 300 name, updating CVIEWDETAILSTYLE /
            // CVIEWSECTIONSTYLE when the renamed user style is current, and ending on collisions without *Invalid*).
            var seed = new DxfDatabase("AC1032");
            seed.NamedObjectsDictionary.SetAt("ACAD_MATERIAL", new DxfDBDictionary());
            seed.MaterialDictionary.SetAt("Concrete", new DxfXrecord());
            seed.MaterialDictionary.SetAt("Steel", new DxfXrecord());
            seed.NamedObjectsDictionary.SetAt("ACAD_DETAILVIEWSTYLE", new DxfDBDictionary());
            seed.DetailViewStyleDictionary.SetAt("Imperial24", new DxfXrecord());
            seed.DetailViewStyleDictionary.SetAt("MyDetail", new DxfXrecord());
            seed.DetailViewStyleDictionary.SetAt("MyDetailB", new DxfXrecord());
            seed.NamedObjectsDictionary.SetAt("ACAD_SECTIONVIEWSTYLE", new DxfDBDictionary());
            seed.SectionViewStyleDictionary.SetAt("Imperial24", new DxfXrecord());
            seed.SectionViewStyleDictionary.SetAt("MySection", new DxfXrecord());
            seed.SectionViewStyleDictionary.SetAt("MySectionB", new DxfXrecord());

            string dxf = seed.ToText();
            dxf = ReplaceXrecord(
                dxf,
                seed.MaterialDictionary.GetAt("Concrete").Handle,
                "MATERIAL",
                "100\nAcDbMaterial\n  1\nConcrete\n  2\n"
            );
            dxf = ReplaceXrecord(
                dxf,
                seed.MaterialDictionary.GetAt("Steel").Handle,
                "MATERIAL",
                "100\nAcDbMaterial\n  1\nSteel\n  2\n"
            );
            dxf = ReplaceXrecord(
                dxf,
                seed.DetailViewStyleDictionary.GetAt("Imperial24").Handle,
                "ACDBDETAILVIEWSTYLE",
                "100\nAcDbModelDocViewStyle\n 70\n     0\n  3\nImperial24\n290\n     1\n300\nImperial24\n100\nAcDbDetailViewStyle\n300\nDETAIL_TEMPLATE"
            );
            dxf = ReplaceXrecord(
                dxf,
                seed.DetailViewStyleDictionary.GetAt("MyDetail").Handle,
                "ACDBDETAILVIEWSTYLE",
                "100\nAcDbModelDocViewStyle\n 70\n     0\n  3\nMyDetailDesc\n290\n     0\n300\nMyDetail\n100\nAcDbDetailViewStyle\n300\nDETAIL_TEMPLATE"
            );
            dxf = ReplaceXrecord(
                dxf,
                seed.DetailViewStyleDictionary.GetAt("MyDetailB").Handle,
                "ACDBDETAILVIEWSTYLE",
                "100\nAcDbModelDocViewStyle\n 70\n     0\n  3\nMyDetailBDesc\n290\n     0\n300\nMyDetailB\n100\nAcDbDetailViewStyle\n300\nDETAIL_TEMPLATE"
            );
            dxf = ReplaceXrecord(
                dxf,
                seed.SectionViewStyleDictionary.GetAt("Imperial24").Handle,
                "ACDBSECTIONVIEWSTYLE",
                "100\nAcDbModelDocViewStyle\n 70\n     0\n  3\nImperial24\n290\n     1\n300\nImperial24\n100\nAcDbSectionViewStyle\n300\nSECTION_TEMPLATE"
            );
            dxf = ReplaceXrecord(
                dxf,
                seed.SectionViewStyleDictionary.GetAt("MySection").Handle,
                "ACDBSECTIONVIEWSTYLE",
                "100\nAcDbModelDocViewStyle\n 70\n     0\n  3\nMySectionDesc\n290\n     0\n300\nMySection\n100\nAcDbSectionViewStyle\n300\nSECTION_TEMPLATE"
            );
            dxf = ReplaceXrecord(
                dxf,
                seed.SectionViewStyleDictionary.GetAt("MySectionB").Handle,
                "ACDBSECTIONVIEWSTYLE",
                "100\nAcDbModelDocViewStyle\n 70\n     0\n  3\nMySectionBDesc\n290\n     0\n300\nMySectionB\n100\nAcDbSectionViewStyle\n300\nSECTION_TEMPLATE"
            );

            DxfDatabase db = DxfDatabase.Parse(dxf);
            db.DetailViewStyle = "Imperial24";
            db.SectionViewStyle = "Imperial24";
            CadDocument document = CadDocument.From(db, "rename-dict-styles.dxf");

            // Material: rename Concrete -> Concrete2, check group 1 in DXF, refuse collision with Steel (no *Invalid*), undo restores Concrete.
            CadCommandSession session = Start(document, "-RENAME", "M", "Concrete", "Concrete2");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.MaterialDictionary.Contains("Concrete"));
            Assert.True(document.Database.MaterialDictionary.Contains("Concrete2"));
            Assert.Contains("\n  1\nConcrete2\n", document.Database.ToText());

            Run(session, "-RENAME", "M", "Concrete2", "Steel");
            Assert.False(session.IsRunning);
            Assert.Equal("A material named \"Steel\" already exists.", session.History.Last());
            Assert.True(document.Database.MaterialDictionary.Contains("Concrete2"));

            // The rename that was refused is a step of no edits (AutoCAD 2021 makes one of every command): the first U takes it back.
            Assert.True(document.Undo());
            Assert.True(document.Database.MaterialDictionary.Contains("Concrete2"));
            Assert.True(document.Undo());
            Assert.True(document.Database.MaterialDictionary.Contains("Concrete"));
            Assert.False(document.Database.MaterialDictionary.Contains("Concrete2"));

            // Detail view style (non-current): rename MyDetail -> MyDetail2, preserve group 3 description and template group 300, leave CVIEWDETAILSTYLE untouched.
            Run(session, "-RENAME", "E", "MyDetail", "MyDetail2");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.DetailViewStyleDictionary.Contains("MyDetail"));
            Assert.True(document.Database.DetailViewStyleDictionary.Contains("MyDetail2"));
            Assert.Equal("Imperial24", document.Database.DetailViewStyle);
            string afterDet = document.Database.ToText();
            Assert.Contains("\n  3\nMyDetailDesc\n", afterDet);
            Assert.Contains("\n300\nMyDetail2\n", afterDet);
            Assert.Contains("\n300\nDETAIL_TEMPLATE\n", afterDet);

            // Detail view style collision writes no *Invalid*.
            Run(session, "-RENAME", "E", "MyDetail2", "MyDetailB");
            Assert.False(session.IsRunning);
            Assert.Equal("A detail view style named \"MyDetailB\" already exists.", session.History.Last());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Database.DetailViewStyleDictionary.Contains("MyDetail"));
            Assert.Equal("Imperial24", document.Database.DetailViewStyle);

            // Section view style (non-current): rename MySection -> MySection2, preserve group 3 description and template group 300, leave CVIEWSECTIONSTYLE untouched.
            Run(session, "-RENAME", "C", "MySection", "MySection2");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.SectionViewStyleDictionary.Contains("MySection"));
            Assert.True(document.Database.SectionViewStyleDictionary.Contains("MySection2"));
            Assert.Equal("Imperial24", document.Database.SectionViewStyle);
            string afterSec = document.Database.ToText();
            Assert.Contains("\n  3\nMySectionDesc\n", afterSec);
            Assert.Contains("\n300\nMySection2\n", afterSec);
            Assert.Contains("\n300\nSECTION_TEMPLATE\n", afterSec);

            // Section view style collision writes no *Invalid*.
            Run(session, "-RENAME", "C", "MySection2", "MySectionB");
            Assert.False(session.IsRunning);
            Assert.Equal("A section view style named \"MySectionB\" already exists.", session.History.Last());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Database.SectionViewStyleDictionary.Contains("MySection"));
            Assert.Equal("Imperial24", document.Database.SectionViewStyle);

            // Current user detail & section view styles: renaming updates CVIEWDETAILSTYLE / CVIEWSECTIONSTYLE, preserves group 3, and undo restores.
            DxfDatabase currentDb = DxfDatabase.Parse(dxf);
            currentDb.DetailViewStyle = "MyDetail";
            currentDb.SectionViewStyle = "MySection";
            CadDocument currentDoc = CadDocument.From(currentDb, "rename-current-viewstyles.dxf");

            CadCommandSession currentSession = Start(currentDoc, "-RENAME", "E", "MyDetail", "MyDetail3");
            Assert.False(currentSession.IsRunning);
            Assert.True(currentDoc.Database.DetailViewStyleDictionary.Contains("MyDetail3"));
            Assert.Equal("MyDetail3", currentDoc.Database.DetailViewStyle);
            Assert.Contains("\n  3\nMyDetailDesc\n", currentDoc.Database.ToText());
            Assert.True(currentDoc.Undo());
            Assert.True(currentDoc.Database.DetailViewStyleDictionary.Contains("MyDetail"));
            Assert.Equal("MyDetail", currentDoc.Database.DetailViewStyle);

            Run(currentSession, "-RENAME", "C", "MySection", "MySection3");
            Assert.False(currentSession.IsRunning);
            Assert.True(currentDoc.Database.SectionViewStyleDictionary.Contains("MySection3"));
            Assert.Equal("MySection3", currentDoc.Database.SectionViewStyle);
            Assert.Contains("\n  3\nMySectionDesc\n", currentDoc.Database.ToText());
            Assert.True(currentDoc.Undo());
            Assert.True(currentDoc.Database.SectionViewStyleDictionary.Contains("MySection"));
            Assert.Equal("MySection", currentDoc.Database.SectionViewStyle);
        }

        [Fact]
        public void Row12_RenameTyped_DetailAndSectionViewStyles_RefuseBuiltInImperial24AndMetric50()
        {
            // Measured in AutoCAD 2021 (un51b probe_r2b / probe_r3 / probe_r3b / probe_r3c / probe_r3d):
            // Built-in Imperial24 and Metric50 detail/section view styles are refused (case-insensitively, whether current
            // or non-current) with `Cannot rename <kind> "<old>".` and re-prompt; absent Metric50 writes `Cannot find ...`
            // without a trailing period.
            var seed = new DxfDatabase("AC1032");
            seed.NamedObjectsDictionary.SetAt("ACAD_DETAILVIEWSTYLE", new DxfDBDictionary());
            seed.DetailViewStyleDictionary.SetAt("Imperial24", new DxfXrecord());
            seed.DetailViewStyleDictionary.SetAt("CustomA", new DxfXrecord());
            seed.NamedObjectsDictionary.SetAt("ACAD_SECTIONVIEWSTYLE", new DxfDBDictionary());
            seed.SectionViewStyleDictionary.SetAt("Imperial24", new DxfXrecord());
            seed.SectionViewStyleDictionary.SetAt("CustomA", new DxfXrecord());
            seed.DetailViewStyle = "Imperial24";
            seed.SectionViewStyle = "Imperial24";
            CadDocument document = CadDocument.From(seed, "builtin-viewstyles.dxf");

            // Current Imperial24 (and lowercase imperial24) refused; absent Metric50 reports Cannot find without period.
            CadCommandSession session = Start(document, "-RENAME", "E", "Imperial24");
            Assert.True(session.IsRunning);
            Assert.Equal("Cannot rename detail view style \"Imperial24\".", session.History.Last());
            Assert.Equal("Enter old detail view style name:", session.PromptText);
            Run(session, "imperial24");
            Assert.Equal("Cannot rename detail view style \"imperial24\".", session.History.Last());
            Run(session, "Metric50");
            Assert.Equal("Cannot find detail view style \"Metric50\"", session.History.Last());
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.True(document.Database.DetailViewStyleDictionary.Contains("Imperial24"));
            Assert.Equal("Imperial24", document.Database.DetailViewStyle);

            session = Start(document, "-RENAME", "C", "Imperial24");
            Assert.True(session.IsRunning);
            Assert.Equal("Cannot rename section view style \"Imperial24\".", session.History.Last());
            Assert.Equal("Enter old section view style name:", session.PromptText);
            Run(session, "imperial24");
            Assert.Equal("Cannot rename section view style \"imperial24\".", session.History.Last());
            Run(session, "Metric50");
            Assert.Equal("Cannot find section view style \"Metric50\"", session.History.Last());
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.True(document.Database.SectionViewStyleDictionary.Contains("Imperial24"));
            Assert.Equal("Imperial24", document.Database.SectionViewStyle);

            // When Metric50 is present and CustomA is current, both non-current Imperial24 and Metric50 are still refused.
            document.Database.DetailViewStyleDictionary.SetAt("Metric50", new DxfXrecord());
            document.Database.SectionViewStyleDictionary.SetAt("Metric50", new DxfXrecord());
            document.Database.DetailViewStyle = "CustomA";
            document.Database.SectionViewStyle = "CustomA";

            session = Start(document, "-RENAME", "E", "Imperial24");
            Assert.Equal("Cannot rename detail view style \"Imperial24\".", session.History.Last());
            Run(session, "Metric50");
            Assert.Equal("Cannot rename detail view style \"Metric50\".", session.History.Last());
            Run(session, Enter);
            Assert.False(session.IsRunning);

            session = Start(document, "-RENAME", "C", "Imperial24");
            Assert.Equal("Cannot rename section view style \"Imperial24\".", session.History.Last());
            Run(session, "Metric50");
            Assert.Equal("Cannot rename section view style \"Metric50\".", session.History.Last());
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        private static string ReplaceXrecord(string dxf, string handle, string dxfType, string ownBody)
        {
            string marker = "  0\nXRECORD\n  5\n" + handle + "\n";
            int start = dxf.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(start >= 0, "Expected XRECORD handle " + handle);
            int sub = dxf.IndexOf("100\nAcDbXrecord\n", start, StringComparison.Ordinal);
            Assert.True(sub > start);
            int next = dxf.IndexOf("\n  0\n", sub, StringComparison.Ordinal);
            Assert.True(next > sub);
            string header = dxf.Substring(start, sub - start).Replace("  0\nXRECORD\n", "  0\n" + dxfType + "\n");
            return dxf.Substring(0, start) + header + ownBody + dxf.Substring(next);
        }

        [Fact]
        public void Row12_RenameTyped_DictionaryKinds_ExitCleanlyOnEmptyEnterAndRefuseInvalidNewName()
        {
            // Measured in AutoCAD 2021 (06b:460-482; un51b probe.out.txt).
            CadDocument document = BlankWithMLeaderStyle();
            Assert.True(CadTableStyleEditor.Add(document, "TS1", null).Succeeded);

            // Empty Enter at old table style name exits cleanly (no "Invalid table style name.").
            CadCommandSession session = Start(document, "-RENAME", "T", Enter);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Invalid table style name.", session.History);

            // Empty Enter at old multileader style name exits cleanly.
            session = Start(document, "-RENAME", "R", Enter);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Invalid multileader style name.", session.History);

            // Invalid old name like A<B says "Cannot find table style \"A<B\"" (no period).
            session = Start(document, "-RENAME", "T", "A<B");
            Assert.Contains("Cannot find table style \"A<B\"", session.History);
            Run(session, "TS1", "A<B");
            Assert.Contains("Cannot rename table style \"TS1\" to \"A<B\".", session.History);
            Assert.Equal("Enter new table style name:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row12_RenameDialog_ListsAndRenamesStandardTextAndDimStyles_ExcludesXrefLayers_AndReportsDuplicateUcs()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "XREF_PLACEHOLDER" });
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(db.ToText().Replace("XREF_PLACEHOLDER", "GRID|AXIS")),
                "rename-dialog.dxf"
            );
            document.Ucs.Save("U1");
            document.Ucs.Save("U2");

            CadRenameRequest captured = null;
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "RENAME")
                {
                    captured = (CadRenameRequest)e.Payload;
                    captured.Renames.Add(new CadRename("Text styles", "Standard", "STD_TXT"));
                    captured.Renames.Add(new CadRename("Dimension styles", "Standard", "STD_DIM"));
                    captured.Renames.Add(new CadRename("UCSs", "U1", "U2"));
                    captured.IsAccepted = true;
                    e.Handled = true;
                }
            };

            Run(session, "RENAME");

            Assert.NotNull(captured);
            Assert.Contains("Standard", captured.NamesOf("Text styles"));
            Assert.Contains("Standard", captured.NamesOf("Dimension styles"));
            Assert.DoesNotContain("GRID|AXIS", captured.NamesOf("Layers"));
            Assert.True(document.Database.TextStyleTable.Has("STD_TXT"));
            Assert.True(document.Database.DimStyleTable.Has("STD_DIM"));
            Assert.Contains("A ucs named \"U2\" already exists.", session.History);
            Assert.DoesNotContain("Invalid UCS name.", session.History);
        }

        #endregion

        #region Row 13: AUDIT and LAYERP refusal wording

        [Fact]
        public void Row13_AuditPromptRefusesInvalidKeywordWithYesOrNoPlease_AndLayerpDisabledHasNoTrailingSpace()
        {
            // Measured in AutoCAD 2021 (05-audit-clean.utf8.txt:27-29; 02-undo-groups-marks-redo-oops.utf8.txt:438).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "AUDIT", "abc");
            Assert.Contains("Yes or No, please.", session.History);
            Assert.Equal("Fix any errors detected? [Yes/No] <N>:", session.PromptText);
            Run(session, "N");

            Run(session, "LAYERPMODE", "OFF", "LAYERP");
            Assert.Equal("Layer-Previous is disabled. Use LAYERPMODE to turn it on.", session.History.Last());
        }

        #endregion
    }
}
