namespace MBExtreme.UI;

/// <summary>Um atalho dentro de um módulo (abre uma página).</summary>
/// <summary>Section: título do subgrupo dentro do módulo (vazio = sem subgrupo).</summary>
internal sealed record Tile(string Key, string Title, string Description, string Icon, string Section = "");

/// <summary>Um módulo do menu lateral. Ao clicar, mostra os atalhos dele.</summary>
internal sealed record Module(string Key, string Title, string Subtitle, string Icon, IReadOnlyList<Tile> Tiles);

/// <summary>Um item do menu lateral.</summary>
/// <paramref name="Group"/>: título pequeno que aparece acima do primeiro item do grupo (vazio = sem título).
internal sealed record SideItem(string Key, string Title, string Icon, string Group = "");

/// <summary>Uma seção do menu lateral (título em maiúsculas; vazio = sem título).</summary>
internal sealed record SideSection(string Header, IReadOnlyList<SideItem> Items);

/// <summary>Uma área do trilho do menu: ícone e nome curto no trilho, nome inteiro no alto da coluna e os módulos dela.</summary>
internal sealed record MenuArea(string Title, string Short, string Icon, IReadOnlyList<SideItem> Items);

internal static class NavigationMap
{
    // Ícones: fonte "Segoe MDL2 Assets", que já vem no Windows 10 e 11.
    public static IReadOnlyList<Module> Modules { get; } = new Module[]
    {
        new("opt", "Otimização", "Deixe o computador mais rápido e leve: limpeza, desempenho, jogos e rede.", "\uE945", new Tile[]
        {
            new("diagnose", "Painel inteligente", "Analisa o PC sem mudar nada e corrige só o que você escolher.", "\uE9D9", "Diagnóstico"),
            new("postinstall", "Pós-formatação", "Prepara um Windows recém-instalado: perfis Leve, Equilibrado e Extremo.", "\uE7E8", "Diagnóstico"),
            new("cleanup", "Limpeza", "Procura lixo, temporários, cache e libera memória.", "\uE74D", "Limpeza e espaço"),
            new("weekly", "Limpeza semanal", "Limpeza automática todo domingo, sem abrir janela.", "\uE74D", "Limpeza e espaço"),
            new("memory", "Memória", "Uso, pentes, quem ocupa a RAM e limpeza automática.", "\uE950", "Limpeza e espaço"),
            new("tweaks-storage", "Ajustes de armazenamento", "TRIM, hibernação, último acesso e nomes 8.3.", "\uEDA2", "Limpeza e espaço"),
            new("profiles", "Perfis", "Jogo, Competitivo e PC fraco em um clique.", "\uE945", "Desempenho"),
            new("startup", "Inicialização", "Programas que abrem junto com o Windows.", "\uE7E8", "Desempenho"),
            new("tweaks-all", "Otimizações", "Todos os ajustes do Windows num lugar só, com selos de risco e volta pela Central Desfazer.", "\uE945", "Desempenho"),
            new("tweaks-perf", "Desempenho", "Prioridade de CPU, energia e serviços.", "\uE9D9", "Desempenho"),
            new("visual", "Efeitos visuais", "Transparência e animações do Windows.", "\uE713", "Desempenho"),
            new("gamesettings", "Jogos e energia", "Modo de Jogo do Windows, agendamento de GPU e plano de energia.", "\uE713", "Jogos"),
            new("tweaks-game", "Ajustes para jogos", "Prioridade, gravação em segundo plano, energia e mais.", "\uE9D9", "Jogos"),
            new("latency", "Diagnóstico de latência", "Acha o driver que causa micro-travadas.", "\uE9D9", "Jogos"),
            new("netcenter", "Central de Rede", "Diagnóstico completo, rotas, Wi-Fi, DNS, rede local, conflitos de IP e reparação segura.", "\uE968", "Rede"),
            new("dns", "DNS", "Teste e escolha o servidor mais rápido.", "\uE774", "Rede"),
            new("net-tweaks", "Otimizações de rede", "Ajustes do Windows para a rede.", "\uE713", "Rede"),
        }),
        new("games", "Jogos", "Sua biblioteca, o Modo Jogo e o que limita o seu FPS.", "\uE7FC", new Tile[]
        {
            new("gamelibrary", "Biblioteca de jogos", "Todos os jogos do PC, já otimizados: é só jogar.", "\uE7FC", ""),
            new("gameboost", "Modo Jogo", "Prepara o PC quando um jogo abre.", "\uE7FC", ""),
            new("gameadvisor", "Assistente de jogo", "Configurações ideais para o seu hardware.", "\uE770", ""),
            new("bottleneck", "Monitor de gargalos", "O que limita o seu FPS: placa, processador, memória, disco ou calor.", "\uE9D9", ""),
        }),
        new("studio", "Gravação e transmissão", "Grave a tela, transmita ao vivo, salve replays e crie vídeos curtos.", "\uE714", new Tile[]
        {
            new("record", "Gravação e transmissão", "Grave, transmita ao vivo e salve replays, com áudio, câmera e escolha de janela.", "\uE714", ""),
            new("shorts", "Vídeos curtos (Shorts e Reels)", "Corte um vídeo longo em vários vídeos verticais, na mão ou pelos momentos mais fortes.", "\uE8B2", ""),
        }),
        new("test", "Testes e hardware", "Meça o PC, veja sensores e as peças, a BIOS e a rede.", "\uE9D9", new Tile[]
        {
            new("gamefps", "Jogo (FPS)", "Mede um jogo: FPS, 1% pior, gráfico de tempo de quadro, engasgos e sensores.", "\uE7FC", "Medir desempenho"),
            new("bench", "Benchmark do PC", "CPU, memória, disco e GPU em 3D.", "\uE9D9", "Medir desempenho"),
            new("stress", "Teste de estresse", "CPU, memória e GPU 3D com monitoramento ao vivo, erros e relatório.", "\uE7BA", "Medir desempenho"),
            new("compare", "Antes e depois", "Mede o efeito real de cada mudança.", "\uE9D9", "Medir desempenho"),
            new("fps", "Painel de FPS sobre o jogo", "Overlay com FPS, temperatura e uso.", "\uE9D9", "Medir desempenho"),
            new("speedtest", "Teste de internet", "Download, upload, latência e variação com várias conexões, e o histórico.", "\uE774", "Rede"),
            new("netanalyzer", "Analisador de rede", "Ping, TCPing, MTR e jitter.", "\uE9D9", "Rede"),
            new("periphtest", "Teste de periféricos", "Teclado, mouse (taxa e clique duplo), tela, som, microfone e webcam.", "\uE765", "Periféricos"),
            new("padcalib", "Calibrar controle", "Corrige o drift do DualSense e do DualShock 4 gravando a calibração no controle, com laudo para o cliente.", "\uE7FC", "Periféricos"),
            new("wifi", "Diagnóstico de Wi-Fi", "Sinal, banda e dicas.", "\uE774", "Rede"),
            new("sysinfo", "Resumo do PC", "Estilo CPU-Z, GPU-Z e AIDA.", "\uE770", "Informações e sensores"),
            new("cpu-detail", "Processador", "Uso, temperatura, velocidade e energia, por núcleo.", "\uE950", "Informações e sensores"),
            new("energy", "Consumo de energia", "Quanto o PC gastou de energia na semana e no mês, em kWh e em reais.", "\uE945", "Informações e sensores"),
            new("gpu-detail", "Placa de vídeo", "Uso, temperatura, velocidade, energia e memória de vídeo.", "\uE7F4", "Informações e sensores"),
            new("disks", "Meus discos", "Saúde, espaço e velocidade de cada disco.", "\uEDA2", "Informações e sensores"),
            new("removable", "Pendrives e HDs externos", "Espaço e remoção segura.", "\uE88E", "Informações e sensores"),
            new("monitor", "Monitor em tempo real", "Clock, uso, tensões e temperaturas.", "\uE9D9", "Informações e sensores"),
            new("fans", "Ventoinhas e refrigeração", "Velocidade das ventoinhas, bomba e cooler, com curva por temperatura.", "\uE9CA", "Informações e sensores"),
            new("rgb", "Iluminação RGB", "Cores dos LEDs RGB e ARGB do PC (via OpenRGB).", "\uE790", "Informações e sensores"),
            new("hardware", "Meu hardware", "O que melhorar: memória, Windows, BIOS e mais.", "\uE950", "Hardware e BIOS"),
            new("win11", "Windows 11", "Confere se o PC atende aos requisitos do Windows 11 e o que falta.", "\uE770", "Hardware e BIOS"),
            new("bios", "BIOS e atualizações", "Versão da BIOS e onde achar a mais nova.", "\uE896", "Hardware e BIOS"),
            new("recipe", "Receita de BIOS", "XMP/EXPO, Resizable BAR e PBO para o seu PC.", "\uE713", "Hardware e BIOS"),
            new("bios-tune", "Otimização de BIOS", "Plano de BIOS pelo seu hardware: EXPO/XMP, Resizable BAR, PBO/Curve Optimizer, undervolt e temperatura.", "\uE950", "Hardware e BIOS"),
        }),
        new("win", "Windows", "Sistema, discos, dispositivos, ferramentas, drivers e programas.", "\uE713", new Tile[]
        {
            new("privacy", "Privacidade", "Anúncios, histórico, Copilot e SmartScreen.", "\uE72E", "Sistema e segurança"),
            new("service", "Atendimento técnico", "Comece o atendimento, melhore o PC do cliente e finalize: empresas, visitas e selo.", "\uE90F", "Sistema e segurança"),
            new("debloat", "Aplicativos do Windows", "Remova apps do Windows que você não usa.", "\uE74D", "Sistema e segurança"),
            new("boot", "Inicialização e boot", "Como o Windows liga e desliga.", "\uE7E8", "Sistema e segurança"),
            new("periph", "Periféricos", "Mouse e teclado.", "\uE765", "Sistema e segurança"),
            new("security", "Segurança", "Antivírus, firewall e controle de contas.", "\uE72E", "Sistema e segurança"),
            new("restorepoints", "Pontos de restauração", "Veja, crie, apague e volte o Windows para um ponto de restauração.", "\uE81C", "Sistema e segurança"),
            new("formatbackup", "Backup para formatar", "Salva drivers e redes Wi-Fi antes de formatar e devolve tudo depois.", "\uE74E", "Sistema e segurança"),
            new("iso-create", "Criar ISO personalizada", "Gera a sua ISO do Windows a partir da oficial: edição, instalação automática, sem apps inúteis, drivers e kit de programas.", "\uE958", "Sistema e segurança"),
            new("reinstall", "Reinstalar sem pendrive", "Abre o instalador do Windows no próximo reinício usando uma partição auxiliar no próprio disco.", "\uE777", "Sistema e segurança"),
            new("undo", "Central Desfazer", "Histórico de tudo que o programa mudou, com volta ao valor original.", "\uE7A7", "Sistema e segurança"),
            new("diskmgr", "Gerenciador de discos", "Crie, formate, divida e organize partições; troque letras e prepare discos novos.", "\uEDA2", "Discos e dispositivos"),
            new("repair", "Reparo do Windows", "SFC, DISM, CHKDSK e correções de Windows Update, loja e rede.", "\uE90F", "Discos e dispositivos"),
            new("devices", "Dispositivos conectados", "Lista de USB e de todo o hardware.", "\uE88E", "Discos e dispositivos"),
            new("fakecheck", "Pendrive original?", "Descobre se um pendrive ou cartão tem a capacidade falsa (escreve e confere o espaço livre).", "\uE88E", "Discos e dispositivos"),
            new("ghosts", "Cache de portas USB", "Remove registros de USB que não existem mais.", "\uE74D", "Discos e dispositivos"),
            new("uninstaller", "Desinstalador", "Programas instalados e aplicativos do Windows: remova vários de uma vez.", "\uE74D", "Drivers e programas"),
            new("software", "Drivers e programas", "Atualize drivers e programas, instale ferramentas e remova o driver de vídeo, tudo num lugar só.", "\uE896", "Drivers e programas"),
            new("processes", "Processos", "Quem usa memória e processador, com encerramento seguro.", "\uE9D9", "Ferramentas"),
            new("overlay-setup", "Contador na tela do jogo", "FPS, 1% e 0,1% pior, gráfico e sensores por cima do jogo (estilo RivaTuner).", "\uE7F4", "Ferramentas"),
            new("proc-profiles", "Processos e inicialização", "Exame automático e perfis de um clique: Gamer, Turbo, Trabalho, Notebook e Streamer.", "\uE7E8", "Ferramentas"),
            new("diskmap", "Mapa do disco", "Mapa colorido de quais pastas e arquivos estão enchendo o disco.", "\uE8B7", "Ferramentas"),
            new("largefiles", "Arquivos grandes", "Ache o que está ocupando espaço.", "\uE8B7", "Ferramentas"),
            new("registry", "Limpeza de registro", "Programas fantasma, inicialização quebrada e chaves vazias, com cópia antes e Desfazer.", "\uE74C", "Ferramentas"),
            new("duplicates", "Arquivos duplicados", "Cópias idênticas e espaço recuperável.", "\uE8C8", "Ferramentas"),
            new("cleanextras", "Pastas vazias e atalhos inválidos", "Limpeza de lixo que sobra no perfil.", "\uE74D", "Ferramentas"),
            new("shredder", "Destruir arquivos", "Apaga de forma definitiva, sem recuperação.", "\uE74D", "Ferramentas"),
            new("autoshutdown", "Desligamento automático", "Desliga ou reinicia o PC no horário.", "\uE7E8", "Ferramentas"),
        }),
        new("sup", "Suporte", "Ajuda do suporte da MB InfoArte por acesso remoto.", "\uE8F2", new Tile[]
        {
            new("a11y", "Acessibilidade e tamanho", "Interface maior ou menor, teclado e Narrador.", "\uE776", ""),
            new("social", "Nossas redes", "Canal, redes sociais, ofertas e parceiros com cupom.", "\uE716", ""),
            new("suggest", "Sugestões", "Mande uma ideia, avise de um problema ou elogie.", "\uE8BD", ""),
            new("about", "Sobre", "Versão, novidades, como o programa protege o seu PC e créditos.", "\uE946", ""),
            new("support", "Suporte e acesso remoto", "Passe o seu ID ao técnico ou digite o ID de outro PC para ajudar (tela, mouse, teclado e som), fale com o suporte e envie o relatório.", "\uE8F2", ""),
        }),
        new("lic", "Licença", "Plano, ativação e conta.", "\uE8D7", new Tile[]
        {
            new("license", "Licença e conta", "Entre com a conta do site para ativar o seu plano.", "\uE8D7", ""),
        }),
    };

