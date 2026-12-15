using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The low input and API guards of the verify of 2026-12-14 (E4-21 to E4-31): a wild-card pattern that cannot hang a search,
    /// numbers and points too large to measure, and calls of the API that name nothing or another drawing's space.
    /// </summary>
    public class InputGuardsTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void AWildcardWithARunOfStars_MatchesLikeOneStar()
        {
            Assert.False(CadWildcard.IsMatch(new string('a', 40), "****b", true));
            Assert.True(CadWildcard.IsMatch(new string('a', 40) + "b", "****b", true));
            Assert.True(CadWildcard.IsMatch("WALL-EXT", "W**L*-*T", true));
            Assert.True(CadWildcard.IsMatch("A*B", "A`**B", true));
            Assert.False(CadWildcard.IsMatch("AB", "A`**B", true));
            Assert.True(CadWildcard.IsMatch("AXB", "A*?*B", true));
        }

        [Fact]
        public void TwoPointsTooFarApartForADistance_AreRefusedAtTheDistancePrompt_AsAutoCADRefusesThem()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "RECTANG", "F");

            Run(session, P(-1e308, 0), P(1e308, 0));
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.True(session.IsRunning);

            Run(session, P(-1e308, 0), P(1e308, 0));
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.DoesNotContain(session.History, line => line.Contains("Parameter name"));

            Run(session, "5", P(0, 0), P(10, 10));
            DxfPolyline rectangle = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(rectangle.NumberOfVertices >= 4);
        }

        [Fact]
        public void FilletRadiusGivenByTwoPointsTooFarApart_IsRefused_NotRaisedAsAnArgumentError()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "FILLET", "R");

            Run(session, P(-1e308, 0), P(1e308, 0));

            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.DoesNotContain(session.History, line => line.Contains("Parameter name"));
            Assert.True(session.IsRunning);
        }

        [Fact]
        public void TheMidpointOfTwoPointsTooLarge_IsTakenAsTheMidpoint_NotOverflowed()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "M2P");

            Run(session, P(1.7e308, 0), P(1.7e308, 0));
            Assert.StartsWith("Specify next point", session.PromptText);
            Assert.DoesNotContain(session.History, line => line.Contains("Parameter name"));

            Run(session, "@10,0", Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(1.7e308, line.StartPoint.X, 1e295);
            Assert.False(double.IsInfinity(line.EndPoint.X) || double.IsNaN(line.EndPoint.X));
        }

        [Fact]
        public void ABisectorFromPointsTooFarFromTheVertex_IsRefused_AndTheCommandGoesOn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "XLINE", "B", P(-1e308, 0));

            Run(session, P(1e308, 0));
            Assert.Equal("Invalid point.", session.History.Last());
            Assert.Equal("Specify angle start point:", session.PromptText);

            Run(session, P(1e308, 100));
            Assert.Equal("Invalid point.", session.History.Last());

            Run(session, P(-1e308, 10), P(1e308, 0));
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.Equal("Specify angle end point:", session.PromptText);
            Assert.DoesNotContain(session.History, line => line.Contains("*Error*") || line.Contains("NaN"));
            Assert.True(session.IsRunning);
            Assert.Empty(All<DxfXline>(document.ModelSpace));
        }

        [Fact]
        public void AnOffsetDistanceGivenByTwoPointsTooFarApart_IsRefused_AndAskedAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "OFFSET");

            Run(session, P(-1e308, 0), P(1e308, 0));
            Assert.Equal("Requires numeric distance, two points, or option keyword.", session.History.Last());
            Assert.StartsWith("Specify offset distance", session.PromptText);
            Assert.True(session.IsRunning);
        }

        [Fact]
        public void EraseWithAHandleTwice_ErasesTheEntityOnce()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            string handle = line.Handle;

            CadEditPlan plan = CadEdits.Erase(new[] { handle, handle });
            CadEditResult result = document.ApplyEdit("ERASE", plan.Planned, plan.Write);

            Assert.True(result.Succeeded, result.Message);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.True(document.Undo());
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void SettingTheCurrentSpaceToAnotherLayout_LetsGoOfTheSelection()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            Run(Session(document), "-LAYOUT", "N", "Sheet1");
            CadSpace sheet = document.Spaces.First(s => !s.IsModel);
            document.Selection.Add(new[] { line.Handle });
            Assert.NotEmpty(document.Selection.Handles);

            document.CurrentSpace = sheet;

            Assert.Same(sheet, document.CurrentSpace);
            Assert.Empty(document.Selection.Handles);
        }

        [Fact]
        public void SettingTheCurrentSpaceToTheOneShown_KeepsTheSelection()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Selection.Add(new[] { line.Handle });

            document.CurrentSpace = document.CurrentSpace;

            Assert.NotEmpty(document.Selection.Handles);
        }

        [Fact]
        public void AppendingToTheSpaceOfAnotherDrawing_IsRefused_AndWritesNothingThere()
        {
            CadDocument first = Blank();
            CadDocument second = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));

            ArgumentException refused = null;

            first.ApplyEdit("TEST", Array.Empty<CadEditRecord>(), scope =>
            {
                try
                {
                    scope.Append(second.ModelSpace, line);
                }
                catch (ArgumentException exception)
                {
                    refused = exception;
                }
            });

            Assert.NotNull(refused);
            Assert.Empty(All<DxfLine>(second.ModelSpace));
            Assert.Empty(All<DxfLine>(first.ModelSpace));
        }

        [Fact]
        public void APropertySetOnHandlesThatNoLongerResolve_ChangesNothing()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            string clayer = document.Database.Clayer;

            CadEditResult result = CadPropertyEditor.Set(document, new[] { "FFFFFF" }, "Layer", "WALL");

            Assert.False(result.Succeeded);
            Assert.Equal(clayer, document.Database.Clayer);
        }
    }

    /// <summary>The wild-card timings of the verify of 2026-12-14 (E4-21), which run alone with the other timing tests.</summary>
    [Trait("Category", "Timing")]
    [Collection(ViewerSpeedCollection.Name)]
    public class WildcardSpeedTests
    {
        /// <summary>Twelve stars between a's against 70 a's with no b at the end: more paths than a machine walks in a lifetime.</summary>
        private static readonly string Endless = string.Concat(Enumerable.Repeat("*a", 12)) + "*b";

        /// <summary>Runs a call on its own thread and fails where it throws or has not ended in 20 seconds.</summary>
        private static void Ends(Action call)
        {
            Exception thrown = null;
            var worker = new Thread(() =>
            {
                try
                {
                    call();
                }
                catch (Exception e)
                {
                    thrown = e;
                }
            })
            {
                IsBackground = true,
            };
            worker.Start();

            Assert.True(worker.Join(TimeSpan.FromSeconds(20)), "the call did not end");
            Assert.Null(thrown);
        }

        [Fact]
        public void QuickSelectWithAWildcardThatBacktracksWithoutEnd_SelectsNothing_AndThrowsNothing()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = new string('a', 70) }
            );
            CadDocument document = CadDocument.From(database, "qs.dxf");
            IReadOnlyList<string> found = null;

            Ends(() =>
                found = new CadQuickSelect(document).Match(
                    "Line",
                    "Layer",
                    CadQuickSelectOperator.Wildcard,
                    Endless,
                    true,
                    Tolerance.Default
                )
            );

            Assert.Empty(found);
        }

        [Fact]
        public void MTextFindWithAWildcardThatBacktracksWithoutEnd_FindsNothing_AndThrowsNothing()
        {
            var editor = new CadMTextEditor(new string('a', 70), 2.5, "Arial");
            var options = new CadMTextFindOptions { UseWildcards = true };
            bool found = true;
            bool replaced = true;
            int count = -1;

            Ends(() =>
            {
                found = editor.FindNext(Endless, options);
                editor.SelectAll();
                replaced = editor.Replace(Endless, "x", options);
                count = editor.ReplaceAll(Endless, "x", options);
            });

            Assert.False(found);
            Assert.False(replaced);
            Assert.Equal(0, count);
            Assert.Equal(new string('a', 70), editor.Contents);
        }

        [Fact]
        public void FindReplaceWithAWildcardThatBacktracksWithoutEnd_ChangesNothing_AndThrowsNothing()
        {
            var database = new DxfDatabase("AC1027");
            var text = new DxfDBText
            {
                TextString = new string('a', 70),
                Height = 2.5,
                Position = new GeoPoint3(0, 0, 0),
            };
            database.ModelSpace.AppendEntity(text);
            CadDocument document = CadDocument.From(database, "replace.dxf");
            IReadOnlyList<CadFindResult> found = CadFind.Find(
                document,
                "aaa",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );
            Assert.Single(found);
            var options = new CadFindOptions { UseWildcards = true };
            CadEditResult one = null;
            CadEditResult all = null;

            Ends(() =>
            {
                one = CadFind.Replace(document, found[0], Endless, "x", options, 0, out _);
                all = CadFind.ReplaceAll(document, found, Endless, "x", options);
            });

            Assert.True(one.Succeeded);
            Assert.True(all.Succeeded);
            Assert.Equal(new string('a', 70), text.TextString);
        }

        [Fact]
        public void FindWithAWildcardThatBacktracksWithoutEnd_EndsWithTheTextsFoundBefore_NotAHang()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "b",
                    Height = 2.5,
                    Position = new GeoPoint3(0, 0, 0),
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = new string('a', 70),
                    Height = 2.5,
                    Position = new GeoPoint3(0, 10, 0),
                }
            );
            CadDocument document = CadDocument.From(database, "find.dxf");
            string pattern = string.Concat(Enumerable.Repeat("*a", 12)) + "*b";
            IReadOnlyList<CadFindResult> found = null;
            var worker = new Thread(() =>
                found = CadFind.Find(
                    document,
                    pattern,
                    new CadFindOptions { UseWildcards = true },
                    CadFindScope.EntireDrawing
                )
            )
            {
                IsBackground = true,
            };
            worker.Start();

            Assert.True(worker.Join(TimeSpan.FromSeconds(15)), "the search did not end");
            Assert.NotNull(found);
        }

        [Fact]
        public void AWildcardThatBacktracksWithoutEnd_IsNoMatchAfterTheTimeout_NotAHang()
        {
            // Twelve stars between a's against 70 a's with no b at the end: more paths than a machine walks in a lifetime.
            string pattern = string.Concat(Enumerable.Repeat("*a", 12)) + "*b";
            bool? matched = null;
            var worker = new Thread(() => matched = CadWildcard.IsMatch(new string('a', 70), pattern, true))
            {
                IsBackground = true,
            };
            worker.Start();

            Assert.True(worker.Join(TimeSpan.FromSeconds(15)), "the match did not end");
            Assert.False(matched);
        }

        [Fact]
        public void ARunOfStarsAgainstTwoHundredCharacters_IsMatchedAtOnce_NotInSeconds()
        {
            string text = new string('a', 200);
            var watch = Stopwatch.StartNew();

            for (int i = 0; i < 5; i++)
            {
                Assert.False(CadWildcard.IsMatch(text, "****b", true));
            }

            Assert.True(watch.ElapsedMilliseconds < 1000, "took " + watch.ElapsedMilliseconds + " ms");
        }
    }
}
