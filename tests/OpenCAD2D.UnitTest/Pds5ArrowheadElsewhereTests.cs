using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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

        /// <summary>Two dimensions that share one picture, as a copy leaves them: an edit of one gives it a picture of its own.</summary>
        private static void WithSharedPictures(CadDocument document)
        {
            DxfDatabase db = document.Database;
            DxfRotatedDimension first = Pds1DimStyleDisplayTests.Dimension(db, 0, 900, "Standard");
            DxfRotatedDimension copy = Pds1DimStyleDisplayTests.Dimension(db, 0, 1000, "Standard");
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(copy);
            copy.DimBlock = first.DimBlock;
        }

        /// <summary>
        /// Makes an edit of a dimension whose picture is shared, which gives it a picture of its own: that anonymous block is no
        /// arrowhead, so the lines and the other entities keep their display items, as before the edit.
        /// </summary>
        private static void KeepsTheLines(Action<CadDocument, string> edit)
        {
            Pds4DimStyleAddDeleteTests.Check(
                "shared picture",
                WithSharedPictures,
                d =>
                {
                    DisplayList2 before = d.GetDisplay(d.ModelSpace);
                    int blocks = d.Database.BlockTable.Count();
                    edit(d, d.Database.ModelSpace.OfType<DxfRotatedDimension>().Last().Handle);
                    Assert.True(d.Database.BlockTable.Count() > blocks);
                    Assert.True(Pds1DimStyleDisplayTests.Shared(before, d.GetDisplay(d.ModelSpace)) >= 21);
                },
                false
            );
        }

        private static readonly Dictionary<string, object> DotArrow = new Dictionary<string, object>
        {
            ["Dimblk"] = "Dot",
        };

        [Fact]
        public void Override_OfAnArrowOnADimensionWithASharedPicture_DropsNoListOfTheOtherEntities()
        {
            KeepsTheLines(
                (d, handle) => Assert.True(CadDimStyleEditor.Override(d, new[] { handle }, DotArrow).Succeeded)
            );
        }

        [Fact]
        public void Override_OfATextHeightOnADimensionWithASharedPicture_DropsNoListOfTheOtherEntities()
        {
            KeepsTheLines(
                (d, handle) =>
                    Assert.True(
                        CadDimStyleEditor
                            .Override(d, new[] { handle }, new Dictionary<string, object> { ["Dimtxt"] = 7.0 })
                            .Succeeded
                    )
            );
        }

        [Fact]
        public void Dimoverride_OfAnArrowOnADimensionWithASharedPicture_DropsNoListOfTheOtherEntities()
        {
            KeepsTheLines(
                (d, handle) => Run(Session(d), "DIMOVERRIDE", "DIMBLK", "Dot", Enter, new[] { handle }, Enter)
            );
        }

        [Fact]
        public void Properties_Arrow1OfADimensionWithASharedPicture_DropsNoListOfTheOtherEntities()
        {
            KeepsTheLines(
                (d, handle) => Assert.True(CadPropertyEditor.Set(d, new[] { handle }, "Arrow 1", "Dot").Succeeded)
            );
        }

        [Fact]
        public void Properties_ArrowheadOfAMultileader_ThatMakesABlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "Properties, multileader Arrowhead Dot",
                null,
                d =>
                {
                    Assert.False(d.Database.BlockTable.Has("_Dot"));
                    Assert.True(
                        CadPropertyEditor.Set(d, new[] { HandleOf<DxfMLeader>(d) }, "Arrowhead", "Dot").Succeeded
                    );
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                WithAMultileaderAndAnInsertOfAMissingBlock
            );
        }

        private static CadDocument WithAMultileaderAndAnInsertOfAMissingBlock()
        {
            CadDocument document = BlankWithMLeaderStyle();
            Run(Session(document), "MLD", P(0, 0), P(30, 20), "B-12");
            DxfDatabase db = document.Database;
            var stand = new DxfBlockTableRecord { Name = "STANDIN" };
            db.BlockTable.Add(stand);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(500, 500, 0), stand));
            string text = Regex.Replace(db.ToText(), "(AcDbBlockReference\r?\n\\s*2\r?\n)STANDIN", "$1_Dot");
            CadDocument made = CadDocument.From(DxfDatabase.Parse(text), "pds5-mleader.dxf");
            made.Regen();
            Pds1DimStyleDisplayTests.Frames(made);
            return made;
        }

        [Fact]
        public void SetEach_OfADifferentArrowForEachLeader_ThatMakesBlocksAnInsertAlreadyNames_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "Properties, each leader its Arrow",
                d =>
                {
                    WithALeaderAndADimension(d);
                    var second = new DxfLeader { DimensionStyleName = "Standard" };
                    second.AppendVertex(new GeoPoint3(110, 800, 0));
                    second.AppendVertex(new GeoPoint3(140, 830, 0));
                    d.Database.ModelSpace.AppendEntity(second);
                },
                d =>
                {
                    List<DxfLeader> leaders = d.Database.ModelSpace.OfType<DxfLeader>().ToList();
                    CadEditResult result = CadPropertyEditor.SetEach(
                        d,
                        "Arrow",
                        new[]
                        {
                            new KeyValuePair<string, string>(leaders[0].Handle, "Dot"),
                            new KeyValuePair<string, string>(leaders[1].Handle, "Box"),
                        }
                    );
                    Assert.True(result.Succeeded, result.Message);
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                    Assert.True(d.Database.BlockTable.Has("_BoxBlank"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }
    }
}
