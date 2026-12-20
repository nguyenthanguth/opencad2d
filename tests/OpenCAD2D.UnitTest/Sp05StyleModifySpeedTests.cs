using System;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.Sp04TableRecordFrameSpeedTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after a table style or a multileader style is written (Modify), on the plan of
    /// <see cref="Sp04TableRecordFrameSpeedTests"/>: 300 000 lines, a table in the style SCHED and a multileader in the style
    /// CALLOUT. The edit named the tables or multileaders drawn in the style as records of their own, but also wrote a plain
    /// change of a table, which drew every space again (0.2 s here, 3 s on a plan of 309 134 objects). Now only the table or
    /// the multileader is drawn again, and the 300 000 lines of the list are kept. The plan is drawn and the edit made before the
    /// clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Sp05StyleModifySpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static void FrameAfter(double seconds, Func<CadDocument, bool> edit) =>
            SpeedGuard.AssertWithin(
                seconds,
                () =>
                {
                    CadDocument document = Drawn();
                    Assert.True(edit(document));
                    return document;
                },
                Frame
            );

        [Fact]
        public void TheFrameAfterATableStyleIsModified_DoesNotDrawThe300000LinesAgain() => FrameAfter(0.07, d =>
            {
                CadTableStyleSettings settings = CadTableStyleSettings.Of(
                    CadTableStyleEditor.Find(d.Database, "SCHED")
                );
                settings.Cell(DxfRowType.DataRow).TextHeight = 9.0;
                return CadTableStyleEditor.Apply(d, "SCHED", settings).Succeeded;
            });

        [Fact]
        public void TheFrameAfterAMultileaderStyleIsModified_DoesNotDrawThe300000LinesAgain() => FrameAfter(0.07, d =>
            {
                CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(
                    CadMLeaderStyleEditor.Find(d.Database, "CALLOUT")
                );
                settings.ArrowSize = 6.0;
                return CadMLeaderStyleEditor.Apply(d, "CALLOUT", settings).Succeeded;
            });
    }
}
