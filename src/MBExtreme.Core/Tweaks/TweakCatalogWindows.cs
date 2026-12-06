using System.Runtime.Versioning;
using Microsoft.Win32;

namespace MBExtreme.Core.Tweaks;

/// <summary>
/// Ajustes do Windows do dia a dia: aparência, barra de tarefas, Explorador, privacidade, propaganda, IA, permissões dos apps,
/// segurança, serviços, teclado e Windows Update. Só chaves e políticas documentadas; cada uma guarda o valor original para desfazer.
/// </summary>
[SupportedOSPlatform("windows")]
public static class TweakCatalogWindows
{
    private const RegistryHive Hklm = RegistryHive.LocalMachine;
    private const RegistryHive Hkcu = RegistryHive.CurrentUser;
    private const RegistryValueKind Str = RegistryValueKind.String;
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string ContentDelivery = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private const string SearchSettings = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";
    private const string Consent = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    private const string LanmanServer = @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters";
    private const string New = "Novo";

    private static RegistryTweak R(TweakStore store, string id, TweakCategory category, TweakRisk risk, TweakArea area,
        string title, string description, RegistryValueSpec[] values, AfterApply after = AfterApply.None, bool recommended = false,
        string warning = "", int minBuild = 0, string details = "", TweakGoal? goals = null) =>
        new(store, id, category, risk, title, description, values)
        {
            Area = area, Badge = New, After = after, Recommended = recommended, Warning = warning, MinBuild = minBuild, Details = details,
            RequiresRestart = after == AfterApply.Restart, Goals = goals ?? Tweak.DefaultGoals(category),
        };

