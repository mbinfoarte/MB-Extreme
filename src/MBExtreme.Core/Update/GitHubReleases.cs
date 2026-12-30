using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MBExtreme.Core.Update;

/// <summary>
/// Atualização pelas Releases públicas do GitHub (sem servidor): a compilação vem do número no fim da tag (beta-49, v1.0.49),
/// o instalador é o arquivo MBExtreme-Setup.exe (ou o nome antigo, MBExtreme-Beta-Setup.exe) da Release e a impressão digital (SHA-256) vem do "digest" que o GitHub informa
/// (ou de um arquivo .sha256 publicado junto). O texto da Release vira o "O que há de novo".
/// Versões de teste usam a tag teste-N-interno: como ela não termina em número, os programas antigos e o instalador pequeno
/// não enxergam (compilação 0). Só entram na lista quando a conta é de administrador.
/// Para obrigar a atualização, escreva [obrigatória] no texto da Release (ou "Compilação mínima: N").
/// </summary>
public static class GitHubReleases
{
    public const string SetupAsset = "MBExtreme-Setup.exe";
    /// <summary>Nome antigo do instalador (Releases de antes da troca do nome): ainda aceito.</summary>
    public const string LegacySetupAsset = "MBExtreme-Beta-Setup.exe";

    private static readonly Regex TrailingNumber = new(@"(\d+)\s*$");
    private static readonly Regex TestTag = new(@"^teste-(\d+)-interno$", RegexOptions.IgnoreCase);
    private static readonly Regex Minimum = new(@"compila[cç][aã]o\s+m[ií]nima\s*:\s*(\d+)", RegexOptions.IgnoreCase);
    private static readonly Regex Required = new(@"\[\s*obrigat[oó]ria\s*\]", RegexOptions.IgnoreCase);

    /// <summary>Número da compilação pela tag (o último número dela).</summary>
    public static int BuildOf(string tag) => TrailingNumber.Match(tag.Trim()) is { Success: true } m && int.TryParse(m.Groups[1].Value, out int n) ? n : 0;

    /// <summary>Compilação de uma versão de teste (teste-145-interno → 145). 0 quando a tag não é de teste.</summary>
    public static int TestBuildOf(string tag) => TestTag.Match(tag.Trim()) is { Success: true } m && int.TryParse(m.Groups[1].Value, out int n) ? n : 0;

    /// <summary>Texto da Release sem as marcas técnicas (para mostrar ao cliente).</summary>
    public static string CleanNotes(string body)
    {
        string text = Minimum.Replace(Required.Replace(body.Replace("\r", ""), ""), "");
        int footer = text.IndexOf("\n---", StringComparison.Ordinal);   // rodapé técnico da Release (compilação, commit, como instalar)
        if (footer >= 0) text = text[..footer];
        var lines = text.Split('\n').Where(l => !l.TrimStart().StartsWith('#')).Select(l => l.TrimEnd());
        return string.Join("\n", lines).Trim();
    }

