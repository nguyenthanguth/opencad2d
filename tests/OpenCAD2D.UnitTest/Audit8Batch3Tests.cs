using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit8Batch3Tests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private static CadDocument Doc(DxfDatabase db) => CadDocument.From(db, "audit8b3.dxf");

        // #54: CadCommandContext.SelectObjectsOf skips handles whose FindEntity is null
        [Fact]
        public void CommandContext_SelectObjectsOf_SkipsMissingEntityHandles()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            bool sawNull = false;
            IEnumerable<CadPrompt> Body(CadCommandContext c)
            {
                foreach (CadPrompt p in c.SelectObjectsOf("Select objects", e =>
                    {
                        if (e == null)
                        {
                            sawNull = true;
                            throw new NullReferenceException("only received null");
                        }

                        return true;
                    }))
                {
                    yield return p;
                }
            }

            var cmd = new CadCommand("TESTSEL", Body, usesSelection: true);
            session.Registry.Add(cmd);
            doc.Selection.Set(new[] { "DEADHANDLE" });
            session.Start("TESTSEL");
            Assert.False(sawNull);
        }

        // #57: CadPreview.Items materializes lazy iterator inside try/catch and Quiet
        [Fact]
        public void Preview_LazyIteratorThrowingOrWriting_IsCaughtAndQuiet()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            IEnumerable<DxfEntity> ThrowingIterator(CadInput input)
            {
                session.Write("NOISE");
                throw new InvalidOperationException("degenerate preview");
#pragma warning disable CS0162
                yield break;
#pragma warning restore CS0162
            }

            var ctx = new CadCommandContext(
                session,
                new CadCommand("TEST", _ => Enumerable.Empty<CadPrompt>()),
                Array.Empty<string>()
            );
            CadPreview preview = CadPreview.Making(ctx, ThrowingIterator);
            IReadOnlyList<DisplayItem2> items = preview.Items(new GeoPoint2(0, 0));
            Assert.Empty(items);
            Assert.DoesNotContain("NOISE", session.History);
        }

        // #75: CadViewportSnap guards zero Height / ViewHeight viewports
        [Fact]
        public void ViewportSnap_ZeroHeightOrViewHeight_DoesNotDivideByZeroOrProduceInfinity()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            DxfLayout layoutRecord = db
                .LayoutDictionary.Select(e => e.Value)
                .OfType<DxfLayout>()
                .First(l => !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase));
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(50, 50, 0),
                Width = 50.0,
                Height = 0.0,
                ViewCenter = new GeoPoint2(50, 0),
                ViewHeight = 100.0,
                On = true,
            };
            layoutRecord.BlockTableRecord.AppendEntity(vp);
            CadDocument doc = CadDocument.From(db, "vpsnap.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            doc.ShowSpace(layout, "LAYOUT");

            var snap = new ObjectSnap(Tol) { IsOn = true, Modes = CadSnapModes.Endpoint };
            CadSnapResult res = CadViewportSnap.Through(
                doc,
                layout,
                snap,
                new CadSnapResult(CadSnapKind.None, new GeoPoint2(50, 50), null),
                new GeoPoint2(50, 50),
                5.0,
                null,
                null
            );
            Assert.Equal(CadSnapKind.None, res.Kind);
        }

        // #76: CadCalcSnap.Between distant ApparentIntersection and offset INS point
        [Fact]
        public void CalcSnap_DistantApparentIntersection_FindsCrossing()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 9.9, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            CadDocument doc = Doc(db);
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            GeoPoint2? hit = CadCalcSnap.Between(
                session,
                CadSnapKind.ApparentIntersection,
                l1.Handle,
                l2.Handle,
                new GeoPoint2(5, 0)
            );
            Assert.NotNull(hit);
            Assert.InRange(hit.Value.X, 999.9, 1000.1);
            Assert.InRange(hit.Value.Y, -0.1, 0.1);
        }

        // #81, #85, #86, #87: CadCenterMarks disassociate on erase, preserve XData, small circle gap, per-side overshoots
        [Fact]
        public void CenterMarks_EraseCircleDisassociates_SmallCircleGap_AndPreservesAsymmetricOvershoots()
        {
            // #86: R=1.0, size="5", gap="1", exe=0.12 must not draw reversed extensions past +-2.5 to +-3.5
            List<CadCenterMarks.Stroke> strokes = CadCenterMarks.MarkStrokes("5", "1", 0.12, 1.0);
            Assert.Equal(6, strokes.Count);
            foreach (CadCenterMarks.Stroke s in strokes)
            {
                Assert.True(Math.Abs(s.A.X) <= 2.51 && Math.Abs(s.B.X) <= 2.51);
                Assert.True(Math.Abs(s.A.Y) <= 2.51 && Math.Abs(s.B.Y) <= 2.51);
            }

            // #81: Erasing circle disassociates CENTERMARK (CachedAssociateStatus -> 0, action stays as AutoCAD 2021)
            // and erasing one line of a CENTERLINE detaches the surviving line so moving it does not drag the centerline
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "10");
            DxfCircle circle = All<DxfCircle>(doc.ModelSpace).Single();
            Run(session, "CENTERMARK", P(10, 0), Enter);
            Run(session, "ERASE", new[] { circle.Handle }, Enter);
            string dxfAfterErase = doc.Database.ToText();
            int casIdx = dxfAfterErase.IndexOf("CachedAssociateStatus", StringComparison.Ordinal);
            Assert.True(casIdx > 0);
            string casTail = dxfAfterErase.Substring(casIdx, Math.Min(80, dxfAfterErase.Length - casIdx));
            string normalizedTail = casTail.Replace("\r", string.Empty);
            Assert.Contains("40\n0\n", normalizedTail);
            Assert.DoesNotContain("40\n1\n", normalizedTail);

            CadDocument docCl = Blank();
            CadCommandSession sCl = Session(docCl);
            sCl.Tolerance = Tolerance.Default;
            Run(sCl, "LINE", P(0, 0), P(100, 0), Enter);
            Run(sCl, "LINE", P(0, 20), P(100, 20), Enter);
            Run(sCl, "CENTERLINE", P(50, 0), P(50, 20));
            List<DxfLine> clLines = All<DxfLine>(docCl.ModelSpace);
            DxfBlockReference clRef = All<DxfBlockReference>(docCl.ModelSpace).Single();
            GeoPoint3 beforePos = clRef.Position;
            Run(sCl, "ERASE", new[] { clLines[0].Handle }, Enter);
            Run(sCl, "MOVE", new[] { clLines[1].Handle }, Enter, P(0, 0), P(0, 40));
            DxfBlockReference clRefAfter = All<DxfBlockReference>(docCl.ModelSpace).Single();
            Assert.Equal(beforePos.Y, clRefAfter.Position.Y, 6);

            // #85: List/Unlist preserves XData (1001) on AcDbAssocNetwork
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Session(doc2);
            s2.Tolerance = Tolerance.Default;
            Run(s2, "CIRCLE", P(0, 0), "10");
            Run(s2, "CIRCLE", P(40, 0), "10");
            Run(s2, "CENTERMARK", P(10, 0), Enter);
            string dxf2 = doc2.Database.ToText();
            int netIdx = dxf2.IndexOf("ACDBASSOCNETWORK", StringComparison.Ordinal);
            int nextObj = dxf2.IndexOf("\n  0\n", netIdx, StringComparison.Ordinal);
            if (nextObj < 0)
            {
                nextObj = dxf2.IndexOf("\r\n  0\r\n", netIdx, StringComparison.Ordinal);
            }

            Assert.True(netIdx > 0 && nextObj > netIdx);
            string withXData = dxf2.Substring(0, nextObj) + "\n1001\nMYAPP\n1000\nKEEPME" + dxf2.Substring(nextObj);
            CadDocument doc2Reopened = CadDocument.From(DxfDatabase.Parse(withXData), "xdata.dxf");
            CadCommandSession s2b = Session(doc2Reopened);
            s2b.Tolerance = Tolerance.Default;
            Run(s2b, "CENTERMARK", P(50, 0), Enter);
            Assert.Contains("KEEPME", doc2Reopened.Database.ToText(), StringComparison.Ordinal);

            // #87: Asymmetric EndOvershoot on centerline is preserved when a line moves
            CadDocument doc3 = Blank();
            CadCommandSession s3 = Session(doc3);
            s3.Tolerance = Tolerance.Default;
            Run(s3, "LINE", P(0, 0), P(100, 0), Enter);
            Run(s3, "LINE", P(0, 20), P(100, 20), Enter);
            Run(s3, "CENTERLINE", P(50, 0), P(50, 20));
            string dxf3 = doc3.Database.ToText();
            int endIdx = dxf3.IndexOf("EndOvershoot", StringComparison.Ordinal);
            Assert.True(endIdx > 0);
            int val40 = dxf3.IndexOf("\n 40\n", endIdx, StringComparison.Ordinal);
            if (val40 < 0)
            {
                val40 = dxf3.IndexOf("\n40\n", endIdx, StringComparison.Ordinal);
            }

            Assert.True(val40 > endIdx);
            int lineStart = dxf3.IndexOf('\n', val40 + 1) + 1;
            int lineEnd = dxf3.IndexOf('\n', lineStart);
            string dxf3Asym = dxf3.Substring(0, lineStart) + "10.0" + dxf3.Substring(lineEnd);
            CadDocument doc3Reopened = CadDocument.From(DxfDatabase.Parse(dxf3Asym), "asym.dxf");
            CadCommandSession s3b = Session(doc3Reopened);
            s3b.Tolerance = Tolerance.Default;
            List<DxfLine> lines3 = All<DxfLine>(doc3Reopened.ModelSpace);
            Run(s3b, "MOVE", new[] { lines3[0].Handle }, Enter, P(0, 0), P(0, 4));
            DxfBlockReference clAfter = All<DxfBlockReference>(doc3Reopened.ModelSpace).Single();
            DxfLine clLine = clAfter.BlockTableRecord.OfType<DxfLine>().Single();
            Assert.True(
                clLine.Length > 105.0,
                "Expected asymmetric EndOvershoot=10 preserved, got length=" + clLine.Length
            );
        }

        // #97 (layout part) & #103: CadLayouts control char in name, finite viewport box, ScaleText tiny scale
        [Fact]
        public void Layouts_RejectsControlChars_OverflowViewportFrame_AndTinyScaleText()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "layouts.dxf");
            string layout = doc.Spaces.First(s => !s.IsModel).Name;
            Assert.Throws<ArgumentException>(() => CadLayouts.Add(doc, "A\nB", "A4", true));
            Assert.Throws<ArgumentException>(() =>
                CadLayouts.AddViewport(doc, layout, new[] { -1e308, -1e308, 1e308, 1e308 }, "1:1", null, null)
            );
            string tiny = CadLayouts.ScaleText(1e-310);
            Assert.True(tiny == null || !tiny.Contains("Infinity"));
        }

        // #104: CadViewportLayerEditor transparency >90%, case-insensitive RemovePropertyOverride, null doc, sheet viewport #1
        [Fact]
        public void ViewportLayerEditor_RejectsOver90Transparency_CaseInsensitiveProperty_AndNullDocument()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "vplayer.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            string vpHandle = CadLayouts.AddViewport(
                doc,
                layout.Name,
                new[] { 10.0, 10.0, 100.0, 80.0 },
                "1:1",
                null,
                null
            );
            DxfViewport sheetVp = doc.FindSpace(vpHandle).Block.OfType<DxfViewport>().First(v => v.Number == 1);

            Assert.Throws<ArgumentNullException>(() =>
                CadViewportLayerEditor.SetLineWeight(null, vpHandle, "0", DxfLineWeight.ByLayer)
            );
            Assert.False(
                CadViewportLayerEditor.SetFrozen(doc, new[] { sheetVp.Handle }, new[] { "0" }, true).Succeeded
            );
            Assert.False(
                CadViewportLayerEditor.SetTransparency(doc, vpHandle, "0", new DxfTransparency((byte)0)).Succeeded
            );

            Assert.True(
                CadViewportLayerEditor
                    .SetColor(doc, vpHandle, "0", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1))
                    .Succeeded
            );
            Assert.True(CadViewportLayerEditor.RemovePropertyOverride(doc, new[] { "0" }, vpHandle, "color").Succeeded);
            DxfViewport vpAfter = (DxfViewport)doc.FindEntity(vpHandle);
            Assert.False(doc.Database.LayerTable["0"].GetViewportOverrides(vpAfter).IsColorOverridden);
        }

        // #106: CadDesignCenter re-entrant group + WorkingCopy thread-safe
        [Fact]
        public void DesignCenter_CopyLayerAndWorkingCopyConcurrency_LeavesDocumentClean()
        {
            CadDocument source = Blank();
            source.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS", ColorIndex = 1 });
            CadDesignCenterDrawing from = CadDesignCenterDrawing.Of(source, "source.dxf");

            CadDocument target = Blank();
            CadDesignCenterResult res = CadDesignCenter.Add(
                target,
                from,
                CadDesignCenterKind.Layers,
                new[] { "WALLS" }
            );
            Assert.True(res.Succeeded);
            Assert.True(target.Database.LayerTable.Has("WALLS"));

            DxfDatabase copyA = null;
            DxfDatabase copyB = null;
            System.Threading.Tasks.Parallel.Invoke(() => copyA = from.WorkingCopy(), () => copyB = from.WorkingCopy());
            Assert.NotNull(copyA);
            Assert.NotNull(copyB);
            Assert.Same(copyA, copyB);
        }

        // #107: CadHyperlinks web HyperlinkBase + relative path resolves as Web; drive-relative anchors to doc drive
        [Fact]
        public void Hyperlinks_WebBaseWithRelativeName_ResolvesAsWeb()
        {
            CadDocument doc = Blank();
            doc.Database.HyperlinkBase = "https://example.com/cad";
            DxfHyperLink link = CadHyperlinks.Make("B12.pdf", string.Empty, string.Empty);
            CadHyperlinkTarget target = CadHyperlinks.Resolve(doc, link);
            Assert.Equal(CadHyperlinkTargetKind.Web, target.Kind);
            Assert.Equal("https://example.com/cad/B12.pdf", target.Address);

            doc.Database.HyperlinkBase = @"Z:\project\sheets";
            CadHyperlinkTarget rooted = CadHyperlinks.Resolve(
                doc,
                CadHyperlinks.Make(@"\plans\a.pdf", string.Empty, string.Empty)
            );
            Assert.Equal(CadHyperlinkTargetKind.File, rooted.Kind);
            Assert.StartsWith(@"Z:\plans\a.pdf", rooted.Address, StringComparison.OrdinalIgnoreCase);
        }

        // #127, #128, #129, #131, #143, #147: Low-severity edge guards
        [Fact]
        public void LowSeverityGuards_ScaleInfinity_SelectSimilarNulls_ExtensionBehind_MTextStyle_ConstraintBarsEndCommand()
        {
            // #127: MatchScaleName rejects PositiveInfinity
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "low.dxf");
            Assert.Null(CadAnnotationScale.MatchScaleName(doc.Database, double.PositiveInfinity));

            // #128: SelectSimilar KeyOf separates fields with NUL so xref '|' does not collide, and handles null Layer/Linetype
            var a = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)) { Layer = "A", Linetype = "Continuous" };
            string keyA = CadSelectSimilar.KeyOf(a, CadSelectSimilar.Layer | CadSelectSimilar.Linetype);
            Assert.Contains("\0", keyA);
            var n = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            Assert.NotNull(CadSelectSimilar.KeyOf(n, CadSelectSimilar.Layer | CadSelectSimilar.Linetype));

            // #129: Extension snap does not emit a zero-length snap behind the endpoint
            CadDocument snapDoc = Blank();
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(100, 0, 0));
            snapDoc.ModelSpace.Block.AppendEntity(line);
            PickIndex idx = snapDoc.GetPickIndex(snapDoc.ModelSpace);
            var osnap = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.Extension };
            Assert.True(osnap.Acquire(idx, new GeoPoint2(99.8, 0.1), 1.0));
            Assert.Equal(CadSnapKind.None, osnap.Snap(idx, new GeoPoint2(99.5, 0.1), 1.0).Kind);
            Assert.Equal(CadSnapKind.Extension, osnap.Snap(idx, new GeoPoint2(120, 0.1), 1.0).Kind);

            // #143: ExplodedStyleName sanitizes invalid DXF symbol characters
            Assert.Equal("MtXpl_txt_shx", CadMTextEdit.ExplodedStyleName("txt.shx"));
            string sanitized = CadMTextEdit.ExplodedStyleName(@"C:\fonts\my:font*?.shx");
            Assert.DoesNotContain("\\", sanitized);
            Assert.DoesNotContain(":", sanitized);
            Assert.DoesNotContain("*", sanitized);
            Assert.DoesNotContain("?", sanitized);

            // #147: ConstraintBars.EndCommand raises Changed when _fresh had items
            int changed = 0;
            doc.ConstraintBars.Changed += (_, __) => changed++;
            doc.ConstraintBars.Added(
                new CadGeoConstraint(CadGeoKind.Horizontal, new[] { new CadRef(line.Handle, -1, CadPart.Whole) })
            );
            int afterFresh = changed;
            doc.ConstraintBars.EndCommand();
            Assert.True(changed > afterFresh);
        }
    }
}