    /// <summary>
    /// Menu lateral: Painel e Ao vivo no topo, os módulos em grupos com título (grupos e itens em ordem alfabética), depois Suporte,
    /// Redes sociais e Sobre e, no pé, a Conta (com as telas do administrador).
    /// Módulos com várias ferramentas abrem uma tela de abas (veja <see cref="Hubs"/>).
    /// </summary>
    public static IReadOnlyList<SideSection> Sidebar { get; } = new SideSection[]
    {
        // fixos no topo: a saúde do PC e os números ao vivo
        new("", new SideItem[]
        {
            new("home", "Painel", "\uE80F"),
            new("live", "Ao vivo", "\uE9D9"),
        }),
        // grupos com título, em ordem alfabética (e os itens de dentro também); cada um abre e fecha pelo título
        new("Criar conteúdo", new SideItem[]
        {
            new("shorts", "Editor de Vídeos", "\uE8B2"),
            new("record", "Gravação e Lives", "\uE714"),
        }),
        new("Internet e proteção", new SideItem[]
        {
            new("netcenter", "Central de Rede", "\uE968"),
            new("hub-seguranca", "Segurança", "\uE72E"),
        }),
        new("Jogos", new SideItem[]
        {
            // ordem pedida pelo dono (exceção à ordem alfabética): a Biblioteca é a porta de entrada
            new("hub-games", "Biblioteca de Jogos", "\uE8F1"),
            new("hub-control", "Controle", "\uE7FC"),
            new("bench", "Benchmark", "\uEC4A"),
        }),
        new("Manutenção", new SideItem[]
        {
            // onze itens: separados por títulos pequenos; grupos e itens em ordem alfabética, com o Técnico sozinho no fim para achar rápido
            new("hub-disks", "Discos", "\uEDA2", "Cuidar do PC"),
            new("hub-drivers", "Drivers e BIOS", "\uE896", "Cuidar do PC"),
            new("memory", "Memória", "\uE950", "Cuidar do PC"),
            new("hub-otimizar", "Otimizar", "\uE945", "Cuidar do PC"),
            new("formatbackup", "Backup para formatar", "\uE74E", "Formatação"),
            new("iso-create", "Criar ISO", "\uE958", "Formatação"),
            new("postinstall", "Pós-Formatação", "\uE777", "Formatação"),
            new("reinstall", "Reinstalar sem pendrive", "\uE7E8", "Formatação"),
            new("debloat", "Aplicativos do Windows", "\uECAA", "Programas"),
            new("programs", "Programas", "\uE71D", "Programas"),
            new("service", "Atendimento técnico", "\uE90F", "Técnico"),
        }),
        new("Meu PC", new SideItem[]
        {
            // ordem pedida pelo dono: primeiro o que o PC é, depois o que está ligado nele e o visual
            new("sysinfo", "Resumo do PC", "\uE7F8"),
            new("hardware", "Componentes", "\uE950"),
            new("monitor-hz", "Monitor e Hz", "\uE7F4"),
            new("win11", "Windows", "\uE713"),
            new("hub-perif", "Periféricos", "\uE765"),
            new("wallpaper", "Papel de parede", "\uE771"),
            new("rgb", "Iluminação RGB", "\uE790"),
            new("fans", "Fans e controladora", "\uE9CA"),
        }),
        // direto no trilho, logo abaixo das áreas (ordem pedida pelo dono)
        new(Links, new SideItem[]
        {
            new("support", "Suporte", "\uE8F2"),
            new("social", "Redes sociais", "\uE716"),
            new("hub-sobre", "Sobre", "\uE946"),
        }),
        // abre pelo botão Conta, no pé do trilho. As telas "adm-" só aparecem para a conta de administrador
        new("Conta", new SideItem[]
        {
            new("license", "Conta e plano", "\uE77B"),
            new("adm-service", "Atendimentos", "\uE823", "Atendimento"),
            new("adm-pcs", "Computadores", "\uE7F4", "Atendimento"),
            new("adm-notices", "Notificações", "\uEA8F", "Atendimento"),
            new("adm-feedback", "Avaliações", "\uE734", "Clientes"),
            new("adm-keys", "Chaves de licença", "\uE8D7", "Clientes"),
            new("adm-customers", "Clientes", "\uE716", "Clientes"),
            new("adm-messages", "Mensagens", "\uE8BD", "Clientes"),
            new("adm-affiliates", "Afiliados e Pix", "\uE8C7", "Dinheiro"),
            new("adm-sponsors", "Patrocinadores", "\uE789", "Dinheiro"),
            new("adm-overview", "Visão geral", "\uE9D9", "Dinheiro"),
            new("adm-games", "Perfis de jogos", "\uE7FC", "Programa"),
            new("adm-settings", "Produtos e ajustes", "\uE713", "Programa"),
        }),
    };

