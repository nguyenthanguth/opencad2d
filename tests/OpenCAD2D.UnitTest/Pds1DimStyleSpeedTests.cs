using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after a dimension style is modified, on a plan of 300 000 lines and 300 dimensions, 10 of them in the
    /// style modified and the others in the style Standard (the frame is the display list and the pick index of model space, as
    /// the canvas asks them). The 10 dimensions are drawn again and the 300 000 lines kept, where every entity was drawn again:
    /// 0.25 s here, and now 0.03 s. The modify itself is made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Pds1DimStyleSpeedTests : IDisposable
    {
        private const int Lines = 300000;
        private const int Dimensions = 300;
        private const int InPlan = 10;

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadDocument Drawn()
        {
            var db = new DxfDatabase("AC1027");
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Plan" });

            for (int i = 0; i < Lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 3.0, 0)
                    )
                );
            }

            for (int i = 0; i < Dimensions; i++)
            {
                double x = (i % 20) * 200.0;
                double y = -100.0 - (i / 20) * 40.0;
                var dimension = new DxfRotatedDimension(
                    0.0,
                    new GeoPoint3(x, y, 0),
                    new GeoPoint3(x + 150, y, 0),
                    new GeoPoint3(x + 150, y + 10, 0),
                    string.Empty,
                    db.DimStyleTable[i < InPlan ? "Plan" : "Standard"]
                );
                var picture = new DxfBlockTableRecord { Name = "*D" };
                db.BlockTable.Add(picture);
                picture.AppendEntity(new DxfLine(new GeoPoint3(x, y + 10, 0), new GeoPoint3(x + 150, y + 10, 0)));
                dimension.DimBlock = picture;
                db.ModelSpace.AppendEntity(dimension);
            }

            CadDocument document = CadDocument.From(db, "pds1-speed.dxf");
            document.Regen();
            Frame(document);
            return document;
        }

        private static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        [Fact]
        public void TheFrameAfterModifyOfAStyle_Of10Dimensions_DrawsThe10_AndNotThe300000Lines()
        {
            SpeedGuard.AssertWithin(
                0.1,
                () =>
                {
                    CadDocument document = Drawn();
                    var values = CadDimStyleEditor.Read(document.Database.DimStyleTable["Plan"]);
                    values["Dimtxt"] = Convert.ToDouble(values["Dimtxt"]) * 2.0;
                    Assert.True(CadDimStyleEditor.Apply(document, "Plan", values).Succeeded);
                    return document;
                },
                Frame
            );
        }
    }
}
