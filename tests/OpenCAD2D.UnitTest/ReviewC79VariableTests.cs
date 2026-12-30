using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The review of C79: each variable C79 added to those watched is told once in every way it is set (its name typed,
    /// AutoLISP's setvar, a dialog, U and REDO), and not at all where its value stays.
    /// </summary>
    public sealed class ReviewC79VariableTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData("CELWEIGHT", "50")]
        [InlineData("CMLSTYLE", "\"C79\"")]
        [InlineData("DIMLAYER", "\"L79\"")]
        [InlineData("ELEVATION", "5.0")]
        [InlineData("FILLMODE", "0")]
        [InlineData("INSBASE", "'(5.0 5.0 0.0)")]
        [InlineData("LIMCHECK", "1")]
        [InlineData("LIMMAX", "'(100.0 100.0)")]
        [InlineData("LIMMIN", "'(1.0 1.0)")]
        [InlineData("QTEXTMODE", "1")]
        [InlineData("SKETCHINC", "3.0")]
        [InlineData("SKPOLY", "1")]
        [InlineData("SKTOLERANCE", "0.4")]
        [InlineData("SPLKNOTS", "2")]
        [InlineData("SPLMETHOD", "1")]
        [InlineData("THICKNESS", "2.0")]
        [InlineData("TRACEWID", "3.0")]
        [InlineData("TRIMEXTENDMODE", "0")]
        [InlineData("UCSICON", "0")]
        [InlineData("ATTMODE", "0")]
        [InlineData("WIPEOUTFRAME", "0")]
        public void AVariableIsToldOnce_HoweverItIsSet(string name, string value)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric());
            CadCommandSession session = Session(document);
            session.Feed(
                "(progn (dictadd (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MLINESTYLE\"))) \"C79\" (entmakex '((0 . \"MLINESTYLE\") (100 . \"AcDbMlineStyle\") (2 . \"C79\") (70 . 0) (3 . \"\") (62 . 256) (51 . 1.5707963) (52 . 1.5707963) (71 . 2) (49 . 0.5) (62 . 256) (6 . \"BYLAYER\") (49 . -0.5) (62 . 256) (6 . \"BYLAYER\")))) (princ))"
            );
            Run(session, "-LAYER", "N", "L79", Enter);
            CadSystemVariable variable = session.Registry.FindVariableByName(name);
            string Read() => Text(variable.ValueForLisp(session));
            var told = new List<string>();
            session.SystemVariableChanged += (s, n) => told.Add(n);
            string set = "(setvar \"" + name + "\" " + value + ")";

            void Step(string what, Action act)
            {
                string was = Read();
                told.Clear();
                act();
                session.Escape();
                string expected = Read() == was ? "" : name;
                Assert.Equal(what + " " + expected, what + " " + string.Join(",", told));
            }

            string original = Read();
            Step("setvar", () => session.Feed(set));
            Assert.NotEqual(original, Read());
            // Set to the value it has, a variable is told all the same, once: the events' contract, as AutoCAD's reactors.
            told.Clear();
            session.Feed(set);
            Assert.Equal(new[] { name }, told);
            Step("U", () => session.Feed("U"));
            Step("REDO", () => session.Feed("REDO"));
            Step("U", () => session.Feed("U"));
            Step("dialog", () => session.TellingVariables(() => session.Feed(set)));
            Step("dialog that changes nothing", () => session.TellingVariables(() => { }));
        }

        // AutoCAD 2021 tells SPLDEGREE at SPLINE's Degree, and TEXTSTYLE at the Style option of -ATTDEF.
        [Fact]
        public void SplinesDegree_AndTheStyleOfAttdef_AreTold()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric());
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S79" });
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            var told = new List<string>();
            session.SystemVariableChanged += (s, n) => told.Add(n);

            Run(session, "SPLINE", "M", "CV", "D", "5", P(0, 0), P(10, 10), P(20, 0), Enter);

            Assert.Contains("SPLDEGREE", told);
            told.Clear();

            Run(session, "-ATTDEF", Enter, "TAG", "Say", "1", "S", "S79", P(0, 0), "5", "0");

            Assert.Equal(new[] { "TEXTSTYLE" }, told.Where(n => n == "TEXTSTYLE"));
            Assert.Equal("S79", document.Database.Textstyle);
            Assert.Equal("S79", document.ModelSpace.Block.OfType<DxfAttributeDefinition>().Single().TextStyleName);

            // One U takes both back.
            session.Feed("U");
            Assert.Equal("Standard", document.Database.Textstyle);
            Assert.DoesNotContain(document.ModelSpace.Block.OfType<DxfAttributeDefinition>(), a => !a.IsErased);
        }

        private static string Text(object value) =>
            value is double[] point ? string.Join(",", point) : Convert.ToString(value);
    }
}
