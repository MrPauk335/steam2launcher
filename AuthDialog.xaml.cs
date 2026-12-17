using System.Windows;

namespace Steam2Launcher;

public partial class AuthDialog : Window
{
    public string User => TxtUser.Text.Trim();
    public string Pass => TxtPass.Password;

    public AuthDialog(string host)
    {
        InitializeComponent();
        TxtHost.Text = "Сервер " + host + " требует логин и пароль (HTTP Basic Auth)";
        MouseLeftButtonDown += (s, e) =>
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
        };
        Loaded += (s, e) => { if (string.IsNullOrEmpty(TxtUser.Text)) TxtUser.Focus(); else TxtPass.Focus(); };
    }

    public void SetUser(string user) => TxtUser.Text = user;

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtUser.Text))
        {
            System.Windows.MessageBox.Show("Введите логин.", "Авторизация",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
