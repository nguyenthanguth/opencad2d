using System;
using System.Globalization;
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
    /// <c>entget</c> and <c>entmod</c> of a table in a drawing of R2000 or R2004, whose file holds each cell as 171 to 178, 145 and its
    /// text. AutoCAD 2021's lists are of the form of R2007 and later, each cell with its value from 301 CELL_VALUE to 304 ACVALUE_END
    /// (console, a table of 4 rows and 3 columns: 251 groups for ours, which had 163).
    /// </summary>
    public sealed class LispOldTableListTests : IDisposable
    {
        private readonly string _folder = Directory
            .CreateDirectory(Path.Combine(Path.GetTempPath(), "oc2d-oldtable-" + Guid.NewGuid().ToString("N")))
            .FullName;

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private const string Get = "(setq e (ssname (ssget \"_X\" '((0 . \"ACAD_TABLE\"))) 0) el (entget e))";

        private CadCommandSession Start(string version, Action<CadDocument, DxfTable> fill = null)
        {
            CadDocument made = Blank();
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 10, 40);
            made.Database.ModelSpace.AppendEntity(table);
            table.SetTextString(1, 0, "abc");
            fill?.Invoke(made, table);
            string path = Path.Combine(_folder, version + ".dxf");
            made.Database.Save(path, version);
            CadCommandSession session = Session(CadDocument.From(DxfDatabase.Open(path), path));
            session.Tolerance = Tolerance.Default;
            session.Feed(Get);
            return session;
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return session.History[before + 1].Trim();
        }

        private static string Count(CadCommandSession session, string code, string value) =>
            Value(session, "(length (vl-remove-if-not '(lambda (p) (equal p '(" + code + " . " + value + "))) el))");

        private static DxfTable Table(CadCommandSession session) => All<DxfTable>(session.Document.ModelSpace).Single();

        // The lines the drawing saved holds of the table.
        private string[] Stored(CadCommandSession session)
        {
            string path = Path.Combine(_folder, "saved.dxf");
            session.Document.Database.Save(path);
            string[] lines = File.ReadAllLines(path);
            int from = Array.IndexOf(lines, "ACAD_TABLE", Array.IndexOf(lines, "ENTITIES"));
            // A number written "     0" or "0", "1" or "1.0", is the same number.
            return lines
                .Skip(from)
                .TakeWhile((l, i) => !(i % 2 == 1 && l.Trim() == "0"))
                .Select(l =>
                    double.TryParse(l, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                        ? v.ToString(CultureInfo.InvariantCulture)
                        : l
                )
                .ToArray();
        }

        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1018")]
        [InlineData("AC1032")]
        public void EntgetOfATable_HasTheValueOfEveryCell(string version)
        {
            CadCommandSession session = Start(version);

            Assert.Equal("6", Count(session, "301", "\"CELL_VALUE\""));
            Assert.Equal("6", Count(session, "304", "\"ACVALUE_END\""));
            Assert.Equal("1", Count(session, "302", "\"abc\""));
            Assert.Equal("nil", Value(session, "(assoc 177 el)"));
        }

        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1018")]
        public void EntmodOfTheWholeList_WritesTheTextInTheFormOfTheDrawing(string version)
        {
            CadCommandSession session = Start(version);
            string[] before = Stored(session);

            Assert.NotEqual("nil", Value(session, "(if (entmod el) T)"));
            Assert.Equal(before, Stored(session));

            session.Feed(
                "(entmod (mapcar '(lambda (p) (if (and (member (car p) '(1 302)) (equal (cdr p) \"abc\")) (cons (car p) \"xyz\") p)) el))"
            );

            Assert.Equal("xyz", Table(session).GetTextString(1, 0, 0));
            Assert.DoesNotContain("301", Stored(session).Where((l, i) => i % 2 == 1).Select(l => l.Trim()));
            session.Feed(Get);
            Assert.Equal("1", Count(session, "302", "\"xyz\""));

            Run(session, "U");
            Assert.Equal("abc", Table(session).GetTextString(1, 0, 0));
        }

        // A block and a field are held beside the table, in its extension dictionary and the objects it names: the list given back
        // as it was, or with another cell's words, keeps them.
        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1018")]
        public void EntmodOfATableWithAFieldAndABlock_KeepsThem(string version)
        {
            CadCommandSession session = Start(version, (document, table) =>
            {
                var block = new DxfBlockTableRecord { Name = "sym" };
                document.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)));
                table.SetBlockTableRecord(2, 0, block, true);
                table.SetFieldCode(2, 1, 0, "%<\\AcVar Filename>%");
            });
            string[] before = Stored(session);
            string field = Table(session).GetFieldCode(2, 1, 0);

            Assert.NotEqual("nil", Value(session, "(if (entmod el) T)"));

            Assert.Equal(before, Stored(session));
            Assert.Equal(field, Table(session).GetFieldCode(2, 1, 0));

            session.Feed(
                "(entmod (mapcar '(lambda (p) (if (and (member (car p) '(1 302)) (equal (cdr p) \"abc\")) (cons (car p) \"xyz\") p)) el))"
            );

            Assert.Equal("xyz", Table(session).GetTextString(1, 0, 0));
            Assert.Equal(field, Table(session).GetFieldCode(2, 1, 0));
            Assert.Contains(Stored(session), l => l == "{ACAD_XDICTIONARY");
        }
    }
}