    /// <summary>Lê uma Release (objeto do /releases/latest ou um item do /releases). Nulo se faltar o instalador.</summary>
    public static UpdateManifest? ParseRelease(JsonElement release, bool includePrerelease, bool includeTests = false)
    {
        if (release.ValueKind != JsonValueKind.Object) return null;
        if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
        bool pre = release.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True;
        string tag = Str(release, "tag_name");
        int testBuild = TestBuildOf(tag);
        if (testBuild > 0 ? !includeTests : pre && !includePrerelease) return null;
        int build = testBuild > 0 ? testBuild : BuildOf(tag);
        if (build <= 0 || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string body = Str(release, "body");
        string url = "", sha = "", shaUrl = "";
        long size = 0;
        foreach (var asset in assets.EnumerateArray())
        {
            string name = Str(asset, "name");
            if (name.Equals(SetupAsset, StringComparison.OrdinalIgnoreCase) || (url.Length == 0 && name.Equals(LegacySetupAsset, StringComparison.OrdinalIgnoreCase)))
            {
                url = Str(asset, "browser_download_url");
                size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : 0;
                string digest = Str(asset, "digest");
                if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = digest[7..].ToLowerInvariant();
            }
            else if (name.Equals(SetupAsset + ".sha256", StringComparison.OrdinalIgnoreCase) || (shaUrl.Length == 0 && name.Equals(LegacySetupAsset + ".sha256", StringComparison.OrdinalIgnoreCase))) shaUrl = Str(asset, "browser_download_url");
        }
        if (!AppUpdates.IsSafeUrl(url)) return null;
        int minimum = testBuild > 0 ? 0 : Minimum.Match(body) is { Success: true } m ? int.Parse(m.Groups[1].Value) : Required.IsMatch(body) ? build : 0;
        string version = Str(release, "name") is { Length: > 0 } n2 ? n2 : tag;
        // sem digest: o SHA-256 vem do arquivo .sha256 (o endereço fica guardado no lugar dele até ser lido)
        return new UpdateManifest(build, version, url, AppUpdates.IsSha256(sha) ? sha : shaUrl, size, CleanNotes(body), minimum) { Test = testBuild > 0 };
    }

    /// <summary>A Release mais nova (maior compilação) de uma lista do /releases.</summary>
    public static UpdateManifest? Newest(string json, bool includePrerelease, bool includeTests = false)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var items = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : new List<JsonElement> { root };
            return items.Select(r => ParseRelease(r, includePrerelease, includeTests)).OfType<UpdateManifest>().OrderByDescending(m => m.Build).ThenBy(m => m.Test).FirstOrDefault();
        }
        catch (JsonException) { return null; }
    }

    /// <summary>A primeira linha com 64 letras/números hexadecimais de um arquivo .sha256 ("abc123...  MBExtreme-Beta-Setup.exe").</summary>
    public static string? ParseShaFile(string text)
    {
        var m = Regex.Match(text, @"\b([0-9a-fA-F]{64})\b");
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    /// <summary>Procura a compilação mais nova no GitHub. Nulo sem internet, com o repositório privado ou sem instalador conferível.</summary>
    public static async Task<UpdateManifest?> CheckAsync(HttpClient http, string repository, bool includePrerelease, bool includeTests = false, CancellationToken stop = default)
    {
        if (!Regex.IsMatch(repository, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repository}/releases?per_page=100");   // 100: a lista vem pela data do commit e uma versão pode cair longe do topo
            request.Headers.UserAgent.ParseAdd("MBExtreme-Updater");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request, stop);
            if (!response.IsSuccessStatusCode) return null;   // 404 enquanto o repositório for privado
            var manifest = Newest(await response.Content.ReadAsStringAsync(stop), includePrerelease, includeTests);
            if (manifest is null) return null;
            if (!AppUpdates.IsSha256(manifest.Sha256))
            {
                if (!AppUpdates.IsSafeUrl(manifest.Sha256)) return null;   // sem como conferir o arquivo: não atualiza
                string? sha = ParseShaFile(await http.GetStringAsync(manifest.Sha256, stop));
                if (sha is null) return null;
                manifest = manifest with { Sha256 = sha };
            }
            return manifest;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return null; }
    }

    /// <summary>Procura em vários repositórios (downloads e o principal) e fica com a maior compilação.</summary>
    public static async Task<UpdateManifest?> CheckAnyAsync(HttpClient http, IEnumerable<string> repositories, bool includePrerelease, bool includeTests = false, CancellationToken stop = default)
    {
        var found = await Task.WhenAll(repositories.Distinct(StringComparer.OrdinalIgnoreCase).Select(r => CheckAsync(http, r, includePrerelease, includeTests, stop)));
        return found.OfType<UpdateManifest>().OrderByDescending(m => m.Build).ThenBy(m => m.Test).FirstOrDefault();
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
