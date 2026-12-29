using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The system variables against what AutoCAD 2021 answered of each.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ApplicationVariableTests : Drawings
    {
        public ApplicationVariableTests() => CadCodeHost.ActiveSession = () => Session;

        public override void Dispose()
        {
            CadCodeHost.ActiveSession = null;
            CadCodeHost.VariableTold = null;
            base.Dispose();
        }

        private static string[] Measured(string name)
        {
            using Stream stream = typeof(ApplicationVariableTests).Assembly.GetManifestResourceStream(
                "Measured." + name
            );
            return new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }

        [Fact]
        public void Every_variable_the_drawing_keeps_has_the_type_AutoCAD_gives()
        {
            var wrong = new StringBuilder();

            Assert.Equal(430, Measured("VariableTypes.txt").Length);

            foreach (string line in Measured("VariableTypes.txt"))
            {
                string[] parts = line.Split(' ');
                string type;

                try
                {
                    type = Application.GetSystemVariable(parts[0]).GetType().Name;
                }
                catch (Runtime.Exception refused) when (refused.ErrorStatus == ErrorStatus.InvalidInput)
                {
                    type = "!";
                }

                if (type != parts[1])
                {
                    wrong.AppendLine(parts[0] + " AutoCAD " + parts[1] + " here " + type);
                }
            }

            Assert.Equal(string.Empty, wrong.ToString());
        }

        [Fact]
        public void Names_are_taken_in_any_case_and_no_other_way()
        {
            Assert.Equal(1.0, Application.GetSystemVariable("ltscale"));

            foreach (string name in new[] { "LTS", " LTSCALE", "LTSCALE ", "NOSUCHVAR", "", null })
            {
                var refused = Assert.Throws<Runtime.Exception>(() => Application.GetSystemVariable(name));
                Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
                Assert.Null(Application.TryGetSystemVariable(name));
            }

            Assert.Equal(1.0, Application.TryGetSystemVariable("LTSCALE"));
        }

        private static object Parse(string type, string text)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            double[] N() => text.Trim('(', ')').Split(',').Select(v => double.Parse(v, c)).ToArray();

            switch (type)
            {
                case "Double":
                    return double.Parse(text, c);
                case "Int16":
                    return short.Parse(text, c);
                case "Int32":
                    return int.Parse(text, c);
                case "Int64":
                    return long.Parse(text, c);
                case "Single":
                    return float.Parse(text, c);
                case "Byte":
                    return byte.Parse(text, c);
                case "Decimal":
                    return decimal.Parse(text, c);
                case "Boolean":
                    return bool.Parse(text);
                case "String":
                    return text;
                case "Point3d":
                    return new Point3d(N()[0], N()[1], N()[2]);
                case "Point2d":
                    return new Point2d(N()[0], N()[1]);
                case "Double[]":
                    return new[] { 6.0, 7, 8 };
                case "null":
                    return null;
                default:
                    throw new InvalidDataException(type);
            }
        }

        private static string Shown(object value)
        {
            CultureInfo c = CultureInfo.InvariantCulture;

            switch (value)
            {
                case double d:
                    return "Double " + d.ToString("R", c);
                case Point3d p:
                    return FormattableString.Invariant($"Point3d ({p.X:R},{p.Y:R},{p.Z:R})");
                case Point2d q:
                    return FormattableString.Invariant($"Point2d ({q.X:R},{q.Y:R})");
                default:
                    return value.GetType().Name + " " + Convert.ToString(value, c);
            }
        }

        private static string Outcome(Action call)
        {
            try
            {
                call();
                return "ok";
            }
            catch (Runtime.Exception refused)
            {
                return "!Exception:" + refused.ErrorStatus;
            }
            catch (ArgumentException refused)
            {
                return "!" + refused.GetType().Name;
            }
        }

        [Fact]
        public void Setting_takes_and_refuses_what_AutoCAD_does()
        {
            string[] lines = Measured("VariableSet.txt");
            Assert.Equal(118, lines.Length);
            var wrong = new StringBuilder();

            Command(() =>
            {
                for (int i = 0; i + 1 < lines.Length; i += 2)
                {
                    string head = lines[i].Split(new[] { " = ", " !" }, StringSplitOptions.None)[0];
                    bool taken = lines[i].EndsWith("= String ok", StringComparison.Ordinal);
                    string expected = taken ? "ok" : "!" + lines[i].Substring(head.Length + 2).Split(' ')[0];
                    string[] parts = head.Split(' ', 5);
                    string name = expected == "!ArgumentNullException" && parts[2].Length == 0 ? null : parts[2];
                    object value = Parse(parts[3], parts.Length > 4 ? parts[4] : string.Empty);
                    string outcome = Outcome(() => Application.SetSystemVariable(name, value));
                    string now = lines[i + 1];
                    string after = now.Contains(" !")
                        ? now
                        : "now " + name + " = " + Shown(Application.GetSystemVariable(name));

                    if (outcome != expected || after.TrimEnd() != now.TrimEnd())
                    {
                        wrong.AppendLine(
                            head + ": AutoCAD " + expected + ", " + now + "; here " + outcome + ", " + after
                        );
                    }
                }
            });

            Assert.Equal(string.Empty, wrong.ToString());
        }

        [Fact]
        public void What_a_command_sets_is_undone_with_it_in_one_step()
        {
            string before = StateButTheSeed();
            Session.Start(new CadCommand("TOOL", _ =>
                {
                    Application.SetSystemVariable("LTSCALE", 11.0);
                    Application.SetSystemVariable("USERI1", (short)11);
                    Application.SetSystemVariable("LUPREC", (short)1);
                    return Array.Empty<CadPrompt>();
                }));
            Assert.Equal((short)11, Application.GetSystemVariable("USERI1"));
            Session.Start("U");
            Assert.Equal(1.0, Application.GetSystemVariable("LTSCALE"));
            Assert.Equal((short)0, Application.GetSystemVariable("USERI1"));
            Assert.Equal((short)4, Application.GetSystemVariable("LUPREC"));
            Session.Start("REDO");
            Assert.Equal((short)11, Application.GetSystemVariable("USERI1"));
        }

        [Fact]
        public void Changing_is_told_the_old_value_and_Changed_the_new_one_even_where_it_is_the_same()
        {
            var told = new List<string>();
            SystemVariableChangingEventHandler changing = (s, e) =>
                told.Add($"changing {e.Name} {Application.GetSystemVariable(e.Name)} {s ?? "null"}");
            SystemVariableChangedEventHandler changed = (s, e) =>
                told.Add($"changed {e.Name} {Application.GetSystemVariable(e.Name)} {e.Changed}");
            Application.SystemVariableChanging += changing;
            Application.SystemVariableChanged += changed;

            try
            {
                Application.SetSystemVariable("userI2", (short)1);
                Application.SetSystemVariable("USERI2", (short)1);
                Assert.Throws<Runtime.Exception>(() => Application.SetSystemVariable("LUPREC", (short)99));
                Session.Start("SETVAR");
                Session.Feed("USERI2");
                Session.Feed("6");
            }
            finally
            {
                Application.SystemVariableChanging -= changing;
                Application.SystemVariableChanged -= changed;
            }

            Assert.Equal(
                new[]
                {
                    "changing USERI2 0 null",
                    "changed USERI2 1 True",
                    "changing USERI2 1 null",
                    "changed USERI2 1 True",
                },
                told.Take(4)
            );
            Assert.Equal(6, told.Count);
            Assert.EndsWith("6 True", told[5]);
        }

        [Fact]
        public void A_handler_that_throws_stops_neither_the_others_nor_the_change()
        {
            int heard = 0;
            SystemVariableChangedEventHandler bad = (s, e) => throw new InvalidOperationException("boom");
            SystemVariableChangedEventHandler good = (s, e) => heard++;
            Application.SystemVariableChanged += bad;
            Application.SystemVariableChanged += good;

            try
            {
                Application.SetSystemVariable("USERI3", (short)3);
            }
            finally
            {
                Application.SystemVariableChanged -= bad;
                Application.SystemVariableChanged -= good;
            }

            Assert.Equal(1, heard);
            Assert.Equal((short)3, Application.GetSystemVariable("USERI3"));
            Assert.Contains(Session.History, line => line.Contains("error in event handler: boom"));
        }
    }
}
