using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The border polyline AutoCAD writes for a framed MTEXT into a drawing older than R2018: part of the text, not an object
    /// of its own, as AutoCAD 2021 has none once the drawing is open.
    /// </summary>
    public class MTextBorderPolylineTests
    {
        [Theory]
        [InlineData("AC1024", "MOVE")]
        [InlineData("AC1027", "MOVE")]
        [InlineData("AC1024", "ERASE")]
        [InlineData("AC1027", "ERASE")]
        [InlineData("AC1027", "ROTATE")]
        [InlineData("AC1027", "SCALE")]
        [InlineData("AC1027", "EXPLODE")]
        [InlineData("AC1027", "GRIP")]
        [InlineData("AC1027", "FRAMEOFF")]
        [InlineData("AC1027", "WORDS")]
        public void TheFirstChangeOfTheText_TakesItsPolylineWithIt_InOneUndoStep(string version, string change)
        {
            CadDocument document = Framed(version, out string text, out string border);
            CadCommandSession session = Session(document);

            Change(document, session, text, change);

            Assert.False(Lives(document, border), "the polyline stayed");
            Assert.DoesNotContain(document.Database.ModelSpace.OfType<DxfMText>(), Names);

            Assert.True(document.Undo());
            Assert.True(Lives(document, border), "undo did not bring the polyline back");
            Assert.True(Lives(document, text));
            Assert.True(Names((DxfMText)document.FindEntity(text)));

            Assert.True(document.Redo());
            Assert.False(Lives(document, border), "redo did not take the polyline again");
        }

        [Fact]
        public void AnotherObjectChanged_LeavesTheTextAndItsPolylineAsTheyWere()
        {
            CadDocument document = Framed("AC1027", out string text, out string border);
            string before = Records(document, text, border);

            Run(Session(document), "MOVE", new[] { Line(document) }, Enter, P(0, 0), P(5, 5));

            Assert.True(Lives(document, border));
            Assert.Equal(before, Records(document, text, border));
        }

        [Fact]
        public void ACopyOfTheText_LeavesTheOriginalItsPolyline()
        {
            CadDocument document = Framed("AC1027", out string text, out string border);

            Run(Session(document), "COPY", new[] { text }, Enter, P(0, 0), P(100, 0), Enter);

            Assert.True(Lives(document, border));
            Assert.Single(document.Database.ModelSpace.OfType<DxfPolyline>());
            DxfMText copy = document.Database.ModelSpace.OfType<DxfMText>().Single(t => t.Handle != text);
            Assert.True(copy.ShowBorders);
            Assert.False(Names(copy));
        }

        [Fact]
        public void ThePolylineIsNotPickedOrCounted_ItGoesAsTheTextGoes()
        {
            CadDocument document = Framed("AC1027", out string text, out string border);
            CadCommandSession session = Session(document);
            string line = Line(document);
            string[] both = new[] { text, line }.OrderBy(h => h).ToArray();

            Assert.Equal(both, Sorted(session.Editor.SelectAll()));
            Assert.Equal(both, Sorted(session.Editor.SelectWindow(P(-1000, -1000), P(1000, 1000))));
            Assert.Equal(both, Sorted(session.Editor.SelectCrossingWindow(P(-1000, -1000), P(1000, 1000))));
            Assert.DoesNotContain(document.GetDisplay(document.ModelSpace).Items, i => i.Handle == border);
            Assert.Equal(2, new CadQuickSelect(document).Count);

            session.Feed("(sslength (ssget \"_X\"))");
            Assert.Equal("2", session.History.Last().Trim());
            session.Feed("(sslength (ssget \"_A\"))");
            Assert.Equal("2", session.History.Last().Trim());

            Run(session, "ERASE", "ALL", Enter);
            Assert.Empty(document.Database.ModelSpace.ToList());
        }

        [Fact]
        public void AClickOnTheFrame_PicksTheText()
        {
            CadDocument document = Framed("AC1027", out string text, out string border);
            var drawn = (DxfPolyline)document.FindEntity(border);
            GeoPoint2 low = drawn.GetPoint2dAt(0);
            GeoPoint2 high = drawn.GetPoint2dAt(2);

            Run(Session(document), "ERASE", P(low.X, (low.Y + high.Y) / 2.0), Enter);

            Assert.False(Lives(document, text));
            Assert.False(Lives(document, border));
        }

        [Theory]
        [InlineData("AC1024")]
        [InlineData("AC1027")]
        public void TheFileSavedAfterTheChange_HasNoPolyline_DxfAndDwg(string version)
        {
            CadDocument document = Framed(version, out string text, out _);
            Run(Session(document), "MOVE", new[] { text }, Enter, P(0, 0), P(5, 5));

            DxfDatabase dxf = DxfDatabase.Parse(document.Database.ToText());
            Assert.Empty(dxf.ModelSpace.OfType<DxfPolyline>());
            Assert.True(dxf.ModelSpace.OfType<DxfMText>().Single().ShowBorders);

            DxfDatabase dwg = Dwg(document.Database, version);
            Assert.Empty(dwg.ModelSpace.OfType<DxfPolyline>());
            Assert.True(dwg.ModelSpace.OfType<DxfMText>().Single().ShowBorders);
        }

        [Fact]
        public void AnErasedTextBroughtBackByOops_ComesBackNamingNoPolyline()
        {
            CadDocument document = Framed("AC1027", out string text, out string border);
            CadCommandSession session = Session(document);
            Run(session, "ERASE", new[] { text }, Enter);

            Run(session, "OOPS");

            Assert.True(Lives(document, text));
            Assert.False(Lives(document, border));
            Assert.False(Names((DxfMText)document.FindEntity(text)));
        }

        [Fact]
        public void TheTextOfAnExplodedBlock_TakesThePolylineExplodedWithIt()
        {
            CadDocument document = InABlock(out string insert);
            CadCommandSession session = Session(document);
            Run(session, "EXPLODE", new[] { insert }, Enter);
            string text = document.Database.ModelSpace.OfType<DxfMText>().Single().Handle;
            Assert.DoesNotContain(session.Editor.SelectAll(), h => document.FindEntity(h) is DxfPolyline);

            Run(session, "MOVE", new[] { text }, Enter, P(0, 0), P(5, 5));

            Assert.Empty(document.Database.ModelSpace.OfType<DxfPolyline>());
        }

        [Fact]
        public void ABlockOfSelectedFramedText_AndTheBlockEditor_LeaveNoPolyline()
        {
            CadDocument document = Framed("AC1027", out string text, out _);
            CadCommandSession session = Session(document);

            Run(session, "-BLOCK", "B", P(0, 0), new[] { text }, Enter);

            Assert.Empty(document.Database.ModelSpace.OfType<DxfPolyline>());
            Assert.Empty(document.Database.BlockTable["B"].OfType<DxfPolyline>());

            CadDocument held = InABlock(out _);
            CadCommandSession editor = Session(held);
            Run(editor, "-BEDIT", "B");
            string inside = held.WorkingSpace.Block.OfType<DxfMText>().Single().Handle;
            Run(editor, "MOVE", new[] { inside }, Enter, P(0, 0), P(5, 5));
            Run(editor, "BSAVE", "BCLOSE");

            Assert.Empty(held.Database.BlockTable["B"].OfType<DxfPolyline>());
        }

        /// <summary>The framed text and its polyline in a block B, placed once.</summary>
        private static CadDocument InABlock(out string insert)
        {
            CadDocument made = Framed("AC1027", out _, out _);
            DxfDatabase db = made.Database;
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            db.WblockCloneObjects(db.ModelSpace.Where(e => !(e is DxfLine)).ToList(), block);

            foreach (DxfEntity entity in db.ModelSpace.Where(e => !(e is DxfLine)).ToList())
            {
                entity.Erase();
            }

            var reference = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(reference);
            insert = reference.Handle;
            CadDocument document = CadDocument.From(DxfDatabase.Parse(db.ToText()));
            Assert.Single(document.Database.BlockTable["B"].OfType<DxfPolyline>());
            Assert.True(Names(document.Database.BlockTable["B"].OfType<DxfMText>().Single()));
            return document;
        }

        [Fact]
        public void ADrawingReadFromADwg_DoesTheSame()
        {
            CadDocument made = Framed("AC1024", out _, out _);
            CadDocument document = CadDocument.From(Dwg(made.Database, "AC1024"));
            DxfMText text = document.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.True(Names(text));

            Run(Session(document), "ERASE", new[] { text.Handle }, Enter);

            Assert.Empty(document.Database.ModelSpace.OfType<DxfPolyline>());
        }

        [Theory]
        [InlineData("AC1024", "MOVE")]
        [InlineData("AC1027", "ERASE")]
        public void TwoTextsNamingOnePolyline_NeitherNamesItOnceItGoes(string version, string change)
        {
            CadDocument document = Framed(version, out string text, out string border, out string second, Twice);

            Run(Session(document), change == "MOVE" ? Moving(text) : new object[] { "ERASE", new[] { text }, Enter });

            Assert.False(Lives(document, border));
            Assert.False(Names((DxfMText)document.FindEntity(second)));
            Assert.True(document.Undo());
            Assert.True(Names((DxfMText)document.FindEntity(second)));
        }

        [Fact]
        public void ATextCopiedByEntmake_NamesNothingOnceThePolylineGoes()
        {
            CadDocument document = Framed("AC1027", out string text, out _);
            CadCommandSession session = Session(document);
            session.Feed("(entmake (entget (handent \"" + text + "\") '(\"*\")))");

            Run(session, Moving(text));

            Assert.Equal(2, document.Database.ModelSpace.OfType<DxfMText>().Count());
            Assert.DoesNotContain(document.Database.ModelSpace.OfType<DxfMText>(), Names);
        }

        [Theory]
        [InlineData("(entdel (handent \"#\"))")]
        [InlineData("(command \"_.ERASE\" (handent \"#\") \"\")")]
        [InlineData("(vl-load-com)(vla-delete (vlax-ename->vla-object (handent \"#\")))")]
        public void ThePolylineTakenOutByItself_IsNamedByNoText(string form)
        {
            CadDocument document = Framed("AC1027", out string text, out string border);

            Session(document).Feed("(progn " + form.Replace("#", border) + ")");

            Assert.False(Lives(document, border), "the polyline stayed");
            Assert.False(Names((DxfMText)document.FindEntity(text)));
            Assert.True(document.Undo());
            Assert.True(Names((DxfMText)document.FindEntity(text)));
        }

        [Theory]
        [InlineData("RIM")]
        [InlineData("WORDS")]
        public void ALayerDeletedWithThePolylineOrTheText_LeavesNeitherNamingNorPolyline(string layer)
        {
            CadDocument document = Framed("AC1027", out string text, out string border, out _, (db, words, rim) =>
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "RIM" });
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "WORDS" });
                rim.Layer = "RIM";
                words.Layer = "WORDS";
            });

            Run(Session(document), "-LAYDEL", "Name", layer, Enter, "Yes");

            Assert.False(Lives(document, border), "the polyline stayed");
            Assert.Equal(layer == "RIM", Lives(document, text));
            Assert.DoesNotContain(document.Database.ModelSpace.OfType<DxfMText>(), Names);
        }

        [Fact]
        public void ATextNamingAPolylineTheDrawingHasNot_ForgetsItAtItsFirstEdit()
        {
            CadDocument document = Framed("AC1027", out string text, out _, out _, (db, words, rim) => rim.Erase());
            Assert.True(Names((DxfMText)document.FindEntity(text)));

            Run(Session(document), Moving(text));

            Assert.False(Names((DxfMText)document.FindEntity(text)));
        }

        [Fact]
        public void ATextOfABlockBroughtBackByOops_NamesNoPolyline()
        {
            CadDocument document = Framed("AC1027", out string text, out string border);
            CadCommandSession session = Session(document);
            Run(session, "-BLOCK", "B", P(0, 0), new[] { text }, Enter);

            Run(session, "OOPS");

            Assert.True(Lives(document, text));
            Assert.False(Lives(document, border));
            Assert.False(Names((DxfMText)document.FindEntity(text)));
        }

        [Fact]
        public void ThePolylineInAnotherBlockThanItsText_GoesWithTheText()
        {
            CadDocument document = Framed("AC1027", out string text, out string border, out _, (db, words, rim) =>
            {
                var other = new DxfBlockTableRecord { Name = "OTHER" };
                db.BlockTable.Add(other);
                var moved = (DxfPolyline)rim.Clone();
                other.AppendEntity(moved);
                rim.Erase();
                Name(words, moved.Handle);
            });

            Run(Session(document), Moving(text));

            Assert.Empty(document.Database.BlockTable["OTHER"].OfType<DxfPolyline>());
            Assert.False(Names((DxfMText)document.FindEntity(text)));
        }

        [Fact]
        public void AHandleWrittenWithALeadingZero_IsTheSamePolyline()
        {
            CadDocument document = Framed("AC1027", out string text, out string border, out _, (db, words, rim) =>
                Name(words, "0" + rim.Handle)
            );
            CadCommandSession session = Session(document);
            Assert.DoesNotContain(border, session.Editor.SelectAll());

            Run(session, Moving(text));

            Assert.False(Lives(document, border));
        }

        [Fact]
        public void NCopy_DoesNotPickThePolylineOfATextInABlock()
        {
            CadDocument document = InABlock(out _);
            GeoPoint2 low = document.Database.BlockTable["B"].OfType<DxfPolyline>().Single().GetPoint2dAt(0);

            Run(Session(document), "NCOPY", P(low.X, low.Y + 3.0), Enter, "0,0", "500,0");

            Assert.Empty(document.Database.ModelSpace.OfType<DxfPolyline>());
        }

        [Fact]
        public void RefEditSavedWithNothingChanged_LeavesNoPolylineLoose()
        {
            CadDocument document = InABlock(out _);
            CadCommandSession session = Session(document);
            GeoPoint2 low = document.Database.BlockTable["B"].OfType<DxfPolyline>().Single().GetPoint2dAt(0);

            Run(session, "-REFEDIT", P(low.X, low.Y + 3.0), "O", "A", "N");

            Assert.Single(session.Editor.SelectAll(), h => document.FindEntity(h) is DxfMText);
            Assert.DoesNotContain(session.Editor.SelectAll(), h => document.FindEntity(h) is DxfPolyline);

            Run(session, "REFCLOSE", "Save");

            Assert.Empty(document.Database.BlockTable["B"].OfType<DxfPolyline>());
            Assert.DoesNotContain(document.Database.BlockTable["B"].OfType<DxfMText>(), Names);
        }

        [Fact]
        public void RefEditOfAnExternalReferenceSaved_LeavesNoPolylineInItsFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "bp1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument made = Framed("AC1027", out _, out _);
                made.Database.Save(Path.Combine(folder, "part.dxf"));
                var host = new DxfDatabase("AC1027");
                host.Save(Path.Combine(folder, "host.dxf"));
                CadDocument document = CadDocument.Open(Path.Combine(folder, "host.dxf"));
                CadCommandSession session = Session(document);
                Run(session, "-XREF", "Attach", Path.Combine(folder, "part.dxf"), P(0, 0), "1", "1", "0");
                DxfPolyline drawn = CadDrawingFile
                    .Open(Path.Combine(folder, "part.dxf"))
                    .ModelSpace.OfType<DxfPolyline>()
                    .Single();
                GeoPoint2 low = drawn.GetPoint2dAt(0);

                Run(session, "-REFEDIT", P(low.X, low.Y + 3.0), "O", "A", "N");
                Assert.DoesNotContain(session.Editor.SelectAll(), h => document.FindEntity(h) is DxfPolyline);
                Run(session, "REFCLOSE", "Save");

                DxfDatabase part = CadDrawingFile.Open(Path.Combine(folder, "part.dxf"));
                Assert.Empty(part.ModelSpace.OfType<DxfPolyline>());
                Assert.DoesNotContain(part.ModelSpace.OfType<DxfMText>(), Names);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheBlockAnInsertedDrawingBrings_HasItsPolylineKnownAsABorder(bool redefine)
        {
            string folder = Path.Combine(Path.GetTempPath(), "bp1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string part = Path.Combine(folder, "part.dxf");
                Framed("AC1027", out _, out _).Database.Save(part);
                CadDocument document = CadDocument.From(new DxfDatabase("AC1027"));
                if (redefine)
                {
                    var was = new DxfBlockTableRecord { Name = "part" };
                    document.Database.BlockTable.Add(was);
                    was.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)));
                }

                CadCommandSession session = Session(document);

                // Read before the block comes, as a drawing shown has been.
                Assert.Empty(session.Editor.SelectAll());
                CadTextBorders.HandlesOf(document.Database);

                if (redefine)
                {
                    Run(session, "-INSERT", "part=" + part, "Y", P(0, 0), "1", "1", "0");
                }
                else
                {
                    Run(session, "-INSERT", part, P(0, 0), "1", "1", "0");
                }

                DxfPolyline brought = document.Database.BlockTable["part"].OfType<DxfPolyline>().Single();
                Assert.True(CadTextBorders.IsBorder(brought));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APastedTextThatBringsItsPolyline_HasItAsItsBorder(bool framedAlready)
        {
            CadDocument document = framedAlready
                ? Framed("AC1027", out _, out _)
                : CadDocument.From(new DxfDatabase("AC1027"));
            CadCommandSession session = Session(document);
            var clipboard = new CadMemoryClipboard();

            // The objects of another program or an older version, which hold the polyline beside the text.
            clipboard.SetData(new CadClipboardData(Framed("AC1027", out _, out _).Database.ToText(), null));
            session.Clipboard = clipboard;

            // Read before the paste, as a drawing shown has been.
            CadTextBorders.HandlesOf(document.Database);
            string[] had = document.Database.ModelSpace.Select(e => e.Handle).ToArray();

            Run(session, "PASTECLIP", P(1000, 500));

            DxfEntity[] came = document.Database.ModelSpace.Where(e => !had.Contains(e.Handle)).ToArray();
            string text = came.OfType<DxfMText>().Single().Handle;
            string border = came.OfType<DxfPolyline>().Single().Handle;
            Assert.True(CadTextBorders.IsBorder((DxfEntity)document.FindEntity(border)));
            Assert.DoesNotContain(border, session.Editor.SelectAll());

            Run(session, "MOVE", new[] { text }, Enter, P(0, 0), P(5, 5));

            Assert.False(Lives(document, border));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("1")]
        public void ABoundReference_HasThePolylinesOfItsTextsAsTheirBorders(string bindType)
        {
            InFolder(folder =>
            {
                string part = Path.Combine(folder, "part.dxf");
                Framed("AC1027", out _, out _, out _, null, noLine: true).Database.Save(part);
                string host = Path.Combine(folder, "host.dxf");
                new DxfDatabase("AC1027").Save(host);
                CadDocument document = CadDocument.Open(host);
                CadCommandSession session = Session(document);
                Run(session, "-XREF", "A", part, P(0, 0), Enter, Enter, Enter);
                Run(session, "BINDTYPE", bindType);
                CadTextBorders.HandlesOf(document.Database);

                Run(session, "-XREF", "B", "part");

                DxfPolyline bound = document.Database.BlockTable["part"].OfType<DxfPolyline>().Single();
                Assert.True(CadTextBorders.IsBorder(bound));
                Assert.Empty(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayPolyline2>());
            });
        }

        [Fact]
        public void ABlockThatComesAsAnotherGoesInOneEdit_HasItsPolylineKnownAsABorder()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"));
            document.Database.BlockTable.Add(new DxfBlockTableRecord { Name = "old" });
            DxfDatabase other = Framed("AC1027", out _, out _).Database;
            CadTextBorders.HandlesOf(document.Database);

            CadEditResult done = document.ApplyEdit(
                "Swap",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Block", null, "part") },
                s =>
                {
                    s.Database.BlockTable["old"].Erase();
                    s.Database.Insert("part", other, true);
                }
            );

            Assert.True(done.Succeeded, done.Message);
            DxfPolyline brought = document.Database.BlockTable["part"].OfType<DxfPolyline>().Single();
            Assert.True(CadTextBorders.IsBorder(brought));
        }

        private static void InFolder(Action<string> test)
        {
            string folder = Path.Combine(Path.GetTempPath(), "bp1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                test(folder);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void LastAndSelectSimilar_PassThePolylineBy()
        {
            CadDocument document = Framed(
                "AC1027",
                out string text,
                out string border,
                out string own,
                (db, words, rim) =>
                {
                    var mine = (DxfPolyline)rim.Clone();
                    db.ModelSpace.AppendEntity(mine);
                },
                noLine: true,
                polylineLast: true
            );
            CadCommandSession session = Session(document);

            // The border is the newest object of the space; the user's rectangle is drawn before it.
            Run(session, "ERASE", "L", Enter);

            Assert.True(Lives(document, border));
            Assert.False(Lives(document, own));
            Assert.True(document.Undo());

            Assert.Equal(new[] { own }, CadSelectSimilar.Find(document, document.ModelSpace, new[] { own }, 2));
        }

        [Fact]
        public void TheCountOfTheSpace_DblistAndIsolation_LeaveThePolylineOut()
        {
            CadDocument document = Framed("AC1027", out string text, out string border);
            CadCommandSession session = Session(document);
            Assert.Equal(2, document.EntityCount);

            Run(session, "DBLIST");
            Assert.DoesNotContain(session.History, line => line.Contains("LWPOLYLINE"));

            Run(session, "ISOLATEOBJECTS", new[] { text }, Enter);
            Assert.True(((DxfEntity)document.FindEntity(border)).Visible);
        }

        /// <summary>A second text that names the same polyline.</summary>
        private static void Twice(DxfDatabase db, DxfMText words, DxfPolyline rim)
        {
            var second = new DxfMText
            {
                Contents = "CD",
                TextHeight = 10.0,
                Location = new GeoPoint3(100, 0, 0),
            };
            db.ModelSpace.AppendEntity(second);
            second.ShowBorders = true;
            List<DxfTypedValue> data = second.XData.ToList();
            int end = data.FindIndex(v => v.Value == "ACAD_MTEXT_TEXT_BORDERS_END");
            data.InsertRange(end, new[] { new DxfTypedValue(1070, "5"), new DxfTypedValue(1005, rim.Handle) });
            second.XData = data.ToArray();
        }

        private static void Name(DxfMText words, string handle) =>
            words.XData = words.XData.Select(v => v.TypeCode == 1005 ? new DxfTypedValue(1005, handle) : v).ToArray();

        private static object[] Moving(string handle) =>
            new object[] { "MOVE", new[] { handle }, Enter, P(0, 0), P(5, 5) };

        private static DxfDatabase Dwg(DxfDatabase database, string version)
        {
            using (var stream = new MemoryStream())
            {
                DwgWriter.Write(database, stream, version);
                stream.Position = 0;
                return DwgReader.Open(stream);
            }
        }

        private static void Change(CadDocument document, CadCommandSession session, string text, string change)
        {
            var picked = new[] { text };

            switch (change)
            {
                case "MOVE":
                    Run(session, "MOVE", picked, Enter, P(0, 0), P(5, 5));
                    break;
                case "ERASE":
                    Run(session, "ERASE", picked, Enter);
                    break;
                case "ROTATE":
                    Run(session, "ROTATE", picked, Enter, P(0, 0), "90");
                    break;
                case "SCALE":
                    Run(session, "SCALE", picked, Enter, P(0, 0), "2");
                    break;
                case "EXPLODE":
                    Run(session, "EXPLODE", picked, Enter);
                    break;
                case "GRIP":
                    Assert.True(document.GripDrag(text, 0, P(30, 30)).Succeeded);
                    break;
                default:
                    var entity = (DxfMText)document.FindEntity(text);
                    CadEditResult done = document.ApplyEdit(
                        "Properties",
                        new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, text) },
                        scope =>
                        {
                            if (change == "FRAMEOFF")
                            {
                                entity.ShowBorders = false;
                            }
                            else
                            {
                                entity.Contents = "words that are longer";
                            }
                        }
                    );
                    Assert.True(done.Succeeded, done.Message);
                    break;
            }
        }

        private static bool Lives(CadDocument document, string handle) =>
            document.FindEntity(handle) is DxfEntity found && !found.IsErased;

        private static bool Names(DxfMText text) =>
            text.GetXDataForApplication("ACAD")?.Any(v => v.TypeCode == 1005 && v.Value.Trim() != "0") == true;

        private static string Line(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfLine>().Single().Handle;

        private static string[] Sorted(System.Collections.Generic.IEnumerable<string> handles) =>
            handles.OrderBy(h => h).ToArray();

        private static string Records(CadDocument document, string text, string border)
        {
            var mtext = (DxfMText)document.FindEntity(text);
            var polyline = (DxfPolyline)document.FindEntity(border);
            return string.Join("|", mtext.XData.Select(v => v.TypeCode + " " + v.Value))
                + mtext.Location
                + polyline.GetPoint2dAt(0)
                + polyline.GetPoint2dAt(2);
        }

        /// <summary>A drawing as AutoCAD saves it before R2018: a framed MTEXT naming the rectangle of its frame, and a line.</summary>
        private static CadDocument Framed(string version, out string text, out string border) =>
            Framed(version, out text, out border, out _, null);

        /// <summary><paramref name="other"/> is the object <paramref name="more"/> added last to model space.</summary>
        private static CadDocument Framed(
            string version,
            out string text,
            out string border,
            out string other,
            Action<DxfDatabase, DxfMText, DxfPolyline> more,
            bool noLine = false,
            bool polylineLast = false
        )
        {
            var db = new DxfDatabase(version);
            var mtext = new DxfMText { Contents = "AB", TextHeight = 10.0 };
            db.ModelSpace.AppendEntity(mtext);
            mtext.ShowBorders = true;

            // The rectangle the frame is drawn as.
            DisplayText2 shown = CadDocument
                .From(db)
                .GetDisplay(CadDocument.From(db).ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single();
            double[] ring = shown
                .Parts.Select(p => p is DisplayFill2 fill ? fill.Rings.Single() : (p as DisplayPolyline2)?.Xy.ToArray())
                .Single(r => r != null);
            double[] xs = ring.Where((v, k) => k % 2 == 0).ToArray();
            double[] ys = ring.Where((v, k) => k % 2 == 1).ToArray();

            var rectangle = new DxfPolyline { Closed = true };
            rectangle.AddVertexAt(0, new GeoPoint2(xs.Min(), ys.Min()), 0, 0, 0);
            rectangle.AddVertexAt(1, new GeoPoint2(xs.Max(), ys.Min()), 0, 0, 0);
            rectangle.AddVertexAt(2, new GeoPoint2(xs.Max(), ys.Max()), 0, 0, 0);
            rectangle.AddVertexAt(3, new GeoPoint2(xs.Min(), ys.Max()), 0, 0, 0);
            db.ModelSpace.AppendEntity(rectangle);
            List<DxfTypedValue> data = mtext.XData.ToList();
            int end = data.FindIndex(v => v.Value == "ACAD_MTEXT_TEXT_BORDERS_END");
            data.InsertRange(end, new[] { new DxfTypedValue(1070, "5"), new DxfTypedValue(1005, rectangle.Handle) });
            mtext.XData = data.ToArray();

            if (!noLine)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(300, 0, 0)));
            }

            more?.Invoke(db, mtext, rectangle);
            other = db.ModelSpace.Last(e => !e.IsErased).Handle;

            if (polylineLast)
            {
                // Named anew, by a rectangle made after every other object.
                var again = (DxfPolyline)rectangle.Clone();
                db.ModelSpace.AppendEntity(again);
                rectangle.Erase();
                Name(mtext, again.Handle);
                rectangle = again;
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(db.ToText()));
            text = mtext.Handle;
            border = rectangle.Handle;
            return document;
        }
    }
}
