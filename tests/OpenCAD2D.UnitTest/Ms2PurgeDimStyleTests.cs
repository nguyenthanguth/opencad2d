using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What -PURGE Dimstyles keeps of a dimension style and the styles AutoCAD keeps for a kind of dimension of it
    /// (FOO$0..FOO$7), measured in accoreconsole of AutoCAD 2021 (<c>.claude/tmp/ms2r2/ac</c> ch, ch2, ch3).
    /// </summary>
    public sealed class Ms2PurgeDimStyleTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>A metric new drawing with more styles, copies of ISO-25.</summary>
        private static DxfDatabase With(params string[] styles)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string name in styles)
            {
                DxfDimStyleTableRecord made = database.GetDimstyleData();
                made.Name = name;
                database.DimStyleTable.Add(made);
            }

            return database;
        }

        /// <summary>A linear dimension in model space naming a style.</summary>
        private static void Dimension(CadDocument document, string style)
        {
            Run(Session(document), "DIMLINEAR", "0,0", "10,0", "5,5");
            document.Database.ModelSpace.OfType<DxfDimension>().Last().DimensionStyle = document.Database.DimStyleTable[
                style
            ];
        }

        private static string[] Names(CadDocument document) =>
            document
                .Database.DimStyleTable.Cast<DxfDimStyleTableRecord>()
                .Select(s => s.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

        private static CadCommandSession Purge(CadDocument document) =>
            Run(Session(document), "-PURGE", "Dimstyles", "*", "No");

        [Theory]
        [InlineData("Standard")]
        [InlineData("FOO")]
        public void AParent_IsKept_WhileAChildStyleIsUsed(string parent)
        {
            DxfDatabase database =
                parent == "Standard" ? With("Standard$0", "Standard$7") : With("FOO", "FOO$0", "FOO$7");
            CadDocument document = CadDocument.From(database, "a.dxf");
            Dimension(document, parent + "$0");

            Purge(document);

            // The unused sibling goes: AutoCAD 2021 keeps FOO and FOO$2 and deletes FOO$0 and FOO$7.
            string[] expected = new[] { "ISO-25", parent, parent + "$0" }
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(expected, Names(document));
        }

        [Theory]
        [InlineData("Standard")]
        [InlineData("FOO")]
        public void AParent_GoesWithItsChildStyle_WhereNeitherIsUsed(string parent)
        {
            DxfDatabase database = parent == "Standard" ? With("Standard$0") : With("FOO", "FOO$0");
            CadDocument document = CadDocument.From(database, "a.dxf");

            CadCommandSession session = Purge(document);

            Assert.Equal(new[] { "ISO-25" }, Names(document));
            Assert.Contains("Deleting dimension style \"" + parent + "$0\".", session.History.Select(l => l.Trim()));
        }

        [Fact]
        public void AnUnusedChild_IsKept_WhereItsParentIsUsed_AndGoesWhereTheParentIsOnlyCurrent()
        {
            CadDocument document = CadDocument.From(With("USED", "USED$0", "CUR", "CUR$0"), "a.dxf");
            Dimension(document, "USED");
            Run(Session(document), "-DIMSTYLE", "Restore", "CUR");

            Purge(document);

            Assert.Equal(new[] { "CUR", "USED", "USED$0" }, Names(document));
        }

        /// <summary>The names an external reference binds hold $ twice over: X$0$FOO is no child of X.</summary>
        [Fact]
        public void ABoundStyle_IsItsOwnParent_OfItsKindStylesOnly()
        {
            CadDocument document = CadDocument.From(With("X$0$FOO", "X$0$FOO$0", "X$0$FOO$2"), "a.dxf");
            Dimension(document, "X$0$FOO$0");

            Purge(document);

            Assert.Equal(new[] { "ISO-25", "X$0$FOO", "X$0$FOO$0" }, Names(document));
        }

        [Fact]
        public void ABoundStyle_KeepsItsKindStyle_WhileItIsUsed()
        {
            CadDocument document = CadDocument.From(With("X$0$FOO", "X$0$FOO$2"), "a.dxf");
            Dimension(document, "X$0$FOO");

            Purge(document);

            Assert.Equal(new[] { "ISO-25", "X$0$FOO", "X$0$FOO$2" }, Names(document));
        }

        [Fact]
        public void ABoundStyle_IsNotKept_ByAStyleOfTheReferencesName()
        {
            CadDocument document = CadDocument.From(With("X", "X$0$BAR"), "a.dxf");
            Dimension(document, "X");

            Purge(document);

            Assert.Equal(new[] { "ISO-25", "X" }, Names(document));
        }

        /// <summary>The drawing with $DIMSTYLE naming a style it has not, read from its text.</summary>
        private static CadDocument NamingNoStyle(DxfDatabase database)
        {
            string text = database.ToText();
            int at = text.IndexOf("$DIMSTYLE", StringComparison.Ordinal);
            int value = text.IndexOf("ISO-25", at, StringComparison.Ordinal);
            text = text.Substring(0, value) + "NOSUCH" + text.Substring(value + "ISO-25".Length);
            return CadDocument.From(DxfDatabase.Parse(text), "b.dxf");
        }

        [Theory]
        [InlineData(true, "Standard")]
        [InlineData(false, "ISO-25")]
        public void Purge_KeepsTheStyleTheDrawingDraws_WhereDimstyleNamesNone(bool standard, string kept)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            if (!standard)
            {
                Run(Session(CadDocument.From(database, "s.dxf")), "-PURGE", "Dimstyles", "Standard", "No");
                database.DimStyleTable["Annotative"].Erase();
            }

            CadDocument document = NamingNoStyle(database);

            Purge(document);

            Assert.Contains(kept, Names(document));
            CadCommandSession session = Run(Session(document), "DIMLINEAR", "0,0", "10,0", "5,5");
            Assert.False(session.IsRunning);
            Assert.Single(document.Database.ModelSpace.OfType<DxfDimension>());
        }

        [Theory]
        [InlineData("DIMENSION")]
        [InlineData("LEADER")]
        [InlineData("TOLERANCE")]
        public void Standard_IsKept_ForAnObjectThatNamesNoStyle(string type)
        {
            CadDocument drawn = CadDocument.From(CadTemplate.CreateMetric(), "s.dxf");

            if (type == "DIMENSION")
            {
                Run(Session(drawn), "-DIMSTYLE", "Restore", "Standard", "DIMLINEAR", "0,0", "10,0", "5,5");
                Run(Session(drawn), "-DIMSTYLE", "Restore", "ISO-25");
            }
            else if (type == "LEADER")
            {
                var leader = new DxfLeader();
                leader.AppendVertex(new GeoPoint3(0, 0, 0));
                leader.AppendVertex(new GeoPoint3(10, 10, 0));
                drawn.Database.ModelSpace.AppendEntity(leader);
            }
            else
            {
                drawn.Database.ModelSpace.AppendEntity(
                    new DxfTolerance { Location = new GeoPoint3(0, 0, 0), Text = "x" }
                );
            }

            string text = drawn.Database.ToText();
            int record = text.IndexOf("\n" + type + "\n", text.IndexOf("\nENTITIES\n"), StringComparison.Ordinal);
            int next = text.IndexOf("\n  0\n", record, StringComparison.Ordinal);
            string body = text.Substring(record, next - record);
            int group = body.IndexOf("\n  3\n", StringComparison.Ordinal);

            if (group >= 0)
            {
                int after = body.IndexOf('\n', group + "\n  3\n".Length);
                text = text.Substring(0, record) + body.Remove(group, after - group) + text.Substring(next);
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "c.dxf");

            Purge(document);

            Assert.Contains("Standard", Names(document));
        }

        [Fact]
        public void ACopiedConstraintDimension_IsMade_InADrawingWithoutStandard_WhoseStylesAreMissing()
        {
            CadDocument drawn = CadDocument.From(CadTemplate.CreateMetric(), "s.dxf");
            Run(Session(drawn), "-PURGE", "Dimstyles", "Standard", "No");
            Run(Session(drawn), "LINE", "0,0", "10,0", Enter, "DCHORIZONTAL", "0,0", "10,0", "5,5", Enter);
            Assert.Single(drawn.Database.ModelSpace.OfType<DxfDimension>());

            // Both $DIMSTYLE and the dimension name a style the drawing has not.
            string text = drawn.Database.ToText();
            int at = text.IndexOf("$DIMSTYLE", StringComparison.Ordinal);
            int value = text.IndexOf("ISO-25", at, StringComparison.Ordinal);
            text = text.Substring(0, value) + "NOSUCH" + text.Substring(value + "ISO-25".Length);
            int record = text.IndexOf("\nDIMENSION\n", text.IndexOf("\nENTITIES\n"), StringComparison.Ordinal);
            int named = text.IndexOf("\n  3\nISO-25\n", record, StringComparison.Ordinal);
            text = text.Substring(0, named) + "\n  3\nNOSUCH\n" + text.Substring(named + "\n  3\nISO-25\n".Length);
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "d.dxf");

            // The line alone is copied, so the constraint's dimension is made anew.
            string line = document.Database.ModelSpace.OfType<DxfLine>().Single().Handle;
            CadCommandSession session = Run(Session(document), "COPY", new[] { line }, Enter, "0,0", "0,20", Enter);

            Assert.False(session.IsRunning, string.Join(Environment.NewLine, session.History));
            Assert.Equal(2, document.Database.ModelSpace.OfType<DxfDimension>().Count());
        }
    }
}
