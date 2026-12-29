using System;
using System.Windows;
using System.Windows.Threading;
using ServerMode.Core;
using ServerMode.Platform;
using ServerMode.Ui;

namespace ServerMode
{
    public partial class App : Application
    {
        private SingleInstance? instance;
        private AppController? controller;

        internal static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

        internal static void ApplyTheme(AppTheme theme)
        {
            CurrentTheme = theme;
            string file = theme == AppTheme.Dark ? "Dark" : theme == AppTheme.HighContrast ? "HighContrast" : "Light";
            Current.Resources.MergedDictionaries[0] = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Ui/Themes/" + file + ".xaml"),
            };
            if (Current is App app)
            {
                app.controller?.OnThemeChanged();
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            SafeDllSearch.Apply();
            CommandLine command = CommandLine.Parse(e.Args);
            ApplyTheme(WindowsTheme.Current());

            if (command.SnapshotFolder != null)
            {
                int code = Snapshots.Render(command.SnapshotFolder);
                Shutdown(code);
                return;
            }

            instance = SingleInstance.TryStart(command.ForwardedCommand, out bool refused);
            if (instance == null)
            {
                if (refused && !command.Background)
                {
                    MessageBox.Show("Server Mode is already running as administrator. Open it from the tray, or quit it there and start it normally.",
                        "Server Mode", MessageBoxButton.OK, MessageBoxImage.Information);
                }

                Shutdown(0);
                return;
            }

            DispatcherUnhandledException += OnUnhandledException;
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                args.SetObserved();
                Dispatcher.BeginInvoke(new Action(() => controller?.ReportUnexpected(args.Exception.GetBaseException())));
            };
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                try
                {
                    new ActivityLog(AppPaths.Activity).Add(ActivityKind.Error, "Server Mode stopped unexpectedly",
                        "Start it again: the mode resumes or settings are restored automatically.", args.ExceptionObject.ToString());
                }
                catch (Exception)
                {
                }
            };
            controller = new AppController();
            try
            {
                controller.Start(showWindow: !command.Background && command.Action == null);
            }
            catch (Exception startError)
            {
                controller.ReportUnexpected(startError);
                MessageBox.Show("Server Mode could not start: " + startError.Message, "Server Mode", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            instance.CommandReceived += received => Dispatcher.BeginInvoke(new Action(() => controller.Execute(received)));
            instance.Listen();
            if (command.Action.HasValue)
            {
                controller.Execute(command.Action.Value);
            }
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            controller?.OnSessionEnding();
            base.OnSessionEnding(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            controller?.Dispose();
            instance?.Dispose();
            base.OnExit(e);
        }

        private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            try
            {
                controller?.ReportUnexpected(e.Exception);
            }
            catch (Exception)
            {
            }
        }
    }

    internal sealed class CommandLine
    {
        public bool Background { get; private set; }

        public InstanceCommand? Action { get; private set; }

        public string? SnapshotFolder { get; private set; }

        public InstanceCommand? ForwardedCommand => Action ?? (Background ? (InstanceCommand?)null : InstanceCommand.Show);

        public static CommandLine Parse(string[] args)
        {
            var result = new CommandLine();
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i].ToLowerInvariant())
                {
                    case "--background":
                        result.Background = true;
                        break;
                    case "--show":
                        result.Action = InstanceCommand.Show;
                        break;
                    case "--toggle":
                        result.Action = InstanceCommand.Toggle;
                        break;
                    case "--on":
                        result.Action = InstanceCommand.On;
                        break;
                    case "--off":
                        result.Action = InstanceCommand.Off;
                        break;
                    case "--render-snapshots" when i + 1 < args.Length:
                        result.SnapshotFolder = args[++i];
                        break;
                }
            }

            return result;
        }
    }

    internal static class SafeDllSearch
    {
        private const uint LoadLibrarySearchSystem32 = 0x00000800;

        public static void Apply()
        {
            try
            {
                SetDefaultDllDirectories(LoadLibrarySearchSystem32);
            }
            catch (EntryPointNotFoundException)
            {
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool SetDefaultDllDirectories(uint directoryFlags);
    }
}
