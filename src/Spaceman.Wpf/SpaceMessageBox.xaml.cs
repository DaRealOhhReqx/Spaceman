using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spaceman.Wpf.Localization;
using Spaceman.Wpf.Services;

namespace Spaceman.Wpf;

/// <summary>
/// A message box in the program's look (the Windows one would be a light grey box in the dark sky).
/// Same call as <see cref="MessageBox.Show(string, string, MessageBoxButton, MessageBoxImage, MessageBoxResult)"/>.
/// </summary>
public partial class SpaceMessageBox : Window
{
    private MessageBoxResult _result = MessageBoxResult.None;

    private SpaceMessageBox(string text, string title, MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);
        Title = title;
        MessageText.Text = text;

        var (glyph, color) = image switch
        {
            MessageBoxImage.Error => ("✕", "F07178"),
            MessageBoxImage.Warning => ("!", "E8B85C"),
            MessageBoxImage.Question => ("?", "9AA2C8"),
            MessageBoxImage.Information => ("i", "7C86FF"),
            _ => (string.Empty, "7C86FF"),
        };
        BadgeText.Text = glyph;
        Badge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + color));
        Badge.Visibility = glyph.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        var choices = buttons switch
        {
            MessageBoxButton.YesNo => new[] { (MessageBoxResult.Yes, "Yes"), (MessageBoxResult.No, "No") },
            MessageBoxButton.YesNoCancel => new[] { (MessageBoxResult.Yes, "Yes"), (MessageBoxResult.No, "No"), (MessageBoxResult.Cancel, "Cancel") },
            MessageBoxButton.OKCancel => new[] { (MessageBoxResult.OK, "Ok"), (MessageBoxResult.Cancel, "Cancel") },
            _ => new[] { (MessageBoxResult.OK, "Ok") },
        };

        // Enter presses the default answer (the safe one: "No" for questions), Esc the last button.
        if (defaultResult == MessageBoxResult.None || choices.All(c => c.Item1 != defaultResult))
        {
            defaultResult = choices[0].Item1;
        }

        Button? defaultButton = null;
        foreach (var (result, key) in choices)
        {
            var button = new Button
            {
                Content = Loc.T(key),
                MinWidth = 88,
                Margin = new Thickness(choices[0].Item1 == result ? 0 : 8, 0, 0, 0),
                IsDefault = result == defaultResult,
                IsCancel = result == choices[^1].Item1,
            };
            var answer = result;
            button.Click += (_, _) =>
            {
                _result = answer;
                Close();
            };
            if (button.IsDefault)
            {
                defaultButton = button;
                if (TryFindResource("PrimaryButtonStyle") is Style accent)
                {
                    button.Style = accent; // the answer Enter gives, in violet
                }
            }

            ButtonRow.Children.Add(button);
        }

        Loaded += (_, _) => defaultButton?.Focus();
    }

    /// <summary>Shows the box (modal) and returns what the user pressed.</summary>
    public static MessageBoxResult Show(
        string text,
        string title,
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var box = new SpaceMessageBox(text, title, buttons, image, defaultResult);
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsLoaded)
                    ?? (Application.Current?.MainWindow is { IsLoaded: true } main ? main : null);
        if (owner is not null && !ReferenceEquals(owner, box))
        {
            box.Owner = owner;
            box.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            box.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        box.ShowDialog();

        // Closed with the window's X: counts as the last answer (No / Cancel / OK), like the system box.
        return box._result != MessageBoxResult.None
            ? box._result
            : buttons switch
            {
                MessageBoxButton.YesNo => MessageBoxResult.No,
                MessageBoxButton.YesNoCancel or MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
                _ => MessageBoxResult.OK,
            };
    }
}
