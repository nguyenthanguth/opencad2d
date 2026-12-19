using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public sealed class UcsAuditFixesTests
    {
        private static void RunUcsman(CadCommandSession session, Action<CadUcsDialogRequest> answer)
        {
            EventHandler<CadUiRequestEventArgs> handler = null;
            handler = (sender, e) =>
            {
                if (e.Name == "UCSMAN" && e.Payload is CadUcsDialogRequest request)
                {
                    e.Handled = true;
                    answer(request);
                }
            };
            session.UiRequested += handler;

            try
            {
                Run(session, "UCSMAN");
            }
            finally
            {
                session.UiRequested -= handler;
            }
        }

        [Fact]
        public void UcsFlags_ModifiedStateMatchesAutoCadAndUndoRestoresWithDrawingEdit()
        {
            // (1a) UCSVP is stored per viewport in the drawing and undoable, but set alone leaves a clean drawing unmodified (AutoCAD 2021: DBMOD=0).
            CadDocument vpDoc = CadDocument.From(CadTemplate.CreateMetric(), "vp.dxf");
            CadCommandSession vpSession = Session(vpDoc);
            RunUcsman(vpSession, r =>
            {
                r.SaveWithViewport = false;
                r.Action = CadDialogAction.Ok;
            });
            Assert.False(vpDoc.Ucs.SaveWithViewport);
            Assert.False(vpDoc.IsModified);
            Run(vpSession, "U");
            Assert.True(vpDoc.Ucs.SaveWithViewport);
            Assert.False(vpDoc.IsModified);
            Assert.False(vpDoc.CanUndo);

            // (1b) UCSSELECTMODE alone leaves a clean drawing unmodified (NotSaved, AutoCAD 2021: DBMOD=0).
            CadDocument smDoc = CadDocument.From(CadTemplate.CreateMetric(), "sm.dxf");
            CadCommandSession smSession = Session(smDoc);
            RunUcsman(smSession, r =>
            {
                r.IconSelectable = false;
                r.Action = CadDialogAction.Ok;
            });
            Assert.False(smDoc.Ucs.IconSelectable);
            Assert.False(smDoc.IsModified);
            Run(smSession, "U");
            Assert.True(smDoc.Ucs.IconSelectable);
            Assert.False(smDoc.IsModified);

            // (1c) UCSFOLLOW marks a clean drawing modified (AutoCAD 2021: DBMOD=4), and U restores it.
            CadDocument followDoc = CadDocument.From(CadTemplate.CreateMetric(), "follow.dxf");
            CadCommandSession followSession = Session(followDoc);
            RunUcsman(followSession, r =>
            {
                r.FollowToPlan = true;
                r.Action = CadDialogAction.Ok;
            });
            Assert.True(followDoc.Ucs.FollowToPlan);
            Assert.True(followDoc.IsModified);
            Run(followSession, "U");
            Assert.False(followDoc.Ucs.FollowToPlan);
            Assert.False(followDoc.CanUndo);

            // (2) Combined with drawing edit (LINE + UCSMAN + UNDO 2): all 3 flags must be restored on undo.
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "undo.dxf");
            CadCommandSession session = Session(doc);
            Run(session, "LINE", "0,0", "10,0", "");

            RunUcsman(session, r =>
            {
                r.FollowToPlan = true;
                r.SaveWithViewport = false;
                r.IconSelectable = false;
                r.Action = CadDialogAction.Ok;
            });

            Assert.True(doc.Ucs.FollowToPlan);
            Assert.False(doc.Ucs.SaveWithViewport);
            Assert.False(doc.Ucs.IconSelectable);

            Run(session, "UNDO", "2");

            Assert.False(doc.Ucs.FollowToPlan);
            Assert.True(doc.Ucs.SaveWithViewport);
            Assert.True(doc.Ucs.IconSelectable);
        }

        [Fact]
        public void UcsViewportFlags_ModifiedStateAndUndoAcrossSetvarTransparentSetvarAndLisp()
        {
            // UCSFOLLOW and UCSVP are kept per viewport in the drawing; UCSSELECTMODE is kept by the app (AutoCAD Registry).
            CadDocument storageDoc = CadDocument.From(CadTemplate.CreateMetric(), "storage.dxf");
            CadCommandSession storageSession = Session(storageDoc);
            CadSystemVariable followVar = storageSession.Registry.FindVariable("UCSFOLLOW");
            CadSystemVariable vpVar = storageSession.Registry.FindVariable("UCSVP");
            CadSystemVariable selectVar = storageSession.Registry.FindVariable("UCSSELECTMODE");
            Assert.NotNull(followVar);
            Assert.NotNull(vpVar);
            Assert.NotNull(selectVar);
            Assert.Equal(CadVariableStorage.Drawing, followVar.Storage);
            Assert.Equal(CadVariableStorage.Drawing, vpVar.Storage);
            Assert.Equal(CadVariableStorage.App, selectVar.Storage);

            // (1) SETVAR UCSFOLLOW 1 marks clean drawing modified as one undo step and U restores it; no-op 0 leaves it clean.
            CadDocument setvarDoc = CadDocument.From(CadTemplate.CreateMetric(), "setvar.dxf");
            CadCommandSession setvarSession = Session(setvarDoc);
            Run(setvarSession, "SETVAR", "UCSFOLLOW", "0");
            Assert.False(setvarDoc.Ucs.FollowToPlan);
            Assert.False(setvarDoc.IsModified);
            Run(setvarSession, "SETVAR", "UCSFOLLOW", "1");
            Assert.True(setvarDoc.Ucs.FollowToPlan);
            Assert.True(setvarDoc.IsModified);
            Assert.Equal("SETVAR", setvarDoc.NextUndo.Name);
            Run(setvarSession, "U");
            Assert.False(setvarDoc.Ucs.FollowToPlan);
            UndoSteps.AssertNoEdit(setvarDoc);

            // (2) Transparent 'SETVAR during LINE marks clean drawing modified and U restores it.
            CadDocument transDoc = CadDocument.From(CadTemplate.CreateMetric(), "trans.dxf");
            CadCommandSession transSession = Session(transDoc);
            Run(transSession, "LINE", "0,0", "'SETVAR", "UCSFOLLOW", "1", Esc);
            Assert.True(transDoc.Ucs.FollowToPlan);
            Assert.True(transDoc.IsModified);
            Run(transSession, "U");
            Assert.False(transDoc.Ucs.FollowToPlan);
            UndoSteps.AssertNoEdit(transDoc);

            // (3) AutoLISP (setvar "UCSFOLLOW" 1) marks clean drawing modified and U restores it.
            CadDocument lispDoc = CadDocument.From(CadTemplate.CreateMetric(), "lisp.dxf");
            CadCommandSession lispSession = Session(lispDoc);
            Run(lispSession, "(setvar \"UCSFOLLOW\" 0)");
            Assert.False(lispDoc.Ucs.FollowToPlan);
            Assert.False(lispDoc.IsModified);
            Run(lispSession, "(setvar \"UCSFOLLOW\" 1)");
            Assert.True(lispDoc.Ucs.FollowToPlan);
            Assert.True(lispDoc.IsModified);
            Run(lispSession, "U");
            Assert.False(lispDoc.Ucs.FollowToPlan);
            UndoSteps.AssertNoEdit(lispDoc);

            // (4) UCSVP set alone leaves a clean drawing unmodified across SETVAR, 'SETVAR and AutoLISP (AutoCAD 2021: DBMOD=0), while U restores it.
            CadDocument vpDoc = CadDocument.From(CadTemplate.CreateMetric(), "vp-vars.dxf");
            CadCommandSession vpSession = Session(vpDoc);
            Run(vpSession, "SETVAR", "UCSVP", "0");
            Assert.False(vpDoc.Ucs.SaveWithViewport);
            Assert.False(vpDoc.IsModified);
            Run(vpSession, "U");
            Assert.True(vpDoc.Ucs.SaveWithViewport);
            Assert.False(vpDoc.IsModified);
            UndoSteps.AssertNoEdit(vpDoc);

            CadDocument vpTransDoc = CadDocument.From(CadTemplate.CreateMetric(), "vp-trans.dxf");
            CadCommandSession vpTransSession = Session(vpTransDoc);
            Run(vpTransSession, "LINE", "0,0", "'SETVAR", "UCSVP", "0", Esc);
            Assert.False(vpTransDoc.Ucs.SaveWithViewport);
            Assert.False(vpTransDoc.IsModified);
            Run(vpTransSession, "U");
            Assert.True(vpTransDoc.Ucs.SaveWithViewport);
            Assert.False(vpTransDoc.IsModified);
            UndoSteps.AssertNoEdit(vpTransDoc);

            // Completed LINE with transparent 'SETVAR UCSVP 0 inside it: one U undoes both the line and UCSVP.
            CadDocument vpGroupDoc = CadDocument.From(CadTemplate.CreateMetric(), "vp-group.dxf");
            CadCommandSession vpGroupSession = Session(vpGroupDoc);
            Run(vpGroupSession, "LINE", "0,0", "'SETVAR", "UCSVP", "0", "10,0", Enter);
            Assert.False(vpGroupDoc.Ucs.SaveWithViewport);
            Assert.True(vpGroupDoc.IsModified);
            Assert.Single(All<DxfLine>(vpGroupDoc.ModelSpace));
            Run(vpGroupSession, "U");
            Assert.True(vpGroupDoc.Ucs.SaveWithViewport);
            Assert.Empty(All<DxfLine>(vpGroupDoc.ModelSpace));
            UndoSteps.AssertNoEdit(vpGroupDoc);

            CadDocument vpLispDoc = CadDocument.From(CadTemplate.CreateMetric(), "vp-lisp.dxf");
            CadCommandSession vpLispSession = Session(vpLispDoc);
            Run(vpLispSession, "(setvar \"UCSVP\" 0)");
            Assert.False(vpLispDoc.Ucs.SaveWithViewport);
            Assert.False(vpLispDoc.IsModified);
            Run(vpLispSession, "U");
            Assert.True(vpLispDoc.Ucs.SaveWithViewport);
            Assert.False(vpLispDoc.IsModified);
            UndoSteps.AssertNoEdit(vpLispDoc);

            // (5) UCSSELECTMODE leaves a clean drawing unmodified via SETVAR, 'SETVAR, and AutoLISP.
            CadDocument smDoc = CadDocument.From(CadTemplate.CreateMetric(), "sm-vars.dxf");
            CadCommandSession smSession = Session(smDoc);
            Run(smSession, "SETVAR", "UCSSELECTMODE", "0");
            Assert.False(smDoc.Ucs.IconSelectable);
            Assert.False(smDoc.IsModified);
            Run(smSession, "LINE", "0,0", "'SETVAR", "UCSSELECTMODE", "1", Esc);
            Assert.True(smDoc.Ucs.IconSelectable);
            Assert.False(smDoc.IsModified);
            Run(smSession, "(setvar \"UCSSELECTMODE\" 0)");
            Assert.False(smDoc.Ucs.IconSelectable);
            Assert.False(smDoc.IsModified);
        }

        [Fact]
        public void UcsSave_RejectsCommaInName()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "name.dxf");
            Assert.Throws<ArgumentException>(() => doc.Ucs.Save("A,B"));
        }

        [Fact]
        public void UcsDialog_PreviousRefusesNonPlanarAndRenameWithPreviousDoesNotPushExtraPrevious()
        {
            // (1) Non-planar 3D Previous is refused by SetCurrent in UCSMAN.
            var db3d = new DxfDatabase("AC1027");
            db3d.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "Tilted",
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.ZAxis,
                }
            );
            db3d.Ucs = new GeoCoordinateSystem3(GeoPoint3.Origin, GeoVector3.XAxis, GeoVector3.ZAxis);
            CadDocument doc3d = CadDocument.From(db3d, "tilted.dxf");
            CadCommandSession sess3d = Session(doc3d);
            Run(sess3d, "UCS", "World");

            string refusal = null;
            RunUcsman(sess3d, r =>
            {
                CadUcsDialogRow prev = r.Rows.Single(row => row.Kind == CadUcsRowKind.Previous);
                refusal = r.SetCurrent(prev);
                r.Action = CadDialogAction.Cancel;
            });
            Assert.Equal(CadCommands.NotInPlan, refusal);

            // (2) Planar Previous + Rename + OK does not leave an extra unnamed copy in Previous stack.
            var dbPrev = new DxfDatabase("AC1027");
            dbPrev.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "A",
                    Origin = new GeoPoint3(10, 0, 0),
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.YAxis,
                }
            );
            dbPrev.Ucs = new GeoCoordinateSystem3(new GeoPoint3(10, 0, 0), GeoVector3.XAxis, GeoVector3.YAxis);
            dbPrev.SetHeader("$UCSNAME", new DxfTypedValue(2, "A"));
            CadDocument doc = CadDocument.From(dbPrev, "prev.dxf");
            CadCommandSession session = Session(doc);
            Run(session, "UCS", "World");

            RunUcsman(session, r =>
            {
                CadUcsDialogRow prev = r.Rows.Single(row => row.Kind == CadUcsRowKind.Previous);
                Assert.Null(r.SetCurrent(prev));
                CadUcsDialogRow rowA = r.Rows.Single(row => row.Name == "A");
                Assert.Null(r.Rename(rowA, "B"));
                r.Action = CadDialogAction.Ok;
            });

            Assert.Equal("B", doc.Ucs.Current.Name);
            Assert.Null(doc.Ucs.PeekPrevious());
        }

        [Fact]
        public void UcsIsWorld_ToleratesTrigonometricRoundoffAfterFullRotation()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "rot.dxf");
            CadCommandSession session = Session(doc);

            Run(session, "UCS", "Z", "360");
            Assert.True(doc.Ucs.Current.IsWorld);

            Run(session, "UCS", "Z", "30");
            Run(session, "UCS", "Z", "330");
            Assert.True(doc.Ucs.Current.IsWorld);
        }

        [Fact]
        public void UcsIconAllAndUcsmanApplyToAllViewports_UpdateAllLayoutViewports()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfLayout layout = db.Layouts[1];
            var vp1 = new DxfViewport
            {
                CenterPoint = new GeoPoint3(50, 50, 0),
                Width = 80,
                Height = 80,
                ViewHeight = 100,
                UcsIconVisible = true,
                UcsIconAtOrigin = true,
            };
            var vp2 = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 50, 0),
                Width = 80,
                Height = 80,
                ViewHeight = 100,
                UcsIconVisible = true,
                UcsIconAtOrigin = true,
            };
            layout.BlockTableRecord.AppendEntity(vp1);
            layout.BlockTableRecord.AppendEntity(vp2);
            CadDocument doc = CadDocument.From(db, "vports.dxf");
            CadSpace layoutSpace = doc.Spaces.First(s => !s.IsModel);
            doc.CurrentSpace = layoutSpace;
            doc.EnterViewport(vp1.Handle);

            string h1 = vp1.Handle;
            string h2 = vp2.Handle;
            CadCommandSession session = Session(doc);
            Run(session, "UCSICON", "All", "OFF");

            Assert.False(((DxfViewport)doc.FindEntity(h1)).UcsIconVisible);
            Assert.False(((DxfViewport)doc.FindEntity(h2)).UcsIconVisible);

            Run(session, "U");
            Assert.True(((DxfViewport)doc.FindEntity(h1)).UcsIconVisible);
            Assert.True(((DxfViewport)doc.FindEntity(h2)).UcsIconVisible);

            RunUcsman(session, r =>
            {
                r.IconOn = false;
                r.ApplyToAllViewports = true;
                r.Action = CadDialogAction.Ok;
            });
            Assert.False(((DxfViewport)doc.FindEntity(h1)).UcsIconVisible);
            Assert.False(((DxfViewport)doc.FindEntity(h2)).UcsIconVisible);
        }

        [Fact]
        public void UcsObject_RefusesMirroredNonPlanarPolylineAndArc()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var pline = new DxfPolyline { Normal = new GeoVector3(0, 0, -1) };
            pline.AddVertexAt(0, new GeoPoint2(100, 50), 0, 0, 0);
            pline.AddVertexAt(1, new GeoPoint2(120, 50), 0, 0, 0);
            db.ModelSpace.AppendEntity(pline);

            var arc = new DxfArc(new GeoPoint3(100, 50, 0), 10, 0, Math.PI / 2) { Normal = new GeoVector3(0, 0, -1) };
            db.ModelSpace.AppendEntity(arc);

            CadDocument doc = CadDocument.From(db, "obj.dxf");
            CadCommandSession session = Session(doc);
            Run(session, "UCS", "OB", P(-100, 50));
            Assert.True(doc.Ucs.Current.IsWorld);

            Run(session, "UCS", "OB", P(-110, 50));
            Assert.True(doc.Ucs.Current.IsWorld);
        }

        [Fact]
        public void UcsManager_IgnoresMalformedEmptyTableRecordNamesOnLoadAndUndo()
        {
            string dxf =
                "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nUCS\n70\n1\n"
                + "0\nUCS\n2\n\n70\n0\n10\n0.0\n20\n0.0\n30\n0.0\n11\n1.0\n21\n0.0\n31\n0.0\n12\n0.0\n22\n1.0\n32\n0.0\n"
                + "0\nENDTAB\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            DxfDatabase dbEmpty = DxfDatabase.Parse(dxf);
            Assert.Contains(dbEmpty.UcsTable, r => string.IsNullOrEmpty(r.Name));
            CadDocument docEmpty = CadDocument.From(dbEmpty, "empty.dxf");
            Assert.Empty(docEmpty.Ucs.Named);
            docEmpty.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(5, 0), 0));
            docEmpty.Ucs.SetCurrent(CadUcs.World);
            docEmpty.Undo();
            Assert.Equal(5.0, docEmpty.Ucs.Current.Origin.X, 6);
        }
    }
}
