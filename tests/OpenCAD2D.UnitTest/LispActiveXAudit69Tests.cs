using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit69 rows 1 to 4 of the Visual LISP ActiveX object model:
    /// space/block <c>Add*</c> and <c>InsertBlock</c> methods, entity transforms and geometry methods,
    /// table collection <c>Add</c> and writable table-record properties, and members of
    /// <c>IAcadPoint</c>, <c>IAcadEllipse</c>, <c>IAcadSpline</c> and <c>IAcadLWPolyline</c>.
    /// </summary>
    public sealed class LispActiveXAudit69Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Scene(out CadDocument document)
        {
            document = CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf");
            DxfDatabase database = document.Database;
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked", ColorIndex = 3 });
            database.LayerTable["Locked"].IsLocked = true;

            var tagBlock = new DxfBlockTableRecord { Name = "TAGGED", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(tagBlock);
            tagBlock.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "dflt", "TAG1", "Prompt", null) { Height = 2.5 }
            );
            tagBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));

            var emptyBlock = new DxfBlockTableRecord { Name = "EMPTYBLK", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(emptyBlock);

            var session = new CadCommandSession(document);
            session.Feed("(vl-load-com)");
            session.Feed("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            session.Feed("(setq ms (vla-get-ModelSpace doc))");
            session.Feed("(setq ps (vla-get-PaperSpace doc))");
            session.Feed("(setq blks (vla-get-Blocks doc))");
            session.Feed("(setq blk (vla-Item blks \"EMPTYBLK\"))");
            return session;
        }

        private static string Value(CadCommandSession session, string form)
        {
            string line = session.Lisp.Run(form).Output;
            return Regex.Replace(line, " [0-9a-f]{16}>", " @>");
        }

        private static string Error(CadCommandSession session, string form)
        {
            string line = session.Lisp.Run(form).Output;
            Assert.StartsWith("; error: ", line);
            return line.Substring("; error: ".Length);
        }

        #region Row 1: Block/Space Add* and InsertBlock

        [Fact]
        public void Row1_BlockAndSpaceAddMethods_AreRegisteredAsSubrsWithAutoCadCasing()
        {
            // AutoCAD 2021 (accoreconsole vx69a-01): all 8 are SUBR with exact casing after (vl-load-com).
            CadCommandSession session = Scene(out _);

            Assert.Equal(
                "(SUBR SUBR SUBR SUBR SUBR SUBR SUBR SUBR)",
                Value(
                    session,
                    "(mapcar 'type (list vla-AddLine vla-AddCircle vla-AddArc vla-AddLightWeightPolyline vla-AddText vla-AddMText vla-AddPoint vla-InsertBlock))"
                )
            );
            Assert.Equal(
                "\"(vla-AddLine vla-AddCircle vla-AddArc vla-AddLightWeightPolyline vla-AddText vla-AddMText vla-AddPoint vla-InsertBlock)\"",
                Value(
                    session,
                    "(vl-prin1-to-string '(vla-addline vla-addcircle vla-addarc vla-addlightweightpolyline vla-addtext vla-addmtext vla-addpoint vla-insertblock))"
                )
            );
            Assert.Equal("T", Value(session, "(vlax-method-applicable-p ms 'AddLine)"));
            Assert.Equal("T", Value(session, "(vlax-method-applicable-p ps 'AddCircle)"));
            Assert.Equal("T", Value(session, "(vlax-method-applicable-p blk 'InsertBlock)"));
        }

        [Fact]
        public void Row1_AddMethodsOnModelSpace_CreateEntitiesWithExpectedGeometryAndUndo()
        {
            CadCommandSession session = Scene(out CadDocument doc);

            Assert.Equal(
                "#<VLA-OBJECT IAcadLine @>",
                Value(session, "(setq ln (vla-AddLine ms (vlax-3d-point 0 0 0) (vlax-3d-point 10 5 0)))")
            );
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(vlax-get ln 'StartPoint)"));
            Assert.Equal("(10.0 5.0 0.0)", Value(session, "(vlax-get ln 'EndPoint)"));

            Assert.Equal(
                "#<VLA-OBJECT IAcadCircle @>",
                Value(session, "(setq ci (vla-AddCircle ms (vlax-3d-point 5 6 0) 3.5))")
            );
            Assert.Equal("(5.0 6.0 0.0)", Value(session, "(vlax-get ci 'Center)"));
            Assert.Equal("3.5", Value(session, "(vla-get-Radius ci)"));

            Assert.Equal(
                "#<VLA-OBJECT IAcadArc @>",
                Value(session, "(setq ar (vla-AddArc ms (vlax-3d-point 1 2 0) 4.0 0.0 1.5))")
            );
            Assert.Equal("4.0", Value(session, "(vla-get-Radius ar)"));
            Assert.Equal("1.5", Value(session, "(vla-get-EndAngle ar)"));

            Assert.Equal(
                "#<VLA-OBJECT IAcadLWPolyline @>",
                Value(
                    session,
                    "(setq pl (vla-AddLightWeightPolyline ms (vlax-make-variant (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 5)) '(0 0 10 0 10 5)))))"
                )
            );
            Assert.Equal("(0.0 0.0 10.0 0.0 10.0 5.0)", Value(session, "(vlax-get pl 'Coordinates)"));

            Assert.Equal(
                "#<VLA-OBJECT IAcadText @>",
                Value(session, "(setq tx (vla-AddText ms \"Hello\" (vlax-3d-point 2 3 0) 2.5))")
            );
            Assert.Equal("\"Hello\"", Value(session, "(vla-get-TextString tx)"));
            Assert.Equal("2.5", Value(session, "(vla-get-Height tx)"));
            Assert.Equal("(2.0 3.0 0.0)", Value(session, "(vlax-get tx 'InsertionPoint)"));

            Assert.Equal(
                "#<VLA-OBJECT IAcadMText @>",
                Value(session, "(setq mt (vla-AddMText ms (vlax-3d-point 4 5 0) 20.0 \"Line1\\\\PLine2\"))")
            );
            Assert.Equal("\"Line1\\\\PLine2\"", Value(session, "(vla-get-TextString mt)"));
            Assert.Equal("20.0", Value(session, "(vla-get-Width mt)"));
            Assert.Equal("(4.0 5.0 0.0)", Value(session, "(vlax-get mt 'InsertionPoint)"));

            Assert.Equal(
                "#<VLA-OBJECT IAcadPoint @>",
                Value(session, "(setq pt (vla-AddPoint ms (vlax-3d-point 7 8 9)))")
            );
            var dbPt = Assert.IsType<DxfDBPoint>(doc.FindEntity(Value(session, "(vla-get-Handle pt)").Trim('"')));
            Assert.True(dbPt.Position.IsEqualTo(new GeoPoint3(7, 8, 9), Tolerance.Default));

            Assert.Equal(
                "#<VLA-OBJECT IAcadBlockReference @>",
                Value(session, "(setq ins (vla-InsertBlock ms (vlax-3d-point 10 20 0) \"TAGGED\" 2.0 3.0 1.0 0.5))")
            );
            Assert.Equal("\"TAGGED\"", Value(session, "(vla-get-Name ins)"));
            Assert.Equal("2.0", Value(session, "(vla-get-XScaleFactor ins)"));
            Assert.Equal("3.0", Value(session, "(vla-get-YScaleFactor ins)"));
            Assert.Equal("0.5", Value(session, "(vla-get-Rotation ins)"));
            Assert.Equal(":vlax-true", Value(session, "(vla-get-HasAttributes ins)"));

            Assert.Equal("8", Value(session, "(vla-get-Count ms)"));
            session.Feed("U");
            Assert.Equal("0", Value(session, "(vla-get-Count ms)"));
        }

        [Fact]
        public void Row1_AddMethodsWorkOnPaperSpaceAndBlockDefinitions_AndViaVlaxInvoke()
        {
            CadCommandSession session = Scene(out _);

            Assert.Equal("#<VLA-OBJECT IAcadLine @>", Value(session, "(vlax-invoke ps 'AddLine '(0 0 0) '(5 0 0))"));
            Assert.Equal("1", Value(session, "(vla-get-Count ps)"));

            Assert.Equal("#<VLA-OBJECT IAcadCircle @>", Value(session, "(vlax-invoke blk 'AddCircle '(1 2 0) 3.0)"));
            Assert.Equal(
                "#<VLA-OBJECT IAcadLWPolyline @>",
                Value(session, "(vlax-invoke blk 'AddLightWeightPolyline '(0 0 4 0 4 4))")
            );
            Assert.Equal("2", Value(session, "(vla-get-Count blk)"));
        }

        [Fact]
        public void Row1_AddMethods_ValidateInvalidArgumentsAndCircularBlocks()
        {
            CadCommandSession session = Scene(out _);

            Assert.StartsWith("Automation Error.", Error(session, "(vla-AddCircle ms (vlax-3d-point 0 0 0) 0.0)"));
            Assert.StartsWith("Automation Error.", Error(session, "(vla-AddCircle ms (vlax-3d-point 0 0 0) -2.0)"));
            Assert.StartsWith("Automation Error.", Error(session, "(vla-AddArc ms (vlax-3d-point 0 0 0) 0.0 0.0 1.0)"));
            Assert.StartsWith("Automation Error.", Error(session, "(vla-AddText ms \"hi\" (vlax-3d-point 0 0 0) 0.0)"));
            Assert.StartsWith(
                "Automation Error.",
                Error(session, "(vla-AddMText ms (vlax-3d-point 0 0 0) -1.0 \"hi\")")
            );
            Assert.StartsWith(
                "Automation Error.",
                Error(session, "(vla-InsertBlock ms (vlax-3d-point 0 0 0) \"NOSUCH\" 1 1 1 0)")
            );
            Assert.StartsWith(
                "Automation Error.",
                Error(session, "(vla-InsertBlock ms (vlax-3d-point 0 0 0) \"TAGGED\" 0 1 1 0)")
            );
            Assert.StartsWith(
                "Automation Error.",
                Error(session, "(vla-InsertBlock blk (vlax-3d-point 0 0 0) \"EMPTYBLK\" 1 1 1 0)")
            );
        }

        #endregion

        #region Row 2: Entity transforms, Offset, Explode, IntersectWith, Erase

        [Fact]
        public void Row2_EntityTransformAndGeometryMethods_AreRegisteredAsSubrsWithAutoCadCasing()
        {
            // AutoCAD 2021 (accoreconsole vx69a-01 & COM Interop reflection).
            CadCommandSession session = Scene(out _);
            session.Feed("(setq ln (vla-AddLine ms (vlax-3d-point 0 0 0) (vlax-3d-point 10 0 0)))");
            session.Feed("(setq pl (vlax-invoke ms 'AddLightWeightPolyline '(0 0 10 0 10 5)))");
            session.Feed("(setq pt (vla-AddPoint ms (vlax-3d-point 1 2 0)))");

            Assert.Equal(
                "(SUBR SUBR SUBR SUBR SUBR SUBR SUBR SUBR SUBR SUBR)",
                Value(
                    session,
                    "(mapcar 'type (list vla-Move vla-Copy vla-Rotate vla-ScaleEntity vla-Mirror vla-Offset vla-TransformBy vla-Explode vla-IntersectWith vla-Erase))"
                )
            );
            Assert.Equal(
                "\"(vla-Move vla-Copy vla-Rotate vla-ScaleEntity vla-Mirror vla-Offset vla-TransformBy vla-Explode vla-IntersectWith vla-Erase)\"",
                Value(
                    session,
                    "(vl-prin1-to-string '(vla-move vla-copy vla-rotate vla-scaleentity vla-mirror vla-offset vla-transformby vla-explode vla-intersectwith vla-erase))"
                )
            );

            Assert.Equal("T", Value(session, "(vlax-method-applicable-p ln 'Move)"));
            Assert.Equal("T", Value(session, "(vlax-method-applicable-p ln 'Offset)"));
            Assert.Equal("nil", Value(session, "(vlax-method-applicable-p ln 'Explode)"));
            Assert.Equal("T", Value(session, "(vlax-method-applicable-p pl 'Explode)"));
            Assert.Equal("nil", Value(session, "(vlax-method-applicable-p pt 'Offset)"));
            Assert.Equal("T", Value(session, "(vlax-method-applicable-p pt 'TransformBy)"));
        }

        [Fact]
        public void Row2_MoveRotateScaleTransformBy_ModifyEntityInPlaceAndRefuseLockedLayer()
        {
            CadCommandSession session = Scene(out _);
            session.Feed("(setq ln (vla-AddLine ms (vlax-3d-point 0 0 0) (vlax-3d-point 10 0 0)))");
            session.Feed("(setq ci (vla-AddCircle ms (vlax-3d-point 10 0 0) 5.0))");
            session.Feed("(setq lk (vla-AddLine ms (vlax-3d-point 0 0 0) (vlax-3d-point 5 0 0)))");
            session.Feed("(vla-put-Layer lk \"Locked\")");

            // Move in 3D
            Assert.Equal("nil", Value(session, "(vla-Move ln (vlax-3d-point 0 0 0) (vlax-3d-point 5 10 3))"));
            Assert.Equal("(5.0 10.0 3.0)", Value(session, "(vlax-get ln 'StartPoint)"));
            Assert.Equal("(15.0 10.0 3.0)", Value(session, "(vlax-get ln 'EndPoint)"));

            // Rotate 90 degrees CCW about (5, 10, 0)
            Assert.Equal("nil", Value(session, "(vla-Rotate ln (vlax-3d-point 5 10 0) (/ pi 2.0))"));
            Assert.Equal("T", Value(session, "(equal (vlax-get ln 'EndPoint) '(5.0 20.0 3.0) 1e-9)"));

            // ScaleEntity about origin
            Assert.Equal("nil", Value(session, "(vla-ScaleEntity ci (vlax-3d-point 0 0 0) 2.0)"));
            Assert.Equal("(20.0 0.0 0.0)", Value(session, "(vlax-get ci 'Center)"));
            Assert.Equal("10.0", Value(session, "(vla-get-Radius ci)"));
            Assert.StartsWith("Automation Error.", Error(session, "(vla-ScaleEntity ci (vlax-3d-point 0 0 0) 0.0)"));

            // TransformBy translation matrix
            Assert.Equal(
                "nil",
                Value(session, "(vla-TransformBy ci (vlax-tmatrix '((1 0 0 3) (0 1 0 4) (0 0 1 0) (0 0 0 1))))")
            );
            Assert.Equal("(23.0 4.0 0.0)", Value(session, "(vlax-get ci 'Center)"));

            // Locked layer refusal
            Assert.Equal(
                "Automation Error. On locked layer",
                Error(session, "(vla-Move lk (vlax-3d-point 0 0 0) (vlax-3d-point 1 0 0))")
            );
        }

        [Fact]
        public void Row2_CopyMirrorOffsetExplodeErase_BehaveAsAutoCad()
        {
            CadCommandSession session = Scene(out _);
            session.Feed("(setq ln (vla-AddLine ms (vlax-3d-point 0 0 0) (vlax-3d-point 10 0 0)))");
            session.Feed("(setq ci (vla-AddCircle ms (vlax-3d-point 0 0 0) 5.0))");
            session.Feed("(setq pl (vlax-invoke ms 'AddLightWeightPolyline '(0 0 10 0 10 5)))");

            // Copy
            Assert.Equal("#<VLA-OBJECT IAcadLine @>", Value(session, "(setq cp (vla-Copy ln))"));
            Assert.Equal("nil", Value(session, "(equal (vla-get-Handle ln) (vla-get-Handle cp))"));
            Assert.Equal("(10.0 0.0 0.0)", Value(session, "(vlax-get cp 'EndPoint)"));

            // Mirror keeps source and returns new entity
            Assert.Equal(
                "#<VLA-OBJECT IAcadLine @>",
                Value(session, "(setq mr (vla-Mirror ln (vlax-3d-point 0 0 0) (vlax-3d-point 0 10 0)))")
            );
            Assert.Equal("(10.0 0.0 0.0)", Value(session, "(vlax-get ln 'EndPoint)"));
            Assert.Equal("T", Value(session, "(equal (vlax-get mr 'EndPoint) '(-10.0 0.0 0.0) 1e-9)"));
            Assert.StartsWith(
                "Automation Error.",
                Error(session, "(vla-Mirror ln (vlax-3d-point 0 0 0) (vlax-3d-point 0 0 0))")
            );

            // Offset returns variant array of objects; vlax-invoke returns list
            Assert.Equal("#<variant 8201 ...>", Value(session, "(setq offv (vla-Offset ci 2.0))"));
            Assert.Equal(
                "7.0",
                Value(session, "(vla-get-Radius (car (vlax-safearray->list (vlax-variant-value offv))))")
            );
            Assert.Equal("3.0", Value(session, "(vla-get-Radius (car (vlax-invoke ci 'Offset -2.0)))"));
            Assert.StartsWith("Automation Error.", Error(session, "(vla-Offset ci 0.0)"));
            Assert.StartsWith("Automation Error.", Error(session, "(vla-Offset ci -10.0)"));

            // Explode keeps original polyline and returns variant array of exploded lines
            Assert.Equal("#<variant 8201 ...>", Value(session, "(setq expv (vla-Explode pl))"));
            Assert.Equal("2", Value(session, "(length (vlax-safearray->list (vlax-variant-value expv)))"));
            Assert.Equal("nil", Value(session, "(vlax-erased-p pl)"));

            // Erase erases entity
            Assert.Equal("nil", Value(session, "(vla-Erase cp)"));
            Assert.Equal("T", Value(session, "(vlax-erased-p cp)"));
        }

        [Fact]
        public void Row2_IntersectWith_ReturnsPointsForExtendModes()
        {
            CadCommandSession session = Scene(out _);
            session.Feed("(setq a (vla-AddLine ms (vlax-3d-point 0 0 0) (vlax-3d-point 3 0 0)))");
            session.Feed("(setq b (vla-AddLine ms (vlax-3d-point 5 -5 0) (vlax-3d-point 5 5 0)))");

            Assert.Equal("nil", Value(session, "(vlax-invoke a 'IntersectWith b acExtendNone)"));
            Assert.Equal(
                "-1",
                Value(
                    session,
                    "(vlax-safearray-get-u-bound (vlax-variant-value (vla-IntersectWith a b acExtendNone)) 1)"
                )
            );
            Assert.Equal(
                "T",
                Value(session, "(equal (vlax-invoke a 'IntersectWith b acExtendThisEntity) '(5.0 0.0 0.0) 1e-9)")
            );
            Assert.Equal(
                "T",
                Value(session, "(equal (vlax-invoke a 'IntersectWith b acExtendBoth) '(5.0 0.0 0.0) 1e-9)")
            );
            Assert.StartsWith("Automation Error.", Error(session, "(vla-IntersectWith a b 99)"));
        }

        #endregion
    }
}
