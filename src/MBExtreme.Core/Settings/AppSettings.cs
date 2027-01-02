using System.Text.Json;

namespace MBExtreme.Core.Settings;

/// <summary>Configurações do usuário, guardadas em %AppData%\MBExtreme\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>Nomes de processos que a limpeza de RAM nunca toca.</summary>
    public List<string> MemoryAllowlist { get; set; } = new();

    /// <summary>Programas (sem .exe) que contam como jogo no Modo Jogo.</summary>
    public List<string> GameProcesses { get; set; } = new();

    /// <summary>Última vez que as pastas dos discos foram olhadas atrás de jogos.</summary>
    public DateTime? GameDiskScanAt { get; set; }

    /// <summary>Perfis do controle salvos pela pessoa (por tipo de jogo).</summary>
    public List<MBExtreme.Core.Gamepads.PadProfile> PadProfiles { get; set; } = new();

    /// <summary>Nomes que a pessoa deu aos controles (chave: endereço Bluetooth ou número de série).</summary>
    public Dictionary<string, string> PadNames { get; set; } = new();

    /// <summary>Luz, gatilhos adaptáveis e luzes do jogador que o Controle aplica ao controle.</summary>
    public MBExtreme.Core.Gamepads.PadLightSettings PadLight { get; set; } = new();

    /// <summary>Emulação de controle (controle virtual Xbox 360 / PS4).</summary>
    public MBExtreme.Core.Gamepads.EmulationSettings Emulation { get; set; } = new();

    /// <summary>Teclado e mouse → controle virtual.</summary>
    public MBExtreme.Core.Gamepads.KbmSettings Kbm { get; set; } = new();

    /// <summary>Nome do perfil do controle em uso.</summary>
    public string PadActiveProfile { get; set; } = "";
    /// <summary>Troca o perfil do controle sozinho quando um jogo ligado a um perfil abre.</summary>
    public bool PadAutoSwitch { get; set; } = true;
    /// <summary>Atendimento técnico em andamento neste PC (conta de administrador); null = nenhum.</summary>
    public MBExtreme.Core.Licensing.ServiceVisitState? ServiceVisit { get; set; }
    /// <summary>Nível do Controle competitivo aplicado (null = nenhum).</summary>
    public MBExtreme.Core.Gamepads.CompetitiveLevel? PadCompetitiveLevel { get; set; }
    /// <summary>Leitura do controle em prioridade alta (Avançado) e com relógio de 1 ms e prioridade máxima (Extreme).</summary>
    public bool PadHighPriorityRead { get; set; }
    public bool PadTimerResolution { get; set; }
    /// <summary>Overclock: taxa escolhida (já vem em 1000 Hz) e a última taxa medida no cabo por controle (chave: PID em hexa).</summary>
    public int PadOverclockHz { get; set; } = MBExtreme.Core.Gamepads.PadOverclock.TargetHz;
    public Dictionary<string, double> PadOverclockMeasured { get; set; } = new();
    /// <summary>Medições do Analisador (chave: "PID|Usb" ou "PID|Bluetooth"), para comparar cabo e Bluetooth em dias diferentes.</summary>
    /// <summary>Resposta medida do mouse e do teclado (ms), em Desempenho e latência. Null = não medida.</summary>
    public double? MouseResponseMs { get; set; }
    /// <summary>Mira do mouse: jogo, DPI (0 = não sei) e centímetros de mouse para uma volta.</summary>
    public string AimGame { get; set; } = "";
    public int AimDpi { get; set; } = 800;
    public double AimCm { get; set; } = 32;
    public double? KeyboardResponseMs { get; set; }
    public Dictionary<string, PadMeasureRecord> PadMeasurements { get; set; } = new();
    /// <summary>Avaliação do programa: primeiro uso com a conta, "agora não" até quando, e se já respondeu.</summary>
    /// <summary>Já houve uma melhoria que deu certo (limpeza, ajuste, reparo...): pode pedir a avaliação.</summary>
    public bool RatingImproved { get; set; }
    public DateTime? RatingSnoozeUtc { get; set; }
    public bool RatingDone { get; set; }
    /// <summary>Fechou a janela de login sem entrar: não abre sozinha de novo até esta hora.</summary>
    public DateTime? LoginPromptSnoozeUtc { get; set; }
    /// <summary>Perfil da tela Processos e inicialização e o que ele mudou (para o Desfazer perfil).</summary>
    public string? ProcessProfile { get; set; }
    /// <summary>Modo do PC escolhido no widget (Normal, Gamer, Turbo, Silencioso).</summary>
    public string? PcMode { get; set; }
    /// <summary>"Mostrar FPS no jogo": o contador aparece quando um jogo abre (aba Desempenho).</summary>
    public bool OverlayOnGames { get; set; }
    /// <summary>Mede FPS e gargalo sozinho sempre que um jogo abre pelo Jogar da biblioteca.</summary>
    public bool AutoMeasureGames { get; set; } = true;
    /// <summary>Jogos (ids da biblioteca) com o contador na tela ligado.</summary>
    public List<string> OverlayGames { get; set; } = new();
    /// <summary>Contador na tela do jogo: posição (0 a 8, da esquerda para a direita e de cima para baixo), o que mostrar e aparência.</summary>
    public int OverlayPosition { get; set; }
    public List<string> OverlayItems { get; set; } = new() { "fps", "low1", "frametime", "graph", "cpu", "gpu", "vram" };
    public bool OverlayHorizontal { get; set; }
    public int OverlayScale { get; set; } = 100;
    public int OverlayOpacity { get; set; } = 55;
    public string OverlayColor { get; set; } = "#FFFFFF";
    public bool OverlayFpsColors { get; set; } = true;
    /// <summary>Passos de BIOS marcados como feitos (data e passo), para o histórico da Otimização de BIOS.</summary>
    public List<string> BiosLog { get; set; } = new();
    /// <summary>Total liberado pela Limpeza neste PC (para o "O que o MB já fez").</summary>
    public long CleanupFreedTotalBytes { get; set; }
    /// <summary>Backup automático das configurações na conta (uma vez por dia quando algo mudou).</summary>
    public bool CloudBackupAuto { get; set; } = true;
    public DateTime? LastBackupUtc { get; set; }
    public string? LastBackupHash { get; set; }
    public List<string> ProcessProfileStartup { get; set; } = new();
    public List<string> ProcessProfileTweaks { get; set; } = new();

    /// <summary>Desinstalador: apaga sozinho os restos que com certeza eram do programa (pasta dele, chaves dele, atalhos).</summary>
    public bool UninstallAutoLeftovers { get; set; }

    /// <summary>Programas (sem .exe) que o Modo Jogo pede para fechar quando um jogo abre.</summary>
    public List<string> BoostCloseApps { get; set; } = new();

    /// <summary>Liga o Modo Jogo sozinho quando um programa da lista de jogos abre.</summary>
    public bool BoostAuto { get; set; }

    public bool BoostSwitchPlan { get; set; } = true;

    public bool BoostCleanMemory { get; set; }

    /// <summary>Modo Jogo 2.0: fecha ajudantes de fundo seguros e deixa o resto em segundo plano (prioridade baixa) enquanto joga.</summary>
    public bool BoostSmart { get; set; } = true;

    /// <summary>Pausa a indexação da pesquisa e a otimização de entrega do Windows durante o jogo.</summary>
    public bool BoostPauseServices { get; set; } = true;

    /// <summary>Itens "MB Extreme" no botão direito do Windows (área de trabalho, pastas e programas).</summary>
    public bool ShellMenuEnabled { get; set; }

    /// <summary>Programas (sem .exe) que o Modo Jogo nunca fecha nem coloca em segundo plano.</summary>
    public List<string> BoostNeverClose { get; set; } = new();

    /// <summary>Modo Turbo: no Modo Jogo, pedir para fechar as outras janelas abertas (como o X; nada é forçado).</summary>
    public bool BoostCloseWindows { get; set; }

    // ---- Licenciamento (ver docs/LICENCIAMENTO.md)
    /// <summary>Quando verdadeiro, as páginas do plano Pro exigem licença válida. Desligado no beta aberto.</summary>
    public bool LicenseEnforce { get; set; }

    public string LicenseServerUrl { get; set; } = "";

    /// <summary>Chave pública do servidor (SubjectPublicKeyInfo em base64), usada só para conferir a assinatura das licenças.</summary>
    public string LicensePublicKey { get; set; } = "";

    /// <summary>Último momento em que o app rodou (detecta relógio voltado para trás).</summary>
    public long LicenseLastSeenUtcTicks { get; set; }

    /// <summary>Chave usada para ativar este PC sem conta (protegida pelo Windows): ao entrar com a conta, ela vai para a conta.</summary>
    public string? LicenseKeyProtected { get; set; }

    /// <summary>Dia (aaaa-mm-dd) em que o aviso "Crie sua conta grátis" apareceu para quem está sem conta. Aparece no máximo 1 vez por dia.</summary>
    public string? AccountReminderDay { get; set; }

    // ---- Desligamento programado pelo MB Extreme (para o app lembrar depois de fechar)
    public long ScheduledShutdownUtcTicks { get; set; }

    public bool ScheduledShutdownRestart { get; set; }

    // ---- Limpeza automática de memória
    public bool MemoryAutoClean { get; set; }

    /// <summary>Uso da memória (%) a partir do qual a limpeza automática roda.</summary>
    public int MemoryAutoCleanThreshold { get; set; } = 85;

    // ---- Estúdio de gravação e transmissão
    public int StudioFps { get; set; } = 60;

    /// <summary>0 = tamanho original, 1 = 1080p, 2 = 1440p, 3 = 2160p, 4 = 720p.</summary>
    public int StudioResolution { get; set; }

    /// <summary>Taxa de vídeo em Mbps; 0 = automática.</summary>
    public int StudioBitrateMbps { get; set; }

    public int StudioReplaySeconds { get; set; } = 60;

    public bool StudioReplayBeep { get; set; } = true;

    public bool StudioMp4 { get; set; }

    public bool StudioSystemAudio { get; set; } = true;

    public bool StudioMicAudio { get; set; }

    public double StudioSystemVolume { get; set; } = 1.0;

    public double StudioMicVolume { get; set; } = 1.0;

    public string? StudioMicId { get; set; }

    public string? StudioOutputId { get; set; }

    /// <summary>0 = Twitch, 1 = YouTube, 2 = servidor próprio.</summary>
    public int StudioStreamService { get; set; }

    public string StudioCustomUrl { get; set; } = "rtmp://";

    /// <summary>Placa de captura usada como tela principal do estúdio (nome do dispositivo).</summary>
    public string StudioCaptureCard { get; set; } = "";

    /// <summary>MB Link no PC do jogo: código de pareamento (fica o mesmo, para o PC da live reconectar sozinho), qualidade na rede e o último PC da live.</summary>
    public string? StudioLinkCode { get; set; }

    public int StudioLinkMbps { get; set; } = 40;

    public string? StudioLinkReceiver { get; set; }

    /// <summary>Levar o som da placa de captura para a live, junto com o som do PC e o microfone.</summary>
    public bool StudioCardAudio { get; set; } = true;

    /// <summary>Dispositivo de som da placa de captura (achado pelo nome da placa; o usuário pode trocar).</summary>
    public string? StudioCardAudioId { get; set; }

    /// <summary>Atraso do som da placa em milissegundos (0 a 500), para o som não chegar antes da imagem.</summary>
    public int StudioCardAudioDelayMs { get; set; }

    /// <summary>Modo pronto da live e da gravação: 0 Leve, 1 Equilibrado, 2 Qualidade, 3 Ultra.</summary>
    public int StudioLiveMode { get; set; } = 1;

    public int StudioRecordMode { get; set; } = 1;

    /// <summary>Mostrar os ajustes finos (botão Editar) da live e da gravação.</summary>
    public bool StudioLiveDetails { get; set; }

    public bool StudioRecordDetails { get; set; }

    /// <summary>Grupos de cenas e de fontes fechados na lista do estúdio.</summary>
    public List<string> StudioCollapsedGroups { get; set; } = new();

    /// <summary>Outras plataformas da live ao mesmo tempo (a principal continua em StudioStreamService).</summary>
    public List<StudioExtraStream> StudioExtraStreams { get; set; } = new();

    public bool StudioRememberKey { get; set; }

    /// <summary>Chave de transmissão protegida pelo Windows (DPAPI, só este usuário neste PC). Nunca em texto puro.</summary>
    public string? StudioProtectedKey { get; set; }

    /// <summary>0 = rápido, 1 = equilibrado, 2 = qualidade (esforço do codificador).</summary>
    public int StudioEncoderQuality { get; set; } = 1;

    /// <summary>Qualidade do áudio em kbps (AAC).</summary>
    public int StudioAudioKbps { get; set; } = 160;

    /// <summary>Limite de banda da transmissão em Mbps; 0 = o padrão da plataforma.</summary>
    public int StudioStreamCapMbps { get; set; }

    /// <summary>Envio medido no último teste antes da live (Mbps) e quando foi; o teste repete se passou muito tempo.</summary>
    public double StudioLastUploadMbps { get; set; }

    public DateTime? StudioLastUploadAt { get; set; }

    /// <summary>Testar a internet antes de entrar no ar e ajustar a taxa sozinho.</summary>
    public bool StudioPreLiveTest { get; set; } = true;

    public bool StudioCameraOn { get; set; }

    public string? StudioCameraName { get; set; }

    /// <summary>0 = superior esquerdo, 1 = superior direito, 2 = inferior esquerdo, 3 = inferior direito.</summary>
    public int StudioCameraCorner { get; set; } = 3;

    public int StudioCameraPercent { get; set; } = 22;

    public bool StudioCameraFrame { get; set; } = true;

    /// <summary>Câmeras do estúdio (até três). Substitui as opções de uma câmera só, que ficam apenas para migrar.</summary>
    /// <summary>Altura máxima pedida às câmeras: 2160 = a maior que cada uma entrega (até 4K), 1080 = Full HD, 720 = leve.</summary>
    public int StudioCameraMaxHeight { get; set; } = 2160;

    public List<StudioCameraSetting> StudioCameras { get; set; } = new();

    // ---- cenas (cada cena guarda as suas fontes)
    public List<StudioSceneSetting> StudioScenes { get; set; } = new();

    public int StudioSceneIndex { get; set; }

    /// <summary>Modo estúdio: escolher uma cena só mostra na prévia; ela entra no ar com "Transição".</summary>
    public bool StudioSceneStudioMode { get; set; }

    /// <summary>Trocar de cena sem reiniciar (todas as cenas ficam montadas; pesa um pouco mais).</summary>
    public bool StudioScenesLive { get; set; } = true;

    /// <summary>0 = cortar, 1 = esmaecer.</summary>
    public int StudioSceneTransition { get; set; }

    /// <summary>Mostra a imagem "No ar" (uma cópia pequena do vídeo final) na tela do estúdio.</summary>
    public bool StudioProgramView { get; set; } = true;
    /// <summary>Prévia econômica (30 quadros por segundo) em vez da fluida (no Hz do monitor, até 120).</summary>
    public bool StudioPreviewEconomy { get; set; }
    /// <summary>Logo desenhado pelo programa numa camada própria: tamanho e posição mudam na hora, sem reiniciar a live.</summary>
    public bool StudioLiveOverlay { get; set; } = true;
    /// <summary>Animações e gráficos do programa no Hz do monitor (144, 165...) em vez de 60.</summary>
    public bool MatchMonitorHz { get; set; } = true;
    /// <summary>Ponto do logo (0 = em cima à esquerda ... 8 = embaixo à direita); -1 = ainda no modo antigo (canto + %).</summary>
    public int StudioLogoAnchor { get; set; } = -1;
    /// <summary>Largura do logo em pixels num vídeo de 1920 (cresce ou diminui junto com o vídeo).</summary>
    public int StudioLogoWidthPx { get; set; } = 220;
    public int StudioLogoMarginPx { get; set; } = 24;
    public int StudioLogoOpacity { get; set; } = 100;
    /// <summary>Logo arrastado na prévia: centro em fração do quadro (null = usa o ponto).</summary>
    public double? StudioLogoCenterX { get; set; }
    public double? StudioLogoCenterY { get; set; }

    /// <summary>Limite (minutos) dos comandos comuns do Reparo do Windows; DISM, SFC e CHKDSK nunca são cortados.</summary>
    public int RepairTimeoutMinutes { get; set; } = 15;

    /// <summary>Pastas que a limpeza nunca toca (escolhidas pelo usuário).</summary>
    public List<string> CleanupExcluded { get; set; } = new();

    /// <summary>Pós-formatação em andamento: etapa aberta e o que estava marcado (para continuar depois de reiniciar). Vazio = nada guardado.</summary>
    public int PostInstallStep { get; set; }
    public List<string> PostInstallChosen { get; set; } = new();
    public string PostInstallProfile { get; set; } = "";
    public string PostInstallKit { get; set; } = "";

    /// <summary>Escala da interface (0,9 a 1,5); 1 = tamanho normal.</summary>
    public double UiScale { get; set; } = 1.0;

    /// <summary>Itens do Painel que o usuário mandou ignorar (não aparecem como problema nem tiram nota).</summary>
    public List<string> IgnoredFindings { get; set; } = new();

    /// <summary>Compilação em que o "O que há de novo" já foi mostrado.</summary>
    public string LastWhatsNewBuild { get; set; } = "";

    /// <summary>Compilação em que a pessoa fechou o aviso de versão beta (volta a aparecer quando sai uma versão nova).</summary>
    public string BetaNoticeHiddenBuild { get; set; } = "";

    /// <summary>Chave da API do Pexels (grátis, em pexels.com/api) para a galeria online de papéis de parede. Vazio = galeria online desligada.</summary>
    public string PexelsApiKey { get; set; } = "";

    /// <summary>Último modo de ajuste do papel de parede (0 Preencher, 1 Ajustar, 2 Esticar, 3 Lado a lado, 4 Centralizar, 5 Esticar nos monitores).</summary>
    public int WallpaperFit { get; set; }

    /// <summary>Papel de parede que a pessoa tinha antes do MB trocar (monitor → arquivo), para o botão "Voltar o de antes".</summary>
    public Dictionary<string, string> WallpaperBefore { get; set; } = new();
    public int WallpaperBeforeFit { get; set; }

    /// <summary>Ao clicar no X, esconder na bandeja (ao lado do relógio) em vez de fechar o programa.</summary>
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>A pessoa já escolheu o que o X faz (na pergunta do primeiro X ou em Acessibilidade).</summary>
    public bool CloseChoiceMade { get; set; }

    /// <summary>Mostrar o widget flutuante (barrinha com RAM, CPU, disco e rede) na área de trabalho.</summary>
    public bool WidgetEnabled { get; set; }

    /// <summary>Abrir o MB Extreme com o Windows, direto na bandeja.</summary>
    public bool StartWithWindows { get; set; }
    /// <summary>Já decidiu se abre com o Windows (no instalador, nas opções ou ligado sozinho uma vez): não liga de novo por conta própria.</summary>
    public bool StartWithWindowsDecided { get; set; }
    /// <summary>Escolheu "Pular por enquanto" no login: ao ligar com o Windows, o programa vai direto para perto do relógio.</summary>
    public bool LoginSkipped { get; set; }
    /// <summary>Mensagens do administrador que já apareceram neste PC (as últimas 50).</summary>
    public List<string> MessagesSeen { get; set; } = new();
    /// <summary>Tipos de aviso desligados (nomes de NoticeKind).</summary>
    public List<string> NoticesOff { get; set; } = new();
    /// <summary>Mostrar os avisos também como aviso do Windows (canto da tela).</summary>
    public bool NoticesToast { get; set; } = true;
    public DateTime? LastStartupNotice { get; set; }

    /// <summary>Onde o widget fica: "barra" (na barra de tarefas), "canto" (fixo, por cima das janelas) ou "solto" (na área de trabalho).</summary>
    public string WidgetMode { get; set; } = WidgetLayout.Taskbar;
    /// <summary>Canto do modo fixo: "se", "sd", "ie" ou "id" (superior/inferior, esquerdo/direito).</summary>
    public string WidgetCorner { get; set; } = WidgetLayout.BottomRight;
    /// <summary>Opacidade do widget (1 = sem transparência).</summary>
    public double WidgetOpacity { get; set; } = 0.8;
    /// <summary>O que o widget mostra (chaves de <see cref="WidgetLayout.Items"/>).</summary>
    public List<string> WidgetItems { get; set; } = new() { WidgetLayout.Health, WidgetLayout.Ram, WidgetLayout.Cpu, WidgetLayout.Net };

    /// <summary>Nota da última análise completa do Painel e quando foi, para o widget e o Painel MB mostrarem a mesma nota.</summary>
    public int? LastHealthScore { get; set; }
    public DateTime? LastHealthUtc { get; set; }

    /// <summary>Posição guardada do widget solto (-1 = ainda não movido).</summary>
    public double WidgetX { get; set; } = -1;
    public double WidgetY { get; set; } = -1;

    /// <summary>Animações da interface (desligar deixa tudo instantâneo, para PCs fracos ou quem prefere).</summary>
    public bool Animations { get; set; } = true;

    /// <summary>Efeito cristal: fundo levemente transparente com o desfoque do Windows atrás da janela.</summary>
    public bool GlassEffect { get; set; } = true;

    /// <summary>Atualizar sozinho (baixa em segundo plano e instala quando você mandar ou ao fechar) ou só avisar.</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>Texto da Release instalada por último (aparece no "O que há de novo").</summary>
    public string LastUpdateNotes { get; set; } = "";

    /// <summary>Receber também as compilações de teste (beta). Fora do beta, só as versões estáveis.</summary>
    public bool BetaUpdates { get; set; } = true;

    /// <summary>Avisar quando sair vídeo novo no canal (cartão no canto da tela e faixa no Painel).</summary>
    public bool NotifyNewVideos { get; set; } = true;

    /// <summary>Último vídeo já avisado e o que a pessoa fechou no Painel.</summary>
    public string LastNotifiedVideoId { get; set; } = "";
    public string DismissedVideoId { get; set; } = "";

    /// <summary>Código do canal (UC...) descoberto pelo @ (guardado para não buscar toda vez).</summary>
    public string YouTubeChannelId { get; set; } = "";

    /// <summary>Teste grátis do Pro: quando começou e a data mais adiantada já vista (contra relógio atrasado).</summary>
    public string TrialStartedUtc { get; set; } = "";
    public string TrialLastSeenUtc { get; set; } = "";

    /// <summary>Já mostrou a tela "Seu teste acabou" (uma vez).</summary>
    public bool TrialEndShown { get; set; }

    /// <summary>Último módulo usado em cada área do menu lateral (nome da área → chave do módulo): clicar na área volta nele.</summary>
    public Dictionary<string, string> MenuLast { get; set; } = new();

    /// <summary>Arrumação da tela do estúdio: 0 automática (prévia em cima quando a janela é estreita, como num monitor em pé), 1 lado a lado, 2 prévia em cima.</summary>
    public int StudioLayoutMode { get; set; }

    /// <summary>Largura da coluna de controles (Iniciar, Gravar, Transmitir...) com a prévia ao lado; ajustada arrastando a divisória.</summary>
    public double StudioControlsWidth { get; set; } = 320;

    /// <summary>Altura máxima da prévia lado a lado e com a prévia em cima; ajustadas arrastando a alça de baixo da prévia.</summary>
    public double StudioPreviewHeight { get; set; } = 440;

    public double StudioPreviewHeightStacked { get; set; } = 680;

    // ---- live vertical ao mesmo tempo (Instagram, TikTok, YouTube...)
    public bool StudioVLiveOn { get; set; }

    /// <summary>0 Instagram, 1 TikTok, 2 YouTube, 3 outro servidor.</summary>
    public int StudioVLivePlatform { get; set; }

    public string StudioVLiveUrl { get; set; } = "";

    /// <summary>Chave da live vertical, protegida pelo Windows.</summary>
    public string? StudioVLiveKeyProtected { get; set; }

    /// <summary>Plataforma principal escolhida pelo atalho (0 nenhum, 1 Instagram, 2 TikTok): usa "Outro servidor" com o endereço dela.</summary>
    public int StudioStreamPreset { get; set; }

    // ---- gravação vertical para redes sociais (qualidade própria)
    /// <summary>Destino escolhido (0 Shorts, 1 Reels, 2 TikTok, 3 Máxima); -1 = personalizado.</summary>
    public int StudioVRecTarget { get; set; } = -1;

    /// <summary>Codificador da gravação vertical (nome no FFmpeg); vazio = o do vídeo principal.</summary>
    public string StudioVRecEncoder { get; set; } = "";

    /// <summary>Quadros por segundo do vertical; 0 = os mesmos do vídeo principal.</summary>
    public int StudioVRecFps { get; set; }

    /// <summary>Taxa do vertical em Mbps; 0 = automática.</summary>
    public int StudioVRecMbps { get; set; }

    /// <summary>Qualidade constante: 0 desligada, 1 alta, 2 muito alta, 3 máxima.</summary>
    public int StudioVRecQuality { get; set; }

    /// <summary>Esforço do codificador do vertical; -1 = o do vídeo principal.</summary>
    public int StudioVRecEffort { get; set; } = -1;

    /// <summary>Ao parar, cria um MP4 comum com o índice no começo, pronto para postar.</summary>
    public bool StudioVRecPostMp4 { get; set; } = true;

    /// <summary>Codificador escolhido no estúdio (nome do FFmpeg, ex.: h264_nvenc); vazio = o melhor da placa.</summary>
    public string StudioEncoderName { get; set; } = "";

    /// <summary>Já passou uma vez para o melhor codificador da placa (AV1 quando há); depois disso vale a escolha da pessoa.</summary>
    public bool StudioEncoderBestChosen { get; set; }

    /// <summary>Codificadores que funcionaram no último teste (nomes do FFmpeg), para não testar de novo a cada abertura.</summary>
    public List<string> StudioEncoderCache { get; set; } = new();

    /// <summary>Qual FFmpeg (caminho, tamanho e data) foi testado: se mudar, testa de novo.</summary>
    public string StudioEncoderStamp { get; set; } = "";

    // ---- Pix (QR estático "apoie a live")
    public bool StudioPixOn { get; set; }

    public string StudioPixKey { get; set; } = "";

    public string StudioPixName { get; set; } = "";

    public string StudioPixCity { get; set; } = "";

    /// <summary>Valor fixo em reais; 0 = quem paga escolhe.</summary>
    public decimal StudioPixAmount { get; set; }

    public string StudioPixNote { get; set; } = "Apoie a live";

    public int StudioPixCorner { get; set; } = 2;

    public int StudioPixPercent { get; set; } = 14;

    /// <summary>De quantos em quantos minutos o QR aparece; 0 = fica sempre na tela.</summary>
    public int StudioPixEveryMinutes { get; set; } = 5;

    public int StudioPixShowSeconds { get; set; } = 20;

    // ---- clipes automáticos de lances (pelo som do jogo)
    public bool StudioAutoClip { get; set; }

    /// <summary>0 = baixa, 1 = média, 2 = alta.</summary>
    public int StudioAutoClipSensitivity { get; set; } = 1;

    /// <summary>Quantos segundos esperar depois do lance antes de salvar (para o clipe pegar a comemoração).</summary>
    public int StudioAutoClipAfterSeconds { get; set; } = 6;

    /// <summary>Mostra um aviso pequeno por cima do jogo quando um clipe é salvo (funciona com jogo em janela ou sem bordas).</summary>
    public bool StudioClipToast { get; set; } = true;

    // ---- identidade do canal e camadas (entrada, faixa com o nome, logo)
    public string StudioChannelName { get; set; } = "";

    public string StudioPresenter { get; set; } = "";

    public string StudioTagline { get; set; } = "";

    /// <summary>Logo do canal já copiado para a pasta do programa (PNG).</summary>
    public string? StudioChannelLogo { get; set; }

    /// <summary>0 amarelo, 1 branco, 2 azul, 3 vermelho, 4 verde, 5 roxo.</summary>
    public int StudioChannelTheme { get; set; }

    public bool StudioIntroOn { get; set; }

    public int StudioIntroStart { get; set; } = 1;

    public int StudioIntroSeconds { get; set; } = 8;

    public bool StudioLowerOn { get; set; }

    public int StudioLowerStart { get; set; } = 15;

    /// <summary>De quantos em quantos minutos a faixa volta; 0 = aparece só uma vez.</summary>
    public int StudioLowerEveryMinutes { get; set; } = 10;

    public int StudioLowerSeconds { get; set; } = 8;

    public int StudioLowerCorner { get; set; } = 2;

    public bool StudioLogoOn { get; set; }

    public int StudioLogoCorner { get; set; } = 1;

    public int StudioLogoPercent { get; set; } = 8;

    // ---- filtros da imagem principal
    public double StudioFilterBrightness { get; set; }

    public double StudioFilterContrast { get; set; } = 1;

    public double StudioFilterSaturation { get; set; } = 1;

    public double StudioFilterGamma { get; set; } = 1;

    public double StudioFilterSharpness { get; set; }

    public int StudioFilterDenoise { get; set; }

    public int StudioFilterVignette { get; set; }

    /// <summary>Tratamento da voz do microfone: 0 = natural, 1 = reduzir ruído, 2 = voz de estúdio.</summary>
    public int StudioVoiceEffect { get; set; }

    // tratamento profissional do áudio (ao vivo)
    public bool StudioAudHighPass { get; set; }
    public bool StudioAudGate { get; set; }
    public double StudioAudGateDb { get; set; } = -45;
    public bool StudioAudComp { get; set; }
    public double StudioAudCompDb { get; set; } = -18;
    public double StudioAudCompRatio { get; set; } = 3;
    public double StudioAudMakeupDb { get; set; }
    public bool StudioAudLimiter { get; set; } = true;
    public double StudioAudCeilingDb { get; set; } = -1;

    // ---- Pix com o QR do próprio banco
    public bool StudioPixUseOwn { get; set; }

    public string? StudioPixOwnImage { get; set; }

    // ---- vídeo vertical (Shorts, Reels, TikTok)
    public bool StudioVerticalOn { get; set; }

    public int StudioVerticalFormat { get; set; }

    public bool StudioVerticalSplit { get; set; } = true;

    public int StudioVerticalTopPercent { get; set; } = 55;

    public bool StudioVerticalDivider { get; set; } = true;

    /// <summary>0 = tela, 1 = câmera, 2 = arquivo.</summary>
    public int StudioVerticalTopKind { get; set; }

    public int StudioVerticalTopFit { get; set; } = 1;

    public int StudioVerticalTopFocusX { get; set; } = 50;

    public int StudioVerticalTopFocusY { get; set; } = 50;

    public int StudioVerticalTopZoom { get; set; } = 100;

    public string? StudioVerticalTopSource { get; set; }

    public int StudioVerticalBottomKind { get; set; } = 1;

    public int StudioVerticalBottomFit { get; set; }

    public int StudioVerticalBottomFocusX { get; set; } = 50;

    public int StudioVerticalBottomFocusY { get; set; } = 50;

    public int StudioVerticalBottomZoom { get; set; } = 100;

    public string? StudioVerticalBottomSource { get; set; }

    /// <summary>Gravar também uma cópia vertical, ao mesmo tempo que o vídeo normal.</summary>
    public bool StudioVerticalCopy { get; set; }

    // ---- criador de vídeos curtos (Shorts, Reels)
    public int ShortsFormat { get; set; }

    /// <summary>0 = inteira com fundo desfocado, 1 = preencher, 2 = dividida (jogo em cima e recorte embaixo).</summary>
    public int ShortsMode { get; set; }

    public int ShortsFocus { get; set; } = 50;

    /// <summary>Canto do vídeo que aparece aproximado embaixo: 0 = sup. esquerdo, 1 = sup. direito, 2 = inf. esquerdo, 3 = inf. direito.</summary>
    public int ShortsCorner { get; set; } = 3;

    public int ShortsFps { get; set; } = 30;

    public int ShortsMbps { get; set; } = 12;

    /// <summary>Chave gratuita do SteamGridDB (steamgriddb.com), para achar capas de jogos que não são da Steam.</summary>
    public string SteamGridDbKey { get; set; } = "";

    // ---- legendas automáticas ao vivo
    public bool StudioCaptionOn { get; set; }

    /// <summary>0 = microfone, 1 = som do PC.</summary>
    public int StudioCaptionSource { get; set; }

    /// <summary>0 = pequena, 1 = média, 2 = grande.</summary>
    public int StudioCaptionSizeIndex { get; set; } = 1;

    public int StudioCaptionPosition { get; set; }

    public int StudioCaptionColor { get; set; }

    public bool StudioCaptionUpper { get; set; } = true;

    // ---- ranking anônimo (só com consentimento)
    public bool RankingOptIn { get; set; }

    /// <summary>Código aleatório da instalação para o ranking. Nasce quando a pessoa aceita e é trocado ao apagar os dados.</summary>
    public string RankingInstallId { get; set; } = "";

    // ---- chat
    public bool StudioChatAuto { get; set; } = true;

    // ---- estatísticas da transmissão (espectadores, visualizações...)
    public bool StudioStatsOn { get; set; } = true;

    /// <summary>Chave de API do YouTube (do Google Cloud do próprio usuário), protegida pelo Windows. Nunca em texto puro.</summary>
    public string? StudioYouTubeKeyProtected { get; set; }

    public string StudioTwitchClientId { get; set; } = "";

    // ---- envio de vídeos para o YouTube (projeto do Google Cloud da própria pessoa)
    public string StudioYtClientId { get; set; } = "";

    public string? StudioYtSecretProtected { get; set; }

    /// <summary>Token de renovação do Google, protegido pelo Windows (só este usuário lê).</summary>
    public string? StudioYtRefreshProtected { get; set; }

    /// <summary>0 = privado, 1 = não listado, 2 = público.</summary>
    public int StudioYtPrivacy { get; set; }

    /// <summary>Segredo do aplicativo da Twitch do próprio usuário, protegido pelo Windows.</summary>
    public string? StudioTwitchSecretProtected { get; set; }

    /// <summary>Canal da Twitch ou código da transmissão do YouTube, para abrir o chat.</summary>
    public string StudioChatId { get; set; } = "";

    /// <summary>Atalhos do estúdio ("CtrlShift+F9"); vazio = desligado.</summary>
    public string StudioHotkeySave { get; set; } = "CtrlShift+F9";

    public string StudioHotkeyRecord { get; set; } = "CtrlShift+F10";

    public string StudioHotkeyStream { get; set; } = "CtrlShift+F11";

    /// <summary>ID de suporte remoto deste PC (9 dígitos) e o segredo que autentica a conexão, protegido pelo Windows.</summary>
    public string? RemoteId { get; set; }

    public string? RemoteProtectedSecret { get; set; }

    /// <summary>Ficar disponível para suporte sempre que o MB Extreme estiver aberto (cada acesso ainda exige o seu aceite).</summary>
    public bool RemoteAutoListen { get; set; } = true;

    /// <summary>Exigir também a senha da sessão (mais seguro). Desligado: basta o ID, o aceite e a conferência do código de segurança.</summary>
    public bool RemoteRequirePassword { get; set; }

    public bool RemoteShareAudio { get; set; } = true;

    public List<RemoteRecentEntry> RemoteRecent { get; set; } = new();

    /// <summary>Caminho do OpenRGB.exe (iluminação RGB). Vazio: procura nos lugares comuns.</summary>
    public string OpenRgbPath { get; set; } = "";

    /// <summary>Alerta de temperatura no Monitor em tempo real (°C). 0 = desligado.</summary>
    public int TemperatureAlertC { get; set; }

    /// <summary>Enviar resumos anônimos das sessões de jogo (jogo, faixa de hardware e resultado). Desligado por padrão.</summary>
    public bool ShareAnonymousStats { get; set; }

    /// <summary>Meta de FPS usada no relatório de gargalos.</summary>
    public int BottleneckTargetFps { get; set; } = 60;

    private static AppSettings? _restoring;

    /// <summary>Grava as configurações restauradas e trava as gravações até o programa reiniciar.</summary>
    public static void SaveRestoredAndFreeze(AppSettings restored)
    {
        _restoring = restored;
        Frozen = true;
        restored.Save();
    }

    public static string FolderPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme");

    private static string FilePath => Path.Combine(FolderPath, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Arquivo corrompido ou inacessível: começar com os padrões.
        }

        return new AppSettings();
    }

    /// <summary>Depois de restaurar um backup, o programa reinicia: nada mais grava por cima do arquivo restaurado.</summary>
    public static bool Frozen { get; set; }

    public void Save()
    {
        if (Frozen && !ReferenceEquals(this, _restoring)) return;
        try
        {
            Directory.CreateDirectory(FolderPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem permissão para gravar: as configurações valem só nesta sessão.
        }
    }
}

