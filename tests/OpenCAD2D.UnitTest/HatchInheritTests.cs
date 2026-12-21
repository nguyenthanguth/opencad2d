using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Inherit Properties step of HATCH, which the Match Properties buttons of the Hatch Creation tab start: "Select hatch
    /// object:", the pattern, scale and angle of the hatch picked taken for the hatch about to be made, its origin too where
    /// HPINHERIT is 1, and the point prompt asked again, all in the one HATCH.
    /// </summary>
    public sealed class HatchInheritTests
    {
        private const string Inherit = "Inherit properties";

        /// <summary>Two squares 100 by 60, one at the origin and one at 200 along; the first hatched ANSI37 at scale 2 and 45 degrees from the point 10,5.</summary>
        private static CadDocument Squares(out DxfHatch source)
        {
            var database = new DxfDatabase("AC1027");

            foreach (double x in new[] { 0.0, 200.0 })
            {
                GeoPoint3[] corners =
                {
                    new GeoPoint3(x, 0, 0),
                    new GeoPoint3(x + 100, 0, 0),
                    new GeoPoint3(x + 100, 60, 0),
                    new GeoPoint3(x, 60, 0),
                };

                for (int i = 0; i < 4; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
                }
            }

            CadDocument document = CadDocument.From(database, "inherit.dxf");
            document.HatchSettings = new CadHatchSettings
            {
                PatternName = "ANSI37",
                Scale = 2.0,
                Angle = 45.0,
                OriginX = 10.0,
                OriginY = 5.0,
            };
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", P(5, 5), Enter);
            source = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            document.HatchSettings = new CadHatchSettings();
            return document;
        }

        private static CadCommandSession HatchInheriting(CadDocument document, DxfHatch source, int hpinherit)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Registry.FindVariable("HPINHERIT").SetFromLisp(session, hpinherit);
            Run(session, "HATCH", Inherit);
            Assert.Equal("Select hatch object:", session.PromptText);
            Run(session, (object)new[] { source.Handle });
            return session;
        }

        private static DxfHatch Second(CadDocument document, DxfHatch source) =>
            document.ModelSpace.Block.OfType<DxfHatch>().Single(h => h != source);

        [Fact]
        public void InheritProperties_TakesThePatternScaleAndAngleOfTheHatchPicked_ForTheAreaPickedNext()
        {
            CadDocument document = Squares(out DxfHatch source);
            CadCommandSession session = HatchInheriting(document, source, 0);

            Assert.StartsWith("Pick internal point", session.PromptText, StringComparison.Ordinal);
            Assert.Contains("Inherited Properties: Name <ANSI37>, Scale <2>, Angle <45>", session.History);
            Run(session, P(250, 30), Enter);

            Assert.False(session.IsRunning);
            DxfHatch made = Second(document, source);
            Assert.Equal("ANSI37", made.PatternName);
            Assert.Equal(2.0, made.PatternScale, 9);
            Assert.Equal(45.0, made.PatternAngle * 180.0 / Math.PI, 9);
            Assert.Equal(0.0, made.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(0.0, made.GetPatternDefinitionAt(0).BaseY, 9);
        }

        [Fact]
        public void WithHpinheritOne_TheHatchMadeIsLaidFromTheOriginOfTheSource()
        {
            CadDocument document = Squares(out DxfHatch source);
            CadCommandSession session = HatchInheriting(document, source, 1);
            Run(session, P(250, 30), Enter);

            DxfHatch made = Second(document, source);
            Assert.Equal(10.0, made.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(5.0, made.GetPatternDefinitionAt(0).BaseY, 9);
            Assert.Equal(0.0, document.HatchSettings.OriginX, 9);
        }

        [Fact]
        public void AnObjectThatIsNoHatch_IsRefused_AndHatchAsksForAPointAgain()
        {
            CadDocument document = Squares(out DxfHatch source);
            DxfEntity line = document.ModelSpace.Block.OfType<DxfLine>().First();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", Inherit, new[] { line.Handle });

            Assert.Contains("Selected object must be a hatch object.", session.History);
            Assert.StartsWith("Pick internal point", session.PromptText, StringComparison.Ordinal);

            Run(session, P(250, 30), Enter);
            DxfHatch made = Second(document, source);
            Assert.Equal("ANSI31", made.PatternName);
        }
    }
}