    /// <summary>Nome da seção cujos itens ficam direto no trilho, sem coluna.</summary>
    private const string Links = "Links";

    /// <summary>Suporte, Redes sociais e Sobre: um embaixo do outro no trilho, depois das áreas.</summary>
    public static IReadOnlyList<SideItem> RailLinks { get; } = Sidebar.Single(s => s.Header == Links).Items;

    /// <summary>Tela só do administrador? (o servidor confere a conta em cada chamada)</summary>
    public static bool IsAdmin(string key) => key.StartsWith("adm-", StringComparison.Ordinal);

    /// <summary>
    /// As áreas do menu, na ordem de cima para baixo (Painel e Ao vivo ficam antes, direto no trilho). A última é a Conta, no pé do trilho.
    /// </summary>
    public static IReadOnlyList<MenuArea> Areas { get; } = Sidebar.Skip(1).Where(s => s.Header != Links).Select(s => s.Header switch
    {
        "Criar conteúdo" => new MenuArea(s.Header, "Criar", "\uE714", s.Items),
        "Internet e proteção" => new MenuArea(s.Header, "Internet", "\uE774", s.Items),
        "Jogos" => new MenuArea(s.Header, "Jogos", "\uE7FC", s.Items),
        "Manutenção" => new MenuArea(s.Header, "Manutenção", "\uE90F", s.Items),
        "Meu PC" => new MenuArea(s.Header, "Meu PC", "\uE7F8", s.Items),
        _ => new MenuArea("Minha conta", "Conta", "\uE77B", s.Items),
    }).ToList();

