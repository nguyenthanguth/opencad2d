using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The time a command that changes many objects takes on a big drawing (audit pse2): on a drawing of 309 000 entities
    /// QDIM of 500 lines took 15 s, CHANGE of 250 lines 4.5 s and SPELL Change all of 100 texts 3.2 s, because every one of the
    /// changes they made was announced to everything that watches the drawing, and each of those read all the entities again.
    /// The drawing here is 50 000 lines, with the same listeners a window attaches (one that reads the entity count).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class PerChangeCostSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>A drawing of the given count of lines in a grid, with the lines to work on first: they run up from y = 20 000.</summary>
        private static CadDocument Big(int filler, int work, out List<string> handles)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < filler; i++)
            {
                double x = (i % 250) * 10.0;
                double y = (i / 250) * 10.0;
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0))
                );
            }

            handles = new List<string>();

            for (int i = 0; i < work; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 100.0, 20000, 0), new GeoPoint3(i * 100.0, 20200, 0));
                database.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            CadDocument document = CadDocument.From(database, "big.dxf");

            // What the window does on every change: read the count of entities for the line under the file's name.
            document.Changed += (sender, e) => _ = document.EntityCount;
            return document;
        }

        [Fact]
        public void Apply_250EditsInOneCommandOnADrawingOf50000Entities_TakeLessThan300Milliseconds()
        {
            SpeedGuard.AssertWithin(
                0.3,
                () => Big(50000, 0, out _),
                document =>
                {
                    document.BeginGroup("many");

                    try
                    {
                        for (int i = 0; i < 250; i++)
                        {
                            double x = i * 100.0;
                            document.ApplyEdit("Add", null, s =>
                                s.Append(
                                    document.ModelSpace,
                                    new DxfLine(new GeoPoint3(x, 30000, 0), new GeoPoint3(x, 30100, 0))
                                )
                            );
                        }
                    }
                    finally
                    {
                        document.EndGroup();
                    }
                }
            );
        }

        [Fact]
        public void Change_ChangePointOf250LinesOnADrawingOf50000Entities_TakesLessThan600Milliseconds()
        {
            SpeedGuard.AssertWithin(
                0.6,
                () =>
                {
                    CadDocument document = Big(50000, 250, out List<string> handles);
                    CadCommandSession session = Session(document);
                    session.Tolerance = Tolerance.Default;
                    return (document, session, handles);
                },
                state =>
                {
                    Run(state.session, "CHANGE", state.handles.ToArray(), Enter, P(300, 20000));
                    Assert.False(state.session.IsRunning);
                }
            );
        }

        [Fact]
        public void Qdim_ContinuousOf250LinesOnADrawingOf50000Entities_TakesLessThanASecond()
        {
            SpeedGuard.AssertWithin(
                1.0,
                () =>
                {
                    CadDocument document = Big(50000, 250, out List<string> handles);
                    CadCommandSession session = Session(document);
                    session.Tolerance = Tolerance.Default;
                    return (document, session, handles);
                },
                state =>
                {
                    Run(state.session, "QDIM", state.handles.ToArray(), Enter, "Continuous", P(10000, 19900));
                    Assert.False(state.session.IsRunning);
                    Assert.Equal(249, All<DxfRotatedDimension>(state.document.ModelSpace).Count);
                }
            );
        }
    }
}