public sealed class RemoteRecentEntry
{
    public string Id { get; set; } = "";
    public DateTime LastUsed { get; set; }
}

/// <summary>Uma câmera do estúdio guardada nas configurações.</summary>
public sealed class StudioCameraSetting
{
    public string? Name { get; set; }

    /// <summary>0 = superior esquerdo, 1 = superior direito, 2 = inferior esquerdo, 3 = inferior direito.</summary>
    public int Corner { get; set; } = 3;

    public int Percent { get; set; } = 22;

    public bool Frame { get; set; } = true;

    /// <summary>0 original, 1 natural, 2 vívida, 3 cinema, 4 nítida (os mesmos ajustes da imagem principal).</summary>
    public int Preset { get; set; }

    public bool Mirror { get; set; }

    /// <summary>Ligada: aparece no vídeo. Desligada: fica na lista, mas não é aberta.</summary>
    public bool On { get; set; } = true;
}

/// <summary>O que pode aparecer numa cena do estúdio.</summary>
public enum StudioSceneItemKind
{
    /// <summary>A tela ou a janela capturada (o fundo da cena).</summary>
    Capture,
    Camera,
    Pix,
    Intro,
    LowerThird,
    Logo,
}

/// <summary>Uma fonte dentro de uma cena: o tipo, qual câmera (quando é câmera), se está oculta (olho) e se está travada (cadeado).</summary>
public sealed class StudioSceneItem
{
    public StudioSceneItemKind Kind { get; set; }

