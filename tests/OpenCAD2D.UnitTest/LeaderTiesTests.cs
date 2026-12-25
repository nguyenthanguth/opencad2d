using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A LEADER tied to an object (its DIMASSOC, as AutoCAD 2021's QLEADER ties one) pasted with that object.</summary>
    public class LeaderTiesTests
    {
        // A line 100 long from (0, 0) and a LEADER from its start, tied there.
        [Fact]
        public void ALeaderPastedWithItsLine_IsTiedToThePastedLineWhereItNowStands()
        {
            var db = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            var leader = new DxfLeader();
            leader.AppendVertex(line.StartPoint);
            leader.AppendVertex(new GeoPoint3(30, 40, 0));
            db.ModelSpace.AppendEntity(leader);
            // The library ties a leader only for its own readers.
            typeof(DxfDimension)
                .GetMethod("Tie", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(
                    null,
                    new object[]
                    {
                        leader,
                        new List<DxfOsnapPointRef>
                        {
                            new DxfOsnapPointRef(
                                0,
                                DxfOsnapType.StartPoint,
                                line.Handle,
                                0,
                                0.0,
                                line.StartPoint,
                                null
                            ),
                        },
                    }
                );
            CadDocument document = CadDocument.From(db, "led.dxf");
            CadCommandSession session = Session(document);
            session.Clipboard = new CadMemoryClipboard();

            Run(session, "COPYCLIP", new[] { line.Handle, leader.Handle }, Enter);
            Run(session, "PASTECLIP", P(0, 500));

            DxfLine pasted = Assert.Single(db.ModelSpace.OfType<DxfLine>(), l => l.Handle != line.Handle);
            DxfLeader led = Assert.Single(db.ModelSpace.OfType<DxfLeader>(), l => l.Handle != leader.Handle);
            var assoc = (DxfDimAssoc)
                typeof(DxfDimension)
                    .GetMethod("AssocOf", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { led });
            DxfOsnapPointRef reference = Assert.Single(assoc.PointReferences);
            Assert.Equal(pasted.Handle, reference.ObjectHandle);
            Assert.Equal(led.VertexAt(0).Y, reference.Point.Y, 6);
            Assert.Equal(pasted.StartPoint.Y, reference.Point.Y, 6);
        }
    }
}
