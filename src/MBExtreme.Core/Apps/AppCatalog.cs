namespace MBExtreme.Core.Apps;

/// <summary>Um programa do catálogo de instalação (id do winget ou da Microsoft Store, categoria e os kits em que entra).</summary>
public sealed record CatalogEntry(string Id, string Title, string Description, string Category, params string[] Kits)
{
    /// <summary>Versão pedida ao winget ("x86" = 32 bits). Vazio: a normal do PC.</summary>
    public string Arch { get; init; } = "";

    /// <summary>Só existe na Microsoft Store (o winget busca lá).</summary>
    public bool Store { get; init; }

    /// <summary>Chave única na tela (o mesmo id pode aparecer em 64 e 32 bits).</summary>
    public string Key => Arch.Length == 0 ? Id : Id + "@" + Arch;
}

/// <summary>Programa sem instalação automática: só o endereço oficial para baixar.</summary>
public sealed record SiteOnlyApp(string Title, string Description, string Url);

/// <summary>Kit pronto: um grupo de programas para um tipo de uso.</summary>
public sealed record AppKit(string Key, string Title, string Description, string Icon);

/// <summary>
/// Catálogo da tela Programas: os programas mais pedidos depois de formatar, por categoria, e kits prontos
/// (Essencial, Gamer, Escritório, Criador de conteúdo, Programador, Técnico). Tudo pelo winget, direto da fonte oficial de cada fabricante.
/// </summary>
public static class AppCatalog
{
    public static IReadOnlyList<AppKit> Kits { get; } = new AppKit[]
    {
        new("essencial", "Essencial", "Para qualquer PC: navegador, PDF, vídeo, compactador e conversa.", ""),
        new("gamer", "Gamer", "Lojas de jogos, Discord, gravação e as bibliotecas que os jogos pedem.", ""),
        new("escritorio", "Escritório", "Pacote Office grátis, PDF, reuniões e nuvem.", ""),
        new("criador", "Criador de conteúdo", "Gravar, editar vídeo, foto e áudio.", ""),
        new("programador", "Programador", "VS Code, Git, Python, Node.js e o Terminal.", ""),
        new("tecnico", "Técnico", "Diagnóstico, discos, pendrive de boot e acesso remoto.", ""),
    };

    public static IReadOnlyList<string> Categories { get; } = new[]
    {
        "Acesso remoto", "ArtCraft", "Bibliotecas do Windows", "Compactadores", "Comunicação", "Criação", "Diagnóstico", "Documentos",
        "Edição de vídeo", "Impressão 3D", "Java", "Jogos", "Navegadores", "Nuvem", "Programação", "Redes sociais", "Segurança",
        "Streaming", "Utilitários", "Vídeo e música",
    };

