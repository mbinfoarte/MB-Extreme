using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Licensing;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Conta e licença, no formato do esboço aprovado: perfil no topo (foto com botão de câmera, nome, selo do plano e os botões principais),
/// cartão "Seu plano" (situação, grátis × Pro ou o tempo restante do Pro), cartão "Este computador" (nome, situação, versão, última verificação)
/// e as opções do servidor de licenças recolhidas em "Opções avançadas" (só para testes).
/// </summary>
public sealed class LicensePage : ToolPageBase
{
    private readonly LicenseManager _license = AppServices.License;
    private readonly ContentControl _profile = new();
    private readonly ContentControl _plan = new();
    private readonly ContentControl _computer = new();
    private readonly TextBlock _code = new() { FontFamily = new FontFamily("Consolas"), FontSize = 34, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _codeCard;
    private readonly TextBox _url = new() { MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 8) };
    private readonly TextBox _key = new() { MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 8) };
    private CancellationTokenSource? _loginCts;
    private readonly TextBox _licenseKey = new() { FontFamily = new FontFamily("Consolas"), FontSize = 16, MaxLength = 32, Padding = new Thickness(10, 7, 10, 7), CharacterCasing = CharacterCasing.Upper, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _keyResult = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private Border? _keyCard;
    private readonly Border _keyBanner = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock _keyBannerText = new();

    public LicensePage() : base("Conta e licença", "Seu perfil, o plano deste computador e onde gerenciar a assinatura.")
    {
        Body.Children.Add(_profile);

        var codePanel = new StackPanel();
        codePanel.Children.Add(new TextBlock { Text = "Confirme este código no navegador", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brush("MutedBrush") });
        codePanel.Children.Add(_code);
        _codeCard = CardOf(codePanel);
        _codeCard.Visibility = Visibility.Collapsed;
        Body.Children.Add(_codeCard);

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 });
        _plan.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(_plan);
        Grid.SetColumn(_computer, 1);
        grid.Children.Add(_computer);
        Body.Children.Add(grid);
        if (_license.Config.Configured) Body.Children.Add(_keyCard = BuildKeyCard());
        Body.Children.Add(_extras);
        if (_license.Config.Configured)
        {
            Body.Children.Add(new MBExtreme.UI.Controls.BackupCard());
            Body.Children.Add(new MBExtreme.UI.Controls.InviteCard());
        }

        // Endereço do servidor e chave pública já vêm no programa; o painel de testes só aparece com MBX_LICENSE_DEV=1.
        if (Environment.GetEnvironmentVariable("MBX_LICENSE_DEV") == "1") Body.Children.Add(BuildAdvanced());

        Loaded += (_, _) =>
        {
            _license.Changed += OnChanged;
            Render();
            _ = LoadOverviewAsync();
            if (LoginOnOpen && !SignedIn && _license.Config.Configured && _loginCts is null) { LoginOnOpen = false; _ = LoginAsync(); }
        };
        Unloaded += (_, _) => _license.Changed -= OnChanged;
        Render();
    }

    /// <summary>Abrir esta tela já começando o login (botões "Ativar teste grátis" do menu, do Painel e das telas bloqueadas).</summary>
    public static bool LoginOnOpen { get; set; }

    /// <summary>Vai para Conta e licença e já abre o navegador para entrar (sem conta) ou mostra os planos (com conta).</summary>
    public static void StartTrialOrPlans()
    {
        var license = AppServices.License;
        if (license.Status.Payload is null && license.Config.Configured) LoginOnOpen = true;
        else if (license.Status.Payload is not null)
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MBExtreme.Core.AppInfo.SiteUrl + "/precos?produto=mb-extreme") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { }
        MainWindow.Current?.Go("license");
    }

    private void OnChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(Render));

    private bool SignedIn => _license.Status.Payload is not null && _license.Status.State != LicenseState.Invalid;

    private void Render()
    {
        AccountPhoto.Sync(_license.Status.Payload?.Picture, () => { Render(); MainWindow.Current?.UpdateFooter(); });
        _profile.Content = BuildProfile();
        _plan.Content = BuildPlan();
        _computer.Content = BuildComputer();
        _extras.Content = BuildExtras();
        // a chave vale com ou sem conta: sem conta, ativa só este PC (o teste que o técnico deixa no PC do cliente)
        if (_keyCard is not null) _keyCard.Visibility = Visibility.Visible;
        _keyBanner.Visibility = _license.IsKeyLicense ? Visibility.Visible : Visibility.Collapsed;
        _keyBannerText.Text = _license.Summary + ". Para continuar depois do teste, entre com a sua conta: os dias que faltam continuam valendo.";
    }

    // ---------------------------------------------------------------- chave de licença

    /// <summary>"Tenho uma chave de licença": a chave comprada ou recebida (MBXT-XXXX-XXXX-XXXX-XXXX) entra na conta e vale na hora.</summary>
    private Border BuildKeyCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(Label("TENHO UMA CHAVE DE LICENÇA"));
        panel.Children.Add(Muted("Recebeu uma chave do técnico, da loja ou do suporte? Digite aqui. Sem conta, ela ativa só este PC (ex.: teste de 7 dias). Com conta, ela fica na sua conta.", 12.5));
        // PC ativado só com a chave: o aviso do teste e o convite para entrar com a conta
        var bannerStack = new StackPanel();
        _keyBannerText.FontSize = 13;
        _keyBannerText.FontWeight = FontWeights.SemiBold;
        _keyBannerText.TextWrapping = TextWrapping.Wrap;
        bannerStack.Children.Add(_keyBannerText);
        var signIn = ActionButton("Entrar com a minha conta", () => { if (MBExtreme.UI.Login.LoginWindow.Prompt(Window.GetWindow(this))) { Render(); MainWindow.Current?.UpdateFooter(); } }, true);
        signIn.Margin = new Thickness(0, 8, 0, 0);
        signIn.HorizontalAlignment = HorizontalAlignment.Left;
        bannerStack.Children.Add(signIn);
        _keyBanner.Child = bannerStack;
        _keyBanner.Padding = new Thickness(14, 10, 14, 10);
        _keyBanner.Margin = new Thickness(0, 10, 0, 0);
        _keyBanner.CornerRadius = new CornerRadius(10);
        _keyBanner.BorderThickness = new Thickness(1);
        _keyBanner.BorderBrush = Brush("AccentBrush");
        panel.Children.Add(_keyBanner);

        var row = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 420 });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        System.Windows.Automation.AutomationProperties.SetName(_licenseKey, "Chave de licença");
        _licenseKey.ToolTip = "Formato: MBXT-XXXX-XXXX-XXXX-XXXX";
        row.Children.Add(_licenseKey);
        var activate = ActionButton("Ativar chave", async () => await ClaimKeyAsync(), true);
        activate.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(activate, 1);
        row.Children.Add(activate);
        _licenseKey.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await ClaimKeyAsync(); } };
        _licenseKey.TextChanged += (_, _) => _keyResult.Visibility = Visibility.Collapsed;
        panel.Children.Add(row);
        panel.Children.Add(new TextBlock { Text = "Formato: MBXT-XXXX-XXXX-XXXX-XXXX · pode colar com ou sem os traços", FontSize = 11.5, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 6, 0, 0) });
        panel.Children.Add(_keyResult);

        var card = CardOf(panel);
        card.Margin = new Thickness(0, 10, 0, 0);
        card.Padding = new Thickness(24, 18, 24, 18);
        return card;
    }

    private bool _claiming;
    private async Task ClaimKeyAsync()
    {
        if (_claiming) return;
        string key = _licenseKey.Text.Trim();
        if (key.Length == 0) { ShowKeyResult("Digite ou cole a chave.", false); _licenseKey.Focus(); return; }
        _claiming = true;
        _licenseKey.IsEnabled = false;
        ShowKeyResult("Conferindo a chave...", null);
        try
        {
            var (ok, message) = await _license.ClaimKeyAsync(key);
            ShowKeyResult(message, ok);
            if (ok)
            {
                _licenseKey.Text = "";
                ShowKeyResult(message, true); // limpar o campo esconde o aviso (TextChanged)
                MainWindow.Current?.UpdateFooter();
                _ = LoadOverviewAsync();
            }
        }
        finally
        {
            _claiming = false;
            _licenseKey.IsEnabled = true;
        }
    }

    private void ShowKeyResult(string text, bool? ok)
    {
        _keyResult.Text = (ok == true ? "✓ " : ok == false ? "✕ " : "") + text;
        _keyResult.Foreground = Brush(ok == true ? "OkBrush" : ok == false ? "BadBrush" : "MutedBrush");
        _keyResult.Visibility = Visibility.Visible;
    }

    // ---------------------------------------------------------------- perfil

    private UIElement BuildProfile()
    {
        var status = _license.Status;
        var config = _license.Config;
        var info = LicenseProfile.Describe(status, config, DateTimeOffset.UtcNow, Environment.UserName);

        var row = new DockPanel { LastChildFill = true };

        // foto com o botão de câmera (trocar) e um menu para remover
        var photoHost = new Grid { Width = 84, Height = 84, Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Center };
        var ring = new System.Windows.Shapes.Ellipse { Stroke = Brush("AccentBrush"), StrokeThickness = 2 };
        if (AccountPhoto.Current() is { } photo) ring.Fill = new ImageBrush(photo) { Stretch = Stretch.UniformToFill };
        else ring.Fill = Brush("SurfaceBrush");
        photoHost.Children.Add(ring);
        if (ring.Fill is not ImageBrush)
            photoHost.Children.Add(new TextBlock { Text = info.Initials, FontSize = 28, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        var camera = new Button
        {
            Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = System.Windows.Input.Cursors.Hand,
            Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(0), ToolTip = "Trocar a foto (clique com o botão direito para remover)",
            Content = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13 },
        };
        camera.Template = RoundTemplate();
        System.Windows.Automation.AutomationProperties.SetName(camera, "Trocar foto do perfil");
        camera.Click += (_, _) => ChoosePhoto();
        var menu = new ContextMenu();
        var remove = new MenuItem { Header = "Remover foto" };
        remove.Click += (_, _) => { ProfileStore.Remove(); MainWindow.Current?.UpdateFooter(); Render(); };
        remove.ToolTip = "Remove a foto escolhida no programa (a da conta do site continua).";
        menu.Items.Add(remove);
        camera.ContextMenu = menu;
        photoHost.Children.Add(camera);
        DockPanel.SetDock(photoHost, Dock.Left);
        row.Children.Add(photoHost);

        // botões à direita
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        if (SignedIn)
        {
            actions.Children.Add(ActionButton("Minha conta no site", OpenAccount, false));
            actions.Children.Add(ActionButton("Sair", async () => await SignOutAsync(), false));
        }
        else
        {
            if (config.Configured) actions.Children.Add(ActionButton("Criar conta grátis", () => OpenSite("/cadastro"), false));
            var login = ActionButton("Entrar e ativar teste grátis", async () => await LoginAsync(), true);
            login.IsEnabled = config.Configured && _loginCts is null;
            if (!config.Configured) login.ToolTip = "Disponível quando o licenciamento for ligado (no beta tudo já está liberado).";
            actions.Children.Add(login);
        }
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);

        // nome, selo e linha de baixo
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
        nameRow.Children.Add(new TextBlock { Text = info.Name, FontSize = 20, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        bool pro = LicenseExpiry.IsPro(status);
        nameRow.Children.Add(Pill(pro ? FeaturePolicy.Title(status.Plan).ToUpperInvariant() : config.Configured ? "GRÁTIS" : "BETA ABERTO", pro));
        text.Children.Add(nameRow);
        string under = SignedIn
            ? InviteClient.MaskEmail(status.Payload!.Email) + (_overview?.MemberSinceMs is { } since ? $" · cliente desde {DateTimeOffset.FromUnixTimeMilliseconds(since).LocalDateTime:MM/yyyy}" : "")
              + (_overview?.Provider == "google" ? " · entrou com o Google" : " · conta conectada")
            : "Conta não conectada · foto e nome só neste PC";
        if (SignedIn && _overview?.EmailVerified == true) nameRow.Children.Add(Pill("✓ e-mail confirmado", false));
        text.Children.Add(new TextBlock { Text = under, FontSize = 13, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        row.Children.Add(text);

        var card = CardOf(row);
        card.Padding = new Thickness(24, 20, 24, 20);
        card.Margin = new Thickness(0, 0, 0, 14);
        return card;
    }

    private Border Pill(string text, bool filled) => new()
    {
        Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(9, 3, 9, 3), CornerRadius = new CornerRadius(999), VerticalAlignment = VerticalAlignment.Center,
        Background = filled ? Brush("AccentBrush") : new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xC4, 0x00)),
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = filled ? Brushes.Black : Brush("AccentBrush") },
    };

    private Button ActionButton(string text, Action click, bool primary)
    {
        var b = new Button { Content = text, Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"), Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(18, 10, 18, 10), MinHeight = 44 };
        b.Click += (_, _) => click();
        return b;
    }

    private static ControlTemplate RoundTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(0x15, 0x17, 0x1B)));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    private void ChoosePhoto()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp", Title = "Escolha sua foto" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            ProfileStore.Save(dialog.FileName);
            MainWindow.Current?.UpdateFooter();
            SetStatus("Foto atualizada.", "OkBrush");
            Render();
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            SetStatus("Não foi possível usar esta imagem: " + ex.Message, "BadBrush");
        }
    }

    // ---------------------------------------------------------------- seu plano

    private UIElement BuildPlan()
    {
        var status = _license.Status;
        var config = _license.Config;
        var panel = new StackPanel();
        var head = new DockPanel();
        bool pro = LicenseExpiry.IsPro(status);
        bool trial = status.Payload?.Status == "trialing";
        var link = pro && !trial ? ActionButton(status.NoEndDate ? "Minha conta no site" : "Gerenciar assinatura", OpenAccount, false) : ActionButton(trial ? "Assinar um plano" : "Ver planos e preços", () => OpenSite("/precos?produto=mb-extreme"), false);
        link.Margin = new Thickness(12, 0, 0, 0);
        link.VerticalAlignment = VerticalAlignment.Top;
        link.IsEnabled = config.Configured;
        DockPanel.SetDock(link, Dock.Right);
        head.Children.Add(link);

        (string title, string detail, string brush) = (status.State, config.Configured) switch
        {
            (LicenseState.Valid, _) when pro && trial => ($"Teste grátis · Plano {FeaturePolicy.Title(status.Plan)}", status.Payload!.PeriodEnd is { } tEnd ? $"Termina em {tEnd.LocalDateTime:dd/MM/yyyy HH:mm}. Depois, assine um plano para continuar com os recursos pagos." : "Teste grátis ativo.", "TextBrush"),
            (LicenseState.Valid, _) when pro => ($"Plano {FeaturePolicy.Title(status.Plan)}", status.Payload!.PeriodEnd is { } end ? $"Renova em {end.LocalDateTime:dd/MM/yyyy}. Sem internet, a licença continua valendo até {status.Payload.ExpiresAt.LocalDateTime:dd/MM/yyyy}." : "Sem vencimento. A licença se renova sozinha quando há internet.", "TextBrush"),
            (LicenseState.Valid, _) => ("Grátis", "Os recursos gratuitos estão liberados. Os planos Essencial, Gamer, Creator e Técnico liberam o resto.", "TextBrush"),
            (LicenseState.Expired, _) => ("Licença vencida", status.Message, "WarnBrush"),
            (LicenseState.ClockTampered, _) => ("Relógio incorreto", status.Message, "WarnBrush"),
            (LicenseState.WrongDevice, _) => ("Licença de outro computador", status.Message, "BadBrush"),
            (LicenseState.Invalid, _) => ("Licença inválida", status.Message, "BadBrush"),
            (_, false) => ("Beta aberto · tudo liberado", "Durante o beta todos os recursos funcionam sem licença. Quando o beta acabar, os recursos Pro pedem o plano.", "TextBrush"),
            _ => ("Grátis · teste de 3 dias disponível",
                  "Crie sua conta grátis em mbinfoarte.com.br e clique em \"Entrar e ativar teste grátis\": o plano Gamer fica liberado por 3 dias neste PC, sem cartão.",
                  "AccentBrush"),
        };
        var titles = new StackPanel();
        titles.Children.Add(Label("SEU PLANO"));
        titles.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 0), Foreground = Brush(brush) });
        titles.Children.Add(new TextBlock { Text = detail, FontSize = 13, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        head.Children.Add(titles);
        panel.Children.Add(head);
        if (_license.LastNotice is { Length: > 0 } notice) panel.Children.Add(Muted(notice, 12));
        if (SignedIn && _overview is { } ov)
        {
            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 14, 0, 0) };
            var sub = ov.Subscription;
            string charge = sub?.NextChargeMs is { } next
                ? $"{DateTimeOffset.FromUnixTimeMilliseconds(next).LocalDateTime:dd/MM}" + (sub.AmountBrl is { } brl ? $" · R$ {brl:0.00}" : "")
                : "—";
            tiles.Children.Add(Tile(sub?.CancelAtPeriodEnd == true ? "Termina em" : "Próxima cobrança", charge, sub is null ? "sem assinatura ativa" : sub.CancelAtPeriodEnd ? "cancelada, não renova" : sub.Interval == "year" ? "plano anual" : "plano mensal"));
            int used = ov.Devices.Count;
            var pcs = Tile("Computadores", $"{used} de {Math.Max(1, ov.MaxDevices)}", "");
            if (pcs.Child is StackPanel st)
                st.Children.Add(new ProgressBar { Maximum = Math.Max(1, ov.MaxDevices), Value = used, Height = 6, Margin = new Thickness(0, 6, 0, 0), Style = (Style)FindResource("GradientProgress") });
            tiles.Children.Add(pcs);
            tiles.Children.Add(Tile("Dias ganhos indicando", $"+{ov.DaysEarned} dias", "indique um amigo abaixo", "AccentBrush"));
            panel.Children.Add(tiles);
        }

        if (pro && status.DaysLeft(DateTimeOffset.UtcNow) is int days)
        {
            var bar = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            var labels = new DockPanel();
            var right = new TextBlock { Text = days == 1 ? "1 dia restante" : $"{days} dias restantes", FontSize = 12, Foreground = Brush("MutedBrush") };
            DockPanel.SetDock(right, Dock.Right);
            labels.Children.Add(right);
            labels.Children.Add(new TextBlock { Text = "Tempo de plano", FontSize = 12, Foreground = Brush("MutedBrush") });
            bar.Children.Add(labels);
            int max = trial ? MBExtreme.Core.AppInfo.TrialDays : days > 31 ? 365 : 31;
            var progress = new ProgressBar { Maximum = max, Value = Math.Clamp(days, 0, max), Height = 8, Margin = new Thickness(0, 8, 0, 0) };
            progress.Style = (Style)FindResource("GradientProgress");
            bar.Children.Add(progress);
            panel.Children.Add(bar);
        }

        // grátis × Pro (ou o que o Pro inclui)
        var columns = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        if (!pro)
        {
            columns.Children.Add(FeatureBox("Grátis para sempre", new[] { "Análise e verificação do PC", "Drivers: procurar e instalar", "Limpeza básica", "Programas: instalar, atualizar e remover", "Suporte e acesso remoto" }, false));
        }
        var proBox = FeatureBox(pro ? $"Incluído no plano {FeaturePolicy.Title(status.Plan)}" : "Planos pagos", PlanFeatures(pro ? status.Plan : null), true);
        if (pro) Grid.SetColumnSpan(proBox, 2); else Grid.SetColumn(proBox, 1);
        columns.Children.Add(proBox);
        panel.Children.Add(columns);

        var card = CardOf(panel);
        card.Padding = new Thickness(24, 20, 24, 20);
        return card;
    }

    /// <summary>O que cada plano libera (cada um inclui o anterior).</summary>
    private static IEnumerable<string> PlanFeatures(string? plan)
    {
        int rank = FeaturePolicy.Rank(plan);
        if (rank == 0)
        {
            var now = DateTimeOffset.Now;
            yield return $"Essencial ({PlanPrices.MonthlyText(FeaturePolicy.Essencial, now)}): otimização completa, BIOS e limpeza avançada";
            yield return $"Gamer ({PlanPrices.MonthlyText(FeaturePolicy.Gamer, now)}): jogos, Modo Jogo 2.0, DLSS/FSR e benchmark 3D";
            yield return $"Creator ({PlanPrices.MonthlyText(FeaturePolicy.Creator, now)}): estúdio de live e gravação";
            yield return $"Técnico ({PlanPrices.MonthlyText(FeaturePolicy.Tecnico, now)}): atendimento em clientes, pós-formatação, backup, criar ISO e reinstalar sem pendrive";
            yield break;
        }
        yield return "Otimização completa, BIOS, limpeza avançada e rede";
        if (rank >= 2) yield return "Jogos: Modo Jogo 2.0, biblioteca com DLSS/FSR, benchmark 3D e FPS";
        if (rank >= 3) yield return "Estúdio: live, gravação e cortes verticais";
        if (rank >= 4) yield return "Técnico: pós-formatação, backup para formatar, criar ISO e reinstalar sem pendrive";
        yield return "Atualizações automáticas";
    }

    private Border FeatureBox(string title, IEnumerable<string> items, bool highlight)
    {
        var p = new StackPanel();
        p.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = highlight ? Brush("AccentBrush") : Brush("TextBrush"), Margin = new Thickness(0, 0, 0, 8) });
        foreach (string item in items)
            p.Children.Add(new TextBlock { Text = "✓  " + item, FontSize = 13, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap });
        return new Border
        {
            Child = p, Padding = new Thickness(16, 14, 16, 14), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, highlight ? 0 : 6, 0),
            Background = highlight ? new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xC4, 0x00)) : Brush("BgBrush"),
            BorderBrush = highlight ? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xC4, 0x00)) : Brush("BorderBrush"), BorderThickness = new Thickness(1),
        };
    }

    private Border Tile(string label, string value, string sub, string brush = "TextBrush")
    {
        var st = new StackPanel();
        st.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Brush("MutedBrush") });
        st.Children.Add(new TextBlock { Text = value, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brush(brush), Margin = new Thickness(0, 2, 0, 0) });
        if (sub.Length > 0) st.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap });
        return new Border { Background = Brush("Surface2Brush"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 8, 0), Child = st };
    }

    // ---------------------------------------------------------------- o que o MB já fez e seus computadores

    private AccountOverview? _overview;
    private readonly ContentControl _extras = new();

    private async Task LoadOverviewAsync()
    {
        if (!SignedIn || !MBExtreme.UI.Controls.InviteApi.Ready) return;
        try
        {
            _overview = await MBExtreme.UI.Controls.InviteApi.Client.OverviewAsync(MBExtreme.UI.Controls.InviteApi.License, MBExtreme.UI.Controls.InviteApi.Device);
            Render();
        }
        catch (LicenseNetworkException) { }
    }

    private UIElement BuildExtras()
    {
        var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

        // o que o MB já fez neste PC (contado aqui mesmo)
        var done = new StackPanel();
        done.Children.Add(new TextBlock { Text = "O que o MB já fez neste PC", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
        var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        long freed = AppServices.Settings.CleanupFreedTotalBytes;
        tiles.Children.Add(Tile("liberados na limpeza", freed > 0 ? $"{freed / 1_073_741_824.0:0.0} GB" : "—", "", "OkBrush"));
        var gains = AppServices.Perf.All().Values.Select(MBExtreme.Core.Games.PerfCompare.Build).Where(c => c.Before is not null && c.After is not null).Select(c => c.AvgChangePercent).ToList();
        tiles.Children.Add(Tile("FPS médio nos jogos medidos", gains.Count > 0 ? $"{gains.Average():+0;-0;0}%" : "—", gains.Count > 0 ? $"{gains.Count} jogo(s) com antes e depois" : "meça antes e depois de otimizar", gains.Count > 0 && gains.Average() > 0 ? "OkBrush" : "TextBrush"));
        var t3 = Tile("ajustes ativos", AppServices.Tweaks.Count(t => t.HasBackup).ToString(), "todos com Desfazer");
        t3.Margin = new Thickness(0, 8, 8, 0);
        tiles.Children.Add(t3);
        var t4 = Tile("jogos na biblioteca com perfil", AppServices.GameLibrary.Count(s => s.AutoProfile || s.OptimizedAt is not null).ToString(), "ligam sozinhos ao abrir");
        t4.Margin = new Thickness(0, 8, 8, 0);
        tiles.Children.Add(t4);
        done.Children.Add(tiles);
        var dc = CardOf(done);
        dc.Padding = new Thickness(20, 16, 20, 16);
        grid.Children.Add(dc);

        // seus computadores (da conta, pelo servidor)
        var pcs = new StackPanel();
        pcs.Children.Add(new TextBlock { Text = "Seus computadores" + (_overview is { } o ? $"  ·  {o.Devices.Count} de {Math.Max(1, o.MaxDevices)}" : ""), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
        if (_overview is null) pcs.Children.Add(Muted(SignedIn ? "Carregando..." : "Entre com a sua conta para ver os computadores dela.", 12));
        else foreach (var d in _overview.Devices)
        {
            var row = new DockPanel();
            if (!d.ThisPc)
            {
                var rm = ActionButton("Remover", async () => await RemoveDeviceAsync(d), false);
                rm.MinHeight = 30;
                rm.Padding = new Thickness(12, 4, 12, 4);
                DockPanel.SetDock(rm, Dock.Right);
                row.Children.Add(rm);
            }
            string seen = d.ThisPc ? "● agora" : d.LastSeenMs is { } ls ? "visto " + Ago(DateTimeOffset.FromUnixTimeMilliseconds(ls).UtcDateTime) : "";
            var when = new TextBlock { Text = seen, FontSize = 11.5, Foreground = Brush(d.ThisPc ? "OkBrush" : "MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) };
            DockPanel.SetDock(when, Dock.Right);
            row.Children.Add(when);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = d.Name + (d.ThisPc ? "  (este PC)" : ""), FontSize = 13, FontWeight = FontWeights.SemiBold });
            if (d.Spec.Length > 0) text.Children.Add(new TextBlock { Text = d.Spec, FontSize = 11, Foreground = Brush("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(text);
            pcs.Children.Add(new Border { Background = Brush("Surface2Brush"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 0, 0, 6), Child = row });
        }
        var pc = CardOf(pcs);
        pc.Padding = new Thickness(20, 16, 20, 16);
        Grid.SetColumn(pc, 2);
        grid.Children.Add(pc);
        return grid;
    }

    private async Task RemoveDeviceAsync(AccountDevice d)
    {
        if (MessageBox.Show($"Tirar \"{d.Name}\" da sua conta?\n\nNaquele PC o programa volta ao modo grátis na próxima verificação. Limite: 3 trocas por mês.", "Seus computadores",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            await MBExtreme.UI.Controls.InviteApi.Client.RemoveDeviceAsync(MBExtreme.UI.Controls.InviteApi.License, MBExtreme.UI.Controls.InviteApi.Device, d.Id);
            SetStatus($"{d.Name} saiu da conta.", "OkBrush");
            await LoadOverviewAsync();
        }
        catch (LicenseNetworkException ex) { SetStatus(ex.Message, "WarnBrush"); }
    }

    private TextBlock Label(string text) => new() { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Brush("MutedBrush") };

    // ---------------------------------------------------------------- este computador

    private UIElement BuildComputer()
    {
        var status = _license.Status;
        var config = _license.Config;
        var panel = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Label("ESTE COMPUTADOR"));
        string situation = status.State switch
        {
            LicenseState.Valid => "Ativado",
            LicenseState.Expired => "Vencido",
            LicenseState.WrongDevice => "Licença de outro PC",
            LicenseState.Invalid => "Licença inválida",
            LicenseState.ClockTampered => "Corrija a data e a hora",
            _ => config.Configured ? "Não ativado" : "Liberado (beta)",
        };
        string situationBrush = status.State == LicenseState.Valid || !config.Configured ? "OkBrush" : status.State is LicenseState.Expired or LicenseState.ClockTampered ? "WarnBrush" : config.Configured && status.Payload is null ? "MutedBrush" : "BadBrush";
        var device = _license.Device;
        top.Children.Add(Fact("Nome", Environment.MachineName));
        top.Children.Add(Fact("Situação", situation, situationBrush));
        if (device.Os.Length > 0) top.Children.Add(Fact("Windows", device.Os));
        if (device.Cpu.Length > 0) top.Children.Add(Fact("Processador", device.Cpu));
        if (device.Gpu.Length > 0) top.Children.Add(Fact("Placa de vídeo", device.Gpu));
        if (device.RamGb > 0) top.Children.Add(Fact("Memória", $"{device.RamGb} GB"));
        top.Children.Add(Fact("ID do PC na conta", DeviceFacts.ShortId(_license.DeviceId)));
        if (status.Payload is { } payload) top.Children.Add(Fact("PCs na conta", $"até {payload.MaxDevices}"));
        top.Children.Add(Fact("Versão", $"{MBExtreme.Core.AppInfo.Version} · compilação {MBExtreme.Core.Update.AppUpdates.CurrentBuild()}"));
        long ticks = AppServices.Settings.LicenseLastSeenUtcTicks;
        top.Children.Add(Fact("Última verificação", ticks > 0 ? Ago(new DateTime(ticks, DateTimeKind.Utc)) : "—"));
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);

        var buttons = new Grid { Margin = new Thickness(0, 16, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        var refresh = ActionButton("Atualizar", async () => await RefreshAsync(), false);
        refresh.Margin = new Thickness(0, 0, 4, 0);
        refresh.IsEnabled = config.Configured && SignedIn;
        var remove = ActionButton("Remover deste PC", async () => await SignOutAsync(), false);
        remove.Margin = new Thickness(4, 0, 0, 0);
        refresh.Padding = remove.Padding = new Thickness(12, 10, 12, 10);
        remove.Foreground = Brush("BadBrush");
        remove.IsEnabled = SignedIn;
        Grid.SetColumn(remove, 1);
        buttons.Children.Add(refresh);
        buttons.Children.Add(remove);
        panel.Children.Add(buttons);

        var card = CardOf(panel);
        card.Padding = new Thickness(22, 20, 22, 20);
        card.VerticalAlignment = VerticalAlignment.Stretch;
        return card;
    }


    private DockPanel Fact(string label, string value, string brush = "TextBrush")
    {
        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var v = new TextBlock { Text = value, FontSize = 13, Foreground = Brush(brush), TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Right, Margin = new Thickness(12, 0, 0, 0), ToolTip = value };
        // o nome do campo aparece inteiro; quem encurta (com o texto completo na dica) é o valor
        var name = new TextBlock { Text = label, FontSize = 13, Foreground = Brush("MutedBrush") };
        DockPanel.SetDock(name, Dock.Left);
        row.Children.Add(name);
        row.Children.Add(v);
        return row;
    }

    private static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span < TimeSpan.FromMinutes(1)) return "agora";
        if (span < TimeSpan.FromHours(1)) return $"há {(int)span.TotalMinutes} min";
        if (span < TimeSpan.FromDays(1)) return $"há {(int)span.TotalHours} h";
        return utc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    }

    // ---------------------------------------------------------------- avançado (recolhido)

    private UIElement BuildAdvanced()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(Muted("Para testes locais: informe o endereço do servidor e a chave pública (veja docs/LICENCIAMENTO.md). Na versão de venda estes valores já vêm no programa.", 12));
        _url.Text = AppServices.Settings.LicenseServerUrl;
        _key.Text = AppServices.Settings.LicensePublicKey;
        panel.Children.Add(Muted("Endereço do servidor (ex.: http://localhost:5100):", 12));
        panel.Children.Add(_url);
        panel.Children.Add(Muted("Chave pública:", 12));
        panel.Children.Add(_key);
        var enforce = Check("Exigir licença para os recursos do plano Pro", "Desligado, nada é bloqueado.");
        enforce.IsChecked = AppServices.Settings.LicenseEnforce;
        panel.Children.Add(enforce);
        var save = SmallButton("Salvar configuração", (_, _) =>
        {
            AppServices.Settings.LicenseServerUrl = _url.Text.Trim();
            AppServices.Settings.LicensePublicKey = _key.Text.Trim();
            AppServices.Settings.LicenseEnforce = enforce.IsChecked == true;
            AppServices.Settings.Save();
            _license.Start();
            SetStatus("Configuração salva.", "OkBrush");
            Render();
        });
        save.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(save);
        var expander = new Expander { Header = "Opções avançadas (servidor de licenças, só para testes)", Content = panel, Foreground = Brush("TextBrush"), IsExpanded = false };
        var card = CardOf(expander);
        card.Margin = new Thickness(0, 14, 0, 0);
        return card;
    }

    // ---------------------------------------------------------------- ações

    private Task LoginAsync()
    {
        // janela própria de login: Google, e-mail e senha ou criar conta (o código no navegador fica só para o Google)
        bool ok = MBExtreme.UI.Login.LoginWindow.Prompt(Window.GetWindow(this));
        Render();
        if (ok) SetStatus("Pronto: este PC está ativado na sua conta.", "OkBrush");
        return Task.CompletedTask;
    }

    private async Task RefreshAsync()
    {
        SetStatus("Renovando...");
        var (ok, message) = await _license.RefreshAsync();
        SetStatus(message, ok ? "OkBrush" : "WarnBrush");
    }

    private async Task SignOutAsync()
    {
        if (MessageBox.Show("Remover a licença deste computador?\n\nA vaga é liberada no site e você pode ativar outro PC.", "Conta e licença",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        SetStatus(await _license.SignOutAsync(), "OkBrush");
        // a conta é obrigatória: some o programa e volta a janela de login (fechar = fecha o MB)
        if (!_license.Config.Configured || _license.Status.Payload is not null) return;
        var main = Window.GetWindow(this);
        main?.Hide();
        var app = Application.Current;
        var previous = app.ShutdownMode;
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool ok = MBExtreme.UI.Login.LoginWindow.Gate();
        app.ShutdownMode = previous;
        if (!ok) { app.Shutdown(); return; }
        main?.Show();
        Render();
    }

    private void OpenAccount() => OpenSite("/painel");

    /// <summary>Abre uma página do site principal (MB Hub). O servidor de licenças é outro endereço e não tem páginas.</summary>
    private void OpenSite(string path) => Open(MBExtreme.Core.AppInfo.SiteUrl + path);
}

/// <summary>Mostrada no lugar de uma página do plano Pro quando a licença não vale.</summary>
public sealed class UpgradePage : ToolPageBase
{
    public UpgradePage(string title, string key) : base(title, Subtitle(key))
    {
        var license = AppServices.License;
        if (license.IsVisitor) { BuildVisitor(); return; }
        bool signedIn = license.Status.Payload is not null;
        string plan = FeaturePolicy.Title(FeaturePolicy.RequiredPlan(key) ?? FeaturePolicy.Gamer);

        var box = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        box.Children.Add(new TextBlock { Text = "🔒", FontSize = 34, Margin = new Thickness(0, 0, 0, 6) });
        box.Children.Add(new TextBlock
        {
            Text = signedIn ? $"Disponível no plano {plan}" : "Ative seu teste grátis de 3 dias",
            FontSize = 20, FontWeight = FontWeights.Bold, Foreground = (Brush)Application.Current.FindResource("AccentBrush"),
        });
        box.Children.Add(new TextBlock
        {
            Text = signedIn
                ? $"Assine o plano {plan} (ou um maior) no site e depois clique em Atualizar em Conta e licença: o recurso libera na hora."
                : "1. Crie sua conta grátis em mbinfoarte.com.br\n2. Clique em \"Entrar e ativar teste grátis\" e aprove no navegador\n3. Pronto: o plano Gamer fica liberado por 3 dias neste PC, sem cartão.",
            FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14),
        });
        Body.Children.Add(box);
        if (signedIn)
        {
            // Criar ISO também se compra sozinha: o Kit MB para ISO (R$ 29,90)
            if (key == "iso-create") AddButton("Comprar só o Kit MB para ISO (R$ 29,90)", (_, _) => OpenSite("/kit-iso"));
            AddButton("Ver planos e preços", (_, _) => OpenSite("/precos?produto=mb-extreme"));
            AddButton("Conta e licença", (_, _) => MainWindow.Current?.Go("license"));
        }
        else
        {
            AddButton("Entrar e ativar teste grátis", (_, _) => LicensePage.StartTrialOrPlans());
            AddButton("Criar conta grátis", (_, _) => OpenSite("/cadastro"));
            AddButton("Ver planos", (_, _) => OpenSite("/precos?produto=mb-extreme"));
        }
        Body.Children.Add(Muted("Planos: Essencial (otimização), Gamer (jogos e benchmark), Creator (estúdio de live) e Técnico (assistências). Cada assinatura vale para 1 computador. " +
                                "Os recursos gratuitos continuam disponíveis no menu."));
    }

    /// <summary>Modo visitante (pulou o cadastro), numa página paga: convite para a conta grátis e os 3 dias do plano Gamer.</summary>
    private void BuildVisitor()
    {
        var accent = (Brush)Application.Current.FindResource("AccentBrush");
        var box = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        box.Children.Add(new TextBlock { Text = "\uE72E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 34, Foreground = accent, Margin = new Thickness(0, 0, 0, 8) });
        box.Children.Add(new TextBlock { Text = "Crie sua conta grátis e ganhe 3 dias do plano Gamer", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = accent, TextWrapping = TextWrapping.Wrap });
        box.Children.Add(new TextBlock
        {
            Text = "Sem conta, você já usa a análise, os drivers, a limpeza, os programas e o suporte. Com a conta grátis você ganha:",
            FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8),
        });
        foreach (var item in new[]
        {
            "3 dias do plano Gamer completo, sem cartão",
            "Este PC guardado na sua conta",
            "Assinar um plano quando quiser, sem perder nada",
        })
            box.Children.Add(new TextBlock { Text = "✓  " + item, FontSize = 13.5, Margin = new Thickness(4, 2, 0, 2), TextWrapping = TextWrapping.Wrap });
        box.Children.Add(new Border { Height = 12 });
        Body.Children.Add(box);
        AddButton("Criar conta grátis", (_, _) => VisitorStrip.SignIn(signUp: true));
        AddButton("Já tenho conta: Entrar", (_, _) => VisitorStrip.SignIn(signUp: false));
        Body.Children.Add(Muted("Leva menos de 1 minuto. Sem cartão de crédito. Depois do teste, o plano Grátis continua com o básico para sempre."));
    }

    private static string Subtitle(string key) => AppServices.License.IsVisitor
        ? $"Este recurso faz parte do plano {FeaturePolicy.Title(FeaturePolicy.RequiredPlan(key) ?? FeaturePolicy.Gamer)}. " +
          (FeaturePolicy.Rank(FeaturePolicy.RequiredPlan(key)) > FeaturePolicy.Rank(FeaturePolicy.Gamer)
              ? "O teste grátis é do plano Gamer e não libera este recurso."
              : "Teste grátis por 3 dias criando a sua conta.")
        : key == "iso-create"
            ? "O Criador de ISO faz parte do plano Técnico, ou compre só o Kit MB para ISO por R$ 29,90 (pagamento único). Depois de comprar, clique em Atualizar em Conta e licença."
            : $"Este recurso faz parte do plano {FeaturePolicy.Title(FeaturePolicy.RequiredPlan(key) ?? FeaturePolicy.Gamer)}.";

    private static void OpenSite(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MBExtreme.Core.AppInfo.SiteUrl + path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
