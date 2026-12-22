using System;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ParadiseGameLauncher;


// One CPU / RAM / GPU ring. Used small in the nav bar and big in the dashboard.
//   Label – "CPU", "RAM" or "GPU", shown under the ring
//   Value – 0 to 100, how full the ring is (also the % in the middle)
//   Size  – how wide the ring is in pixels; the text scales with it
public sealed partial class UsageRing : UserControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(UsageRing), new PropertyMetadata("", OnAnythingChanged));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(int), typeof(UsageRing), new PropertyMetadata(0, OnAnythingChanged));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(UsageRing), new PropertyMetadata(64.0, OnAnythingChanged));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public int Value
    {
        get => (int)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public UsageRing()
    {
        InitializeComponent();
        UpdateView();
    }

    private static void OnAnythingChanged(DependencyObject ring, DependencyPropertyChangedEventArgs e) =>
        ((UsageRing)ring).UpdateView();

    // Redraws the ring with the current Label, Value and Size.
    private void UpdateView()
    {
        if (Ring == null)
            return; // still being created

        int value = Math.Clamp(Value, 0, 100);

        Ring.Width = Size;
        Ring.Height = Size;
        Ring.Value = value;
        Ring.Foreground = new SolidColorBrush(ColorFor(value));

        PercentText.Text = $"{value}%";
        PercentText.FontSize = Math.Max(10, Size * 0.26);

        LabelText.Text = Label;
        LabelText.FontSize = Math.Max(10, Size * 0.18);
    }

    // Green under 50%, yellow from 50%, red from 80% (moved here from HardwareInfo).
    public static Color ColorFor(int value)
    {
        if (value >= 80) return ColorHelper.FromArgb(255, 0xFF, 0x44, 0x44); // red
        if (value >= 50) return ColorHelper.FromArgb(255, 0xFF, 0xD7, 0x00); // yellow/gold
        return ColorHelper.FromArgb(255, 0x00, 0xFF, 0x7F);                  // spring green
    }
}
