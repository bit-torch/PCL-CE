using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PCL.Desktop.ViewModels;

namespace PCL.Desktop;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_viewModel is not null)
                _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel = DataContext as MainWindowViewModel;
            if (_viewModel is not null)
                _viewModel.PropertyChanged += OnViewModelChanged;
        };
        Closed += (_, _) =>
        {
            if (_viewModel is not null)
                _viewModel.PropertyChanged -= OnViewModelChanged;
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
                MaximizeIcon.Data = Geometry.Parse(WindowState == WindowState.Maximized
                    ? "M 1,4 H 10 V 13 H 1 Z M 4,4 V 1 H 13 V 10 H 10"
                    : "M 2,2 H 12 V 12 H 2 Z");
        };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainWindowViewModel.SectionKey))
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (_viewModel is not { ShowSections: true } vm)
                return;

            var section = PageScroll.GetVisualDescendants().OfType<Border>()
                .FirstOrDefault(control => Equals(control.Tag, vm.SectionKey));
            var top = section?.TranslatePoint(default, SectionContent)?.Y ?? 0;
            if (vm.SectionKey is "install" or "settings" or "tools")
                top = 0;
            PageScroll.Offset = new Vector(0, Math.Clamp(top, 0,
                Math.Max(0, PageScroll.Extent.Height - PageScroll.Viewport.Height)));
        }, DispatcherPriority.Loaded);
    }

    private void OnTitlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ||
            e.Source is Avalonia.Visual visual && (visual is Button || visual.FindAncestorOfType<Button>() is not null))
            return;

        if (e.ClickCount == 2)
            ToggleMaximize();
        else
            BeginMoveDrag(e);
    }

    private void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnToggleMaximize(object? sender, RoutedEventArgs e) => ToggleMaximize();
    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
