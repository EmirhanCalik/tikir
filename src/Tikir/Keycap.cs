using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Tikir;

/// <summary>A button that looks and moves like a keyboard key.</summary>
public sealed class Keycap : Button
{
    public static readonly DependencyProperty LegendProperty =
        DependencyProperty.Register(nameof(Legend), typeof(string), typeof(Keycap), new PropertyMetadata(""));

    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(Keycap), new PropertyMetadata(false));

    public static readonly DependencyProperty IsListeningProperty =
        DependencyProperty.Register(nameof(IsListening), typeof(bool), typeof(Keycap), new PropertyMetadata(false));

    private const double Travel = 5;

    // Created here because WPF freezes transforms declared in a template, and frozen ones cannot animate.
    private readonly TranslateTransform _travel = new();
    private readonly ScaleTransform _countdown = new();

    /// <summary>Text on the key.</summary>
    public string Legend
    {
        get => (string)GetValue(LegendProperty);
        set => SetValue(LegendProperty, value);
    }

    /// <summary>Lit while the macro runs.</summary>
    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>Waiting for the user to press the key to assign.</summary>
    public bool IsListening
    {
        get => (bool)GetValue(IsListeningProperty);
        private set => SetValue(IsListeningProperty, value);
    }

    // Follows the Windows "Animation effects" setting.
    private static bool MotionAllowed => SystemParameters.ClientAreaAnimation;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("PART_Top") is UIElement top)
        {
            top.RenderTransform = _travel;
        }

        if (GetTemplateChild("PART_Countdown") is UIElement countdown)
        {
            countdown.RenderTransform = _countdown;
        }
    }

    /// <summary>One quick press.</summary>
    public void Tap()
    {
        if (!MotionAllowed)
        {
            return;
        }

        _travel.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames =
            {
                new EasingDoubleKeyFrame(Travel, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45))),
                new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140)), new QuadraticEase()),
            },
        });
    }

    /// <summary>Keeps the key down or lets it up.</summary>
    public void SetDown(bool down) => _travel.BeginAnimation(
        TranslateTransform.YProperty,
        new DoubleAnimation(down ? Travel : 0, TimeSpan.FromMilliseconds(MotionAllowed ? 80 : 0)));

    /// <summary>Shows a bar that runs out after <paramref name="time"/>.</summary>
    public void StartListening(TimeSpan time)
    {
        IsListening = true;
        _countdown.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, time));
    }

    public void StopListening()
    {
        IsListening = false;
        _countdown.BeginAnimation(ScaleTransform.ScaleXProperty, null);
    }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        SetDown(IsPressed);
    }
}
