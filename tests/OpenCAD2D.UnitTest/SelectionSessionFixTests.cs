using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Selection session fixes for CMD-01 and CMD-04: ALL at "Select objects:" (and SELECTALL) leaving out frozen and
    /// viewport-frozen layers while keeping off, locked and HIDEOBJECTS entities as AutoCAD 2021 does, and every transparent
    /// command saving and restoring the outer selection gathering cleanly.
    /// </summary>
    public sealed class SelectionSessionFixTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void EraseAll_SkipsFrozenLayer_TakesOffAndHidden_AndLeavesLockedWithMessage()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Assert.True(CadLayerEditor.Add(document, "FROZEN_L").Succeeded);
            Assert.True(CadLayerEditor.Add(document, "OFF_L").Succeeded);
            Assert.True(CadLayerEditor.Add(document, "LOCKED_L").Succeeded);

            // Normal line on layer 0.
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string normal = All<DxfLine>(document.ModelSpace).Last().Handle;

            // Hidden (HIDEOBJECTS) line on layer 0.
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            string hidden = All<DxfLine>(document.ModelSpace).Last().Handle;

            // Line on FROZEN_L.
            Assert.True(CadLayerEditor.SetCurrent(document, "FROZEN_L").Succeeded);
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            string frozen = All<DxfLine>(document.ModelSpace).Last().Handle;

            // Line on OFF_L.
            Assert.True(CadLayerEditor.SetCurrent(document, "OFF_L").Succeeded);
            Run(session, "LINE", P(0, 30), P(10, 30), Enter);
            string off = All<DxfLine>(document.ModelSpace).Last().Handle;

            // Line on LOCKED_L.
            Assert.True(CadLayerEditor.SetCurrent(document, "LOCKED_L").Succeeded);
            Run(session, "LINE", P(0, 40), P(10, 40), Enter);
            string locked = All<DxfLine>(document.ModelSpace).Last().Handle;

            // Return current layer to 0, then freeze, turn off, lock and hide.
            Assert.True(CadLayerEditor.SetCurrent(document, "0").Succeeded);
            Assert.True(CadLayerEditor.SetFrozen(document, "FROZEN_L", true).Succeeded);
            Assert.True(CadLayerEditor.SetOn(document, "OFF_L", false).Succeeded);
            Assert.True(CadLayerEditor.SetLocked(document, "LOCKED_L", true).Succeeded);
            Run(session, "HIDEOBJECTS", new[] { hidden }, Enter);
            Assert.False(document.FindEntity(hidden).Visible);

            int before = session.History.Count;
            Run(session, "ERASE", "ALL", Enter);
            string[] said = session.History.Skip(before).ToArray();

            Assert.Contains("4 found", said);
            Assert.Contains("1 was on a locked layer.", said);
            Assert.NotNull(document.FindEntity(frozen));
            Assert.NotNull(document.FindEntity(locked));
            Assert.Null(document.FindEntity(normal));
            Assert.Null(document.FindEntity(off));
            Assert.Null(document.FindEntity(hidden));
        }

        [Fact]
        public void AllAndSelectAll_InActiveViewport_SkipViewportFrozenLayer_AndKeepLayerFrozenInOtherViewport()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            Assert.True(CadLayerEditor.SetCurrent(document, "DIM").Succeeded);
            Run(session, "LINE", P(0, 0), P(200, 100), Enter);
            string dimLine = All<DxfLine>(document.ModelSpace).Single().Handle;

            Assert.True(CadLayerEditor.SetCurrent(document, "0").Succeeded);
            Run(session, "RECTANG", P(0, 0), P(200, 100));
            string frame = All<DxfPolyline>(document.ModelSpace).Single().Handle;

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            Run(session, "MVIEW", P(10, 150), P(210, 250));
            string[] viewports = All<DxfViewport>(document.CurrentSpace)
                .Where(v => v.Number != 1)
                .Select(v => v.Handle)
                .ToArray();
            string first = viewports[0];
            string second = viewports[1];

            // Freeze DIM only in the first viewport.
            Assert.True(CadViewportLayerEditor.SetFrozen(document, new[] { first }, new[] { "DIM" }, true).Succeeded);
            Assert.True(document.EnterViewport(first));

            // SELECTALL in the first viewport skips the VP-frozen DIM line.
            Run(session, "SELECTALL");
            Assert.Equal("1 found", session.History.Last());
            Assert.Equal(new[] { frame }, document.Selection.Handles.ToArray());

            // Clear selection, then ERASE ALL in the first viewport skips the VP-frozen DIM line.
            document.Selection.Clear();
            Run(session, "ERASE", "ALL", Enter);
            Assert.Null(document.FindEntity(frame));
            Assert.NotNull(document.FindEntity(dimLine));

            // Undo and enter the second viewport (where DIM is not frozen): both objects are taken.
            Assert.True(document.Undo());
            Assert.NotNull(document.FindEntity(frame));
            Assert.True(document.EnterViewport(second));

            Run(session, "SELECTALL");
            Assert.Equal("2 found", session.History.Last());
            Assert.Equal(
                new[] { dimLine, frame }.OrderBy(h => h, StringComparer.Ordinal),
                document.Selection.Handles.OrderBy(h => h, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void SsgetX_StillFindsObjectsOnFrozenLayers()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Assert.True(CadLayerEditor.Add(document, "FROZEN_L").Succeeded);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "FROZEN_L").Succeeded);
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "0").Succeeded);
            Assert.True(CadLayerEditor.SetFrozen(document, "FROZEN_L", true).Succeeded);

            string count = LispEntityTests.Value(session, "(sslength (ssget \"X\"))");
            Assert.Equal("2", count);
        }

        [Fact]
        public void TransparentZoomObject_DuringMoveSelectObjects_DoesNotLeakOrEmptyOuterGathering()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            var view = new CadView(1000, 500);
            session.View = view;

            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 100), P(20, 100), Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "MOVE");
            session.FeedSelection(new[] { a });
            Assert.Equal(new[] { a }, session.Gathering);

            DisplayBox beforeZoom = view.VisibleBox;

            // Start transparent 'ZOOM Object while MOVE is gathering objects.
            Run(session, "'ZOOM", "O");
            Assert.True(session.IsTransparent);
            Assert.Equal("ZOOM", session.Current.Name);
            Assert.Equal(">>Select objects:", session.PromptText);
            Assert.Empty(session.Gathering);

            // Select only B for ZOOM Object and finish 'ZOOM: AutoCAD refuses transparent ZOOM Object without zooming.
            session.FeedSelection(new[] { b });
            Assert.Equal("1 found", session.History.Last());
            session.Enter();

            Assert.Equal("** Requires a regen, cannot be transparent.", session.History[session.History.Count - 2]);
            Assert.Equal("Resuming MOVE command.", session.History.Last());
            Assert.Equal(beforeZoom, view.VisibleBox);
            Assert.False(session.IsTransparent);
            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Equal(new[] { a }, session.Gathering);

            // Completing MOVE shifts A by (0, 25) and leaves B untouched.
            Run(session, Enter, "0,0", "0,25");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 25, 0), Entity<DxfLine>(document, a).StartPoint);
            Near(new GeoPoint3(0, 100, 0), Entity<DxfLine>(document, b).StartPoint);
        }

        [Fact]
        public void LispSsget_TypedAtMoveSelectObjects_AddsReturnedSetToOuterGathering_AndIsolatesLispSet()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 100), P(20, 100), Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "MOVE");
            session.FeedSelection(new[] { a });
            Assert.Equal(new[] { a }, session.Gathering);

            // AutoCAD 2021: (setq picked (ssget)) starts its own selection (only B), then feeds the returned
            // selection set back to MOVE's "Select objects:" prompt without duplicating the restored prompt line.
            int beforeLisp = session.History.Count;
            Run(session, "(setq picked (ssget))");
            Assert.Empty(session.Gathering);
            session.FeedSelection(new[] { b });
            session.Enter();

            string[] transcript = session.History.Skip(beforeLisp).ToArray();
            Assert.Equal(6, transcript.Length);
            Assert.Equal("Select objects: (setq picked (ssget))", transcript[0]);
            Assert.Equal("Select objects:", transcript[1]);
            Assert.Equal("1 found", transcript[2]);
            Assert.Equal("Select objects:", transcript[3]);
            Assert.StartsWith("<Selection set:", transcript[4]);
            Assert.Equal("1 found, 2 total", transcript[5]);

            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Equal(
                new[] { a, b }.OrderBy(h => h, StringComparer.Ordinal),
                session.Gathering.OrderBy(h => h, StringComparer.Ordinal)
            );

            // Completing MOVE shifts both A and B by (0, 25).
            Run(session, Enter, "0,0", "0,25");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 25, 0), Entity<DxfLine>(document, a).StartPoint);
            Near(new GeoPoint3(0, 125, 0), Entity<DxfLine>(document, b).StartPoint);

            // The LISP selection holds only B (not A).
            Assert.Equal("1", LispEntityTests.Value(session, "(sslength picked)"));
            Assert.Equal("\"" + b + "\"", LispEntityTests.Value(session, "(cdr (assoc 5 (entget (ssname picked 0))))"));
        }

        [Fact]
        public void LispSsgetReturningNil_TypedAtMoveSelectObjects_KeepsOuterGatheringOnly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 100), P(20, 100), Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "MOVE");
            session.FeedSelection(new[] { a });
            Run(session, "(progn (setq p2 (ssget)) nil)");
            Assert.Empty(session.Gathering);
            session.FeedSelection(new[] { b });
            session.Enter();

            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Equal(new[] { a }, session.Gathering);

            Run(session, Enter, "0,0", "0,25");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 25, 0), Entity<DxfLine>(document, a).StartPoint);
            Near(new GeoPoint3(0, 100, 0), Entity<DxfLine>(document, b).StartPoint);
            Assert.Equal("1", LispEntityTests.Value(session, "(sslength p2)"));
        }

        [Fact]
        public void LispSelectionSetAndEntityName_ReturnedAtMoveSelectObjects_AreAddedToGathering()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 100), P(20, 100), Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 200), P(20, 200), Enter);
            string c = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "MOVE");
            session.FeedSelection(new[] { a });
            Run(session, "(ssget \"_L\")");
            Assert.Equal(
                new[] { a, c }.OrderBy(h => h, StringComparer.Ordinal),
                session.Gathering.OrderBy(h => h, StringComparer.Ordinal)
            );
            Run(session, "(entnext (entnext))");
            Assert.Equal(
                new[] { a, b, c }.OrderBy(h => h, StringComparer.Ordinal),
                session.Gathering.OrderBy(h => h, StringComparer.Ordinal)
            );

            Run(session, Enter, "0,0", "0,10");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 10, 0), Entity<DxfLine>(document, a).StartPoint);
            Near(new GeoPoint3(0, 110, 0), Entity<DxfLine>(document, b).StartPoint);
            Near(new GeoPoint3(0, 210, 0), Entity<DxfLine>(document, c).StartPoint);
        }

        [Fact]
        public void LispSelectionSet_TypedAtOffsetSingleObjectPrompt_TakesTheLastObjectOfTheSet_MatchingAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);

            // AutoCAD 2021 (offset_ssget.log): OFFSET 5 -> (ssget "_L") -> 0,25 offsets the last line (y=20) to y=25.
            Run(session, "OFFSET", "5");
            int beforeOffsetLisp = session.History.Count;
            Run(session, "(ssget \"_L\")");
            string[] offsetTranscript = session.History.Skip(beforeOffsetLisp).ToArray();
            Assert.Equal(2, offsetTranscript.Length);
            Assert.Equal("Select object to offset or [Exit/Undo] <Exit>: (ssget \"_L\")", offsetTranscript[0]);
            Assert.StartsWith("<Selection set:", offsetTranscript[1]);
            Assert.Equal("Specify point on side to offset or [Exit/Multiple/Undo] <Exit>:", session.PromptText);
            Run(session, P(0, 25), Enter);
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 25, 0), All<DxfLine>(document.ModelSpace).Last().StartPoint);

            // AutoCAD 2021 (offset_ssget.log): OFFSET 3 -> (ssget "_X") -> 0,5 offsets the line at y=0 to y=3.
            Run(session, "OFFSET", "3", "(ssget \"_X\")", P(0, 5), Enter);
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 3, 0), All<DxfLine>(document.ModelSpace).Last().StartPoint);
        }

        [Fact]
        public void ASelectionSetTypedAtOffset_TakesItsLastObject_WhicheverOrderItWasBuiltIn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "(setq e1 (entlast))");
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            Run(session, "(setq e2 (entlast))");

            // AutoCAD 2021 (offset_order: OFF_SS12_Y=17.0, OFF_SS21_Y=4.0): a set built e1 then e2 offsets e2, a set built
            // e2 then e1 offsets e1.
            Run(session, "OFFSET", "3", "(ssadd e2 (ssadd e1))", P(0, 5), Enter);
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 17, 0), All<DxfLine>(document.ModelSpace).Last().StartPoint);

            Run(session, "OFFSET", "4", "(ssadd e1 (ssadd e2))", P(0, 5), Enter);
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 4, 0), All<DxfLine>(document.ModelSpace).Last().StartPoint);
        }

        [Fact]
        public void EscapeDuringLispSsget_AtMoveSelectObjects_CancelsLispAndRestoresOuterGathering()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 100), P(20, 100), Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "MOVE");
            session.FeedSelection(new[] { a });
            Run(session, "(ssget)");
            Assert.Empty(session.Gathering);
            session.FeedSelection(new[] { b });
            Assert.Equal(new[] { b }, session.Gathering);

            // Esc cancels (ssget) with Function cancelled and restores MOVE with only A gathered.
            session.Escape();
            Assert.False(session.Lisp.IsWaiting);
            Assert.Contains("; error: Function cancelled", session.History);
            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Equal(new[] { a }, session.Gathering);

            Run(session, Enter, "0,0", "0,25");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 25, 0), Entity<DxfLine>(document, a).StartPoint);
            Near(new GeoPoint3(0, 100, 0), Entity<DxfLine>(document, b).StartPoint);
        }

        [Fact]
        public void NestedHostZoomObject_ZoomsToSelectedObject_NotRefusedAsTransparent()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            var view = new CadView(1000, 500);
            session.View = view;

            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(500, 500), P(520, 500), Enter);
            view.ZoomTo(new DisplayBox(0, 0, 1000, 1000));
            DisplayBox beforeZoom = view.VisibleBox;

            // A host command waiting at ForWaiting nests ZOOM via BeginNested (as Remote tools do).
            IEnumerable<CadPrompt> HostBody(CadCommandContext c)
            {
                yield return CadPrompt.ForWaiting("Waiting");
            }

            var host = new CadCommand("HOSTWAIT", HostBody);
            session.Begin(host);
            Assert.True(session.BeginNested(host, session.Registry.Find("ZOOM")));
            Assert.True(session.IsTransparent);
            Assert.True(session.IsNested);

            Run(session, "O");
            session.FeedSelection(new[] { a });
            session.Enter();

            Assert.DoesNotContain("** Requires a regen, cannot be transparent.", session.History);
            Assert.NotEqual(beforeZoom, view.VisibleBox);
            Assert.True(view.VisibleBox.Width < 100.0);
            Assert.False(session.IsNested);
            Assert.Equal("HOSTWAIT", session.Current.Name);
            session.Escape();
        }

        [Fact]
        public void TransparentZoomObject_DuringEraseSelectObjects_PreservesSelectionUndoSteps()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.View = new CadView(1000, 500);

            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 100), P(20, 100), Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "ERASE");
            session.FeedSelection(new[] { a });
            session.FeedSelection(new[] { b });
            Assert.Equal(
                new[] { a, b }.OrderBy(h => h, StringComparer.Ordinal),
                session.Gathering.OrderBy(h => h, StringComparer.Ordinal)
            );

            Run(session, "'ZOOM", "O");
            session.FeedSelection(new[] { a });
            session.Enter();

            Assert.Equal("ERASE", session.Current.Name);
            Assert.Equal(
                new[] { a, b }.OrderBy(h => h, StringComparer.Ordinal),
                session.Gathering.OrderBy(h => h, StringComparer.Ordinal)
            );

            // Undo at ERASE's "Select objects:" removes only B (the last step before 'ZOOM).
            Run(session, "U");
            Assert.Equal(new[] { a }, session.Gathering);

            Run(session, Enter);
            Assert.Null(document.FindEntity(a));
            Assert.NotNull(document.FindEntity(b));
        }
    }
}
