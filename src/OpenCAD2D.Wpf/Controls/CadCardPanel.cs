using System;
using System.Windows;
using System.Windows.Controls;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Cards of one width in rows: as many in a row as are 200 wide or more, one at least, 12 between them. Four in a row 811
    /// wide, three at 700.
    /// </summary>
    internal sealed class CadCardPanel : Panel
    {
        private const double Least = 200.0;
        private const double Gap = 12.0;

        private int _columns = 1;
        private double _width;

        protected override Size MeasureOverride(Size availableSize)
        {
            double width = double.IsInfinity(availableSize.Width) ? 4.0 * Least : availableSize.Width;
            _columns = Math.Max(1, (int)(width / Least));
            _width = Math.Max(0.0, (width - ((_columns - 1) * Gap)) / _columns);
            double height = 0.0;
            double row = 0.0;

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
                child.Measure(new Size(_width, double.PositiveInfinity));
                row = Math.Max(row, child.DesiredSize.Height);

                if (i % _columns == _columns - 1 || i == InternalChildren.Count - 1)
                {
                    height += row + Gap;
                    row = 0.0;
                }
            }

            return new Size(width, Math.Max(0.0, height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double y = 0.0;
            double row = 0.0;

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
                int column = i % _columns;
                child.Arrange(new Rect(column * (_width + Gap), y, _width, child.DesiredSize.Height));
                row = Math.Max(row, child.DesiredSize.Height);

                if (column == _columns - 1)
                {
                    y += row + Gap;
                    row = 0.0;
                }
            }

            return finalSize;
        }
    }
}