    /// <summary>A área onde o módulo fica (null para Painel, Ao vivo e telas fora do menu).</summary>
    public static MenuArea? AreaOf(string? sideKey) => Areas.FirstOrDefault(a => a.Items.Any(i => i.Key == sideKey));

    /// <summary>
    /// Telas que juntam várias ferramentas em abas (chave da tela → abas em ordem). Abrir uma ferramenta que está numa delas
    /// (pelo Painel, pela busca, por um atalho) abre a tela com a aba certa e destaca o item no menu. Uma aba pode ser outra
    /// tela de abas (ex.: Otimizar › Limpeza › Memória).
    /// </summary>
    public static IReadOnlyDictionary<string, (string Title, string Key)[]> Hubs { get; } = new Dictionary<string, (string, string)[]>
    {
        ["programs"] = new[] { ("Instalar", "programs-install"), ("Atualizar", "programs-installed"), ("Desinstalador", "uninstaller") },
        ["hub-control"] = new[]
        {
            // na ordem do uso, escolhida pelo dono; o resto do Controle fica recuado no menu lateral (PadSections)
            ("Meu controle", "mbc-overview"), ("Emulação", "mbc-emu"), ("Calibrador", "padcalib"), ("Luz", "mbc-light"), ("Ajustes finos", "mbc-tune"),
        },
        ["hub-perif"] = new[]
        {
            ("Teste de periféricos", "periphtest"), ("Limpar cache de USB", "ghosts"), ("Dispositivos conectados", "devices"),
            ("Pendrives e HDs externos", "removable"), ("Pendrive original?", "fakecheck"),
        },
        ["hub-otimizar"] = new[]
        {
            // Discos, Drivers e BIOS, Memória e Rede viraram módulos próprios no menu (a Rede é a Central de Rede)
            ("Processos e inicialização", "hub-startup"), ("Limpeza", "hub-clean"), ("Otimizações", "tweaks-all"), ("Reparo do Windows", "repair"),
        },
        ["hub-startup"] = new[] { ("Otimizar", "proc-profiles"), ("Programas da inicialização", "startup"), ("Processos abertos", "processes"), ("Serviços", "services") },
        ["hub-clean"] = new[] { ("Limpeza", "cleanup"), ("Registro", "registry"), ("Arquivos duplicados", "duplicates") },
        // Discos: Meus discos primeiro (saúde, espaço e velocidade juntos) e o resto em ordem alfabética
        ["hub-disks"] = new[]
        {
            ("Meus discos", "disks"), ("Ajustes", "tweaks-storage"), ("O que ocupa espaço", "hub-disk-space"), ("Partições", "diskmgr"),
        },
        // "O que ocupa espaço": a lista dos maiores arquivos e o mapa das pastas
        ["hub-disk-space"] = new[] { ("Arquivos grandes", "largefiles"), ("Mapa do disco", "diskmap") },
        ["hub-drivers"] = new[]
        {
            ("Atualizar drivers", "drivers"), ("BIOS e atualizações", "bios"), ("Otimização da BIOS", "bios-tune"), ("Receita de BIOS", "recipe"), ("Remover drivers", "driver-removal"),
        },
        ["hub-seguranca"] = new[] { ("Proteção do Windows", "security"), ("Pontos de restauração", "restorepoints"), ("Central Desfazer", "undo") },
        ["hub-sobre"] = new[] { ("Sobre", "about"), ("Sugestões", "suggest") },
        // Biblioteca de Jogos: quatro abas na ordem do uso. O Assistente, a latência e Jogos e energia abrem de dentro de Ajustes.
        // As telas continuam também nos grupos Otimizar e Testes e hardware do Painel, para quem procura por lá.
        ["hub-games"] = new[] { ("Ajustes", "tweaks-game"), ("Modo Jogo", "gameboost"), ("Meus jogos", "gamelibrary"), ("Desempenho", "gamefps") },
    };

