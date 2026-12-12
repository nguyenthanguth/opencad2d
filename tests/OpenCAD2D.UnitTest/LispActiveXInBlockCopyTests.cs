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
    /// Regression tests for Visual LISP <c>vla-Copy</c> and <c>vla-Mirror</c> on INSERTs that live inside a block
    /// definition: keeping dynamic block parameter representations (<c>AcDbBlockRepresentation</c> / anonymous <c>*U</c>
    /// block) and XCLIP spatial filters (<c>ACAD_FILTER</c>/<c>SPATIAL</c>), matching the space copy/mirror path
    /// (<c>CadCommands.AppendCopy</c>) and AutoCAD 2021's COPY/MIRROR behaviour.
    /// </summary>
    /// <remarks>
    /// Headless AutoCAD 2021 <c>accoreconsole.exe</c> has no ActiveX COM server (<c>(vlax-get-acad-object)</c> is
    /// <c>nil</c>, <c>vlax-ename-&gt;vla-object</c> fails with <c>bad argument type: VLA-OBJECT nil</c>). AutoCAD 2021
    /// command probes in <c>accoreconsole.exe</c> confirmed that COPY and MIRROR keep <c>ACAD_FILTER</c>/<c>SPATIAL</c>
    /// with distinct handles and the same boundary points (and <c>KeepRepresentationOf</c> follows AutoCAD 2021's
    /// COPY/MIRROR dynamic block representation probe); matching the space path for in-block ActiveX calls is
    /// OpenCAD2D's consistency choice (unmeasured in AutoCAD GUI).
    /// </remarks>
    public sealed class LispActiveXInBlockCopyTests : IDisposable
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Scene(
            out CadDocument document,
            out string outerDynamicHandle,
            out string outerClippedHandle,
            out string msDynamicHandle,
            out string msClippedHandle
        )
        {
            var db = new DxfDatabase("AC1032");

            // Dynamic block "DYN" with a Linear parameter ("Width", default 100) and a Visibility parameter ("Mark", default "Cross").
            var dynBlock = new DxfBlockTableRecord { Name = "DYN", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(dynBlock);
            var edges = new[]
            {
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine edge in edges)
            {
                dynBlock.AppendEntity(edge);
            }

            var cross = new DxfLine(new GeoPoint3(40, 20, 0), new GeoPoint3(60, 30, 0));
            dynBlock.AppendEntity(cross);

            DxfBlockLinearParameter width = dynBlock.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 150.0, 200.0 })
            );
            dynBlock.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), edges.Take(3));
            dynBlock.AddVisibilityParameter(
                "Mark",
                string.Empty,
                new GeoPoint3(50, -30, 0),
                new[]
                {
                    new DxfBlockVisibilityState("Cross", new DxfEntity[] { cross }),
                    new DxfBlockVisibilityState("Blank", new DxfEntity[0]),
                }
            );

            // Plain block "INNER" for XCLIP tests.
            var innerBlock = new DxfBlockTableRecord { Name = "INNER", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(innerBlock);
            innerBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

            // Block "OUTER" holding (a) a dynamic block INSERT and (b) an XCLIPped INSERT.
            var outerBlock = new DxfBlockTableRecord { Name = "OUTER", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(outerBlock);

            var outerDyn = new DxfBlockReference(new GeoPoint3(0, 0, 0), dynBlock);
            outerBlock.AppendEntity(outerDyn);
            outerDyn.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value = 150.0;
            outerDyn.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Mark").Value = "Blank";
            outerDynamicHandle = outerDyn.Handle;

            var outerClipped = new DxfBlockReference(new GeoPoint3(0, 0, 0), innerBlock);
            outerBlock.AppendEntity(outerClipped);
            outerClipped.ClipTo(new[] { new GeoPoint2(1, 1), new GeoPoint2(5, 5) }, GeoTransform3.Identity);
            outerClippedHandle = outerClipped.Handle;

            // Matching model-space INSERTs to verify in-block results agree with the space path.
            var msDyn = new DxfBlockReference(new GeoPoint3(0, 0, 0), dynBlock);
            db.ModelSpace.AppendEntity(msDyn);
            msDyn.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value = 150.0;
            msDyn.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Mark").Value = "Blank";
            msDynamicHandle = msDyn.Handle;

            var msClipped = new DxfBlockReference(new GeoPoint3(0, 0, 0), innerBlock);
            db.ModelSpace.AppendEntity(msClipped);
            msClipped.ClipTo(new[] { new GeoPoint2(1, 1), new GeoPoint2(5, 5) }, GeoTransform3.Identity);
            msClippedHandle = msClipped.Handle;

            document = CadDocument.From(db, "in-block-copy.dxf");
            var session = new CadCommandSession(document);
            session.Feed("(vl-load-com)");
            session.Feed("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            session.Feed("(setq outer (vla-Item (vla-get-Blocks doc) \"OUTER\"))");
            session.Feed("(setq dynInBlk (vla-Item outer 0))");
            session.Feed("(setq clipInBlk (vla-Item outer 1))");
            session.Feed($"(setq dynMs (vlax-ename->vla-object (handent \"{msDynamicHandle}\")))");
            session.Feed($"(setq clipMs (vlax-ename->vla-object (handent \"{msClippedHandle}\")))");
            return session;
        }

        private static string RunValue(CadCommandSession session, string form) => session.Lisp.Run(form).Output;

        private static DxfBlockReference BlockInsertByHandle(CadDocument document, string blockName, string handle)
        {
            DxfBlockTableRecord block = document.Database.BlockTable[blockName];
            return block
                .OfType<DxfBlockReference>()
                .Single(r => !r.IsErased && string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase));
        }

        private static string StripQuotes(string lispString)
        {
            Assert.True(lispString.Length >= 2 && lispString[0] == '"' && lispString[lispString.Length - 1] == '"');
            return lispString.Substring(1, lispString.Length - 2);
        }

        [Fact]
        public void VlaCopyOfDynamicInsertInsideBlock_KeepsAnonymousBlockEffectiveNameAndDynamicValues()
        {
            // Matches space path (CadCommands.AppendCopy -> KeepRepresentationOf) and AutoCAD 2021 COPY (unmeasured in AutoCAD GUI for ActiveX).
            CadCommandSession session = Scene(out CadDocument doc, out string srcHandle, out _, out _, out _);

            string srcName = StripQuotes(RunValue(session, "(vla-get-Name dynInBlk)"));
            Assert.StartsWith("*U", srcName, StringComparison.OrdinalIgnoreCase);

            RunValue(session, "(setq copied (vla-Copy dynInBlk))");
            RunValue(session, "(setq copiedMs (vla-Copy dynMs))");

            string copiedHandle = StripQuotes(RunValue(session, "(vla-get-Handle copied)"));
            string copiedEntName = StripQuotes(
                RunValue(session, "(cdr (assoc 2 (entget (vlax-vla-object->ename copied))))")
            );
            string copiedEffective = StripQuotes(RunValue(session, "(vla-get-EffectiveName copied)"));
            string msEffective = StripQuotes(RunValue(session, "(vla-get-EffectiveName copiedMs)"));

            Assert.Equal(srcName, copiedEntName);
            Assert.Equal("DYN", copiedEffective);
            Assert.Equal(msEffective, copiedEffective);
            Assert.Equal(":vlax-true", RunValue(session, "(vla-get-IsDynamicBlock copied)"));

            DxfBlockReference src = BlockInsertByHandle(doc, "OUTER", srcHandle);
            DxfBlockReference made = BlockInsertByHandle(doc, "OUTER", copiedHandle);

            Assert.Equal("DYN", CadDynamicBlocks.NameOf(made));
            Assert.True(made.IsDynamicBlock);
            Assert.Equal(
                150.0,
                (double)made.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                6
            );
            Assert.Equal(
                "Blank",
                (string)made.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Mark").Value
            );
            Assert.NotNull(made.ExtensionDictionary);
            Assert.NotEqual(src.ExtensionDictionary.Handle, made.ExtensionDictionary.Handle);
            Assert.True(made.ExtensionDictionary.Contains("AcDbBlockRepresentation"));
        }

        [Fact]
        public void VlaMirrorOfDynamicInsertInsideBlock_KeepsAnonymousBlockEffectiveNameAndDynamicValues()
        {
            // Matches space path (CadCommands.AppendCopy -> KeepRepresentationOf) and AutoCAD 2021 MIRROR (unmeasured in AutoCAD GUI for ActiveX).
            CadCommandSession session = Scene(out CadDocument doc, out string srcHandle, out _, out _, out _);

            string srcName = StripQuotes(RunValue(session, "(vla-get-Name dynInBlk)"));
            Assert.StartsWith("*U", srcName, StringComparison.OrdinalIgnoreCase);

            RunValue(
                session,
                "(setq mirrored (vla-Mirror dynInBlk (vlax-3d-point 200 0 0) (vlax-3d-point 200 100 0)))"
            );
            RunValue(session, "(setq mirroredMs (vla-Mirror dynMs (vlax-3d-point 200 0 0) (vlax-3d-point 200 100 0)))");

            string mirroredHandle = StripQuotes(RunValue(session, "(vla-get-Handle mirrored)"));
            string mirroredEntName = StripQuotes(
                RunValue(session, "(cdr (assoc 2 (entget (vlax-vla-object->ename mirrored))))")
            );
            string mirroredEffective = StripQuotes(RunValue(session, "(vla-get-EffectiveName mirrored)"));

            Assert.Equal(srcName, mirroredEntName);
            Assert.Equal("DYN", mirroredEffective);
            Assert.Equal(":vlax-true", RunValue(session, "(vla-get-IsDynamicBlock mirrored)"));
            Assert.Equal(
                "T",
                RunValue(
                    session,
                    "(equal (vlax-get mirrored 'InsertionPoint) (vlax-get mirroredMs 'InsertionPoint) 1e-6)"
                )
            );
            Assert.Equal(
                "T",
                RunValue(session, "(equal (vla-get-XScaleFactor mirrored) (vla-get-XScaleFactor mirroredMs) 1e-6)")
            );

            DxfBlockReference src = BlockInsertByHandle(doc, "OUTER", srcHandle);
            DxfBlockReference made = BlockInsertByHandle(doc, "OUTER", mirroredHandle);

            Assert.Equal("DYN", CadDynamicBlocks.NameOf(made));
            Assert.True(made.IsDynamicBlock);
            Assert.Equal(
                150.0,
                (double)made.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                6
            );
            Assert.Equal(
                "Blank",
                (string)made.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Mark").Value
            );
            Assert.NotNull(made.ExtensionDictionary);
            Assert.NotEqual(src.ExtensionDictionary.Handle, made.ExtensionDictionary.Handle);
            Assert.True(made.ExtensionDictionary.Contains("AcDbBlockRepresentation"));
        }

        [Fact]
        public void VlaCopyOfClippedInsertInsideBlock_KeepsSpatialFilterBoundaryWithOwnDictionary()
        {
            // AutoCAD 2021 COPY (accoreconsole probe4) keeps ACAD_FILTER/SPATIAL with distinct handles and the same boundary points;
            // matching the space path inside a block definition is OpenCAD2D's consistency choice (unmeasured in AutoCAD GUI for ActiveX).
            CadCommandSession session = Scene(out CadDocument doc, out _, out string srcHandle, out _, out _);

            RunValue(session, "(setq copied (vla-Copy clipInBlk))");
            RunValue(session, "(setq copiedMs (vla-Copy clipMs))");

            string copiedHandle = StripQuotes(RunValue(session, "(vla-get-Handle copied)"));
            Assert.Equal("\"INNER\"", RunValue(session, "(cdr (assoc 2 (entget (vlax-vla-object->ename copied))))"));
            Assert.Equal("\"INNER\"", RunValue(session, "(vla-get-EffectiveName copied)"));

            // Inspect extension dictionary -> ACAD_FILTER -> SPATIAL through AutoLISP entget.
            Assert.Equal(
                "\"SPATIAL_FILTER\"",
                RunValue(
                    session,
                    "(progn (setq ed (entget (vlax-vla-object->ename copied)) xd (cdr (assoc 360 (member '(102 . \"{ACAD_XDICTIONARY\") ed))) af (if xd (cdr (assoc 360 (member '(3 . \"ACAD_FILTER\") (entget xd))))) sp (if af (cdr (assoc 360 (member '(3 . \"SPATIAL\") (entget af)))))) (if sp (cdr (assoc 0 (entget sp)))))"
                )
            );

            DxfBlockReference src = BlockInsertByHandle(doc, "OUTER", srcHandle);
            DxfBlockReference made = BlockInsertByHandle(doc, "OUTER", copiedHandle);
            DxfBlockReference msCopy = (DxfBlockReference)
                doc.FindEntity(StripQuotes(RunValue(session, "(vla-get-Handle copiedMs)")));

            Assert.NotNull(made.SpatialFilter);
            Assert.True(made.SpatialFilter.IsEnabled);
            Assert.NotEqual(src.ExtensionDictionary.Handle, made.ExtensionDictionary.Handle);
            Assert.NotEqual(src.SpatialFilter.Handle, made.SpatialFilter.Handle);
            Assert.Equal(msCopy.ClipOutline.Count, made.ClipOutline.Count);
            Assert.Equal(4, made.ClipOutline.Count);
            Assert.True(made.ClipOutline[0].IsEqualTo(new GeoPoint2(1, 1), Tol));
            Assert.True(made.ClipOutline[2].IsEqualTo(new GeoPoint2(5, 5), Tol));
        }

        [Fact]
        public void VlaMirrorOfClippedInsertInsideBlock_KeepsSpatialFilterBoundaryWithOwnDictionary()
        {
            // AutoCAD 2021 MIRROR (accoreconsole probe4) keeps ACAD_FILTER/SPATIAL with distinct handles and the same boundary points;
            // matching the space path inside a block definition is OpenCAD2D's consistency choice (unmeasured in AutoCAD GUI for ActiveX).
            CadCommandSession session = Scene(out CadDocument doc, out _, out string srcHandle, out _, out _);

            RunValue(session, "(setq mirrored (vla-Mirror clipInBlk (vlax-3d-point 10 0 0) (vlax-3d-point 10 10 0)))");
            RunValue(session, "(setq mirroredMs (vla-Mirror clipMs (vlax-3d-point 10 0 0) (vlax-3d-point 10 10 0)))");

            string mirroredHandle = StripQuotes(RunValue(session, "(vla-get-Handle mirrored)"));
            Assert.Equal("\"INNER\"", RunValue(session, "(cdr (assoc 2 (entget (vlax-vla-object->ename mirrored))))"));
            Assert.Equal("\"INNER\"", RunValue(session, "(vla-get-EffectiveName mirrored)"));
            Assert.Equal(
                "T",
                RunValue(
                    session,
                    "(equal (vlax-get mirrored 'InsertionPoint) (vlax-get mirroredMs 'InsertionPoint) 1e-6)"
                )
            );
            Assert.Equal(
                "T",
                RunValue(session, "(equal (vla-get-XScaleFactor mirrored) (vla-get-XScaleFactor mirroredMs) 1e-6)")
            );
            Assert.Equal(
                "\"SPATIAL_FILTER\"",
                RunValue(
                    session,
                    "(progn (setq ed (entget (vlax-vla-object->ename mirrored)) xd (cdr (assoc 360 (member '(102 . \"{ACAD_XDICTIONARY\") ed))) af (if xd (cdr (assoc 360 (member '(3 . \"ACAD_FILTER\") (entget xd))))) sp (if af (cdr (assoc 360 (member '(3 . \"SPATIAL\") (entget af)))))) (if sp (cdr (assoc 0 (entget sp)))))"
                )
            );

            DxfBlockReference src = BlockInsertByHandle(doc, "OUTER", srcHandle);
            DxfBlockReference made = BlockInsertByHandle(doc, "OUTER", mirroredHandle);

            Assert.NotNull(made.SpatialFilter);
            Assert.True(made.SpatialFilter.IsEnabled);
            Assert.NotEqual(src.ExtensionDictionary.Handle, made.ExtensionDictionary.Handle);
            Assert.NotEqual(src.SpatialFilter.Handle, made.SpatialFilter.Handle);
            Assert.Equal(4, made.ClipOutline.Count);
            Assert.True(made.ClipOutline[0].IsEqualTo(new GeoPoint2(1, 1), Tol));
            Assert.True(made.ClipOutline[2].IsEqualTo(new GeoPoint2(5, 5), Tol));
        }

        [Fact]
        public void VlaCopyAndVlaMirrorOfDimensionInsideBlock_GiveEachCopyItsOwnAnonymousPicture()
        {
            // Review of vx70m: before the fix the in-block copy and mirror kept the original's *D picture, so a mirrored
            // dimension inside a block drew the original's unmirrored picture (OpenCAD2D consistency with the space path;
            // unmeasured in AutoCAD, which has no ActiveX headless).
            var db = new DxfDatabase("AC1032");
            CadDocument document = CadDocument.From(db, "in-block-dimension.dxf");
            var session = new CadCommandSession(document);
            session.Feed("(vl-load-com)");
            RunValue(session, "(command \"_.DIMLINEAR\" '(0 0) '(100 0) '(50 20))");
            RunValue(session, "(command \"_.-BLOCK\" \"DB\" '(0 0) (entlast) \"\")");
            RunValue(session, "(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            RunValue(session, "(setq dimInBlk (vla-Item (vla-Item (vla-get-Blocks doc) \"DB\") 0))");
            Assert.Equal("\"AcDbRotatedDimension\"", RunValue(session, "(vla-get-ObjectName dimInBlk)"));

            string original = RunValue(session, "(cdr (assoc 2 (entget (vlax-vla-object->ename dimInBlk))))");
            string copied = RunValue(session, "(cdr (assoc 2 (entget (vlax-vla-object->ename (vla-Copy dimInBlk)))))");
            string mirrored = RunValue(
                session,
                "(cdr (assoc 2 (entget (vlax-vla-object->ename (vla-Mirror dimInBlk (vlax-3d-point '(0 50 0)) (vlax-3d-point '(100 50 0)))))))"
            );

            Assert.StartsWith("\"*D", original);
            Assert.StartsWith("\"*D", copied);
            Assert.StartsWith("\"*D", mirrored);
            Assert.NotEqual(original, copied);
            Assert.NotEqual(original, mirrored);
            Assert.NotEqual(copied, mirrored);
        }

        [Fact]
        public void UndoAfterInBlockVlaCopyAndVlaMirror_RemovesAddedInsertsAndLeavesOriginalsIntact()
        {
            CadCommandSession session = Scene(
                out CadDocument doc,
                out string dynHandle,
                out string clipHandle,
                out _,
                out _
            );

            Assert.Equal("2", RunValue(session, "(vla-get-Count outer)"));

            session.Feed("(vla-Copy dynInBlk)");
            session.Feed("(vla-Mirror clipInBlk (vlax-3d-point 10 0 0) (vlax-3d-point 10 10 0))");
            Assert.Equal("4", RunValue(session, "(vla-get-Count outer)"));

            session.Feed("U");
            session.Feed("U");
            Assert.Equal("2", RunValue(session, "(vla-get-Count outer)"));

            DxfBlockReference dyn = BlockInsertByHandle(doc, "OUTER", dynHandle);
            DxfBlockReference clipped = BlockInsertByHandle(doc, "OUTER", clipHandle);
            Assert.Equal(
                150.0,
                (double)dyn.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                6
            );
            Assert.NotNull(clipped.SpatialFilter);
        }
    }
}
