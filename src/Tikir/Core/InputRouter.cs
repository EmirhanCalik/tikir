using System;

namespace Tikir.Core;

public enum TriggerMode
{
    /// <summary>Repeat while the trigger is held down.</summary>
    Hold,

    /// <summary>Press once to start, press again to stop.</summary>
    Toggle,
}

/// <summary>
/// Decides what a physical key or button event means: assigning a key, starting, stopping or nothing.
/// Called on the hook thread, configured from the UI thread.
/// </summary>
public sealed class InputRouter
{
    private readonly RepeatEngine _engine;
    private readonly Func<InputBinding, bool> _ignoreTrigger;
    private readonly object _gate = new();
    private InputBinding _trigger;
    private TriggerMode _mode;
    private Action<InputBinding>? _capture;
    private InputBinding? _swallow;
    private bool _triggerDown;
    private bool _off;

    /// <param name="engine">Engine to start and stop.</param>
    /// <param name="trigger">Key or button that starts the engine.</param>
    /// <param name="mode">Hold or toggle.</param>
    /// <param name="ignoreTrigger">True when a trigger press is meant for Tıkır's own window.</param>
    public InputRouter(RepeatEngine engine, InputBinding trigger, TriggerMode mode, Func<InputBinding, bool> ignoreTrigger)
    {
        _engine = engine;
        _trigger = trigger;
        _mode = mode;
        _ignoreTrigger = ignoreTrigger;
    }

    /// <summary>True until the key that was just captured is released.</summary>
    public bool IsSwallowing
    {
        get
        {
            lock (_gate)
            {
                return _swallow is not null;
            }
        }
    }

    /// <summary>
    /// The emergency switch. While off, the trigger does nothing. Set under the same lock that starts
    /// the engine, so a trigger press at the same moment cannot start it again.
    /// </summary>
    public bool IsOff
    {
        get
        {
            lock (_gate)
            {
                return _off;
            }
        }

        set
        {
            lock (_gate)
            {
                _off = value;
            }

            if (value)
            {
                _engine.Stop();
            }
        }
    }

    public void Configure(InputBinding trigger, TriggerMode mode)
    {
        lock (_gate)
        {
            if (_trigger.Equals(trigger) && _mode == mode)
            {
                return;
            }

            _trigger = trigger;
            _mode = mode;
            _triggerDown = false;
        }

        _engine.Stop();
    }

    /// <summary>Hands the next key or button press to <paramref name="onCaptured"/> instead of to Windows.</summary>
    public void BeginCapture(Action<InputBinding> onCaptured)
    {
        lock (_gate)
        {
            _capture = onCaptured;
            _triggerDown = false;
        }

        _engine.Stop();
    }

    public void CancelCapture()
    {
        lock (_gate)
        {
            _capture = null;
        }
    }

    /// <summary>Stops and forgets held keys. Used when the session locks and key-up events get lost.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _triggerDown = false;
            _swallow = null;
        }

        _engine.Stop();
    }

    /// <summary>Returns true when Windows should not see this event.</summary>
    public bool Handle(InputBinding input, bool isDown)
    {
        Action<InputBinding>? captured;
        lock (_gate)
        {
            // The rest of a captured press: auto-repeat, then the release.
            if (_swallow is not null && _swallow.Matches(input))
            {
                if (!isDown)
                {
                    _swallow = null;
                }

                return true;
            }

            captured = isDown ? _capture : null;
            if (captured is not null)
            {
                _capture = null;
                _swallow = input;
            }
            else if (_capture is null && _trigger.Matches(input))
            {
                HandleTrigger(input, isDown);
            }
        }

        captured?.Invoke(input);
        return captured is not null;
    }

    private void HandleTrigger(InputBinding input, bool isDown)
    {
        if (!isDown)
        {
            _triggerDown = false;
            if (_mode == TriggerMode.Hold)
            {
                _engine.Stop();
            }

            return;
        }

        if (_triggerDown)
        {
            return; // keyboard auto-repeat
        }

        _triggerDown = true;
        if (_off || _ignoreTrigger(input))
        {
            return;
        }

        if (_mode == TriggerMode.Toggle && _engine.IsRunning)
        {
            _engine.Stop();
        }
        else
        {
            _engine.Start();
        }
    }
}
