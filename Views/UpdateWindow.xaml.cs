using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using BIBIPlayer.ViewModels;

namespace BIBIPlayer.Views;

public partial class UpdateWindow : Window
{
    private readonly UpdateViewModel _vm;

    public UpdateWindow(UpdateViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = _vm;

        _vm.PropertyChanged += OnPropertyChanged;
        Loaded += (_, _) => UpdateProgressClip();
        Closed += (_, _) => _vm.PropertyChanged -= OnPropertyChanged;
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UpdateViewModel.ProgressRatio))
            UpdateProgressClip();
    }

    private void ProgressHost_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateProgressClip();

    private void UpdateProgressClip()
    {
        var w = ProgressHost.ActualWidth > 0 ? ProgressHost.ActualWidth : ProgressHost.Width;
        var h = ProgressHost.ActualHeight > 0 ? ProgressHost.ActualHeight : ProgressHost.Height;
        var filledW = Math.Clamp(_vm.ProgressRatio, 0.0, 1.0) * w;
        FillClip.Rect = new Rect(0, 0, filledW, h);
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        var src = e.OriginalSource as DependencyObject;
        while (src is not null)
        {
            if (src is System.Windows.Controls.Button) return;
            src = System.Windows.Media.VisualTreeHelper.GetParent(src);
        }
        try { DragMove(); } catch { }
    }
}
