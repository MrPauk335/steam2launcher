using System.IO;
using System.Windows;
using System.Windows.Media;
using MessageBox = System.Windows.MessageBox;

namespace Steam2Launcher;

public partial class EditDialog : Window
{
    private bool _loading = true;

    public string GameName => TxtName.Text.Trim();
    public string GameUrl => TxtUrl.Text.Trim();
    public string GameInstallDir => TxtDir.Text.Trim();
    public string GameExePath => TxtExe.Text.Trim();
    public bool ExeChosen { get; private set; }

    public EditDialog(string name, string url) : this(name, url, "", "") { }

    public EditDialog(string name, string url, string installDir, string exePath)
    {
        InitializeComponent();
        TxtName.Text = name ?? "";
        TxtUrl.Text = url ?? "";
        TxtDir.Text = installDir ?? "";
        TxtExe.Text = exePath ?? "";
        _loading = false;

        MouseLeftButtonDown += (s, e) =>
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
        };
        Loaded += (s, e) => TxtName.Focus();
    }

    private void TxtExe_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!_loading) ExeChosen = true;
    }

    private void BtnPickExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new System.Windows.Forms.OpenFileDialog
        {
            Title = "Выберите исполняемый файл (.exe, .bat, .cmd)",
            Filter = "Исполняемые файлы (*.exe;*.bat;*.cmd;*.reg)|*.exe;*.bat;*.cmd;*.reg|Все файлы (*.*)|*.*"
        };
        if (!string.IsNullOrWhiteSpace(TxtDir.Text) && Directory.Exists(TxtDir.Text))
            dlg.InitialDirectory = TxtDir.Text;
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            TxtExe.Text = dlg.FileName;
            ExeChosen = true;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text) || string.IsNullOrWhiteSpace(TxtUrl.Text))
        {
            MessageBox.Show("Название и ссылка обязательны.", "Свойства сборки",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
