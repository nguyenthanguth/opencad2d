using System;
using System.IO;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>DIMEX and DIMIM, the Express Tools commands: dimension styles written to a text file and read back.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void DimEx_ThenDimIm_GivesTheStyleAndItsTextStyle_KeepOrOverwrite()
        {
            string file = Path.Combine(Path.GetTempPath(), "dimex-" + Guid.NewGuid().ToString("N") + ".dim");

            try
            {
                CadDocument source = Metric();
                source.Database.TextStyleTable.Add(
                    new DxfTextStyleTableRecord { Name = "Words", FileName = "arial.ttf" }
                );
                Assert.True(
                    CadDimStyleEditor
                        .Add(
                            source,
                            "Mine",
                            "ISO-25",
                            new System.Collections.Generic.Dictionary<string, object>
                            {
                                ["Dimtxt"] = 7.0,
                                ["Dimtxsty"] = "Words",
                            }
                        )
                        .Succeeded
                );
                CadCommandSession session = Session(source);
                Run(session, "DIMEX", file, "Mine");
                Assert.False(session.IsRunning);
                Assert.Contains("1 dimension style(s) exported", string.Join("|", session.History));

                CadDocument target = Metric();
                session = Session(target);
                Run(session, "DIMIM", file);

                Assert.Contains("1 dimension style(s) imported.", session.History);
                Assert.Equal(7.0, target.Database.DimStyleTable["Mine"].Dimtxt, 9);
                Assert.Equal("Words", target.Database.DimStyleTable["Mine"].Dimtxsty.Name);
                Assert.Equal("arial.ttf", target.Database.TextStyleTable["Words"].FileName);
                Assert.Equal("DIMIM", target.NextUndo.Name);
                Assert.True(target.Undo());
                Assert.False(target.Database.DimStyleTable.Has("Mine"));
                Assert.True(target.Redo());
                AssertReopens(target);

                Assert.True(
                    CadDimStyleEditor
                        .Apply(
                            target,
                            "Mine",
                            new System.Collections.Generic.Dictionary<string, object> { ["Dimtxt"] = 3.0 }
                        )
                        .Succeeded
                );
                session = Session(target);
                Run(session, "DIMIM", file, Enter);
                Assert.Equal(3.0, target.Database.DimStyleTable["Mine"].Dimtxt, 9);
                Run(session, "DIMIM", file, "Overwrite");
                Assert.Equal(7.0, target.Database.DimStyleTable["Mine"].Dimtxt, 9);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
