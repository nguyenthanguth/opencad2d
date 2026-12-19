using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The other ways an arrowhead block is made while an INSERT already names it (see <see cref="Pds5DimblkSystemVariableTests"/>):
    /// the Properties palette on a leader or a dimension, and DIMOVERRIDE. Every space draws as after a regeneration.
    /// </summary>
    public sealed class Pds5ArrowheadElsewhereTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static void WithALeaderAndADimension(CadDocument document)
        {
            DxfDatabase db = document.Database;
            var leader = new DxfLeader { DimensionStyleName = "Standard" };
            leader.AppendVertex(new GeoPoint3(10, 800, 0));
            leader.AppendVertex(new GeoPoint3(40, 830, 0));
            db.ModelSpace.AppendEntity(leader);
            db.ModelSpace.AppendEntity(Pds1DimStyleDisplayTests.Dimension(db, 0, 900, "Standard"));
        }

        private static string HandleOf<T>(CadDocument document)
            where T : DxfEntity => document.Database.ModelSpace.OfType<T>().First().Handle;

        [Fact]
        public void Properties_ArrowOfALeader_ThatMakesABlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "Properties, leader Arrow Dot",
                WithALeaderAndADimension,
                d =>
                {
                    Assert.False(d.Database.BlockTable.Has("_Dot"));
                    Assert.True(CadPropertyEditor.Set(d, new[] { HandleOf<DxfLeader>(d) }, "Arrow", "Dot").Succeeded);
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Fact]
        public void Properties_Arrow1OfADimension_ThatMakesABlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "Properties, dimension Arrow 1 Dot",
                WithALeaderAndADimension,
                d =>
                {
                    Assert.False(d.Database.BlockTable.Has("_Dot"));
                    Assert.True(
                        CadPropertyEditor.Set(d, new[] { HandleOf<DxfRotatedDimension>(d) }, "Arrow 1", "Dot").Succeeded
                    );
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Fact]
        public void Dimoverride_OfDimblk_ThatMakesABlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "DIMOVERRIDE DIMBLK Dot",
                WithALeaderAndADimension,
                d =>
                {
                    Assert.False(d.Database.BlockTable.Has("_Dot"));
                    Run(
                        Session(d),
                        "DIMOVERRIDE",
                        "DIMBLK",
                        "Dot",
                        Enter,
                        new[] { HandleOf<DxfRotatedDimension>(d) },
                        Enter
                    );
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Fact]
        public void Override_OfDimblkThroughTheEditor_ThatMakesABlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "Override, dimension Dimblk Dot",
                WithALeaderAndADimension,
                d =>
                    Assert.True(
                        CadDimStyleEditor
                            .Override(
                                d,
                                new[] { HandleOf<DxfRotatedDimension>(d) },
                                new Dictionary<string, object> { ["Dimblk"] = "Dot" }
                            )
                            .Succeeded
                    ),
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Fact]
        public void Override_OfDimblkOfTheCurrentStyle_ThatMakesABlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "Override, current style Dimblk Dot",
                null,
                d =>
                    Assert.True(
                        CadDimStyleEditor
                            .Override(d, null, new Dictionary<string, object> { ["Dimblk"] = "Dot" })
                            .Succeeded
                    ),
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Fact]
        public void Properties_ArrowOfALeader_WhereNoInsertNamesTheBlock_IsAsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "Properties, leader Arrow Dot, no insert",
                WithALeaderAndADimension,
                d =>
                {
                    Assert.True(CadPropertyEditor.Set(d, new[] { HandleOf<DxfLeader>(d) }, "Arrow", "Dot").Succeeded);
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false
            );
        }

        [Fact]
        public void Qleader_SettingsThatMakeAnArrowheadBlockAnInsertAlreadyNamed_DrawItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "QLEADER Settings, arrow Dot",
                null,
                d =>
                {
                    CadCommandSession session = Session(d);
                    session.UiRequested += (s, e) =>
                    {
                        if (e.Payload is CadQLeaderRequest request)
                        {
                            request.Arrow = "Dot";
                            request.Action = CadDialogAction.Ok;
                            e.Handled = true;
                        }
                    };
                    Run(session, "QLEADER", "S");
                    session.Escape();
                    Assert.False(session.IsRunning);
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }
    }
}
