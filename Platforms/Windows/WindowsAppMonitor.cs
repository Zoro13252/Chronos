using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AppTimeTracker_Chronos_.Service
{
    internal class WindowsAppMonitor : IAppMonitor
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        public string? GetActiveProcessName()
        {
            var hWind = GetForegroundWindow();
            if (hWind == IntPtr.Zero) return null;

            GetWindowThreadProcessId(hWind, out uint pid);
            if (pid == 0) return null;

            try
            {
                using var proc = Process.GetProcessById((int)pid);
                return proc.ProcessName;
            }
            catch
            {
                return null;
            }
        }
    }
}