    public static IReadOnlyList<CatalogEntry> All { get; } = new CatalogEntry[]
    {
        new("Google.Chrome", "Google Chrome", "Navegador do Google.", "Navegadores", "essencial", "escritorio"),
        new("Mozilla.Firefox", "Firefox", "Navegador focado em privacidade.", "Navegadores"),
        new("Brave.Brave", "Brave", "Navegador com bloqueador de anúncios.", "Navegadores"),
        new("Opera.OperaGX", "Opera GX", "Navegador para quem joga.", "Navegadores"),

        new("Discord.Discord", "Discord", "Voz, vídeo e texto para jogar e conversar.", "Comunicação", "gamer", "criador"),
        new("Telegram.TelegramDesktop", "Telegram", "Mensagens com grupos e canais.", "Comunicação"),
        new("Zoom.Zoom", "Zoom", "Reuniões por vídeo.", "Comunicação", "escritorio"),
        new("Microsoft.Teams", "Microsoft Teams", "Reuniões e chat de trabalho.", "Comunicação"),
        new("SlackTechnologies.Slack", "Slack", "Chat para equipes.", "Comunicação"),
        new("Mozilla.Thunderbird", "Thunderbird", "Programa de e-mail.", "Comunicação"),

        new("TheDocumentFoundation.LibreOffice", "LibreOffice", "Pacote Office grátis: textos, planilhas e apresentações.", "Documentos", "escritorio"),
        new("ONLYOFFICE.DesktopEditors", "ONLYOFFICE", "Office grátis com visual parecido com o Word e o Excel.", "Documentos"),
        new("Adobe.Acrobat.Reader.64-bit", "Adobe Acrobat Reader", "Leitor de PDF oficial da Adobe.", "Documentos", "essencial", "escritorio"),
        new("SumatraPDF.SumatraPDF", "SumatraPDF", "Leitor de PDF e e-book bem leve.", "Documentos"),
        new("geeksoftwareGmbH.PDF24Creator", "PDF24", "Junta, divide, comprime e converte PDF.", "Documentos", "escritorio"),
        new("Notion.Notion", "Notion", "Notas, tarefas e documentos.", "Documentos"),
        new("Google.GoogleDrive", "Google Drive", "Arquivos na nuvem do Google.", "Nuvem", "escritorio"),
        new("Dropbox.Dropbox", "Dropbox", "Arquivos na nuvem.", "Nuvem"),

        new("7zip.7zip", "7-Zip", "Abre e cria .zip, .rar e .7z. Grátis.", "Compactadores", "essencial", "tecnico"),
        new("RARLab.WinRAR", "WinRAR", "Compactador clássico.", "Compactadores"),

        new("VideoLAN.VLC", "VLC", "Toca qualquer vídeo e música.", "Vídeo e música", "essencial", "criador"),
        new("clsid2.mpc-hc", "MPC-HC", "Player de vídeo leve.", "Vídeo e música"),
        new("CodecGuide.K-LiteCodecPack.Standard", "K-Lite Codec Pack", "Codecs para abrir formatos de vídeo raros.", "Vídeo e música"),
        new("Spotify.Spotify", "Spotify", "Músicas e podcasts.", "Streaming"),

        new("Valve.Steam", "Steam", "Loja e biblioteca de jogos da Valve.", "Jogos", "gamer"),
        new("EpicGames.EpicGamesLauncher", "Epic Games", "Loja de jogos da Epic (jogos grátis toda semana).", "Jogos", "gamer"),
        new("ElectronicArts.EADesktop", "EA app", "Loja de jogos da EA.", "Jogos"),
        new("Ubisoft.Connect", "Ubisoft Connect", "Loja de jogos da Ubisoft.", "Jogos"),
        new("GOG.Galaxy", "GOG Galaxy", "Loja de jogos sem DRM.", "Jogos"),
        new("Blizzard.BattleNet", "Battle.net", "Jogos da Blizzard.", "Jogos"),
        new("Playnite.Playnite", "Playnite", "Junta todas as lojas numa biblioteca só.", "Jogos"),
        new("Guru3D.Afterburner", "MSI Afterburner", "FPS na tela, curva de ventoinha e overclock da placa.", "Jogos", "gamer"),
        new("Parsec.Parsec", "Parsec", "Jogar e acessar o PC de longe.", "Acesso remoto"),

        new("OBSProject.OBSStudio", "OBS Studio", "Gravação e transmissão ao vivo.", "Criação", "criador", "gamer"),
        new("ShareX.ShareX", "ShareX", "Prints e gravação de tela completos.", "Criação", "criador"),
        new("Skillbrains.Lightshot", "Lightshot", "Print de um pedaço da tela.", "Criação"),
        new("KDE.Kdenlive", "Kdenlive", "Editor de vídeo grátis.", "Edição de vídeo", "criador"),
        new("HandBrake.HandBrake", "HandBrake", "Converte e comprime vídeos.", "Edição de vídeo", "criador"),
        new("Audacity.Audacity", "Audacity", "Gravação e edição de áudio.", "Criação", "criador"),
        new("GIMP.GIMP", "GIMP", "Editor de imagens grátis.", "Criação", "criador"),
        new("dotPDN.PaintDotNet", "Paint.NET", "Editor de imagens simples.", "Criação"),
        new("KDE.Krita", "Krita", "Desenho e pintura digital.", "Criação"),
        new("Inkscape.Inkscape", "Inkscape", "Desenho vetorial (logos e artes).", "Criação"),
        new("BlenderFoundation.Blender", "Blender", "Modelagem e animação 3D.", "Criação"),
        new("Canva.Canva", "Canva", "Artes, posts e apresentações.", "Criação", "criador"),

        new("Microsoft.VisualStudioCode", "Visual Studio Code", "Editor de código da Microsoft.", "Programação", "programador"),
        new("Git.Git", "Git", "Controle de versões do código.", "Programação", "programador"),
        new("Python.Python.3.12", "Python 3.12", "Linguagem para automação, dados e IA.", "Programação", "programador"),
        new("OpenJS.NodeJS.LTS", "Node.js LTS", "JavaScript fora do navegador.", "Programação", "programador"),
        new("Microsoft.WindowsTerminal", "Windows Terminal", "Terminal moderno com abas.", "Programação", "programador", "tecnico"),
        new("Docker.DockerDesktop", "Docker Desktop", "Contêineres para desenvolvimento.", "Programação"),
        new("Postman.Postman", "Postman", "Testa APIs.", "Programação"),
        new("Microsoft.VisualStudio.2022.Community", "Visual Studio 2022 Community", "IDE completa da Microsoft.", "Programação"),
        new("WinSCP.WinSCP", "WinSCP", "Copia arquivos para servidores (SFTP).", "Programação"),
        new("PuTTY.PuTTY", "PuTTY", "Acesso SSH a servidores.", "Programação"),

        new("Notepad++.Notepad++", "Notepad++", "Bloco de notas turbinado.", "Utilitários", "programador", "tecnico"),
        new("Microsoft.PowerToys", "PowerToys", "Utilitários extras da Microsoft para o Windows.", "Utilitários"),
        new("voidtools.Everything", "Everything", "Acha qualquer arquivo na hora.", "Utilitários"),
        new("qBittorrent.qBittorrent", "qBittorrent", "Cliente de torrent sem anúncios.", "Utilitários"),
        new("AnyDesk.AnyDesk", "AnyDesk", "Acesso remoto.", "Acesso remoto", "tecnico"),
        new("rocksdanister.LivelyWallpaper", "Lively Wallpaper", "Papel de parede animado.", "Utilitários"),
        new("CharlesMilette.TranslucentTB", "TranslucentTB", "Barra de tarefas transparente.", "Utilitários"),
        new("Bitwarden.Bitwarden", "Bitwarden", "Cofre de senhas grátis.", "Segurança"),

        new("CPUID.CPU-Z", "CPU-Z", "Detalhes do processador, memória e placa-mãe.", "Diagnóstico", "tecnico"),
        new("TechPowerUp.GPU-Z", "GPU-Z", "Detalhes da placa de vídeo.", "Diagnóstico", "tecnico"),
        new("REALiX.HWiNFO", "HWiNFO", "Temperaturas e sensores de tudo.", "Diagnóstico", "tecnico"),
        new("CrystalDewWorld.CrystalDiskInfo", "CrystalDiskInfo", "Saúde de SSD e HD.", "Diagnóstico", "tecnico"),
        new("CrystalDewWorld.CrystalDiskMark", "CrystalDiskMark", "Velocidade de SSD e HD.", "Diagnóstico", "tecnico"),
        new("Rufus.Rufus", "Rufus", "Cria pendrive de instalação do Windows.", "Diagnóstico", "tecnico"),
        new("Ventoy.Ventoy", "Ventoy", "Um pendrive com várias ISOs de boot.", "Diagnóstico", "tecnico"),
        new("Microsoft.Sysinternals.ProcessExplorer", "Process Explorer", "Gerenciador de tarefas avançado da Microsoft: mostra quem abriu cada arquivo e o que cada processo carrega.", "Diagnóstico", "tecnico"),
        new("Microsoft.Sysinternals.Autoruns", "Autoruns", "Tudo o que inicia com o Windows (serviços, tarefas, extensões), da Microsoft.", "Diagnóstico", "tecnico"),
        new("Microsoft.Sysinternals.ProcessMonitor", "Process Monitor", "Mostra em tempo real o que os programas leem e gravam no disco e no registro.", "Diagnóstico", "tecnico"),
        new("AntibodySoftware.WizTree", "WizTree", "Mostra o que ocupa o disco, muito rápido.", "Diagnóstico"),
        new("WiresharkFoundation.Wireshark", "Wireshark", "Análise de tráfego de rede.", "Diagnóstico"),

        new("Microsoft.VCRedist.2015+.x64", "Visual C++ 2015-2022 (64 bits)", "Biblioteca que muitos jogos e programas pedem.", "Bibliotecas do Windows", "essencial", "gamer"),
        new("Microsoft.VCRedist.2015+.x86", "Visual C++ 2015-2022 (32 bits)", "A mesma, para programas de 32 bits.", "Bibliotecas do Windows", "essencial", "gamer"),
        new("Microsoft.DotNet.DesktopRuntime.8", ".NET 8 Desktop Runtime", "Necessário para muitos programas modernos.", "Bibliotecas do Windows", "essencial"),
        new("Microsoft.DirectX", "DirectX (bibliotecas antigas)", "Arquivos do DirectX 9 que jogos antigos pedem.", "Bibliotecas do Windows", "gamer"),
        new("EclipseAdoptium.Temurin.21.JRE", "Java 21 para usar programas (Temurin JRE)", "Para programas e jogos em Java (Minecraft Java usa o próprio).", "Java"),

        new("Microsoft.Edge", "Microsoft Edge", "Navegador da Microsoft.", "Navegadores"),
        new("Opera.Opera", "Opera", "Navegador com VPN e bloqueador de anúncios.", "Navegadores"),
        new("Perplexity.Comet", "Perplexity Comet", "Navegador com inteligência artificial.", "Navegadores"),
        new("Vivaldi.Vivaldi", "Vivaldi", "Navegador cheio de personalização.", "Navegadores"),

        new("Pidgin.Pidgin", "Pidgin", "Junta várias contas de mensagens.", "Comunicação"),
        new("CeruleanStudios.Trillian", "Trillian", "Mensagens para equipes.", "Comunicação"),
        new("9NKSQGP7F2NH", "WhatsApp", "Mensagens e chamadas no computador.", "Comunicação") { Store = true },

        new("AIMP.AIMP", "AIMP", "Player de música leve.", "Vídeo e música"),
        new("PeterPawlowski.foobar2000", "foobar2000", "Player de música personalizável.", "Vídeo e música"),
        new("Apple.iTunes", "iTunes", "Músicas e backup de iPhone.", "Vídeo e música"),
        new("Nevcairiel.LAVFilters", "LAV Filters", "Codecs para players de vídeo.", "Vídeo e música"),
        new("VentisMedia.MediaMonkey.2024", "MediaMonkey", "Organiza coleções grandes de música.", "Vídeo e música"),
        new("9P4CLT2RJ1RS", "MusicBee", "Player e organizador de músicas.", "Vídeo e música") { Store = true },
        new("Winamp.Winamp", "Winamp", "O player de música clássico.", "Vídeo e música"),

        new("FastStone.Viewer", "FastStone Image Viewer", "Vê e ajusta fotos em lote.", "Criação"),
        new("Greenshot.Greenshot", "Greenshot", "Prints com anotações.", "Criação"),
        new("IrfanSkiljan.IrfanView", "IrfanView", "Visualizador de imagens bem leve.", "Criação"),
        new("Meltytech.Shotcut", "Shotcut", "Editor de vídeo grátis.", "Edição de vídeo"),
        new("XnSoft.XnViewMP", "XnView MP", "Vê, organiza e converte imagens.", "Criação"),

        new("Bambulab.Bambustudio", "Bambu Studio", "Prepara peças para impressoras Bambu Lab.", "Impressão 3D"),
        new("FreeCAD.FreeCAD", "FreeCAD", "Desenho técnico de peças em 3D.", "Impressão 3D"),
        new("Prusa3D.PrusaSlicer", "PrusaSlicer", "Fatiador para impressoras 3D.", "Impressão 3D"),
        new("Ultimaker.Cura", "UltiMaker Cura", "Fatiador para impressoras 3D.", "Impressão 3D"),

        new("AgileBits.1Password", "1Password", "Cofre de senhas (pago).", "Segurança"),
        new("XPDNZJFNCR1B07", "Avast Free Antivirus", "Antivírus grátis.", "Segurança") { Store = true },
        new("XPFD23M0L795KD", "Avira Free Security", "Antivírus grátis.", "Segurança") { Store = true },
        new("DominikReichl.KeePass", "KeePass 2", "Cofre de senhas guardado no PC.", "Segurança"),
        new("KeePassXCTeam.KeePassXC", "KeePassXC", "Cofre de senhas moderno, guardado no PC.", "Segurança"),
        new("Malwarebytes.Malwarebytes", "Malwarebytes", "Procura e remove vírus.", "Segurança"),
        new("SUPERAntiSpyware.SUPERAntiSpyware", "SUPERAntiSpyware", "Remove programas espiões.", "Segurança"),

        new("Apache.OpenOffice", "Apache OpenOffice", "Pacote Office grátis clássico.", "Documentos"),
        new("AcroSoftware.CutePDFWriter", "CutePDF Writer", "Impressora que gera PDF.", "Documentos"),
        new("JGraph.Draw", "draw.io", "Diagramas e fluxogramas.", "Documentos"),
        new("Evernote.Evernote", "Evernote", "Notas na nuvem.", "Documentos"),
        new("Foxit.FoxitReader", "Foxit PDF Reader", "Leitor de PDF.", "Documentos"),
        new("GeoGebra.Classic", "GeoGebra Clássico", "Matemática e gráficos.", "Documentos"),
        new("Grammarly.Grammarly", "Grammarly", "Revisor de textos em inglês.", "Documentos"),
        new("MiKTeX.MiKTeX", "MiKTeX", "Textos científicos em LaTeX.", "Documentos"),
        new("TrackerSoftware.PDF-XChangeEditor", "PDF-XChange Editor", "Lê, anota e edita PDF.", "Documentos"),

        new("Microsoft.OneDrive", "OneDrive", "Arquivos na nuvem da Microsoft.", "Nuvem"),
        new("IPVanish.SugarSync", "SugarSync", "Backup e arquivos na nuvem.", "Nuvem"),

        new("Tailscale.Tailscale", "Tailscale", "Liga seus PCs numa rede privada.", "Acesso remoto"),
        new("TeamViewer.TeamViewer", "TeamViewer", "Acesso remoto.", "Acesso remoto"),
        new("GlavSoft.TightVNC", "TightVNC", "Acesso remoto na rede local.", "Acesso remoto"),
        new("uvncbvba.UltraVNC", "UltraVNC", "Acesso remoto na rede local.", "Acesso remoto"),
        new("Microsoft.WindowsApp", "Windows App", "Área de trabalho remota da Microsoft.", "Acesso remoto"),
        new("WireGuard.WireGuard", "WireGuard", "VPN rápida e segura.", "Acesso remoto"),
        new("ZeroTier.ZeroTierOne", "ZeroTier One", "Rede privada entre PCs.", "Acesso remoto"),

        new("Balena.Etcher", "balenaEtcher", "Grava imagens em pendrive e cartão.", "Utilitários"),
        new("Piriform.CCleaner", "CCleaner", "Limpeza do Windows.", "Utilitários"),
        new("OpenAI.ChatGPT", "ChatGPT", "Assistente de IA da OpenAI.", "Utilitários"),
        new("Anthropic.Claude", "Claude", "Assistente de IA da Anthropic.", "Utilitários"),
        new("Glarysoft.GlaryUtilities", "Glary Utilities", "Limpeza e manutenção.", "Utilitários"),
        new("Google.EarthPro", "Google Earth Pro", "Mapas e globo em 3D.", "Utilitários"),
        new("LIGHTNINGUK.ImgBurn", "ImgBurn", "Grava CD, DVD e Blu-ray.", "Utilitários"),
        new("ChristianKindahl.InfraRecorder", "InfraRecorder", "Grava CD e DVD.", "Utilitários"),
        new("CodeJelly.Launchy", "Launchy", "Abre programas pelo teclado.", "Utilitários"),
        new("Microsoft.Copilot", "Microsoft Copilot", "Assistente de IA da Microsoft.", "Utilitários"),
        new("NVAccess.NVDA", "NVDA", "Leitor de tela para pessoas cegas.", "Utilitários"),
        new("Open-Shell.Open-Shell-Menu", "Open-Shell", "Menu Iniciar clássico.", "Utilitários"),
        new("RevoUninstaller.RevoUninstaller", "Revo Uninstaller", "Desinstala programas e as sobras.", "Utilitários"),
        new("CodeSector.TeraCopy", "TeraCopy", "Copia arquivos e confere a cópia.", "Utilitários"),

        new("Famatech.AdvancedIPScanner", "Advanced IP Scanner", "Mostra os aparelhos da rede.", "Diagnóstico"),
        new("JAMSoftware.TreeSize.Free", "TreeSize Free", "Mostra as pastas que ocupam o disco.", "Diagnóstico"),
        new("WinDirStat.WinDirStat", "WinDirStat", "Mapa do que ocupa o disco.", "Diagnóstico"),

        new("Giorgiotani.Peazip", "PeaZip", "Compactador grátis com muitos formatos.", "Compactadores"),

        new("ArduinoSA.IDE.stable", "Arduino IDE 2", "Programa placas Arduino.", "Programação"),
        new("Anysphere.Cursor", "Cursor", "Editor de código com IA.", "Programação"),
        new("Iterate.Cyberduck", "Cyberduck", "Arquivos em servidores e na nuvem.", "Programação"),
        new("EclipseFoundation.Eclipse.Java", "Eclipse para Java", "Editor para programar em Java.", "Programação"),
        new("GitHub.GitHubDesktop", "GitHub Desktop", "Git com janelas, sem comandos.", "Programação"),
        new("OpenJS.NodeJS.22", "Node.js 22", "JavaScript fora do navegador, versão 22.", "Programação"),
        new("OpenJS.NodeJS.24", "Node.js 24", "JavaScript fora do navegador, versão 24.", "Programação"),
        new("Oracle.VirtualBox", "Oracle VirtualBox", "Máquinas virtuais.", "Programação"),
        new("Python.Python.2", "Python 2.7", "Versão antiga, para programas antigos.", "Programação"),
        new("Python.Python.3.14", "Python 3.14", "Versão nova da linguagem.", "Programação"),
        new("Python.Python.3.14", "Python 3.14 (32 bits)", "Versão nova, em 32 bits.", "Programação") { Arch = "x86" },
        new("RProject.R", "R", "Estatística e gráficos.", "Programação"),
        new("SublimeHQ.SublimeText.4", "Sublime Text 4", "Editor de código rápido.", "Programação"),
        new("Unity.UnityHub", "Unity Hub", "Criação de jogos com Unity.", "Programação"),
        new("WinMerge.WinMerge", "WinMerge", "Compara arquivos e pastas.", "Programação"),

        new("Microsoft.DotNet.Framework.Runtime", ".NET Framework 4.8.1", "Pedido por muitos programas do Windows.", "Bibliotecas do Windows"),
        new("Microsoft.DotNet.DesktopRuntime.9", ".NET 9 Desktop Runtime", "Para programas feitos em .NET 9.", "Bibliotecas do Windows"),
        new("Microsoft.DotNet.DesktopRuntime.10", ".NET 10 Desktop Runtime", "Para programas feitos em .NET 10.", "Bibliotecas do Windows"),
        new("Microsoft.DotNet.DesktopRuntime.8", ".NET 8 Desktop Runtime (32 bits)", "Para programas de 32 bits.", "Bibliotecas do Windows") { Arch = "x86" },
        new("Microsoft.DotNet.DesktopRuntime.9", ".NET 9 Desktop Runtime (32 bits)", "Para programas de 32 bits.", "Bibliotecas do Windows") { Arch = "x86" },
        new("Microsoft.DotNet.DesktopRuntime.10", ".NET 10 Desktop Runtime (32 bits)", "Para programas de 32 bits.", "Bibliotecas do Windows") { Arch = "x86" },
        new("Microsoft.DotNet.AspNetCore.8", "ASP.NET Core 8 Runtime", "Para sites e serviços em .NET 8.", "Bibliotecas do Windows"),
        new("Microsoft.DotNet.AspNetCore.9", "ASP.NET Core 9 Runtime", "Para sites e serviços em .NET 9.", "Bibliotecas do Windows"),
        new("Microsoft.DotNet.AspNetCore.10", "ASP.NET Core 10 Runtime", "Para sites e serviços em .NET 10.", "Bibliotecas do Windows"),
        new("Microsoft.DotNet.AspNetCore.8", "ASP.NET Core 8 Runtime (32 bits)", "Para serviços de 32 bits.", "Bibliotecas do Windows") { Arch = "x86" },
        new("Microsoft.DotNet.AspNetCore.9", "ASP.NET Core 9 Runtime (32 bits)", "Para serviços de 32 bits.", "Bibliotecas do Windows") { Arch = "x86" },
        new("Microsoft.DotNet.AspNetCore.10", "ASP.NET Core 10 Runtime (32 bits)", "Para serviços de 32 bits.", "Bibliotecas do Windows") { Arch = "x86" },
        new("Microsoft.EdgeWebView2Runtime", "Edge WebView2", "Mostra páginas dentro de programas.", "Bibliotecas do Windows"),
        new("Microsoft.VSTOR", "VSTO Runtime", "Para complementos do Office.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2013.x64", "Visual C++ 2013 (64 bits)", "Biblioteca de jogos e programas.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2013.x86", "Visual C++ 2013 (32 bits)", "A mesma, para programas de 32 bits.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2012.x64", "Visual C++ 2012 (64 bits)", "Biblioteca de jogos e programas.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2012.x86", "Visual C++ 2012 (32 bits)", "A mesma, para programas de 32 bits.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2010.x64", "Visual C++ 2010 (64 bits)", "Biblioteca de jogos e programas.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2010.x86", "Visual C++ 2010 (32 bits)", "A mesma, para programas de 32 bits.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2008.x64", "Visual C++ 2008 (64 bits)", "Biblioteca de jogos e programas.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2008.x86", "Visual C++ 2008 (32 bits)", "A mesma, para programas de 32 bits.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2005.x64", "Visual C++ 2005 (64 bits)", "Biblioteca de jogos e programas.", "Bibliotecas do Windows"),
        new("Microsoft.VCRedist.2005.x86", "Visual C++ 2005 (32 bits)", "A mesma, para programas de 32 bits.", "Bibliotecas do Windows"),

        new("EclipseAdoptium.Temurin.8.JRE", "Java 8 para usar programas (Temurin JRE)", "Abre programas feitos em Java 8.", "Java"),
        new("EclipseAdoptium.Temurin.8.JDK", "Java 8 para programar (Temurin JDK)", "Kit de desenvolvimento.", "Java"),
        new("Amazon.Corretto.8.JDK", "Java 8 para programar (Amazon Corretto)", "Kit de desenvolvimento da Amazon.", "Java"),
        new("EclipseAdoptium.Temurin.11.JRE", "Java 11 para usar programas (Temurin JRE)", "Abre programas feitos em Java 11.", "Java"),
        new("EclipseAdoptium.Temurin.11.JDK", "Java 11 para programar (Temurin JDK)", "Kit de desenvolvimento.", "Java"),
        new("Amazon.Corretto.11.JDK", "Java 11 para programar (Amazon Corretto)", "Kit de desenvolvimento da Amazon.", "Java"),
        new("EclipseAdoptium.Temurin.17.JRE", "Java 17 para usar programas (Temurin JRE)", "Abre programas feitos em Java 17.", "Java"),
        new("EclipseAdoptium.Temurin.17.JDK", "Java 17 para programar (Temurin JDK)", "Kit de desenvolvimento.", "Java"),
        new("Amazon.Corretto.17.JDK", "Java 17 para programar (Amazon Corretto)", "Kit de desenvolvimento da Amazon.", "Java"),
        new("EclipseAdoptium.Temurin.21.JDK", "Java 21 para programar (Temurin JDK)", "Kit de desenvolvimento.", "Java"),
        new("Amazon.Corretto.21.JDK", "Java 21 para programar (Amazon Corretto)", "Kit de desenvolvimento da Amazon.", "Java"),
        new("EclipseAdoptium.Temurin.25.JRE", "Java 25 para usar programas (Temurin JRE)", "Abre programas feitos em Java 25.", "Java"),
        new("EclipseAdoptium.Temurin.25.JDK", "Java 25 para programar (Temurin JDK)", "Kit de desenvolvimento.", "Java"),
        new("Amazon.Corretto.25.JDK", "Java 25 para programar (Amazon Corretto)", "Kit de desenvolvimento da Amazon.", "Java"),
        new("Amazon.Corretto.8.JRE", "Java 8 para usar programas (Amazon Corretto)", "Abre programas feitos em Java 8.", "Java"),
        new("Amazon.Corretto.8.JRE", "Java 8 para usar programas, 32 bits (Amazon Corretto)", "Para programas antigos de 32 bits.", "Java") { Arch = "x86" },

        new("ArtCraft.CraftLauncher", "ArtCraft Launcher", "Instala, atualiza e abre todos os programas da ArtCraft.", "ArtCraft"),
        new("ArtCraft.ArtCraft", "ArtCraft", "Cria imagens e vídeos com inteligência artificial.", "ArtCraft"),
        new("ArtCraft.CadCraft", "CADCraft", "Desenho técnico, no estilo do AutoCAD.", "ArtCraft"),
        new("ArtCraft.CraftAnything", "Craft Anything", "Cria sites e aplicativos com inteligência artificial.", "ArtCraft"),
        new("ArtCraft.DeckCraft", "DeckCraft", "Apresentações, no estilo do PowerPoint.", "ArtCraft"),
        new("ArtCraft.DesignCraft", "DesignCraft", "Revistas e páginas, no estilo do InDesign.", "ArtCraft"),
        new("ArtCraft.EffectCraft", "EffectCraft", "Animações e efeitos, no estilo do After Effects.", "ArtCraft"),
        new("ArtCraft.FigCraft", "FigCraft", "Desenho de telas e protótipos.", "ArtCraft"),
        new("ArtCraft.FilmCraft", "FilmCraft", "Edição de vídeo, no estilo do Premiere.", "ArtCraft"),
        new("ArtCraft.GridCraft", "GridCraft", "Planilhas, no estilo do Excel.", "ArtCraft"),
        new("ArtCraft.LightCraft", "LightCraft", "Organiza e revela fotos, no estilo do Lightroom.", "ArtCraft"),
        new("ArtCraft.MaterialCraft", "MaterialCraft", "Cria materiais para objetos 3D.", "ArtCraft"),
        new("ArtCraft.PdfCraft", "PdfCraft", "Edita PDF, no estilo do Acrobat.", "ArtCraft"),
        new("ArtCraft.PhotoCraft", "PhotoCraft", "Edição de fotos, no estilo do Photoshop.", "ArtCraft"),
        new("ArtCraft.SoundCraft", "SoundCraft", "Gravação e mixagem de áudio, no estilo do Pro Tools.", "ArtCraft"),
        new("ArtCraft.TextureCraft", "TextureCraft", "Pinta a textura de objetos 3D.", "ArtCraft"),
        new("ArtCraft.VectorCraft", "VectorCraft", "Desenho vetorial, no estilo do Illustrator.", "ArtCraft"),
        new("ArtCraft.WordCraft", "WordCraft", "Textos, no estilo do Word.", "ArtCraft"),

        new("Adobe.CreativeCloud", "Adobe Creative Cloud", "Instala o Photoshop e os outros da Adobe. Precisa de assinatura.", "Criação"),
        new("Canva.Affinity", "Affinity", "Fotos, vetores e páginas num programa só, da Canva.", "Criação", "criador"),
        new("darktable.darktable", "darktable", "Revela fotos RAW.", "Criação"),
        new("Figma.Figma", "Figma", "Desenho de telas e protótipos.", "Criação"),
        new("Streamlabs.Streamlabs", "Streamlabs Desktop", "Transmissão ao vivo com alertas prontos.", "Criação"),
        new("Upscayl.Upscayl", "Upscayl", "Aumenta fotos sem perder nitidez.", "Criação"),
        new("ByteDance.CapCut", "CapCut", "Edição de vídeo rápida, com legendas e efeitos.", "Edição de vídeo", "criador"),
        new("9P1J8S7CCWWT", "Clipchamp", "Editor de vídeo simples da Microsoft.", "Edição de vídeo") { Store = true },
        new("Wondershare.Filmora", "Filmora", "Editor de vídeo fácil. A versão grátis põe marca d'água.", "Edição de vídeo"),
        new("LWKS.Lightworks", "Lightworks", "Editor de vídeo avançado, com versão grátis.", "Edição de vídeo"),
        new("OpenShot.OpenShot", "OpenShot", "Editor de vídeo grátis e simples.", "Edição de vídeo"),
        new("9WZDNCRFJ2WL", "Facebook", "Rede social no computador.", "Redes sociais") { Store = true },
        new("9NBLGGH5L9XT", "Instagram", "Fotos, vídeos e mensagens no computador.", "Redes sociais") { Store = true },
        new("9NH2GPH4JZS4", "TikTok", "Vídeos curtos no computador.", "Redes sociais") { Store = true },
        new("Amazon.Music", "Amazon Music", "Músicas e podcasts da Amazon.", "Streaming"),
        new("9PFHDD62MXS1", "Apple Music", "Músicas da Apple.", "Streaming") { Store = true },
        new("9NM4T8B9JQZ1", "Apple TV", "Filmes e séries da Apple.", "Streaming") { Store = true },
        new("Deezer.Deezer", "Deezer", "Músicas e podcasts.", "Streaming"),
        new("9NXQXXLFST89", "Disney+", "Filmes e séries da Disney.", "Streaming") { Store = true },
        new("9WZDNCRFJ3TJ", "Netflix", "Filmes e séries.", "Streaming") { Store = true },
        new("Plex.Plex", "Plex", "Seus filmes e músicas em qualquer aparelho.", "Streaming"),
        new("9P6RC76MSMMJ", "Prime Video", "Filmes e séries da Amazon.", "Streaming") { Store = true },
        new("TIDALMusicAS.TIDAL", "TIDAL", "Músicas em alta qualidade.", "Streaming"),
        new("GitHub.cli", "GitHub CLI", "GitHub pela linha de comando.", "Programação"),
    };

