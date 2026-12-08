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
    /// Three AutoCAD 2021 command-parity fixes checked in accoreconsole: ROTATE and SCALE Reference respecting AUNITS (and
    /// LUNITS for SCALE's defaults), EXTEND of curve-fit and spline-fit old-style 2D polylines, and UNGROUP All with its
    /// confirmation prompt and count.
    /// </summary>
    public class Misc6ReferenceExtendUngroupTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static string AddLine(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Regen();
            return line.Handle;
        }

        private static string AddOldPolyline(
            CadDocument document,
            DxfPoly2dType fit,
            params (double X, double Y)[] points
        )
        {
            var poly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                points.Select(p => new GeoPoint3(p.X, p.Y, 0)),
                0.0,
                false,
                0.0,
                0.0,
                null
            );
            document.Database.ModelSpace.AppendEntity(poly);

            if (fit == DxfPoly2dType.FitCurvePoly)
            {
                poly.CurveFit();
            }
            else if (fit == DxfPoly2dType.QuadSplinePoly || fit == DxfPoly2dType.CubicSplinePoly)
            {
                poly.SplineFit(fit, 8);
            }

            document.Regen();
            return poly.Handle;
        }

        [Fact]
        public void RotateReference_AtAunits1Dms_FormatsDefaultsAndReadsDmsAngles()
        {
            CadDocument document = Blank();
            document.Database.Aunits = 1;
            document.Database.Auprec = 4;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0));
            Assert.Contains(
                "Current positive angle in UCS:  ANGDIR=counterclockwise  ANGBASE=0d0'0\"",
                session.History
            );
            Assert.Equal("Specify rotation angle or [Copy/Reference] <0d0'0\">:", session.PromptText);

            Run(session, "R");
            Assert.Equal("Specify the reference angle <0d0'0\">:", session.PromptText);

            Run(session, "45d30'");
            Assert.Equal("Specify the new angle or [Points] <0d0'0\">:", session.PromptText);

            Run(session, "90d30'");
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void RotateReference_AtAunits2Grads_FormatsDefaultsAndReadsGrads()
        {
            CadDocument document = Blank();
            document.Database.Aunits = 2;
            document.Database.Auprec = 2;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0));
            Assert.Contains("Current positive angle in UCS:  ANGDIR=counterclockwise  ANGBASE=0.00g", session.History);
            Assert.Equal("Specify rotation angle or [Copy/Reference] <0.00g>:", session.PromptText);

            Run(session, "R");
            Assert.Equal("Specify the reference angle <0.00g>:", session.PromptText);

            // Invalid input reports AutoCAD's words and re-asks instead of cancelling.
            Run(session, "bogus");
            Assert.Contains("Requires valid numeric angle or two points.", session.History);
            Assert.Equal("Specify the reference angle <0.00g>:", session.PromptText);

            Run(session, "50");
            Assert.Equal("Specify the new angle or [Points] <0.00g>:", session.PromptText);

            Run(session, "100");
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Two-point reference angle at AUNITS 2 still works through CadPrompt.ForAngle's second-point prompt.
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R", P(0, 0), P(s, s), "0");
            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void RotateReference_AtAunits3Radians_FormatsDefaultsAndReadsRadians()
        {
            CadDocument document = Blank();
            document.Database.Aunits = 3;
            document.Database.Auprec = 4;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0));
            Assert.Contains(
                "Current positive angle in UCS:  ANGDIR=counterclockwise  ANGBASE=0.0000r",
                session.History
            );
            Assert.Equal("Specify rotation angle or [Copy/Reference] <0.0000r>:", session.PromptText);

            Run(session, "R");
            Assert.Equal("Specify the reference angle <0.0000r>:", session.PromptText);

            Run(session, "0.5");
            Assert.Equal("Specify the new angle or [Points] <0.0000r>:", session.PromptText);

            Run(session, "1.5");
            Near(
                new GeoPoint3(10.0 * Math.Cos(1.0), 10.0 * Math.Sin(1.0), 0),
                Entity<DxfLine>(document, line).EndPoint,
                1E-6
            );
        }

        [Fact]
        public void RotateReference_AtAunits4Surveyor_FormatsDefaultsAndReadsBearings()
        {
            CadDocument document = Blank();
            document.Database.Aunits = 4;
            document.Database.Auprec = 4;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0));
            Assert.Contains(
                "Current positive angle in UCS:  ANGDIR=counterclockwise  ANGBASE=0d0'0\"",
                session.History
            );
            Assert.Equal("Specify rotation angle or [Copy/Reference] <E>:", session.PromptText);

            Run(session, "R");
            Assert.Equal("Specify the reference angle <E>:", session.PromptText);

            Run(session, "N45d0'0\"E");
            Assert.Equal("Specify the new angle or [Points] <E>:", session.PromptText);

            Run(session, "N");
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void RotateReference_AtAunits2WithAngbaseAndClockwise_TurnsClockwiseInGrads()
        {
            CadDocument document = Blank();
            document.Database.Aunits = 2;
            document.Database.Auprec = 2;
            document.Database.Angbase = Math.PI / 2.0;
            document.Database.Angdir = true;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Contains("Current positive angle in UCS:  ANGDIR=clockwise  ANGBASE=100.00g", session.History);
            Assert.Equal("Specify the reference angle <100.00g>:", session.PromptText);

            Run(session, "50", "100");
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, -s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void ScaleReference_AtLunits4Architectural_FormatsDefaultLengthInDrawingUnits()
        {
            CadDocument document = Blank();
            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <0'-1\">:", session.PromptText);

            Run(session, "1'");
            Assert.Equal("Specify new length or [Points] <0'-1\">:", session.PromptText);

            Run(session, "2'");
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void GripRotateAndScaleReference_RespectAunitsAndLunits()
        {
            CadDocument document = Blank();
            document.Database.Aunits = 2;
            document.Database.Auprec = 2;
            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            document.Selection.Set(new[] { line });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line, 0) }));

            Run(session, "RO", "R");
            Assert.Equal("Specify reference angle <0.00g>:", session.PromptText);
            Run(session, "50");
            Assert.Equal("Specify new angle or [Points] <0.00g>:", session.PromptText);
            Run(session, "100");
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            document.Selection.Set(new[] { line });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line, 0) }));
            Run(session, "SC", "R");
            Assert.Equal("Specify reference length <0'-1\">:", session.PromptText);
            Run(session, "1'");
            Assert.Equal("Specify new length or [Points] <0'-1\">:", session.PromptText);
            Run(session, "2'");
            Near(new GeoPoint3(2.0 * s, 2.0 * s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void Extend_OfCurveFitOldStylePolyline_ExtendsEndAndStartAlongEndArc()
        {
            CadDocument document = Blank();
            string poly = AddOldPolyline(document, DxfPoly2dType.FitCurvePoly, (0, 0), (10, 10), (20, 0));
            string edge = AddLine(document, 0, -5, 30, -5);
            string far = AddLine(document, -10, -20, 40, -20);

            // Far boundary does not intersect the end arc's circle (centre (10, 0), radius 10).
            CadCommandSession miss = Start(document, "EXTEND", "MO", "S", "B", new[] { far }, Enter, P(19, 3), Enter);
            Assert.Contains("Path does not intersect with the bounding edge.", miss.History);
            Assert.DoesNotContain("Object does not intersect an edge.", miss.History);
            Assert.DoesNotContain(miss.History, line => line.Contains("straighten"));

            // Boundary at y = -5 meets the circle at (10 + 5*sqrt(3), -5) and (10 - 5*sqrt(3), -5).
            CadCommandSession hit = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { edge },
                Enter,
                P(19, 3),
                P(1, 3),
                Enter
            );
            Assert.DoesNotContain(hit.History, line => line.Contains("Cannot extend"));

            DxfPolyline2d extended = Entity<DxfPolyline2d>(document, poly);
            Assert.Equal(DxfPoly2dType.FitCurvePoly, extended.PolyType);
            double dx = 5.0 * Math.Sqrt(3.0);
            Near(new GeoPoint3(10.0 - dx, -5.0, 0), extended.StartPoint, 1E-4);
            Near(new GeoPoint3(10.0 + dx, -5.0, 0), extended.EndPoint, 1E-4);

            List<DxfVertex2d> vertices = extended.ToList();
            double expectedBulge = -Math.Tan(75.0 * Math.PI / 180.0 / 4.0);
            Assert.Equal(expectedBulge, vertices[0].Bulge, 4);
            Assert.Equal(expectedBulge, vertices[vertices.Count - 2].Bulge, 4);

            // Undo restores the original curve-fit polyline.
            Assert.True(document.Undo());
            Near(new GeoPoint3(0, 0, 0), Entity<DxfPolyline2d>(document, poly).StartPoint, 1E-4);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfPolyline2d>(document, poly).EndPoint, 1E-4);
        }

        [Theory]
        [InlineData(DxfPoly2dType.QuadSplinePoly, 5, DxfPoly2dType.QuadSplinePoly)]
        [InlineData(DxfPoly2dType.CubicSplinePoly, 6, DxfPoly2dType.CubicSplinePoly)]
        [InlineData(DxfPoly2dType.QuadSplinePoly, 6, DxfPoly2dType.CubicSplinePoly)]
        [InlineData(DxfPoly2dType.CubicSplinePoly, 5, DxfPoly2dType.QuadSplinePoly)]
        public void Extend_OfSplineFitOldStylePolyline_ExtendsControlFrameAndRefitsBySplinetype(
            DxfPoly2dType initialType,
            int splinetype,
            DxfPoly2dType expectedType
        )
        {
            CadDocument document = Blank();
            string poly = AddOldPolyline(document, initialType, (0, 0), (10, 10), (20, 10), (30, 0));
            document.Database.Splinetype = splinetype;
            string right = AddLine(document, 40, -50, 40, 50);
            string left = AddLine(document, -10, -50, -10, 50);

            CadCommandSession session = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { right, left },
                Enter,
                P(29, 1),
                P(1, 1),
                Enter
            );
            Assert.DoesNotContain(session.History, line => line.Contains("Cannot extend"));
            Assert.DoesNotContain(session.History, line => line.Contains("straighten"));

            DxfPolyline2d extended = Entity<DxfPolyline2d>(document, poly);
            Assert.Equal(expectedType, extended.PolyType);
            Near(new GeoPoint3(-10, -10, 0), extended.StartPoint, 1E-4);
            Near(new GeoPoint3(40, -10, 0), extended.EndPoint, 1E-4);

            List<DxfVertex2d> frame = extended.Where(v => v.VertexType == DxfVertex2dType.SplineControlVertex).ToList();
            Assert.Equal(6, frame.Count);
            Near(new GeoPoint3(-10, -10, 0), frame[0].Position, 1E-4);
            Near(new GeoPoint3(40, -10, 0), frame[frame.Count - 1].Position, 1E-4);

            // Undo restores the original 4-vertex control frame and original spline type.
            Assert.True(document.Undo());
            DxfPolyline2d undone = Entity<DxfPolyline2d>(document, poly);
            Assert.Equal(initialType, undone.PolyType);
            Assert.Equal(4, undone.Count(v => v.VertexType == DxfVertex2dType.SplineControlVertex));
            Near(new GeoPoint3(0, 0, 0), undone.StartPoint, 1E-4);
            Near(new GeoPoint3(30, 0, 0), undone.EndPoint, 1E-4);
        }

        [Fact]
        public void Extend_WhenRunOnMissesEdge_WritesAutoCadMissMessagePerEntityType()
        {
            CadDocument document = Blank();
            string edge = AddLine(document, 50, -20, 50, 20);
            AddLine(document, 0, 50, 10, 50);

            var arc = new DxfArc(new GeoPoint3(0, 70, 0), 10.0, 0.0, Math.PI / 2.0);
            document.Database.ModelSpace.AppendEntity(arc);

            var lwStraight = new DxfPolyline();
            lwStraight.AddVertexAt(0, new GeoPoint2(0, 90), 0.0, 0.0, 0.0);
            lwStraight.AddVertexAt(1, new GeoPoint2(20, 90), 0.0, 0.0, 0.0);
            document.Database.ModelSpace.AppendEntity(lwStraight);

            AddOldPolyline(document, DxfPoly2dType.SimplePoly, (0, 110), (20, 110));
            AddOldPolyline(document, DxfPoly2dType.CubicSplinePoly, (0, 130), (10, 140), (20, 140), (30, 130));

            var poly3d = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 160, 0), new GeoPoint3(20, 160, 0) },
                false
            );
            document.Database.ModelSpace.AppendEntity(poly3d);

            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 190, 0),
                GeoVector3.ZAxis,
                new GeoVector3(10, 0, 0),
                0.5,
                0.0,
                Math.PI / 2.0
            );
            document.Database.ModelSpace.AppendEntity(ellipse);
            document.Regen();

            // Standard mode: LINE, ARC, LWPOLYLINE, 2D POLYLINE (simple and spline-fit) and 3D POLYLINE all write
            // AutoCAD 2021's "Path does not intersect with the bounding edge.".
            foreach (GeoPoint2 pick in new[] { P(9, 50), P(10, 70), P(19, 90), P(19, 110), P(29, 131), P(19, 160) })
            {
                CadCommandSession session = Start(
                    document,
                    "EXTEND",
                    "MO",
                    "S",
                    "B",
                    new[] { edge },
                    Enter,
                    pick,
                    Enter
                );
                Assert.Contains("Path does not intersect with the bounding edge.", session.History);
                Assert.DoesNotContain("Object does not intersect an edge.", session.History);
            }

            // Quick mode on LINE also writes "Path does not intersect with the bounding edge.".
            CadCommandSession quickLine = Start(document, "EXTEND", "MO", "Q", P(9, 50), Enter);
            Assert.Contains("Path does not intersect with the bounding edge.", quickLine.History);

            // Elliptical arc writes "Object does not intersect an edge.", matching AutoCAD 2021.
            CadCommandSession ellMiss = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { edge },
                Enter,
                P(10, 190),
                Enter
            );
            Assert.Contains("Object does not intersect an edge.", ellMiss.History);
            Assert.DoesNotContain("Path does not intersect with the bounding edge.", ellMiss.History);
        }

        [Fact]
        public void UngroupAll_WithNoGroups_WritesNoGroupsFound()
        {
            CadDocument document = Blank();
            AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "UNGROUP");
            Assert.Equal("Select group or [Name]:", session.PromptText);

            Run(session, "All");
            Assert.False(session.IsRunning);
            Assert.Equal("No groups found.", session.History.Last());
        }

        [Fact]
        public void UngroupAll_WithOneAndSeveralGroups_AsksConfirmationDefaultingToNo_AndExplodesOnYes()
        {
            CadDocument document = Blank();
            string a = AddLine(document, 0, 0, 10, 0);
            string b = AddLine(document, 0, 10, 10, 10);
            string c = AddLine(document, 0, 20, 10, 20);

            CadCommandSession session = Start(document, "GROUP", "N", "G1", new[] { a }, Enter);

            // 1 group: default Enter is No and keeps the group.
            Run(session, "UNGROUP", "All");
            Assert.Equal("Explode 1 groups? [Yes/No] <N>:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.True(document.Database.GroupDictionary.Contains("G1"));

            // 1 group: explicit No keeps the group.
            Run(session, "UNGROUP", "A", "N");
            Assert.True(document.Database.GroupDictionary.Contains("G1"));

            // 1 group: Yes explodes it and writes "1 groups exploded.".
            Run(session, "UNGROUP", "_ALL", "Y");
            Assert.Equal("1 groups exploded.", session.History.Last());
            Assert.False(document.Database.GroupDictionary.Contains("G1"));

            // 3 groups (2 named + 1 unnamed): No keeps all, Yes explodes all in one undo step.
            Run(session, "GROUP", "N", "GA", new[] { a }, Enter);
            Run(session, "GROUP", "N", "GB", new[] { b }, Enter);
            Run(session, "GROUP", new[] { c }, Enter);

            Run(session, "UNGROUP", "All");
            Assert.Equal("Explode 3 groups? [Yes/No] <N>:", session.PromptText);
            Run(session, "No");
            Assert.Equal(3, document.Groups().Count);

            Run(session, "UNGROUP", "All", "Yes");
            Assert.Equal("3 groups exploded.", session.History.Last());
            Assert.Empty(document.Groups());

            Assert.True(document.Undo());
            Assert.Equal(3, document.Groups().Count);
        }

        [Fact]
        public void UngroupAll_SkipsEmptyLockedAndOtherSpaceGroups_AndReportsLockedObjects()
        {
            CadDocument document = Blank();
            string keep = AddLine(document, 0, 0, 10, 0);
            string erased = AddLine(document, 0, 10, 10, 10);
            string lockedInMixed = AddLine(document, 0, 15, 10, 15);
            string lockedOnly = AddLine(document, 0, 20, 10, 20);

            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            Entity<DxfLine>(document, lockedInMixed).Layer = "LOCKED";
            Entity<DxfLine>(document, lockedOnly).Layer = "LOCKED";

            var paperLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.PaperSpace.AppendEntity(paperLine);
            document.Regen();

            CadCommandSession session = Start(document, "GROUP", "N", "GM1", new[] { keep }, Enter);
            ((DxfGroup)document.Database.GroupDictionary.GetAt("GM1")).Append(Entity<DxfLine>(document, lockedInMixed));

            Run(session, "GROUP", "N", "GM2", new[] { erased }, Enter);
            Run(session, "ERASE", new[] { erased }, Enter);

            var lockedGroup = new DxfGroup(string.Empty, true);
            document.Database.GroupDictionary.SetAt("GLOCK", lockedGroup);
            lockedGroup.Append(Entity<DxfLine>(document, lockedOnly));

            var paperGroup = new DxfGroup(string.Empty, true);
            document.Database.GroupDictionary.SetAt("GPAPER", paperGroup);
            paperGroup.Append(paperLine);

            int before = session.History.Count;
            Run(session, "UNGROUP", "All");
            Assert.Equal("Explode 1 groups? [Yes/No] <N>:", session.PromptText);

            List<string> added = session.History.Skip(before).ToList();
            int countIndex = added.IndexOf("2 were on a locked layer.");
            Assert.True(countIndex >= 0, "Expected '2 were on a locked layer.' in history.");
            Assert.Equal("The object is on a locked layer.", added[countIndex + 1]);
            Assert.Equal("The object is on a locked layer.", added[countIndex + 2]);

            Run(session, "Y");
            Assert.Equal("1 groups exploded.", session.History.Last());

            Assert.False(document.Database.GroupDictionary.Contains("GM1"));
            Assert.True(document.Database.GroupDictionary.Contains("GM2"));
            Assert.True(document.Database.GroupDictionary.Contains("GLOCK"));
            Assert.True(document.Database.GroupDictionary.Contains("GPAPER"));

            // With one locked object left (unlock/erase the other) and no eligible groups, singular locked line precedes "No groups found.".
            Entity<DxfLine>(document, lockedInMixed).Erase();
            document.Regen();
            int beforeOne = session.History.Count;
            Run(session, "UNGROUP", "All");
            Assert.False(session.IsRunning);
            List<string> singleAdded = session.History.Skip(beforeOne).ToList();
            int singleIndex = singleAdded.IndexOf("1 was on a locked layer.");
            Assert.True(singleIndex >= 0, "Expected '1 was on a locked layer.' in history.");
            Assert.Equal("The object is on a locked layer.", singleAdded[singleIndex + 1]);
            Assert.Equal("No groups found.", singleAdded[singleIndex + 2]);
        }

        [Fact]
        public void UngroupAll_SkipsUnselectableGroups()
        {
            CadDocument document = Blank();
            string a = AddLine(document, 0, 0, 10, 0);
            string b = AddLine(document, 0, 10, 10, 10);

            var unselectable = new DxfGroup(string.Empty, false);
            document.Database.GroupDictionary.SetAt("GUN", unselectable);
            unselectable.Append(Entity<DxfLine>(document, a));
            document.Regen();

            // Only an unselectable group present -> "No groups found.", group kept.
            CadCommandSession session = Start(document, "UNGROUP", "All");
            Assert.False(session.IsRunning);
            Assert.Equal("No groups found.", session.History.Last());
            Assert.True(document.Database.GroupDictionary.Contains("GUN"));

            // With a selectable group GSEL alongside unselectable GUN -> only GSEL is counted and exploded.
            Run(session, "GROUP", "N", "GSEL", new[] { b }, Enter);
            Run(session, "UNGROUP", "All");
            Assert.Equal("Explode 1 groups? [Yes/No] <N>:", session.PromptText);
            Run(session, "Y");
            Assert.Equal("1 groups exploded.", session.History.Last());
            Assert.False(document.Database.GroupDictionary.Contains("GSEL"));
            Assert.True(document.Database.GroupDictionary.Contains("GUN"));
        }
    }
}
