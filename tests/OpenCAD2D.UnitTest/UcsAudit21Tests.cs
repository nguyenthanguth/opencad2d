using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public sealed class UcsAudit21Tests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "oc2d-ucs-a21-" + Guid.NewGuid().ToString("N")
        );

        public UcsAudit21Tests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_root))
                {
                    Directory.Delete(_root, true);
                }
            }
            catch { }
        }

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

        // Row #13: UCSFOLLOW in model space with a drawing edit in the same undo step / group.
        [Fact]
        public void UcsFollow_InModelSpace_RestoredOnUndoRedoAndCancelWithDrawingEdit()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "follow-line.dxf");
            CadCommandSession session = Session(doc);

            Assert.False(doc.Ucs.FollowToPlan);
            Run(session, "LINE", "0,0", "'SETVAR", "UCSFOLLOW", "1", "10,0", Enter);
            Assert.True(doc.Ucs.FollowToPlan);
            Assert.Single(All<DxfLine>(doc.ModelSpace));

            Run(session, "U");
            Assert.False(doc.Ucs.FollowToPlan);
            Assert.Empty(All<DxfLine>(doc.ModelSpace));

            Run(session, "REDO");
            Assert.True(doc.Ucs.FollowToPlan);
            Assert.Single(All<DxfLine>(doc.ModelSpace));

            // Rollback inside a cancelled group that also modified the drawing.
            doc.BeginGroup("cancel-follow");
            Run(session, "LINE", "0,5", "10,5", Enter);
            doc.Ucs.ChangeFollowToPlan(false);
            Assert.False(doc.Ucs.FollowToPlan);
            doc.CancelGroup();
            Assert.True(doc.Ucs.FollowToPlan);
            Assert.Single(All<DxfLine>(doc.ModelSpace));
        }

        // Row #14: UCSMAN Rename/Delete before SetCurrent(Previous) and Rename(Unnamed) after SetCurrent(Previous).
        [Fact]
        public void UcsDialog_PreviousTracksRenamesDeletesAndUnnamedRenameWithoutCorruptingCurrentOrStack()
        {
            // (1) Rename("A", "B") before SetCurrent(Previous) -> Current is "B" at (10,0,0), Previous stack empty.
            var db1 = new DxfDatabase("AC1027");
            db1.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "A",
                    Origin = new GeoPoint3(10, 0, 0),
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.YAxis,
                }
            );
            db1.Ucs = new GeoCoordinateSystem3(new GeoPoint3(10, 0, 0), GeoVector3.XAxis, GeoVector3.YAxis);
            db1.SetHeader("$UCSNAME", new DxfTypedValue(2, "A"));
            CadDocument doc1 = CadDocument.From(db1, "prev1.dxf");
            CadCommandSession sess1 = Session(doc1);
            Run(sess1, "UCS", "World");

            RunUcsman(sess1, r =>
            {
                CadUcsDialogRow rowA = r.Rows.Single(row => row.Name == "A");
                Assert.Null(r.Rename(rowA, "B"));
                CadUcsDialogRow prev = r.Rows.Single(row => row.Kind == CadUcsRowKind.Previous);
                Assert.Null(r.SetCurrent(prev));
                r.Action = CadDialogAction.Ok;
            });

            Assert.Equal("B", doc1.Ucs.Current.Name);
            Assert.True(doc1.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 0, 0), Tolerance.Default));
            Assert.Null(doc1.Ucs.PeekPrevious());

            // (2) Rename("A", "C") then Rename("D", "A") before SetCurrent(Previous) -> Current is "C" at (10,0,0), NOT "D" at (99,0,0).
            var db2 = new DxfDatabase("AC1027");
            db2.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "A",
                    Origin = new GeoPoint3(10, 0, 0),
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.YAxis,
                }
            );
            db2.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "D",
                    Origin = new GeoPoint3(99, 0, 0),
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.YAxis,
                }
            );
            db2.Ucs = new GeoCoordinateSystem3(new GeoPoint3(10, 0, 0), GeoVector3.XAxis, GeoVector3.YAxis);
            db2.SetHeader("$UCSNAME", new DxfTypedValue(2, "A"));
            CadDocument doc2 = CadDocument.From(db2, "prev2.dxf");
            CadCommandSession sess2 = Session(doc2);
            Run(sess2, "UCS", "World");

            RunUcsman(sess2, r =>
            {
                Assert.Null(r.Rename(r.Rows.Single(row => row.Name == "A"), "C"));
                Assert.Null(r.Rename(r.Rows.Single(row => row.Name == "D"), "A"));
                Assert.Null(r.SetCurrent(r.Rows.Single(row => row.Kind == CadUcsRowKind.Previous)));
                r.Action = CadDialogAction.Ok;
            });

            Assert.Equal("C", doc2.Ucs.Current.Name);
            Assert.True(doc2.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 0, 0), Tolerance.Default));
            Assert.Null(doc2.Ucs.PeekPrevious());

            // (3) Delete("A") then Rename("D", "A") before SetCurrent(Previous) -> Current is unnamed at (10,0,0).
            var db3 = new DxfDatabase("AC1027");
            db3.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "A",
                    Origin = new GeoPoint3(10, 0, 0),
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.YAxis,
                }
            );
            db3.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "D",
                    Origin = new GeoPoint3(99, 0, 0),
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.YAxis,
                }
            );
            db3.Ucs = new GeoCoordinateSystem3(new GeoPoint3(10, 0, 0), GeoVector3.XAxis, GeoVector3.YAxis);
            db3.SetHeader("$UCSNAME", new DxfTypedValue(2, "A"));
            CadDocument doc3 = CadDocument.From(db3, "prev3.dxf");
            CadCommandSession sess3 = Session(doc3);
            Run(sess3, "UCS", "World");

            RunUcsman(sess3, r =>
            {
                r.Delete(r.Rows.Single(row => row.Name == "A"));
                Assert.Null(r.Rename(r.Rows.Single(row => row.Name == "D"), "A"));
                Assert.Null(r.SetCurrent(r.Rows.Single(row => row.Kind == CadUcsRowKind.Previous)));
                r.Action = CadDialogAction.Ok;
            });

            Assert.Null(doc3.Ucs.Current.Name);
            Assert.True(doc3.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 0, 0), Tolerance.Default));
            Assert.Null(doc3.Ucs.PeekPrevious());

            // (4) Unnamed Previous -> SetCurrent(Previous) -> Rename(Unnamed, "SavedPrev") -> OK does not push extra unnamed Previous.
            var db4 = new DxfDatabase("AC1027");
            db4.Ucs = new GeoCoordinateSystem3(new GeoPoint3(10, 0, 0), GeoVector3.XAxis, GeoVector3.YAxis);
            CadDocument doc4 = CadDocument.From(db4, "prev4.dxf");
            CadCommandSession sess4 = Session(doc4);
            Run(sess4, "UCS", "World");

            RunUcsman(sess4, r =>
            {
                Assert.Null(r.SetCurrent(r.Rows.Single(row => row.Kind == CadUcsRowKind.Previous)));
                Assert.Null(r.Rename(r.Rows.Single(row => row.Kind == CadUcsRowKind.Unnamed), "SavedPrev"));
                r.Action = CadDialogAction.Ok;
            });

            Assert.Equal("SavedPrev", doc4.Ucs.Current.Name);
            Assert.True(doc4.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 0, 0), Tolerance.Default));
            Assert.Null(doc4.Ucs.PeekPrevious());
        }

        // Row #15: WriteTo skips null/empty DxfUcsTableRecord names without throwing ArgumentNullException or erasing them.
        [Fact]
        public void UcsManager_WriteTo_SkipsNullAndEmptyUcsTableRecordNames()
        {
            string dxfEmpty =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n0\nENDSEC\n"
                + "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nUCS\n70\n1\n"
                + "0\nUCS\n2\n\n70\n0\n10\n0.0\n20\n0.0\n30\n0.0\n11\n1.0\n21\n0.0\n31\n0.0\n12\n0.0\n22\n1.0\n32\n0.0\n"
                + "0\nENDTAB\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            DxfDatabase dbEmpty = DxfDatabase.Parse(dxfEmpty);
            Assert.Contains(dbEmpty.UcsTable, r => string.IsNullOrEmpty(r.Name));
            CadDocument docEmpty = CadDocument.From(dbEmpty, "empty-ucs.dxf");
            docEmpty.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(5, 0), 0));
            docEmpty.Ucs.WriteTo(dbEmpty);
            Assert.Contains(dbEmpty.UcsTable, r => string.IsNullOrEmpty(r.Name));

            // Also verify DXF UCS record missing group 2 altogether is kept untouched on SaveAs.
            string dxfNoGroup2 =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n0\nENDSEC\n"
                + "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nUCS\n70\n1\n"
                + "0\nUCS\n70\n0\n10\n0.0\n20\n0.0\n30\n0.0\n11\n1.0\n21\n0.0\n31\n0.0\n12\n0.0\n22\n1.0\n32\n0.0\n"
                + "0\nENDTAB\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            DxfDatabase dbNoName = DxfDatabase.Parse(dxfNoGroup2);
            CadDocument docNoName = CadDocument.From(dbNoName, "noname-ucs.dxf");
            docNoName.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(5, 0), 0));
            string pathOut = Path.Combine(_root, "noname-ucs-out.dxf");
            docNoName.SaveAs(pathOut);
            Assert.True(File.Exists(pathOut));
            Assert.Contains(dbNoName.UcsTable, r => string.IsNullOrEmpty(r.Name));
        }

        // Row #52: IsPlanar and UcsObject normal check use vector tolerance rather than 1 - cos(theta).
        [Fact]
        public void UcsIsPlanar_AndUcsObjectNormal_EnforceVectorTolerance()
        {
            double tilt = 0.004; // |ZAxis - (0,0,1)| ≈ 0.004 >> EqualVector (1e-5), though 1 - cos(0.004) ≈ 8e-6 < 1e-5.
            var tilted = new CadUcs(
                GeoPoint3.Origin,
                new GeoVector3(Math.Cos(tilt), 0, -Math.Sin(tilt)),
                GeoVector3.YAxis
            );
            Assert.False(tilted.IsPlanar);

            DxfDatabase db = CadTemplate.CreateMetric();
            var circle = new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(Math.Sin(tilt), 0, Math.Cos(tilt)), 10);
            db.ModelSpace.AppendEntity(circle);

            CadDocument doc = CadDocument.From(db, "tilt-circle.dxf");
            CadCommandSession session = Session(doc);
            Run(session, "UCS", "OB", P(60, 50));
            Assert.True(doc.Ucs.Current.IsWorld);
        }

        // Row #53: Control characters rejected in CadUcsManager.Save and CadUcsDialogRequest.Rename.
        [Fact]
        public void UcsNameValidation_RejectsControlCharactersInSaveAndDialog()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "ctrl.dxf");
            Assert.Throws<ArgumentException>(() => doc.Ucs.Save("A\nB"));
            Assert.Throws<ArgumentException>(() => doc.Ucs.Save("A\rB"));
            Assert.Throws<ArgumentException>(() => doc.Ucs.Save("A\0B"));
            Assert.Throws<ArgumentException>(() => doc.Ucs.Save("A\tB"));

            doc.Ucs.Save("Valid");
            CadCommandSession session = Session(doc);
            CadUcsDialogError err = null;
            CadUcsDialogError longInvalid = null;
            CadUcsDialogError longValid = null;
            RunUcsman(session, r =>
            {
                CadUcsDialogRow row = r.Rows.Single(x => x.Name == "Valid");
                err = r.Rename(row, "A\r\nB");
                longInvalid = r.Rename(row, new string('A', 290) + "<" + new string('B', 9));
                longValid = r.Rename(row, new string('A', 300));
                r.Action = CadDialogAction.Cancel;
            });
            Assert.NotNull(err);
            Assert.Equal("UCS - Unsupported Characters", err.Title);
            Assert.NotNull(longInvalid);
            Assert.Equal("UCS - Unsupported Characters", longInvalid.Title);
            Assert.NotNull(longValid);
            Assert.Equal("UCS - Text Length", longValid.Title);
        }

        // Row #54: UCS OBject preserves Origin.Z and refuses non-planar DxfDBPoint / DxfLine Normal (measured in AutoCAD 2021).
        [Fact]
        public void UcsObject_PreservesOriginZAndRefusesNonPlanarPointAndLineNormal()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var lineZ50 = new DxfLine(new GeoPoint3(0, 0, 50), new GeoPoint3(10, 0, 50));
            var lineSloped = new DxfLine(new GeoPoint3(0, 20, 50), new GeoPoint3(10, 20, 80));
            var lineNegNormal = new DxfLine(new GeoPoint3(0, 40, 0), new GeoPoint3(10, 40, 0))
            {
                Normal = new GeoVector3(0, 0, -1),
            };
            var pointZ50 = new DxfDBPoint(new GeoPoint3(10, 60, 50));
            var pointNegNormal = new DxfDBPoint(new GeoPoint3(30, 60, 50)) { Normal = new GeoVector3(0, 0, -1) };
            var circleZ50 = new DxfCircle(new GeoPoint3(60, 60, 50), GeoVector3.ZAxis, 5);
            var plineZ50 = new DxfPolyline { Elevation = 50.0 };
            plineZ50.AddVertexAt(0, new GeoPoint2(0, 80), 0, 0, 0);
            plineZ50.AddVertexAt(1, new GeoPoint2(10, 80), 0, 0, 0);
            var textZ50 = new DxfDBText
            {
                Position = new GeoPoint3(0, 100, 50),
                Height = 2.5,
                TextString = "Hi",
            };
            var mtextZ50 = new DxfMText
            {
                Location = new GeoPoint3(20, 100, 50),
                TextHeight = 2.5,
                Contents = "Hi",
            };

            db.ModelSpace.AppendEntity(lineZ50);
            db.ModelSpace.AppendEntity(lineSloped);
            db.ModelSpace.AppendEntity(lineNegNormal);
            db.ModelSpace.AppendEntity(pointZ50);
            db.ModelSpace.AppendEntity(pointNegNormal);
            db.ModelSpace.AppendEntity(circleZ50);
            db.ModelSpace.AppendEntity(plineZ50);
            db.ModelSpace.AppendEntity(textZ50);
            db.ModelSpace.AppendEntity(mtextZ50);

            CadDocument doc = CadDocument.From(db, "obj-z50.dxf");
            CadCommandSession session = Session(doc);

            // Elevated horizontal line preserves Z=50.
            Run(session, "UCS", "OB", P(1, 0));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(0, 0, 50), Tolerance.Default));

            // AutoCAD 2021: 3D sloped line with default planar Normal=(0,0,1) produces planar UCS at endpoint's Z=50.
            Run(session, "UCS", "World");
            Run(session, "UCS", "OB", P(1, 20));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(0, 20, 50), Tolerance.Default));
            Assert.True(doc.Ucs.Current.XAxis.IsEqualTo(GeoVector3.XAxis, Tolerance.Default));

            // Line with non-planar Normal=(0,0,-1) is refused.
            Run(session, "UCS", "World");
            Run(session, "UCS", "OB", P(1, 40));
            Assert.True(doc.Ucs.Current.IsWorld);

            // Point with planar Normal=(0,0,1) preserves Z=50.
            Run(session, "UCS", "OB", P(10, 60));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 60, 50), Tolerance.Default));

            // Point with non-planar Normal=(0,0,-1) is refused.
            Run(session, "UCS", "World");
            Run(session, "UCS", "OB", P(30, 60));
            Assert.True(doc.Ucs.Current.IsWorld);

            // Circle, Polyline, DBText, MText at Z=50 all preserve Z=50.
            Run(session, "UCS", "OB", P(65, 60));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(60, 60, 50), Tolerance.Default));

            Run(session, "UCS", "World");
            Run(session, "UCS", "OB", P(1, 80));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(0, 80, 50), Tolerance.Default));

            Run(session, "UCS", "World");
            Run(session, "UCS", "OB", P(1, 100));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(0, 100, 50), Tolerance.Default));

            Run(session, "UCS", "World");
            Run(session, "UCS", "OB", P(21, 100));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(20, 100, 50), Tolerance.Default));
        }

        // Row #71: Rename updates Previous, AutoCAD wildcards in UCS NAmed ?, PLAN Ucs non-planar notice,
        // TakeDepthPoint rejects NaN, ChangeAllIcons aggregates records and ignores Id <= 0.
        [Fact]
        public void UcsEdgeCases_RenameUpdatesPreviousWildcardsPlanNonPlanarTakeDepthNaNAndChangeAllIcons()
        {
            // (1) CadUcsManager.Rename updates Previous stack (verified in AutoCAD 2021).
            CadDocument doc1 = CadDocument.From(CadTemplate.CreateMetric(), "ren-prev.dxf");
            doc1.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(10, 0), 0));
            doc1.Ucs.Save("A");
            doc1.Ucs.SetCurrent(CadUcs.World);
            Assert.True(doc1.Ucs.Rename("A", "B"));
            Assert.True(doc1.Ucs.Previous());
            Assert.Equal("B", doc1.Ucs.Current.Name);

            // (2) UCS NAmed ? supports AutoCAD wildcards (# matches digit only, verified in AutoCAD 2021).
            CadDocument doc2 = CadDocument.From(CadTemplate.CreateMetric(), "wild.dxf");
            CadCommandSession sess2 = Session(doc2);
            doc2.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(1, 0), 0));
            doc2.Ucs.Save("A1");
            doc2.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(2, 0), 0));
            doc2.Ucs.Save("AB");
            doc2.Ucs.SetCurrent(CadUcs.World);
            int before = sess2.History.Count;
            Run(sess2, "UCS", "NAmed", "?", "A#");
            string[] listed = sess2.History.Skip(before).ToArray();
            Assert.Contains(listed, line => line.Contains("\"A1\""));
            Assert.DoesNotContain(listed, line => line.Contains("\"AB\""));

            // (3) PLAN Ucs <non-planar> writes the notice even when Angle == 0.
            var db3 = new DxfDatabase("AC1027");
            db3.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "Front",
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.ZAxis,
                }
            );
            CadDocument doc3 = CadDocument.From(db3, "plan-front.dxf");
            CadCommandSession sess3 = Session(doc3);
            int beforePlan = sess3.History.Count;
            Run(sess3, "PLAN", "Ucs", "Front");
            Assert.Contains(sess3.History.Skip(beforePlan), line =>
                line.StartsWith("PLAN does not turn this view", StringComparison.Ordinal)
            );

            // (4) TakeDepthPoint rejects NaN and preserves previous depth.
            CadDocument doc4 = CadDocument.From(CadTemplate.CreateMetric(), "depth-nan.dxf");
            CadCommandSession sess4 = Session(doc4);
            RunUcsman(sess4, r =>
            {
                CadUcsOrthoRow top = r.OrthoRows.Single(x => x.Name == "Top");
                r.SetDepth(top, 5.0);
                r.PickRow = top;
                Assert.Throws<ArgumentException>(() => r.TakeDepthPoint(new GeoPoint3(double.NaN, 0, 0)));
                Assert.Equal(5.0, top.Depth);
                r.Action = CadDialogAction.Cancel;
            });

            // (5) ChangeAllIconsOn aggregates records even when a later viewport is already at target state.
            DxfDatabase db5 = CadTemplate.CreateMetric();
            DxfLayout layout = db5.Layouts[1];
            var vp1 = new DxfViewport
            {
                CenterPoint = new GeoPoint3(50, 50, 0),
                Width = 40,
                Height = 40,
                ViewHeight = 50,
                UcsIconVisible = true,
            };
            var vp2 = new DxfViewport
            {
                CenterPoint = new GeoPoint3(120, 50, 0),
                Width = 40,
                Height = 40,
                ViewHeight = 50,
                UcsIconVisible = false,
            };
            layout.BlockTableRecord.AppendEntity(vp1);
            layout.BlockTableRecord.AppendEntity(vp2);
            CadDocument doc5 = CadDocument.From(db5, "all-icons.dxf");
            doc5.CurrentSpace = doc5.Spaces.First(s => !s.IsModel);
            CadEditResult res = doc5.Ucs.ChangeAllIconsOn(false);
            Assert.True(res.Succeeded);
            Assert.NotEmpty(res.Records);
        }
    }
}
