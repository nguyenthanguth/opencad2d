using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>GetEntity and GetNestedEntity as AutoCAD 2021 answers them.</summary>
    [Collection("tool threads")]
    public sealed class GetEntityTests : SelectionDrawing
    {
        private string Entity(PromptEntityOptions options, params string[] lines)
        {
            PromptEntityResult result = null;
            Run(ed => result = ed.GetEntity(options), lines);
            return result.Status
                + " "
                + result.StringResult
                + " "
                + Name(result.ObjectId)
                + " "
                + result.PickedPoint.X
                + ","
                + result.PickedPoint.Y;
        }

        [Theory]
        [InlineData("OK  1 5,0", "5,0")]
        [InlineData("OK  4 5,10", "5,10|")]
        [InlineData("OK  7 50.5,6.5", "50.5,6.5")]
        [InlineData("OK  30 0,0", "L")]
        [InlineData("Cancel  null 0,0", "")]
        [InlineData("Cancel  null 0,0", "100,100|")]
        [InlineData("Cancel  null 0,0", "5,20|")]
        public void APickAnswers(string expected, string answers)
        {
            var options = new PromptEntityOptions("\nPick: ") { AllowObjectOnLockedLayer = answers == "5,10|" };

            Assert.Equal(
                expected,
                Entity(options, answers.Split('|').Take(options.AllowObjectOnLockedLayer ? 1 : 9).ToArray())
            );
        }

        [Fact]
        public void AMiss_ALockedLayer_AndAWrongWord_AreSaidAndAskedAgain()
        {
            string said = Run(ed => ed.GetEntity("\nPick: "), "100,100", "5,10", "W", "5,0");

            Assert.Contains("Pick: 100,100\nNothing Selected.\nPick: 5,10\nThe object is on a locked layer.", said);
            Assert.Contains("*Invalid selection*\nExpects a point or Last", said);
        }

        [Fact]
        public void EnterWithAllowNone_GivesNone_AndAKeywordItsName()
        {
            var none = new PromptEntityOptions("\nPick: ") { AllowNone = true };
            Assert.Equal("None  null 0,0", Entity(none, "100,100", ""));

            var words = new PromptEntityOptions("\nPick or [Alpha/BEta]: ", "Alpha Beta");
            Assert.Equal("Keyword Beta null 0,0", Entity(words, "be"));
            string said = Run(ed => ed.GetEntity(words), "zz", "5,0");
            Assert.Contains("Pick or [Alpha/BEta]: zz\n*Invalid selection*\nExpects a point or Last/Alpha", said);
        }

        [Fact]
        public void ClassesAllowed_AreTaken_AndOthersRefused()
        {
            var lines = new PromptEntityOptions("\nPick a line: ");
            Assert.Throws<InvalidOperationException>(() => lines.AddAllowedClass(typeof(Line), true));
            lines.SetRejectMessage("\nThat is no line.");
            lines.AddAllowedClass(typeof(Line), true);
            string said = Run(ed => ed.GetEntity(lines), "23,0", "5,0");
            Assert.Contains("Pick a line: 23,0\nThat is no line.\nPick a line: 5,0", said);

            var curves = new PromptEntityOptions("\nPick: ");
            curves.SetRejectMessage("No.");
            curves.AddAllowedClass(typeof(Curve), false);
            Assert.Equal("OK  2 23,0", Entity(curves, "23,0"));

            curves.RemoveAllowedClass(typeof(Curve));
            curves.AddAllowedClass(typeof(Curve), true);
            Assert.Equal("Cancel  null 0,0", Entity(curves, "23,0", ""));
        }

        [Fact]
        public void TheEventsOfAnEntity()
        {
            var log = new List<string>();

            Run(
                ed =>
                {
                    ed.PromptingForEntity += (s, e) => log.Add("prompting");
                    ed.PromptForEntityEnding += (s, e) => log.Add("ending " + e.Result.Status);
                    ed.PromptedForEntity += (s, e) => log.Add("prompted " + e.Result.Status);
                    ed.GetEntity("\nPick: ");
                },
                "100,100",
                "5,0"
            );

            Assert.Equal(
                new[] { "prompting", "ending Error", "prompted Error", "prompting", "ending OK", "prompted OK" },
                log
            );
        }

        private string Nested(PromptNestedEntityResult result) =>
            result.Status
            + " "
            + Name(result.ObjectId)
            + " ["
            + Names(result.GetContainers())
            + "] "
            + string.Join(" ", result.Transform.ToArray().Take(8));

        [Theory]
        [InlineData("52,0", "OK 11 [7] 1 0 0 50 0 1 0 0")]
        [InlineData("53,3", "OK 12 [7] 1 0 0 50 0 1 0 0")]
        [InlineData("50.5,6.5", "OK 17 [] 1 0 0 0 0 1 0 0")]
        [InlineData("72,2", "OK 11 [14 8] 2 0 0 72 0 2 0 2")]
        [InlineData("74,-6", "OK 15 [8] 2 0 0 70 0 2 0 0")]
        [InlineData("5,0", "OK 1 [] 1 0 0 0 0 1 0 0")]
        [InlineData("5,10", "OK 4 [] 1 0 0 0 0 1 0 0")]
        public void ANestedPick(string answer, string expected)
        {
            PromptNestedEntityResult typed = null;
            Run(ed => typed = ed.GetNestedEntity("\nPick: "), answer);
            Assert.Equal(expected, Nested(typed));

            string[] parts = answer.Split(',');
            var at = new PromptNestedEntityOptions("\nPick: ")
            {
                UseNonInteractivePickPoint = true,
                NonInteractivePickPoint = At(
                    double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
                    double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)
                ),
            };
            PromptNestedEntityResult given = null;
            string said = Run(ed => given = ed.GetNestedEntity(at));
            Assert.Equal(expected, Nested(given));
            Assert.DoesNotContain("Pick", said);
        }

        [Fact]
        public void ANestedPickOfNothing()
        {
            PromptNestedEntityResult result = null;
            string said = Run(ed => result = ed.GetNestedEntity("\nPick: "), "100,100", "");

            Assert.Contains("Nothing Selected.", said);
            Assert.Equal(PromptStatus.Cancel, result.Status);
            Assert.Throws<ArgumentNullException>(() => result.GetContainers());

            Run(ed => result = ed.GetNestedEntity(new PromptNestedEntityOptions("\nPick: ") { AllowNone = true }), "");
            Assert.Equal(PromptStatus.None, result.Status);

            var nowhere = new PromptNestedEntityOptions("\nPick: ")
            {
                UseNonInteractivePickPoint = true,
                NonInteractivePickPoint = At(-20, -20),
            };
            Run(ed => result = ed.GetNestedEntity(nowhere));
            Assert.Equal(PromptStatus.Error, result.Status);
        }
    }
}
