using System;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace ServerMode.Tray
{
    internal enum TrayState
    {
        Off,
        On,

        Attention,

        WorkOnBattery,
    }

    internal sealed class TrayIcon : IDisposable
    {
        private readonly NotifyIcon icon;
        private readonly Icon offIcon = LoadIcon("off");
        private readonly Icon onIcon = LoadIcon("on");
        private readonly Icon attentionIcon = LoadIcon("attention");
        private readonly Icon batteryIcon = LoadIcon("battery");
        private readonly ToolStripMenuItem toggleItem;

        public TrayIcon(Action open, Action toggle, Action quit)
        {
            toggleItem = new ToolStripMenuItem("Turn on", null, (_, _) => toggle());
            var openItem = new ToolStripMenuItem("Open Server Mode", null, (_, _) => open());
            openItem.Font = new Font(openItem.Font, System.Drawing.FontStyle.Bold);
            var menu = new ContextMenuStrip();
            menu.Items.Add(toggleItem);
            menu.Items.Add(openItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Quit Server Mode", null, (_, _) => quit()));

            icon = new NotifyIcon
            {
                Icon = offIcon,
                Text = "Server Mode",
                ContextMenuStrip = menu,
                Visible = true,
            };
            icon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    open();
                }
            };
        }

        public void Update(TrayState state, bool isOn, string tooltip)
        {
            icon.Icon = state switch
            {
                TrayState.On => onIcon,
                TrayState.Attention => attentionIcon,
                TrayState.WorkOnBattery => batteryIcon,
                _ => offIcon,
            };
            icon.Text = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip; // Windows limit
            toggleItem.Text = isOn ? "Turn off" : "Turn on";
        }

        public void Notify(string title, string text, bool warning)
        {
            icon.ShowBalloonTip(5000, title, text.Length > 250 ? text.Substring(0, 250) : text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.ContextMenuStrip?.Dispose();
            icon.Dispose();
            offIcon.Dispose();
            onIcon.Dispose();
            attentionIcon.Dispose();
            batteryIcon.Dispose();
        }

        private static Icon LoadIcon(string name)
        {
            var uri = new Uri("pack://application:,,,/Assets/" + name + ".ico");
            using (var stream = System.Windows.Application.GetResourceStream(uri)!.Stream)
            {
                return new Icon(stream, SystemInformation.SmallIconSize);
            }
        }
    }
}
