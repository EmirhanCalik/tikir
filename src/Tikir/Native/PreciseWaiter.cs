using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Tikir.Core;

namespace Tikir.Native;

/// <summary>
/// Waits with a high-resolution waitable timer. Normal Windows waits are rounded to about 15 ms,
/// and Windows 11 ignores timeBeginPeriod for a window that a game covers. This timer has neither problem
/// and needs no busy waiting.
/// </summary>
public sealed class PreciseWaiter : IWaiter
{
    private readonly TimerHandle _timer = new();
    private readonly WaitHandle[] _handles = new WaitHandle[2];

    public void Wait(WaitHandle wake, TimeSpan duration)
    {
        var due = -Math.Max(1, duration.Ticks); // negative = relative, in 100 ns units like TimeSpan ticks
        if (!NativeMethods.SetWaitableTimer(_timer.SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        _handles[0] = wake;
        _handles[1] = _timer;
        WaitHandle.WaitAny(_handles);
    }

    public void Dispose() => _timer.Dispose();

    private sealed class TimerHandle : WaitHandle
    {
        public TimerHandle()
        {
            var handle = NativeMethods.CreateWaitableTimerEx(
                IntPtr.Zero, null, NativeMethods.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, NativeMethods.TIMER_ALL_ACCESS);
            if (handle.IsInvalid)
            {
                // Before Windows 10 1803: fall back to the normal, coarser timer.
                handle.Dispose();
                handle = NativeMethods.CreateWaitableTimerEx(IntPtr.Zero, null, 0, NativeMethods.TIMER_ALL_ACCESS);
            }

            if (handle.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            SafeWaitHandle = handle;
        }
    }
}