    /// <summary>
    /// Ícone (Segoe MDL2 Assets) e uma linha curta do que cada ferramenta das telas de abas faz, para a barra de ferramentas do módulo
    /// e as abas internas. Toda aba de <see cref="Hubs"/> tem que estar aqui (o teste confere).
    /// </summary>
    public static IReadOnlyDictionary<string, (string Icon, string Hint)> TabInfo { get; } = new Dictionary<string, (string, string)>
    {
        ["programs-install"] = ("\uE896", "kits e programas"), ["programs-installed"] = ("\uE777", "versões novas"), ["uninstaller"] = ("\uE74D", "remover e limpar restos"),
        ["mbc-overview"] = ("\uE7FC", "bateria e PC pronto"), ["padcalib"] = ("\uE9D9", "analógicos e gatilhos"), ["mbc-emu"] = ("\uE7FC", "Xbox, PS4 e PS5"), ["mbc-kbm"] = ("\uE765", "jogar no teclado e mouse"),
        ["mouse-aim"] = ("\uE765", "sensibilidade e curva"), ["mbc-light"] = ("\uE945", "LED e vibração"), ["mbc-tune"] = ("\uE713", "mira, botões e jogo"),
        ["mbc-perf"] = ("\uE9D9", "latência, USB e 1000 Hz"), ["pad-analyzer"] = ("\uE9D9", "cabo × Bluetooth"), ["usb-ports"] = ("\uE88E", "a melhor porta"),
        ["pad-competitive"] = ("\uE945", "futebol e corrida"), ["pad-overclock"] = ("\uE7FC", "DualSense e DS4"),
        ["periphtest"] = ("\uE765", "teclado, mouse, som e câmera"), ["ghosts"] = ("\uE88E", "registros de USB antigos"), ["devices"] = ("\uE88E", "tudo que está ligado"), ["removable"] = ("\uEDA2", "pendrives e HDs"), ["fakecheck"] = ("\uE9D9", "capacidade falsa?"),
        ["hub-startup"] = ("\uE7E8", "inicialização e serviços"), ["hub-clean"] = ("\uE74D", "lixo, memória e registro"), ["tweaks-all"] = ("\uE713", "ajustes do Windows"), ["hub-disks"] = ("\uEDA2", "saúde, espaço e partições"),
        ["drivers"] = ("\uE896", "atualizar e limpar"), ["bios-tune"] = ("\uE950", "ajustes e guia"), ["speedtest"] = ("\uE9D9", "velocidade e ping"), ["repair"] = ("\uE90F", "SFC, DISM e CHKDSK"),
        ["proc-profiles"] = ("\uE945", "perfis de um clique"), ["startup"] = ("\uE7E8", "o que liga com o PC"), ["processes"] = ("\uE9D9", "o que está aberto"), ["services"] = ("\uE713", "serviços do Windows"),
        ["cleanup"] = ("\uE74D", "lixo e temporários"), ["memory"] = ("\uE950", "RAM livre"), ["registry"] = ("\uE713", "chaves quebradas"), ["duplicates"] = ("\uE8B7", "arquivos repetidos"),
        ["hub-disk-space"] = ("\uE8B7", "arquivos grandes e mapa"), ["diskmap"] = ("\uE8B7", "pastas em blocos"),
        ["disks"] = ("\uEDA2", "saúde, espaço e velocidade"), ["tweaks-storage"] = ("\uE713", "TRIM, hibernação e 8.3"), ["largefiles"] = ("\uE8B7", "os maiores arquivos"),
        ["diskmgr"] = ("\uEDA2", "criar, formatar e letras"), ["bios"] = ("\uE896", "versão e atualização"), ["recipe"] = ("\uE713", "passo a passo da placa"),
        ["driver-removal"] = ("\uE74D", "limpar driver antigo"),
        ["security"] = ("\uE72E", "antivírus e firewall"), ["restorepoints"] = ("\uE81C", "voltar o Windows"), ["undo"] = ("\uE7A7", "desfazer ajustes"),
        ["support"] = ("\uE716", "acesso remoto"), ["suggest"] = ("\uE946", "ideias e pedidos"), ["about"] = ("\uE946", "versão e créditos"),
        ["tweaks-game"] = ("\uE713", "otimizar o PC para jogos"), ["gameboost"] = ("\uE945", "escolha o modo"),
        ["gamelibrary"] = ("\uE7FC", "achados sozinhos"), ["gamefps"] = ("\uE9D9", "medir FPS e gargalo"),
    };

