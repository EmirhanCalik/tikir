using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Tikir;

/// <summary>A numbered marker that can be dragged. Its centre is the place that gets pressed.</summary>
public sealed class PointMarker : Thumb
{
    public static readonly DependencyProperty NumberProperty =
        DependencyProperty.Register(nameof(Number), typeof(int), typeof(PointMarker), new PropertyMetadata(0));

    public static readonly DependencyProperty IsSelectedProperty =
        DependencyProperty.Register(nameof(IsSelected), typeof(bool), typeof(PointMarker), new PropertyMetadata(false));

    public const double Diameter = 38;

    private readonly ScaleTransform _scale = new();

    public PointMarker()
    {
        Width = Diameter;
        Height = Diameter;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        // Scale the drawing, not the marker: a Thumb measures drags in its own, scaled units.
        var drawing = (UIElement)GetVisualChild(0);
        drawing.RenderTransformOrigin = new Point(0.5, 0.5);
        drawing.RenderTransform = _scale;
    }

    public int Number
    {
        get => (int)GetValue(NumberProperty);
        set => SetValue(NumberProperty, value);
    }

    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    /// <summary>Grows into place when it is added.</summary>
    public void Pop()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var grow = new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new BackEase { Amplitude = 0.5 } };
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }
}
