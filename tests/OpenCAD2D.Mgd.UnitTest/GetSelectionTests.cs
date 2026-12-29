using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// GetSelection as AutoCAD 2021 answers it, measured in accoreconsole with the same source and the same answers.
    /// </summary>
    [Collection("tool threads")]
    public sealed class GetSelectionTests : SelectionDrawing
    {
        [Theory]
        [InlineData("4 3 1", "W|-2,-2|45,35|")]
        [InlineData("10 4 3 2 1", "C|5,-5|31,35|")]
        [InlineData("4 3 2 1", "WP|-5,-5|45,-5|45,35|-5,35||")]
        [InlineData("10 4 3 2 1", "CP|5,-5|31,-5|31,35|5,35||")]
        [InlineData("30", "L|")]
        [InlineData("31 30 10 9 8 7 5 4 3 2 1", "ALL|")]
        [InlineData("4 3 1", "-2,-2|45,35|")]
        [InlineData("4 3 2 1", "45,35|-2,-2|")]
        [InlineData("2", "5,0|23,0|R|5,0|")]
        [InlineData("1 2", "M|5,0|23,0||")]
        [InlineData("Error", "")]
        [InlineData("Error", "100,100|101,101|")]
        [InlineData("Error", "5,0|R|ALL|")]
        [InlineData("1", "xyz|5,0|")]
        [InlineData("1", "SI|5,0")]
        public void EveryWayOfAnswering(string expected, string answers)
        {
            Assert.Equal(expected, Choose(ed => ed.GetSelection(), answers.Split('|')));
        }

        [Fact]
        public void TheSetSaysHowEachWasTaken()
        {
            PromptSelectionResult result = null;
            Run(ed => result = ed.GetSelection(), "5,0", "W", "28,-2", "45,2", "F", "20,-5", "20,5", "", "L", "");

            SelectedObject[] taken = result.Value.Cast<SelectedObject>().ToArray();
            Assert.Equal(
                new[]
                {
                    SelectionMethod.PickPoint,
                    SelectionMethod.Window,
                    SelectionMethod.Fence,
                    SelectionMethod.NonGraphical,
                },
                taken.Select(o => o.SelectionMethod)
            );
            var picked = Assert.IsType<PickPointSelectedObject>(taken[0]);
            Assert.Equal(At(5, 0), picked.PickPoint.PointOnLine);
            Assert.Equal(PickPointKind.InfiniteLine, picked.PickPoint.Kind);
            Assert.Equal(4, Assert.IsType<CrossingOrWindowSelectedObject>(taken[1]).GetPickPoints().Length);
            Assert.Equal(2, Assert.IsType<FenceSelectedObject>(taken[2]).GetIntersectionPoints().Length);
            Assert.Null(taken[0].GetSubentities());
            Assert.Null(taken[0].OptionalDetails);
            Assert.Equal("(OK,", result.ToString().Substring(0, 4));
        }

        [Fact]
        public void TheWordsAreThoseOfTheQuestion_AndOfTheCommandLine()
        {
            string said = Run(
                ed =>
                    ed.GetSelection(
                        new PromptSelectionOptions
                        {
                            MessageForAdding = "\nPick frames: ",
                            MessageForRemoval = "\nDrop frames: ",
                        }
                    ),
                "5,0",
                "R",
                "5,0",
                ""
            );

            Assert.Contains("Pick frames: 5,0\n1 found", said);
            Assert.Contains("Drop frames: 5,0\n1 found, 1 removed, 0 total", said);
        }

        [Fact]
        public void SingleOnly_EndsAtTheFirstPickOrWindow_AndListsItsOptions()
        {
            var options = new PromptSelectionOptions { SingleOnly = true };

            Assert.Equal("1", Choose(ed => ed.GetSelection(options), "5,0"));
            Assert.Equal("4 3 1", Choose(ed => ed.GetSelection(options), "-2,-2", "45,35"));
            Assert.Equal("Error", Choose(ed => ed.GetSelection(options), "100,100", "101,101"));
            string said = Run(ed => ed.GetSelection(options), "R", "5,0");
            Assert.Contains(
                "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Previous/AUto",
                said
            );
            Assert.DoesNotContain("found", said);
        }

        [Fact]
        public void Duplicates_AreKeptAndCounted()
        {
            var options = new PromptSelectionOptions { AllowDuplicates = true };

            Assert.Equal("1 1", Choose(ed => ed.GetSelection(options), "5,0", "5,0", ""));
            string said = Run(ed => ed.GetSelection(options), "5,0", "5,0", "R", "5,0", "");
            Assert.Contains("1 found (1 duplicate), 2 total", said);
            Assert.Contains("1 found, 1 removed, 1 total", said);
            Assert.Equal("1", Choose(ed => ed.GetSelection(), "5,0", "5,0", ""));
        }

        [Fact]
        public void LockedLayers_PaperSpaceAndOtherSpaces_AreLeftOutAsAsked()
        {
            var locked = new PromptSelectionOptions { RejectObjectsOnLockedLayers = true };
            var current = new PromptSelectionOptions { RejectObjectsFromNonCurrentSpace = true };

            string said = Run(ed => ed.GetSelection(locked), "ALL", "");
            Assert.Contains("11 found\n1 was on a locked layer.", said);
            Assert.Equal("31 30 10 9 8 7 5 3 2 1", Choose(ed => ed.GetSelection(locked), "ALL", ""));
            Assert.Equal("Error", Choose(ed => ed.GetSelection(locked), "5,10", ""));
            said = Run(ed => ed.GetSelection(current), "ALL", "");
            Assert.Contains("11 found\n1 was not in current space.", said);
            Assert.Equal("30 10 9 8 7 5 4 3 2 1", Choose(ed => ed.GetSelection(current), "ALL", ""));
        }

        [Fact]
        public void EverythingInTheAperture_AndOptionalDetails()
        {
            var aperture = new PromptSelectionOptions { SelectEverythingInAperture = true };
            Assert.Equal("10", Choose(ed => ed.GetSelection(), "5,-10", ""));
            Assert.Equal("10 9", Choose(ed => ed.GetSelection(aperture), "5,-10", ""));

            PromptSelectionResult inside = null;
            Run(
                ed => inside = ed.GetSelection(new PromptSelectionOptions { PrepareOptionalDetails = true }),
                "52,0",
                ""
            );
            Assert.Equal("11", Names(inside));
            Assert.Equal("7", Names(inside.Value[0].OptionalDetails.GetContainers()));
            Assert.Equal(50, inside.Value[0].OptionalDetails.Transform.ToArray()[3]);
        }

        [Fact]
        public void AFilter_KeepsItsObjects_AndABadOneAsksNothing()
        {
            SelectionFilter lines = Filter((0, "LINE"));

            Assert.Equal("31 10 9 5 4 3 1", Choose(ed => ed.GetSelection(lines), "ALL", ""));
            Assert.Equal("Error", Choose(ed => ed.GetSelection(lines), "23,0", ""));
            string said = Run(ed => ed.GetSelection(Filter((-4, "<OR"), (0, "LINE"))));
            Assert.DoesNotContain("Select objects", said);
        }

        [Fact]
        public void Keywords_GoToTheirHandlers_BeforeTheOptions()
        {
            var said = new List<string>();
            var options = new PromptSelectionOptions { MessageForAdding = "\nPick or [Alpha/BEta]: " };
            options.SetKeywords("[Alpha/BEta]", "Alpha Beta");
            options.KeywordInput += (s, e) => said.Add("keyword " + e.Input);
            options.UnknownInput += (s, e) => said.Add("unknown " + e.Input);

            string history = "";
            PromptSelectionResult result = null;
            history = Run(ed => result = ed.GetSelection(options), "al", "be", "_Beta", "zzz", "5,0", "");

            Assert.Equal(new[] { "keyword Alpha", "keyword Beta", "keyword Beta", "unknown zzz" }, said);
            Assert.Equal("1", Names(result));
            Assert.DoesNotContain("Invalid", history);
        }

        [Fact]
        public void AHandlerAddsObjects_OrSaysWhyNot()
        {
            var options = new PromptSelectionOptions();
            options.SetKeywords("[Alpha/BEta]", "Alpha Beta");
            options.UnknownInput += (s, e) => e.SetErrorMessage("No such thing.");
            ObjectId[] lines = null;
            options.KeywordInput += (s, e) =>
            {
                if (e.Input == "Alpha")
                {
                    e.AddObjects(lines);
                }
                else
                {
                    e.SetErrorMessage("\nNot that one.");
                }
            };

            PromptSelectionResult result = null;
            string said = Run(
                ed =>
                {
                    lines = ed.SelectAll(Filter((0, "LINE"))).Value.GetObjectIds();
                    result = ed.GetSelection(options);
                },
                "Alpha",
                "Beta",
                "err",
                ""
            );

            Assert.Equal("31 10 9 6 5 4 3 1", Names(result));
            Assert.All(result.Value.Cast<SelectedObject>(), o =>
                Assert.Equal(SelectionMethod.Unavailable, o.SelectionMethod)
            );
            Assert.Contains("Alpha\n8 found", said);
            Assert.Contains("Beta\nNot that one.", said);
            Assert.Contains("err\nNo such thing.\n*Invalid selection*\nExpects a point or Window", said);
        }

        [Fact]
        public void AHandlerThatThrows_EndsTheSelection_AndLeavesThePreviousSet()
        {
            var options = new PromptSelectionOptions();
            options.SetKeywords("[Alpha]", "Alpha");
            options.KeywordInput += (s, e) => throw new InvalidOperationException("thrown by the handler");

            Run(ed => ed.GetSelection(), "35,0", "");
            Run(
                ed =>
                {
                    Exception thrown = Assert.Throws<InvalidOperationException>(() => ed.GetSelection(options));
                    Assert.Equal("thrown by the handler", thrown.Message);

                    // AutoCAD 2021: the set of the selection before, not what was gathered when the handler threw.
                    Assert.Equal("3", Names(ed.SelectPrevious()));
                },
                "5,0",
                "Alpha"
            );
        }

        [Theory]
        [InlineData(
            "LastAllGroupPrevious",
            "Expects a point or Window/Crossing/BOX/Fence/WPolygon/CPolygon/Add/Remove/Multiple/Undo/AUto/SIngle"
        )]
        [InlineData(
            "PickImplied",
            "Valid keywords: Window/Last/Crossing/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/SIngle"
        )]
        [InlineData(
            "WindowWPolygon",
            "Expects a point or Last/Crossing/ALL/Fence/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/SIngle"
        )]
        [InlineData(
            "AddRemove",
            "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Multiple/Previous/Undo/AUto/SIngle"
        )]
        public void KeywordsTakenAway_AreNotTaken(string taken, string listed)
        {
            var options = new PromptSelectionOptions();
            options.RemoveKeywordsFromFullList(Enum.Parse<SubtractedKeywords>(taken));

            Assert.Contains("*Invalid selection*\n" + listed, Run(ed => ed.GetSelection(options), "zz", ""));
        }

        [Theory]
        [InlineData("All", "Valid keywords: ALL/Add/Remove/Undo/SIngle")]
        [InlineData("LastAllPrevious", "Valid keywords: Last/ALL/Add/Remove/Previous/Undo/SIngle")]
        [InlineData("PickImplied", "Expects a point or Add/Remove/Undo/SIngle")]
        public void KeywordsAddedToTheMinimalList_AreTheOnlyOnes(string added, string listed)
        {
            var options = new PromptSelectionOptions();
            options.AddKeywordsToMinimalList(Enum.Parse<AddedKeywords>(added));

            Assert.Contains("*Invalid selection*\n" + listed, Run(ed => ed.GetSelection(options), "zz", ""));
        }

        [Theory]
        [InlineData("")]
        [InlineData("5,0|")]
        [InlineData("W|")]
        [InlineData("5,0|R|")]
        public void Esc_GivesCancel_AtEveryPrompt_AndTheCommandGoesOn(string before)
        {
            string[] lines = (before.Length == 0 ? Tool.Esc : before + Tool.Esc).Split('|');
            bool went = false;

            string status = Choose(
                ed =>
                {
                    PromptSelectionResult result = ed.GetSelection();
                    went = true;
                    return result;
                },
                lines
            );

            Assert.Equal("Cancel", status);
            Assert.True(went);
        }

        [Fact]
        public void AWindowDraggedOnTheCanvas_IsTaken()
        {
            PromptSelectionResult result = null;
            string[] handles = null;
            Run(ed =>
                handles = ed.SelectWindow(At(-2, -2), At(45, 35))
                    .Value.GetObjectIds()
                    .Select(i => i.Handle.ToString())
                    .ToArray()
            );
            Session.Registry.Add(
                new CadCommand("QD", c => CadCodeRun.Body(c, () => result = Document.Editor.GetSelection()))
            );

            Session.Feed("QD");
            Session.FeedSelection(handles, new DisplayBox(-2, -2, 45, 35), crossing: false);
            Session.Enter();

            Assert.Equal(
                Names(handles.Select(h => Db.GetObjectId(false, new Handle(Convert.ToInt64(h, 16)), 0))),
                Names(result)
            );
            Assert.All(result.Value.Cast<SelectedObject>(), o =>
                Assert.Equal(SelectionMethod.Window, o.SelectionMethod)
            );
        }

        [Fact]
        public void InTheWindowsLoop_TheHandlersRunOnItsThread()
        {
            PromptSelectionResult result = null;
            PromptSelectionResult escaped = null;
            int window = 0;
            int handled = 0;
            int added = 0;
            CadCommandSession session = null;
            ApplicationServices.Document document = null;

            WindowTests.InWindow(
                () =>
                {
                    window = Environment.CurrentManagedThreadId;
                    session = Tool.Session();
                    document = new ApplicationServices.Document(session);
                    HostApplicationServices.ActiveDocument = () => session.Document;
                    HostApplicationServices.SessionOf = d => session;
                    session.Feed("(entmake '((0 . \"LINE\") (62 . 1) (10 0 0 0) (11 10 0 0)))");
                    var options = new PromptSelectionOptions();
                    options.SetKeywords("[Alpha]", "Alpha");
                    options.KeywordInput += (s, e) => handled = Environment.CurrentManagedThreadId;
                    document.Editor.SelectionAdded += (s, e) => added = Environment.CurrentManagedThreadId;
                    session.Registry.Add(new CadCommand("QW", c => CadCodeRun.Body(c, () =>
                            {
                                result = document.Editor.GetSelection(options);
                                escaped = document.Editor.GetSelection();
                            })));
                    session.Feed("QW");
                },
                () => session.Feed("Alpha"),
                () => session.Feed("5,0"),
                () => session.Enter(),
                () => session.Feed("R"),
                () => session.Escape(),
                () => Assert.False(session.IsRunning)
            );

            Assert.Equal(PromptStatus.OK, result.Status);
            Assert.Equal(PromptStatus.Cancel, escaped.Status);
            Assert.Equal(window, handled);
            Assert.Equal(window, added);
        }

        [Fact]
        public void UsePickSet_TakesWhatWasSelected_AndOtherCommandsLetItGo()
        {
            string[] handles = null;
            Run(ed =>
                handles = ed.SelectAll(Filter((0, "LINE")))
                    .Value.GetObjectIds()
                    .Select(i => i.Handle.ToString())
                    .ToArray()
            );

            Session.Document.Selection.Set(handles);
            PromptSelectionResult implied = null;
            PromptSelectionResult taken = null;
            PromptSelectionResult after = null;
            string said = RunAs("QU", ed =>
            {
                implied = ed.SelectImplied();
                taken = ed.GetSelection();
                after = ed.SelectImplied();
            });

            Assert.Equal(8, implied.Value.Count);
            Assert.Equal(8, taken.Value.Count);
            Assert.Contains("8 found", said);
            Assert.Equal(PromptStatus.Error, after.Status);
        }

        [Fact]
        public void WhatIsRefusedOfTheSelected_SaysNoneFound_AndTheFirstTakenEnds()
        {
            Run(ed => ed.SetImpliedSelection(ed.SelectAll(Filter((0, "CIRCLE"))).Value.GetObjectIds()));

            PromptSelectionResult result = null;
            string said = RunAs("QU", ed => result = ed.GetSelection(Filter((0, "LINE"))), "5,0");

            Assert.Contains("0 found", said);
            Assert.Equal("1", Names(result));
        }

        [Fact]
        public void TheEvents_AreRaisedInTheirOrder_AndCanChangeTheSelection()
        {
            var log = new List<string>();
            PromptSelectionResult result = null;

            Run(
                ed =>
                {
                    ed.PromptingForSelection += (s, e) => log.Add("prompting " + e.GetPoints().Length);
                    ed.SelectionAdded += (s, e) =>
                        log.Add("added " + Names(e.AddedObjects.GetObjectIds()) + " to " + e.Selection.Count);
                    ed.SelectionRemoved += (s, e) => log.Add("removed " + Names(e.RemovedObjects.GetObjectIds()));
                    ed.PromptForSelectionEnding += (s, e) =>
                    {
                        log.Add("ending " + Names(e.Selection.GetObjectIds()));
                        e.Remove(0);
                    };
                    ed.PromptedForSelection += (s, e) => log.Add("prompted " + Names(e.Result));
                    result = ed.GetSelection();
                },
                "W",
                "-2,-2",
                "45,35",
                "R",
                "5,0",
                ""
            );

            Assert.Equal(new[] { "prompting 0", "added 4 3 1 to 0", "removed 1", "ending 4 3", "prompted 3" }, log);
            Assert.Equal("3", Names(result));
        }

        [Fact]
        public void LispsCommandFunction_AnswersTheQuestion()
        {
            PromptSelectionResult result = null;
            Session.Registry.Add(
                new CadCommand("QL", c => CadCodeRun.Body(c, () => result = Document.Editor.GetSelection()))
            );

            Type("(command \"QL\" \"W\" '(-2 -2) '(45 35) \"\")");

            Assert.Equal("4 3 1", Names(result));
            Assert.False(Session.IsRunning);

            Type("(command \"QL\" (ssget \"_X\" '((62 . 1))) \"\")");

            Assert.Equal("1", Names(result));
            Assert.Equal(SelectionMethod.Unavailable, result.Value[0].SelectionMethod);
        }
    }
}
