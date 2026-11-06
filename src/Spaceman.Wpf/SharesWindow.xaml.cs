using System.Windows;
using System.Windows.Input;
using Spaceman.Core.Network;
using Spaceman.Wpf.Localization;
using Spaceman.Wpf.Services;

namespace Spaceman.Wpf;

/// <summary>Lists the shares of a server so one can be picked for scanning (like "net view \\server").</summary>
public partial class SharesWindow : Window
{
    private readonly string? _userName;
    private readonly string? _password;

    /// <param name="server">Server to list right away; empty = wait for the user to enter one.</param>
    /// <param name="userName">Optional credentials, used to connect to the server before listing.</param>
    public SharesWindow(string server, string? userName, string? password)
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);
        _userName = userName;
        _password = password;
        ServerBox.Text = server;
        Loaded += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(ServerBox.Text))
            {
                await LoadAsync();
            }
        };
    }

    /// <summary>The chosen share as <c>\\server\share</c>; null if the dialog was cancelled.</summary>
    public string? SelectedPath { get; private set; }

    /// <summary>Number of shares currently listed.</summary>
    public int ShareCount => SharesList.Items.Count;

    /// <summary>The text shown below the list (errors, "no shares found").</summary>
    public string Status => StatusText.Text;

    private async void Load_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    private async Task LoadAsync()
    {
        var server = ServerBox.Text.Trim().TrimStart('\\', '/');
        if (server.Length == 0)
        {
            return;
        }

        var includeAdmin = AdminBox.IsChecked == true;
        StatusText.Text = Loc.T("Loading");
        try
        {
            var shares = await Task.Run(() => Enumerate(server, includeAdmin));
            SharesList.ItemsSource = shares;
            StatusText.Text = shares.Count == 0 ? Loc.T("SharesNone") : string.Empty;
        }
        catch (Exception ex)
        {
            SharesList.ItemsSource = null;
            StatusText.Text = $"{Loc.T("SharesFailed")}: {ex.Message}";
        }
    }

    private IReadOnlyList<ShareInfo> Enumerate(string server, bool includeAdmin)
    {
        // With credentials, connect to the server's IPC$ first: that is what allows listing its shares.
        NetworkConnection? connection = null;
        try
        {
            if (!string.IsNullOrEmpty(_userName))
            {
                connection = NetworkConnection.Connect($@"\\{server}\IPC$", _userName, _password);
            }

            return ShareEnumerator.List(server, includeAdmin);
        }
        finally
        {
            connection?.Dispose();
        }
    }

    private void Use_Click(object sender, RoutedEventArgs e) => Accept();

    private void SharesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SharesList.SelectedItem is not null)
        {
            Accept();
        }
    }

    private void Accept()
    {
        if (SharesList.SelectedItem is not ShareInfo share)
        {
            return;
        }

        var server = ServerBox.Text.Trim().TrimStart('\\', '/');
        SelectedPath = $@"\\{server}\{share.Name}";
        DialogResult = true;
    }
}
