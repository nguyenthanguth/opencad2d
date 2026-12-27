using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>ActiveX <c>StyleName</c> of a dimension, a leader, a multileader and a table, as AutoCAD 2021 has them.</summary>
    public sealed class LispDimensionStyleNameTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "BIG", Dimtxt = 7.0 });
            CadCommandSession session = Session(CadDocument.From(database, "styles.dxf"));
            Run(session, "(vl-load-com)");
            return session;
        }

        private static string Say(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private const string Object = "(vlax-ename->vla-object (entlast))";

        [Theory]
        [InlineData("DIMLINEAR")]
        [InlineData("DIMALIGNED")]
        public void ADimensionReadsItsStyleAndTakesAnotherWithoutItsOverrides(string command)
        {
            CadCommandSession session = Start();
            Run(session, command, P(0, 0), P(100, 0), P(50, 20));
            Run(session, "(command \"_.DIMOVERRIDE\" \"DIMTXT\" \"4\" \"\" (entlast) \"\")");
            var dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Single();
            string own = dimension.DimensionStyleName;

            Assert.Equal("\"" + own + "\"", Say(session, "(vla-get-StyleName " + Object + ")"));

            // The same style again: the override goes (AutoCAD 2021, its window).
            Say(session, "(vla-put-StyleName " + Object + " \"" + own + "\")");
            Assert.False(HasOverrides(dimension));

            Say(session, "(vla-put-StyleName " + Object + " \"big\")");
            dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Assert.Equal("BIG", dimension.DimensionStyleName);
            Assert.Contains(dimension.DimBlock.OfType<DxfMText>(), t => Math.Abs(t.TextHeight - 7.0) < 1e-9);
            Run(session, "U");
            Assert.Equal(own, session.Document.ModelSpace.Block.OfType<DxfDimension>().Single().DimensionStyleName);
        }

        private static bool HasOverrides(DxfEntity entity) =>
            entity.GetXDataForApplication("ACAD")?.Any(x => x.Value as string == "DSTYLE") == true;

        // AutoCAD 2021 (setpropertyvalue DimensionStyle): a dimension loses its overrides, the style it has given again too.
        [Fact]
        public void SetpropertyvalueOfADimensionsStyleDropsItsOverrides()
        {
            CadCommandSession session = Start();
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            Run(session, "(command \"_.DIMOVERRIDE\" \"DIMTXT\" \"4\" \"\" (entlast) \"\")");

            Say(session, "(setpropertyvalue (entlast) \"DimensionStyle\" (tblobjname \"DIMSTYLE\" \"BIG\"))");

            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Assert.Equal("BIG", dimension.DimensionStyleName);
            Assert.False(HasOverrides(dimension));
            Assert.Contains(dimension.DimBlock.OfType<DxfMText>(), t => Math.Abs(t.TextHeight - 7.0) < 1e-9);
        }

        [Fact]
        public void AToleranceReadsAndTakesItsStyle()
        {
            CadCommandSession session = Start();
            Say(
                session,
                "(entmake '((0 . \"TOLERANCE\") (100 . \"AcDbEntity\") (100 . \"AcDbFcf\") (3 . \"Standard\") (10 0.0 0.0 0.0) (1 . \"0.1\")))"
            );

            Assert.Equal("\"Standard\"", Say(session, "(vla-get-StyleName " + Object + ")"));
            Say(session, "(vla-put-StyleName " + Object + " \"big\")");

            Assert.Equal("\"BIG\"", Say(session, "(vla-get-StyleName " + Object + ")"));
        }

        // AutoCAD 2021: rows grow to the words of the new style, a cell's own height stays.
        [Fact]
        public void ATableIsDrawnInTheStyleItIsGiven()
        {
            CadCommandSession session = Start();
            CadTableStyleEditor.Add(session.Document, "BIGT", "Standard");
            CadTableStyleEditor.Find(session.Document.Database, "BIGT").SetTextHeight(9.0, DxfRowType.DataRow);
            Run(session, "-TABLE", "3", "3", P(0, 100), Esc);
            DxfTable table = session.Document.ModelSpace.Block.OfType<DxfTable>().Single();
            double height = table.Height;

            Say(session, "(vla-put-StyleName " + Object + " \"BIGT\")");

            table = session.Document.ModelSpace.Block.OfType<DxfTable>().Single(t => !t.IsErased);
            Assert.True(table.Height > height + 1.0, table.Height + " was " + height);
            double grown = table.Height;

            // What a form changes after a command is one step with it: U takes the table too, REDO puts both back.
            Run(session, "U");
            Assert.DoesNotContain(session.Document.ModelSpace.Block.OfType<DxfTable>(), t => !t.IsErased);
            Run(session, "REDO");
            table = session.Document.ModelSpace.Block.OfType<DxfTable>().Single(t => !t.IsErased);
            Assert.Equal("BIGT", table.TableStyleName);
            Assert.Equal(grown, table.Height, 6);
        }

        [Fact]
        public void AStyleTheDrawingHasNotIsKeyNotFound()
        {
            CadCommandSession session = Start();
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));

            Assert.Contains("Key not found", Say(session, "(vla-put-StyleName " + Object + " \"NOPE\")"));
        }

        [Fact]
        public void ALeaderChangesTheNameOfItsStyleOnly()
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(10, 10), Enter, Enter, "N");
            Run(session, "(command \"_.DIMOVERRIDE\" \"DIMASZ\" \"4\" \"\" (entlast) \"\")");
            DxfLeader leader = session.Document.ModelSpace.Block.OfType<DxfLeader>().Single();

            Say(session, "(vla-put-StyleName " + Object + " \"BIG\")");

            Assert.Equal("BIG", leader.DimensionStyleName);
            Assert.True(HasOverrides(leader));
            Assert.Equal("\"BIG\"", Say(session, "(vla-get-StyleName " + Object + ")"));
        }

        [Fact]
        public void AMultileaderTakesTheValuesOfItsNewStyleButThoseOfItsOwn()
        {
            CadCommandSession session = Start();
            var big = new DxfMLeaderStyle { TextHeight = 8.0, DoglegLength = 1.0 };
            session.Document.Database.MLeaderStyleDictionary.SetAt("BIGM", big);
            Run(session, "MLEADER", P(0, 0), P(10, 10), "abc");
            DxfMLeader mleader = session.Document.ModelSpace.Block.OfType<DxfMLeader>().Single();
            mleader.ArrowSize = 0.5;

            Say(session, "(vla-put-StyleName " + Object + " \"bigm\")");

            mleader = session.Document.ModelSpace.Block.OfType<DxfMLeader>().Single();
            Assert.Equal("BIGM", mleader.MLeaderStyle);
            Assert.Equal(8.0, mleader.TextHeight, 6);
            Assert.Equal(1.0, mleader.DoglegLength, 6);
            Assert.Equal(0.5, mleader.ArrowSize, 6);
        }

        [Fact]
        public void AMultileaderAndATableReadAndTakeTheirStyles()
        {
            CadCommandSession session = Start();
            Run(session, "MLEADER", P(0, 0), P(10, 10), "abc");
            Assert.Equal("\"Standard\"", Say(session, "(vla-get-StyleName " + Object + ")"));
            Say(session, "(vla-put-StyleName " + Object + " \"standard\")");
            Assert.Equal("\"Standard\"", Say(session, "(vla-get-StyleName " + Object + ")"));

            Run(session, "-TABLE", "3", "3", P(0, 100), Esc);
            Assert.IsType<DxfTable>(session.Document.ModelSpace.Block.Last(e => !e.IsErased));
            Assert.Equal("\"Standard\"", Say(session, "(vla-get-StyleName " + Object + ")"));
            Assert.Contains("Key not found", Say(session, "(vla-put-StyleName " + Object + " \"NOPE\")"));
        }
    }
}
