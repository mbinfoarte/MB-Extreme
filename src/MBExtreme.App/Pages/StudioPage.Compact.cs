using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MBExtreme.Core.Recording;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Abas compactas do estúdio (esboço aprovado): Overlays numa lista só, Replay com botão grande e miniaturas,
/// Imagem com antes e depois e Formatos e avançado em cartões curtos com chave.
/// </summary>
public sealed partial class StudioPage
{
    private readonly StackPanel _captionDetail = new();
    private readonly TextBlock _engineList = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private readonly TextBlock _replayPill = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly Border _replayPillBox = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _replayLine = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
    private readonly Grid _replayBar = new() { Height = 22, Margin = new Thickness(0, 8, 0, 2) };
    private System.Windows.Controls.Image? _imageAfter;
    private byte[]? _imageSample;
    private bool _imageFineOpen;
    private const int SampleW = 320, SampleH = 180;

    // ---------------------------------------------------------------- peças pequenas

    /// <summary>Chave de ligar e desligar (o estilo Switch do tema).</summary>
    private CheckBox SwitchBox(bool on, Action<bool> set, string? tip = null)
    {
        var box = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = on, VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
        box.Click += (_, _) => { set(box.IsChecked == true); _s.Save(); };
        return box;
    }

    /// <summary>Quadro escuro com borda fina, para agrupar uma parte da aba.</summary>
    private Border BoxOf(UIElement content, Thickness? margin = null) => new()
    {
        Child = content, Background = Brush("Surface2Brush"), BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Margin = margin ?? new Thickness(0, 0, 0, 10),
    };

    private static TextBlock SmallTitle(string text, double size = 13.5) => new() { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    private TextBlock Section(string text) => new() { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 4, 0, 6) };

