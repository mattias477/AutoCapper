using System;
using System.Windows;
using System.Windows.Controls;
using WinForms = System.Windows.Forms;

namespace AutoCapper
{
    public partial class SelectionOverlay : Window
    {
        public System.Drawing.Rectangle? SelectedRegion { get; private set; }

        private System.Windows.Point _startPoint;
        private bool _selecting;

        public SelectionOverlay()
        {
            InitializeComponent();

            var bounds = WinForms.SystemInformation.VirtualScreen;
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;
        }

        private void Canvas_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _startPoint = e.GetPosition(OverlayCanvas);
            _selecting = true;

            Canvas.SetLeft(SelectionRect, _startPoint.X);
            Canvas.SetTop(SelectionRect, _startPoint.Y);
            SelectionRect.Width = 0;
            SelectionRect.Height = 0;
            SelectionRect.Visibility = Visibility.Visible;

            OverlayCanvas.CaptureMouse();
        }

        private void Canvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!_selecting) return;

            var current = e.GetPosition(OverlayCanvas);

            double x = Math.Min(current.X, _startPoint.X);
            double y = Math.Min(current.Y, _startPoint.Y);
            double w = Math.Abs(current.X - _startPoint.X);
            double h = Math.Abs(current.Y - _startPoint.Y);

            Canvas.SetLeft(SelectionRect, x);
            Canvas.SetTop(SelectionRect, y);
            SelectionRect.Width = w;
            SelectionRect.Height = h;
        }

        private void Canvas_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!_selecting) return;
            _selecting = false;
            OverlayCanvas.ReleaseMouseCapture();

            double x = Canvas.GetLeft(SelectionRect);
            double y = Canvas.GetTop(SelectionRect);
            double w = SelectionRect.Width;
            double h = SelectionRect.Height;

            if (w < 5 || h < 5)
            {
                DialogResult = false;
                Close();
                return;
            }

            int screenX = (int)(Left + x);
            int screenY = (int)(Top + y);

            SelectedRegion = new System.Drawing.Rectangle(screenX, screenY, (int)w, (int)h);
            DialogResult = true;
            Close();
        }

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                DialogResult = false;
                Close();
            }
        }
    }
}