using System;
using System.Collections.Generic;
using System.Text;

namespace AppTimeTracker_Chronos_.Service
{
    public interface IAppMonitor
    {
        string? GetActiveProcessName();
    }
}
