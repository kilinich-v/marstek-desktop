using System.Windows;

namespace Marstek.Desktop;

/// <summary>Asks before a command goes to the station. Enter and Esc both cancel.</summary>
public partial class ConfirmWindow : Window
{
    private ConfirmWindow(Window owner, string question)
    {
        InitializeComponent();
        Owner = owner;
        QuestionText.Text = question;
        Loaded += (_, _) => CancelButton.Focus();
    }

    public static bool Ask(Window owner, string question) => new ConfirmWindow(owner, question).ShowDialog() == true;

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
