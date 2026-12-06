using System.Windows;
using OpenDesker.Services;

namespace OpenDesker.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, bool isQuestion)
    {
        InitializeComponent();
        Title = title;
        TitleTxt.Text = title;
        MessageTxt.Text = message;

        var loc = LocalizationService.Instance;
        OkBtn.Content = loc["OK"];
        CancelBtn.Content = loc["Cancel"];
        CancelBtn.Visibility = isQuestion ? Visibility.Visible : Visibility.Collapsed;

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) DragMove();
        };
    }

    public static bool Ask(string title, string message)
    {
        var dlg = new ConfirmDialog(title, message, isQuestion: true);
        return dlg.ShowDialog() == true;
    }

    public static void Info(string title, string message)
    {
        var dlg = new ConfirmDialog(title, message, isQuestion: false);
        dlg.ShowDialog();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