    private Button TinyButton(string text, Action click)
    {
        var button = new Button { Content = text, Style = (Style)FindResource("GhostButton"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        button.Padding = new Thickness(10, 2, 10, 3);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Abre numa janela pequena um painel que também mora numa aba escondida (por isso força ficar visível).</summary>
    private void OpenPanel(string title, FrameworkElement panel, Action? closed = null, double width = 620)
    {
        panel.Visibility = Visibility.Visible;
        ShowEditor(title, panel, closed, width);
    }

    /// <summary>Cartão com título, uma frase e, à direita, a chave; embaixo, o que mais couber (escolhas, botão Ajustar).</summary>
    private Border ToggleCard(string title, string text, CheckBox? toggle, UIElement? extra = null)
    {
        var head = new DockPanel();
        if (toggle is not null)
        {
            toggle.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(toggle, Dock.Right);
            head.Children.Add(toggle);
        }
        head.Children.Add(SmallTitle(title));
        var stack = new StackPanel();
        stack.Children.Add(head);
        var desc = Muted(text, 11.5);
        desc.Margin = new Thickness(0, 3, 0, 0);
        stack.Children.Add(desc);
        if (extra is FrameworkElement fe)
        {
            fe.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(fe);
        }
        return BoxOf(stack, new Thickness(0));
    }

    /// <summary>Duas colunas iguais que viram uma só quando a janela fica estreita.</summary>
    private static Grid TwoColumns(params UIElement[] items)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        int rows = (items.Length + 1) / 2;
        for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] is FrameworkElement fe) fe.Margin = new Thickness(i % 2 == 0 ? 0 : 5, 0, i % 2 == 0 ? 5 : 0, 10);
            Grid.SetColumn(items[i], i % 2);
            Grid.SetRow(items[i], i / 2);
            grid.Children.Add(items[i]);
        }
        void Fit(double width)
        {
            bool one = width < 640;
            grid.ColumnDefinitions[1].Width = one ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            while (grid.RowDefinitions.Count < (one ? items.Length : rows)) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < items.Length; i++)
            {
                Grid.SetColumn(items[i], one ? 0 : i % 2);
                Grid.SetRow(items[i], one ? i : i / 2);
                if (items[i] is FrameworkElement fe) fe.Margin = one ? new Thickness(0, 0, 0, 10) : new Thickness(i % 2 == 0 ? 0 : 5, 0, i % 2 == 0 ? 5 : 0, 10);
            }
        }
        grid.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(e.NewSize.Width); };
        return grid;
    }

    // ---------------------------------------------------------------- Overlays: uma lista só

    /// <summary>Uma linha da lista de overlays: ícone, nome e resumo, "Ajustar" e a chave de mostrar.</summary>
    private Border OverlayRow(string glyph, string title, string detail, bool on, Action<bool> set, Action edit, bool last)
    {
        var row = new Grid { Margin = new Thickness(0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CompactTable.Glyph(glyph, on ? "AccentBrush" : "MutedBrush");
        icon.Width = 24;
        icon.Height = 24;
        icon.Margin = new Thickness(0, 0, 10, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = detail, FontSize = 11.5, Foreground = Brush("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var adjust = TinyButton("Ajustar", edit);
        adjust.Margin = new Thickness(8, 0, 10, 0);
        Grid.SetColumn(adjust, 2);
        row.Children.Add(adjust);

        var toggle = SwitchBox(on, v =>
        {
            set(v);
            if (icon.Child is TextBlock mark) mark.Foreground = Brush(v ? "AccentBrush" : "MutedBrush");
            UpdateGhosts();
        }, on ? "Esconder" : "Mostrar");
        Grid.SetColumn(toggle, 3);
        row.Children.Add(toggle);

        return new Border { Padding = new Thickness(10, 7, 10, 7), Child = row, BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1) };
    }

    private string PixSummary()
    {
        string where = CornerNames[Math.Clamp(_s.StudioPixCorner, 0, 3)];
        return (_s.StudioPixUseOwn ? "QR do seu banco" : _s.StudioPixKey.Length > 0 ? "QR pela sua chave" : "Falta preencher a chave")
               + $" · {where.ToLowerInvariant()}" + (_s.StudioPixEveryMinutes == 0 ? " · sempre na tela" : $" · a cada {_s.StudioPixEveryMinutes} min");
    }

    /// <summary>Opções do chat (antes era um cartão em "Chat e extras").</summary>
    private StackPanel ChatOptions()
    {
        var chat = new StackPanel();
        var auto = new CheckBox { Content = "Abrir e conectar o chat sozinho quando a live começar", IsChecked = _s.StudioChatAuto, Foreground = Brush("TextBrush") };
        auto.Click += (_, _) => _s.StudioChatAuto = auto.IsChecked == true;
        chat.Children.Add(auto);
        var here = SmallButton("Abrir o chat aqui no programa", (_, _) => { Window.GetWindow(chat)?.Close(); ShowChatWindow(); }, true);
        here.HorizontalAlignment = HorizontalAlignment.Left;
        here.Margin = new Thickness(0, 8, 0, 0);
        chat.Children.Add(here);
        var web = SmallButton("Abrir no navegador", (_, _) => OpenChat());
        web.HorizontalAlignment = HorizontalAlignment.Left;
        web.Margin = new Thickness(0, 6, 0, 0);
        chat.Children.Add(web);
        chat.Children.Add(Muted("O canal ou a live do chat ficam em Live › Conexão e qualidade.", 11));
        return chat;
    }

    /// <summary>A aba Overlays: tudo o que aparece por cima do vídeo numa lista, e as ferramentas do canal embaixo.</summary>
    private void FillOverlayTab(StackPanel identity, StackPanel intro, StackPanel lower, StackPanel logo)
    {
        _tabChannel.Children.Add(Section("Tudo o que aparece por cima do vídeo"));
        string logoText = _s.StudioChannelLogo is null
            ? "Escolha o logo em Identidade do canal"
            : $"{CornerNames[Math.Clamp(_s.StudioLogoCorner, 0, 3)]} · {CurrentLogo().WidthPx} px · muda ao vivo";
        var rows = new (string Glyph, string Title, string Detail, bool On, Action<bool> Set, Action Edit)[]
        {
            ("", "Logo do canal", logoText, _s.StudioLogoOn, v => _s.StudioLogoOn = v, () => ShowEditor("Logo do canal", logo, BuildChannel)),
            ("", "Faixa com nome", _s.StudioLowerEveryMinutes == 0 ? "Aparece uma vez, no rodapé" : $"Volta a cada {_s.StudioLowerEveryMinutes} min", _s.StudioLowerOn, v => _s.StudioLowerOn = v, () => ShowEditor("Faixa com nome", lower, BuildChannel)),
            ("", "Abertura", $"Cartão de entrada, {_s.StudioIntroSeconds} s", _s.StudioIntroOn, v => _s.StudioIntroOn = v, () => ShowEditor("Abertura", intro, BuildChannel)),
            ("", "Pix", PixSummary(), _s.StudioPixOn, v => _s.StudioPixOn = v, () => ShowEditor("Pix na live", _tabPix, () => { BuildPix(); UpdateGhosts(); BuildChannel(); })),
            ("", "Chat ao vivo", "Abre e conecta o chat quando a live começa", _s.StudioChatAuto, v => _s.StudioChatAuto = v, () => ShowEditor("Chat ao vivo", ChatOptions(), BuildChannel)),
            ("", "Legendas ao vivo", "O que você fala vira texto no vídeo", _s.StudioCaptionOn, v => { _s.StudioCaptionOn = v; BuildVertical(); BuildFormats(); },
                () => OpenPanel("Legendas automáticas", _captionDetail, () => { BuildChannel(); BuildFormats(); })),
        };
        var list = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            var r = rows[i];
            list.Children.Add(OverlayRow(r.Glyph, r.Title, r.Detail, r.On, r.Set, r.Edit, i == rows.Length - 1));
        }
        var box = BoxOf(list);
        box.Padding = new Thickness(0, 2, 0, 2);
        _tabChannel.Children.Add(box);

        _tabChannel.Children.Add(Section("Ferramentas"));
        var tools = new WrapPanel();
        void Tool(string text, Action click)
        {
            var b = TinyButton(text, click);
            b.Margin = new Thickness(0, 0, 6, 6);
            tools.Children.Add(b);
        }
        Tool(_s.StudioChannelName.Length > 0 ? $"Identidade do canal · {_s.StudioChannelName}" : "Identidade do canal", () => ShowEditor("Identidade do canal", identity, BuildChannel));
        Tool("Vídeos curtos (Shorts)", () => MainWindow.Current?.Go("shorts"));
        Tool("Enviar vídeo ao YouTube", () => OpenUploadDialog());
        _tabChannel.Children.Add(tools);
    }

    // ---------------------------------------------------------------- Replay

    private void BuildReplaySettings()
    {
        _tabReplay.Children.Clear();
        Detach(_replayGallery);
        Detach(_autoClipState);
        foreach (var e in new FrameworkElement[] { _replayLine, _replayBar, _replayPillBox }) Detach(e);
        _replayPillBox.Child = _replayPill;

        // topo: estado, o trecho guardado e o botão grande
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(SmallTitle("Replay", 15));
        title.Children.Add(_replayPillBox);
        var left = new StackPanel();
        left.Children.Add(title);
        left.Children.Add(_replayLine);
        left.Children.Add(_replayBar);
        var legend = new DockPanel();
        var now = Muted("agora", 11);
        DockPanel.SetDock(now, Dock.Right);
        legend.Children.Add(now);
        legend.Children.Add(Muted("Em amarelo, o trecho que vai ser salvo", 11));
        left.Children.Add(legend);

        var save = new Button { Content = "Salvar lance", Style = (Style)FindResource("PrimaryButton"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        save.Padding = new Thickness(18, 8, 18, 8);
        save.Click += async (_, _) =>
        {
            if (!_studio.IsRunning || !_outReplay)
            {
                SetStatus("Para salvar lances, ligue o Replay lá em cima e aperte Iniciar.", "WarnBrush");
                return;
            }
            if (await _studio.SaveReplayAsync() is not null) BuildReplayGallery();
        };
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(left);
        Grid.SetColumn(save, 1);
        top.Children.Add(save);
        _tabReplay.Children.Add(BoxOf(top));
        RefreshReplayTop();

        // como guardar
        var keep = new StackPanel();
        keep.Children.Add(SmallTitle("Como guardar"));
        keep.Children.Add(new Border { Height = 6 });
        keep.Children.Add(Field("Tempo guardado", Chips(ReplayOptions.Select(r => r < 60 ? r + " s" : r / 60 + " min").ToList(),
            Math.Max(0, Array.IndexOf(ReplayOptions, _s.StudioReplaySeconds)), i => { _s.StudioReplaySeconds = ReplayOptions[i]; RefreshReplayTop(); }), 110));
        string hotkey = HotkeyBinding.Parse(_s.StudioHotkeySave)?.Text ?? "desligado";
        keep.Children.Add(Field("Atalho", TinyButton($"{hotkey} · trocar", () => OpenPanel("Atalhos do estúdio", _tabShortcuts, BuildReplaySettings, 560)), 110));
        keep.Children.Add(Field("Aviso com som", SwitchBox(_s.StudioReplayBeep, v => _s.StudioReplayBeep = v), 110));
        var disk = Muted("Fica só no disco enquanto o estúdio está ligado.", 11);
        disk.Margin = new Thickness(0, 6, 0, 0);
        keep.Children.Add(disk);

        // lances automáticos
        var auto = new StackPanel();
        var head = new DockPanel();
        var autoSwitch = SwitchBox(_s.StudioAutoClip, v => { _s.StudioAutoClip = v; UpdateAutoClipText(); });
        DockPanel.SetDock(autoSwitch, Dock.Right);
        head.Children.Add(autoSwitch);
        var help = Help("O programa compara o volume do jogo agora com o volume normal da partida. É uma estimativa pelo som, não uma leitura da tela: pode salvar um momento barulhento que não era lance e deixar passar um lance silencioso. " +
                        "O atalho de salvar continua valendo. O clipe tem o tamanho do tempo guardado e vale na hora, mesmo com a live no ar. Precisa do Replay ligado e do som do PC; o microfone não conta.");
        help.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(help, Dock.Right);
        head.Children.Add(help);
        head.Children.Add(SmallTitle("Lances automáticos"));
        auto.Children.Add(head);
        auto.Children.Add(Muted("Salva sozinho quando o som do jogo sobe (gol, jogada).", 11.5));
        auto.Children.Add(new Border { Height = 6 });
        auto.Children.Add(Field("Sensibilidade", Chips(new[] { "Baixa", "Média", "Alta" }, Math.Clamp(_s.StudioAutoClipSensitivity, 0, 2), i => { _s.StudioAutoClipSensitivity = i; UpdateAutoClipText(); }), 110));
        int[] afters = { 3, 6, 10 };
        auto.Children.Add(Field("Esperar depois", Chips(afters.Select(a => a + " s").ToList(), Math.Max(0, Array.IndexOf(afters, _s.StudioAutoClipAfterSeconds)), i => _s.StudioAutoClipAfterSeconds = afters[i]), 110));
        auto.Children.Add(Field("Aviso na tela", SwitchBox(_s.StudioClipToast, v => _s.StudioClipToast = v), 110));
        _autoClipState.Foreground = Brush("MutedBrush");
        _autoClipState.FontSize = 11;
        _autoClipState.Margin = new Thickness(0, 6, 0, 0);
        auto.Children.Add(_autoClipState);

        _tabReplay.Children.Add(TwoColumns(BoxOf(keep, new Thickness(0)), BoxOf(auto, new Thickness(0))));
        _tabReplay.Children.Add(_replayGallery);
        BuildReplayGallery();
        UpdateAutoClipText();
    }

    /// <summary>Estado do Replay no topo da aba: ligado ou não, o tempo guardado e a barra do trecho.</summary>
    private void RefreshReplayTop()
    {
        bool on = _outReplay;
        _replayPill.Text = on ? "Ligado" : "Desligado";
        _replayPill.Foreground = on ? Ink : Brush("MutedBrush");
        _replayPillBox.Background = on ? Yellow : Brush("BorderBrush");
        int seconds = Math.Clamp(_s.StudioReplaySeconds, 1, ReplayOptions.Max());
        string span = seconds < 60 ? $"os últimos {seconds} s" : seconds == 60 ? "o último 1 min" : $"os últimos {seconds / 60} min";
        string key = HotkeyBinding.Parse(_s.StudioHotkeySave)?.Text ?? "o botão Salvar lance";
        _replayLine.Text = on ? $"Guardando {span}. Aperte {key} para salvar o lance." : $"Ligue o Replay lá em cima para guardar {span} enquanto joga.";
        _replayLine.Foreground = Brush(on ? "TextBrush" : "MutedBrush");

        _replayBar.Children.Clear();
        _replayBar.ColumnDefinitions.Clear();
        int total = ReplayOptions.Max();
        _replayBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, total - seconds), GridUnitType.Star) });
        _replayBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(seconds, GridUnitType.Star) });
        var back = new Border { CornerRadius = new CornerRadius(6), Background = Brush("SurfaceBrush"), BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(1) };
        Grid.SetColumnSpan(back, 2);
        _replayBar.Children.Add(back);
        var kept = new Border
        {
            CornerRadius = new CornerRadius(0, 6, 6, 0), BorderBrush = Yellow, BorderThickness = new Thickness(2, 0, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(on ? (byte)0x70 : (byte)0x30, 0xFF, 0xC4, 0x00)),
        };
        Grid.SetColumn(kept, 1);
        _replayBar.Children.Add(kept);
    }

    // ---------------------------------------------------------------- Gravação › Imagem

    private void BuildImage()
    {
        _tabImage.Children.Clear();
        var filter = CurrentImageFilter();
        int current = ImageFilter.Presets.ToList().FindIndex(p => SameFilter(p.Filter, filter));
        _imageSample ??= ImageSample();

        // antes e depois
        var before = new System.Windows.Controls.Image { Source = ToBitmap(_imageSample), Stretch = Stretch.UniformToFill };
        _imageAfter = new System.Windows.Controls.Image { Source = ToBitmap(ImageFilterPreview.Apply(_imageSample, SampleW, SampleH, filter)), Stretch = Stretch.UniformToFill };
        Border Frame(System.Windows.Controls.Image image, string label)
        {
            var grid = new Grid();
            grid.Children.Add(image);
            grid.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xAA, 0, 0, 0)), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6),
                Child = new TextBlock { Text = label, FontSize = 11, Foreground = Brushes.White },
            });
            return new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = grid, Height = 150, Background = Brush("Surface2Brush") };
        }
        _tabImage.Children.Add(TwoColumns(Frame(before, "Antes"), Frame(_imageAfter, "Depois")));

        // estilos prontos, com miniatura
        _tabImage.Children.Add(Section("Estilo pronto"));
        var styles = new WrapPanel();
        for (int i = 0; i < ImageFilter.Presets.Count; i++)
        {
            int index = i;
            var preset = ImageFilter.Presets[i];
            var thumb = new System.Windows.Controls.Image { Source = ToBitmap(ImageFilterPreview.Apply(_imageSample, SampleW, SampleH, preset.Filter)), Stretch = Stretch.UniformToFill, Height = 58 };
            var stack = new StackPanel();
            stack.Children.Add(new Border { Child = thumb, ClipToBounds = true });
            stack.Children.Add(new TextBlock { Text = preset.Name, FontSize = 11.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(4, 3, 4, 4), TextTrimming = TextTrimming.CharacterEllipsis });
            bool on = i == current;
            var tile = new Border
            {
                Width = 104, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = stack,
                BorderThickness = new Thickness(on ? 2 : 1), BorderBrush = on ? Yellow : Brush("BorderBrush"), Background = Brush("Surface2Brush"),
                Cursor = System.Windows.Input.Cursors.Hand, ToolTip = preset.Description,
            };
            tile.MouseLeftButtonUp += (_, _) => { SetImageFilter(ImageFilter.Presets[index].Filter); BuildImage(); };
            styles.Children.Add(tile);
        }
        _tabImage.Children.Add(styles);
        if (current > 0) _tabImage.Children.Add(Muted(ImageFilter.Presets[current].Description + " Usa o processador; em PC fraco, prefira Original.", 11));

        // ajuste fino, fechado até a pessoa abrir
        var fine = new StackPanel { Visibility = Vis(_imageFineOpen), Margin = new Thickness(0, 6, 0, 0) };
        var toggle = TinyButton(_imageFineOpen ? "▾  Ajuste fino" : "▸  Ajuste fino", () => { });
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        toggle.Margin = new Thickness(0, 6, 0, 0);
        toggle.Click += (_, _) =>
        {
            _imageFineOpen = !_imageFineOpen;
            fine.Visibility = Vis(_imageFineOpen);
            toggle.Content = _imageFineOpen ? "▾  Ajuste fino" : "▸  Ajuste fino";
        };
        double[] bright = { -0.1, -0.05, 0, 0.05, 0.1 };
        double[] contrast = { 0.9, 1.0, 1.1, 1.2, 1.3 };
        double[] saturation = { 0.7, 1.0, 1.2, 1.4, 1.7 };
        double[] sharp = { 0, 0.4, 0.8, 1.2, 1.6 };
        fine.Children.Add(Field("Brilho", Levels(bright, _s.StudioFilterBrightness, v => { _s.StudioFilterBrightness = v; RefreshImageAfter(); }, v => v == 0 ? "normal" : v > 0 ? $"+{v * 100:0}" : $"{v * 100:0}"), 130));
        fine.Children.Add(Field("Contraste", Levels(contrast, _s.StudioFilterContrast, v => { _s.StudioFilterContrast = v; RefreshImageAfter(); }, v => $"{v:0.0}"), 130));
        fine.Children.Add(Field("Cores", Levels(saturation, _s.StudioFilterSaturation, v => { _s.StudioFilterSaturation = v; RefreshImageAfter(); }, v => $"{v:0.0}"), 130));
        fine.Children.Add(Field("Nitidez", Levels(sharp, _s.StudioFilterSharpness, v => _s.StudioFilterSharpness = v, v => v == 0 ? "desligada" : $"{v:0.0}"), 130));
        fine.Children.Add(Field("Reduzir chiado", Chips(new[] { "Não", "Leve", "Médio", "Forte" }, Math.Clamp(_s.StudioFilterDenoise, 0, 3), i => _s.StudioFilterDenoise = i), 130));
        fine.Children.Add(Field("Escurecer cantos", Chips(new[] { "Não", "Leve", "Médio", "Forte" }, Math.Clamp(_s.StudioFilterVignette, 0, 3), i => { _s.StudioFilterVignette = i; RefreshImageAfter(); }), 130));
        var reset = TinyButton("Voltar ao original", () => { SetImageFilter(ImageFilter.None); BuildImage(); });
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 6, 0, 0);
        fine.Children.Add(reset);
        fine.Children.Add(Muted("A nitidez e o chiado só aparecem no vídeo, não na prévia acima. As câmeras têm ajuste próprio na aba Câmeras.", 11));
        _tabImage.Children.Add(toggle);
        _tabImage.Children.Add(fine);
    }

    private ImageFilter CurrentImageFilter() => new(_s.StudioFilterBrightness, _s.StudioFilterContrast, _s.StudioFilterSaturation, _s.StudioFilterGamma,
        _s.StudioFilterSharpness, _s.StudioFilterDenoise, false, _s.StudioFilterVignette);

    private static bool SameFilter(ImageFilter a, ImageFilter b) =>
        Math.Abs(a.Brightness - b.Brightness) < 0.001 && Math.Abs(a.Contrast - b.Contrast) < 0.001 && Math.Abs(a.Saturation - b.Saturation) < 0.001
        && Math.Abs(a.Gamma - b.Gamma) < 0.001 && Math.Abs(a.Sharpness - b.Sharpness) < 0.001 && a.Denoise == b.Denoise && a.Vignette == b.Vignette;

    private void SetImageFilter(ImageFilter f)
    {
        _s.StudioFilterBrightness = f.Brightness; _s.StudioFilterContrast = f.Contrast; _s.StudioFilterSaturation = f.Saturation;
        _s.StudioFilterGamma = f.Gamma; _s.StudioFilterSharpness = f.Sharpness; _s.StudioFilterDenoise = f.Denoise; _s.StudioFilterVignette = f.Vignette;
        _s.Save();
    }

    private void RefreshImageAfter()
    {
        if (_imageAfter is null || _imageSample is null) return;
        _imageAfter.Source = ToBitmap(ImageFilterPreview.Apply(_imageSample, SampleW, SampleH, CurrentImageFilter()));
    }

    /// <summary>A imagem do "antes": um quadro da prévia da captura, se já houver; senão, uma cena de exemplo.</summary>
    private byte[] ImageSample()
    {
        if (_preview.Source is BitmapSource source && source.PixelWidth > 0 && source.PixelHeight > 0)
        {
            try
            {
                var scaled = new TransformedBitmap(source, new ScaleTransform(SampleW / (double)source.PixelWidth, SampleH / (double)source.PixelHeight));
                var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
                if (bgra.PixelWidth == SampleW && bgra.PixelHeight == SampleH)
                {
                    var pixels = new byte[SampleW * SampleH * 4];
                    bgra.CopyPixels(pixels, SampleW * 4, 0);
                    return pixels;
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException) { }
        }
        return ImageFilterPreview.SampleScene(SampleW, SampleH);
    }

    private static BitmapSource ToBitmap(byte[] bgra)
    {
        var bitmap = BitmapSource.Create(SampleW, SampleH, 96, 96, PixelFormats.Bgra32, null, bgra, SampleW * 4);
        bitmap.Freeze();
        return bitmap;
    }

    // ---------------------------------------------------------------- Gravação › Formatos e avançado

    private void BuildFormats()
    {
        _tabAdvanced.Children.Clear();
        Detach(_engineStatus);
        Detach(_engineList);

        // vídeo vertical: desligado, só vertical ou os dois juntos
        int mode = _s.StudioVerticalOn ? 1 : _s.StudioVerticalCopy ? 2 : 0;
        var vertical = new StackPanel();
        vertical.Children.Add(Chips(new[] { "Desligado", "Só vertical", "Os dois juntos" }, mode, i =>
        {
            _s.StudioVerticalOn = i == 1;
            _s.StudioVerticalCopy = i == 2;
            _s.Save();
            BuildVertical(); UpdatePlan(); RefreshLayoutChips(); RefreshStudioLayout(); UpdateVerticalLive();
            BuildFormats();
        }));
        if (mode > 0)
        {
            var adjust = TinyButton("Ajustar o enquadramento", () => OpenPanel("Vídeo vertical", _tabVertical, BuildFormats, 640));
            adjust.HorizontalAlignment = HorizontalAlignment.Left;
            adjust.Margin = new Thickness(0, 6, 0, 0);
            vertical.Children.Add(adjust);
        }
        string verticalText = mode switch
        {
            1 => "Grava e transmite em pé (Shorts, Reels, TikTok).",
            2 => "Grava o vídeo normal e uma cópia em pé, ao mesmo tempo.",
            _ => "Shorts, Reels e TikTok, montado ao vivo.",
        };

        var captionExtra = TinyButton("Ajustar", () => OpenPanel("Legendas automáticas", _captionDetail, () => { BuildFormats(); BuildChannel(); }));
        captionExtra.HorizontalAlignment = HorizontalAlignment.Left;
        captionExtra.Visibility = Vis(_s.StudioCaptionOn);

        _tabAdvanced.Children.Add(TwoColumns(
            ToggleCard("Vídeo vertical", verticalText, null, vertical),
            ToggleCard("Legendas automáticas", "Sua fala vira legenda no vídeo. Roda no PC, sem internet.",
                SwitchBox(_s.StudioCaptionOn, v => { _s.StudioCaptionOn = v; BuildVertical(); BuildChannel(); BuildFormats(); }), captionExtra),
            ToggleCard("Trocar de cena sem reiniciar", $"Troca na hora, sem sair do ar (até {StudioCommand.MaxLiveScenes} cenas). Pesa um pouco mais.",
                SwitchBox(_s.StudioScenesLive, v => _s.StudioScenesLive = v)),
            ToggleCard("Imagem \"No ar\"", "Mostra ao lado da prévia o que o público está vendo.",
                SwitchBox(_s.StudioProgramView, v => _s.StudioProgramView = v))));

        // motor de vídeo: o estado e cada codificador com ✓ ou ✖
        var engine = new StackPanel();
        var head = new DockPanel();
        var redo = TinyButton("Testar de novo", async () => await DetectAsync());
        DockPanel.SetDock(redo, Dock.Right);
        head.Children.Add(redo);
        head.Children.Add(SmallTitle("Motor de vídeo"));
        engine.Children.Add(head);
        _engineStatus.FontSize = 12;
        _engineStatus.Foreground = Brush("MutedBrush");
        engine.Children.Add(_engineStatus);
        engine.Children.Add(_engineList);
        _tabAdvanced.Children.Add(BoxOf(engine));
        RefreshEngineList();

        // modo compatível: escondido até precisar
        var compat = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        compat.Children.Add(Muted("Grava a tela em AVI, sem som. Use só se o modo normal falhar.", 11.5));
        compat.Children.Add(Field("Quadros", Chips(AviRates.Select(r => r + " fps").ToList(), _aviRate, i => _aviRate = i), 110));
        compat.Children.Add(Field("Tamanho", Chips(AviScales.Select(s => $"{s:0%}").ToList(), _aviScale, i => _aviScale = i), 110));
        var aviStart = TinyButton("Gravar em modo compatível", ToggleAvi);
        aviStart.HorizontalAlignment = HorizontalAlignment.Left;
        aviStart.Margin = new Thickness(0, 6, 0, 0);
        compat.Children.Add(aviStart);
        var open = TinyButton("▸  Se nada funcionar: modo compatível", () => { });
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Click += (_, _) =>
        {
            bool show = compat.Visibility != Visibility.Visible;
            compat.Visibility = Vis(show);
            open.Content = (show ? "▾" : "▸") + "  Se nada funcionar: modo compatível";
        };
        var fold = new StackPanel();
        fold.Children.Add(open);
        fold.Children.Add(compat);
        _tabAdvanced.Children.Add(fold);
    }

    /// <summary>Lista dos codificadores testados: ✓ os que funcionam e ✖ os que falharam (com o motivo).</summary>
    private void RefreshEngineList()
    {
        _engineList.Inlines.Clear();
        if (_encoders.Count == 0 && _encoderProblems.Count == 0) return;
        var ok = _encoders.Select(e => e.Title).Distinct().OrderBy(t => t, StringComparer.CurrentCulture).ToList();
        if (ok.Count > 0) _engineList.Inlines.Add(new System.Windows.Documents.Run("✓  " + string.Join("  ·  ", ok)) { Foreground = Brush("OkBrush") });
        foreach (var problem in _encoderProblems.Where(p => p.Problem != EncoderProblem.NoHardware).OrderBy(p => p.Option.Title, StringComparer.CurrentCulture))
        {
            if (_engineList.Inlines.Count > 0) _engineList.Inlines.Add(new System.Windows.Documents.LineBreak());
            _engineList.Inlines.Add(new System.Windows.Documents.Run("✖  " + problem.Text) { Foreground = Brush(problem.Problem == EncoderProblem.OldDriver ? "WarnBrush" : "MutedBrush") });
        }
    }
}
