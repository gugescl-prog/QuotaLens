using System;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.2.0.0")]
[assembly: System.Reflection.AssemblyProduct("QuotaLens")]

namespace QuotaLens
{
    // The installer can request a clean shutdown without terminating unrelated processes.
    internal sealed class Lifetime : IDisposable
    {
        private readonly EventWaitHandle stop;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        private static string EventName
        {
            get { return @"Local\QuotaLens.Stop." + Application.ExecutablePath.ToUpperInvariant().Replace('\\', '/'); }
        }

        public static bool StopRequested(string[] args)
        {
            if (args.Length != 1 || args[0] != "--stop") return false;
            EventWaitHandle signal;
            if (EventWaitHandle.TryOpenExisting(EventName, out signal))
            {
                using (signal) signal.Set();
                for (int i = 0; i < 50; i++)
                {
                    Thread.Sleep(100);
                    if (!EventWaitHandle.TryOpenExisting(EventName, out signal)) break;
                    signal.Dispose();
                }
            }
            return true;
        }

        public Lifetime()
        {
            stop = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
            timer.Interval = 500;
            timer.Tick += delegate { if (stop.WaitOne(0)) Application.Exit(); };
            timer.Start();
        }

        public void Dispose()
        {
            timer.Dispose();
            stop.Dispose();
        }
    }
}
