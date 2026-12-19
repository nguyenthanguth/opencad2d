using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The ghost a transforming command drags is the change the click makes: a grip edit's ROTATE turns by the angle the click
    /// answers with (from ANGBASE, in the UCS), and objects on a locked layer, which the command leaves where they stand, are not
    /// dragged. With DRAGMODE 0 nothing is dragged.
    /// </summary>
    public class GhostMatchesCommitTests
    {
        private static CadDocument WithLines(out string first, out string second, bool lockSecond = false)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "SHUT", IsLocked = lockSecond });
            var a = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var b = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)) { Layer = "SHUT" };
            db.ModelSpace.AppendEntity(a);
            db.ModelSpace.AppendEntity(b);
            first = a.Handle;
            second = b.Handle;
            return CadDocument.From(db, "ghost.dxf");
        }

        [Theory]
        [InlineData(0.0, 90.0, 0.0, 10.0)]
        [InlineData(0.0, 0.0, 0.0, 10.0)]
        [InlineData(30.0, 0.0, 0.0, 10.0)]
        [InlineData(30.0, 90.0, 10.0, 10.0)]
        public void TheGripRotateGhost_TurnsByTheAngleTheClickCommits_UnderAngbaseAndUcs(
            double ucsTurn,
            double angbase,
            double x,
            double y
        )
        {
            CadDocument document = WithLines(out string handle, out _);
            document.Database.Angbase = angbase * Math.PI / 180.0;
            var session = new CadCommandSession(document) { PickAperture = 1.0 };

            if (ucsTurn != 0.0)
            {
                session.Feed("UCS");
                session.Feed("Z");
                session.Feed(ucsTurn.ToString(CultureInfo.InvariantCulture));
            }

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, 0) }));
            session.Enter();
            session.Enter();
            Assert.StartsWith("Specify rotation angle", session.PromptText);

            // The line turns about its start (0, 0): the ghost moves its end (100, 0) to where the click puts it.
            var pick = new GeoPoint2(x, y);
            Affine2 ghost = CadGhost.Transform(session, pick).Value;
            double ghostX = ghost.X(100, 0);
            double ghostY = ghost.Y(100, 0);
            session.Feed(pick);

            var line = (DxfLine)document.FindEntity(handle);
            Assert.Equal(line.EndPoint.X, ghostX, 9);
            Assert.Equal(line.EndPoint.Y, ghostY, 9);
        }

        [Fact]
        public void TheMoveGhost_TakesOnlyTheObjectsOnOpenLayers_AsTheCommandDoes()
        {
            CadDocument document = WithLines(out string open, out string shut, lockSecond: true);
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            var ghost = new CadGhost();
            session.PromptChanged += (s, e) => ghost.Follow(session);

            session.Feed("MOVE");
            session.FeedSelection(new[] { open, shut });
            session.Enter();
            Assert.Equal(new[] { open }, ghost.Handles);

            session.Feed(new GeoPoint2(0, 0));
            session.Feed(new GeoPoint2(10, 10));
            Assert.Equal(new GeoPoint3(10, 10, 0), ((DxfLine)document.FindEntity(open)).StartPoint);
            Assert.Equal(new GeoPoint3(0, 50, 0), ((DxfLine)document.FindEntity(shut)).StartPoint);
        }

        [Fact]
        public void TheGripMoveGhost_OfASelectionWithAnObjectOnALockedLayer_TakesOnlyTheOpenOne()
        {
            CadDocument document = WithLines(out string open, out string shut, lockSecond: true);
            document.Selection.Set(new[] { open, shut });
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            var ghost = new CadGhost();
            session.PromptChanged += (s, e) => ghost.Follow(session);

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(open, 0) }));
            session.Enter();
            Assert.StartsWith("Specify move point", session.PromptText);
            Assert.Equal(new[] { open }, ghost.Handles);
        }

        [Fact]
        public void TheGhosts_WithDragmodeZero_AreNone()
        {
            CadDocument document = WithLines(out string open, out _);
            document.Selection.Set(new[] { open });
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            session.Feed("MOVE");
            session.Feed(new GeoPoint2(0, 0));
            Assert.NotNull(CadGhost.Transform(session, new GeoPoint2(10, 10)));
            session.Escape();

            session.Feed("SETVAR");
            session.Feed("DRAGMODE");
            session.Feed("0");
            session.Feed("MOVE");
            session.Feed(new GeoPoint2(0, 0));
            Assert.StartsWith("Specify second point", session.PromptText);
            Assert.Null(CadGhost.Transform(session, new GeoPoint2(10, 10)));
        }
    }
}
