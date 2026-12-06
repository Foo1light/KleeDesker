using System.Windows;
using System.Windows.Input;
using OpenDesker.Services;

namespace OpenDesker.Views;

public partial class InputDialog : Window
{
    public string ResultText { get; private set; } = string.Empty;

    public InputDialog(string title, string prompt, string initialValue = "")
    {
        InitializeComponent();
        Title = title;
        PromptText.Text = prompt;
        InputBox.Text = initialValue;
        OkBtn.Content = LocalizationService.Instance["OK"];
        CancelBtn.Content = LocalizationService.Instance["Cancel"];

        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ResultText = InputBox.Text.Trim();
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
        }
    }
}
