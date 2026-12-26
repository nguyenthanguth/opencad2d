using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A path array turned, mirrored, scaled, moved, put into a block or a layout, or edited in a block stays an array with its
    /// items where they are drawn, tied to its path where the path went with it, as AutoCAD 2021's does.
    /// </summary>
    public class ArrayFollowsItsPathTests
    {
        /// <summary>A line of 10 arrayed 30 apart, from its start, along a polyline (0, 0), (100, 0), (200, 50).</summary>
        private static CadDocument OnPath(GeoPoint2? pick = null)
        {
            var db = new DxfDatabase("AC1027");
            var item = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var path = new DxfPolyline();
            path.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            path.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            path.AddVertexAt(2, new GeoPoint2(200, 50), 0, 0, 0);
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "path.dxf");
            Run(
                Session(document),
                "ARRAYPATH",
                new[] { item.Handle },
                Enter,
                pick ?? P(20, 0),
                "B",
                P(0, 0),
                "I",
                "30",
                Enter,
                Enter
            );
            Assert.Single(document.ModelSpace.Block.OfType<DxfBlockReference>(), i => !i.IsErased);
            return document;
        }

        private static string[] Every(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        private static DxfBlockReference LastArray(DxfBlockTableRecord block) =>
            block.OfType<DxfBlockReference>().Last(i => !i.IsErased);

        private static DxfCurve LastPath(DxfBlockTableRecord block) =>
            block.OfType<DxfPolyline>().Last(i => !i.IsErased);

        /// <summary>The start points of the items as they are drawn.</summary>
        private static List<GeoPoint3> Starts(DxfBlockReference insert) =>
            insert
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(i => !i.IsErased)
                .SelectMany(i =>
                    i.BlockTableRecord.OfType<DxfLine>()
                        .Select(l => (insert.BlockTransform * i.BlockTransform).Transform(l.StartPoint))
                )
                .ToList();

        private static string Said(IEnumerable<GeoPoint3> points) =>
            string.Join(
                " ",
                points
                    .Select(p => Math.Round(p.X, 4) + 0.0 + "," + (Math.Round(p.Y, 4) + 0.0))
                    .OrderBy(p => p, StringComparer.Ordinal)
            );

        /// <summary>The array is tied to the path in its block and draws a number of items, all on it.</summary>
        private static void StandsOnItsPath(CadDocument document, DxfBlockTableRecord block, int items = 8)
        {
            DxfBlockReference insert = LastArray(block);
            DxfCurve path = LastPath(block);
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            Assert.Equal(path.Handle, record.PathHandle);
            List<GeoPoint3> starts = Starts(insert);
            Assert.Equal(items, starts.Count);
            Assert.All(starts, p => Assert.InRange(path.GetClosestPointTo(p, false).DistanceTo(p), 0.0, 1E-6));
        }

        // AutoCAD 2021: with Align items off every item still turns as the first does, by what the way the path starts has
        // turned since the array was made.
        [Theory]
        [InlineData("ROTATE", 30.0)]
        [InlineData("REVERSE", -90.0)]
        public void AlignItemsOff_TheItemsTurnWithTheStartOfThePath(string command, double degrees)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 0), P(100, 0), P(100, 100), Enter);
            string path = All<DxfPolyline>(document.ModelSpace).Single().Handle;
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "ARRAYPATH", new[] { line }, Enter, new[] { path }, "M", "D", "A", "N", "I", "5", "X");

            if (command == "ROTATE")
            {
                Run(session, "ROTATE", new[] { path }, Enter, P(0, 0), "30");
            }
            else
            {
                Run(session, "REVERSE", new[] { path }, Enter);
            }

            Run(session, "EXPLODE", new[] { All<DxfBlockReference>(document.ModelSpace).Single().Handle }, Enter);

            var items = All<DxfLine>(document.ModelSpace).Where(l => l.Handle != line).ToList();
            Assert.Equal(5, items.Count);
            Assert.All(items, l =>
                Assert.Equal(
                    degrees,
                    Math.Atan2(l.EndPoint.Y - l.StartPoint.Y, l.EndPoint.X - l.StartPoint.X) * 180.0 / Math.PI,
                    6
                )
            );
        }

        [Theory]
        [InlineData("MIRROR")]
        [InlineData("ROTATE")]
        [InlineData("ROTATE COPY")]
        [InlineData("SCALE")]
        [InlineData("SCALE COPY")]
        [InlineData("ALIGN")]
        public void APathArrayTurnedScaledOrMirroredWithItsPath_IsEditedOnThePathWhereItIs(string command)
        {
            CadDocument document = OnPath();
            CadCommandSession session = Session(document);

            if (command == "MIRROR")
            {
                Run(session, "MIRROR", Every(document), Enter, P(0, -100), P(100, -90), Enter);
            }
            else if (command == "ROTATE")
            {
                Run(session, "ROTATE", Every(document), Enter, P(300, 0), "35");
            }
            else if (command == "SCALE")
            {
                Run(session, "SCALE", Every(document), Enter, P(300, 0), "2");
            }
            else if (command == "SCALE COPY")
            {
                Run(session, "SCALE", Every(document), Enter, P(300, 0), "C", "2");
            }
            else if (command == "ALIGN")
            {
                Run(session, "ALIGN", Every(document), Enter, P(0, 0), P(50, 60), P(100, 0), P(50, 360), Enter, "Y");
            }
            else
            {
                Run(session, "ROTATE", Every(document), Enter, P(300, 0), "C", "35");
            }

            DxfBlockTableRecord model = document.ModelSpace.Block;
            StandsOnItsPath(document, model);

            Run(Session(document), "MOVE", new[] { LastPath(model).Handle }, Enter, P(0, 0), P(40, 50));
            StandsOnItsPath(document, model);

            Run(Session(document), "ARRAYEDIT", new[] { LastArray(model).Handle }, "I", "10", "4", "X");
            StandsOnItsPath(document, model, 4);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void AnArrayOnAnArcMirroredWithIt_KeepsTheEndItStartsFrom(bool fromEnd, bool copied)
        {
            var db = new DxfDatabase("AC1027");
            var item = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var path = new DxfArc(GeoPoint3.Origin, GeoVector3.ZAxis, 100, 0.0, Math.PI / 2);
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "arc.dxf");
            GeoPoint2 pick = fromEnd ? P(0, 100) : P(100, 0);
            Run(
                Session(document),
                "ARRAYPATH",
                new[] { item.Handle },
                Enter,
                pick,
                "B",
                P(0, 0),
                "I",
                "30",
                "3",
                Enter
            );
            DxfBlockTableRecord model = document.ModelSpace.Block;
            var mirror = new List<object> { "MIRROR", Every(document), Enter, P(-200, 0), P(-200, 10) };
            List<GeoPoint3> before = Starts(LastArray(model));
            Assert.Equal(3, before.Count);
            mirror.Add(copied ? (object)Enter : "Y");
            Run(Session(document), mirror.ToArray());
            List<GeoPoint3> mirrored = before.Select(p => new GeoPoint3(-400 - p.X, p.Y, 0)).ToList();
            Assert.Equal(Said(mirrored), Said(Starts(LastArray(model))));

            // The direction in the drawing is about the arc as it is now, counterclockwise again.
            DxfArc arc = model.OfType<DxfArc>().Last(a => !a.IsErased);
            string body = document.Database.ToText().Replace("\r\n", "\n");
            body = body.Substring(body.LastIndexOf("\nRowSpacing\n", StringComparison.Ordinal));
            string direction = Regex.Match(body, @"\nPathDirection\n(?:.*\n){5}(\d)\n").Groups[1].Value;

            // Bit 2, without which AutoCAD 2021 puts the items off the arc when it writes them again: the INSERT is mirrored.
            Assert.Equal(fromEnd ? "3" : "2", direction);

            Run(Session(document), "MOVE", new[] { arc.Handle }, Enter, P(0, 0), P(7, 0));

            Assert.Equal(Said(mirrored.Select(p => new GeoPoint3(p.X + 7, p.Y, 0))), Said(Starts(LastArray(model))));
        }

        [Theory]
        [InlineData("MOVE")]
        [InlineData("ROTATE")]
        [InlineData("SCALE")]
        public void APathArrayTransformedAlone_StaysAnArrayWithoutItsPath(string command)
        {
            CadDocument document = OnPath();
            string array = LastArray(document.ModelSpace.Block).Handle;
            string[] what = { array };
            List<GeoPoint3> before = Starts(LastArray(document.ModelSpace.Block));
            GeoTransform3 by;

            if (command == "MOVE")
            {
                by = GeoTransform3.Translation(new GeoVector3(0, 300, 0));
                Run(Session(document), "MOVE", what, Enter, P(0, 0), P(0, 300));
            }
            else if (command == "ROTATE")
            {
                by = GeoTransform3.RotationZ(Math.PI / 2);
                Run(Session(document), "ROTATE", what, Enter, P(0, 0), "90");
            }
            else
            {
                by = GeoTransform3.Scaling(2.0);
                Run(Session(document), "SCALE", what, Enter, P(0, 0), "2");
            }

            DxfBlockReference insert = LastArray(document.ModelSpace.Block);
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            Assert.Null(record.PathHandle);
            Assert.Equal(Said(before.Select(p => by.Transform(p))), Said(Starts(insert)));
            Assert.Equal(1.0, insert.ScaleFactors.X, 9);

            // Written again it draws the same, and the path moved leaves it.
            Run(
                Session(document),
                "MOVE",
                new[] { LastPath(document.ModelSpace.Block).Handle },
                Enter,
                P(0, 0),
                P(9, 9)
            );
            string spacing = command == "SCALE" ? "60" : "30";
            Run(Session(document), "ARRAYEDIT", new[] { insert.Handle }, "I", spacing, "8", "X");
            Assert.Equal(Said(before.Select(p => by.Transform(p))), Said(Starts(insert)));
        }

        [Fact]
        public void APathArrayScaledWithAPathAConstraintHolds_LiesOnThePathAsTheConstraintLeavesIt()
        {
            var db = new DxfDatabase("AC1027");
            var item = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(10, 50, 0));
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(200, 0, 0));
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "held.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "DCHORIZONTAL", P(0, 0), P(200, 0), P(100, -20), Enter);
            Run(session, "ARRAYPATH", new[] { item.Handle }, Enter, P(20, 0), "B", P(0, 50), "I", "30", Enter, Enter);

            Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);

            Run(session, "SCALE", Every(document), Enter, P(100, -100), "0.5");

            DxfBlockReference array = LastArray(document.ModelSpace.Block);
            DxfLine held = document.ModelSpace.Block.OfType<DxfLine>().Single(l => !l.IsErased);
            Assert.Equal(200.0, held.StartPoint.DistanceTo(held.EndPoint), 6);
            Assert.All(Starts(array), p => Assert.InRange(held.GetClosestPointTo(p, false).DistanceTo(p), 0.0, 1E-6));
            // The first item starts where the path does.
            Assert.Equal(
                0.0,
                Starts(array).Min(p => p.DistanceTo(new GeoPoint3(held.StartPoint.X, held.StartPoint.Y, 0))),
                6
            );
            CadAssocArray read = CadArrays.TryRead(document, array.Handle);
            Assert.Equal(15.0, read.Spacing, 6);
            Assert.Equal(200.0, Assert.IsType<DxfLine>(read.Path).Length, 6);
        }

        [Theory]
        [InlineData("MOVE")]
        [InlineData("COPY")]
        [InlineData("ROTATE")]
        [InlineData("MIRROR")]
        [InlineData("SCALE")]
        [InlineData("SCALE COPY")]
        [InlineData("SCALE ALONE")]
        public void AnArrayTransformed_IsUndoneToTheRecordsOfBefore_AndRedone(string command)
        {
            CadDocument document = OnPath();
            string before = document.Database.ToText();
            string[] every = Every(document);

            switch (command)
            {
                case "MOVE":
                    Run(Session(document), "MOVE", every, Enter, P(0, 0), P(70, 30));
                    break;
                case "COPY":
                    Run(Session(document), "COPY", every, Enter, P(0, 0), P(70, 30), Enter);
                    break;
                case "ROTATE":
                    Run(Session(document), "ROTATE", every, Enter, P(0, 0), "35");
                    break;
                case "MIRROR":
                    Run(Session(document), "MIRROR", every, Enter, P(0, -100), P(100, -90), "Y");
                    break;
                case "SCALE":
                    Run(Session(document), "SCALE", every, Enter, P(0, 0), "2");
                    break;
                case "SCALE COPY":
                    Run(Session(document), "SCALE", every, Enter, P(0, 0), "C", "2");
                    break;
                default:
                    Run(
                        Session(document),
                        "SCALE",
                        new[] { LastArray(document.ModelSpace.Block).Handle },
                        Enter,
                        P(0, 0),
                        "2"
                    );
                    break;
            }

            string after = document.Database.ToText();
            Assert.NotEqual(before, after);

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
        }

        [Fact]
        public void APathArrayScaledAsACopy_LeavesTheFirstWithItsOwnPathAndSpacing()
        {
            CadDocument document = OnPath();
            DxfBlockTableRecord model = document.ModelSpace.Block;
            string first = LastArray(model).Handle;
            string path = LastPath(model).Handle;
            string stood = Said(Starts(LastArray(model)));

            Run(Session(document), "SCALE", Every(document), Enter, P(0, 0), "C", "2");

            var insert = (DxfBlockReference)document.FindEntity(first);
            Assert.Equal(path, CadArrays.Find(document.Database, insert).PathHandle);
            Assert.Equal(stood, Said(Starts(insert)));
            Assert.Equal(30.0, CadArrays.TryRead(document, first).Spacing, 9);
            Assert.Equal(60.0, CadArrays.TryRead(document, LastArray(model).Handle).Spacing, 9);
        }

        [Fact]
        public void AnArrayOnACircleGivenOneScaleOfTwo_StaysAnArrayWithoutItsPath()
        {
            var db = new DxfDatabase("AC1027");
            var item = new DxfLine(new GeoPoint3(50, 0, 0), new GeoPoint3(60, 0, 0));
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 50));
            CadDocument document = CadDocument.From(db, "circle.dxf");
            Run(Session(document), "ARRAYPATH", new[] { item.Handle }, Enter, P(0, 50), "M", "D", "I", "6", Enter);
            string array = LastArray(document.ModelSpace.Block).Handle;
            GeoPoint3 first = Starts(LastArray(document.ModelSpace.Block))[0];

            Run(
                Session(document),
                "(entmod (subst '(41 . 2.0) (assoc 41 (entget (handent \""
                    + array
                    + "\"))) (entget (handent \""
                    + array
                    + "\"))))"
            );

            DxfBlockReference insert = LastArray(document.ModelSpace.Block);
            Assert.Equal(2.0, insert.ScaleFactors.X, 9);
            Assert.Equal(2.0 * first.X, Starts(insert)[0].X, 6);
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            Assert.Null(record.PathHandle);
        }

        [Fact]
        public void APathArrayPastedIntoADrawingOfOtherUnits_StaysAnArray()
        {
            CadDocument source = OnPath();
            source.Database.Insunits = DxfUnits.Millimeters;
            CadDocument target = CadDocument.From(new DxfDatabase("AC1027"), "target.dxf");
            target.Database.Insunits = DxfUnits.Inches;
            var clipboard = new CadMemoryClipboard();
            CadCommandSession from = Session(source);
            from.Clipboard = clipboard;
            Run(from, "COPYBASE", P(0, 0), Every(source), Enter);
            CadCommandSession to = Session(target);
            to.Clipboard = clipboard;
            Run(to, "PASTECLIP", P(0, 0));

            DxfBlockReference insert = LastArray(target.ModelSpace.Block);
            Assert.NotNull(CadArrays.Find(target.Database, insert));
            GeoTransform3 by = GeoTransform3.Scaling(1.0 / 25.4);
            Assert.Equal(
                Said(Starts(LastArray(source.ModelSpace.Block)).Select(p => by.Transform(p))),
                Said(Starts(insert))
            );
        }

        /// <summary>A block "HOLDER" that holds the array and its path, placed at (0, 0).</summary>
        private static CadDocument InBlock()
        {
            CadDocument document = OnPath();
            Run(Session(document), "-BLOCK", "HOLDER", P(0, 0), Every(document), Enter);
            Run(Session(document), "-INSERT", "HOLDER", P(0, 0), Enter, Enter, Enter);
            return document;
        }

        [Theory]
        [InlineData("path", true)]
        [InlineData("array", false)]
        [InlineData("both", true)]
        [InlineData("turned", true)]
        [InlineData("nothing", true)]
        public void RefEditOfABlock_SavesTheArrayOnItsPathOrWithoutOne(string moved, bool tied)
        {
            CadDocument document = InBlock();
            Run(Session(document), "-REFEDIT", P(5, 0), "O", "A");
            Assert.NotNull(document.RefEdit);
            DxfBlockTableRecord model = document.ModelSpace.Block;
            string array = LastArray(model).Handle;
            string path = LastPath(model).Handle;

            if (moved == "turned")
            {
                Run(Session(document), "ROTATE", new[] { array, path }, Enter, P(0, 0), "90");
            }
            else if (moved != "nothing")
            {
                string[] what =
                    moved == "both" ? new[] { array, path }
                    : moved == "path" ? new[] { path }
                    : new[] { array };
                Run(Session(document), "MOVE", what, Enter, P(0, 0), P(0, 40));
            }

            Run(Session(document), "REFCLOSE", "S");

            DxfBlockTableRecord holder = document.Database.BlockTable["HOLDER"];

            if (tied)
            {
                StandsOnItsPath(document, holder);
            }
            else
            {
                CadArrays.Record record = CadArrays.Find(document.Database, LastArray(holder));
                Assert.NotNull(record);
                Assert.Null(record.PathHandle);
                Assert.All(Starts(LastArray(holder)), p => Assert.True(p.Y > 39.0));
            }
        }

        [Fact]
        public void ABlockSavedUnderAnotherName_KeepsItsArrayOnItsPath()
        {
            CadDocument document = InBlock();

            Run(Session(document), "-BEDIT", "HOLDER", "BSAVEAS", "OTHER", "BCLOSE");

            StandsOnItsPath(document, document.Database.BlockTable["HOLDER"]);
            StandsOnItsPath(document, document.Database.BlockTable["OTHER"]);
        }

        [Fact]
        public void ABlockDefinedAgain_LeavesNoRecordOfTheArrayItHeld()
        {
            CadDocument document = InBlock();
            Run(Session(document), "LINE", P(0, 900), P(10, 900), Enter);
            string line = document.ModelSpace.Block.OfType<DxfLine>().Single(l => !l.IsErased).Handle;

            Run(Session(document), "-BLOCK", "HOLDER", "Y", P(0, 900), new[] { line }, Enter);

            Assert.IsType<DxfLine>(Assert.Single(document.Database.BlockTable["HOLDER"], e => !e.IsErased));
            Assert.DoesNotContain("AcDbAssocArrayActionBody\n", Objects(document));
        }

        [Fact]
        public void AReplacementGivenToATurnedPathArray_IsDrawnAsItLies()
        {
            CadDocument document = OnPath();
            DxfBlockTableRecord model = document.ModelSpace.Block;
            Run(Session(document), "ROTATE", Every(document), Enter, P(0, 0), "90");
            Run(Session(document), "LINE", P(500, 500), P(500, 520), Enter);
            string line = model.OfType<DxfLine>().Single(l => !l.IsErased).Handle;

            Run(
                Session(document),
                "ARRAYEDIT",
                new[] { LastArray(model).Handle },
                "REP",
                new[] { line },
                Enter,
                P(500, 500),
                "S",
                "X"
            );

            // The path starts upwards from (0, 0): the first item is the line as it was drawn.
            DxfBlockReference insert = LastArray(model);
            DxfBlockReference first = insert.BlockTableRecord.OfType<DxfBlockReference>().First(i => !i.IsErased);
            DxfLine drawn = Assert.Single(first.BlockTableRecord.OfType<DxfLine>(), l => !l.IsErased);
            GeoTransform3 place = insert.BlockTransform * first.BlockTransform;
            Assert.Equal("0,0", Said(new[] { place.Transform(drawn.StartPoint) }));
            Assert.Equal("0,20", Said(new[] { place.Transform(drawn.EndPoint) }));
        }

        private static string Objects(CadDocument document)
        {
            string text = document.Database.ToText().Replace("\r\n", "\n");
            return text.Substring(text.LastIndexOf("\nOBJECTS\n", StringComparison.Ordinal));
        }

        [Fact]
        public void AnArrayMadeOrCopiedInARefEdit_GoesIntoTheBlockAsAnArrayOnItsPath()
        {
            CadDocument document = InBlock();
            Run(Session(document), "-REFEDIT", P(5, 0), "O", "A");
            Run(Session(document), "LINE", P(0, 500), P(10, 500), Enter);
            Run(Session(document), "LINE", P(0, 400), P(200, 400), Enter);
            DxfLine[] lines = document.ModelSpace.Block.OfType<DxfLine>().Where(l => !l.IsErased).ToArray();
            Run(
                Session(document),
                "ARRAYPATH",
                new[] { lines[0].Handle },
                Enter,
                P(20, 400),
                "B",
                P(0, 500),
                "I",
                "50",
                Enter,
                Enter
            );
            string[] made = document
                .ModelSpace.Block.Where(e => !e.IsErased)
                .Select(e => e.Handle)
                .Reverse()
                .Take(2)
                .ToArray();
            Run(Session(document), "COPY", made, Enter, P(0, 0), P(0, 100), Enter);

            Run(Session(document), "REFCLOSE", "S");

            DxfBlockTableRecord holder = document.Database.BlockTable["HOLDER"];
            var paths = new List<string>();

            foreach (DxfBlockReference insert in holder.OfType<DxfBlockReference>().Where(i => !i.IsErased))
            {
                CadArrays.Record record = CadArrays.Find(document.Database, insert);
                Assert.NotNull(record);
                Assert.Contains(holder, e => !e.IsErased && e.Handle == record.PathHandle);
                paths.Add(record.PathHandle);
            }

            Assert.Equal(3, paths.Distinct().Count());
        }

        [Theory]
        [InlineData("BLOCK")]
        [InlineData("LAYOUT")]
        public void AnArrayTakenIntoABlockOrACopiedLayout_StaysAnArrayTiedToItsPath(string command)
        {
            CadDocument document = OnPath();
            string before = document.Database.ToText();

            if (command == "BLOCK")
            {
                Run(Session(document), "-BLOCK", "HOLDER", P(0, -50), Every(document), Enter);
                StandsOnItsPath(document, document.Database.BlockTable["HOLDER"]);
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
                return;
            }

            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document);
            session.Clipboard = clipboard;
            Run(session, "COPYBASE", P(0, 0), Every(document), Enter);
            Run(session, "CTAB", "Layout1", "PASTECLIP", P(50, 60));
            Run(session, "-LAYOUT", "C", "Layout1", "Second");
            DxfLayout second = document.Database.Layouts.Single(l => l.LayoutName == "Second");
            StandsOnItsPath(document, second.BlockTableRecord);
        }

        [Theory]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void TheDirectionOfAPathAutoCadHasTurned_IsReadFromItsFirstBit(int written, bool fromEnd)
        {
            // AutoCAD 2021 writes PathDirection 3 for 1 and 2 for 0 once the array was turned with its path.
            string text = OnPath(P(190, 45)).Database.ToText().Replace("\r\n", "\n");
            string changed = Regex.Replace(text, @"(PathDirection\n(?:.*\n){5})0\n", "${1}" + written + "\n");
            Assert.NotEqual(text, changed);
            CadDocument document = CadDocument.From(Read(changed), "turned.dxf");

            CadAssocArray array = CadArrays.TryRead(document, LastArray(document.ModelSpace.Block).Handle);

            Assert.NotNull(array);
            Assert.Equal(fromEnd, array.FromEnd);
        }

        [Fact]
        public void AnArrayOnACircleOfADrawingOfR2010_IsReadWithoutItsPath()
        {
            var db = new DxfDatabase("AC1024");
            var item = new DxfLine(new GeoPoint3(50, 0, 0), new GeoPoint3(60, 0, 0));
            var path = new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 50);
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(path);
            CadDocument source = CadDocument.From(db, "circle.dxf");
            Run(Session(source), "ARRAYPATH", new[] { item.Handle }, Enter, P(0, 50), "M", "D", "I", "6", Enter);
            Run(
                Session(source),
                "MOVE",
                new[] { LastArray(source.ModelSpace.Block).Handle },
                Enter,
                P(0, 0),
                P(0, 300)
            );

            // AutoCAD 2021 ends the arc of the profile with its end angle there, with no nought after it, and so does the app.
            string text = source.Database.ToText().Replace("\r\n", "\n");
            Assert.DoesNotMatch(@"(AcDbAssocEdgeActionParam\n(?:.*\n){6}\s*90\n\s*11\n(?:.*\n){24})\s*40\n0\n", text);
            CadDocument document = CadDocument.From(Read(text), "r2010.dxf");

            CadAssocArray array = CadArrays.TryRead(document, LastArray(document.ModelSpace.Block).Handle);

            Assert.NotNull(array);
            Assert.Equal(6, array.Items);
            Assert.Equal(100 * Math.PI, array.PathLength, 6);
        }

        private static DxfDatabase Read(string text)
        {
            string file = Path.Combine(Path.GetTempPath(), "array-path-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                File.WriteAllText(file, text);
                return DxfDatabase.Open(file);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void ABasePointGivenToAPathArrayCopiedAlone_IsReadWhereTheCopyStands()
        {
            CadDocument document = OnPath();
            DxfBlockTableRecord model = document.ModelSpace.Block;
            Run(Session(document), "COPY", new[] { LastArray(model).Handle }, Enter, P(0, 0), P(0, 300), Enter);

            // The middle of the first item put on the path: every item goes back by half of its length.
            Run(Session(document), "ARRAYEDIT", new[] { LastArray(model).Handle }, "B", P(5, 300), "X");

            Assert.Contains("-5,300", Said(Starts(LastArray(model))).Split(' '));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ThePathErased_TheArrayStaysOne_OnTheCurveItHad(bool turned)
        {
            CadDocument document = OnPath();

            if (turned)
            {
                Run(Session(document), "ROTATE", Every(document), Enter, P(0, 0), "90");
            }

            DxfBlockReference insert = LastArray(document.ModelSpace.Block);
            string items = Said(Starts(insert));
            string path = LastPath(document.ModelSpace.Block).Handle;

            Run(Session(document), "ERASE", new[] { path }, Enter);

            // AutoCAD 2021: the dependency on the path goes, the curve stays with the array, in the frame of its INSERT.
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            Assert.Null(record.PathHandle);
            Assert.Equal(items, Said(Starts(insert)));

            Run(Session(document), "ARRAYEDIT", new[] { insert.Handle }, "I", "30", "4", "X");

            List<GeoPoint3> starts = Starts(LastArray(document.ModelSpace.Block));
            Assert.Equal(4, starts.Count);
            Assert.All(starts, p => Assert.Equal(0.0, turned ? p.X : p.Y, 6));
            Assert.All(starts, p => Assert.InRange(turned ? p.Y : p.X, -1E-6, 200.0));

            Assert.True(document.Undo());
            Assert.True(document.Undo());

            StandsOnItsPath(document, document.ModelSpace.Block);
            Assert.True(document.Redo());
            Assert.Null(CadArrays.Find(document.Database, LastArray(document.ModelSpace.Block)).PathHandle);
        }

        // An array of 8 lines along an elliptic arc, or along a polyline of two arcs drawn from below (its normal -Z).
        private static CadDocument OnCurve(string kind, string version = "AC1027")
        {
            var db = new DxfDatabase(version);
            DxfCurve path;

            if (kind == "ellipse")
            {
                path = new DxfEllipse(new GeoPoint3(100, 0, 0), GeoVector3.ZAxis, new GeoVector3(80, 60, 0), 0.4, 0, 1)
                {
                    StartParam = 0.5,
                    EndParam = 4.0,
                };
            }
            else
            {
                var line = new DxfPolyline();
                line.AddVertexAt(0, new GeoPoint2(0, 0), 0.4, 0, 0);
                line.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
                line.AddVertexAt(2, new GeoPoint2(200, 50), -0.7, 0, 0);
                line.AddVertexAt(3, new GeoPoint2(200, 150), 0, 0, 0);
                line.Normal = new GeoVector3(0, 0, -1);
                line.Elevation = 12;
                path = line;
            }

            GeoPoint3 start = path.StartPoint;
            var item = new DxfLine(start, new GeoPoint3(start.X + 3, start.Y + 7, start.Z));
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "curve.dxf");
            GeoPoint2 pick = P(start.X, start.Y);
            Run(Session(document), "ARRAYPATH", new[] { item.Handle }, Enter, pick, "I", "20", "8", Enter);
            return document;
        }

        private static string PathOf(CadDocument document) =>
            CadArrays.Find(document.Database, LastArray(document.ModelSpace.Block)).PathHandle;

        private static string Ends(DxfBlockReference insert) =>
            string.Join(
                " ",
                insert
                    .BlockTableRecord.OfType<DxfBlockReference>()
                    .Where(i => !i.IsErased)
                    .Select(i =>
                    {
                        DxfLine drawn = i.BlockTableRecord.OfType<DxfLine>().Single(l => !l.IsErased);
                        GeoTransform3 placed = insert.BlockTransform * i.BlockTransform;
                        GeoPoint3 a = placed.Transform(drawn.StartPoint);
                        GeoPoint3 b = placed.Transform(drawn.EndPoint);
                        return FormattableString.Invariant(
                            $"{Math.Round(a.X, 4)},{Math.Round(a.Y, 4)},{Math.Round(a.Z, 4)}>{Math.Round(b.X, 4)},{Math.Round(b.Y, 4)}"
                        );
                    })
            );

        [Theory]
        [InlineData("ellipse")]
        [InlineData("polyline from below")]
        public void ThePathErased_AnEditThatChangesNothingLeavesTheItemsWhereTheyWere(string kind)
        {
            CadDocument document = OnCurve(kind);
            Run(Session(document), "ERASE", new[] { PathOf(document) }, Enter);
            DxfBlockReference insert = LastArray(document.ModelSpace.Block);
            string items = Ends(insert);

            Assert.True(CadArrays.Edit(document, insert.Handle, a => { }).Succeeded);

            Assert.Equal(items, Ends(LastArray(document.ModelSpace.Block)));
        }

        // AutoCAD 2021 writes an arc of a chain seen from below with the reference axis (-1, 0, 0) and the angles from it, as
        // ARRAYPATH and ERASE of the path gave: here each angle is from (1, 0, 0), half a turn less.
        [Fact]
        public void TheCurveAsAutoCadKeepsAnArcSeenFromBelow_IsReadWhereItIs()
        {
            CadDocument document = OnCurve("polyline from below");
            string path = LastPath(document.ModelSpace.Block).Handle;
            Run(Session(document), "ERASE", new[] { path }, Enter);
            string items = Ends(LastArray(document.ModelSpace.Block));

            List<string> lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n').ToList();
            int at = lines.LastIndexOf("ACDBASSOCEDGEACTIONPARAM");
            int end = lines.FindIndex(at, l => l.Trim() == "ACDBASSOCVERTEXACTIONPARAM" || l == "ENDSEC");
            int arcs = 0;

            for (int i = at; i + 1 < end; i++)
            {
                // A segment that is an arc: 90 11, its centre, its normal, its axis, its radius, its two angles.
                if (
                    lines[i].Trim() == "90"
                    && lines[i + 1].Trim() == "11"
                    && lines[i + 13].Trim().StartsWith("-1", StringComparison.Ordinal)
                )
                {
                    lines[i + 15] = "-1.0";

                    foreach (int angle in new[] { i + 23, i + 25 })
                    {
                        double value = double.Parse(lines[angle], CultureInfo.InvariantCulture) + Math.PI;
                        lines[angle] = value.ToString("R", CultureInfo.InvariantCulture);
                    }

                    arcs++;
                }
            }

            Assert.Equal(1, arcs);
            byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\r\n", lines));
            CadDocument read = CadDocument.From(DxfDatabase.Open(new MemoryStream(bytes)), "read.dxf");
            DxfBlockReference insert = LastArray(read.ModelSpace.Block);

            Assert.True(CadArrays.Edit(read, insert.Handle, a => { }).Succeeded);

            Assert.Equal(items, Ends(LastArray(read.ModelSpace.Block)));
        }

        // AutoCAD 2021 writes no nought after the last angle of an arc, or the last parameter of an ellipse, in a drawing of
        // R2010, and reads no drawing of R2010 that has one there ("Premature end of object").
        [Theory]
        [InlineData("AC1024", "ellipse", 4)]
        [InlineData("AC1032", "ellipse", 5)]
        [InlineData("AC1024", "polyline from below", 6)]
        [InlineData("AC1032", "polyline from below", 8)]
        public void TheCurveOfAnArray_EndsAsAutoCadEndsItInThatRelease(string version, string kind, int numbers)
        {
            CadDocument document = OnCurve(kind, version);

            List<string> lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n').ToList();
            int at = lines.LastIndexOf("ACDBASSOCEDGEACTIONPARAM");
            int found = 0;

            // Code and value by turns, to the 0 of the next record.
            for (int i = at + 1; lines[i].Trim() != "0"; i += 2)
            {
                found += lines[i].Trim() == "40" ? 1 : 0;
            }

            Assert.Equal(numbers, found);
        }

        // The app wrote that nought into drawings of R2010 until the arrays were written without it; AutoCAD 2021 discards such a
        // drawing, so it is taken out when the drawing is saved.
        [Theory]
        [InlineData("ellipse", 4)]
        [InlineData("polyline from below", 6)]
        public void ACurveWithTheNoughtOfR2013InADrawingOfR2010_IsSavedWithoutIt(string kind, int numbers)
        {
            CadDocument document = OnCurve(kind, "AC1024");
            List<string> lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n').ToList();
            int at = lines.LastIndexOf("ACDBASSOCEDGEACTIONPARAM");

            // The nought after the last of the reals: of the ellipse's four, or of each arc's three in the chain.
            int reals = 0;

            for (int i = at + 1; lines[i].Trim() != "0"; i += 2)
            {
                if (lines[i].Trim() == "40" && ++reals % (kind == "ellipse" ? 4 : 3) == 0)
                {
                    lines.InsertRange(i + 2, new[] { " 40", "0.0" });
                    i += 2;
                }
            }

            byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\r\n", lines));
            CadDocument read = CadDocument.Open(new MemoryStream(bytes), "old.dxf");

            string path = Path.Combine(Path.GetTempPath(), "nought-" + Guid.NewGuid().ToString("N") + ".dxf");
            read.SaveAs(path, "AC1024", null);
            List<string> saved = File.ReadAllLines(path).ToList();
            File.Delete(path);
            int found = 0;

            for (int i = saved.LastIndexOf("ACDBASSOCEDGEACTIONPARAM") + 1; saved[i].Trim() != "0"; i += 2)
            {
                found += saved[i].Trim() == "40" ? 1 : 0;
            }

            Assert.Equal(numbers, found);
        }

        [Fact]
        public void APathOfTwoArraysErased_BothStay_AndOopsBringsTheLineBackUntied()
        {
            CadDocument document = OnPath();
            string path = LastPath(document.ModelSpace.Block).Handle;
            Run(Session(document), "LINE", P(0, 0), P(0, 10), Enter);
            string item = document.ModelSpace.Block.OfType<DxfLine>().Last(e => !e.IsErased).Handle;
            Run(Session(document), "ARRAYPATH", new[] { item }, Enter, P(162.6099, 31.305), "I", "50", Enter, Enter);
            List<DxfBlockReference> arrays = document
                .ModelSpace.Block.OfType<DxfBlockReference>()
                .Where(e => !e.IsErased)
                .ToList();
            Assert.Equal(2, arrays.Count);
            Assert.All(arrays, e => Assert.Equal(path, CadArrays.Find(document.Database, e).PathHandle));

            Run(Session(document), "ERASE", new[] { path }, Enter);
            Run(Session(document), "OOPS");

            Assert.False(document.FindEntity(path).IsErased);
            Assert.All(arrays, e => Assert.Null(CadArrays.Find(document.Database, e).PathHandle));
        }

        [Fact]
        public void TheArrayErasedWithItsPath_LeavesNoActionBehind()
        {
            CadDocument document = OnPath();

            Run(Session(document), "ERASE", Every(document), Enter);

            Assert.DoesNotContain(
                "ACDBASSOCARRAYACTIONBODY\n",
                document
                    .Database.ToText()
                    .Replace("\r", string.Empty)
                    .Split(new[] { "\nOBJECTS\n" }, StringSplitOptions.None)[1]
            );
        }
    }
}
