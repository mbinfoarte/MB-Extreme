using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MBExtreme.Core.Setup;
using Path = System.IO.Path;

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
        BuildPartsList();
        Pc.Frame += ShowProgress;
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

    /// <summary>A lista das peças: cada uma ganha um visto quando encaixa no gabinete.</summary>
    private void BuildPartsList()
    {
        foreach (string part in PcBuildScene.Parts)
        {
            var mark = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1.5), BorderBrush = PendingBrush };
            mark.Child = new System.Windows.Shapes.Path { Data = CheckShape, Stroke = Brushes.Black, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden };
            var name = new TextBlock { Text = part, FontSize = 14, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("MutedBrush") };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 13) };
            row.Children.Add(mark);
            row.Children.Add(name);
            PartsList.Children.Add(row);
        }
    }

    private static readonly Brush PendingBrush = new SolidColorBrush(Color.FromRgb(75, 75, 83));
    private static readonly Geometry CheckShape = Geometry.Parse("M0,3.5 L3,7 L8.5,0");

    /// <summary>Um quadro da animação: a porcentagem, o texto e os vistos andam junto com o desenho.</summary>
    private void ShowProgress()
    {
        double shown = Pc.Progress.Shown;
        Bar.Value = shown;
        PercentText.Text = $"{Math.Floor(shown)}%";
        if (Pc.Progress.Message.Length > 0 && StatusText.Text != Pc.Progress.Message) StatusText.Text = Pc.Progress.Message;
        for (int i = 0; i < PartsList.Children.Count; i++)
        {
            var row = (StackPanel)PartsList.Children[i];
            var mark = (Border)row.Children[0];
            if (mark.Child.Visibility == Visibility.Visible || !PcBuildScene.IsMounted(i, shown)) continue;
            mark.Child.Visibility = Visibility.Visible;
            mark.Background = mark.BorderBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
            ((TextBlock)row.Children[1]).Foreground = (Brush)FindResource("TextBrush");
        }
    }

    private void ShowPage(UIElement page)
    {
        foreach (UIElement p in new UIElement[] { WelcomePage, OptionsPanel, InstallPage, EndPage })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowInstalling()
    {
        ShowPage(InstallPage);
        CloseButton.Visibility = Visibility.Collapsed;
        Buttons.Visibility = Visibility.Collapsed;
        StatusText.Text = "Preparando";
    }

    private void ShowEnd(string title, string text, string button)
    {
        ShowPage(EndPage);
        EndTitle.Text = title;
        EndText.Text = text;
        PrimaryButton.Content = button;
        OptionsButton.Visibility = Visibility.Collapsed;
        CloseButton.Visibility = Visibility.Visible;
        Buttons.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Fotos de cada momento da janela, para conferir a tela a cada versão (--fotos pasta). Não instala nada.
    /// </summary>
    internal static void SavePhotos(string folder)
    {
        Directory.CreateDirectory(folder);
        var moments = new (string Name, Action<InstallerWindow> Set)[]
        {
            ("1-antes", w => { }),
            ("2-opcoes", w => w.Options_Click(w, new RoutedEventArgs())),
            ("3-instalando", w => { w.ShowInstalling(); w.Pc.Freeze(62, false); }),
            ("4-pronto", w => { w.Pc.Freeze(100, true); w.ShowEnd("Ligou!", DoneText, OpenButton); }),
            ("5-erro", w => { w.EndTitle.FontSize = 27; w.EndTitle.Foreground = (Brush)w.FindResource("BadBrush"); w.Pc.Freeze(40, false); w.ShowEnd(FailTitle, "O disco está cheio.", "Fechar"); }),
        };
        foreach (var (name, set) in moments)
        {
            var window = new InstallerWindow();
            window.Show();
            set(window);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var image = new RenderTargetBitmap((int)window.ActualWidth * 2, (int)window.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
            image.Render(window);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(Path.Combine(folder, $"instalador-{name}.png"))) png.Save(file);
            window.Close();
        }
    }

    private const string DoneText = "O MB Extreme já está no seu PC.";
    private const string OpenButton = "Abrir o MB Extreme";
    private const string FailTitle = "Não deu para instalar";

    private void Window_Drag(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
    }

    private void Options_Click(object sender, RoutedEventArgs e)
    {
        bool open = OptionsPanel.Visibility != Visibility.Visible;
        ShowPage(open ? OptionsPanel : WelcomePage);
        OptionsButton.Content = open ? "Voltar" : "Mudar opções";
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
        Title = WorkingTitle;
        ShowInstalling();

        var options = new InstallOptions(_directory, DesktopBox.IsChecked == true, StartMenuBox.IsChecked == true, WidgetBox.IsChecked == true, TrayBox.IsChecked == true, SupportBox.IsChecked == true);
        var progress = new Progress<(double Percent, string Message)>(p =>
        {
            if (_state == State.Installing) Pc.Progress.Report(p.Percent, p.Message);
        });
        if (_update.Update) Pc.Progress.Speed = 80;   // atualização: a pessoa quer o programa de volta logo

        try
        {
            await Task.Run(() => InstallRunner.Run(options, progress));
            Pc.Progress.Report(100, "Pronto");
            await Pc.FinishAsync();
            _state = State.Done;
            Pc.PowerOn();
            ShowEnd("Ligou!", _update.Update ? "Abrindo o MB Extreme" : DoneText, OpenButton);
        }
        catch (Exception ex)
        {
            _state = State.Failed;
            EndTitle.FontSize = 27;
            EndTitle.Foreground = (Brush)FindResource("BadBrush");
            ShowEnd(FailTitle, ex.Message, "Fechar");
        }

        // na atualização o programa abre sozinho: não precisa de botão (a não ser que dê erro)
        if (_update.Update && _state == State.Done) Buttons.Visibility = Visibility.Collapsed;
        else PrimaryButton.Focus();
    }
}
