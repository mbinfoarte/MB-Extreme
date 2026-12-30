using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using MBExtreme.Core.Setup;

namespace MBExtreme.Installer;

public partial class InstallerWindow : Window
{
    private enum State { Welcome, Installing, Done, Failed }

    private State _state = State.Welcome;
    private string _directory = InstallInfo.DefaultDirectory;

    public InstallerWindow()
    {
        InitializeComponent();
        DirectoryBox.Text = _directory;
        Loaded += (_, _) => Spin();
        // Alt+F4 no meio da cópia deixaria o programa pela metade
        Closing += (_, e) => e.Cancel = _state == State.Installing;

        // atualização pedida pelo próprio programa: instala por cima na mesma pasta, sem perguntar nada
        _update = UpdateArgs.Parse(Environment.GetCommandLineArgs().Skip(1));
        if (_update.Update)
        {
            if (_update.Folder is { } folder) { _directory = folder; DirectoryBox.Text = folder; }
            Title = "Atualizando o MB Extreme";
            Loaded += async (_, _) =>
            {
                await WaitForOldVersionAsync();
                await InstallAsync();
                if (_state == State.Done)
                {
                    Launch();
                    await Task.Delay(1200);
                    Close();
                }
            };
        }
    }

    private UpdateArgs _update = new(false, null);

    /// <summary>Espera a versão antiga fechar (até 20 segundos), senão os arquivos estariam em uso.</summary>
    private static async Task WaitForOldVersionAsync()
    {
        string name = Path.GetFileNameWithoutExtension(InstallInfo.ExecutableName);
        for (int i = 0; i < 40; i++)
        {
            var running = Process.GetProcessesByName(name);
            bool any = running.Length > 0;
            foreach (var p in running) p.Dispose();
            if (!any) return;
            await Task.Delay(500);
        }
    }

    private string WorkingTitle => _update.Update ? "Atualizando o MB Extreme" : "Instalando o MB Extreme";

    /// <summary>Gira a engrenagem (parada quando a pessoa desligou as animações do Windows).</summary>
    private void Spin()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        GearTurn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(7)) { RepeatBehavior = RepeatBehavior.Forever });
        RingTurn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(360, 0, TimeSpan.FromSeconds(4)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void StopSpin()
    {
        GearTurn.BeginAnimation(RotateTransform.AngleProperty, null);
        RingTurn.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    private void Window_Drag(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
    }

    private void Options_Click(object sender, RoutedEventArgs e)
    {
        bool open = OptionsPanel.Visibility != Visibility.Visible;
        OptionsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        OptionsButton.Content = open ? "Esconder opções" : "Mudar opções";
    }

    private void ChangeDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Escolha a pasta onde instalar" };
        if (dialog.ShowDialog(this) != true) return;

        string folder = dialog.FolderName;
        _directory = Path.GetFileName(folder.TrimEnd('\\')).Equals(InstallInfo.FolderName, StringComparison.OrdinalIgnoreCase)
            ? folder
            : Path.Combine(folder, InstallInfo.FolderName);
        DirectoryBox.Text = _directory;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();

    private async void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        switch (_state)
        {
            case State.Welcome:
                await InstallAsync();
                break;
            case State.Done:
                Launch();
                Close();
                break;
            default:
                Close();
                break;
        }
    }

    private void Launch()
    {
        try
        {
            string exe = Path.Combine(_directory, InstallInfo.ExecutableName);
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = _directory });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show("Não foi possível abrir o " + InstallInfo.AppName + ": " + ex.Message, InstallInfo.AppName);
        }
    }

    private async Task InstallAsync()
    {
        string root = Path.GetPathRoot(Path.GetFullPath(_directory)) ?? "";
        if (string.IsNullOrWhiteSpace(_directory) || Path.GetFullPath(_directory).TrimEnd('\\') == root.TrimEnd('\\'))
        {
            MessageBox.Show("Escolha uma pasta, não a raiz do disco.", InstallInfo.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _state = State.Installing;
        Title = TitleText.Text = WorkingTitle;
        WelcomePage.Visibility = Visibility.Collapsed;
        InstallPage.Visibility = Visibility.Visible;
        CloseButton.Visibility = Visibility.Collapsed;
        Buttons.Visibility = Visibility.Collapsed;
        StatusText.Text = "Preparando";

        var options = new InstallOptions(_directory, DesktopBox.IsChecked == true, StartMenuBox.IsChecked == true, WidgetBox.IsChecked == true, TrayBox.IsChecked == true);
        var progress = new Progress<(double Percent, string Message)>(p =>
        {
            if (_state != State.Installing) return;   // aviso atrasado, depois do fim
            Bar.Value = p.Percent;
            PercentText.Text = $"{Math.Round(p.Percent)}%";
            StatusText.Text = p.Message;
        });

        try
        {
            await Task.Run(() => InstallRunner.Run(options, progress));
            _state = State.Done;
            Bar.Value = 100;
            TitleText.Text = "Tudo pronto!";
            StatusText.Text = _update.Update ? "Abrindo o MB Extreme" : "O MB Extreme já está no seu PC.";
            PercentText.Visibility = Visibility.Collapsed;
            PrimaryButton.Content = "Abrir o MB Extreme";
        }
        catch (Exception ex)
        {
            _state = State.Failed;
            TitleText.Text = "Não deu para instalar";
            StatusText.Text = ex.Message;
            StatusText.Foreground = (Brush)FindResource("BadBrush");
            PercentText.Visibility = Visibility.Collapsed;
            PrimaryButton.Content = "Fechar";
        }

        StopSpin();
        CloseButton.Visibility = Visibility.Visible;
        OptionsButton.Visibility = Visibility.Collapsed;
        // na atualização o programa abre sozinho: não precisa de botão (a não ser que dê erro)
        if (_update.Update && _state == State.Done) return;
        Buttons.Visibility = Visibility.Visible;
        PrimaryButton.Focus();
    }
}
