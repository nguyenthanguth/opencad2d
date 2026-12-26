using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// An annotative dimension read from one drawing and inserted into another has a picture of its own at every scale: each
    /// context names a block the drawing has, and no two the same one.
    /// </summary>
    public class RemoteAnnotativeDimensionTests
    {
        private static CadDocument Scaled(string name)
        {
            var database = new DxfDatabase("AC1027");
            DxfObjectContextCollection scales = database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 50.0, 100.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            var style = new DxfDimStyleTableRecord { Name = "Annotative" };
            database.DimStyleTable.Add(style);
            style.Annotative = DxfAnnotativeStates.True;
            style.Dimscale = 0.0;
            database.Dimstyle = "Annotative";
            database.SetDimstyleData(style);
            database.Cannoscale = "1:50";
            return CadDocument.From(database, name);
        }

        [Fact]
        public void AnAnnotativeDimensionOfAnotherDrawingInsertedHasAPictureForEachScale()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument source = host.Add(Scaled("source.dxf"));
                CadDocument target = host.Add(Scaled("target.dxf"));
                var session = new CadCommandSession(source) { PickAperture = 1.0 };

                foreach (string input in new[] { "DIMLINEAR", "0,0", "2000,0", "1000,400" })
                {
                    session.Feed(input);
                }

                DxfDimension dimension = source.ModelSpace.Block.OfType<DxfDimension>().Single();

                foreach (
                    string input in new[]
                    {
                        "-OBJECTSCALE",
                        "(handent \"" + dimension.Handle + "\")",
                        "",
                        "A",
                        "1:100",
                        "",
                    }
                )
                {
                    session.Feed(input);
                }

                harness.Serve(host);
                var documents = harness.Connect().Documents;
                CadRemoteDocument into = documents.Single(d => d.Name == "target.dxf");
                into.Insert((DxfDimension)documents.Single(d => d.Name == "source.dxf").GetObject(dimension.Handle));
                into.CommitChanges();

                string[] names = host.OnAppThread(() =>
                    CadCommands
                        .ReadAnnotationScaleContexts(target.ModelSpace.Block.OfType<DxfDimension>().Single())
                        .Select(c =>
                            CadCommands
                                .ReadContextValues(c.Item, "AcDbDimensionObjectContextData", new[] { 2 })[2]
                                .Trim()
                        )
                        .ToArray()
                );
                Assert.Equal(2, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
                Assert.All(names, n => Assert.True(target.Database.BlockTable.Has(n), n + " is not there"));
            }
        }
    }
}
