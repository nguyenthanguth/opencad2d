using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A view saved and restored through a twisted viewport. AutoCAD 2021 (accoreconsole): a viewport 8.4 by 6.4 that shows 50
    /// high about (100, 100) turned 30 degrees saves a view of centre (0, 0), target (100, 100), 50 by 65.625, twist 30.
    /// </summary>
    public sealed class ViewThroughTwistedViewportTests
    {
        private static (CadCommandSession Session, DxfViewport Viewport) Twisted()
        {
            CadCommandSession session = Session(Blank());
            CadDocument document = session.Document;
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            document.ShowSpace(layout);
            DxfViewport viewport = null;
            document.ApplyEdit(
                "VP",
                new[] { new CadEditRecord(CadEditRecordKind.Added, null, "Viewport", null, null) },
                _ =>
                {
                    viewport = new DxfViewport
                    {
                        CenterPoint = new GeoPoint3(5, 4, 0),
                        Width = 8.4,
                        Height = 6.4,
                        ViewTarget = new GeoPoint3(100, 100, 0),
                        ViewCenter = GeoPoint2.Origin,
                        ViewHeight = 50,
                        TwistAngle = Math.PI / 6.0,
                        On = true,
                    };
                    layout.Block.AppendEntity(viewport);
                }
            );
            Assert.True(document.EnterViewport(viewport.Handle));
            return (session, viewport);
        }

        [Fact]
        public void Save_KeepsTheViewportsCentreTargetAndTwist()
        {
            (CadCommandSession session, _) = Twisted();

            Run(session, "-VIEW", "S", "TW1");

            DxfViewTableRecord view = session.Document.Database.ViewTable["TW1"];
            Assert.Equal(0.0, view.CenterPoint.X, 9);
            Assert.Equal(0.0, view.CenterPoint.Y, 9);
            Assert.Equal(100.0, view.Target.X, 9);
            Assert.Equal(100.0, view.Target.Y, 9);
            Assert.Equal(50.0, view.Height, 9);
            Assert.Equal(65.625, view.Width, 9);
            Assert.Equal(Math.PI / 6.0, view.ViewTwist, 9);
        }

        [Fact]
        public void Restore_TurnsTheViewportAsTheViewWasSaved_AndUTakesItBack()
        {
            (CadCommandSession session, DxfViewport viewport) = Twisted();
            string handle = viewport.Handle;
            Run(session, "-VIEW", "S", "TW1");
            CadDocument document = session.Document;
            document.ApplyEdit(
                "Turn",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "View", null, null) },
                s =>
                {
                    var v = (DxfViewport)s.Document.FindEntity(handle);
                    v.TwistAngle = 0.0;
                    v.ViewTarget = GeoPoint3.Origin;
                    v.ViewCenter = new GeoPoint2(10, 10);
                    v.ViewHeight = 20;
                }
            );

            Run(session, "-VIEW", "R", "TW1");

            var after = (DxfViewport)document.FindEntity(handle);
            Assert.Equal(Math.PI / 6.0, after.TwistAngle, 9);
            Assert.Equal(100.0, after.ViewTarget.X, 9);
            Assert.Equal(100.0, after.ViewTarget.Y, 9);
            Assert.Equal(0.0, after.ViewCenter.X, 9);
            Assert.Equal(50.0, after.ViewHeight, 9);
            Run(session, "U");
            after = (DxfViewport)document.FindEntity(handle);
            Assert.Equal(0.0, after.TwistAngle, 9);
            Assert.Equal(10.0, after.ViewCenter.X, 9);
        }

        [Fact]
        public void U_GivesBackTheTwistOfAViewSavedOver()
        {
            (CadCommandSession session, DxfViewport viewport) = Twisted();
            string handle = viewport.Handle;
            Run(session, "-VIEW", "S", "TW1");
            CadDocument document = session.Document;
            document.ApplyEdit(
                "Turn",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "View", null, null) },
                s => ((DxfViewport)s.Document.FindEntity(handle)).TwistAngle = 0.0
            );

            Run(session, "-VIEW", "S", "TW1", "Y");
            Assert.Equal(0.0, document.Database.ViewTable["TW1"].ViewTwist, 9);
            Run(session, "U");

            DxfViewTableRecord view = document.Database.ViewTable["TW1"];
            Assert.Equal(Math.PI / 6.0, view.ViewTwist, 9);
            Assert.Equal(100.0, view.Target.X, 9);
            Assert.Equal(65.625, view.Width, 9);
        }
    }
}
