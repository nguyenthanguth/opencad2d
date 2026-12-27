using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The lookup parameter, lookup action and Property Lookup Table of the Block Editor, its grips (BGRIPSET), their insertion
    /// cycling order (BCYCLEORDER), and MOVE and COPY of parameters.
    /// </summary>
    public class BlockLookupTableTests
    {
        /// <summary>A block DOOR of a line 900 long with a linear parameter Distance1 along it, open in the Block Editor.</summary>
        private static CadCommandSession Door(out CadDocument document)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord
            {
                Name = "DOOR",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            document = CadDocument.From(database, "door.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "DOOR", "BPARAMETER", "Linear", "0,0", "900,0", "450,200", Enter);
        }

        private static IReadOnlyList<CadAuthoringElement> Elements(CadDocument document) =>
            document.BlockEditor.Elements;

        private static CadAuthoringElement LookupActionOf(CadDocument document) =>
            Elements(document).Single(e => e.TypeName == "Lookup action");

        /// <summary>Where the lookup action's bar stands, as it is typed.</summary>
        private static string ActionAt(CadDocument document)
        {
            GeoPoint2 at = document
                .BlockEditor.Glyphs.Single(g => g.Label.StartsWith("Lookup") && !g.IsParameter)
                .Bolt.Value;
            return at.X.ToString("R", CultureInfo.InvariantCulture)
                + ","
                + at.Y.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>The Property Lookup Table of the block's lookup action, as BLOOKUPTABLE's window is given it.</summary>
        private static CadLookupTableRequest Table(CadCommandSession session, CadDocument document)
        {
            CadLookupTableRequest table = null;

            void Take(object sender, CadUiRequestEventArgs e)
            {
                table = (CadLookupTableRequest)e.Payload;
                e.Handled = true;
            }

            session.UiRequested += Take;
            Run(session, "BLOOKUPTABLE", ActionAt(document));
            session.UiRequested -= Take;
            return table;
        }

        private static string[] Rows(CadCommandSession session, CadDocument document) =>
            Table(session, document).Rows.Select(r => string.Join("|", r)).ToArray();

        private static int Grips(CadDocument document) => CadCycleOrderRequest.Of(document.BlockEditor).Rows.Count;

        /// <summary>The heights the linear parameters stand at, read at their end grips.</summary>
        private static double[] Heights(CadDocument document) =>
            document.BlockEditor.Glyphs.Select(g => g.Grips[0].Y).OrderBy(y => y).ToArray();

        private static CadCommandSession Lookup(CadCommandSession session, params string[] rows)
        {
            Run(session, "BPARAMETER", "looKup", "300,400", Enter);
            var inputs = new List<object> { "BACTION", "Lookup", "300,400" };
            inputs.Add("Distance1");
            inputs.AddRange(rows);
            inputs.Add(Enter);
            return Run(session, inputs.ToArray());
        }

        [Fact]
        public void ALookupParameterAndAction_TypedWithNoWindow_MakeTheTable()
        {
            CadCommandSession session = Door(out CadDocument document);

            Lookup(session, "900 = Single", "1800, 2000 = Double");

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "900|Single", "1800, 2000|Double" }, Rows(session, document));
            Assert.Equal(new[] { false, true }, Table(session, document).Columns.Select(c => c.IsLookup));
        }

        [Fact]
        public void ARange_IsRefusedWithItsReason_Typed()
        {
            CadCommandSession session = Door(out CadDocument document);

            Lookup(session, "[600,900] = Narrow", "900 = Single");

            Assert.Contains(session.History, l => l.StartsWith("A range such as [600,900] is not taken"));
            Assert.Equal(new[] { "900|Single" }, Rows(session, document));
        }

        [Fact]
        public void TheTableWindow_ReadsWhatIsThere_AndWritesWhatItChanged()
        {
            CadCommandSession session = Door(out CadDocument document);
            Lookup(session, "900 = Single");
            var seen = new List<string>();
            void Change(object sender, CadUiRequestEventArgs e)
            {
                var table = (CadLookupTableRequest)e.Payload;
                seen.AddRange(table.Columns.Select(c => c.Name));
                seen.AddRange(table.Rows.Select(r => string.Join("|", r)));
                table.Rows.Add(new List<string> { "(900,)", "Wide" });
                seen.Add(table.Audit(out int row, out int column));
                seen.Add(row + "," + column);
                table.Rows[1] = new List<string> { "900", "Again" };
                seen.Add(table.Audit(out row, out column));
                table.Rows[1] = new List<string> { "1200", "Wide" };
                table.Rows.Add(new List<string> { "", "" });
                seen.Add(table.Audit(out row, out column));
                table.Columns[1].ReverseLookup = false;
                table.Columns[1].Unmatched = "Other";
                table.Action = CadDialogAction.Ok;
                e.Handled = true;
            }

            session.UiRequested += Change;
            Run(session, "BLOOKUPTABLE", ActionAt(document));
            session.UiRequested -= Change;

            Assert.Equal("Distance1", seen[0]);
            Assert.Equal("900|Single", seen[2]);
            Assert.StartsWith("A range such as", seen[3]);
            Assert.Equal("1,0", seen[4]);
            Assert.Equal("Duplicate row of input values found.", seen[5]);
            Assert.Equal("No errors found.", seen[6]);
            CadLookupTableRequest after = Table(session, document);
            Assert.Equal(new[] { "900|Single", "1200|Wide" }, after.Rows.Select(r => string.Join("|", r)));
            Assert.False(after.Columns[1].ReverseLookup);
            Assert.Equal("Other", after.Columns[1].Unmatched);
        }

        [Fact]
        public void ASecondActionOfALookupParameter_IsRefused()
        {
            CadCommandSession session = Door(out CadDocument document);
            Lookup(session, "900 = Single");

            Run(session, "BACTION", "Lookup", "300,400");

            Assert.Single(Elements(document), e => e.TypeName == "Lookup action");
        }

        [Fact]
        public void GripSet_TakesTheGripsAway_AndPutsThemBack_AndUndoTakesItBack()
        {
            CadCommandSession session = Door(out CadDocument document);
            int had = Grips(document);

            Run(session, "BGRIPSET", "450,0", "0");
            Assert.Equal(0, Grips(document));

            Run(session, "BGRIPSET", "450,0", "2");
            Assert.Equal(2, Grips(document));

            Run(session, "U", "U");
            Assert.Equal(had, Grips(document));
        }

        [Fact]
        public void CycleOrder_TypedByName_CyclesThoseNamedInTheirOrder()
        {
            CadCommandSession session = Door(out CadDocument document);
            Run(session, "BGRIPSET", "450,0", "2");

            Run(session, "BCYCLEORDER", "Distance1 end, Distance1 start");

            List<GeoPoint3> points = CadInsertionCycling.PointsOf(document.BlockEditor.Space.Block);
            Assert.Equal(new[] { 900.0, 0.0 }, points.Select(p => p.X));
        }

        [Fact]
        public void MoveOfAParameter_MovesItsPoints_AndCopyMakesASecondOfItsOwnName()
        {
            CadCommandSession session = Door(out CadDocument document);

            Run(session, "MOVE", new[] { Elements(document)[0].Handle }, Enter, "0,0", "0,50");

            Assert.Equal(new[] { 50.0 }, Heights(document));

            Run(session, "COPY", new[] { Elements(document)[0].Handle }, Enter, "0,0", "0,300", Enter);

            Assert.Equal(
                new[] { "Distance1", "Distance2" },
                Elements(document).Select(e => e.Labels[0]).OrderBy(l => l)
            );
            Assert.Equal(new[] { 50.0, 350.0 }, Heights(document));

            Run(session, "U");

            Assert.Single(Elements(document));
        }

        [Fact]
        public void TheEditorsExtents_TakeInConstructionGeometryShown_NotHidden()
        {
            CadCommandSession session = Door(out CadDocument document);
            Run(session, "LINE", "0,0", "0,5000", Enter);
            string handle = document.BlockEditor.Space.Block.OfType<DxfLine>().Last().Handle;
            Run(session, "BCONSTRUCTION", new[] { handle }, Enter, "Convert");
            double Top() => CadBlockAuthoring.WithGlyphs(document, document.BlockEditor.Space, DisplayBox.Empty).MaxY;

            Assert.Equal(5000.0, Top(), 6);

            Run(session, "BCONSTRUCTION", "Hide all");

            Assert.True(Top() < 1000.0);
        }

        [Fact]
        public void AStretchOfAll_LeavesOutWhatTheFrameDoesNotReach_AndSaysSo()
        {
            CadCommandSession session = Door(out CadDocument document);
            Run(session, "LINE", "0,500", "100,500", Enter);

            Run(session, "BACTION", "sTretch", "450,0", Enter, "800,-100", "1000,100", "ALL", Enter, "700,-300");

            Assert.Contains(session.History, l => l.StartsWith("1 objects with no point a stretch moves"));
            Assert.Single(Elements(document), e => e.TypeName == "Stretch action");
        }

        [Fact]
        public void CopyOfAnAction_AloneOrWithItsParameterAndObjects()
        {
            CadCommandSession session = Door(out CadDocument document);
            Run(session, "BACTION", "sTretch", "450,0", Enter, "800,-100", "1000,100", "ALL", Enter, "700,-300");
            CadAuthoringElement Named(string name) => Elements(document).Single(e => e.Name == name);
            DxfLine[] Lines() => document.BlockEditor.Space.Block.OfType<DxfLine>().ToArray();
            string line = Lines().Single().Handle;

            Run(session, "COPY", new[] { Named("Stretch").Handle }, Enter, "0,0", "0,-100", Enter);

            Assert.Single(Elements(document), e => e.Name == "Stretch1");

            Run(session, "U");
            string[] all = { Named("Linear").Handle, Named("Stretch").Handle, line };
            Run(session, "COPY", all, Enter, "0,0", "0,500", Enter);

            Assert.Single(Elements(document), e => e.Name == "Stretch1");
            Assert.Equal(new[] { "Distance1", "Distance2" }, Labels(document));

            Run(session, "BSAVE", "BCLOSE", "-INSERT", "DOOR", "0,0", "1", "1", "0");
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            double[] Ends() =>
                document
                    .ModelSpace.Block.OfType<DxfBlockReference>()
                    .Single()
                    .BlockTableRecord.OfType<DxfLine>()
                    .OrderBy(l => l.StartPoint.Y)
                    .Select(l => l.EndPoint.X)
                    .ToArray();

            // The copied action stretches the copied line and follows the copied parameter; each leaves the other's alone.
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Distance2", "1200").Succeeded);
            Assert.Equal(new[] { 900.0, 1200.0 }, Ends());
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Distance1", "1000").Succeeded);
            Assert.Equal(new[] { 1000.0, 1200.0 }, Ends());
        }

        /// <summary>The door with a lookup of its length, and a visibility parameter of two states beside them.</summary>
        private static CadCommandSession States(out CadDocument document)
        {
            CadCommandSession session = Door(out document);
            Lookup(session, "900 = Single");
            Run(session, "BPARAMETER", "Visibility", "0,300");
            return Run(session, "BVSTATE", "New", "Closed", "Show all");
        }

        // BLOOKUPTABLE with the window's work done by hand: what it did to the table, then OK.
        private static void Window(
            CadCommandSession session,
            CadDocument document,
            System.Action<CadLookupTableRequest> work
        )
        {
            void Change(object sender, CadUiRequestEventArgs e)
            {
                var table = (CadLookupTableRequest)e.Payload;
                work(table);
                table.Action = CadDialogAction.Ok;
                e.Handled = true;
            }

            session.UiRequested += Change;
            Run(session, "BLOOKUPTABLE", ActionAt(document));
            session.UiRequested -= Change;
        }

        [Fact]
        public void AVisibilityStateNotThere_AndATableWithNoLookup_AreRefusedByAudit()
        {
            CadCommandSession session = States(out CadDocument document);
            var seen = new List<string>();

            Window(session, document, table =>
            {
                table.AddColumn(table.Available.Single(c => c.Type == "Visibility"));
                table.Rows[0][1] = "Closed";
                seen.Add(table.Audit(out int row, out int column) + " " + row + "," + column);
                table.Rows[0][1] = "Open";
                seen.Add(table.Audit(out row, out column) + " " + row + "," + column);
                table.Rows[0][1] = "Closed";
                table.RemoveColumn(table.Columns.Single(c => c.IsLookup));
                seen.Add(table.Audit(out row, out column) + " " + row + "," + column);
                table.AddColumn(table.Available.Single(c => c.IsLookup));
                table.Rows[0][2] = "Single";
            });

            Assert.Equal(
                new[]
                {
                    "No errors found. -1,-1",
                    "There is no visibility state Open. 0,1",
                    "A lookup table needs a lookup property: add one with Add Properties. 0,-1",
                },
                seen
            );
        }

        [Fact]
        public void ATableTheBlockDoesNotTake_IsRefusedOnTheCommandLineOnce()
        {
            CadCommandSession session = States(out CadDocument document);

            Window(session, document, table => table.RemoveColumn(table.Columns.Single(c => c.IsLookup)));

            Assert.Single(session.History, l => l.Contains("has a lookup column"));
            Assert.Equal(new[] { "900|Single" }, Rows(session, document));
        }

        [Fact]
        public void CopyOfEverything_LeavesOutWhatABlockHasOneOf_AndNamesIt()
        {
            CadCommandSession session = States(out CadDocument document);
            Run(session, "BACTION", "sTretch", "450,0", Enter, "800,-100", "1000,100", "ALL", Enter, "700,-300");
            string[] had = Elements(document).Select(e => e.Name).ToArray();

            Run(session, "COPY", "ALL", Enter, "0,0", "0,2000", Enter);

            Assert.Equal(
                new[] { "Linear1", "Lookup2", "Stretch1" },
                Elements(document).Select(e => e.Name).Except(had).OrderBy(n => n)
            );
            Assert.Equal(
                "Not copied: Lookup1, Visibility State.",
                session.History.Single(l => l.StartsWith("Not copied"))
            );
        }

        [Fact]
        public void CopyNamesAnElementWithNoNameByItsKind()
        {
            CadCommandSession session = States(out CadDocument document);
            Run(session, "BSAVE", "BCLOSE");
            string text = document.Database.ToText().Replace("\r\n", "\n");
            Assert.Contains("\n300\nVisibility State\n", text);
            CadDocument nameless = CadDocument.From(
                DxfDatabase.Parse(text.Replace("\n300\nVisibility State\n", "\n300\n\n")),
                "nameless.dxf"
            );
            session = Session(nameless);
            session.Tolerance = Tolerance.Default;

            Run(session, "-BEDIT", "DOOR", "COPY", "ALL", Enter, "0,0", "0,2000", Enter);

            string left = session.History.Single(l => l.StartsWith("Not copied"));
            Assert.DoesNotContain(", .", left);
            Assert.StartsWith("Not copied: Lookup1, ", left);
        }

        /// <summary>An action's bar standing on a grip of its parameter is nearer, and is not what these prompts ask for.</summary>
        [Fact]
        public void APromptForAParameter_FindsItUnderAnActionsBar()
        {
            CadCommandSession session = Door(out CadDocument document);
            string line = document.BlockEditor.Space.Block.OfType<DxfLine>().Single().Handle;
            Run(session, "BACTION", "Move", "900,0", Enter, new[] { line }, Enter, "900,0");

            Run(session, "BACTION", "Move", "900,0", Enter, new[] { line }, Enter, "1100,0");

            Assert.Equal(2, Elements(document).Count(e => e.TypeName == "Move action"));

            Run(session, "BGRIPSET", "900,0", "0");

            Assert.Equal(0, Grips(document));
        }

        /// <summary>A block V of a line shown, one invisible and one of construction geometry, the lines at y 0, 7 and 9.</summary>
        private static CadDocument Guided(bool states, out string insert)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord
            {
                Name = "V",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            DxfLine Line(double y, bool visible)
            {
                var line = new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)) { Visible = visible };
                block.AppendEntity(line);
                return line;
            }

            DxfLine shown = Line(0, true);
            Line(7, false);
            DxfLine guide = Line(9, false);
            guide.XData = new[] { new DxfTypedValue(1001, "ACAD_BCONSTRUCTION"), new DxfTypedValue(1070, "1") };

            if (states)
            {
                block.AddVisibilityParameter(
                    "Kind",
                    null,
                    new GeoPoint3(60, 0, 0),
                    new[] { new DxfBlockVisibilityState("One", new DxfEntity[] { shown, guide }) }
                );
            }

            var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(reference);
            insert = reference.Handle;
            return CadDocument.From(database, "v.dxf");
        }

        /// <summary>
        /// As AutoCAD 2021's EXPLODE: no construction geometry, and nothing a visibility state hides; an object of a plain block
        /// that is invisible stays in the drawing, invisible. -INSERT *name, BURST and ActiveX's Explode take the same.
        /// </summary>
        [Theory]
        [InlineData("EXPLODE", false, new[] { "0 True", "7 False" })]
        [InlineData("EXPLODE", true, new[] { "0 True" })]
        [InlineData("-INSERT", false, new[] { "0 True", "7 False" })]
        [InlineData("-INSERT", true, new[] { "0 True" })]
        [InlineData("BURST", false, new[] { "0 True", "7 False" })]
        [InlineData("BURST", true, new[] { "0 True" })]
        [InlineData("vla-explode", false, new[] { "0 True", "7 False" })]
        [InlineData("vla-explode", true, new[] { "0 True" })]
        public void Explode_LeavesNoConstructionGeometry_NorWhatAVisibilityStateHides(
            string way,
            bool states,
            string[] left
        )
        {
            CadDocument document = Guided(states, out string insert);
            CadCommandSession session = Session(document);

            if (way == "-INSERT")
            {
                Run(session, "-INSERT", "*V", "0,0", "1", "0");
            }
            else if (way == "vla-explode")
            {
                Run(session, "(progn (vl-load-com) (vla-explode (vlax-ename->vla-object (entlast))))");
            }
            else
            {
                Run(session, way, new[] { insert }, Enter);
            }

            Assert.Equal(
                left,
                document
                    .ModelSpace.Block.OfType<DxfLine>()
                    .OrderBy(l => l.StartPoint.Y)
                    .Select(l => l.StartPoint.Y.ToString(CultureInfo.InvariantCulture) + " " + l.Visible)
            );
        }

        /// <summary>A solid that EXPLODE would not keep anyway is no reason to refuse it.</summary>
        [Theory]
        [InlineData("construction")]
        [InlineData("state")]
        public void ASolidExplodeWouldNotKeep_DoesNotRefuseTheExplode(string hidden)
        {
            var made = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var plain = new DxfBlockTableRecord { Name = "B", Origin = new GeoPoint3(0, 0, 0) };
            made.BlockTable.Add(plain);
            plain.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(9, 0, 0)));

            // The solid goes in before the line, as a file holds it.
            string text = made.ToText().Replace("\r\n", "\n");
            int line0 = text.IndexOf("\nAcDbLine\n", System.StringComparison.Ordinal);
            int at = text.LastIndexOf("\n  0\nLINE\n", line0, System.StringComparison.Ordinal);
            string owner = plain.Handle;
            DxfDatabase database = DxfDatabase.Parse(
                text.Insert(
                    at,
                    "\n  0\n3DSOLID\n  5\nFFF0\n330\n" + owner + "\n100\nAcDbEntity\n  8\n0\n100\nAcDbModelerGeometry"
                )
            );
            DxfBlockTableRecord block = database.BlockTable["B"];
            DxfEntity solid = block.Single(e => e is DxfUnknownEntity);
            DxfEntity line = block.Single(e => e is DxfLine);

            if (hidden == "construction")
            {
                CadConstructionGeometry.Convert(solid);
            }
            else
            {
                block.AddVisibilityParameter(
                    "Kind",
                    null,
                    new GeoPoint3(60, 0, 0),
                    new[]
                    {
                        new DxfBlockVisibilityState("Bare", new[] { line }),
                        new DxfBlockVisibilityState("Full", new[] { line, solid }),
                    }
                );
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(database, "b.dxf");

            Run(Session(document), "EXPLODE", new[] { insert.Handle }, Enter);

            Assert.Empty(document.ModelSpace.Block.OfType<DxfBlockReference>());
            Assert.Single(document.ModelSpace.Block.OfType<DxfLine>());
        }

        [Fact]
        public void AVisibilityStateRenamed_IsRenamedInTheLookupTable()
        {
            CadCommandSession session = States(out CadDocument document);
            Window(session, document, table =>
            {
                table.AddColumn(table.Available.Single(c => c.Type == "Visibility"));
                table.Rows[0][1] = "Closed";
            });

            Assert.True(document.RenameVisibilityState("Closed", "Shut").Succeeded);

            Assert.Equal(new[] { "900|Shut|Single" }, Rows(session, document));
        }

        [Fact]
        public void ALookupParameterCopied_TakesALookupActionOfItsOwn()
        {
            CadCommandSession session = Door(out CadDocument document);
            Lookup(session, "900 = Single");
            string parameter = Elements(document).Single(e => e.IsParameter && e.Labels[0] == "Lookup1").Handle;

            Run(session, "COPY", new[] { parameter }, Enter, "0,0", "0,500", Enter);
            Run(session, "BACTION", "Lookup", "300,900", "Distance1", "900 = Double", Enter);

            Assert.Equal(2, Elements(document).Count(e => e.TypeName == "Lookup action"));
        }

        /// <summary>
        /// A rectangle 100 by 50 with a distance that stretches it and a flip about x = 20, all of it copied by 30, 500: each
        /// property of the INSERT is set, and each side follows its own.
        /// </summary>
        [Fact]
        public void AFlipCopiedWithWhatItHolds_LocksNoProperty()
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord
            {
                Name = "R",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            (double X1, double Y1, double X2, double Y2)[] sides =
            {
                (0, 0, 100, 0),
                (100, 0, 100, 50),
                (100, 50, 0, 50),
                (0, 50, 0, 0),
            };

            foreach (var side in sides)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(side.X1, side.Y1, 0), new GeoPoint3(side.X2, side.Y2, 0)));
            }

            CadDocument document = CadDocument.From(database, "r.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "R", "BPARAMETER", "Linear", "0,0", "100,0", "50,-20", Enter);
            Run(session, "BACTION", "sTretch", "50,-20", Enter, "90,-10", "110,60", "ALL", Enter, "120,-40");
            Run(session, "BPARAMETER", "Flip", "20,-30", "20,80", "40,90");
            Run(session, "BACTION", "Flip", "40,90", "ALL", Enter, "120,90");
            Run(session, "COPY", "ALL", Enter, "0,0", "30,500", Enter);
            Run(session, "BSAVE", "BCLOSE", "-INSERT", "R", "0,0", "1", "1", "0");

            // Each flip holds as many elements and objects: the copy's its own copies of the original's.
            string[] held = document
                .Database.ToText()
                .Replace("\r\n", "\n")
                .Split(new[] { "\n  0\nBLOCKFLIPACTION\n" }, System.StringSplitOptions.None)
                .Skip(1)
                .Select(t =>
                    System.Text.RegularExpressions.Regex.Match(t, "\n *70\n *(\\d+)\n(?:.|\n)*?\n *71\n *(\\d+)\n")
                )
                .Select(m => m.Groups[1].Value + " " + m.Groups[2].Value)
                .ToArray();
            Assert.Equal(2, held.Length);
            Assert.Equal(held[0], held[1]);
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            string[] Sides(bool copy) =>
                document
                    .ModelSpace.Block.OfType<DxfBlockReference>()
                    .Single()
                    .BlockTableRecord.OfType<DxfLine>()
                    .Where(l => (l.StartPoint.Y > 250) == copy)
                    .Select(l =>
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "{0:0.###},{1:0.###} {2:0.###},{3:0.###}",
                            l.StartPoint.X,
                            l.StartPoint.Y,
                            l.EndPoint.X,
                            l.EndPoint.Y
                        )
                    )
                    .OrderBy(t => t, System.StringComparer.Ordinal)
                    .ToArray();
            string[] names = document
                .ModelSpace.Block.OfType<DxfBlockReference>()
                .Single()
                .DynamicBlockReferencePropertyCollection.Where(p => !p.ReadOnly && p.PropertyName != "Origin")
                .Select(p => p.PropertyName)
                .ToArray();

            Assert.Equal(new[] { "Distance1", "Flip state1", "Distance2", "Flip state2" }, names);

            foreach (
                (string name, string value, bool copy) in new[]
                {
                    ("Distance1", "150", false),
                    ("Flip state1", "1", false),
                    ("Distance2", "160", true),
                    ("Flip state2", "1", true),
                }
            )
            {
                string[] moved = Sides(copy);
                string[] stayed = Sides(!copy);

                CadEditResult result = CadDynamicBlocks.SetProperty(document, new[] { insert }, name, value);

                Assert.True(result.Succeeded, name + ": " + result.Message);
                Assert.NotEqual(moved, Sides(copy));
                Assert.Equal(stayed, Sides(!copy));
            }
        }

        private static string[] Labels(CadDocument document) =>
            Elements(document).Where(e => e.IsParameter).Select(e => e.Labels[0]).OrderBy(l => l).ToArray();

        [Fact]
        public void MoveOfEverything_TakesTheStretchFrameAlong()
        {
            CadCommandSession session = Door(out CadDocument document);
            Run(session, "BACTION", "sTretch", "450,0", Enter, "800,-100", "1000,100", "ALL", Enter, "700,-300");

            Run(session, "MOVE", "ALL", Enter, "0,0", "0,500");
            Run(session, "BSAVE", "BCLOSE", "-INSERT", "DOOR", "0,0", "1", "1", "0");
            DxfBlockReference insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single();

            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Distance1", "1200").Succeeded);
            DxfLine line = insert.BlockTableRecord.OfType<DxfLine>().Single();
            Assert.Equal(1200.0, line.EndPoint.X, 6);
            Assert.Equal(500.0, line.EndPoint.Y, 6);
        }
    }
}
