using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace ServerMode.Platform
{
    internal enum InstanceCommand
    {
        Show,
        Toggle,
        On,
        Off,
    }

    internal sealed class SingleInstance : IDisposable
    {
        private static readonly InstanceCommand[] Commands =
            { InstanceCommand.Show, InstanceCommand.Toggle, InstanceCommand.On, InstanceCommand.Off };

        private readonly Mutex mutex;
        private readonly EventWaitHandle[] events;
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private Thread? listener;

        private SingleInstance(Mutex mutex, EventWaitHandle[] events)
        {
            this.mutex = mutex;
            this.events = events;
        }

        public event Action<InstanceCommand>? CommandReceived;

        public static SingleInstance? TryStart(InstanceCommand? command, out bool refused)
        {
            refused = false;
            try
            {
                return StartOrSignal(command);
            }
            catch (UnauthorizedAccessException)
            {
                refused = true;
                return null;
            }
        }

        private static SingleInstance? StartOrSignal(InstanceCommand? command)
        {
            string prefix = Prefix();
            // Existence of the named mutex is the marker; it is never owned, so any thread may close it.
            var mutex = new Mutex(false, prefix + "Instance", out bool createdNew);
            if (!createdNew)
            {
                mutex.Dispose();
                if (command.HasValue)
                {
                    Signal(prefix, command.Value);
                }

                return null;
            }

            var security = new EventWaitHandleSecurity();
            security.AddAccessRule(new EventWaitHandleAccessRule(
                WindowsIdentity.GetCurrent().User!, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            var events = new EventWaitHandle[Commands.Length];
            for (int i = 0; i < Commands.Length; i++)
            {
                events[i] = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + Commands[i], out _, security);
            }

            return new SingleInstance(mutex, events);
        }

        public void Listen()
        {
            listener = new Thread(() =>
            {
                var handles = new WaitHandle[events.Length + 1];
                handles[0] = stop;
                Array.Copy(events, 0, handles, 1, events.Length);
                while (true)
                {
                    int index = WaitHandle.WaitAny(handles);
                    if (index == 0)
                    {
                        return;
                    }

                    CommandReceived?.Invoke(Commands[index - 1]);
                }
            })
            {
                IsBackground = true,
                Name = "ServerMode.SingleInstance",
            };
            listener.Start();
        }

        public void Dispose()
        {
            stop.Set();
            listener?.Join(2000);
            foreach (EventWaitHandle handle in events)
            {
                handle.Dispose();
            }

            mutex.Dispose();
            stop.Dispose();
        }

        private static void Signal(string prefix, InstanceCommand command)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                if (EventWaitHandle.TryOpenExisting(prefix + command, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, out EventWaitHandle? handle))
                {
                    using (handle)
                    {
                        handle.Set();
                    }

                    return;
                }

                Thread.Sleep(100);
            }
        }

        private static string Prefix() => @"Local\ServerMode." + WindowsIdentity.GetCurrent().User!.Value + ".";
    }

    internal sealed class MachineLock : IDisposable
    {
        private const string Name = @"Global\ServerMode.On";
        private Mutex? mutex;

        public bool IsHeld => mutex != null;

        public bool TryAcquire()
        {
            if (mutex != null)
            {
                return true;
            }

            try
            {
                var candidate = new Mutex(false, Name, out bool createdNew);
                if (!createdNew)
                {
                    candidate.Dispose();
                    return false;
                }

                mutex = candidate;
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        public void Release()
        {
            if (mutex != null)
            {
                mutex.Dispose();
                mutex = null;
            }
        }

        public void Dispose() => Release();
    }
}
