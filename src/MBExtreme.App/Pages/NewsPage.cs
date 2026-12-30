using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core;
using MBExtreme.Core.Update;

namespace MBExtreme.UI.Pages;

/// <summary>O que há de novo: as versões publicadas (texto de cada Release do GitHub), da mais nova para a mais velha.</summary>
public sealed class NewsPage : ToolPageBase
{
    public NewsPage() : base("O que há de novo", $"As novidades de cada versão do MB Extreme. Você está na compilação {AppUpdates.CurrentBuild()}.")
    {
        AddButton("Verificar se há atualização", (_, _) => MainWindow.Current?.CheckForUpdates());
        Loaded += async (_, _) => { if (Body.Children.Count == 0) await LoadAsync(); };
    }

    private async Task LoadAsync()
    {
        SetStatus("Buscando as versões...");
        var releases = new List<(int Build, string Title, DateTimeOffset At, string Notes)>();
        bool admin = await UpdateController.IsAdminAsync();   // versões de teste só aparecem para o administrador
        foreach (string repository in AppInfo.UpdateRepositories)
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repository}/releases?per_page=100");
            request.Headers.UserAgent.ParseAdd("MBExtreme");
            using var response = await AppServices.Web.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                foreach (var r in doc.RootElement.EnumerateArray())
                {
                    string tag = r.GetProperty("tag_name").GetString() ?? "";
                    int build = GitHubReleases.BuildOf(tag), test = admin ? GitHubReleases.TestBuildOf(tag) : 0;
                    if (build == 0 && test == 0) continue;
                    string body = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                    DateTimeOffset.TryParse(r.TryGetProperty("published_at", out var p) ? p.GetString() : null, out var at);
                    releases.Add((build > 0 ? build : test, r.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag, at, (build == 0 ? "Versão de teste, só para você.\n" : "") + GitHubReleases.CleanNotes(body)));
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { }

        releases = releases.GroupBy(r => r.Build).Select(g => g.OrderBy(r => r.Notes.StartsWith("Versão de teste", StringComparison.Ordinal)).First()).OrderByDescending(r => r.Build).Take(20).ToList();
        Body.Children.Clear();
        if (releases.Count == 0)
        {
            SetStatus("Não deu para buscar a lista agora (sem internet ou as versões ainda não estão públicas). Veja as novidades desta versão:", "MutedBrush");
            foreach (var item in WhatsNew.Items) Body.Children.Add(Muted("•  " + item, 12.5));
            return;
        }
        SetStatus($"{releases.Count} versão(ões).", "OkBrush");
        foreach (var r in releases.OrderByDescending(r => r.Build))
        {
            bool mine = r.Build == AppUpdates.CurrentBuild();
            string head = $"Compilação {r.Build}" + (mine ? "  ·  a sua" : r.Build > AppUpdates.CurrentBuild() ? "  ·  nova" : "") + (r.At > DateTimeOffset.MinValue ? $"  ·  {r.At.LocalDateTime:dd/MM/yyyy}" : "");
            Body.Children.Add(Row(head, r.Notes.Length > 0 ? r.Notes : r.Title, null, mine ? "OkBrush" : "MutedBrush"));
        }
        Motion.Cascade(Body, 25);
    }
}
