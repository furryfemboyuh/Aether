using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Aether.Launcher.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void OnDragAreaPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
    }

    private void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
