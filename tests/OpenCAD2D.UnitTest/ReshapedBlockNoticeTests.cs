using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A dynamic block reshaped without the entities of its definition that are not read says so on the command line.</summary>
    public class ReshapedBlockNoticeTests
    {
        private const string Said =
            "Entities of the DWG that are not read are not in the reshaped block OC_PANEL: MESH 1.";

        [Fact]
        public void ReshapingABlockWithAMeshNotRead_SaysSoOnTheCommandLine()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "OC_PANEL", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var edge = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0));
            block.AppendEntity(edge);
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 200 })
            );
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), new DxfEntity[] { edge });
            var insert = new DxfBlockReference(new GeoPoint3(1000, 500, 0), block);
            db.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(db, "panel.dxf");
            KeepAMeshUnread(document, block);
            CadCommandSession session = Session(document);

            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Width", "200").Succeeded);

            Assert.Single(session.History, line => line == Said);
        }

        // Makes the drawing keep a MESH of the definition unread, as one read from a DWG does.
        private static void KeepAMeshUnread(CadDocument document, DxfBlockTableRecord block)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Assembly library = typeof(DxfDatabase).Assembly;
            object file = typeof(DxfDatabase).GetProperty("File", Any).GetValue(document.Database);
            Type type = library.GetType("GeometryHelper.Dwg.DwgRawObject");
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
            object raw = Activator.CreateInstance(type, true);
            type.GetField("Name", Any).SetValue(raw, "MESH");
            type.GetField("Version", Any).SetValue(raw, 1032);
            type.GetField("Handle", Any).SetValue(raw, 0xFFF0UL);
            type.GetField("Owner", Any).SetValue(raw, Convert.ToUInt64(block.Handle, 16));
            Type entity = library.GetType("GeometryHelper.Dwg.DwgRawEntity");
            type.GetField("Entity", Any).SetValue(raw, Activator.CreateInstance(entity, true));
            list.Add(raw);
            file.GetType().GetProperty("RawObjects", Any).SetValue(file, list);
        }
    }
}
