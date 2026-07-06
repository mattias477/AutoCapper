using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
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
            this.Hide();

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

            if (!int.TryParse(CountTextBox.Text, out int maxCount) || maxCount < 0)
            {
                System.Windows.MessageBox.Show("Number of screenshots must be 0 or a positive whole number.", "Invalid count",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Directory.CreateDirectory(_saveFolder);

            _running = true;
            ToggleButton.Content = "Stop";
            ToggleButton.Background = System.Windows.Media.Brushes.Firebrick;
            string limitText = maxCount == 0 ? "unlimited" : maxCount.ToString();
            Log($"Started. Clicking every {interval}s at ({_clickPoint.Value.X}, {_clickPoint.Value.Y}). Limit: {limitText}.");

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            var point = _clickPoint.Value;
            var region = _captureRegion;

            Task.Run(() => RunLoopAsync(point, region, interval, maxCount, token));
        }

        private void StopLoop()
        {
            _running = false;
            _cts?.Cancel();
            ToggleButton.Content = "Start";
            ToggleButton.Background = System.Windows.Media.Brushes.SeaGreen;
            Log("Stopped.");
        }

        private async Task RunLoopAsync((int X, int Y) point, System.Drawing.Rectangle? region, double interval, int maxCount, CancellationToken token)
        {
            int taken = 0;

            while (!token.IsCancellationRequested)
            {
                try
                {
                    ClickAt(point.X, point.Y);
                    string filename = $"capture_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
                    string filepath = Path.Combine(_saveFolder, filename);
                    CaptureScreenshot(filepath, region);
                    taken++;

                    int currentCount = taken;
                    Dispatcher.Invoke(() => Log($"Clicked and saved {filename} ({currentCount}"
                        + (maxCount > 0 ? $"/{maxCount}" : "") + ")"));

                    // Stop if we've hit the requested count
                    if (maxCount > 0 && taken >= maxCount)
                    {
                        Dispatcher.Invoke(() => Log($"Reached {maxCount} screenshots. Stopping."));
                        break;
                    }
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

        // --- PDF creation ---
        private void PdfButton_Click(object sender, RoutedEventArgs e)
        {
            // Pick the folder of images
            string sourceFolder;
            using (var folderDialog = new WinForms.FolderBrowserDialog
            {
                Description = "Select the folder containing the images to combine",
                SelectedPath = _saveFolder
            })
            {
                if (folderDialog.ShowDialog() != WinForms.DialogResult.OK)
                    return;
                sourceFolder = folderDialog.SelectedPath;
            }

            // Gather image files, sorted by name (timestamped names sort chronologically)
            var imageExtensions = new[] { ".png", ".jpg", ".jpeg", ".bmp" };
            var images = Directory.GetFiles(sourceFolder)
                .Where(f => imageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (images.Count == 0)
            {
                System.Windows.MessageBox.Show("No images found in that folder.", "Nothing to combine",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Ask where to save the PDF
            string outputPath;
            using (var saveDialog = new WinForms.SaveFileDialog
            {
                Filter = "PDF files (*.pdf)|*.pdf",
                FileName = "AutoCapper.pdf",
                InitialDirectory = sourceFolder
            })
            {
                if (saveDialog.ShowDialog() != WinForms.DialogResult.OK)
                    return;
                outputPath = saveDialog.FileName;
            }

            try
            {
                CreatePdf(images, outputPath);
                Log($"Created PDF with {images.Count} image(s): {Path.GetFileName(outputPath)}");
                System.Windows.MessageBox.Show($"PDF created with {images.Count} image(s).",
                    "Done", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Log($"PDF error: {ex.Message}");
                System.Windows.MessageBox.Show($"Failed to create PDF: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static void CreatePdf(System.Collections.Generic.List<string> imagePaths, string outputPath)
        {
            using var document = new PdfDocument();

            foreach (var imagePath in imagePaths)
            {
                using var xImage = XImage.FromFile(imagePath);

                var page = document.AddPage();
                page.Width = XUnit.FromPoint(xImage.PixelWidth * 72.0 / xImage.HorizontalResolution);
                page.Height = XUnit.FromPoint(xImage.PixelHeight * 72.0 / xImage.VerticalResolution);

                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(xImage, 0, 0, page.Width.Point, page.Height.Point);
            }

            document.Save(outputPath);
        }

        protected override void OnClosed(EventArgs e)
        {
            _cts?.Cancel();
            base.OnClosed(e);
        }
    }
}