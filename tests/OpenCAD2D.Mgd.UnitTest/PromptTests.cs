using System;
using OpenCAD2D.EditorInput;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The prompts, refusals and statuses of the questions, as AutoCAD 2021 writes them (measured in accoreconsole with the
    /// same source).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class PromptTests
    {
        private static PromptResult _result;
        private static object _value;

        // Runs one question as a command and gives what it was answered with, and what the command line wrote.
        private static string Ask(Func<Editor, PromptResult> question, params string[] lines)
        {
            _result = null;
            _value = null;
            CadCommandSession session = Tool.Session();
            var document = new ApplicationServices.Document(session);
            session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                    {
                        _result = question(document.Editor);
                        _value =
                            _result is PromptPointResult p ? p.Value.ToString()
                            : _result is PromptIntegerResult i ? i.Value
                            : _result is PromptDoubleResult d ? d.Value
                            : (object)null;
                    })));
            session.Feed("Q");
            string said = Tool.Type(session, lines);
            Tool.AssertEnded(session);
            return said;
        }

        private static void Is(PromptStatus status, string text = "", object value = null)
        {
            Assert.Equal(status, _result.Status);
            Assert.Equal(text, _result.StringResult);

            if (value != null)
            {
                Assert.Equal(value, _value);
            }
        }

        private static PromptPointOptions Points(string message, params string[] keywords)
        {
            var options = new PromptPointOptions(message);

            foreach (string keyword in keywords)
            {
                options.Keywords.Add(keyword);
            }

            return options;
        }

        [Fact]
        public void Point_EnterIsRefusedUnlessAllowed()
        {
            string said = Ask(ed => ed.GetPoint("\nFirst point: "), "", "abc", "5,6,7");

            Assert.Equal("First point:\nInvalid point.\nFirst point: abc\nInvalid point.\nFirst point: 5,6,7", said);
            Is(PromptStatus.OK, value: "(5,6,7)");
        }

        [Fact]
        public void Point_WithKeywords_WritesThemAndGivesTheGlobalName()
        {
            string said = Ask(ed => ed.GetPoint(Points("\nPick a point", "Alpha", "BEta")), "zzz", "BE");

            Assert.Equal(
                "Pick a point [Alpha/BEta]: zzz\nPoint or option keyword required.\nPick a point [Alpha/BEta]: BE",
                said
            );
            Is(PromptStatus.Keyword, "BEta", "(0,0,0)");
        }

        [Theory]
        [InlineData("Pick a point:")]
        [InlineData("Pick a point   ")]
        [InlineData("Pick a point : ")]
        public void Point_TheColonAtTheEndIsTheCommandLinesOwn(string message)
        {
            string said = Ask(ed => ed.GetPoint(Points(message, "Alpha", "Beta")), "a");

            Assert.Equal("Pick a point [Alpha/Beta]: a", said);
        }

        [Fact]
        public void Point_ADefaultKeywordIsShownAndTakenByEnter()
        {
            var options = Points("\nPick a point: ", "Alpha", "Beta");
            options.Keywords.Default = "Beta";

            string said = Ask(ed => ed.GetPoint(options), "");

            Assert.Equal("Pick a point [Alpha/Beta] <Beta>:", said);
            Is(PromptStatus.Keyword, "Beta");
        }

        [Fact]
        public void Point_EnterAllowed_IsNone()
        {
            var options = Points("\nPick", "Alpha");
            options.AllowNone = true;

            Ask(ed => ed.GetPoint(options), "");

            Is(PromptStatus.None);
        }

        [Theory]
        [InlineData("hello", "hello")]
        [InlineData("", "")]
        public void Point_ArbitraryInput_IsAKeyword(string typed, string result)
        {
            var options = new PromptPointOptions("\nPoint or [Circle/Line]: ", "Circle Line")
            {
                AllowArbitraryInput = true,
            };

            string said = Ask(ed => ed.GetPoint(options), typed);

            Assert.StartsWith("Point or [Circle/Line]:", said);
            Is(PromptStatus.Keyword, result);
        }

        [Fact]
        public void Point_FromABase_MeasuresFromIt()
        {
            var options = new PromptPointOptions("\nP")
            {
                UseBasePoint = true,
                BasePoint = new Geometry.Point3d(10, 10, 5),
            };

            Ask(ed => ed.GetPoint(options), "@1,0");

            Is(PromptStatus.OK, value: "(11,10,5)");
        }

        [Fact]
        public void Keywords_NotAppended_TheDefaultIsNotWrittenAndEnterTakesIt()
        {
            var options = Points("\nP", "Alpha");
            options.Keywords.Default = "Alpha";
            options.AppendKeywordsToMessage = false;

            string said = Ask(ed => ed.GetPoint(options), "");

            Assert.Equal("P:", said);
            Is(PromptStatus.Keyword, "Alpha");
        }

        [Fact]
        public void Integer_ADefaultNumberIsWrittenBeforeADefaultKeyword()
        {
            var options = new PromptIntegerOptions("\nN") { UseDefaultValue = true, DefaultValue = 4 };
            options.Keywords.Add("All");
            options.Keywords.Default = "All";

            string said = Ask(ed => ed.GetInteger(options), "");

            Assert.Equal("N [All] <4>:", said);
            Is(PromptStatus.OK, value: 4);
        }

        [Fact]
        public void Point_LeavesLastPointAsItWas()
        {
            var options = new PromptPointOptions("\nQ")
            {
                UseBasePoint = true,
                BasePoint = new Geometry.Point3d(10, 10, 0),
            };
            var before = new GeometryHelper.Geometry.GeoPoint3(7, 8, 0);
            GeometryHelper.Geometry.GeoPoint3 after = default;
            CadCommandSession session = null;

            Ask(
                ed =>
                {
                    session = ed.Document.Session;
                    session.SetLastPoint(before);
                    PromptPointResult r = ed.GetPoint(options);
                    after = session.LastPoint3;
                    return r;
                },
                "5,5"
            );

            Assert.Equal(before, after);
        }

        [Fact]
        public void Keywords_AShortFormNoOtherShares_IsTaken()
        {
            Ask(ed => ed.GetPoint(Points("\nP", "Alpha", "BEta")), "b");

            Is(PromptStatus.Keyword, "BEta");
        }

        [Fact]
        public void Keywords_NotWritten_AreStillSaidToBeRequired()
        {
            var options = Points("\nSecond point", "Undo");
            options.AppendKeywordsToMessage = false;

            string said = Ask(ed => ed.GetPoint(options), "", "4,5");

            Assert.Equal("Second point:\nPoint or option keyword required.\nSecond point: 4,5", said);
        }

        [Fact]
        public void Keywords_GlobalNamesDifferFromWhatIsTyped()
        {
            var options = new PromptPointOptions("\nP [Aa/bB]: ", "Aaa Bbb");
            Assert.Equal("\nP", options.Message);
            Assert.Equal("Aaa", options.Keywords[0].GlobalName);
            Assert.Equal("Aa", options.Keywords[0].LocalName);

            string said = Ask(ed => ed.GetPoint(options), "a");

            Assert.Equal("P [Aa/bB]: a", said);
            Is(PromptStatus.Keyword, "Aaa");
        }

        [Fact]
        public void Keywords_TheGlobalNameIsTypedAfterAnUnderscore()
        {
            var options = new PromptPointOptions("\nP [Oui/Non]: ", "Yes No");

            Ask(ed => ed.GetPoint(options), "_No");

            Is(PromptStatus.Keyword, "No");
        }

        [Fact]
        public void Keywords_HiddenAndDisabledAreNotWritten()
        {
            var options = new PromptKeywordOptions("\nChoose") { AllowNone = true };
            options.Keywords.Add("yes", "oui", "Oui");
            options.Keywords.Add("no", "non", "Non", false, true);
            options.Keywords.Add("off", "off", "oFf", true, false);

            string said = Ask(ed => ed.GetKeywords(options), "non");

            Assert.Equal("Choose [Oui]: non", said);
            Is(PromptStatus.OK, "no");
        }

        [Fact]
        public void Keywords_ADefaultThatIsNone_IsRefused()
        {
            var options = new PromptKeywordOptions("\nK");

            Assert.Throws<ArgumentException>(() => options.Keywords.Default = "Nope");
        }

        [Fact]
        public void GetKeywords_EnterIsRefusedAndAKeywordIsOk()
        {
            string said = Ask(ed => ed.GetKeywords("\nChoose", "Yes", "No"), "", "zz", "n");

            Assert.Equal(
                "Choose [Yes/No]:\nInvalid option keyword.\nChoose [Yes/No]: zz\nInvalid option keyword.\nChoose [Yes/No]: n",
                said
            );
            Is(PromptStatus.OK, "No");
        }

        [Fact]
        public void GetKeywords_DefaultOrNone()
        {
            var options = new PromptKeywordOptions("\nChoose");
            options.Keywords.Add("Yes");
            options.Keywords.Add("No");
            options.Keywords.Default = "No";

            string said = Ask(ed => ed.GetKeywords(options), "");

            Assert.Equal("Choose [Yes/No] <No>:", said);
            Is(PromptStatus.OK, "No");
            Ask(
                ed => ed.GetKeywords(new PromptKeywordOptions("\nChoose [Yes/No]: ", "Yes No") { AllowNone = true }),
                ""
            );
            Is(PromptStatus.None);
        }

        [Fact]
        public void String_EnterGivesNothingAndASpaceEndsTheWord()
        {
            Ask(ed => ed.GetString("\nName: "), "");

            Is(PromptStatus.OK);
        }

        [Fact]
        public void String_ADefaultAndSpaces()
        {
            var options = new PromptStringOptions("\nText")
            {
                AllowSpaces = true,
                UseDefaultValue = true,
                DefaultValue = "Big one",
            };

            Assert.Equal("Text <Big one>:", Ask(ed => ed.GetString(options), ""));
            Is(PromptStatus.OK, "Big one");
            Assert.Equal("Text <Big one>: x y z", Ask(ed => ed.GetString(options), "x y z"));
            Is(PromptStatus.OK, "x y z");
        }

        [Fact]
        public void String_AnEmptyDefaultIsShown()
        {
            var options = new PromptStringOptions("\nS") { UseDefaultValue = true };

            Assert.Equal("S <>:", Ask(ed => ed.GetString(options), ""));
        }

        [Fact]
        public void Integer_Refusals()
        {
            string said = Ask(ed => ed.GetInteger("\nCount: "), "", "1.5", "abc", "40000", "-32768");

            Assert.Equal(
                "Count:\nRequires an integer value.\nCount: 1.5\nRequires an integer value.\nCount: abc\n"
                    + "Requires an integer value.\nCount: 40000\nRequires an integer between -32768 and 32767.\n"
                    + "Count: -32768",
                said
            );
            Is(PromptStatus.OK, value: -32768);
        }

        [Fact]
        public void Integer_Limits()
        {
            var options = new PromptIntegerOptions("\nSides") { LowerLimit = 3, UpperLimit = 1024 };

            string said = Ask(ed => ed.GetInteger(options), "2", "x", "", "3");

            Assert.Equal(
                "Sides: 2\nRequires an integer between 3 and 1024.\nSides: x\nRequires an integer between 3 and 1024.\n"
                    + "Sides:\nRequires an integer between 3 and 1024.\nSides: 3",
                said
            );
            Is(PromptStatus.OK, value: 3);
        }

        [Fact]
        public void Integer_DefaultKeywordAndSigns()
        {
            var options = new PromptIntegerOptions("\nCount")
            {
                AllowNone = true,
                AllowZero = false,
                AllowNegative = false,
                UseDefaultValue = true,
                DefaultValue = 4,
            };
            options.Keywords.Add("All");

            Assert.Equal("Count [All] <4>:", Ask(ed => ed.GetInteger(options), ""));
            Is(PromptStatus.OK, value: 4);
            string said = Ask(ed => ed.GetInteger(options), "0", "-3", "a");
            Assert.Equal(
                "Count [All] <4>: 0\nValue must be positive and nonzero.\nCount [All] <4>: -3\n"
                    + "Value must be positive and nonzero.\nCount [All] <4>: a",
                said
            );
            Is(PromptStatus.Keyword, "All", 0);
        }

        [Fact]
        public void Integer_ArbitraryInput()
        {
            var options = new PromptIntegerOptions("\nNum") { AllowZero = false, AllowArbitraryInput = true };

            Ask(ed => ed.GetInteger(options), "1.5");

            Is(PromptStatus.Keyword, "1.5", 0);
        }

        [Fact]
        public void Integer_NoneWhereAllowed()
        {
            Ask(ed => ed.GetInteger(new PromptIntegerOptions("\nN") { AllowNone = true }), "");

            Is(PromptStatus.None, value: 0);
        }

        [Fact]
        public void Double_FractionsDefaultAndRefusals()
        {
            string said = Ask(ed => ed.GetDouble("\nValue: "), "", "abc", "1/2");

            Assert.Equal("Value:\nRequires numeric value.\nValue: abc\nRequires numeric value.\nValue: 1/2", said);
            Is(PromptStatus.OK, value: 0.5);
            var options = new PromptDoubleOptions("\nValue")
            {
                AllowZero = false,
                AllowNegative = false,
                UseDefaultValue = true,
                DefaultValue = 2.5,
            };
            said = Ask(ed => ed.GetDouble(options), "0", "-1", "3");
            // AutoCAD 2021 writes the default with the drawing's DIMZIN, 8 in this metric one: 2.5 under DIMZIN 8 is "2.5",
            // under DIMZIN 0 "2.5000" (M16, out/s3).
            Assert.Equal(
                "Value <2.5>: 0\nValue must be positive and nonzero.\nValue <2.5>: -1\n"
                    + "Value must be positive and nonzero.\nValue <2.5>: 3",
                said
            );
        }

        [Fact]
        public void WriteMessage_GoesOnWhereTheLineEnded()
        {
            CadCommandSession session = Tool.Session();
            var editor = new ApplicationServices.Document(session).Editor;
            int from = session.History.Count;

            editor.WriteMessage("\nA");
            editor.WriteMessage("B");
            editor.WriteMessage(" C {0} {1}", 1.5, new Geometry.Point3d(1, 2, 3));
            editor.WriteMessage("{0}");
            editor.WriteMessage("\nD\nE\n");
            editor.WriteMessage("F {brace}");

            Assert.Equal(
                "\nAB C 1.5 (1,2,3){0}\nD\nE\nF {brace}",
                string.Join("\n", System.Linq.Enumerable.Skip(session.History, from))
            );
        }
    }
}
