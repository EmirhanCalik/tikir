using System;
using System.Diagnostics;
using System.Threading;

namespace Tikir.Core;

public interface IInputSender
{
    /// <summary>False while input would land on Tıkır's own window.</summary>
    bool CanSend(InputBinding binding);

    /// <summary>Returns false when Windows refuses the input, for example on the lock screen.</summary>
    bool Press(InputBinding binding);

    void Release(InputBinding binding);
}

/// <summary>Interruptible wait. Returns early when <paramref name="wake"/> is signalled.</summary>
public interface IWaiter : IDisposable
{
    void Wait(WaitHandle wake, TimeSpan duration);
}

public enum EngineState
{
    Idle,
    Running,

    /// <summary>Started, but the target is Tıkır's own window.</summary>
    Paused,
    LimitReached,
    Blocked,
}

/// <summary>What to repeat. Immutable, so the worker can read it at any time without a lock.</summary>
public sealed class RepeatPlan
{
    public RepeatPlan(InputBinding output, double rate, long limit)
    {
        Output = output;
        Rate = NumberRules.ClampRate(rate);
        Limit = NumberRules.ClampLimit(limit);
    }

    public InputBinding Output { get; }
    public double Rate { get; }

    /// <summary>Stop after this many presses. 0 means no limit.</summary>
    public long Limit { get; }

    public TimeSpan Interval => TimeSpan.FromTicks((long)(TimeSpan.TicksPerSecond / Rate));

    /// <summary>
    /// How long each press is held. Games read input once per frame, so an instant
    /// down/up pair can be missed.
    /// </summary>
    public TimeSpan HoldTime => TimeSpan.FromTicks(Math.Min(Interval.Ticks / 2, 25 * TimeSpan.TicksPerMillisecond));
}

/// <summary>Repeats one key or button on a background thread, at a steady average rate.</summary>
public sealed class RepeatEngine : IDisposable
{
    private static readonly TimeSpan PausePoll = TimeSpan.FromMilliseconds(30);

    private readonly IInputSender _sender;
    private readonly IWaiter _waiter;
    private readonly AutoResetEvent _wake = new(false);
    private readonly object _gate = new();
    private readonly Thread _worker;
    private volatile RepeatPlan _plan;
    private bool _running;
    private bool _disposed;
    private int _run;
    private long _count;
    private EngineState _state = EngineState.Idle;

    public RepeatEngine(IInputSender sender, IWaiter waiter, RepeatPlan plan)
    {
        _sender = sender;
        _waiter = waiter;
        _plan = plan;
        _worker = new Thread(Work) { IsBackground = true, Name = "Tikir repeat", Priority = ThreadPriority.AboveNormal };
        _worker.Start();
    }

    /// <summary>Changes apply from the next press, also during a run.</summary>
    public RepeatPlan Plan
    {
        get => _plan;
        set => _plan = value;
    }

    public long Count => Interlocked.Read(ref _count);

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _running;
            }
        }
    }

    public EngineState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_running || _disposed)
            {
                return;
            }

            _running = true;
            _run++;
            _state = EngineState.Running;
            Interlocked.Exchange(ref _count, 0);
        }

        _wake.Set();
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (!_running)
            {
                return;
            }

            _running = false;
            _state = EngineState.Idle;
        }

        _wake.Set();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _running = false;
            _state = EngineState.Idle;
        }

        // Wait for the worker so a key that is down right now is released before the app exits.
        _wake.Set();
        _worker.Join();
        _waiter.Dispose();
        _wake.Dispose();
    }

    private void Work()
    {
        while (true)
        {
            int run;
            bool running;
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                run = _run;
                running = _running;
            }

            if (running)
            {
                Repeat(run);
            }
            else
            {
                _wake.WaitOne();
            }
        }
    }

    private void Repeat(int run)
    {
        var clock = Stopwatch.StartNew();
        var next = TimeSpan.Zero;

        while (IsCurrent(run))
        {
            var plan = _plan;
            if (!_sender.CanSend(plan.Output))
            {
                SetState(run, EngineState.Paused);
                WaitUntil(clock, clock.Elapsed + PausePoll, run);
                next = clock.Elapsed;
                continue;
            }

            SetState(run, EngineState.Running);
            if (!_sender.Press(plan.Output))
            {
                Finish(run, EngineState.Blocked);
                return;
            }

            try
            {
                WaitUntil(clock, clock.Elapsed + plan.HoldTime, run);
            }
            finally
            {
                _sender.Release(plan.Output);
            }

            if (!CountPress(run, plan.Limit))
            {
                return;
            }

            // Schedule from the planned time, not from now, so small delays do not add up.
            // After a long stall, continue from now instead of sending a burst.
            next += plan.Interval;
            var now = clock.Elapsed;
            if (next < now - plan.Interval)
            {
                next = now;
            }

            WaitUntil(clock, next, run);
        }
    }

    /// <summary>Counts one press. Returns false when the run is over.</summary>
    private bool CountPress(int run, long limit)
    {
        lock (_gate)
        {
            if (_run != run)
            {
                return false;
            }

            var count = Interlocked.Increment(ref _count);
            if (_running && limit > 0 && count >= limit)
            {
                _running = false;
                _state = EngineState.LimitReached;
            }

            return _running;
        }
    }

    private void WaitUntil(Stopwatch clock, TimeSpan due, int run)
    {
        while (IsCurrent(run))
        {
            var left = due - clock.Elapsed;
            if (left <= TimeSpan.Zero)
            {
                return;
            }

            _waiter.Wait(_wake, left);
        }
    }

    private bool IsCurrent(int run)
    {
        lock (_gate)
        {
            return _running && _run == run;
        }
    }

    private void SetState(int run, EngineState state)
    {
        lock (_gate)
        {
            if (_running && _run == run)
            {
                _state = state;
            }
        }
    }

    private void Finish(int run, EngineState state)
    {
        lock (_gate)
        {
            if (_running && _run == run)
            {
                _running = false;
                _state = state;
            }
        }
    }
}
