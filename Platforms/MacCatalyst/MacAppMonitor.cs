using System;
using System.Collections.Generic;
using System.Text;

namespace AppTimeTracker_Chronos_.Service
{
    internal class MacAppMonitor : IAppMonitor
    {
        public string? GetActiveProcessName()
        {
            //Будет реализовано позже
            return "NotImplementedOnMac";
        }
    }
}
