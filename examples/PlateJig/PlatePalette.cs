using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
#if AUTOCAD
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
#else
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;
#endif

namespace PlateJig
{
    /// <summary>PLATEPALETTE shows a palette with the chamfer and the layer the plates are drawn with.</summary>
    public sealed class PlatePalette
    {
        private static PaletteSet _palettes;

        /// <summary>Shows the palette, made at the first time. The controls are made in code: the app compiles no XAML.</summary>
        [CommandMethod("PLATEPALETTE")]
        public void Show()
        {
            if (_palettes == null)
            {
                _palettes = new PaletteSet("Plates", new Guid("6f0f4f57-5d0e-4a53-9b35-3c6b7b0f9a21"));
                // A background of its own: a palette may be dark, and the text of a label is black.
                var panel = new StackPanel { Margin = new Thickness(8), Background = SystemColors.ControlBrush };
                var chamfer = new TextBox { Text = PlateSettings.Chamfer.ToString(CultureInfo.InvariantCulture) };
                var layer = new TextBox { Text = PlateSettings.Layer };

                chamfer.LostFocus += (sender, e) =>
                {
                    if (
                        double.TryParse(
                            chamfer.Text,
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double given
                        )
                        && given >= 0
                    )
                    {
                        PlateSettings.Chamfer = given;
                    }
                };
                layer.LostFocus += (sender, e) =>
                {
                    if (!string.IsNullOrWhiteSpace(layer.Text))
                    {
                        PlateSettings.Layer = layer.Text.Trim();
                    }
                };

                panel.Children.Add(new Label { Content = "Chamfer" });
                panel.Children.Add(chamfer);
                panel.Children.Add(new Label { Content = "Layer" });
                panel.Children.Add(layer);
                _palettes.AddVisual("Plates", panel);
            }

            _palettes.Visible = true;
        }
    }
}
