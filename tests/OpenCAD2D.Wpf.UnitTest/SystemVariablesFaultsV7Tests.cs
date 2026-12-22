using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Faults of the System Variables window found in review: Set with the box left alone changing a real number to the value
    /// SETVAR shows rounded, the box holding the rounded value, variables the app keeps in its settings file said to be not
    /// saved, and a description whose range is not the rule's.
    /// </summary>
    public sealed class SystemVariablesFaultsV7Tests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();
        private readonly List<IDisposable> _disposables = new List<IDisposable>();

        public void Dispose()
        {
            foreach (IDisposable item in _disposables)
            {
                item.Dispose();
            }

            _folder.Dispose();
        }

        private MainViewModel Opened()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        private SystemVariablesViewModel Shown(MainViewModel model)
        {
            var dialog = new SystemVariablesViewModel(model);
            _disposables.Add(dialog);
            return dialog;
        }

        private static SystemVariableRow Row(SystemVariablesViewModel dialog, string name)
        {
            SystemVariableRow row = dialog.Rows.Single(r => r.Name == name);
            dialog.Selected = row;
            return row;
        }

        // ---- Set with the box left alone

        [Fact]
        public void SetWithTheBoxLeftAlone_ChangesNothing_OfARealNumberSetvarShowsRounded()
        {
            MainViewModel model = Opened();
            model.Document.Database.Ltscale = 0.03937007874015748;
            SystemVariablesViewModel dialog = Shown(model);

            SystemVariableRow row = Row(dialog, "LTSCALE");

            Assert.Equal("0.0394", row.Value);
            Assert.Equal("0.03937007874015748", dialog.TypedText);
            Assert.False(dialog.IsEditing);

            Assert.True(dialog.Set());

            Assert.Equal(0.03937007874015748, model.Document.Database.Ltscale);
            Assert.False(model.Document.CanUndo);
            Assert.Equal("0.0394", row.Value);
            Assert.False(dialog.HasProblem);
        }

        [Fact]
        public void OneDigitEditedInTheBox_KeepsTheRestOfTheValue()
        {
            MainViewModel model = Opened();
            model.Document.Database.Ltscale = 0.03937007874015748;
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");

            dialog.TypedText = dialog.TypedText.Replace("0.0393", "0.0383");

            Assert.True(dialog.IsEditing);
            Assert.True(dialog.Set());
            Assert.Equal(0.03837007874015748, model.Document.Database.Ltscale);
            Assert.Equal("0.03837007874015748", dialog.TypedText);
            Assert.Equal("0.0384", Row(dialog, "LTSCALE").Value);
        }

        [Theory]
        [InlineData(0.1)]
        [InlineData(25.4)]
        [InlineData(1.0 / 3.0)]
        [InlineData(1234567.891234567)]
        [InlineData(1E-9)]
        [InlineData(0.30000000000000004)]
        public void TheBoxOfARealNumber_ReadsBackAsTheVeryNumber(double value)
        {
            MainViewModel model = Opened();
            model.Document.Database.Ltscale = value;
            SystemVariablesViewModel dialog = Shown(model);

            Row(dialog, "LTSCALE");

            Assert.Equal(value, double.Parse(dialog.TypedText, CultureInfo.InvariantCulture));
            Assert.True(dialog.Set());
            Assert.Equal(value, model.Document.Database.Ltscale);
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void TheBoxOfARealNumber_FollowsAChangeMadeAtTheCommandLine_ToTheFullValue()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");

            Assert.Equal("1", dialog.TypedText);

            Assert.Null(model.Session.Registry.FindVariable("LTSCALE").SetFromText(model.Session, "0.123456789"));

            Assert.Equal("0.1235", Row(dialog, "LTSCALE").Value);
            Assert.Equal("0.123456789", dialog.TypedText);
        }

        [Fact]
        public void ARealNumberSetFromTheBox_StillTakesTheValueTyped()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");

            dialog.TypedText = "2.5";

            Assert.True(dialog.Set());
            Assert.Equal(2.5, model.Document.Database.Ltscale);
            Assert.Equal("SETVAR", model.Document.NextUndo.Name);
        }

        // ---- Where a variable is kept

        [Theory]
        [InlineData("SECURELOAD")]
        [InlineData("TRUSTEDPATHS")]
        [InlineData("LEGACYCODESEARCH")]
        [InlineData("SSLOCATE")]
        [InlineData("SSMAUTOOPEN")]
        [InlineData("SSMPOLLTIME")]
        [InlineData("SSMSHEETSTATUS")]
        public void TheVariablesOfTheSettingsFile_SayTheAppKeepsThem(string name)
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            Assert.Equal("App", Row(dialog, name).Kept);
        }

        [Fact]
        public void EveryVariableThatChangesTheSettingsFile_IsKeptInTheApp()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            string[] tries = { "0", "1", "2", "3", "30", "40", "a", "C:\\x", "1,2", "0.5", "35" };
            var missed = new List<string>();

            // ORTHOMODE 1 clears the polar bit of AUTOSNAP, as in AutoCAD 2021: what changes the file is AUTOSNAP, an app variable.
            // Cleared before the loop, it leaves ORTHOMODE's own value to be judged.
            model.Session.Registry.FindVariable("AUTOSNAP").SetFromText(model.Session, "55");

            foreach (SystemVariableRow row in dialog.Rows.Where(r => !r.IsReadOnly && r.Kept != "App").ToList())
            {
                foreach (string text in tries)
                {
                    string before = model.Settings.ToJson();
                    row.Variable.SetFromText(model.Session, text);

                    if (model.Settings.ToJson() != before)
                    {
                        missed.Add(row.Name + " (" + row.Kept + ")");
                        break;
                    }
                }
            }

            Assert.True(missed.Count == 0, string.Join(", ", missed));
        }

        // ---- The descriptions

        [Fact]
        public void NoDescription_NamesARangeThatIsNotTheRulesOfItsVariable()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            var wrong = new List<string>();

            foreach (SystemVariableRow row in dialog.Rows)
            {
                Match rule = Regex.Match(row.Rule, @"from (-?\d+) to (-?\d+)");

                if (!rule.Success)
                {
                    continue;
                }

                int least = int.Parse(rule.Groups[1].Value, CultureInfo.InvariantCulture);
                int most = int.Parse(rule.Groups[2].Value, CultureInfo.InvariantCulture);

                // A range the description names may be part of the rule's (DIMZIN: 0 to 3 are for feet and inches, of 0 to 15),
                // never reaching outside it.
                foreach (Match range in Regex.Matches(row.Description, @"(?<![\d.\-])(-?\d+) to (-?\d+)(?!\d|\.\d)"))
                {
                    int from = int.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture);
                    int to = int.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture);

                    if (from < least || to > most)
                    {
                        wrong.Add(row.Name + ": " + range.Value + " but " + rule.Value);
                    }
                }
            }

            Assert.True(wrong.Count == 0, string.Join("; ", wrong));
            Assert.Contains("20 to 600", Row(dialog, "SSMPOLLTIME").Description);
        }
    }
}