    /// <summary>Nome da câmera (só para <see cref="StudioSceneItemKind.Camera"/>).</summary>
    public string? Camera { get; set; }

    public bool Hidden { get; set; }

    public bool Locked { get; set; }

    /// <summary>
    /// Só para a captura: 0 = a escolha de baixo da prévia, 1 = uma tela, 2 = uma janela (recorte da tela, bom para jogos), 3 = uma janela pelo
    /// conteúdo (GDI), 4 = placa de captura (console ou outro PC pelo HDMI).
    /// </summary>
    public int CaptureMode { get; set; }

    /// <summary>PC do jogo pela rede (CaptureMode 5, MB Link): nome, endereço, código e o tamanho da imagem que ele manda.</summary>
    public string? LinkHost { get; set; }

    public string? LinkIp { get; set; }

    public string? LinkCode { get; set; }

    public int LinkWidth { get; set; } = 1920;

    public int LinkHeight { get; set; } = 1080;

    /// <summary>Placa de captura da cena (CaptureMode 4): o nome do dispositivo de vídeo no Windows.</summary>
    public string? Card { get; set; }

    /// <summary>Resolução e quadros escolhidos para a placa ("3840x2160@60"); vazio = o maior que a placa oferece.</summary>
    public string? CardMode { get; set; }

