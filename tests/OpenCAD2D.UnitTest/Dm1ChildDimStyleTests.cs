using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package dm1: the child styles AutoCAD 2021 keeps for one kind of dimension (ABC$0 linear, $2 angular, $3 diameter,
    /// $4 radius, $6 ordinate, $7 leader), measured in accoreconsole: what a new dimension records and is drawn by, what
    /// DIMSTYLE Apply, Save and Restore do with them, and -RENAME.
    /// </summary>
    public sealed class Dm1ChildDimStyleTests
    {
        private static readonly int[] Kinds = { 0, 2, 3, 4, 6, 7 };

        /// <summary>ABC, its words 2.5 high, current, and a child of each kind given, the words of ABC$n 7 + n high.</summary>
        private static CadDocument Styles(params int[] children)
        {
            CadDocument document = Blank();
            DxfDatabase database = document.Database;
            database.DimStyleTable.Add(Style(database, "ABC", 2.5));

            foreach (int kind in children)
            {
                database.DimStyleTable.Add(Style(database, "ABC$" + kind, 7 + kind));
            }

            Assert.True(CadDimStyleEditor.SetCurrent(document, "ABC").Succeeded);
            return document;
        }

        private static DxfDimStyleTableRecord Style(DxfDatabase database, string name, double height) =>
            new DxfDimStyleTableRecord
            {
                Name = name,
                Dimtxsty = database.TextStyleTable["Standard"],
                Dimtxt = height,
                Dimasz = 2.5,
                Dimscale = 1.0,
            };

        private static string Line(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line.Handle;
        }

        private static string Circle(CadDocument document)
        {
            var circle = new DxfCircle(new GeoPoint3(500, 500, 0), GeoVector3.ZAxis, 80);
            document.Database.ModelSpace.AppendEntity(circle);
            return circle.Handle;
        }

        private static string Arc(CadDocument document)
        {
            var arc = new DxfArc(new GeoPoint3(900, 500, 0), 80, 0, Math.PI / 2);
            document.Database.ModelSpace.AppendEntity(arc);
            return arc.Handle;
        }

        private static List<DxfDimension> Dimensions(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfDimension>().Where(d => !d.IsErased).ToList();

        private static double WordsHeight(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().First().TextHeight;

        private static string Overrides(DxfEntity entity)
        {
            IReadOnlyList<DxfTypedValue> data = entity.GetXDataForApplication("ACAD");
            return data == null ? string.Empty : string.Join(" ", data.Skip(1).Select(v => v.TypeCode + ":" + v.Value));
        }

        private static DxfDimension Make(CadDocument document, string kind)
        {
            CadCommandSession session = Session(document);

            switch (kind)
            {
                case "linear":
                    Run(session, "DIMLINEAR", P(0, 0), P(200, 0), P(100, 80));
                    break;
                case "aligned":
                    Run(session, "DIMALIGNED", P(0, 0), P(200, 50), P(100, 140));
                    break;
                case "angular":
                    Run(session, "DIMANGULAR", Enter, P(0, 0), P(200, 0), P(150, 150), P(140, 55));
                    break;
                case "diameter":
                    Run(session, "DIMDIAMETER", new[] { Circle(document) }, P(650, 600));
                    break;
                case "radius":
                    Run(session, "DIMRADIUS", new[] { Circle(document) }, P(650, 600));
                    break;
                case "jogged":
                    Run(session, "DIMJOGGED", new[] { Circle(document) }, P(400, 400), P(650, 600), P(550, 540));
                    break;
                case "arc":
                    Run(session, "DIMARC", new[] { Arc(document) }, P(1000, 620));
                    break;
                case "ordinate":
                    Run(session, "DIMORDINATE", P(100, 0), P(100, -120));
                    break;
                case "qdim":
                    string first = Line(document, 1000, 0, 1100, 0);
                    Run(session, "QDIM", new[] { first }, Enter, P(1050, 120));
                    break;
                case "dim":
                    Run(session, "DIM", P(0, 0), P(200, 0), P(100, 80), Enter);
                    break;
                case "dimcircle":
                    Run(session, "DIM", new[] { Circle(document) }, P(650, 600), Enter);
                    break;
            }

            return Dimensions(document).Last();
        }

        [Theory]
        [InlineData("linear", 0)]
        [InlineData("aligned", 0)]
        [InlineData("arc", 0)]
        [InlineData("qdim", 0)]
        [InlineData("dim", 0)]
        [InlineData("angular", 2)]
        [InlineData("diameter", 3)]
        [InlineData("radius", 4)]
        [InlineData("jogged", 4)]
        [InlineData("ordinate", 6)]
        public void ANewDimension_TakesTheChildStyleOfItsKind(string kind, int child)
        {
            CadDocument document = Styles(Kinds);
            DxfDimension dimension = Make(document, kind);

            Assert.Equal("ABC$" + child, dimension.DimensionStyleName);
            Assert.Equal("ABC", document.Database.Dimstyle);
            Assert.Equal(2.5, document.Database.Dimtxt);

            // An arc length and a jogged radius keep their words apart from an MTEXT of the block.
            if (kind != "arc" && kind != "jogged")
            {
                Assert.Equal(7.0 + child, WordsHeight(dimension), 6);
            }
        }

        [Theory]
        [InlineData("linear")]
        [InlineData("angular")]
        [InlineData("radius")]
        [InlineData("ordinate")]
        public void WithNoChildOfItsKind_ANewDimensionTakesTheParent(string kind)
        {
            // A diameter's child alone: no other kind falls back on it.
            CadDocument document = Styles(3);
            DxfDimension dimension = Make(document, kind);

            Assert.Equal("ABC", dimension.DimensionStyleName);
            Assert.Equal(2.5, WordsHeight(dimension), 6);
        }

        [Theory]
        [InlineData("LEADER")]
        [InlineData("QLEADER")]
        public void ANewLeader_TakesTheLeadersChild(string command)
        {
            CadDocument document = Styles(Kinds);
            CadCommandSession session = Session(document);

            if (command == "LEADER")
            {
                Run(session, "LEADER", P(0, 200), P(100, 300), Enter, "Note", Enter);
            }
            else
            {
                Run(session, "QLEADER", P(0, 200), P(100, 300), Enter, Enter, "Note", Enter);
            }

            DxfLeader leader = Assert.Single(document.Database.ModelSpace.OfType<DxfLeader>());
            Assert.Equal("ABC$7", leader.DimensionStyleName);
            Assert.Equal(14.0, Assert.Single(document.Database.ModelSpace.OfType<DxfMText>()).TextHeight, 6);
        }

        [Theory]
        [InlineData("DIMBASELINE")]
        [InlineData("DIMCONTINUE")]
        public void ARowInTheCurrentStyle_TakesTheChildOfItsKind(string command)
        {
            CadDocument document = Styles(Kinds);
            DxfDimension first = Make(document, "linear");
            first.DimensionStyleName = "ABC";
            CadCommandSession session = Session(document);
            Run(session, "DIMCONTINUEMODE", "0");
            Run(session, command, P(400, 0), Esc);

            Assert.Equal("ABC$0", Dimensions(document).Last().DimensionStyleName);
        }

        [Fact]
        public void AnOverrideOfTheParent_IsWrittenOverTheChild_TheChildKeepingTheRest()
        {
            CadDocument document = Styles(Kinds);
            document.Database.Dimasz = 4.0;
            DxfDimension dimension = Make(document, "linear");

            Assert.Equal("ABC$0", dimension.DimensionStyleName);
            Assert.Equal(7.0, WordsHeight(dimension), 6);
            Assert.Equal("1000:DSTYLE 1002:{ 1070:41 1040:4 1002:}", Overrides(dimension));

            document.Database.Dimtxt = 5.0;
            DxfDimension second = Make(document, "linear");
            Assert.Equal(5.0, WordsHeight(second), 6);
            Assert.Equal("1000:DSTYLE 1002:{ 1070:41 1040:4 1070:140 1040:5 1002:}", Overrides(second));
        }

        [Fact]
        public void TheChildsScale_IsTheScaleItsDimensionsAreDrawnBy()
        {
            CadDocument document = Styles(0);
            document.Database.DimStyleTable["ABC$0"].Dimscale = 2.0;
            DxfDimension dimension = Make(document, "linear");

            Assert.Equal(14.0, WordsHeight(dimension), 6);
            Assert.Equal(string.Empty, Overrides(dimension));
        }

        [Theory]
        [InlineData("linear", true, 7.0)]
        [InlineData("linear", false, 125.0)]
        [InlineData("aligned", true, 7.0)]
        [InlineData("aligned", false, 125.0)]
        [InlineData("qdim", true, 7.0)]
        [InlineData("qdim", false, 125.0)]
        [InlineData("dim", true, 7.0)]
        [InlineData("dim", false, 125.0)]
        [InlineData("angular", true, 7.0)]
        [InlineData("angular", false, 125.0)]
        [InlineData("radius", true, 7.0)]
        [InlineData("radius", false, 125.0)]
        [InlineData("diameter", true, 7.0)]
        [InlineData("diameter", false, 125.0)]
        [InlineData("ordinate", true, 7.0)]
        [InlineData("ordinate", false, 125.0)]
        public void TheChildsAnnotativeState_IsTheOneItsDimensionsAreDrawnBy(string kind, bool parent, double height)
        {
            CadDocument document = AnnotativeStyles(parent, height);
            DxfDimension dimension = Make(document, kind);

            Assert.Equal(height, WordsHeight(dimension), 6);

            if (parent)
            {
                Assert.DoesNotContain("1070:40", Overrides(dimension));
            }
        }

        [Theory]
        [InlineData(true, 7.0)]
        [InlineData(false, 125.0)]
        public void TheChildsAnnotativeState_IsShownByThePreview(bool parent, double height)
        {
            CadDocument document = AnnotativeStyles(parent, height);
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 0), P(200, 0));

            var words = session.Prompt.Preview.Items(P(100, 80)).OfType<DisplayText2>();
            Assert.Equal(height, Assert.Single(words).Height, 6);
        }

        [Theory]
        [InlineData("DIMCONTINUE", true, 7.0)]
        [InlineData("DIMCONTINUE", false, 125.0)]
        [InlineData("DIMBASELINE", true, 7.0)]
        [InlineData("DIMBASELINE", false, 125.0)]
        public void TheChildsAnnotativeState_IsTheOneARowIsDrawnBy(string command, bool parent, double height)
        {
            CadDocument document = AnnotativeStyles(parent, height);
            Make(document, "linear");
            Assert.True(CadDimStyleEditor.SetCurrent(document, "Standard").Succeeded);
            Run(Session(document), command, P(400, 0), Esc);

            Assert.Equal(2, Dimensions(document).Count);
            Assert.Equal(height, WordsHeight(Dimensions(document).Last()), 6);
        }

        /// <summary>
        /// At CANNOSCALE 1:50, ABC current: the parent annotative and each child not (their words 7 high), or the children
        /// annotative (their words 2.5 high) and the parent not.
        /// </summary>
        private static CadDocument AnnotativeStyles(bool parent, double height)
        {
            CadDocument document = Styles(0, 2, 3, 4, 6);
            DxfDatabase database = document.Database;

            foreach (DxfDimStyleTableRecord style in database.DimStyleTable.ToList())
            {
                if (style.Name.StartsWith("ABC$", StringComparison.Ordinal))
                {
                    style.Dimtxt = parent ? height : 2.5;

                    if (!parent)
                    {
                        style.Annotative = DxfAnnotativeStates.True;
                    }
                }
            }

            if (parent)
            {
                database.DimStyleTable["ABC"].Annotative = DxfAnnotativeStates.True;
            }

            database
                .ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:50",
                        PaperUnits = 1,
                        DrawingUnits = 50,
                    }
                );
            database.Cannoscale = "1:50";
            Assert.True(CadDimStyleEditor.SetCurrent(document, "ABC").Succeeded);
            return document;
        }

        [Theory]
        [InlineData("linear", "ABC$0")]
        [InlineData("LEADER", "ABC$7")]
        public void AnObjectInAChild_ShowsItsNameInProperties(string kind, string child)
        {
            CadDocument document = Styles(Kinds);
            string handle;

            if (kind == "LEADER")
            {
                Run(Session(document), "LEADER", P(0, 200), P(100, 300), Enter, "Note", Enter);
                handle = Assert.Single(document.Database.ModelSpace.OfType<DxfLeader>()).Handle;
            }
            else
            {
                handle = Make(document, kind).Handle;
            }

            CadPropertyRow row = CadProperties
                .Describe(document, null, new[] { handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Dim style");

            Assert.Equal(child, row.Value);
            Assert.Contains(child, row.Choices);
            Assert.Contains("ABC", row.Choices);
            Assert.Single(row.Choices, name => name.Contains("$"));
        }

        [Fact]
        public void TheStylesToChoose_HoldEveryNameButAChilds()
        {
            CadDocument document = Styles(0);

            foreach (string name in new[] { "A$B", "ABC$1", "ABC$8", "NOPARENT$0" })
            {
                document.Database.DimStyleTable.Add(Style(document.Database, name, 9.0));
            }

            string[] names = CadDimStyleEditor.Styles(document.Database).Select(s => s.Name).ToArray();

            Assert.DoesNotContain("ABC$0", names);
            Assert.Superset(
                new HashSet<string> { "ABC", "A$B", "ABC$1", "ABC$8", "NOPARENT$0" },
                new HashSet<string>(names)
            );
        }

        [Fact]
        public void TheList_ShowsEveryStyleChildrenIncluded()
        {
            CadDocument document = Styles(0, 7);
            CadCommandSession session = Run(Session(document), "-DIMSTYLE", "?", Enter);
            string history = string.Join("\n", session.History);

            Assert.Contains("  ABC$0", history);
            Assert.Contains("  ABC$7", history);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(1, false)]
        [InlineData(2, true)]
        [InlineData(3, true)]
        [InlineData(4, true)]
        [InlineData(5, false)]
        [InlineData(6, true)]
        [InlineData(7, true)]
        [InlineData(8, false)]
        [InlineData(9, false)]
        public void Purge_KeepsTheParentOfAUsedChildOfAKind(int digit, bool kept)
        {
            CadDocument document = Styles(digit);
            DxfDimension dimension = Make(document, "linear");
            dimension.DimensionStyle = document.Database.DimStyleTable["ABC$" + digit];
            Assert.True(CadDimStyleEditor.SetCurrent(document, "Standard").Succeeded);

            Run(Session(document), "-PURGE", "Dimstyles", "*", "No");

            Assert.Equal(kept, document.Database.DimStyleTable.Has("ABC"));
            Assert.True(document.Database.DimStyleTable.Has("ABC$" + digit));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Purge_DeletesAnUnusedChild_WhetherItsParentIsDrawnInOrOnlyCurrent(bool drawn)
        {
            CadDocument document = Styles(0, 7);

            if (drawn)
            {
                Make(document, "linear").DimensionStyle = document.Database.DimStyleTable["ABC"];
                Assert.True(CadDimStyleEditor.SetCurrent(document, "Standard").Succeeded);
            }

            Run(Session(document), "-PURGE", "Dimstyles", "*", "No");

            Assert.True(document.Database.DimStyleTable.Has("ABC"));
            Assert.False(document.Database.DimStyleTable.Has("ABC$0"));
            Assert.False(document.Database.DimStyleTable.Has("ABC$7"));
        }

        [Theory]
        [InlineData("XYZ$0")]
        [InlineData("NEW$0")]
        [InlineData("A$B")]
        [InlineData("A$")]
        public void Entmod_GivesADimensionStyleANameWithADollar(string name)
        {
            CadDocument document = Styles();
            document.Database.DimStyleTable.Add(Style(document.Database, "XYZ", 2.5));
            document.Database.DimStyleTable.Add(Style(document.Database, "OLD", 2.5));
            CadCommandSession session = Session(document);

            session.Lisp.Run(
                "(entmod (subst (cons 2 \"" + name + "\") (cons 2 \"OLD\") (entget (tblobjname \"DIMSTYLE\" \"OLD\"))))"
            );

            Assert.True(document.Database.DimStyleTable.Has(name));
            Assert.False(document.Database.DimStyleTable.Has("OLD"));
        }

        [Fact]
        public void ThePreview_ShowsTheChildsWords()
        {
            CadDocument document = Styles(Kinds);
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 0), P(200, 0));

            var words = session.Prompt.Preview.Items(P(100, 80)).OfType<DisplayText2>();
            Assert.Equal(7.0, Assert.Single(words).Height, 6);
        }

        [Fact]
        public void Apply_GivesEachTheChildOfItsKind()
        {
            CadDocument document = Styles(Kinds);
            Assert.True(CadDimStyleEditor.SetCurrent(document, "Standard").Succeeded);
            var handles = new[] { "linear", "angular", "radius" }.Select(k => Make(document, k).Handle).ToArray();
            Run(Session(document), "LEADER", P(0, 200), P(100, 300), Enter, "Note", Enter);
            string leader = Assert.Single(document.Database.ModelSpace.OfType<DxfLeader>()).Handle;
            Assert.True(CadDimStyleEditor.SetCurrent(document, "ABC").Succeeded);

            Run(Session(document), "-DIMSTYLE", "Apply", handles.Concat(new[] { leader }).ToArray(), Enter);

            Assert.Equal(
                new[] { "ABC$0", "ABC$2", "ABC$4" },
                handles.Select(h => Entity<DxfDimension>(document, h).DimensionStyleName)
            );
            Assert.Equal("ABC$7", Entity<DxfLeader>(document, leader).DimensionStyleName);
            Assert.Equal(9.0, WordsHeight(Entity<DxfDimension>(document, handles[1])), 6);
        }

        [Fact]
        public void SavingAChildsName_IsTaken_AndTheParentIsCurrentWithTheChildsOverrides()
        {
            CadDocument document = Styles();
            document.Database.Dimtxt = 7.0;
            CadCommandSession session = Run(Session(document), "-DIMSTYLE", "Save", "ABC$0");

            Assert.DoesNotContain("Invalid style name.", session.History);
            Assert.True(document.Database.DimStyleTable.Has("ABC$0"));
            Assert.Equal(7.0, document.Database.DimStyleTable["ABC$0"].Dimtxt);
            Assert.Equal("ABC", document.Database.Dimstyle);
            Assert.Equal(7.0, document.Database.Dimtxt);
        }

        [Theory]
        [InlineData("A$B")]
        [InlineData("ABC$1")]
        [InlineData("ABC$8")]
        [InlineData("NOPARENT$0")]
        public void SavingAnotherNameWithADollar_MakesItCurrent(string name)
        {
            CadDocument document = Styles();
            Run(Session(document), "-DIMSTYLE", "Save", name);

            Assert.True(document.Database.DimStyleTable.Has(name));
            Assert.Equal(name, document.Database.Dimstyle);
        }

        [Fact]
        public void RestoringAChild_MakesTheParentCurrentWithTheChildsValues()
        {
            CadDocument document = Styles(Kinds);
            CadCommandSession session = Run(Session(document), "-DIMSTYLE", "Restore", "ABC$2");

            Assert.Equal("ABC", document.Database.Dimstyle);
            Assert.Equal(9.0, document.Database.Dimtxt);
            Assert.Contains("Current dimension style: ABC   Annotative: No", session.History);

            // The values restored are overrides of ABC, which the child of each kind takes.
            DxfDimension linear = Make(document, "linear");
            Assert.Equal("ABC$0", linear.DimensionStyleName);
            Assert.Equal(9.0, WordsHeight(linear), 6);
        }

        [Theory]
        [InlineData("ABC$0", "ABC")]
        [InlineData("ABC$1", "ABC$1")]
        [InlineData("A$B", "A$B")]
        [InlineData("NOPARENT$0", "NOPARENT$0")]
        public void RestoringFromADimension_TakesTheParentOfAChildAlone(string recorded, string current)
        {
            CadDocument document = Styles();
            document.Database.DimStyleTable.Add(Style(document.Database, recorded, 9.0));
            DxfDimension dimension = Make(document, "linear");
            dimension.DimensionStyleName = recorded;

            Run(Session(document), "-DIMSTYLE", "Restore", Enter, new[] { dimension.Handle });

            Assert.Equal(current, document.Database.Dimstyle);
        }

        [Fact]
        public void RenamingAParent_LeavesItsChildrenAndTheDimensionsDrawnInThem()
        {
            CadDocument document = Styles(Kinds);
            DxfDimension old = Make(document, "linear");
            Run(Session(document), "-RENAME", "Dimstyle", "ABC", "XYZ");

            DxfSymbolTable styles = document.Database.DimStyleTable;
            Assert.True(styles.Has("XYZ"));
            Assert.True(styles.Has("ABC$0"));
            Assert.False(styles.Has("XYZ$0"));
            Assert.Equal("ABC$0", old.DimensionStyleName);
            Assert.Equal("XYZ", Make(document, "linear").DimensionStyleName);
        }

        [Fact]
        public void RenamingAChild_TakesANameWithADollar()
        {
            CadDocument document = Styles(0);
            DxfDimension dimension = Make(document, "linear");
            CadCommandSession session = Run(Session(document), "-RENAME", "Dimstyle", "ABC$0", "XYZ$0");

            Assert.DoesNotContain("Invalid", string.Join("\n", session.History));
            Assert.True(document.Database.DimStyleTable.Has("XYZ$0"));
            Assert.Equal("XYZ$0", dimension.DimensionStyleName);
        }
    }
}
