using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace AutoCapper
{
    public partial class MainWindow : Window
    {
        // --- Win32 interop ---
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, int dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;

        // --- App state ---
        private (int X, int Y)? _clickPoint;
        private System.Drawing.Rectangle? _captureRegion; // null = full screen
        private string _saveFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "AutoCapper");
        private CancellationTokenSource? _cts;
        private bool _running;

        public MainWindow()
        {
            InitializeComponent();
            FolderLabel.Text = _saveFolder;
        }

        private void Log(string message)
        {
            string timestamp = DateTime.Now.ToString("HH:mm:ss");
            LogListBox.Items.Add($"[{timestamp}] {message}");
            if (LogListBox.Items.Count > 0)
                LogListBox.ScrollIntoView(LogListBox.Items[LogListBox.Items.Count - 1]);
        }

        private async void PickPointButton_Click(object sender, RoutedEventArgs e)
        {
            PickPointButton.IsEnabled = false;
            for (int i = 3; i >= 1; i--)
            {
                PointLabel.Text = $"Capturing in {i}...";
                PointLabel.Foreground = System.Windows.Media.Brushes.Orange;
                await Task.Delay(1000);
            }

            GetCursorPos(out POINT p);
            _clickPoint = (p.X, p.Y);
            PointLabel.Text = $"({p.X}, {p.Y})";
            PointLabel.Foreground = System.Windows.Media.Brushes.Black;
            Log($"Click point set to ({p.X}, {p.Y})");

            PickPointButton.IsEnabled = true;
        }

        private void SelectAreaButton_Click(object sender, RoutedEventArgs e)
        {
            // Hide the main window so it doesn't block the selection overlay
            this.Hide();

            // Small delay so the window has time to actually disappear before the screenshot-like overlay appears
            var overlay = new SelectionOverlay();
            bool? result = overlay.ShowDialog();

            this.Show();

            if (result == true && overlay.SelectedRegion.HasValue)
            {
                _captureRegion = overlay.SelectedRegion.Value;
                var r = _captureRegion.Value;
                RegionLabel.Text = $"{r.Width}x{r.Height} at ({r.X}, {r.Y})";
                RegionLabel.Foreground = System.Windows.Media.Brushes.Black;
                Log($"Capture area set to {r.Width}x{r.Height} at ({r.X}, {r.Y})");
            }
            else
            {
                Log("Area selection cancelled.");
            }
        }

        private void FullScreenButton_Click(object sender, RoutedEventArgs e)
        {
            _captureRegion = null;
            RegionLabel.Text = "Full screen";
            RegionLabel.Foreground = System.Windows.Media.Brushes.Gray;
            Log("Capture area reset to full screen.");
        }

        private void BrowseButton_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new WinForms.FolderBrowserDialog
            {
                SelectedPath = _saveFolder
            };

            if (dialog.ShowDialog() == WinForms.DialogResult.OK)
            {
                _saveFolder = dialog.SelectedPath;
                FolderLabel.Text = _saveFolder;
            }
        }

        private void ToggleButton_Click(object sender, RoutedEventArgs e)
        {
            if (_running)
                StopLoop();
            else
                StartLoop();
        }

        private void StartLoop()
        {
            if (_clickPoint == null)
            {
                System.Windows.MessageBox.Show("Please pick a click point first.", "No click point",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!double.TryParse(IntervalTextBox.Text, out double interval) || interval <= 0)
            {
                System.Windows.MessageBox.Show("Interval must be a positive number.", "Invalid interval",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Directory.CreateDirectory(_saveFolder);

            _running = true;
            ToggleButton.Content = "Stop";
            ToggleButton.Background = System.Windows.Media.Brushes.Firebrick;
            Log($"Started. Clicking every {interval}s at ({_clickPoint.Value.X}, {_clickPoint.Value.Y}).");

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            var point = _clickPoint.Value;
            var region = _captureRegion;

            Task.Run(() => RunLoopAsync(point, region, interval, token));
        }

        private void StopLoop()
        {
            _running = false;
            _cts?.Cancel();
            ToggleButton.Content = "Start";
            ToggleButton.Background = System.Windows.Media.Brushes.SeaGreen;
            Log("Stopped.");
        }

        private async Task RunLoopAsync((int X, int Y) point, System.Drawing.Rectangle? region, double interval, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    ClickAt(point.X, point.Y);
                    string filename = $"capture_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                    string filepath = Path.Combine(_saveFolder, filename);
                    CaptureScreenshot(filepath, region);

                    Dispatcher.Invoke(() => Log($"Clicked and saved {filename}"));
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => Log($"Error: {ex.Message}"));
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(interval), token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }

            Dispatcher.Invoke(() =>
            {
                _running = false;
                ToggleButton.Content = "Start";
                ToggleButton.Background = System.Windows.Media.Brushes.SeaGreen;
            });
        }

        private static void ClickAt(int x, int y)
        {
            SetCursorPos(x, y);
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0);
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, 0);
        }

        private static void CaptureScreenshot(string filepath, System.Drawing.Rectangle? region)
        {
            System.Drawing.Rectangle bounds = region ?? WinForms.SystemInformation.VirtualScreen;

            using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bitmap);
            g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
            bitmap.Save(filepath, ImageFormat.Png);
        }

        protected override void OnClosed(EventArgs e)
        {
            _cts?.Cancel();
            base.OnClosed(e);
        }
    }
}