    /// <summary>Tela escolhida (CaptureMode 1).</summary>
    public int Display { get; set; }

    /// <summary>Programa da janela escolhida (CaptureMode 2 e 3): é por ele que a janela é achada de novo.</summary>
    public string? WindowProcess { get; set; }

    /// <summary>Título da janela quando foi escolhida (ajuda a achar a certa quando o programa tem várias).</summary>
    public string? WindowTitle { get; set; }
}

/// <summary>Uma cena guardada: o nome e as fontes dela, na ordem da lista.</summary>
public sealed class StudioSceneSetting
{
    public string Name { get; set; } = "Cena";

    /// <summary>Grupo (pasta) da cena na lista; vazio = sem grupo.</summary>
    public string Group { get; set; } = "";

    public List<StudioSceneItem> Items { get; set; } = new();
}

/// <summary>Uma plataforma a mais na live: serviço, endereço (servidor próprio ou Kick) e a chave protegida pelo Windows.</summary>
public sealed class StudioExtraStream
{
    public int Service { get; set; }

    public string Url { get; set; } = "";

    public string? ProtectedKey { get; set; }

    /// <summary>"kick", "custom" ou o nome do serviço: o cartão marcado na tela.</summary>
    public string Card { get; set; } = "";
}

/// <summary>Uma medição guardada do Analisador do controle.</summary>
public sealed class PadMeasureRecord
{
    public DateTime When { get; set; }
    public double RateHz { get; set; }
    public double AverageMs { get; set; }
    public double JitterMs { get; set; }
    public double WorstMs { get; set; }
    public int Spikes { get; set; }
    public int Lost { get; set; }
    public List<double> Gaps { get; set; } = new();
}
