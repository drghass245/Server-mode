using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Imaging;
using ServerMode.Core;
using ServerMode.Platform;

namespace ServerMode.Ui
{
    public partial class MainWindow : Window
    {
        private string iconName = "app";

        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += (_, _) =>
            {
                FitToScreen();
                ApplyTitleBar();
            };
            SizeChanged += (_, _) => PlaceInCorner();
        }

        internal WindowCorner Corner { get; set; }

        internal bool AllowClose { get; set; }

        internal void SetIcon(bool workOnBattery)
        {
            string name = workOnBattery ? "battery" : "app";
            if (name != iconName)
            {
                iconName = name;
                Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/" + name + ".ico"));
            }
        }

        internal void SetModel(MainViewModel model) => View.DataContext = model;

        internal void ApplyTitleBar() => WindowsTheme.ApplyTitleBar(this, App.CurrentTheme == AppTheme.Dark);

        internal void ShowAndActivate()
        {
            if (!IsVisible)
            {
                Show();
            }

            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }

            PlaceInCorner();

            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!AllowClose)
            {
                e.Cancel = true;
                Hide();
            }

            base.OnClosing(e);
        }

        internal void PlaceInCorner()
        {
            const double Gap = 12;
            Rect area = SystemParameters.WorkArea;
            double height = ActualHeight > 0 ? ActualHeight : Height;
            double width = ActualWidth > 0 ? ActualWidth : Width;
            Left = Corner == WindowCorner.BottomRight ? area.Right - width - Gap : area.Left + Gap;
            Top = Math.Max(area.Top, area.Bottom - height - Gap);
        }

        private void FitToScreen() => MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 48);
    }
}
