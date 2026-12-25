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
    /// A table copied, exploded or taken out of a block by NCOPY has a picture of its own that stands where the table
    /// does, at once, after later edits and after the file is read again.
    /// </summary>
    public sealed class Wx2TablePictureTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "Wx2Table-" + Guid.NewGuid().ToString("N"));

        private string _attached;

        public Wx2TablePictureTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private CadDocument Empty()
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            CadTemplate.CreateMetric().Save(path);
            return CadDocument.Open(path);
        }

        // A drawing holding one table of words, attached as an external reference.
        private CadCommandSession Attached(double x, double y, double turn)
        {
            CadCommandSession source = Session(Empty());
            Run(source, "-TABLE", "2", "3", P(0, 0));
            Fill(source);
            string path = Path.Combine(_folder, "R" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".dxf");
            source.Document.Database.Save(path);
            _attached = path;
            CadCommandSession session = Session(Empty());
            Run(session, "-XREF", "A", path, P(1000, 1000), Text(x), Text(y), Text(turn));
            return session;
        }

        private static void Fill(CadCommandSession session)
        {
            string table = Tables(session)[0].Handle;
            Assert.True(CadTableEditor.SetText(session.Document, table, 0, 0, "Title").Succeeded);
            Assert.True(CadTableEditor.SetText(session.Document, table, 2, 0, "word").Succeeded);
        }

        // The title and a data cell are written at the style's 6 and 4.5 times the scale, in the cells and in the picture.
        private static void Words(DxfTable table, double scale)
        {
            Assert.Equal(6 * scale, table.TextHeight(0, 0) ?? 6, 6);
            Assert.Equal(4.5 * scale, table.TextHeight(2, 0) ?? 4.5, 6);
            List<double> drawn = table.BlockTableRecord.OfType<DxfMText>().Select(t => t.TextHeight).ToList();
            Assert.Equal(new[] { 4.5 * scale, 6 * scale }, drawn.OrderBy(h => h).Select(h => Math.Round(h, 6)));
        }

        // A block T of one table of three rows and two columns at its origin.
        private CadCommandSession InBlock()
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(0, 0));
            Fill(session);
            Run(session, "-BLOCK", "T", P(0, 0), "ALL", Enter);
            return session;
        }

        private static DxfTable[] Tables(CadCommandSession session) =>
            session.Document.Database.ModelSpace.OfType<DxfTable>().ToArray();

        private static double Width(DxfTable table) =>
            Enumerable.Range(0, table.NumColumns).Sum(c => table.ColumnWidth(c));

        private static double Height(DxfTable table) => Enumerable.Range(0, table.NumRows).Sum(r => table.RowHeight(r));

        private static double[] Box(IEnumerable<GeoPoint3> points)
        {
            List<GeoPoint3> all = points.ToList();
            return new[] { all.Min(p => p.X), all.Min(p => p.Y), all.Max(p => p.X), all.Max(p => p.Y) };
        }

        // The lines of the table's block, placed at its point, fill the box of its cells, and no other table names it.
        private static void Drawn(DxfDatabase database)
        {
            List<DxfTable> tables = database.ModelSpace.OfType<DxfTable>().ToList();
            Assert.NotEmpty(tables);
            Assert.Equal(tables.Count, tables.Select(t => t.BlockTableRecord.Name).Distinct().Count());

            foreach (DxfTable table in tables)
            {
                double[] cells = Box(
                    from r in Enumerable.Range(0, table.NumRows)
                    from c in Enumerable.Range(0, table.NumColumns)
                    from p in table.GetCellExtents(r, c, false)
                    select p
                );
                double[] lines = Box(
                    table
                        .BlockTableRecord.OfType<DxfLine>()
                        .SelectMany(l => new[] { l.StartPoint, l.EndPoint })
                        .Select(p => p + table.Position.ToVector())
                );

                for (int i = 0; i < 4; i++)
                {
                    Assert.Equal(cells[i], lines[i], 6);
                }
            }
        }

        private void DrawnAfterReading(CadCommandSession session)
        {
            foreach (string kind in new[] { ".dxf", ".dwg" })
            {
                string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + kind);
                CadDrawingFile.Save(session.Document.Database, path);
                Drawn(CadDrawingFile.Open(path));
            }
        }

        [Theory]
        [InlineData("ROTATE")]
        [InlineData("SCALE")]
        public void TheCopyOfATable_IsTurnedAlone(string command)
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(0, 0));
            Run(session, "COPY", "ALL", Enter, P(0, 0), P(0, 1000), Enter);
            Assert.Equal(2, Tables(session).Length);

            string copy = Tables(session)[1].Handle;
            Run(session, command, "(handent \"" + copy + "\")", Enter, P(0, 1000), command == "ROTATE" ? "90" : "2");

            Drawn(session.Document.Database);
            DrawnAfterReading(session);
        }

        [Fact]
        public void TheCopyOfATable_IsUndoneAndRedoneWithItsPicture()
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(0, 0));
            Run(session, "COPY", "ALL", Enter, P(0, 0), P(0, 1000), Enter);

            Run(session, "U");
            Assert.Single(Tables(session));
            Drawn(session.Document.Database);
            Run(session, "REDO");

            Assert.Equal(2, Tables(session).Length);
            Drawn(session.Document.Database);
            DrawnAfterReading(session);
        }

        // The items of an associative array stand in a block of its own.
        [Fact]
        public void TheAssociativePolarArrayOfATable_ExplodesIntoTablesDrawnWhereTheyStand()
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(500, 0));
            Run(session, "ARRAYPOLAR", "ALL", Enter, P(0, 0), Enter);
            Assert.Single(session.Document.Database.ModelSpace.OfType<DxfBlockReference>());

            // Once into the items, once more where each item is a block of its own.
            Run(session, "EXPLODE", "ALL", Enter);

            if (Tables(session).Length == 0)
            {
                Run(session, "EXPLODE", "ALL", Enter);
            }

            Assert.Equal(6, Tables(session).Length);
            Drawn(session.Document.Database);
        }

        [Theory]
        [InlineData(500, 0, 500, 10)]
        [InlineData(0, 500, 10, 500)]
        public void TheMirrorImageOfATable_HasItsOwnPicture(double x1, double y1, double x2, double y2)
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(0, 0));

            Run(session, "MIRROR", "ALL", Enter, P(x1, y1), P(x2, y2), "N");

            Assert.Equal(2, Tables(session).Length);
            Drawn(session.Document.Database);
        }

        [Fact]
        public void ThePolarArrayOfATable_HasItsPicturesTurned()
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(500, 0));

            Run(session, "-ARRAY", "ALL", Enter, "P", P(0, 0), "4", "360", "Y");

            Assert.Equal(4, Tables(session).Length);
            Drawn(session.Document.Database);
        }

        [Theory]
        [InlineData("1", "1", "30")]
        [InlineData("2", "2", "0")]
        [InlineData("2", "2", "30")]
        public void TheTableOfAnExplodedInsert_IsDrawnWhereItStands(string x, string y, string turn)
        {
            CadCommandSession session = InBlock();
            Run(session, "-INSERT", "T", P(100, 100), x, y, turn);

            Run(session, "EXPLODE", "L", Enter);

            DxfTable exploded = Assert.Single(Tables(session));
            Words(exploded, double.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
            Drawn(session.Document.Database);
            DrawnAfterReading(session);
        }

        [Theory]
        [InlineData("COPY")]
        [InlineData("SCALE")]
        public void ATableScaledAlike_HasItsWordsScaled(string command)
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(0, 0));
            Fill(session);

            if (command == "COPY")
            {
                Run(session, "SCALE", "ALL", Enter, P(0, 0), "C", "2");
                Words(Tables(session)[0], 1);
                Words(Tables(session)[1], 2);
            }
            else
            {
                Run(session, "SCALE", "ALL", Enter, P(0, 0), "2");
                Words(Tables(session)[0], 2);
            }

            Drawn(session.Document.Database);
            DrawnAfterReading(session);
        }

        // Where the insert puts a point of its block.
        private static GeoPoint3 Placed(DxfBlockReference insert, double x, double y) =>
            insert.BlockTransform.Transform(new GeoPoint3(x, y, 0));

        [Theory]
        [InlineData(1, 1, 0)]
        [InlineData(1, 1, 30)]
        [InlineData(1, 1, 90)]
        [InlineData(2, 2, 0)]
        [InlineData(2, 2, 30)]
        [InlineData(2, 2, 90)]
        [InlineData(1, -1, 0)]
        [InlineData(-1, 1, 30)]
        [InlineData(2, 1, 0)]
        [InlineData(2, 1, 30)]
        [InlineData(1, 3, 90)]
        public void NCopy_TakesATableOutOfAnyInsert(double x, double y, double turn) =>
            TakesATableOut(x, y, turn, false);

        [Theory]
        [InlineData(1, 1, 30)]
        [InlineData(2, 2, 0)]
        [InlineData(2, 2, 30)]
        [InlineData(2, 2, 90)]
        [InlineData(1, -1, 0)]
        [InlineData(2, 1, 0)]
        [InlineData(2, 1, 30)]
        [InlineData(1, 3, 90)]
        public void NCopy_TakesATableOutOfAnyExternalReference(double x, double y, double turn) =>
            TakesATableOut(x, y, turn, true);

        private void TakesATableOut(double x, double y, double turn, bool outside)
        {
            CadCommandSession session = outside ? Attached(x, y, turn) : InBlock();

            if (!outside)
            {
                Run(session, "-INSERT", "T", P(1000, 1000), Text(x), Text(y), Text(turn));
            }

            DxfBlockReference insert = session.Document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            // The geometry of a reference stands in the drawing it was read from.
            DxfTable held = outside
                ? CadDrawingFile.Open(_attached).ModelSpace.OfType<DxfTable>().Single()
                : insert.BlockTableRecord.OfType<DxfTable>().Single();
            double width = Width(held);
            double height = Height(held);
            GeoPoint3 at = Placed(insert, 0, -height / 2);

            Run(session, "NCOPY", new GeoPoint2(at.X, at.Y), Enter, P(0, 0), P(0, 0));

            DxfTable copy = Assert.Single(Tables(session));
            Assert.Equal(width * Math.Abs(x), Width(copy), 6);
            Assert.Equal(height * Math.Abs(y), Height(copy), 6);
            // As AutoCAD 2021: at the image of the table's point, along the image of its direction, never mirrored.
            GeoPoint3 origin = Placed(insert, 0, 0);
            GeoVector3 along = Placed(insert, 1, 0) - origin;
            along = along.Divide(along.Length);
            GeoVector3 down = GeoVector3.ZAxis.CrossProduct(along).Multiply(-height * Math.Abs(y));
            GeoVector3 across = along.Multiply(width * Math.Abs(x));
            double[] expected = Box(new[] { origin, origin + across, origin + down, origin + across + down });
            double[] cells = Box(
                from r in Enumerable.Range(0, copy.NumRows)
                from c in Enumerable.Range(0, copy.NumColumns)
                from p in copy.GetCellExtents(r, c, false)
                select p
            );

            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(expected[i], cells[i], 6);
            }

            // As AutoCAD 2021: the words are scaled as the rows are, down the table (scales 1 and 3 give a title of 6 one of 18).
            Words(copy, Math.Abs(y));
            Drawn(session.Document.Database);
            DrawnAfterReading(session);
            Run(session, "ERASE", "(handent \"" + insert.Handle + "\")", Enter);
            Run(session, "ROTATE", "ALL", Enter, P(0, 0), "45");
            Drawn(session.Document.Database);
            Run(session, "MIRROR", "ALL", Enter, P(0, 0), P(10, 3), "Y");
            Drawn(session.Document.Database);
            Run(session, "SCALE", "ALL", Enter, P(0, 0), "0.5");
            Drawn(session.Document.Database);
        }

        // As AutoCAD 2021: the margins stay as they are, so a row of a table made small no longer holds its line and is raised.
        [Fact]
        public void NCopy_OfATableMadeSmall_RaisesTheRowsItsWordsNeed()
        {
            CadCommandSession session = InBlock();
            session.Document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            Run(session, "-INSERT", "T", P(1000, 1000), "0.2", "0.2", "0");
            DxfBlockReference insert = session.Document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfTable held = insert.BlockTableRecord.OfType<DxfTable>().Single();
            GeoPoint3 at = Placed(insert, 0, -Height(held) / 2);

            Run(session, "NCOPY", new GeoPoint2(at.X, at.Y), Enter, P(0, 0), P(0, 0));

            DxfTable copy = Assert.Single(Tables(session));
            // The title's line of 6 at a fifth, four thirds of its height, and the margins of 1.5 above and below.
            Assert.Equal(6 * 0.2 * 4 / 3 + 3, copy.RowHeight(0), 6);
            Assert.Equal(1.5, copy.VerticalCellMargin, 9);
            Drawn(session.Document.Database);
        }

        // As AutoCAD 2021: a table out of a sheared insert is copied square, along the image of its direction, its columns as
        // long as that image makes them and its rows as long as the image of the way across them.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NCopy_TakesATableOutOfAShearedInsertSquare(bool filled)
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(0, 0));

            if (filled)
            {
                Fill(session);
            }

            Run(session, "-BLOCK", "T", P(0, 0), "ALL", Enter);
            Run(session, "-INSERT", "T", P(100, 0), "1", "1", "30");
            Run(session, "-BLOCK", "O", P(0, 0), "ALL", Enter);
            Run(session, "-INSERT", "O", P(1000, 1000), "2", "1", "0");
            DxfBlockReference outer = session.Document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfBlockReference inner = outer.BlockTableRecord.OfType<DxfBlockReference>().Single();
            DxfTable held = session.Document.Database.BlockTable["T"].OfType<DxfTable>().Single();
            GeoPoint3 at = outer.BlockTransform.Transform(Placed(inner, 0, -Height(held) / 2));

            Run(session, "NCOPY", new GeoPoint2(at.X, at.Y), Enter, P(0, 0), P(0, 0));

            DxfTable copy = Assert.Single(Tables(session));
            // (cos 30, sin 30) scaled by 2 and 1, and (-sin 30, cos 30) so scaled.
            Assert.Equal(Width(held) * Math.Sqrt(13) / 2, Width(copy), 6);
            Assert.Equal(Height(held) * Math.Sqrt(7) / 2, Height(copy), 6);
            Assert.Equal(Math.Sqrt(12.0 / 13), copy.Direction.X, 6);
            Assert.Equal(Math.Sqrt(1.0 / 13), copy.Direction.Y, 6);
            Drawn(session.Document.Database);
        }

        [Fact]
        public void NCopy_TakesATableOutOfAnInsertInsideAnInsert()
        {
            CadCommandSession session = InBlock();
            Run(session, "-INSERT", "T", P(100, 0), "1", "1", "30");
            Run(session, "-BLOCK", "O", P(0, 0), "ALL", Enter);
            Run(session, "-INSERT", "O", P(1000, 1000), "2", "2", "15");
            DxfBlockReference outer = session.Document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfBlockReference inner = outer.BlockTableRecord.OfType<DxfBlockReference>().Single();
            DxfTable held = session.Document.Database.BlockTable["T"].OfType<DxfTable>().Single();
            GeoPoint3 at = outer.BlockTransform.Transform(Placed(inner, 0, -Height(held) / 2));

            Run(session, "NCOPY", new GeoPoint2(at.X, at.Y), Enter, P(0, 0), P(0, 0));

            DxfTable copy = Assert.Single(Tables(session));
            Assert.Equal(Width(held) * 2, Width(copy), 6);
            Drawn(session.Document.Database);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NCopy_TakesATableOutOfAScaledInsertInsideAnother(bool outside)
        {
            CadCommandSession session = InBlock();
            Run(session, "-INSERT", "T", P(100, 0), "1", "1", "30");
            Run(session, "-BLOCK", "O", P(0, 0), "ALL", Enter);
            DxfDatabase held = session.Document.Database;

            if (outside)
            {
                Run(session, "-INSERT", "O", P(0, 0), "1", "1", "0");
                string path = Path.Combine(_folder, "Nest.dxf");
                held.Save(path);
                session = Session(Empty());
                Run(session, "-XREF", "A", path, P(1000, 1000), "2", "2", "15");
                held = CadDrawingFile.Open(path);
            }
            else
            {
                Run(session, "-INSERT", "O", P(1000, 1000), "2", "2", "15");
            }

            DxfBlockReference outer = session.Document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfBlockReference inner = held.BlockTable["O"].OfType<DxfBlockReference>().Single();
            DxfTable table = held.BlockTable["T"].OfType<DxfTable>().Single();
            GeoPoint3 at = outer.BlockTransform.Transform(Placed(inner, 0, -Height(table) / 2));

            Run(session, "NCOPY", new GeoPoint2(at.X, at.Y), Enter, P(0, 0), P(0, 0));

            DxfTable copy = Assert.Single(Tables(session));
            Assert.Equal(Width(table) * 2, Width(copy), 6);
            Words(copy, 2);
            Drawn(session.Document.Database);
            DrawnAfterReading(session);
        }

        // Two tables naming one picture another program drew: a circle in it is what only a copy of its entities keeps.
        private CadCommandSession SharingAForeignPicture()
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(0, 0));
            DxfTable first = Tables(session)[0];
            first.BlockTableRecord.AppendEntity(new DxfCircle(new GeoPoint3(5, -5, 0), GeoVector3.ZAxis, 3));
            var second = (DxfTable)first.Clone();
            session.Document.Database.ModelSpace.AppendEntity(second);
            second.TransformBy(GeoTransform3.Translation(new GeoVector3(0, 600, 0)));
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            session.Document.Database.Save(path);
            session = Session(CadDocument.Open(path));
            Assert.Single(Tables(session).Select(t => t.BlockTableRecord.Name).Distinct());
            return session;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoTablesSharingAPicture_KeepItOnTheirCopies(bool clipboard)
        {
            CadCommandSession session = SharingAForeignPicture();

            if (clipboard)
            {
                Run(session, "COPYCLIP", "ALL", Enter);
                Run(session, "PASTECLIP", P(900, 0));
            }
            else
            {
                Run(session, "COPY", "ALL", Enter, P(0, 0), P(900, 0), Enter);
            }

            DxfTable[] tables = Tables(session);
            Assert.Equal(4, tables.Length);
            Assert.All(tables, t => Assert.Single(t.BlockTableRecord.OfType<DxfCircle>()));
            Assert.Equal(3, tables.Select(t => t.BlockTableRecord.Name).Distinct().Count());
        }

        [Fact]
        public void TwoTablesSharingAPicture_PastedIntoAnotherDrawing_EachGetACopyOfIt()
        {
            CadCommandSession source = SharingAForeignPicture();
            var clipboard = new CadMemoryClipboard();
            source.Clipboard = clipboard;
            Run(source, "COPYCLIP", "ALL", Enter);
            CadCommandSession session = Session(Empty());
            session.Clipboard = clipboard;

            Run(session, "PASTECLIP", P(900, 0));

            DxfTable[] tables = Tables(session);
            Assert.Equal(2, tables.Length);
            Assert.All(tables, t => Assert.Single(t.BlockTableRecord.OfType<DxfCircle>()));
            Assert.Equal(2, tables.Select(t => t.BlockTableRecord.Name).Distinct().Count());
        }

        // As another program can write a table: of no rows and no columns, of no direction, or a cell short.
        [Theory]
        [InlineData("empty")]
        [InlineData("direction")]
        [InlineData("short")]
        public void ATableThatCannotBeDrawn_IsCopiedAllTheSame(string damage)
        {
            CadCommandSession made = Session(Empty());
            Run(made, "-TABLE", "2", "3", P(0, 0));
            string[] lines = made.Document.Database.ToText().Replace("\r", "").Split('\n');
            int table = Array.FindIndex(lines, l => l == "AcDbTable");
            int Next(string code) => Array.FindIndex(lines, table, l => l.Trim() == code);

            if (damage == "empty")
            {
                lines[Next("91") + 1] = "0";
                lines[Next("92") + 1] = "0";
            }
            else if (damage == "direction")
            {
                lines[Next("11") + 1] = "0.0";
                lines[Next("21") + 1] = "0.0";
                lines[Next("31") + 1] = "0.0";
            }
            else
            {
                int last = Array.FindLastIndex(lines, l => l.Trim() == "171");
                int end = Array.FindIndex(lines, last, l => l == "  0");
                lines = lines.Take(last).Concat(lines.Skip(end)).ToArray();
            }

            CadCommandSession session = Session(
                CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "odd.dxf")
            );

            Run(session, "COPY", "ALL", Enter, P(0, 0), P(0, 500), Enter);

            Assert.Equal(2, Tables(session).Length);
        }

        // The lines of a table's picture where they stand, their ends in one order.
        private static List<double[]> Placed(DxfTable table)
        {
            return table
                .BlockTableRecord.OfType<DxfLine>()
                .Select(l =>
                    new[] { l.StartPoint, l.EndPoint }
                        .Select(p => p + (table.Position - table.BlockTableRecord.Origin))
                        .OrderBy(p => Math.Round(p.X, 6))
                        .ThenBy(p => Math.Round(p.Y, 6))
                        .ToArray()
                )
                .Select(e => new[] { e[0].X, e[0].Y, e[1].X, e[1].Y })
                .ToList();
        }

        private static List<string> Rounded(IEnumerable<double[]> lines) =>
            lines
                .Select(l => string.Join(" ", l.Select(v => (Math.Round(v, 4) + 0.0).ToString("F4"))))
                .OrderBy(l => l, StringComparer.Ordinal)
                .ToList();

        // The lines of the copy are those of the table as it was, each put where the placement puts it.
        private static void Carried(List<double[]> before, DxfTable copy, GeoTransform3 by)
        {
            IEnumerable<double[]> expected = before.Select(l =>
            {
                GeoPoint3 a = by.Transform(new GeoPoint3(l[0], l[1], 0));
                GeoPoint3 b = by.Transform(new GeoPoint3(l[2], l[3], 0));
                bool first =
                    Math.Round(a.X, 6) < Math.Round(b.X, 6) || (Math.Round(a.X, 6) == Math.Round(b.X, 6) && a.Y <= b.Y);
                (GeoPoint3 from, GeoPoint3 to) = first ? (a, b) : (b, a);
                return new[] { from.X, from.Y, to.X, to.Y };
            });
            Assert.Equal(Rounded(expected), Rounded(Placed(copy)));
        }

        // A table with a line in its picture that the library would not draw, as AutoCAD draws borders it does not, and a
        // picture with a base point of its own, as another program may write one.
        private CadCommandSession WithALineOfItsOwn()
        {
            CadCommandSession session = Session(Empty());
            Run(session, "-TABLE", "2", "3", P(100, 50));
            DxfBlockTableRecord picture = Tables(session)[0].BlockTableRecord;
            picture.AppendEntity(new DxfLine(new GeoPoint3(1, -2, 0), new GeoPoint3(7, -13, 0)));
            picture.Origin = new GeoPoint3(5, 7, 0);
            return session;
        }

        private static readonly GeoPoint3 Origin3 = new GeoPoint3(0, 0, 0);

        private static GeoTransform3 Turned(double degrees) =>
            GeoTransform3.RotationAxis(Origin3, new GeoVector3(0, 0, 1), degrees * Math.PI / 180);

        [Theory]
        [InlineData("move")]
        [InlineData("rotate")]
        [InlineData("scale")]
        [InlineData("polar")]
        [InlineData("turned insert")]
        [InlineData("scaled insert")]
        public void ACopyOfATable_HasTheLinesOfItsPicture(string how)
        {
            CadCommandSession session = WithALineOfItsOwn();
            List<double[]> before = Placed(Tables(session)[0]);
            GeoTransform3[] places;

            switch (how)
            {
                case "move":
                    Run(session, "COPY", "ALL", Enter, P(0, 0), P(500, 20), Enter);
                    places = new[] { GeoTransform3.Translation(new GeoVector3(500, 20, 0)) };
                    break;
                case "rotate":
                    Run(session, "ROTATE", "ALL", Enter, P(0, 0), "C", "90");
                    places = new[] { Turned(90) };
                    break;
                case "scale":
                    Run(session, "SCALE", "ALL", Enter, P(0, 0), "C", "2");
                    places = new[] { GeoTransform3.Scaling(Origin3, 2) };
                    break;
                case "polar":
                    Run(session, "-ARRAY", "ALL", Enter, "P", P(0, 0), "3", "360", "Y");
                    places = new[] { Turned(120), Turned(240) };
                    break;
                default:
                    double scale = how == "turned insert" ? 1 : 2;
                    Run(session, "-BLOCK", "T", P(0, 0), "ALL", Enter);
                    Run(session, "-INSERT", "T", P(1000, 1000), Text(scale), Text(scale), "90");
                    places = new[]
                    {
                        session.Document.Database.ModelSpace.OfType<DxfBlockReference>().Single().BlockTransform,
                    };
                    Run(session, "EXPLODE", "L", Enter);
                    break;
            }

            DxfTable[] copies = Tables(session)
                .Skip(how.EndsWith("insert", StringComparison.Ordinal) ? 0 : 1)
                .ToArray();
            Assert.Equal(places.Length, copies.Length);

            foreach (GeoTransform3 by in places)
            {
                Assert.Contains(copies, copy =>
                {
                    Exception failed = Record.Exception(() => Carried(before, copy, by));
                    return failed == null;
                });
            }

            foreach (string kind in new[] { ".dxf", ".dwg" })
            {
                string path = Path.Combine(_folder, "lines" + kind);
                CadDrawingFile.Save(session.Document.Database, path);
                Assert.Equal(
                    Tables(session).Select(t => Placed(t).Count),
                    CadDrawingFile.Open(path).ModelSpace.OfType<DxfTable>().Select(t => Placed(t).Count)
                );
            }
        }

        private static string Text(double value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
