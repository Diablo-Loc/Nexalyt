using System.Windows;
namespace Nexalyt.Desktop;
internal static class ProductMessage
{
    internal static MessageBoxResult Show(Window owner, string message, string title = "Nexalyt", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        if (image == MessageBoxImage.Error && title != "Lỗi ứng dụng") { SupportSession.Current?.Capture("operation-error"); }
        return MessageBox.Show(owner, UiText.Translate(message), UiText.Translate(title), buttons, image, defaultResult);
    }
    internal static MessageBoxResult Show(string message, string title = "Nexalyt", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        if (image == MessageBoxImage.Error && title != "Lỗi ứng dụng") { SupportSession.Current?.Capture("operation-error"); }
        return MessageBox.Show(UiText.Translate(message), UiText.Translate(title), buttons, image, defaultResult);
    }
}
