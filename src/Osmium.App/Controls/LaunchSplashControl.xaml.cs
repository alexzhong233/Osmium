using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Osmium.App.Controls;

public sealed partial class LaunchSplashControl : UserControl
{
    private const int Columns = 16;
    private const int FrameSize = 192;
    private const int FrameCount = 240;
    private const int FramesPerSecond = 120;
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds((double)FrameCount / FramesPerSecond);
    private readonly Stopwatch _clock = new();
    private DispatcherQueueTimer? _deadline;
    private int _frame;
    private bool _dismissed;

    public event EventHandler? Completed;

    public LaunchSplashControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        Loaded -= OnLoaded;
        _clock.Start();
        _deadline = DispatcherQueue.CreateTimer();
        _deadline.Interval = Duration;
        _deadline.IsRepeating = false;
        _deadline.Tick += OnDeadline;
        _deadline.Start();
        CompositionTarget.Rendering += OnRendering;
        AtlasImage.ImageFailed += OnImageFailed;
        try
        {
            AtlasImage.Source = new BitmapImage(new Uri("ms-appx:///Assets/launch/osmium-launch-atlas.png"));
        }
        catch (Exception error)
        {
            Debug.WriteLine($"Osmium launch atlas could not be opened: {error.Message}");
            Dismiss();
        }
    }

    private void OnRendering(object? sender, object args)
    {
        var elapsed = _clock.Elapsed;
        if (elapsed >= Duration)
        {
            Dismiss();
            return;
        }

        // A missed presentation advances to the current atlas cell on the next refresh.
        int frame = (int)(elapsed.Ticks * FramesPerSecond / TimeSpan.TicksPerSecond);
        if (frame == _frame) return;
        _frame = frame;
        FrameOffset.X = -(frame % Columns) * FrameSize;
        FrameOffset.Y = -(frame / Columns) * FrameSize;
    }

    private void OnDeadline(DispatcherQueueTimer sender, object args) => Dismiss();
    private void OnImageFailed(object sender, ExceptionRoutedEventArgs args) => Dismiss();
    private void OnUnloaded(object sender, RoutedEventArgs args) => Dismiss();

    public void Dismiss()
    {
        if (_dismissed) return;
        _dismissed = true;
        Loaded -= OnLoaded;
        Unloaded -= OnUnloaded;
        CompositionTarget.Rendering -= OnRendering;
        AtlasImage.ImageFailed -= OnImageFailed;
        if (_deadline is not null)
        {
            _deadline.Stop();
            _deadline.Tick -= OnDeadline;
            _deadline = null;
        }
        _clock.Stop();
        AtlasImage.Source = null;
        Visibility = Visibility.Collapsed;
        Completed?.Invoke(this, EventArgs.Empty);
    }
}