    public static IEnumerable<Tweak> Create(TweakStore store)
    {
        // ---------------------------------------------------------------- Aparência e uso
        yield return R(store, "win-clipboard-history", TweakCategory.Visual, TweakRisk.Low, TweakArea.Appearance,
            "Histórico da área de transferência (Win + V)",
            "Guarda as últimas coisas que você copiou. Aperte Win + V para colar uma delas.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Clipboard", "EnableClipboardHistory", 1),
            });
        yield return R(store, "win-desktop-thispc", TweakCategory.Visual, TweakRisk.Low, TweakArea.Appearance,
            "Ícone \"Este Computador\" na Área de Trabalho",
            "Volta o atalho Este Computador para a Área de Trabalho, que some depois de formatar.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0),
            }, after: AfterApply.Explorer);
        yield return R(store, "win-dark-mode", TweakCategory.Visual, TweakRisk.Low, TweakArea.Appearance,
            "Modo escuro no Windows e nos apps",
            "Deixa o Windows, o Explorador e os apps que seguem o sistema com fundo escuro.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0),
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0),
            });

        // ---------------------------------------------------------------- Barra de tarefas e Iniciar
        yield return R(store, "win-taskbar-left", TweakCategory.Visual, TweakRisk.Low, TweakArea.Taskbar,
            "Alinhar a barra de tarefas à esquerda",
            "Coloca o botão Iniciar no canto, como no Windows 10.",
            new[]
            {
                new RegistryValueSpec(Hkcu, Advanced, "TaskbarAl", 0),
            }, after: AfterApply.Explorer, minBuild: 22000);
        yield return R(store, "win-taskview-hide", TweakCategory.Visual, TweakRisk.Low, TweakArea.Taskbar,
            "Esconder o botão Visão de Tarefas",
            "Tira da barra o botão das janelas abertas e das áreas de trabalho extras. O atalho Win + Tab continua.",
            new[]
            {
                new RegistryValueSpec(Hkcu, Advanced, "ShowTaskViewButton", 0),
            }, after: AfterApply.Explorer);
        yield return R(store, "win-clock-seconds", TweakCategory.Visual, TweakRisk.Low, TweakArea.Taskbar,
            "Mostrar os segundos no relógio",
            "O relógio da barra de tarefas passa a mostrar os segundos.",
            new[]
            {
                new RegistryValueSpec(Hkcu, Advanced, "ShowSecondsInSystemClock", 1),
            }, after: AfterApply.Explorer, minBuild: 22621);
        yield return R(store, "win-start-bing", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Taskbar,
            "Tirar a internet (Bing) da pesquisa do Iniciar",
            "A pesquisa do Iniciar passa a procurar só no computador, e fica mais rápida.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0),
                new RegistryValueSpec(Hkcu, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1),
            }, after: AfterApply.Explorer, recommended: true);
        yield return R(store, "win-silent-apps", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Taskbar,
            "Impedir que o Windows instale apps sugeridos",
            "Evita que jogos e apps patrocinados (Candy Crush e outros) apareçam instalados sozinhos no Iniciar.",
            new[]
            {
                new RegistryValueSpec(Hkcu, ContentDelivery, "SilentInstalledAppsEnabled", 0),
                new RegistryValueSpec(Hkcu, ContentDelivery, "PreInstalledAppsEnabled", 0),
                new RegistryValueSpec(Hkcu, ContentDelivery, "OemPreInstalledAppsEnabled", 0),
            }, recommended: true);

        // ---------------------------------------------------------------- Explorador de Arquivos
        yield return R(store, "win-show-hidden", TweakCategory.Visual, TweakRisk.Low, TweakArea.Explorer,
            "Mostrar arquivos e pastas ocultos",
            "Mostra os itens ocultos. Os arquivos protegidos do sistema continuam escondidos.",
            new[]
            {
                new RegistryValueSpec(Hkcu, Advanced, "Hidden", 1),
            }, after: AfterApply.Explorer);
        yield return R(store, "win-separate-process", TweakCategory.Visual, TweakRisk.Low, TweakArea.Explorer,
            "Abrir pastas em processo separado",
            "Se uma janela de pasta travar, a barra de tarefas não trava junto. Usa um pouco mais de memória.",
            new[]
            {
                new RegistryValueSpec(Hkcu, Advanced, "SeparateProcess", 1),
            }, after: AfterApply.SignOut);
        yield return R(store, "win-autoplay-off", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Explorer,
            "Desligar a Reprodução Automática (AutoPlay)",
            "Pendrives e CDs não abrem nada sozinhos ao serem ligados. Protege contra vírus de pendrive.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay", 1),
            }, recommended: true);

        // ---------------------------------------------------------------- Privacidade
        yield return R(store, "win-advertising-id", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Privacy,
            "Desligar o ID de publicidade",
            "Os apps deixam de usar um número da sua conta para mostrar anúncios personalizados.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0),
            }, recommended: true);
        yield return R(store, "win-search-cloud", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Privacy,
            "Pesquisa do Windows só no PC",
            "A pesquisa para de procurar nos seus e-mails, OneDrive e conta Microsoft e de guardar o histórico. Arquivos e programas continuam aparecendo.",
            new[]
            {
                new RegistryValueSpec(Hkcu, SearchSettings, "IsMSACloudSearchEnabled", 0),
                new RegistryValueSpec(Hkcu, SearchSettings, "IsAADCloudSearchEnabled", 0),
                new RegistryValueSpec(Hkcu, SearchSettings, "IsDeviceSearchHistoryEnabled", 0),
            }, recommended: true);
        yield return R(store, "win-store-openwith", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Privacy,
            "Não procurar na Microsoft Store ao abrir arquivo desconhecido",
            "Tira a opção \"Procurar um aplicativo na Store\" da janela \"Abrir com\".",
            new[]
            {
                new RegistryValueSpec(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "NoUseStoreOpenWith", 1),
            });
        yield return R(store, "win-clipboard-cloud", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Privacy,
            "Não sincronizar a área de transferência",
            "O que você copia não vai para a nuvem nem para outros aparelhos da sua conta. O histórico Win + V no próprio PC continua.",
            new[]
            {
                new RegistryValueSpec(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard", 0),
            });
        yield return R(store, "win-online-speech", TweakCategory.Privacy, TweakRisk.Medium, TweakArea.Privacy,
            "Desligar o reconhecimento de voz pela internet",
            "A sua voz deixa de ser enviada à Microsoft para virar texto.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0),
            }, warning: "O ditado por voz (Win + H) e os comandos de voz param de funcionar. Deixe ligado se você dita textos.");

        // ---------------------------------------------------------------- Propaganda e sugestões
        yield return R(store, "win-search-highlights", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Ads,
            "Sem destaques na pesquisa",
            "Tira as ilustrações de datas comemorativas e as \"novidades do dia\" da caixa de pesquisa. A pesquisa continua igual.",
            new[]
            {
                new RegistryValueSpec(Hkcu, SearchSettings, "IsDynamicSearchBoxEnabled", 0),
            }, recommended: true);
        yield return R(store, "win-scoobe", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Ads,
            "Sem tela de \"boas-vindas\" depois das atualizações",
            "Depois de uma atualização grande, o Windows deixa de abrir a tela que oferece serviços da Microsoft (\"Vamos terminar de configurar\").",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0),
            }, recommended: true);

        // ---------------------------------------------------------------- Inteligência artificial do Windows
        yield return R(store, "win-click-to-do", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Ai,
            "Desligar o Clique para Fazer (Click to Do)",
            "Desliga a função de IA que analisa o que está na tela para sugerir ações. Só existe nos PCs Copilot+.",
            new[]
            {
                new RegistryValueSpec(Hkcu, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo", 1),
            }, minBuild: 26100);

        // ---------------------------------------------------------------- Permissões dos apps
        yield return R(store, "win-perm-location", TweakCategory.Privacy, TweakRisk.Medium, TweakArea.Permissions,
            "Desligar a localização",
            "Nenhum app nem o Windows sabem onde o PC está.",
            new[]
            {
                new RegistryValueSpec(Hklm, Consent + "location", "Value", "Deny", Str),
            }, warning: "O clima, os mapas, o fuso horário automático e o \"Localizar meu dispositivo\" deixam de funcionar.");
        yield return R(store, "win-perm-account", TweakCategory.Privacy, TweakRisk.Medium, TweakArea.Permissions,
            "Apps não leem o seu nome e a sua foto da conta",
            "Os apps da Microsoft Store deixam de ver o nome, a foto e outros dados da sua conta.",
            new[]
            {
                new RegistryValueSpec(Hklm, Consent + "userAccountInformation", "Value", "Deny", Str),
            }, warning: "Alguns apps pedem o seu nome de novo.");
        yield return R(store, "win-perm-contacts", TweakCategory.Privacy, TweakRisk.High, TweakArea.Permissions,
            "Apps não leem contatos, agenda, e-mails e ligações",
            "Os apps da Microsoft Store deixam de acessar contatos, compromissos, e-mails, mensagens e ligações.",
            new[]
            {
                new RegistryValueSpec(Hklm, Consent + "contacts", "Value", "Deny", Str),
                new RegistryValueSpec(Hklm, Consent + "appointments", "Value", "Deny", Str),
                new RegistryValueSpec(Hklm, Consent + "email", "Value", "Deny", Str),
                new RegistryValueSpec(Hklm, Consent + "chat", "Value", "Deny", Str),
                new RegistryValueSpec(Hklm, Consent + "phoneCall", "Value", "Deny", Str),
                new RegistryValueSpec(Hklm, Consent + "phoneCallHistory", "Value", "Deny", Str),
            }, warning: "Os apps Email, Calendário e Vincular ao Celular param de funcionar. O Outlook e o navegador não mudam.");

        // ---------------------------------------------------------------- Segurança
        yield return R(store, "win-remote-assistance", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Security,
            "Bloquear convites de Assistência Remota",
            "Fecha uma porta usada em golpes de \"suporte técnico\". O acesso remoto do MB Extreme e de outros programas continua.",
            new[]
            {
                new RegistryValueSpec(Hklm, @"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0),
            }, recommended: true);
        yield return R(store, "win-smb1-off", TweakCategory.Privacy, TweakRisk.Low, TweakArea.Security,
            "Desligar o protocolo SMB1",
            "Desliga um jeito antigo de compartilhar arquivos pela rede, usado pelo vírus WannaCry.",
            new[]
            {
                new RegistryValueSpec(Hklm, LanmanServer, "SMB1", 0),
            }, after: AfterApply.Restart, recommended: true, details: "Grava SMB1 = 0 em LanmanServer\\Parameters. Só deixe ligado se você compartilha arquivos com aparelhos muito antigos (Windows XP, NAS antigo).");
        yield return R(store, "win-admin-shares", TweakCategory.Privacy, TweakRisk.High, TweakArea.Security,
            "Desligar os compartilhamentos escondidos (C$, ADMIN$)",
            "Fecha o acesso escondido aos discos pela rede, usado por técnicos. Bom para PC de casa.",
            new[]
            {
                new RegistryValueSpec(Hklm, LanmanServer, "AutoShareWks", 0),
                new RegistryValueSpec(Hklm, LanmanServer, "AutoShareServer", 0),
            }, after: AfterApply.Restart, warning: "Em PC de empresa, não use: o suporte de TI e os programas de gerenciamento param de alcançar o PC.");

        // ---------------------------------------------------------------- Serviços
        yield return new ServiceTweak(store, "win-svc-remote-registry", TweakCategory.Privacy, TweakRisk.Low,
            "Desativar o Registro Remoto",
            "Impede que outros computadores da rede leiam ou mudem as configurações internas do Windows (o registro).",
            new[] { "RemoteRegistry" }, 4) { Area = TweakArea.Services, Badge = New, Recommended = true };

        // ---------------------------------------------------------------- Teclado e mouse
        yield return R(store, "win-numlock", TweakCategory.Peripherals, TweakRisk.Medium, TweakArea.Input,
            "Num Lock ligado ao iniciar",
            "O teclado numérico já funciona na tela de senha, sem precisar apertar Num Lock.",
            new[]
            {
                new RegistryValueSpec(RegistryHive.Users, @".DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators", "2", Str),
                new RegistryValueSpec(Hkcu, @"Control Panel\Keyboard", "InitialKeyboardIndicators", "2", Str),
            }, after: AfterApply.Restart, goals: TweakGoal.QualityOfLife,
                warning: "Não use em notebook sem teclado numérico separado: em alguns, o Num Lock troca letras por números e a senha sai errada.");

        // ---------------------------------------------------------------- Windows Update
        yield return R(store, "win-wu-no-reboot", TweakCategory.Boot, TweakRisk.Low, TweakArea.WindowsUpdate,
            "Não reiniciar sozinho com alguém usando",
            "As atualizações não reiniciam o PC enquanto alguém estiver usando a conta.",
            new[]
            {
                new RegistryValueSpec(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1),
            }, recommended: true);

        // ---------------------------------------------------------------- Apps
        yield return R(store, "win-onedrive-off", TweakCategory.Privacy, TweakRisk.High, TweakArea.Apps,
            "Desativar o OneDrive",
            "Impede o OneDrive de sincronizar. Os arquivos que já estão na nuvem não são apagados.",
            new[]
            {
                new RegistryValueSpec(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1),
            }, after: AfterApply.SignOut,
                warning: "Se as pastas Documentos, Área de Trabalho ou Imagens estão no OneDrive, o que está só na nuvem deixa de abrir e nada novo ganha cópia de segurança, até você desfazer.");
    }

}
