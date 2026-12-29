using System.Windows;
using ServerMode.Platform;

namespace ServerMode.Ui
{
    public partial class ConfirmDialog : Window
    {
        internal ConfirmDialog(string heading, string message, string confirmText)
        {
            InitializeComponent();
            Heading.Text = heading;
            Message.Text = message;
            ConfirmButton.Content = confirmText;
            SourceInitialized += (_, _) => WindowsTheme.ApplyTitleBar(this, App.CurrentTheme == AppTheme.Dark);
        }

        internal static bool Ask(Window? owner, string heading, string message, string confirmText)
        {
            var dialog = new ConfirmDialog(heading, message, confirmText);
            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.ShowInTaskbar = true;
            }

            return dialog.ShowDialog() == true;
        }

        private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