    /// <summary>
    /// Ferramentas de rede que abrem dentro da Central de Rede (chave da ferramenta → seção do menu lateral dela). Abrir qualquer uma
    /// (busca, Painel, atalho) abre a Central de Rede na seção certa.
    /// </summary>
    public static IReadOnlyDictionary<string, string> NetCenterSections { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["dns"] = "dns", ["net-tweaks"] = "net-tweaks", ["netanalyzer"] = "pingroute", ["speedtest"] = "overview", ["wifi"] = "overview",
    };

    /// <summary>Telas que viraram parte de outra: a chave antiga (busca, Painel, atalhos) abre a tela nova.</summary>
    public static IReadOnlyDictionary<string, string> MovedTo { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["pad-competitive"] = "mbc-perf", ["usb-ports"] = "mbc-perf", ["bottleneck"] = "gamefps", ["fps"] = "gamefps",
    };

    /// <summary>Telas do Controle que ficam recuadas logo abaixo dele no menu lateral (em ordem alfabética).</summary>
    public static IReadOnlyList<(string Key, string Title)> PadSections { get; } = new[]
    {
        ("mbc-perf", "Desempenho e latência"), ("mouse-aim", "Mira do mouse"), ("mbc-kbm", "Teclado e mouse"),
    };

    /// <summary>Item recuado do Controle que representa a tela (as ferramentas abertas de dentro de Desempenho acendem ele). Null = nenhum.</summary>
    public static string? PadSectionOf(string pageKey) =>
        PadSections.Any(s => s.Key == pageKey) ? pageKey : pageKey is "pad-analyzer" or "pad-overclock" ? "mbc-perf" : null;

