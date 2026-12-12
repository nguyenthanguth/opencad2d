using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The <c>set_dynamic_property</c> and <c>reset_block</c> edits of <see cref="CadMake"/>: a property of a dynamic INSERT set
    /// as the Custom group of Properties sets it, and RESETBLOCK, each one undo step.
    /// </summary>
    public class DynamicBlockMakeTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        private static DxfBlockReference Insert(CadDocument document, string handle) =>
            (DxfBlockReference)document.FindEntity(handle);

        private static object ValueOf(CadDocument document, string handle, string name) =>
            Insert(document, handle).DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == name).Value;

        private static bool HasLine(DxfBlockReference insert, double x1, double y1, double x2, double y2) =>
            insert
                .BlockTableRecord.OfType<DxfLine>()
                .Any(l =>
                    !l.IsErased
                    && l.StartPoint.IsEqualTo(new GeoPoint3(x1, y1, 0), Tol)
                    && l.EndPoint.IsEqualTo(new GeoPoint3(x2, y2, 0), Tol)
                );

        private static IReadOnlyList<string> Set(CadDocument document, string handle, string name, string value) =>
            CadMake.Run(
                document,
                "set_dynamic_property",
                new CadMakeArgs().Set("handles", new[] { handle }).Set("name", name).Set("value", value)
            );

        private static IReadOnlyList<string> Reset(CadDocument document, params string[] handles) =>
            CadMake.Run(document, "reset_block", new CadMakeArgs().Set("handles", handles));

        [Fact]
        public void TheWidthOfADoor_IsSnappedToItsValueSet_AsOneUndoStep()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Door(out string handle), "door.dxf");

            IReadOnlyList<string> changed = Set(document, handle, "Width", "1130");

            Assert.Equal(new[] { handle }, changed);
            Assert.Equal(1100.0, (double)ValueOf(document, handle, "Width"), 9);
            DxfBlockReference insert = Insert(document, handle);
            Assert.Equal("DOOR", insert.DynamicBlockTableRecord.Name);
            Assert.True(HasLine(insert, 1100, 0, 1100, 50));
            Assert.True(HasLine(insert, 0, 0, 1100, 0));
            Assert.True(document.Undo());
            Assert.Equal(900.0, (double)ValueOf(document, handle, "Width"), 9);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void TheStateOfASign_HidesTheGeometryOfTheOtherState()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Sign(out string handle), "sign.dxf");

            Set(document, handle, "Visibility1", "Tick");

            Assert.Equal("Tick", ValueOf(document, handle, "Visibility1"));
            DxfBlockReference insert = Insert(document, handle);
            Assert.Contains(insert.BlockTableRecord.OfType<DxfLine>(), l =>
                l.Visible && l.EndPoint.IsEqualTo(new GeoPoint3(20, 10, 0), Tol)
            );
            Assert.DoesNotContain(insert.BlockTableRecord.OfType<DxfLine>(), l =>
                l.Visible && l.EndPoint.IsEqualTo(new GeoPoint3(40, 40, 0), Tol)
            );
            Assert.True(document.Undo());
            Assert.Equal("Cross", ValueOf(document, handle, "Visibility1"));
        }

        [Fact]
        public void TheAngleOfANeedle_IsTypedInDegrees()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Needle(out string handle), "needle.dxf");

            Set(document, handle, "Angle1", "90");

            Assert.Equal(Math.PI / 2, (double)ValueOf(document, handle, "Angle1"), 9);
            Assert.True(HasLine(Insert(document, handle), 50, 25, 50, 55));
        }

        [Fact]
        public void TheSizeOfAPanel_SetsItsWidthAndItsHeight()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Panel(out string handle), "panel.dxf");

            Set(document, handle, "Size", "Large");

            Assert.Equal("Large", ValueOf(document, handle, "Size"));
            Assert.Equal(200.0, (double)ValueOf(document, handle, "Width"), 9);
            Assert.Equal(80.0, (double)ValueOf(document, handle, "Height"), 9);
        }

        [Fact]
        public void ResetBlock_PutsEveryPropertyBackToTheDefinition_AsOneUndoStep()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Door(out string handle), "door.dxf");
            Set(document, handle, "Width", "1200");

            IReadOnlyList<string> reset = Reset(document, handle);

            Assert.Equal(new[] { handle }, reset);
            Assert.Equal(900.0, (double)ValueOf(document, handle, "Width"), 9);
            Assert.True(document.Undo());
            Assert.Equal(1200.0, (double)ValueOf(document, handle, "Width"), 9);
            Assert.True(document.Undo());
            Assert.Equal(900.0, (double)ValueOf(document, handle, "Width"), 9);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void ResetBlock_PassesOverWhatIsNotADynamicBlock_AndMakesNoUndoStep()
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out _);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
            database.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(database, "door.dxf");

            IReadOnlyList<string> reset = Reset(document, line.Handle, "FFFF");

            Assert.Empty(reset);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void AnEditOfSeveralBlockReferences_ChangesOnlyThoseThatHaveTheProperty()
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string door);
            DynamicBlockDrawings.Sign(out string sign, database);
            CadDocument document = CadDocument.From(database, "two.dxf");

            IReadOnlyList<string> changed = CadMake.Run(
                document,
                "set_dynamic_property",
                new CadMakeArgs().Set("handles", new[] { door, sign }).Set("name", "Visibility1").Set("value", "Tick")
            );

            Assert.Equal(new[] { sign }, changed);
            Assert.Equal("Tick", ValueOf(document, sign, "Visibility1"));
            Assert.Equal(900.0, (double)ValueOf(document, door, "Width"), 9);
            Assert.True(document.Undo());
            Assert.Equal("Cross", ValueOf(document, sign, "Visibility1"));
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void AReadOnlyProperty_IsRefusedAsReadOnly_AndTheDrawingIsLeftAsItWas()
        {
            string folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "opencad2d-dynro-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(folder);

            try
            {
                string path = System.IO.Path.Combine(folder, "panel.dxf");
                CadDocument.From(DynamicBlockDrawings.Panel(out string handle), "panel.dxf").SaveAs(path);
                DynamicBlockDrawings.MakeLookupReadOnly(path);
                CadDocument document = CadDocument.Open(path);

                Assert.Equal(
                    "The property Size is read only.",
                    Assert.Throws<InvalidOperationException>(() => Set(document, handle, "Size", "Large")).Message
                );
                Assert.Equal("Small", ValueOf(document, handle, "Size"));
                Assert.False(document.CanUndo);
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ABadValueANoSuchPropertyAndAMissingArgument_AreRefusedInTheWordsOfTheProperties()
        {
            CadDocument door = CadDocument.From(DynamicBlockDrawings.Door(out string doorHandle), "door.dxf");
            CadDocument sign = CadDocument.From(DynamicBlockDrawings.Sign(out string signHandle), "sign.dxf");

            Assert.Equal(
                "The value of Width must be a number.",
                Assert.Throws<InvalidOperationException>(() => Set(door, doorHandle, "Width", "wide")).Message
            );
            Assert.Equal(
                "No dynamic block selected has the property NoSuch.",
                Assert.Throws<InvalidOperationException>(() => Set(door, doorHandle, "NoSuch", "1")).Message
            );
            Assert.Equal(
                "The visibility parameter Visibility1 has no state named Nope.",
                Assert.Throws<InvalidOperationException>(() => Set(sign, signHandle, "Visibility1", "Nope")).Message
            );
            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(door, "set_dynamic_property", new CadMakeArgs().Set("name", "Width").Set("value", "1"))
            );
            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    door,
                    "set_dynamic_property",
                    new CadMakeArgs().Set("handles", new[] { doorHandle }).Set("value", "1")
                )
            );
            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    door,
                    "set_dynamic_property",
                    new CadMakeArgs().Set("handles", new[] { doorHandle }).Set("name", "Width")
                )
            );
            Assert.Throws<ArgumentException>(() => CadMake.Run(door, "reset_block", new CadMakeArgs()));
            Assert.False(door.CanUndo);
            Assert.False(sign.CanUndo);
        }
    }
}
