using System.IO;
using System.Windows;
using System.Windows.Controls;
using MessageBox = System.Windows.MessageBox;

namespace Steam2Launcher;

public partial class AddModDialog : Window
{
    public WorkshopEntry? CreatedEntry { get; private set; }
    public string LocalArchivePath { get; private set; } = "";

    public AddModDialog()
    {
        InitializeComponent();
        MouseLeftButtonDown += (s, e) =>
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
        };
        Loaded += (s, e) => TxtName.Focus();
    }

    private void BtnPickFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new System.Windows.Forms.OpenFileDialog
        {
            Title = "Выберите архив мода (.zip, .rar, .7z)",
            Filter = "Архивы (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|Все файлы (*.*)|*.*"
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            LocalArchivePath = dlg.FileName;
            TxtUrl.Text = dlg.FileName;
            if (string.IsNullOrWhiteSpace(TxtName.Text))
                TxtName.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtName.Text.Trim();
        var url = TxtUrl.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
        {
            MessageBox.Show("Укажите название и ссылку (или локальный архив).", "Мастерская",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var catItem = CmbCategory.SelectedItem as ComboBoxItem;
        var gameItem = CmbGame.SelectedItem as ComboBoxItem;
        var cat = catItem?.Tag?.ToString() ?? "Mod";
        var targetGame = gameItem?.Content?.ToString() ?? "Universal";

        var isLocalFile = File.Exists(url);
        if (isLocalFile) LocalArchivePath = url;

        CreatedEntry = new WorkshopEntry
        {
            Id = "custom_" + DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Name = name,
            Description = TxtDesc.Text.Trim(),
            Author = string.IsNullOrWhiteSpace(TxtAuthor.Text) ? "Community" : TxtAuthor.Text.Trim(),
            Version = string.IsNullOrWhiteSpace(TxtVersion.Text) ? "1.0" : TxtVersion.Text.Trim(),
            Category = cat,
            TargetGame = targetGame,
            Url = isLocalFile ? "" : url,
            IsStandalone = ChkStandalone.IsChecked == true,
            IsMultiplayer = cat == "Multiplayer"
        };

        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
