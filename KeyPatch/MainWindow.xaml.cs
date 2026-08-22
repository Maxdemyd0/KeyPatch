using System.Collections.ObjectModel;
using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

using WpfMessageBox = System.Windows.MessageBox;
using KeyPatch.Core.Models;
using KeyPatch.Core.Storage;
using KeyPatch.Windows.Authentication;

using WpfMessageBoxButton = System.Windows.MessageBoxButton;
using WpfMessageBoxImage = System.Windows.MessageBoxImage;
using WpfMessageBoxResult = System.Windows.MessageBoxResult;
using WinForms = System.Windows.Forms;

namespace KeyPatch;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<CorrectionEntry> _corrections = new();

    private readonly JsonCorrectionStore _correctionStore;
    private readonly DiscordAuthService _discordAuthService;
    private readonly CancellationTokenSource _discordAuthCancellation = new();

    public MainWindow()
    {
        InitializeComponent();

        string discordClientId =
            Environment.GetEnvironmentVariable("KEYPATCH_DISCORD_CLIENT_ID") ?? string.Empty;
        _discordAuthService = new DiscordAuthService(discordClientId);
        if (string.IsNullOrWhiteSpace(discordClientId))
        {
            DiscordStatusText.Text = "Set KEYPATCH_DISCORD_CLIENT_ID to configure sign-in.";
        }


        string dataDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData),
            "KeyPatch");

        _correctionStore = new JsonCorrectionStore(
            Path.Combine(dataDirectory, "corrections.json"));

        CorrectionsGrid.ItemsSource = _corrections;

        LoadCorrections();
    }

    // Provide a thread-safe snapshot of the current corrections for background services.
    public List<CorrectionEntry> GetCorrectionsSnapshot()
    {
        if (!Dispatcher.CheckAccess())
        {
            return Dispatcher.Invoke(GetCorrectionsSnapshot);
        }

        return _corrections
            .Select(CloneCorrection)
            .ToList();
    }

    private void LoadCorrections()
    {
        try
        {
            if (!_correctionStore.Exists)
            {
                AddCorrection(new CorrectionEntry
                {
                    Typed = "tgyhte",
                    Replacement = "the",
                    IsEnabled = true
                });

                AddCorrection(new CorrectionEntry
                {
                    Typed = "adn",
                    Replacement = "and",
                    IsEnabled = true
                });

                SaveCorrections();
                return;
            }

            List<CorrectionEntry>? loadedCorrections =
                _correctionStore.Load();

            if (loadedCorrections is null)
            {
                return;
            }

            foreach (CorrectionEntry correction in loadedCorrections)
            {
                AddCorrection(correction);
            }

            SetStatus($"Loaded {_corrections.Count} corrections");
        }
        catch (Exception exception)
        {
            WpfMessageBox.Show(
                $"KeyPatch could not load its corrections.\n\n{exception.Message}",
                "Loading error",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Error);
        }
    }

    private void SaveCorrections()
    {
        try
        {
            _correctionStore.Save(
                _corrections.Select(CloneCorrection));

            SetStatus("Saved");
        }
        catch (Exception exception)
        {
            WpfMessageBox.Show(
                $"KeyPatch could not save its corrections.\n\n{exception.Message}",
                "Saving error",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Error);
        }
    }

    private void AddCorrection_Click(
        object sender,
        RoutedEventArgs e)
    {
        string typed = TypedTextBox.Text.Trim();
        string replacement = ReplacementTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(typed) ||
            string.IsNullOrWhiteSpace(replacement))
        {
            WpfMessageBox.Show(
                "Enter both the typed word and its replacement.",
                "Missing correction",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Information);

            return;
        }

        bool alreadyExists = _corrections.Any(
            correction =>
                correction.Typed.Equals(
                    typed,
                    StringComparison.OrdinalIgnoreCase));

        if (alreadyExists)
        {
            WpfMessageBox.Show(
                $"A correction for “{typed}” already exists.",
                "Duplicate correction",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Information);

            return;
        }

        AddCorrection(new CorrectionEntry
        {
            Typed = typed,
            Replacement = replacement,
            IsEnabled = true
        });

        ClearEditor();
        SaveCorrections();
    }

    private void UpdateCorrection_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CorrectionsGrid.SelectedItem is not CorrectionEntry selected)
        {
            WpfMessageBox.Show(
                "Select a correction to update.",
                "Nothing selected",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Information);

            return;
        }

        string typed = TypedTextBox.Text.Trim();
        string replacement = ReplacementTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(typed) ||
            string.IsNullOrWhiteSpace(replacement))
        {
            WpfMessageBox.Show(
                "Enter both the typed word and its replacement.",
                "Missing correction",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Information);

            return;
        }

        selected.Typed = typed;
        selected.Replacement = replacement;

        CorrectionsGrid.Items.Refresh();

        ClearEditor();
        SaveCorrections();
    }

    private void DeleteCorrection_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CorrectionsGrid.SelectedItem is not CorrectionEntry selected)
        {
            WpfMessageBox.Show(
                "Select a correction to delete.",
                "Nothing selected",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Information);

            return;
        }

        WpfMessageBoxResult result = WpfMessageBox.Show(
            $"Delete the correction “{selected.Typed}” → “{selected.Replacement}”?",
            "Delete correction",
            WpfMessageBoxButton.YesNo,
            WpfMessageBoxImage.Question);

        if (result != WpfMessageBoxResult.Yes)
        {
            return;
        }

        selected.PropertyChanged -= Correction_PropertyChanged;
        _corrections.Remove(selected);

        ClearEditor();
        SaveCorrections();
    }

    private void CorrectionsGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (CorrectionsGrid.SelectedItem is not CorrectionEntry selected)
        {
            return;
        }

        TypedTextBox.Text = selected.Typed;
        ReplacementTextBox.Text = selected.Replacement;
    }

    private void ClearEditor()
    {
        TypedTextBox.Clear();
        ReplacementTextBox.Clear();

        CorrectionsGrid.SelectedItem = null;

        TypedTextBox.Focus();
    }


    private void AddCorrection(CorrectionEntry correction)
    {
        correction.PropertyChanged += Correction_PropertyChanged;
        _corrections.Add(correction);
    }

    private void Correction_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CorrectionEntry.IsEnabled))
        {
            SaveCorrections();
        }
    }

    private static CorrectionEntry CloneCorrection(
        CorrectionEntry correction)
    {
        return new CorrectionEntry
        {
            Typed = correction.Typed,
            Replacement = correction.Replacement,
            IsEnabled = correction.IsEnabled
        };
    }

    private void SetStatus(string message)
    {
        // Try to update the status text on the UI thread and be resilient
        // to the visual tree not being ready yet (StatusText == null).
        void update()
        {
            if (StatusText is null)
            {
                return;
            }

            StatusText.Text = message;
        }

        if (Dispatcher.CheckAccess())
        {
            update();
            return;
        }

        // Schedule update on the UI thread; if the visual tree hasn't been
        // constructed yet the inner check will avoid a NullReferenceException.
        Dispatcher.BeginInvoke((Action)update);
    }

    private async void DiscordAuthButton_Click(object sender, RoutedEventArgs e)
    {
        DiscordAuthButton.IsEnabled = false;
        DiscordStatusText.Text = "Finish signing in through your browser.";

        try
        {
            DiscordUser user = await _discordAuthService.SignInAsync(
                _discordAuthCancellation.Token);
            DiscordDisplayName.Text = user.DisplayName;
            DiscordUsernameText.Text = $"@{user.Username}";
            DiscordAvatarImage.Source = new BitmapImage(new Uri(user.AvatarUrl!));
            DiscordProfilePanel.Visibility = Visibility.Visible;
            DiscordStatusText.Text = "Signed in";
            DiscordAuthButton.Visibility = Visibility.Collapsed;
            DiscordLogoutButton.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException)
        {
            DiscordStatusText.Text = "Sign-in cancelled.";
            DiscordAuthButton.IsEnabled = true;
        }
        catch (Exception exception)
        {
            DiscordStatusText.Text = exception.Message;
            DiscordAuthButton.IsEnabled = true;
        }
    }

    private void DiscordLogoutButton_Click(object sender, RoutedEventArgs e)
    {
        DiscordAvatarImage.Source = null;
        DiscordDisplayName.Text = string.Empty;
        DiscordUsernameText.Text = string.Empty;
        DiscordProfilePanel.Visibility = Visibility.Collapsed;
        DiscordStatusText.Text = "Signed out";
        DiscordLogoutButton.Visibility = Visibility.Collapsed;
        DiscordAuthButton.Visibility = Visibility.Visible;
        DiscordAuthButton.IsEnabled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _discordAuthCancellation.Cancel();
        _discordAuthCancellation.Dispose();
        _discordAuthService.Dispose();
        SaveCorrections();
        base.OnClosed(e);
    }
}
