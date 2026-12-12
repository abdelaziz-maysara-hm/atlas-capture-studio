using System.Windows;
using System.Windows.Input;

namespace AtlasCaptureStudio.Controls;

public static class FileDrop
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command",
        typeof(ICommand),
        typeof(FileDrop),
        new PropertyMetadata(null, OnCommandChanged));

    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    private static void OnCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not UIElement element)
        {
            return;
        }

        element.AllowDrop = true;
        element.PreviewDragOver -= OnDragOver;
        element.Drop -= OnDrop;
        if (args.NewValue is ICommand)
        {
            element.PreviewDragOver += OnDragOver;
            element.Drop += OnDrop;
        }
    }

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static void OnDrop(object sender, DragEventArgs e)
    {
        if (sender is not DependencyObject element || GetCommand(element) is not ICommand command)
        {
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && command.CanExecute(files))
        {
            command.Execute(files);
        }
    }
}
