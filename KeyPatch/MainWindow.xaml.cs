using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

using WpfMessageBox = System.Windows.MessageBox;

using WpfMessageBoxButton = System.Windows.MessageBoxButton;
using WpfMessageBoxImage = System.Windows.MessageBoxImage;
using WpfMessageBoxResult = System.Windows.MessageBoxResult;
using WinForms = System.Windows.Forms;

namespace KeyPatch;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<CorrectionEntry> _corrections = new();

    private readonly string _dataDirectory;

    private readonly string _correctionsFile;

    public MainWindow()
    {
        InitializeComponent();

        _dataDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData),
            "KeyPatch");

        _correctionsFile = Path.Combine(
            _dataDirectory,
            "corrections.json");

        CorrectionsGrid.ItemsSource = _corrections;

        LoadCorrections();
    }

    // Provide a thread-safe snapshot of the current corrections for background services.
    public List<CorrectionEntry> GetCorrectionsSnapshot()
    {
        // Return a copy to avoid threading issues with the ObservableCollection.
        lock (_corrections)
        {
            return _corrections.ToList();
        }
    }

    private void LoadCorrections()
    {
        try
        {
            Directory.CreateDirectory(_dataDirectory);

            if (!File.Exists(_correctionsFile))
            {
                _corrections.Add(new CorrectionEntry
                {
                    Typed = "tgyhte",
                    Replacement = "the",
                    IsEnabled = true
                });

                _corrections.Add(new CorrectionEntry
                {
                    Typed = "adn",
                    Replacement = "and",
                    IsEnabled = true
                });

                SaveCorrections();
                return;
            }

            string json = File.ReadAllText(_correctionsFile);

            List<CorrectionEntry>? loadedCorrections =
                JsonSerializer.Deserialize<List<CorrectionEntry>>(json);

            if (loadedCorrections is null)
            {
                return;
            }

            foreach (CorrectionEntry correction in loadedCorrections)
            {
                _corrections.Add(correction);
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
            Directory.CreateDirectory(_dataDirectory);

            JsonSerializerOptions options = new()
            {
                WriteIndented = true
            };

            string json = JsonSerializer.Serialize(
                _corrections.ToList(),
                options);

            File.WriteAllText(_correctionsFile, json);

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

        _corrections.Add(new CorrectionEntry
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

    protected override void OnClosed(EventArgs e)
    {
        SaveCorrections();
        base.OnClosed(e);
    }
}
