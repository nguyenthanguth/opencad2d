using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's New Parameter dialog, opened by the fx button of the Block Properties Table: the name of a user parameter, its
    /// value or expression, its type and Display in Properties palette. A refusal is said in the dialog, which stays open.
    /// </summary>
    public partial class NewParameterWindow : Window
    {
        private static readonly (string Name, DxfUserParameterType Type)[] Types =
        {
            ("Real", DxfUserParameterType.Real),
            ("Distance", DxfUserParameterType.Distance),
            ("Area", DxfUserParameterType.Area),
            ("Volume", DxfUserParameterType.Volume),
            ("Angle", DxfUserParameterType.Angle),
            ("String", DxfUserParameterType.Text),
        };

        /// <summary>Makes the dialog over the view model of the block properties table.</summary>
        /// <param name="table">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public NewParameterWindow(BlockTableViewModel table)
        {
            Table = table ?? throw new ArgumentNullException(nameof(table));
            InitializeComponent();
            TypeList.ItemsSource = Types.Select(t => t.Name).ToList();
            TypeList.SelectedIndex = 0;
            Loaded += (sender, e) => NameBox.Focus();
        }

        /// <summary>Gets the view model of the block properties table.</summary>
        public BlockTableViewModel Table { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Gets what the dialog says was refused; empty for nothing.</summary>
        public string Refusal => Problem.Text;

        /// <summary>Fills the dialog, as a user would type it.</summary>
        /// <param name="name">The name.</param>
        /// <param name="value">The value or expression.</param>
        /// <param name="type">The type as the list words it: Real, Distance, Area, Volume, Angle or String.</param>
        /// <param name="show">Display in Properties palette.</param>
        public void Give(string name, string value, string type, bool show)
        {
            NameBox.Text = name;
            ValueBox.Text = value;
            TypeList.SelectedItem = type;
            InPalette.IsChecked = show;
        }

        /// <summary>OK: true where the parameter was made and the dialog may close.</summary>
        /// <returns>Whether it was made.</returns>
        public bool Ok()
        {
            Problem.Text = Table.NewParameter(
                NameBox.Text,
                ValueBox.Text,
                Types[TypeList.SelectedIndex].Type,
                InPalette.IsChecked == true
            ) ?? string.Empty;
            return Problem.Text.Length == 0;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (Ok())
            {
                Close();
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
