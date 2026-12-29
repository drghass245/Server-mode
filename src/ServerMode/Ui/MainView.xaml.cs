using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using ServerMode.Core;

namespace ServerMode.Ui
{
    public partial class MainView : UserControl
    {
        public MainView()
        {
            InitializeComponent();
            PreviewKeyDown += OnPreviewKeyDown;
        }

        private MainViewModel? Model => DataContext as MainViewModel;

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            MainViewModel? model = Model;
            if (model == null || !model.IsCapturingHotkey)
            {
                return;
            }

            e.Handled = true;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                model.IsCapturingHotkey = false;
                return;
            }

            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.ImeProcessed)
            {
                return;
            }

            HotkeyModifiers modifiers = HotkeyModifiers.None;
            ModifierKeys pressed = Keyboard.Modifiers;
            if ((pressed & ModifierKeys.Control) != 0)
            {
                modifiers |= HotkeyModifiers.Control;
            }

            if ((pressed & ModifierKeys.Alt) != 0)
            {
                modifiers |= HotkeyModifiers.Alt;
            }

            if ((pressed & ModifierKeys.Shift) != 0)
            {
                modifiers |= HotkeyModifiers.Shift;
            }

            if ((pressed & ModifierKeys.Windows) != 0)
            {
                modifiers |= HotkeyModifiers.Windows;
            }

            model.CaptureHotkey(modifiers, (uint)KeyInterop.VirtualKeyFromKey(key));
        }
    }

    internal static class Converters
    {
        public static readonly IValueConverter Not = new NotConverter();

        public static readonly IValueConverter Collapsed = new CollapsedConverter();

        private sealed class NotConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => !(value is bool b && b);

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => !(value is bool b && b);
        }

        private sealed class CollapsedConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
                value is bool b && b ? Visibility.Collapsed : Visibility.Visible;

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                throw new NotSupportedException();
        }
    }
}
