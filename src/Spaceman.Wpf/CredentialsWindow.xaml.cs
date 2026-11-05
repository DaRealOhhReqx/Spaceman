using System.Windows;
using Spaceman.Wpf.Services;

namespace Spaceman.Wpf;

/// <summary>Asks for user name and password for network shares. Nothing is saved; the caller keeps the values in memory.</summary>
public partial class CredentialsWindow : Window
{
    public CredentialsWindow(string? userName)
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);
        UserBox.Text = userName ?? string.Empty;
        Loaded += (_, _) => UserBox.Focus();
    }

    public string UserName { get; private set; } = string.Empty;

    public string Password { get; private set; } = string.Empty;

    /// <summary>True if the user pressed "Sign out": the caller must forget the credentials.</summary>
    public bool SignedOut { get; private set; }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        UserName = UserBox.Text.Trim();
        Password = PasswordInput.Password;
        DialogResult = true;
    }

    private void SignOut_Click(object sender, RoutedEventArgs e)
    {
        SignedOut = true;
        UserName = string.Empty;
        Password = string.Empty;
        DialogResult = true;
    }
}
