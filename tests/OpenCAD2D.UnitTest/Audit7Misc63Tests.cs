using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit7 text, table, leader, multileader, attribute, ATTEXT, MIRRTEXT, SCALETEXT and JUSTIFYTEXT
    /// findings (fix3-misc63), verified against AutoCAD 2021's console.
    /// </summary>
    public class Audit7Misc63Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "misc63-" + Guid.NewGuid().ToString("N")
        );

        public Audit7Misc63Tests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // Best-effort cleanup of temp files.
            }
        }

        private string At(string name) => Path.Combine(_folder, name);

        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        private static string Schedule(CadDocument document)
        {
            CadCommandSession session = Session(document);
            int next = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE" && next++ == 0)
                {
                    ((CadInsertTableRequest)e.Payload).Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "TABLE", P(0, 0), Esc);
            return Assert.Single(All<DxfTable>(document.ModelSpace)).Handle;
        }

        private static GeoPoint2 CellMiddle(DxfTable table, int row, int column)
        {
            IReadOnlyList<GeoPoint3> c = table.GetCellExtents(row, column, true);
            return new GeoPoint2((c[0].X + c[2].X) / 2.0, (c[0].Y + c[2].Y) / 2.0);
        }

        private static void LockLayer(CadDocument document, string name)
        {
            document.ApplyEdit("lock", null, s =>
            {
                if (!s.Database.LayerTable.Has(name))
                {
                    s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
                }

                s.Database.LayerTable[name].IsLocked = true;
            });
        }

        // Row 16: -TABLE rejects counts outside 1..32767 immediately with AutoCAD's message and re-prompts; TABLE dialog refuses too.
        [Fact]
        public void Row16_TableTypedAndDialog_WithRowsOverflowingOrAboveLimit_RefuseWithoutThrowing()
        {
            const string expected = "Requires an integer between 1 and 32767, or option keyword.";
            CadDocument document = Metric();

            // Bad column count (overflow / 0) prints AutoCAD's message right away and re-asks columns.
            CadCommandSession session = Run(Session(document), "-TABLE", "2147483647");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter number of columns", session.PromptText);
            Assert.Contains(expected, session.History);

            Run(session, "0");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter number of columns", session.PromptText);

            // Valid columns advances to rows; bad row count prints the message right away and re-asks rows.
            Run(session, "2", "2147483647");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter number of rows", session.PromptText);
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("overflow", StringComparison.OrdinalIgnoreCase) >= 0
            );

            Run(session, "0");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter number of rows", session.PromptText);

            // Valid row count and insertion point finish the table.
            Run(session, "1", P(0, 0));
            Assert.False(session.IsRunning);
            DxfTable made = Assert.Single(All<DxfTable>(document.ModelSpace));
            Assert.Equal(2, made.NumColumns);
            Assert.Equal(3, made.NumRows);

            // TABLE dialog also refuses out-of-range counts cleanly.
            CadDocument doc2 = Metric();
            CadCommandSession dialog = Session(doc2);
            dialog.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE")
                {
                    var req = (CadInsertTableRequest)e.Payload;
                    req.Columns = 2;
                    req.DataRows = int.MaxValue;
                    req.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(dialog, "TABLE", P(0, 0));
            Assert.Empty(All<DxfTable>(doc2.ModelSpace));
            Assert.False(dialog.IsRunning);
            Assert.DoesNotContain(dialog.History, line =>
                line.IndexOf("overflow", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }

        // Row 17: CellEdit divides by zero when a DXF table has column width 0 or row height 0.
        [Fact]
        public void Row17_CellEdit_OnZeroWidthColumnOrZeroHeightRow_ProducesFiniteLocationAndRotation()
        {
            CadDocument document = Metric();
            Schedule(document);
            // Replace the first column width (group 142 = 63.5) with 0.0 in DXF text and re-open.
            string dxf = document.Database.ToText().Replace("\r\n", "\n");
            int tableAt = dxf.IndexOf("\nACAD_TABLE\n", StringComparison.Ordinal);
            Assert.True(tableAt > 0);
            int widthAt = dxf.IndexOf("\n142\n63.5\n", tableAt, StringComparison.Ordinal);
            Assert.True(widthAt > 0);
            dxf = dxf.Substring(0, widthAt) + "\n142\n0.0\n" + dxf.Substring(widthAt + "\n142\n63.5\n".Length);
            DxfDatabase parsed = DxfDatabase.Parse(dxf);
            DxfTable table = parsed.ModelSpace.OfType<DxfTable>().Single();

            CadInPlaceEdit edit = CadCommands.CellEdit(table, 2, 0);

            Assert.False(double.IsNaN(edit.Location.X));
            Assert.False(double.IsNaN(edit.Location.Y));
            Assert.False(double.IsNaN(edit.Rotation));
        }

        // Row 18: LEADER and QLEADER with negative DIMGAP (framed text) must use Math.Abs(DIMGAP).
        [Fact]
        public void Row18_LeaderAndQLeader_WithNegativeDimgap_UseMagnitudeForPlacementAndOverride()
        {
            CadDocument doc1 = Blank();
            doc1.Database.Dimgap = -0.625;
            doc1.Database.Dimtad = 1;
            Run(Session(doc1), "LEADER", P(0, 0), P(100, 0), Enter, "HELLO", Enter);

            DxfMText placed = Assert.Single(All<DxfMText>(doc1.ModelSpace));
            Assert.Equal(100.625, placed.Location.X, 6);
            Assert.Equal(0.625, placed.Location.Y, 6);

            // QLEADER FrameText=false must write positive 147 override (+0.625); FrameText=true must write negative (-0.625).
            CadDocument doc2 = Blank();
            doc2.Database.Dimgap = -0.625;
            var off = new CadQLeaderSettings { FrameText = false };
            off.Write(doc2.Database);
            Run(Session(doc2), "QLEADER", P(0, 0), P(100, 0), Enter, Enter, "HELLO", Enter);
            DxfLeader unframed = Assert.Single(All<DxfLeader>(doc2.ModelSpace));
            Assert.Equal(0.625, unframed.GetDimstyleData().Dimgap, 6);
            Assert.Equal(100.625, Assert.Single(All<DxfMText>(doc2.ModelSpace)).Location.X, 6);

            CadDocument doc3 = Blank();
            doc3.Database.Dimgap = -0.625;
            var on = new CadQLeaderSettings { FrameText = true };
            on.Write(doc3.Database);
            Run(Session(doc3), "QLEADER", P(0, 0), P(100, 0), Enter, Enter, "HELLO", Enter);
            DxfLeader framed = Assert.Single(All<DxfLeader>(doc3.ModelSpace));
            Assert.Equal(-0.625, framed.GetDimstyleData().Dimgap, 6);
        }

        // Row 19: JUSTIFYTEXT Align and Fit on MTEXT must keep BottomLeft at the left edge, not shift right by width.
        [Fact]
        public void Row19_JustifyText_AlignAndFitOnMText_KeepMTextAtLeftEdge()
        {
            foreach (string option in new[] { "Align", "Fit" })
            {
                CadDocument document = Blank();
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(10, 15, 0),
                    TextHeight = 5,
                    Width = 20,
                    Attachment = DxfAttachmentPoint.TopLeft,
                    Contents = "HELLO",
                };
                document.ApplyEdit("add", null, s => s.Append(document.ModelSpace, mtext));
                string handle = mtext.Handle;

                Run(Session(document), "JUSTIFYTEXT", new[] { handle }, Enter, option);

                DxfMText after = Entity<DxfMText>(document, handle);
                Assert.Equal(DxfAttachmentPoint.BottomLeft, after.Attachment);
                Assert.Equal(10.0, after.Location.X, 6);
                Assert.Equal(15.0 - document.LayoutOf(after).ActualHeight, after.Location.Y, 6);
            }
        }

        // Row 20: MIRRTEXT = 0 mirroring aligned DxfDBText across a horizontal line uses baseline, matching AutoCAD 2021 (probe1).
        [Fact]
        public void Row20_MirrtextZero_MirrorAlignedDbTextAcrossHorizontalLine_MirrorsTrueInkBox()
        {
            var db = new DxfDatabase("AC1027");
            db.Mirrtext = false;

            // TopLeft at (10, 50), Height 10 -> AutoCAD 2021: AlignmentPoint.Y = -40.0
            var topLeft = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10,
                Position = new GeoPoint3(10, 50, 0),
                HorizontalMode = DxfTextHorizontalMode.TextLeft,
                VerticalMode = DxfTextVerticalMode.TextTop,
                AlignmentPoint = new GeoPoint3(10, 50, 0),
            };
            db.ModelSpace.AppendEntity(topLeft);

            // MiddleCenter at (10, 50), Height 10 -> AutoCAD 2021: AlignmentPoint.Y = -50.0
            var midCenter = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10,
                Position = new GeoPoint3(10, 50, 0),
                HorizontalMode = DxfTextHorizontalMode.TextCenter,
                VerticalMode = DxfTextVerticalMode.TextVerticalMid,
                AlignmentPoint = new GeoPoint3(10, 50, 0),
            };
            db.ModelSpace.AppendEntity(midCenter);

            // Middle (72=4, 73=0) at (10, 50), Height 10 -> AutoCAD 2021: AlignmentPoint.Y = -50.0
            var middle = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10,
                Position = new GeoPoint3(10, 50, 0),
                HorizontalMode = DxfTextHorizontalMode.TextMid,
                VerticalMode = DxfTextVerticalMode.TextBase,
                AlignmentPoint = new GeoPoint3(10, 50, 0),
            };
            db.ModelSpace.AppendEntity(middle);

            // BottomLeft at (10, 50), Height 10 -> AutoCAD 2021: AlignmentPoint.Y = -66.6667
            var bottomLeft = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10,
                Position = new GeoPoint3(10, 50, 0),
                HorizontalMode = DxfTextHorizontalMode.TextLeft,
                VerticalMode = DxfTextVerticalMode.TextBottom,
                AlignmentPoint = new GeoPoint3(10, 50, 0),
            };
            db.ModelSpace.AppendEntity(bottomLeft);

            // DXF BaseRight with group 10 Position = (0, 0) and group 11 AlignmentPoint = (20, 40) -> AutoCAD 2021: AlignmentPoint.Y = -50.0
            var baseRight = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10,
                Position = new GeoPoint3(0, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextRight,
                VerticalMode = DxfTextVerticalMode.TextBase,
                AlignmentPoint = new GeoPoint3(20, 40, 0),
            };
            db.ModelSpace.AppendEntity(baseRight);

            CadDocument document = CadDocument.From(db, "mirrtext-aligned.dxf");
            string[] originals =
            {
                topLeft.Handle,
                midCenter.Handle,
                middle.Handle,
                bottomLeft.Handle,
                baseRight.Handle,
            };

            Run(Session(document), "MIRROR", originals, Enter, P(0, 0), P(100, 0), Enter);

            List<DxfDBText> copies = All<DxfDBText>(document.ModelSpace)
                .Where(t => !originals.Contains(t.Handle))
                .ToList();
            Assert.Equal(5, copies.Count);
            DxfDBText tlCopy = copies.Single(t => t.VerticalMode == DxfTextVerticalMode.TextTop);
            DxfDBText mcCopy = copies.Single(t => t.VerticalMode == DxfTextVerticalMode.TextVerticalMid);
            DxfDBText mCopy = copies.Single(t => t.HorizontalMode == DxfTextHorizontalMode.TextMid);
            DxfDBText blCopy = copies.Single(t => t.VerticalMode == DxfTextVerticalMode.TextBottom);
            DxfDBText brCopy = copies.Single(t => t.HorizontalMode == DxfTextHorizontalMode.TextRight);

            Assert.Equal(-40.0, tlCopy.AlignmentPoint.Y, 3);
            Assert.Equal(-50.0, mcCopy.AlignmentPoint.Y, 3);
            Assert.Equal(-50.0, mCopy.AlignmentPoint.Y, 3);
            Assert.Equal(-200.0 / 3.0, blCopy.AlignmentPoint.Y, 3);
            Assert.Equal(-50.0, brCopy.AlignmentPoint.Y, 3);
        }

        // Row 23: TXTEXP on MTEXT with inline SHX font uses that SHX font and leaves no orphan MtXpl_* style.
        [Fact]
        public void Row23_TextExplode_MTextWithInlineShxFont_UsesInlineShxStrokesAndAddsNoOrphanStyle()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 10,
                Width = 100,
                TextStyleName = "Standard",
                Contents = "{\\Fsimplex.shx;I}",
            };
            document.ApplyEdit("add", null, s => s.Append(document.ModelSpace, mtext));
            string handle = mtext.Handle;

            Run(Session(document), "TXTEXP", new[] { handle }, Enter);

            List<DxfPolyline> lines = All<DxfPolyline>(document.ModelSpace);
            Assert.NotEmpty(lines);
            // SHX strokes are open polylines (not Arial's closed TrueType outline).
            Assert.All(lines, l => Assert.False(l.Closed));
            // No orphan MtXpl_* style left in TextStyleTable.
            Assert.False(document.Database.TextStyleTable.Has("MtXpl_simplex_shx"));
        }

        // Row 24: ATTEXT template format validation (Width > 0, N Decimals <= Width) and safe formatting for Decimals >= 100.
        [Fact]
        public void Row24_Attext_InvalidFormatsRejected_AndWideLargeDecimalsFormatWithoutGarbage()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B1" };
            document.Database.BlockTable.Add(block);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            document.ApplyEdit("add", null, s =>
            {
                s.Append(document.ModelSpace, insert);
                insert.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(0, 0, 0), "42.5", "PRICE", null)
                );
            });

            foreach (string bad in new[] { "PRICE N010100", "PRICE N010011", "PRICE N000000", "PRICE C000000" })
            {
                string tpl = At("bad_" + bad.Replace(' ', '_') + ".txt");
                File.WriteAllText(tpl, bad + "\r\n");
                string outFile = At("out_" + bad.Replace(' ', '_') + ".txt");
                CadCommandSession session = Run(Session(document), "ATTEXT", "C", tpl, outFile);
                Assert.Contains("** Invalid field specification:", session.History);
                Assert.False(File.Exists(outFile));
            }

            // AutoCAD 2021 accepts N150016 and N150100 (Decimals <= Width) and caps at 16 significant digits (out_num.txt / out_small.txt).
            var ins2 = new DxfBlockReference(new GeoPoint3(10, 0, 0), block);
            document.ApplyEdit("add2", null, s =>
            {
                s.Append(document.ModelSpace, ins2);
                ins2.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(10, 0, 0), "0.0", "PRICE", null)
                );
            });
            string wideTpl = At("wide100.txt");
            File.WriteAllText(wideTpl, "PRICE N150100\r\n");
            string wideOut = At("out_wide100.txt");
            CadCommandSession ok = Run(Session(document), "ATTEXT", "C", wideTpl, wideOut);
            Assert.Contains("2 records in extract file.", ok.History);
            Assert.Equal(new[] { " 42.50000000000000", " 0.000000000000000" }, File.ReadAllLines(wideOut));

            string wide16Tpl = At("wide16.txt");
            File.WriteAllText(wide16Tpl, "PRICE N150016\r\n");
            string wide16Out = At("out_wide16.txt");
            CadCommandSession ok16 = Run(Session(document), "ATTEXT", "C", wide16Tpl, wide16Out);
            Assert.Contains("2 records in extract file.", ok16.History);
            Assert.Equal(new[] { " 42.50000000000000", " 0.000000000000000" }, File.ReadAllLines(wide16Out));

            // 16th significant digit must be runtime-independent (net48 and net8.0) and match AutoCAD 2021 (out_num.txt / out_small.txt).
            CadDocument sigDoc = Blank();
            var sigBlock = new DxfBlockTableRecord { Name = "B2" };
            sigDoc.Database.BlockTable.Add(sigBlock);
            var sigIns = new DxfBlockReference(new GeoPoint3(0, 0, 0), sigBlock);
            sigDoc.ApplyEdit("add-sig", null, s =>
            {
                s.Append(sigDoc.ModelSpace, sigIns);
                sigIns.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(0, 0, 0), "123456.7890123456789", "BIG", null)
                );
                sigIns.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(0, 0, 0), "0.00012345678901234567", "SMALL", null)
                );
            });
            string sigTpl = At("sig16.txt");
            File.WriteAllText(sigTpl, "BIG N025020\r\nSMALL N150025\r\n");
            string sigOut = At("out_sig16.txt");
            CadCommandSession okSig = Run(Session(sigDoc), "ATTEXT", "C", sigTpl, sigOut);
            Assert.Contains("1 records in extract file.", okSig.History);
            Assert.Equal(new[] { " 123456.7890123457, 0.0001234567890123456" }, File.ReadAllLines(sigOut));
        }

        // Row 25 (MLeaderBreaks part): DIMBREAK refuses multileader on locked layer in single and Multiple modes;
        // Multiple prints the locked-layer line during selection and ends on Enter without [Auto/Remove] when nothing remains.
        [Fact]
        public void Row25_DimBreak_MultileaderOnLockedLayer_IsRefusedInSingleAndMultiple()
        {
            CadDocument document = BlankWithMLeaderStyle();
            LockLayer(document, "LOCKED");
            Run(Session(document), "MLD", P(0, 0), P(60, 0), "NOTE");
            DxfMLeader ml = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            string mlHandle = ml.Handle;
            document.ApplyEdit("setup", null, s =>
            {
                s.Document.FindEntity(mlHandle).Layer = "LOCKED";
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(30, -20, 0), new GeoPoint3(30, 20, 0)));
            });

            CadCommandSession single = Run(Session(document), "DIMBREAK", new[] { mlHandle });
            Assert.Empty(Entity<DxfMLeader>(document, mlHandle).GetBreaks(0));
            Assert.Contains("1 was on a locked layer.", single.History);

            // AutoCAD 2021 (r2_locked.utf8.txt lines 93-120): Multiple reports locked layer during selection,
            // keeps asking "Select dimensions:", and ends on Enter without asking "[Auto/Remove]".
            CadCommandSession many = Run(Session(document), "DIMBREAK", "Multiple", new[] { mlHandle });
            Assert.True(many.IsRunning);
            Assert.Equal("Select dimensions:", many.PromptText);
            Assert.Contains("1 was on a locked layer.", many.History);
            Run(many, Enter);
            Assert.False(many.IsRunning);
            Assert.Empty(Entity<DxfMLeader>(document, mlHandle).GetBreaks(0));
            Assert.DoesNotContain(many.History, line =>
                line.IndexOf("Select object to break dimensions", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.DoesNotContain("1 object modified", many.History);
        }

        // Row 26: TABLEDIT, MATCHCELL, EDITTABLECELL refuse locked-layer table; TABLEDIT Tab does not open content-locked cell.
        [Fact]
        public void Row26_TableCommands_OnLockedLayerOrTabbingIntoLockedCell_RefuseEditing()
        {
            CadDocument document = Metric();
            string handle = Schedule(document);
            Assert.True(CadTableEditor.SetText(document, handle, 2, 0, "A3_OLD").Succeeded);
            Assert.True(
                CadTableEditor
                    .SetLocking(document, handle, new DxfCellRange(2, 1, 2, 1), DxfCellState.ContentLocked)
                    .Succeeded
            );

            // Tab from unlocked A3 into content-locked B3 must not open editor on B3.
            DxfTable table = Entity<DxfTable>(document, handle);
            CadCommandSession tabSession = Run(Session(document), "TABLEDIT", CellMiddle(table, 2, 0));
            Assert.Equal(2, tabSession.Prompt.InPlace.TableRow);
            Assert.Equal(0, tabSession.Prompt.InPlace.TableColumn);
            tabSession.Prompt.InPlace.Move = CadTableCellMove.Next;
            Run(tabSession, "A3_NEW");
            Assert.False(tabSession.IsRunning);

            // Put table on locked layer and verify TABLEDIT, MATCHCELL (dest) and EDITTABLECELL refuse silently as in AutoCAD 2021.
            Assert.True(
                CadTableEditor
                    .SetAlignment(document, handle, new DxfCellRange(2, 0, 2, 0), DxfCellAlignment.BottomRight)
                    .Succeeded
            );
            LockLayer(document, "LOCKED");
            document.ApplyEdit("move-layer", null, s => s.Document.FindEntity(handle).Layer = "LOCKED");
            table = Entity<DxfTable>(document, handle);
            DxfCellAlignment? beforeDestAlign = table.Alignment(3, 0);

            CadCommandSession td = Run(Session(document), "TABLEDIT", CellMiddle(table, 2, 0));
            Assert.False(td.IsRunning);
            Assert.DoesNotContain(td.History, l => l.IndexOf("locked layer", StringComparison.OrdinalIgnoreCase) >= 0);

            CadCommandSession mc = Run(
                Session(document),
                "MATCHCELL",
                CellMiddle(table, 2, 0),
                CellMiddle(table, 3, 0),
                Enter
            );
            Assert.Equal(beforeDestAlign, Entity<DxfTable>(document, handle).Alignment(3, 0));
            Assert.DoesNotContain(mc.History, l => l.IndexOf("locked layer", StringComparison.OrdinalIgnoreCase) >= 0);

            CadCommandSession etc = Run(Session(document), "EDITTABLECELL", CellMiddle(table, 3, 0));
            Assert.False(etc.IsRunning);
            Assert.DoesNotContain(etc.History, l => l.IndexOf("locked layer", StringComparison.OrdinalIgnoreCase) >= 0);

            // TABLE on a locked current layer still opens the title cell A1 for typing (as in AutoCAD 2021).
            CadDocument lockedCurrent = Metric();
            LockLayer(lockedCurrent, "LOCKED");
            Assert.True(CadLayerEditor.SetCurrent(lockedCurrent, "LOCKED").Succeeded);
            CadCommandSession tblSession = Session(lockedCurrent);
            tblSession.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE")
                {
                    ((CadInsertTableRequest)e.Payload).Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(tblSession, "TABLE", P(0, 0));
            Assert.True(tblSession.IsRunning);
            Assert.NotNull(tblSession.Prompt.InPlace);
            Assert.Equal(0, tblSession.Prompt.InPlace.TableRow);
            Assert.Equal(0, tblSession.Prompt.InPlace.TableColumn);
            Run(tblSession, Esc);
        }

        // Row 53: EDITTABLECELL prompt must not duplicate [Sum/Average/Count/Cell/Equation].
        [Fact]
        public void Row53_EditTableCell_FormulaPrompt_HasSingleKeywordBracketList()
        {
            CadDocument document = Metric();
            string handle = Schedule(document);
            DxfTable table = Entity<DxfTable>(document, handle);

            CadCommandSession session = Run(Session(document), "EDITTABLECELL", CellMiddle(table, 4, 1));

            Assert.Equal("Enter a formula [Sum/Average/Count/Cell/Equation]:", session.PromptText);
        }

        // Row 54: MLEADEREDIT uses Fonts.FontFolders (same as Measuring) when measuring SHX text width.
        [Fact]
        public void Row54_MLeaderEdit_AddLeaderLineRightOfShxText_UsesBundledFontFolders()
        {
            CadDocument document = BlankWithMLeaderStyle();
            // Default CadFonts has empty Folders, while FontFolders includes the bundled Fonts directory.
            Assert.Empty(document.Fonts.Folders);
            Assert.NotEmpty(document.Fonts.FontFolders);
            document.Database.TextStyleTable["Standard"].FileName = "opencad2d.shx";

            Run(Session(document), "MLD", P(0, 0), P(30, 20), "WIDE TEXT MESSAGE");
            string handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;

            // Compare MLEADEREDIT landing X against expected measured SHX width.
            Run(Session(document), "MLEADEREDIT", new[] { handle }, P(200, 20), Enter);
            DxfMLeader after = Entity<DxfMLeader>(document, handle);
            Assert.Equal(2, after.GetLeaderIndexes().Count);

            // Second leader's landing X should reflect the real bundled opencad2d.shx text width (past x = 70).
            int rightLeader = after.GetLeaderIndexes().Last();
            int rightLine = after.GetLeaderLineIndexes(rightLeader)[0];
            double landingX = after.GetLastVertex(rightLine).X;

            Assert.True(landingX > 70.0, "Expected SHX-measured landing past x=70, got " + landingX);
        }

        // Row 55: QLEADER ReuseNext updates to ReuseCurrent and stores ReusedHandle for BlockReference and CopyObject (INSERT).
        [Fact]
        public void Row55_QLeader_ReuseNextWithBlockAndCopiedInsert_UpdatesToReuseCurrent()
        {
            // Branch 1: Annotation = BlockReference
            CadDocument doc1 = Blank();
            var block = new DxfBlockTableRecord { Name = "TAGBLK" };
            doc1.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 2.0));
            var s1 = new CadQLeaderSettings
            {
                Annotation = CadQLeaderAnnotation.BlockReference,
                Reuse = CadQLeaderReuse.ReuseNext,
            };
            s1.Write(doc1.Database);

            Run(Session(doc1), "QLEADER", P(0, 0), P(50, 0), Enter, "TAGBLK", P(50, 0), Enter, Enter, Enter);
            DxfBlockReference placed = Assert.Single(All<DxfBlockReference>(doc1.ModelSpace));
            CadQLeaderSettings after1 = CadQLeaderSettings.Read(doc1.Database);
            Assert.Equal(CadQLeaderReuse.ReuseCurrent, after1.Reuse);
            Assert.Equal(placed.Handle, after1.ReusedHandle);

            // Branch 2: Annotation = CopyObject copying an INSERT
            CadDocument doc2 = Blank();
            var block2 = new DxfBlockTableRecord { Name = "TAGBLK" };
            doc2.Database.BlockTable.Add(block2);
            block2.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 2.0));
            var source = new DxfBlockReference(new GeoPoint3(200, 200, 0), block2);
            doc2.ApplyEdit("add", null, sc => sc.Append(doc2.ModelSpace, source));
            string srcHandle = source.Handle;
            var s2 = new CadQLeaderSettings
            {
                Annotation = CadQLeaderAnnotation.CopyObject,
                Reuse = CadQLeaderReuse.ReuseNext,
            };
            s2.Write(doc2.Database);

            Run(Session(doc2), "QLEADER", P(0, 0), P(50, 0), Enter, new[] { srcHandle });
            DxfBlockReference copy = All<DxfBlockReference>(doc2.ModelSpace).Single(b => b.Handle != srcHandle);
            CadQLeaderSettings after2 = CadQLeaderSettings.Read(doc2.Database);
            Assert.Equal(CadQLeaderReuse.ReuseCurrent, after2.Reuse);
            Assert.Equal(copy.Handle, after2.ReusedHandle);
        }

        // Row 56: MLEADERCOLLECT -> Wrap -> Enter (default wrap width 0) clears byNumber mode.
        [Fact]
        public void Row56_MLeaderCollect_WrapAcceptingDefaultWidth_ClearsByNumberMode()
        {
            CadDocument document = BlankWithMLeaderStyle();
            var block = new DxfBlockTableRecord { Name = "B1" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0));
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            style.ContentType = DxfContentType.BlockContent;
            style.Block = block;

            CadCommandSession session = Session(document);
            for (int i = 0; i < 3; i++)
            {
                Run(session, "MLD", P(i * 40, 0), P(i * 40, 20));
            }

            List<string> handles = All<DxfMLeader>(document.ModelSpace).Select(m => m.Handle).ToList();
            Assert.Equal(3, handles.Count);

            // Run 1: Wrap -> Number -> 2 (sets byNumber = 1)
            Run(session, "MLEADERCOLLECT", handles.ToArray(), Enter, "Wrap", "Number", "2", P(100, 100));
            // Run 2: Wrap -> Enter (accepts default width 0.000000 -> 1 block per row, NOT 2 per row)
            Run(session, "MLEADERCOLLECT", handles.ToArray(), Enter, "Wrap", Enter, P(100, 100));

            List<double> ys = All<DxfMLeader>(document.ModelSpace)
                .Select(m => Math.Round(m.BlockPosition.Y, 3))
                .Distinct()
                .ToList();
            Assert.Equal(3, ys.Count);
        }

        // Row 57: -TABLE with non-current Style undoes both the table and CTABLESTYLE in one undo step.
        [Fact]
        public void Row57_TableTyped_WithNonCurrentStyle_UndoesTableAndCurrentStyleInOneStep()
        {
            CadDocument document = Metric();
            Assert.True(CadTableStyleEditor.Add(document, "OC_SCHEDULE", null).Succeeded);

            Run(Session(document), "-TABLE", "2", "1", "S", "OC_SCHEDULE", P(0, 0));

            Assert.Single(All<DxfTable>(document.ModelSpace));
            Assert.Equal("OC_SCHEDULE", CadTableStyleEditor.Current(document.Database));
            Assert.NotNull(document.NextUndo);
            Assert.Contains(document.NextUndo.Records, r =>
                r.Kind == CadEditRecordKind.SettingChanged
                && r.Property == "CTABLESTYLE"
                && r.OldValue == "Standard"
                && r.NewValue == "OC_SCHEDULE"
            );

            Assert.True(document.Undo());
            Assert.Empty(All<DxfTable>(document.ModelSpace));
            Assert.Equal("Standard", CadTableStyleEditor.Current(document.Database));
        }

        // Row 58: TABLEEXPORT with empty quotes "" or trailing backslash does not write bogus .csv files.
        [Fact]
        public void Row58_TableExport_EmptyQuotesAndTrailingBackslash_HandleCleanly()
        {
            string sub = At("exportsub");
            Directory.CreateDirectory(sub);
            string dwgPath = Path.Combine(sub, "sheet.dxf");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "sheet.dxf");
            string handle = Schedule(document);
            document.SaveAs(dwgPath);
            CadCommandSession session = Session(document);

            // Empty quotes "" must fall back to default offered name (sheet.csv inside sub), NOT exportsub.csv in parent.
            Run(session, "TABLEEXPORT", new[] { handle }, "\"\"");
            Assert.False(File.Exists(sub + ".csv"));
            Assert.True(File.Exists(Path.Combine(sub, "sheet.csv")));

            // Trailing backslash directory path must fail with "Can't  open file." and not create ".csv" inside it.
            CadCommandSession session2 = Session(document);
            Run(session2, "TABLEEXPORT", new[] { handle }, sub + "\\");
            Assert.False(File.Exists(Path.Combine(sub, ".csv")));
            Assert.Contains("Can't  open file.", session2.History);
        }

        // Row 59: MLEADERALIGN Distribute with identical points does not flip; right-side leader arrow at centre does not flip.
        [Fact]
        public void Row59_MLeaderAlign_DistributeSamePointsAndRightArrowAtCentre_DoNotFlip()
        {
            // (1) Distribute with identical points
            CadDocument doc1 = BlankWithMLeaderStyle();
            Run(Session(doc1), "MLD", P(0, 0), P(30, 20), "TEXT1");
            DxfMLeader ml1 = Assert.Single(All<DxfMLeader>(doc1.ModelSpace));
            string h1 = ml1.Handle;
            // Move arrow past centre without flipping so MLeaderTurns would flip if called.
            doc1.ApplyEdit("move-arrow", null, s =>
            {
                var m = (DxfMLeader)s.Document.FindEntity(h1);
                m.SetFirstVertex(0, new GeoPoint3(200, 0, 0));
            });
            DxfAttachmentPoint beforeAttach = Entity<DxfMLeader>(doc1, h1).MText.Attachment;

            Run(Session(doc1), "MLEADERALIGN", new[] { h1 }, Enter, "Options", "Distribute", P(0, 0), P(0, 0));

            Assert.Equal(beforeAttach, Entity<DxfMLeader>(doc1, h1).MText.Attachment);

            // (2) Right-side leader (dogleg pointing left, onRight = true) with arrow at centre X does not flip to left.
            CadDocument doc2 = BlankWithMLeaderStyle();
            var block = new DxfBlockTableRecord { Name = "SYM" };
            doc2.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0));
            DxfMLeaderStyle mlStyle = CadMLeaderStyleEditor.Find(doc2.Database, "Standard");
            mlStyle.ContentType = DxfContentType.BlockContent;
            mlStyle.Block = block;
            Run(Session(doc2), "MLD", P(100, 0), P(50, 20));
            Run(Session(doc2), "MLD", P(100, 40), P(50, 60));
            List<DxfMLeader> list = All<DxfMLeader>(doc2.ModelSpace);
            DxfMLeader refMl = list[0];
            DxfMLeader target = list[1];
            int leaderIdx = target.GetLeaderIndexes()[0];
            Assert.True(target.GetDogleg(leaderIdx).X < 0.0);
            double centreX = target.BlockPosition.X;
            string tHandle = target.Handle;
            doc2.ApplyEdit("place-arrow-at-centre", null, s =>
            {
                var m = (DxfMLeader)s.Document.FindEntity(tHandle);
                int lineIdx = m.GetLeaderLineIndexes(m.GetLeaderIndexes()[0])[0];
                m.SetFirstVertex(lineIdx, new GeoPoint3(centreX, 40, 0));
            });

            // Vertical direction through refMl's anchor (left edge = BlockPosition.X - 5) keeps X unchanged.
            Run(
                Session(doc2),
                "MLEADERALIGN",
                new[] { refMl.Handle, tHandle },
                Enter,
                new[] { refMl.Handle },
                P(refMl.BlockPosition.X - 5.0, 100)
            );

            DxfMLeader after2 = Entity<DxfMLeader>(doc2, tHandle);
            Assert.True(after2.GetDogleg(after2.GetLeaderIndexes()[0]).X < 0.0);
        }

        // Row 60: ATTEXT reports NaN and Infinity as bad numeric values.
        [Fact]
        public void Row60_Attext_NaNAndInfinityValues_AreReportedAsBadNumeric()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B1" };
            document.Database.BlockTable.Add(block);
            document.ApplyEdit("add", null, s =>
            {
                foreach (string val in new[] { "NaN", "Infinity" })
                {
                    var ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                    s.Append(document.ModelSpace, ins);
                    ins.AttributeCollection.AppendAttribute(
                        new DxfAttributeReference(new GeoPoint3(0, 0, 0), val, "PRICE", null)
                    );
                }
            });

            string tpl = At("nan.txt");
            File.WriteAllText(tpl, "PRICE N008002\r\n");
            string outFile = At("out_nan.txt");
            CadCommandSession session = Run(Session(document), "ATTEXT", "C", tpl, outFile);

            Assert.Contains("** Bad numeric value for field PRICE, record 1", session.History);
            Assert.Contains("** Bad numeric value for field PRICE, record 2", session.History);
            string[] lines = File.ReadAllLines(outFile);
            Assert.Equal(new[] { " 0.00", " 0.00" }, lines);
        }

        // Row 61: ATTEXT handles invalid path characters with AutoCAD 2021's exact message and re-prompts instead of aborting.
        [Fact]
        public void Row61_Attext_InvalidPathCharacters_DoNotThrow()
        {
            CadDocument document = Blank();
            CadCommandSession s1 = Run(Session(document), "ATTEXT", "C", "bad|name");
            Assert.True(s1.IsRunning);
            Assert.Contains("\"bad|name\": Invalid file name.", s1.History);
            Assert.Contains("Enter template file name", s1.PromptText);
            Run(s1, Esc);

            CadCommandSession s2 = Run(Session(document), "ATTEXT", "D", "bad|name");
            Assert.True(s2.IsRunning);
            Assert.Contains("\"bad|name\":  Invalid file name.", s2.History);
            Assert.Contains("Enter extract file name", s2.PromptText);
            Run(s2, Esc);

            // AutoCAD 2021 CDF extract prompt (r2_attext.utf8.txt): after an invalid extract file name it prints both
            // `"bad|name":  Invalid file name.` and `The template and extract files cannot be the same.` before re-prompting.
            string validTpl = At("row61_valid.txt");
            File.WriteAllText(validTpl, "BL:NAME C010000\r\n");
            CadCommandSession s3 = Run(Session(document), "ATTEXT", "C", validTpl, "bad|name");
            Assert.True(s3.IsRunning);
            Assert.Contains("\"bad|name\":  Invalid file name.", s3.History);
            Assert.Contains("The template and extract files cannot be the same.", s3.History);
            Assert.Contains("Enter extract file name", s3.PromptText);
            Run(s3, Esc);
        }

        // Row 62: TEXT -> Style -> ? filters text styles by wildcard pattern.
        [Fact]
        public void Row62_DrawText_ListTextStyles_FiltersByWildcard()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Alpha", FileName = "txt.shx" });
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Beta", FileName = "txt.shx" });

            CadCommandSession session = Run(Session(document), "TEXT", "Style", "?", "A*", Esc);

            Assert.Contains(session.History, line => line.Contains("Style name: \"Alpha\""));
            Assert.DoesNotContain(session.History, line => line.Contains("Style name: \"Beta\""));
            Assert.DoesNotContain(session.History, line => line.Contains("Style name: \"Standard\""));
        }

        // Row 63: MTEXT -> Style switching to a fixed-height style updates the MTEXT height.
        [Fact]
        public void Row63_MText_StyleWithFixedHeight_UpdatesMTextHeight()
        {
            CadDocument document = Blank();
            document.Database.Textsize = 2.5;
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "Title",
                    FileName = "txt.shx",
                    TextSize = 10.0,
                }
            );

            Run(Session(document), "-MTEXT", P(0, 0), "Style", "Title", P(50, -20), "Hello", Enter);

            DxfMText made = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal("Title", made.TextStyleName);
            Assert.Equal(10.0, made.TextHeight, 6);
        }

        // Row 64: MTEXT static columns > 100 catches InvalidOperationException on old DWG and respects edit.NewFrame.
        [Fact]
        public void Row64_MText_StaticColumnsOver100_HandlesOlderVersionAndEditorNewFrame()
        {
            // (1) Older version (R2000) keeps MTEXT and writes refusal instead of throwing/aborting.
            CadDocument oldDoc = CadDocument.From(new DxfDatabase("AC1015"), "r2000.dxf");
            CadCommandSession oldSession = Run(
                Session(oldDoc),
                "-MTEXT",
                P(0, 0),
                "Columns",
                "Static",
                "5000",
                "101",
                "1",
                "20",
                "Hello",
                Enter
            );
            Assert.Single(All<DxfMText>(oldDoc.ModelSpace));
            Assert.False(oldSession.IsRunning);

            // (2) R2018 where editor sets NewFrame must not be overwritten by the >100 branch.
            CadDocument newDoc = Blank();
            CadCommandSession newSession = Run(
                Session(newDoc),
                "MTEXT",
                P(0, 0),
                "Columns",
                "Static",
                "5000",
                "101",
                "1",
                "20"
            );
            Assert.NotNull(newSession.Prompt.InPlace);
            newSession.Prompt.InPlace.NewFrame = CadMTextFrame.Of(50, 30);
            Run(newSession, "Hello");
            DxfMText made = Assert.Single(All<DxfMText>(newDoc.ModelSpace));
            Assert.Equal(DxfColumnType.NoColumns, made.ColumnType);
            Assert.Equal(30.0, made.Height, 6);
        }

        // Row 65: SCALETEXT does not remember non-positive height/paper/factor defaults.
        [Fact]
        public void Row65_ScaleText_InvalidNonPositiveValues_DoNotOverwriteRememberedDefaults()
        {
            CadDocument document = Blank();
            document.Database.Textsize = 2.5;
            var text = new DxfDBText
            {
                TextString = "HELLO",
                Height = 2.5,
                Position = new GeoPoint3(0, 0, 0),
            };
            document.ApplyEdit("add", null, s => s.Append(document.ModelSpace, text));
            string handle = text.Handle;

            CadCommandSession session = Run(Session(document), "SCALETEXT", new[] { handle }, Enter, "Existing", "-5");
            Assert.Contains("<2.5000>:", session.PromptText);
            Assert.DoesNotContain("<-5.0000>:", session.PromptText);
            Run(session, Esc);

            // Reference = 0 repeats the reference-length prompt (AutoCAD 2021 probe8a_scaletext.txt) and must not leave factor remembered as 0.0.
            CadCommandSession s2 = Run(
                session,
                "SCALETEXT",
                new[] { handle },
                Enter,
                "Existing",
                "Scale factor",
                "Reference",
                "0"
            );
            Assert.Contains("Value must be positive and nonzero.", s2.History);
            Assert.Contains("reference length", s2.PromptText);
            Run(s2, Esc);
            Run(s2, "SCALETEXT", new[] { handle }, Enter, "Existing", "Scale factor");
            Assert.Contains("<1.0000>:", s2.PromptText);
            Run(s2, Esc);
        }

        // Row 67: BATTMAN recognizes modified dynamic block (*U*) via DynamicBlockTableRecord name.
        [Fact]
        public void Row67_Battman_ModifiedDynamicBlockInsert_OpensParentAttributedBlock()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "Door", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var leaf = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(90, 0, 0));
            block.AppendEntity(leaf);
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(10, 10, 0), "D1", "MARK", "Mark?", null) { Height = 2.5 }
            );
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Door width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(90, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 90.0, 120.0 })
            );
            block.AddStretchAction(width, new GeoPoint2(80, -10), new GeoPoint2(100, 10), new[] { leaf });
            var other = new DxfBlockTableRecord { Name = "Alpha", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(other);
            other.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "A", "TAG", "Tag?", null) { Height = 2.5 }
            );

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(db, "dyn-battman.dxf");
            string handle = insert.Handle;

            // Drag linear grip to convert insert into anonymous *U* block.
            Assert.True(document.GripDrag(handle, 0, P(120, 0)).Succeeded);
            Assert.True(Entity<DxfBlockReference>(document, handle).BlockTableRecord.IsAnonymous);

            // (1) Pre-selected dynamic insert opens BATTMAN directly on "Door" (not "Alpha").
            string opened = null;
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BATTMAN")
                {
                    var req = (CadAttributeManagerRequest)e.Payload;
                    opened = req.Block;
                    req.Action = CadDialogAction.Cancel;
                    e.Handled = true;
                }
            };
            document.Selection.Add(new[] { handle });
            Run(session, "BATTMAN");
            Assert.Equal("Door", opened);

            // (2) Select block picks the modified dynamic insert and switches to "Door".
            int step = 0;
            string afterSelect = null;
            CadCommandSession session2 = Session(document);
            session2.UiRequested += (sender, e) =>
            {
                if (e.Name == "BATTMAN")
                {
                    var req = (CadAttributeManagerRequest)e.Payload;
                    if (step++ == 0)
                    {
                        req.Action = CadDialogAction.SelectBlock;
                    }
                    else
                    {
                        afterSelect = req.Block;
                        req.Action = CadDialogAction.Cancel;
                    }

                    e.Handled = true;
                }
            };
            Run(session2, "BATTMAN", new[] { handle });
            Assert.Equal("Door", afterSelect);
            Assert.DoesNotContain("That object is not a block with attributes.", session2.History);
        }

        // Row 83: MLeaderBreaks handles sloped Z leader lines in both Auto and Manual modes.
        [Fact]
        public void Row83_MLeaderBreaks_SlopedZLeaderLine_BreaksAtTrueXYCrossing()
        {
            CadDocument document = BlankWithMLeaderStyle();
            Run(Session(document), "MLD", P(0, 0), P(10, 0), "Z");
            string mlHandle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;
            document.ApplyEdit("slope-z", null, s =>
            {
                var m = (DxfMLeader)s.Document.FindEntity(mlHandle);
                m.SetFirstVertex(0, new GeoPoint3(0, 0, 0));
                m.SetLastVertex(0, new GeoPoint3(10, 0, 10));
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(5, -10, 0), new GeoPoint3(5, 10, 0)));
            });

            // Auto break at x = 5 -> midpoint X must be 5.0 (not 3.5355).
            Run(Session(document), "DIMBREAK", new[] { mlHandle }, "Auto");
            DxfLeaderBreak autoBreak = Assert.Single(Entity<DxfMLeader>(document, mlHandle).GetBreaks(0));
            double midX = (autoBreak.Start.X + autoBreak.End.X) / 2.0;
            Assert.Equal(5.0, midX, 3);

            // Remove, then Manual break from (5, 0) to (6, 0) -> X must run from 5.0 to 6.0 (not 2.5 to 3.0).
            Run(Session(document), "DIMBREAK", new[] { mlHandle }, "Remove");
            Run(Session(document), "DIMBREAK", new[] { mlHandle }, "Manual", P(5, 0), P(6, 0));
            DxfLeaderBreak manualBreak = Assert.Single(Entity<DxfMLeader>(document, mlHandle).GetBreaks(0));
            Assert.Equal(5.0, Math.Min(manualBreak.Start.X, manualBreak.End.X), 3);
            Assert.Equal(6.0, Math.Max(manualBreak.Start.X, manualBreak.End.X), 3);
        }

        // Row 84: ATTEXT DXF extract uses tolerance for unit scale / zero rotation / +Z normal.
        [Fact]
        public void Row84_AttextDxfExtract_NearZeroRotationAndUnitScale_OmitRedundantGroups()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B1" };
            document.Database.BlockTable.Add(block);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
            {
                Rotation = 1E-12,
                ScaleFactors = new GeoVector3(1.0 + 1E-12, 1.0, 1.0),
            };
            document.ApplyEdit("add", null, s =>
            {
                s.Append(document.ModelSpace, insert);
                insert.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(0, 0, 0), "V", "T", null)
                );
            });

            string outFile = At("tiny.dxx");
            Run(Session(document), "ATTEXT", "D", outFile);
            string[] lines = File.ReadAllLines(outFile);
            // Group 50 (rotation) and group 41 (X scale) should be omitted within tolerance.
            Assert.DoesNotContain(" 50", lines);
            Assert.DoesNotContain(" 41", lines);
        }

        // Row 87: Refused edit gate message is written once, not duplicated.
        [Fact]
        public void Row87_RefusedEditGate_WritesRefusalMessageOnlyOnce()
        {
            const string refusal = "Locked by test gate.";

            // JUSTIFYTEXT
            CadDocument d1 = Blank();
            var t1 = new DxfDBText
            {
                TextString = "A",
                Height = 5,
                Position = new GeoPoint3(0, 0, 0),
            };
            d1.ApplyEdit("add", null, s => s.Append(d1.ModelSpace, t1));
            d1.EditGate = new AlwaysRefuseGate(refusal);
            CadCommandSession s1 = Run(Session(d1), "JUSTIFYTEXT", new[] { t1.Handle }, Enter, "Center");
            Assert.Equal(1, s1.History.Count(l => l == refusal));

            // SCALETEXT
            CadCommandSession s2 = Run(Session(d1), "SCALETEXT", new[] { t1.Handle }, Enter, "Existing", "10");
            Assert.Equal(1, s2.History.Count(l => l == refusal));

            // TEXTALIGN
            CadDocument d2 = Blank();
            var t2a = new DxfDBText
            {
                TextString = "A",
                Height = 5,
                Position = new GeoPoint3(0, 0, 0),
            };
            var t2b = new DxfDBText
            {
                TextString = "B",
                Height = 5,
                Position = new GeoPoint3(20, 10, 0),
            };
            d2.ApplyEdit("add", null, s =>
            {
                s.Append(d2.ModelSpace, t2a);
                s.Append(d2.ModelSpace, t2b);
            });
            d2.EditGate = new AlwaysRefuseGate(refusal);
            CadCommandSession s3 = Run(
                Session(d2),
                "TEXTALIGN",
                new[] { t2a.Handle, t2b.Handle },
                Enter,
                new[] { t2a.Handle },
                P(0, 50)
            );
            Assert.Equal(1, s3.History.Count(l => l == refusal));

            // MLEADEREDIT
            CadDocument d3 = BlankWithMLeaderStyle();
            Run(Session(d3), "MLD", P(0, 0), P(30, 20), "A");
            string mlh = Assert.Single(All<DxfMLeader>(d3.ModelSpace)).Handle;
            d3.EditGate = new AlwaysRefuseGate(refusal);
            CadCommandSession s4 = Run(Session(d3), "MLEADEREDIT", new[] { mlh }, P(0, 40), Enter);
            Assert.Equal(1, s4.History.Count(l => l == refusal));

            // MLEADERALIGN
            CadDocument d4 = BlankWithMLeaderStyle();
            Run(Session(d4), "MLD", P(0, 0), P(30, 20), "A");
            Run(Session(d4), "MLD", P(0, 40), P(50, 60), "B");
            List<string> mlhs = All<DxfMLeader>(d4.ModelSpace).Select(m => m.Handle).ToList();
            d4.EditGate = new AlwaysRefuseGate(refusal);
            CadCommandSession s5 = Run(
                Session(d4),
                "MLEADERALIGN",
                mlhs.ToArray(),
                Enter,
                new[] { mlhs[0] },
                P(30, 100)
            );
            Assert.Equal(1, s5.History.Count(l => l == refusal));
        }

        private sealed class AlwaysRefuseGate : ICadEditGate
        {
            private readonly string _reason;

            public AlwaysRefuseGate(string reason) => _reason = reason;

            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = _reason;
                return false;
            }
        }
    }
}