    /// <summary>Pedidos com frequência que não têm instalação automática segura: a tela abre o site oficial.</summary>
    public static IReadOnlyList<SiteOnlyApp> SiteOnly { get; } = new SiteOnlyApp[]
    {
        new("AVG AntiVirus Free", "Antivírus grátis.", "https://www.avg.com/pt-br/free-antivirus-download"),
        new("CDBurnerXP", "Grava CD, DVD e Blu-ray.", "https://cdburnerxp.se/"),
        new("DS4Windows", "Controle de PlayStation funcionando como de Xbox.", "https://github.com/schmaldeo/DS4Windows/releases"),
        new("FileZilla", "Envia arquivos por FTP.", "https://filezilla-project.org/"),
        new("Ghostscript", "Converte PDF e PostScript.", "https://ghostscript.com/releases/"),
        new("RustDesk", "Acesso remoto de código aberto.", "https://rustdesk.com/"),
        new("Spybot", "Remove programas espiões.", "https://www.safer-networking.org/"),
    };

    /// <summary>
    /// O que faz sentido oferecer no Pós-formatação: tudo, menos as versões de Java, .NET e Visual C++ que só alguns programas pedem
    /// e os programas avulsos da ArtCraft, que o Launcher instala (esses ficam na tela Programas).
    /// </summary>
    public static IReadOnlyList<CatalogEntry> Common { get; } =
        All.Where(a => a.Kits.Length > 0 || a.Arch.Length == 0 && !a.Store && (a.Category is not ("ArtCraft" or "Bibliotecas do Windows" or "Java") || a.Id == "ArtCraft.CraftLauncher")).ToList();

    public static IReadOnlyList<CatalogEntry> InKit(string kit) => All.Where(a => a.Kits.Contains(kit)).ToList();

    /// <summary>Quais destes ids aparecem na saída do "winget list" (o id inteiro: "Opera.Opera" não vale para "Opera.OperaGX").</summary>
    public static ISet<string> IdsIn(string wingetListOutput, IEnumerable<string> ids)
    {
        var words = new HashSet<string>(wingetListOutput.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        return new HashSet<string>(ids.Where(words.Contains), StringComparer.OrdinalIgnoreCase);
    }
}
