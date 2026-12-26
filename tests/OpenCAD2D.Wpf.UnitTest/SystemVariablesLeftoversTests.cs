using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for the System Variables window leftovers: frame variables recorded as TableChanged
    /// (IMAGEFRAME, XCLIPFRAME, WIPEOUTFRAME) updating live on no-prompt, command-line and undo changes, and
    /// angle and point values keeping full round-trip precision in the value box while the list shows SETVAR's
    /// rounded text.
    /// </summary>
    public sealed class SystemVariablesLeftoversTests : IDisposable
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

        private SystemVariablesViewModel Shown(MainViewModel model, List<Action> queue = null)
        {
            var dialog = new SystemVariablesViewModel(model);

            if (queue != null)
            {
                dialog.PostRefresh = queue.Add;
            }

            _disposables.Add(dialog);
            return dialog;
        }

        private static SystemVariableRow Row(SystemVariablesViewModel dialog, string name)
        {
            SystemVariableRow row = dialog.Rows.Single(r => r.Name == name);
            dialog.Selected = row;
            return row;
        }

        private static void RunQueue(List<Action> queue)
        {
            List<Action> run = queue.ToList();
            queue.Clear();

            foreach (Action action in run)
            {
                action();
            }
        }

        // ---- Item 1: IMAGEFRAME, XCLIPFRAME and WIPEOUTFRAME live updates

        [Theory]
        [InlineData("IMAGEFRAME", "1")]
        [InlineData("XCLIPFRAME", "2")]
        [InlineData("WIPEOUTFRAME", "1")]
        public void FrameVariable_ChangedThroughEditor_UpdatesTheRowAtOnce_AndUndoBringsTheOldValueBack(
            string name,
            string read
        )
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow row = Row(dialog, name);
            Assert.Equal(read, row.Value);

            model.Session.Editor.SetVariable(name, 0);

            Assert.Equal("0", row.Value);
            Assert.True(row.IsFlashing);
            Assert.Equal("0", dialog.TypedText);

            model.Execute("U");

            Assert.Equal(read, row.Value);
            Assert.Equal(read, dialog.TypedText);
        }

        [Theory]
        [InlineData("IMAGEFRAME", "1")]
        [InlineData("XCLIPFRAME", "2")]
        [InlineData("WIPEOUTFRAME", "1")]
        public void FrameVariable_ChangedThroughEditorWithIdleRefresh_QueuesRefresh_AndUndoBringsTheOldValueBack(
            string name,
            string read
        )
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            SystemVariableRow row = Row(dialog, name);
            Assert.Equal(read, row.Value);

            model.Session.Editor.SetVariable(name, 0);

            Assert.Single(queue);
            RunQueue(queue);
            Assert.Equal("0", row.Value);
            Assert.True(row.IsFlashing);
            Assert.Equal("0", dialog.TypedText);

            model.Document.Undo();

            Assert.Equal(read, row.Value);
            Assert.Equal(read, dialog.TypedText);
        }

        [Theory]
        [InlineData("IMAGEFRAME", "1")]
        [InlineData("XCLIPFRAME", "2")]
        [InlineData("WIPEOUTFRAME", "1")]
        public void FrameVariable_TypedAtCommandLine_UpdatesTheRowAtOnce_AndUndoBringsTheOldValueBack(
            string name,
            string read
        )
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow row = Row(dialog, name);
            Assert.Equal(read, row.Value);

            model.Execute(name);
            model.Execute("0");

            Assert.Equal("0", row.Value);
            Assert.True(row.IsFlashing);

            model.Execute("U");

            Assert.Equal(read, row.Value);
        }

        [Fact]
        public void WipeoutFramesOption_UpdatesWipeoutFrameRow_AndUndoBringsTheOldValueBack()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow row = Row(dialog, "WIPEOUTFRAME");
            Assert.Equal("1", row.Value);

            model.Execute("WIPEOUT");
            model.Execute("Frames");
            model.Execute("OFF");

            Assert.Equal("0", row.Value);
            Assert.True(row.IsFlashing);

            model.Execute("U");

            Assert.Equal("1", row.Value);
        }

        // ---- Item 2: Full round-trip precision in the value box for points and angles

        [Fact]
        public void Insbase_EditingOnlyYInTheValueBox_KeepsExactX_WhileListShowsRounded()
        {
            MainViewModel model = Opened();
            model.Execute("INSBASE");
            model.Execute("1.23456789,2.5,0");
            Assert.Equal(new GeoPoint3(1.23456789, 2.5, 0.0), model.Document.Database.Insbase);

            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow row = Row(dialog, "INSBASE");

            Assert.Equal("1.2346,2.5000,0.0000", row.Value);
            Assert.Equal("1.23456789,2.5,0", dialog.TypedText);

            dialog.TypedText = dialog.TypedText.Replace(",2.5,", ",3,");
            Assert.True(dialog.Set());
            Assert.False(dialog.HasProblem);

            Assert.Equal(new GeoPoint3(1.23456789, 3.0, 0.0), model.Document.Database.Insbase);
            Assert.Equal("1.2346,3.0000,0.0000", row.Value);
            Assert.Equal("1.23456789,3,0", dialog.TypedText);
        }

        [Fact]
        public void PlanarPoints_EditingOnlyYInTheValueBox_KeepsExactX_WhileListShowsRounded()
        {
            MainViewModel model = Opened();
            model.Execute("LIMMIN");
            model.Execute("1.23456789,2.5");
            model.Execute("SNAPBASE");
            model.Execute("3.45678912,4.5");
            model.Execute("SNAPUNIT");
            model.Execute("2.34567891,5.5");

            SystemVariablesViewModel dialog = Shown(model);

            SystemVariableRow limmin = Row(dialog, "LIMMIN");
            Assert.Equal("1.2346,2.5000", limmin.Value);
            Assert.Equal("1.23456789,2.5", dialog.TypedText);
            dialog.TypedText = dialog.TypedText.Replace(",2.5", ",3");
            Assert.True(dialog.Set());
            Assert.Equal(new GeoPoint2(1.23456789, 3.0), model.Document.Database.Limmin);
            Assert.Equal("1.2346,3.0000", limmin.Value);

            SystemVariableRow snapbase = Row(dialog, "SNAPBASE");
            Assert.Equal("3.4568,4.5000", snapbase.Value);
            Assert.Equal("3.45678912,4.5", dialog.TypedText);
            dialog.TypedText = dialog.TypedText.Replace(",4.5", ",6");
            Assert.True(dialog.Set());
            Assert.Equal(new GeoPoint2(3.45678912, 6.0), model.SnapBase);
            Assert.Equal("3.4568,6.0000", snapbase.Value);

            SystemVariableRow snapunit = Row(dialog, "SNAPUNIT");
            Assert.Equal("2.3457,5.5000", snapunit.Value);
            Assert.Equal("2.34567891,5.5", dialog.TypedText);
            dialog.TypedText = dialog.TypedText.Replace(",5.5", ",7");
            Assert.True(dialog.Set());
            Assert.Equal(2.34567891, model.Snap.GridX);
            Assert.Equal(7.0, model.Snap.GridY);
            Assert.Equal("2.3457,7.0000", snapunit.Value);
        }

        [Fact]
        public void AngbaseInDegreesMinutesSeconds_EditingOnlyDegreesInTheValueBox_KeepsExactMinutesAndSeconds()
        {
            MainViewModel model = Opened();
            model.Execute("AUNITS");
            model.Execute("1");
            model.Execute("AUPREC");
            model.Execute("4");
            model.Execute("ANGBASE");
            model.Execute("12d34'56.789\"");

            double expectedBefore = (12.0 + 34.0 / 60.0 + 56.789 / 3600.0) * Math.PI / 180.0;
            Assert.Equal(expectedBefore, model.Document.Database.Angbase);

            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow row = Row(dialog, "ANGBASE");

            Assert.Equal("12d34'57\"", row.Value);
            Assert.Equal("12d34'56.789\"", dialog.TypedText);

            dialog.TypedText = "22" + dialog.TypedText.Substring(2);
            Assert.True(dialog.Set());
            Assert.False(dialog.HasProblem);

            double expectedAfter = (22.0 + 34.0 / 60.0 + 56.789 / 3600.0) * Math.PI / 180.0;
            Assert.Equal(expectedAfter, model.Document.Database.Angbase);
            Assert.Equal("22d34'57\"", row.Value);
            Assert.Equal("22d34'56.789\"", dialog.TypedText);
        }

        [Fact]
        public void AnglesInEveryUnitFormat_KeepFullPrecisionInTheValueBox_WhileListShowsRounded()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            // Decimal degrees (AUNITS = 0, default AUPREC = 0)
            model.Execute("ANGBASE");
            model.Execute("12.3456789");
            SystemVariableRow angbase = Row(dialog, "ANGBASE");
            Assert.Equal("12", angbase.Value);
            Assert.Equal("12.3456789", dialog.TypedText);
            dialog.TypedText = "2" + dialog.TypedText.Substring(1);
            Assert.True(dialog.Set());
            Assert.Equal(22.3456789 * Math.PI / 180.0, model.Document.Database.Angbase);

            // SNAPANG in DMS with tiny seconds (< 1e-4, ensuring no scientific notation in DMS)
            model.Execute("ANGBASE");
            model.Execute("0");
            model.Execute("AUNITS");
            model.Execute("1");
            model.Execute("SNAPANG");
            model.Execute("15d30'0.00005\"");
            SystemVariableRow snapang = Row(dialog, "SNAPANG");
            Assert.Equal("16d", snapang.Value);
            Assert.Equal("15d30'0.00005\"", dialog.TypedText);
            dialog.TypedText = "25" + dialog.TypedText.Substring(2);
            Assert.True(dialog.Set());
            Assert.Equal((25.0 + 30.0 / 60.0 + 0.00005 / 3600.0) * Math.PI / 180.0, model.SnapAngle);

            // Grads (AUNITS = 2)
            model.Execute("AUNITS");
            model.Execute("2");
            model.Execute("ANGBASE");
            model.Execute("12.3456789g");
            angbase = Row(dialog, "ANGBASE");
            Assert.Equal("12g", angbase.Value);
            Assert.Equal("12.3456789g", dialog.TypedText);

            // Radians (AUNITS = 3)
            model.Execute("AUNITS");
            model.Execute("3");
            model.Execute("ANGBASE");
            model.Execute("0.123456789r");
            angbase = Row(dialog, "ANGBASE");
            Assert.Equal("0r", angbase.Value);
            Assert.Equal("0.123456789r", dialog.TypedText);

            // Surveyor's units (AUNITS = 4)
            model.Execute("AUNITS");
            model.Execute("4");
            model.Execute("AUPREC");
            model.Execute("4");
            model.Execute("ANGBASE");
            model.Execute("N12d34'56.789\"E");
            angbase = Row(dialog, "ANGBASE");
            Assert.Equal("N 12d34'57\" E", angbase.Value);
            Assert.NotEqual(angbase.Value, dialog.TypedText);
            Assert.True(CadUnits.TryAngle(dialog.TypedText, 4, out double parsedSurveyor));
            Assert.Equal(model.Document.Database.Angbase, parsedSurveyor);
            dialog.TypedText = dialog.TypedText.Replace("12d", "22d");
            Assert.True(dialog.Set());
            double expectedSurveyor = (90.0 - (22.0 + 34.0 / 60.0 + 56.789 / 3600.0)) * Math.PI / 180.0;
            Assert.Equal(expectedSurveyor, model.Document.Database.Angbase, 12);
        }

        // ---- V7: app-kept system variables set over Remote (CadEditor.SetVariable) raise the same change signal

        [Theory]
        [InlineData("ARRAYASSOCIATIVITY", 0, "0")]
        [InlineData("REVCLOUDMINARCLENGTH", 2.5, "2.5000")]
        [InlineData("OSMODE", 32, "32")]
        [InlineData("DYNMODE", 1, "1")]
        public void AppKeptVariable_SetThroughEditor_UpdatesAndFlashesSysvdlgLive(
            string name,
            object value,
            string expected
        )
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            SystemVariableRow row = Row(dialog, name);
            Assert.NotEqual(expected, row.Value);

            model.Session.Editor.SetVariable(name, value);

            Assert.Single(queue);
            RunQueue(queue);
            Assert.Equal(expected, row.Value);
            Assert.True(row.IsFlashing);
        }

        [Fact]
        public void SetvarAndEditorSetVariable_RaiseTheSameSystemVariableChangedSignal()
        {
            MainViewModel model = Opened();
            var raised = new List<string>();
            model.Session.SystemVariableChanged += (s, name) => raised.Add(name);

            model.Execute("SETVAR");
            model.Execute("ARRAYASSOCIATIVITY");
            model.Execute("0");
            model.Session.Editor.SetVariable("ARRAYASSOCIATIVITY", 1);
            model.Session.Editor.SetVariable("OSMODE", 32);

            Assert.Equal(new[] { "ARRAYASSOCIATIVITY", "ARRAYASSOCIATIVITY", "OSMODE" }, raised);
        }
    }
}
