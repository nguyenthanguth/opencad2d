using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.Dcl;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public sealed class DclAuditFixesTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "oc2d-dcl-audit-" + Guid.NewGuid().ToString("N")
        );

        public DclAuditFixesTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_root))
                {
                    Directory.Delete(_root, true);
                }
            }
            catch { }
        }

        private static DclFile Parse(string text, IDictionary<string, string> files = null) =>
            DclParser.Parse(text, @"C:\dcl\test.dcl", (name, from) =>
                files != null && files.TryGetValue(name, out string body)
                    ? new KeyValuePair<string, string>(@"C:\dcl\" + name, body)
                    : (KeyValuePair<string, string>?)null
            );

        [Fact]
        public void IncludeDirective_WorksWithoutSemicolonAndStillAcceptsOptionalSemicolon()
        {
            DclFile noSemi = Parse("@include \"base.dcl\"\nd : dialog { ok_only; }");
            Assert.True(noSemi.Definitions.ContainsKey("d"));

            DclFile withSemi = Parse("@include \"base.dcl\";\nd : dialog { ok_only; }");
            Assert.True(withSemi.Definitions.ContainsKey("d"));
        }

        [Fact]
        public void DefaultDclSettings_IsPredefined()
        {
            DclFile file = Parse("dcl_settings : default_dcl_settings { audit_level = 3; }\nd : dialog { ok_only; }");
            Assert.True(file.Definitions.ContainsKey("dcl_settings"));
            Assert.Equal(3, file.Definitions["dcl_settings"].GetInteger("audit_level"));
            Assert.True(file.Definitions.ContainsKey("d"));
        }

        [Fact]
        public void SequentialIncludes_ExposePriorIncludeDefinitionsToLaterIncludes()
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["common.dcl"] = "my_btn : button { width = 12; label = \"Go\"; }",
                ["panel.dcl"] = "d : dialog { my_btn; ok_only; }",
            };

            DclFile file = Parse("@include \"common.dcl\"\n@include \"panel.dcl\"", files);
            Assert.True(file.Definitions.ContainsKey("d"));
            Assert.Contains(file.Definitions["d"].Descendants(), t =>
                t.Kind == "button" && t.GetInteger("width") == 12
            );
        }

        [Fact]
        public void ParserLimits_RejectDeepNestingDeepInheritanceAndDagBlowup()
        {
            // Deep nesting (> 128 levels) throws DclException rather than overflowing the stack.
            var deepNest = new StringBuilder("d : dialog { ");
            for (int i = 0; i < 200; i++)
            {
                deepNest.Append(": row { ");
            }
            deepNest.Append(": text { label = \"x\"; } ");
            for (int i = 0; i < 200; i++)
            {
                deepNest.Append("} ");
            }
            deepNest.Append("}");
            Assert.Throws<DclException>(() => Parse(deepNest.ToString()));

            // Deep prototype chain in reverse order (> 128 levels of recursion) throws DclException.
            var deepChain = new StringBuilder();
            for (int i = 200; i >= 1; i--)
            {
                deepChain.Append("t").Append(i).Append(" : t").Append(i - 1).Append(" { }\n");
            }
            deepChain.Append("t0 : text { label = \"x\"; }\n");
            Assert.Throws<DclException>(() => Parse(deepChain.ToString()));

            // Exponential DAG blowup (> 10000 tiles) throws DclException instead of OOM.
            var dag = new StringBuilder("t0 : column { : text { } : text { } }\n");
            for (int i = 1; i <= 15; i++)
            {
                dag.Append("t")
                    .Append(i)
                    .Append(" : column { t")
                    .Append(i - 1)
                    .Append("; t")
                    .Append(i - 1)
                    .Append("; }\n");
            }
            dag.Append("d : dialog { t15; }");
            Assert.Throws<DclException>(() => Parse(dag.ToString()));
        }

        [Fact]
        public void NumericAttributesAndLayout_ClampOverflowInfinityAndNegativeDimensions()
        {
            DclFile file = Parse(
                "d : dialog { "
                    + ": edit_box { key = \"e\"; edit_limit = -1; } "
                    + ": edit_box { key = \"big\"; edit_limit = 9999999999; } "
                    + ": text { key = \"inf\"; width = "
                    + new string('9', 320)
                    + "; } "
                    + ": row { : spacer { key = \"sp\"; width = -50; height = -10; } : button { key = \"b\"; label = \"OK\"; } } "
                    + "ok_only; }"
            );
            var dialog = new DclDialog(file.Definitions["d"].Copy(), 1, "d", null);
            dialog.Initialise();

            // (1) GetInteger clamps overflow instead of wrapping to int.MinValue.
            Assert.Equal(int.MaxValue, dialog.Find("big").GetInteger("edit_limit"));

            // (2) GetReal rejects +Infinity.
            Assert.Null(dialog.Find("inf").GetReal("width"));

            // (3) DclScriptHost.Type handles negative edit_limit without throwing ArgumentOutOfRangeException.
            var host = new DclScriptHost(new[] { "type e \"hi\"", "esc" });
            host.Open(dialog);
            DclEvent first = host.Next(dialog);
            Assert.NotNull(first);

            // (4) DclLayout clamps negative spacer dimensions to >= 0.
            IReadOnlyDictionary<DclTile, DclRect> placed = DclLayout.Arrange(dialog.Root, new DclMetrics());
            DclRect spRect = placed[dialog.Find("sp")];
            DclRect btnRect = placed[dialog.Find("b")];
            DclRect rootRect = placed[dialog.Root];
            Assert.True(spRect.Width >= 0 && spRect.Height >= 0);
            Assert.True(btnRect.X >= 0 && btnRect.Y >= 0);
            Assert.False(double.IsNaN(rootRect.Width) || double.IsInfinity(rootRect.Width));
        }

        [Fact]
        public void Parser_RejectsPrimitiveRedefinitionAndAllowsSameFileSelfExtension()
        {
            // (1) Redefining a primitive like "button" is refused.
            DclException err = Assert.Throws<DclException>(() =>
                Parse("button : text { label = \"oops\"; }\nd : dialog { : button { key = \"k\"; } ok_only; }")
            );
            Assert.Contains("redefining object", err.What);

            // (2) Extending a previously defined tile of the same name in the same file works.
            DclFile ext = Parse(
                "b : button { width = 10; }\nb : b { label = \"Go\"; }\nd : dialog { : b { key = \"k\"; } ok_only; }"
            );
            DclTile k = ext.Definitions["d"].Find("k");
            Assert.Equal(10, k.GetInteger("width"));
            Assert.Equal("Go", k.Get("label"));
        }

        [Fact]
        public void DisabledCluster_DisablesDescendantTilesInDialogAndScriptHost()
        {
            DclFile file = Parse(
                "d : dialog { : column { key = \"c\"; is_enabled = false; : button { key = \"b\"; label = \"B\"; } } ok_only; }"
            );
            var dialog = new DclDialog(file.Definitions["d"].Copy(), 1, "d", null);
            dialog.Initialise();

            Assert.False(dialog.Find("c").IsEnabled);
            Assert.False(dialog.Find("b").IsEnabled);

            var host = new DclScriptHost(new[] { "click b", "esc" });
            host.Open(dialog);
            DclEvent ev = host.Next(dialog);
            Assert.Equal(DclEventKind.Escape, ev.Kind);
            Assert.Contains(host.Log, line => line.StartsWith("refused click b", StringComparison.Ordinal));

            // Re-enabling the cluster re-enables the child button.
            dialog.Find("c").IsEnabled = true;
            Assert.True(dialog.Find("b").IsEnabled);
        }

        [Fact]
        public void Lexer_AcceptsUnaryPlusAndScientificNotation()
        {
            DclFile file = Parse(
                "d : dialog { : slider { key = \"s\"; max_value = +100; } : image { key = \"im\"; aspect_ratio = 5e-1; width = +1.5; height = 1.5e2; } ok_only; }"
            );
            DclTile s = file.Definitions["d"].Find("s");
            DclTile im = file.Definitions["d"].Find("im");

            Assert.Equal(100, s.GetInteger("max_value"));
            Assert.Equal(0.5, im.GetReal("aspect_ratio").Value, 6);
            Assert.Equal(1.5, im.GetReal("width").Value, 6);
            Assert.Equal(150.0, im.GetReal("height").Value, 6);
        }

        [Fact]
        public void DclEdgeCases_ListInitialValueUtf16BomAndNullScriptStep()
        {
            // (1) list_box out-of-range initial value is normalized to "".
            DclFile file = Parse(
                "d : dialog { : list_box { key = \"l\"; list = \"a\\nb\"; value = \"99\"; } ok_only; }"
            );
            var dialog = new DclDialog(file.Definitions["d"].Copy(), 1, "d", null);
            dialog.Initialise();
            Assert.Equal(string.Empty, dialog.GetValue(dialog.Find("l")));

            // (2) UTF-16 LE BOM file loads cleanly via DclLibrary.
            string dclPath = Path.Combine(_root, "utf16.dcl");
            File.WriteAllText(dclPath, "d : dialog { ok_only; }", Encoding.Unicode);
            var lib = new DclLibrary(() => new[] { _root });
            int id = lib.Load("utf16.dcl");
            Assert.True(id > 0);
            Assert.True(lib.Get(id).Definitions.ContainsKey("d"));

            // (3) DclScriptHost handles null step without NullReferenceException.
            var host = new DclScriptHost(new string[] { null, "esc" });
            host.Open(dialog);
            DclEvent ev = host.Next(dialog);
            Assert.Equal(DclEventKind.Escape, ev.Kind);
        }
    }
}
