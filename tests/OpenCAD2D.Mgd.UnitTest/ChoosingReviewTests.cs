using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.EditorInput;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the review of the choosing measured in AutoCAD 2021's console: what handlers are offered and what is said of what
    /// they take out, Undo after a duplicate, the Previous set after a handler that threw, and which commands keep the
    /// objects selected before them.
    /// </summary>
    [Collection("tool threads")]
    public sealed class ChoosingReviewTests : SelectionDrawing
    {
        [Fact]
        public void WhatAHandlerTakesOut_IsSaidFilteredOut_AndOnlyWhatIsNewIsOffered()
        {
            var added = new List<string>();
            PromptSelectionResult result = null;

            string said = Run(
                ed =>
                {
                    ed.SelectionAdded += (s, e) =>
                    {
                        added.Add(Names(e.AddedObjects.GetObjectIds()));
                        SelectedObject[] offered = e.AddedObjects.Cast<SelectedObject>().ToArray();

                        for (int i = offered.Length - 1; i >= 0; i--)
                        {
                            if (Name(offered[i].ObjectId) == "3")
                            {
                                e.Remove(i);
                            }
                        }
                    };
                    result = ed.GetSelection();
                },
                "35,0",
                "5,0",
                "W",
                "-2,-2",
                "45,35",
                "35,0",
                ""
            );

            Assert.Equal(new[] { "3", "1", "4 3", "3" }, added);
            Assert.Contains("35,0\n1 found\n1 was filtered out\n", said);
            Assert.Contains("5,0\n1 found, 1 total\n", said);
            Assert.Contains("3 found (1 duplicate)\n1 was filtered out, 2 total\n", said);
            Assert.Contains("35,0\n1 found\n1 was filtered out, 2 total\n", said);
            Assert.Equal("1 4", Names(result));
        }

        [Fact]
        public void TheRemovedAreThoseOfTheSet_AndTheSetIsGivenNewestFirst()
        {
            var removed = new List<string>();

            Run(
                ed =>
                {
                    ed.SelectionRemoved += (s, e) =>
                        removed.Add(Names(e.RemovedObjects.GetObjectIds()) + "/" + Names(e.Selection.GetObjectIds()));
                    ed.GetSelection();
                },
                "5,0",
                "35,0",
                "R",
                "23,0",
                "5,0",
                "5,0",
                ""
            );

            Assert.Equal(new[] { "/3 1", "1/3 1", "/3" }, removed);
        }

        // Each row is what AutoCAD 2021 gave, with AllowDuplicates and PICKSTYLE 0.
        [Theory]
        [InlineData("Error", "5,0|5,0|U|")]
        [InlineData("Error", "5,0|5,0|U|R|5,0|")]
        [InlineData("Error", "5,0|5,0|R|5,0|U|U|")]
        [InlineData("Error", "5,0|ALL|U|")]
        [InlineData("Error", "5,0|35,0|5,0|35,0|U|U|")]
        [InlineData("1 3", "5,0|5,0|U|35,0|")]
        [InlineData("3 1", "35,0|5,0|5,0|U|")]
        [InlineData("1 1", "5,0|5,0|R|5,0|U|")]
        [InlineData("1 1", "5,0|5,0|U|5,0|")]
        [InlineData("1 1 1", "5,0|5,0|U|5,0|5,0|")]
        public void UndoAfterADuplicate(string expected, string answers)
        {
            var options = new PromptSelectionOptions { AllowDuplicates = true };

            Assert.Equal(expected, Choose(ed => ed.GetSelection(options), answers.Split('|')));
        }

        [Fact]
        public void UndoAfterADuplicate_CountsAsAutoCADDoes()
        {
            var options = new PromptSelectionOptions { AllowDuplicates = true };

            string said = Run(ed => ed.GetSelection(options), "5,0", "23,0", "5,0", "U", "R", "5,0", "5,0", "");

            Assert.Contains("1 found, 1 removed, 1 total\n", said);
            Assert.Contains("5,0\n1 found, 1 total\n", said);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AHandlerThatThrows_LeavesThePreviousSet(bool afterAdding)
        {
            var options = new PromptSelectionOptions();
            options.SetKeywords("[Alpha]", "Alpha");
            options.KeywordInput += (s, e) => throw new InvalidOperationException("thrown");
            int calls = 0;

            Run(ed => ed.GetSelection(), "35,0", "");
            Run(
                ed =>
                {
                    if (afterAdding)
                    {
                        ed.SelectionAdded += (s, e) =>
                        {
                            if (++calls == 2)
                            {
                                throw new InvalidOperationException("thrown");
                            }
                        };
                    }

                    Assert.Throws<InvalidOperationException>(() => ed.GetSelection(options));
                    Assert.Equal("3", Names(ed.SelectPrevious()));
                },
                "5,0",
                afterAdding ? "23,0" : "Alpha"
            );
        }

        // The objects selected before: whether they are still selected after the command, as AutoCAD 2021 leaves them.
        [Theory]
        [InlineData("PSUSE", 1, "implied OK 1", 0)]
        [InlineData("PSPLAIN", 1, "implied Error 0", 0)]
        [InlineData("PSTRANS", 1, "implied Error 0", 0)]
        [InlineData("PSSETUSE", 1, "", 0)]
        [InlineData("PSSET", 1, "", -1)]
        [InlineData("PSUSE", 0, "implied Error 0", 0)]
        public void ACommandThatTakesTheSelection_UsesItUp(string command, int pickFirst, string words, int left)
        {
            Session.Document.PickFirst = pickFirst;

            try
            {
                string handle = Session.Document.Database.ModelSpace.First().Handle;
                Session.Document.Selection.Set(new[] { handle });
                string said = Tool.Type(Session, command);

                Assert.Contains(words, said);
                Assert.False(Session.IsRunning, said);

                if (left < 0)
                {
                    Assert.True(Session.Document.Selection.Handles.Count > 1);
                }
                else
                {
                    Assert.Empty(Session.Document.Selection.Handles);
                }
            }
            finally
            {
                Session.Document.PickFirst = 1;
            }
        }

        [Theory]
        [InlineData("PSUSE")]
        [InlineData("PSPLAIN")]
        public void AProgramThatLeavesTheSelectionOut_KeepsItForTheUser(string command)
        {
            string handle = Session.Document.Database.ModelSpace.First().Handle;
            Session.Document.Selection.Set(new[] { handle });
            int from = Session.History.Count;

            // What Remote's ignoreSelection starts a typed command with.
            Session.WithoutPreSelection(() => Session.Feed(command));

            Assert.Contains("implied Error 0", string.Join("\n", Session.History.Skip(from)));
            Assert.Equal(new[] { handle }, Session.Document.Selection.Handles);
        }

        [Fact]
        public void AHandlerAsksNothing_InAWindowAsOnAThread()
        {
            CadCommandSession session = null;

            WindowTests.InWindow(
                () =>
                {
                    Hosting.MgdHost.Register();
                    var model = new Wpf.MainViewModel
                    {
                        SettingsPath = System.IO.Path.Combine(
                            System.IO.Path.GetTempPath(),
                            Guid.NewGuid().ToString("N")
                        ),
                    };
                    model.NewDrawing();
                    Plugins
                        .CadPlugin.FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly })
                        .AddTo(model.Session.Registry);
                    session = model.Session;
                    Tool.Type(session, "LINE", "0,0", "10,0", "");
                    session.Feed("PSASK");
                },
                () => session.Feed("ALL"),
                () => session.Enter(),
                () =>
                {
                    Assert.Contains("refused", session.History);
                    Assert.Contains("answered OK", session.History);
                    Assert.False(session.IsRunning);
                    Assert.Equal(0, CadCodeRun.Threads);
                }
            );
        }

        // Esc at each prompt of the selection ends the whole of it.
        [Theory]
        [InlineData("")]
        [InlineData("5,0")]
        [InlineData("W")]
        [InlineData("W|-2,-2")]
        [InlineData("5,0|-20,-20")]
        [InlineData("F|5,0|5,20")]
        [InlineData("WP|-2,-2|40,-2")]
        [InlineData("5,0|R")]
        [InlineData("5,0|R|W|-2,-2")]
        [InlineData("G")]
        [InlineData("SI")]
        public void EscAtAnyPromptOfTheSelection_CancelsIt(string answers)
        {
            PromptSelectionResult result = null;

            Run(
                ed => result = ed.GetSelection(),
                answers.Split('|', StringSplitOptions.RemoveEmptyEntries).Append(Tool.Esc).ToArray()
            );

            Assert.Equal(PromptStatus.Cancel, result.Status);

            // Nothing of it is left to the next question.
            Assert.Equal("3", Choose(ed => ed.GetSelection(), "35,0", ""));
        }

        [Fact]
        public void TwoDrawingsChooseAtOnce_EachWithItsOwn()
        {
            CadCommandSession other = Tool.Session();
            var drawing = new ApplicationServices.Document(other);
            other.View = Session.View;
            other.PickAperture = Session.PickAperture;
            Tool.Type(other, "LINE", "0,0", "10,0", "", "LINE", "0,20", "10,20", "");
            DatabaseServices.HostApplicationServices.SessionOf = d =>
                d == Session.Document ? Session
                : d == other.Document ? other
                : null;
            var added = new List<string>();
            int here = -1;
            int there = -1;
            Document.Editor.SelectionAdded += (s, e) => added.Add("here " + e.AddedObjects.Count);
            drawing.Editor.SelectionAdded += (s, e) => added.Add("there " + e.AddedObjects.Count);
            other.Registry.Add(
                new CadCommand("Q", c => CadCodeRun.Body(c, () => there = drawing.Editor.GetSelection().Value.Count))
            );
            Session.Registry.Add(
                new CadCommand("Q2", c => CadCodeRun.Body(c, () => here = Document.Editor.GetSelection().Value.Count))
            );

            Session.Feed("Q2");
            other.Feed("Q");
            Session.Feed("5,0");
            other.Feed("ALL");
            Session.Feed("35,0");
            other.Enter();
            Session.Enter();

            Assert.Equal(2, here);
            Assert.Equal(2, there);
            Assert.Equal(new[] { "here 1", "there 2", "here 1" }, added);
            Assert.Equal(0, CadCodeRun.Threads);
        }

        [Theory]
        [InlineData(true, "Expects a point or Last/Alpha")]
        [InlineData(false, "Expects a point or Last/Alpha/BEta")]
        public void GetEntityNamesItsKeywordsAtAWrongWord(bool appended, string expected)
        {
            var options = new PromptEntityOptions("\nPick: ") { AppendKeywordsToMessage = appended };
            options.Keywords.Add("Alpha");
            options.Keywords.Add("BEta");

            Assert.Contains(expected + "\n", Run(ed => ed.GetEntity(options), "zz", ""));
        }

        [Fact]
        public void GetNestedEntityNamesItsFirstKeywordAtAWrongWord()
        {
            var options = new PromptNestedEntityOptions("\nPick: ");
            options.Keywords.Add("Alpha");
            options.Keywords.Add("BEta");

            Assert.Contains("Expects a point or Alpha\n", Run(ed => ed.GetNestedEntity(options), "zz", ""));
        }

        [Fact]
        public void TheEventBeforeAQuestion_HasItsOptionsAndFilter()
        {
            var options = new PromptSelectionOptions();
            var seen = new List<PromptSelectionOptionsEventArgs>();

            Run(
                ed =>
                {
                    ed.PromptingForSelection += (s, e) => seen.Add(e);
                    ed.GetSelection(options);
                    ed.SelectAll();
                },
                "5,0",
                ""
            );

            Assert.Same(options, seen[0].Options);
            Assert.NotNull(seen[1].Options);
            Assert.All(seen, e => Assert.NotNull(e.Filter));
        }

        [Fact]
        public void SsgetXGivesPaperSpaceFirst()
        {
            // The line of paper space, colour 31, was made before the line of model space typed here.
            Type("LINE", "0,-28", "1,-28", "");

            PromptSelectionResult result = null;
            Run(ed => result = ed.SelectAll(Filter((0, "LINE"))));

            Assert.Equal("31", Name(result.Value.GetObjectIds()[0]));
        }
    }
}