    /// <summary>Ferramentas que abrem de dentro de Biblioteca de Jogos › Ajustes (em ordem alfabética, com o texto do botão).</summary>
    public static IReadOnlyList<(string Key, string Title, string Hint)> GameTools { get; } = new[]
    {
        ("gameadvisor", "Assistente de jogo", "o ideal para o seu PC"), ("latency", "Diagnóstico de latência", "acha as micro-travadas"), ("gamesettings", "Jogos e energia", "Modo de Jogo e GPU"),
    };

    /// <summary>Título e ícone do módulo de uma tela de abas: o item do menu lateral ou, se for aba de outra tela, o nome dessa aba.</summary>
    public static (string Title, string Icon) HubTitle(string hubKey)
    {
        var side = Sidebar.SelectMany(x => x.Items).FirstOrDefault(i => i.Key == hubKey);
        if (side is not null) return (side.Title, side.Icon);
        var parent = Hubs.Values.SelectMany(t => t).FirstOrDefault(t => t.Key == hubKey);
        string title = parent.Title ?? hubKey;
        return (title, TabInfo.TryGetValue(hubKey, out var info) ? info.Icon : "\uE8A9");
    }

    /// <summary>Caminho de telas de abas até a ferramenta, da mais de fora para a mais de dentro (vazio se não estiver em nenhuma).</summary>
    public static IReadOnlyList<string> HubPath(string pageKey)
    {
        var path = new List<string>();
        string? current = pageKey;
        while (HubOf(current) is { } hub && !path.Contains(hub))
        {
            path.Insert(0, hub);
            current = hub;
        }
        return path;
    }

