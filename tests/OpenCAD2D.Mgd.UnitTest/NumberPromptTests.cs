using System;
using System.Collections.Generic;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>GetDistance, GetAngle, GetCorner and the events of the questions, as AutoCAD 2021 answers them.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class NumberPromptTests
    {
        private static PromptDoubleResult Distance(
            PromptDistanceOptions options,
            out string said,
            params string[] lines
        )
        {
            PromptDoubleResult result = null;
            said = CommandRun.Say(ed => result = ed.GetDistance(options), lines);
            return result;
        }

        [Fact]
        public void ADistanceIsTypedOrTakenFromTwoPoints()
        {
            PromptDoubleResult result = Distance(
                new PromptDistanceOptions("\nD: "),
                out string said,
                "abc",
                "0,0,0",
                "3,4,12"
            );

            Assert.Equal(13.0, result.Value, 9);
            Assert.Equal(
                "D: abc\nRequires numeric distance or two points.\nD: 0,0,0\n Specify second point: 3,4,12",
                said
            );
        }

        [Fact]
        public void FromABase_Only2dMeasuresInThePlane_AndTheZOfTheBaseCounts()
        {
            var plane = new PromptDistanceOptions("\nD")
            {
                UseBasePoint = true,
                Only2d = true,
                BasePoint = new Point3d(0, 0, 7),
            };
            var space = new PromptDistanceOptions("\nD") { UseBasePoint = true, BasePoint = new Point3d(0, 0, 12) };

            Assert.Equal(5.0, Distance(plane, out _, "3,4").Value, 9);
            Assert.Equal(13.0, Distance(space, out _, "3,4").Value, 9);
        }

        [Fact]
        public void ADefaultIsShownAndTakenByEnter_UncheckedByTheFlags()
        {
            var options = new PromptDistanceOptions("\nD") { AllowNegative = false, DefaultValue = -2 };

            PromptDoubleResult result = Distance(options, out string said, "");

            Assert.Equal(-2.0, result.Value);
            // A drawing made in code is metric: DIMZIN 8 takes the trailing zeros off.
            Assert.Equal("D <-2>:", said);
        }

        [Fact]
        public void ZeroAndNegativeAreRefused_EnterAtTheSecondPointKeepsTheFirst()
        {
            var options = new PromptDistanceOptions("\nD") { AllowZero = false };

            PromptDoubleResult result = Distance(options, out string said, "0", "1,1", "", "4,5");

            Assert.Equal(5.0, result.Value, 9);
            Assert.Contains("Value must be nonzero.", said);
            Assert.Contains(
                " Specify second point:\nRequires numeric distance or two points.\n Specify second point: 4,5",
                said
            );
        }

        [Theory]
        // ANGBASE 90, counter-clockwise: 30 typed, and the point due east.
        [InlineData(true, false, "30", 30)]
        [InlineData(false, false, "30", 120)]
        [InlineData(true, true, "30", 330)]
        [InlineData(false, true, "30", 60)]
        [InlineData(true, false, "1,0", 270)]
        [InlineData(false, false, "1,0", 0)]
        public void AnAngle_IsFromAngbaseOrFromTheXAxis(bool fromBase, bool clockwise, string typed, double degrees)
        {
            var options = new PromptAngleOptions("\nA")
            {
                UseAngleBase = fromBase,
                UseBasePoint = true,
                BasePoint = new Point3d(0, 0, 0),
            };
            PromptDoubleResult result = null;
            CadCommandSession session = CommandRun.Session(ed => result = ed.GetAngle(options));
            session.Document.Database.Angbase = Math.PI / 2;
            session.Document.Database.Angdir = clockwise;

            session.Feed("Q");
            session.Feed(typed);

            Tool.AssertEnded(session);
            Assert.Equal(degrees, result.Value * 180 / Math.PI, 9);
        }

        [Fact]
        public void AnAngle_DefaultsToAngleBase_ShowsItsDefaultInTheDrawingsUnits_AndNormalizes()
        {
            Assert.True(new PromptAngleOptions("m").UseAngleBase);
            PromptDoubleResult first = null;
            PromptDoubleResult second = null;
            string said = CommandRun.Say(
                ed =>
                {
                    first = ed.GetAngle(new PromptAngleOptions("\nA") { DefaultValue = -Math.PI / 4 });
                    second = ed.GetAngle("\nB");
                },
                "",
                "-90"
            );

            Assert.StartsWith("A <315>:", said);
            Assert.Equal(-Math.PI / 4, first.Value);
            Assert.Equal(270.0, second.Value * 180 / Math.PI, 9);
        }

        [Fact]
        public void ACorner_IsAPointFromItsBase_AndEnterIsRefused()
        {
            PromptPointResult result = null;

            string said = CommandRun.Say(ed => result = ed.GetCorner("\nC", new Point3d(1, 1, 0)), "", "@2,3");

            Assert.Equal("C:\nInvalid point.\nC: @2,3", said);
            Assert.Equal(new Point3d(3, 4, 0), result.Value);
        }

        [Fact]
        public void EventsOfADistance_AreThoseOfADistanceAndOfItsPoint()
        {
            var seen = new List<string>();

            CommandRun.Say(
                ed =>
                {
                    ed.PromptingForDistance += (_, e) =>
                    {
                        seen.Add("asking distance '" + e.Options.Message + "' " + e.Options.IsReadOnly);
                        Assert.Throws<InvalidOperationException>(() => e.Options.Message = "other");
                    };
                    ed.PromptingForPoint += (_, e) => seen.Add("asking point '" + e.Options.Message + "'");
                    ed.PromptedForPoint += (_, e) => seen.Add("point " + e.Result.Status + " " + e.Result.StringResult);
                    ed.PromptedForDistance += (_, e) => seen.Add("distance " + e.Result.Value);
                    var options = new PromptDistanceOptions("\nD");
                    ed.GetDistance(options);
                    Assert.Equal("\nD", options.Message);
                    Assert.False(options.IsReadOnly);
                },
                "2"
            );

            Assert.Equal(
                new[] { "asking distance '\nD: ' True", "asking point '\nD: '", "point Keyword 2", "distance 2" },
                seen
            );
        }

        [Fact]
        public void AHandlerMayAskAQuestion_WhichRaisesNothing()
        {
            var seen = new List<string>();
            PromptPointResult result = null;

            CommandRun.Say(
                ed =>
                {
                    ed.PromptingForString += (_, _) => seen.Add("string");
                    ed.PromptingForPoint += (_, _) => seen.Add(ed.GetString("\nInner").StringResult);
                    result = ed.GetPoint("\nP");
                },
                "abc",
                "1,1"
            );

            Assert.Equal(new[] { "abc" }, seen);
            Assert.Equal(new Point3d(1, 1, 0), result.Value);
        }

        [Fact]
        public void AnAppCommandsQuestions_AreToldToo()
        {
            var seen = new List<string>();
            CadCommandSession session = CommandRun.Session(ed =>
                ed.PromptingForPoint += (_, e) => seen.Add(e.Options.Message)
            );
            session.Feed("Q");

            session.Feed("LINE");
            session.Escape();

            Assert.Equal(new[] { "\nSpecify first point: " }, seen);
        }

        [Fact]
        public void DoPrompt_AsksByTheKindOfTheQuestion()
        {
            PromptResult result = null;

            CommandRun.Say(ed => result = ed.DoPrompt(new PromptDistanceOptions("\nD")), "3");

            Assert.Equal(3.0, Assert.IsType<PromptDoubleResult>(result).Value);
        }
    }
}