    /// <summary>Tela de abas que contém a ferramenta (ou null).</summary>
    public static string? HubOf(string pageKey) =>
        Hubs.FirstOrDefault(h => h.Value.Any(t => t.Key == pageKey)).Key;

    /// <summary>Tela de atalho do menu lateral que representa a página (a própria ou nenhuma).</summary>
    public static string? SideKeyOf(string pageKey)
    {
        var items = Sidebar.SelectMany(s => s.Items).Select(i => i.Key).ToHashSet();
        if (items.Contains(pageKey)) return pageKey;
        if (NetCenterSections.ContainsKey(pageKey)) return "netcenter";
        if (GameTools.Any(t => t.Key == pageKey)) return "hub-games";
        if (MovedTo.TryGetValue(pageKey, out string? moved)) pageKey = moved;
        if (PadSectionOf(pageKey) is not null || pageKey is "pad-profiles" or "pad-info" or "pad-drivers") return "hub-control";
        return HubPath(pageKey).FirstOrDefault(items.Contains);
    }

    /// <summary>
    /// Busca do menu: acha qualquer ferramenta pelo nome, pela descrição ou pelo grupo, sem ligar para acentos e maiúsculas.
    /// Nome que começa com o texto vem primeiro, depois nome que contém, depois descrição/grupo. Substitui a antiga "Todas as ferramentas".
    /// </summary>
    public static IReadOnlyList<(Tile Tile, Module Module)> Search(string? query, int max = 12)
    {
        string q = Fold(query);
        if (q.Length < 2) return Array.Empty<(Tile, Module)>();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Modules
            .SelectMany(m => m.Tiles.Select(t => (Tile: t, Module: m)))
            .Select(x =>
            {
                string title = Fold(x.Tile.Title), rest = Fold(x.Tile.Description + " " + x.Tile.Section + " " + x.Module.Title);
                if (!words.All(w => title.Contains(w, StringComparison.Ordinal) || rest.Contains(w, StringComparison.Ordinal))) return (x, Score: -1);
                int score = title.StartsWith(q, StringComparison.Ordinal) ? 0 : title.Contains(q, StringComparison.Ordinal) ? 1 : words.All(w => title.Contains(w, StringComparison.Ordinal)) ? 2 : 3;
                return (x, Score: score);
            })
            .Where(r => r.Score >= 0)
            .OrderBy(r => r.Score).ThenBy(r => r.x.Tile.Title, StringComparer.CurrentCulture)
            .Select(r => r.x)
            .GroupBy(x => x.Tile.Key).Select(g => g.First())
            .Take(max)
            .ToList();
    }

    private static string Fold(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var normalized = text.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(normalized.Length);
        foreach (char c in normalized)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    public static Module? ModuleOf(string pageKey) =>
        Modules.FirstOrDefault(m => m.Key == pageKey || m.Tiles.Any(t => t.Key == pageKey));

    public static Tile? TileOf(string pageKey) =>
        Modules.SelectMany(m => m.Tiles).FirstOrDefault(t => t.Key == pageKey);
}
