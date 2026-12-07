using MBExtreme.Core.Dns;
using MBExtreme.Core.Operations;
using MBExtreme.Core.Tweaks;
using Xunit;

namespace MBExtreme.Core.Tests;

public class DnsDesfazerTests
{
    private static string TempDir() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mbx-dns-" + Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public void Le_o_NameServer_do_registro()
    {
        Assert.Empty(DnsSnapshot.ParseNameServer(""));
        Assert.Empty(DnsSnapshot.ParseNameServer(null));
        Assert.Equal(new[] { "1.1.1.1", "8.8.8.8" }, DnsSnapshot.ParseNameServer("1.1.1.1,8.8.8.8"));
        Assert.Equal(new[] { "9.9.9.9", "149.112.112.112" }, DnsSnapshot.ParseNameServer("9.9.9.9 149.112.112.112"));
        Assert.Equal(new[] { "1.1.1.1" }, DnsSnapshot.ParseNameServer("1.1.1.1, lixo; 1.1.1.1"));
    }

    [Fact]
    public void Comando_volta_fixo_ou_automatico()
    {
        Assert.Equal("Set-DnsClientServerAddress -InterfaceIndex 7 -ServerAddresses ('9.9.9.9','149.112.112.112'); Clear-DnsClientCache",
            DnsSnapshot.RestoreCommand(new AdapterDns("{A}", "Ethernet", false, new[] { "9.9.9.9", "149.112.112.112" }), 7));
        Assert.Equal("Set-DnsClientServerAddress -InterfaceIndex 3 -ResetServerAddresses; Clear-DnsClientCache",
            DnsSnapshot.RestoreCommand(new AdapterDns("{B}", "Wi-Fi", true, Array.Empty<string>()), 3));
    }

    [Fact]
    public void Comando_recusa_texto_que_nao_e_IP()
    {
        Assert.Throws<ArgumentException>(() => DnsSnapshot.RestoreCommand(new AdapterDns("{A}", "x", false, new[] { "1.1.1.1'); Remove-Item C:\\ -Recurse; ('" }), 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => DnsSnapshot.RestoreCommand(new AdapterDns("{A}", "x", true, Array.Empty<string>()), 0));
    }

    [Fact]
    public void Foto_salva_e_lida_de_volta()
    {
        string dir = TempDir();
        var snap = new DnsSnapshot(DateTimeOffset.Now, new[] { new AdapterDns("{A}", "Ethernet", false, new[] { "9.9.9.9" }), new AdapterDns("{B}", "Wi-Fi", true, Array.Empty<string>()) });
        string file = snap.Save(dir);
        var back = DnsSnapshot.Load(file);
        Assert.NotNull(back);
        Assert.Equal("Ethernet: 9.9.9.9 · Wi-Fi: automático", back!.Describe());
        Assert.Null(DnsSnapshot.Load(Path.Combine(dir, "nao-existe.json")));
        File.WriteAllText(file, "{ estragado");
        Assert.Null(DnsSnapshot.Load(file));
    }

    [Fact]
    public void Central_Desfazer_oferece_so_a_troca_mais_recente()
    {
        string dir = TempDir();
        var journal = new OperationJournal(Path.Combine(dir, "diario"));
        var snap = new DnsSnapshot(DateTimeOffset.Now, new[] { new AdapterDns("{A}", "Ethernet", true, Array.Empty<string>()) });
        string f1 = snap.Save(dir), f2 = snap.Save(dir);
        var t0 = DateTimeOffset.Now;
        journal.Record(new OperationInfo("dns.change", OperationKind.Dns, "DNS trocado para Cloudflare", Reversible: true, TargetId: f1), OperationResult.Ok(), t0);
        journal.Record(new OperationInfo("dns.change", OperationKind.Dns, "DNS trocado para Google", Reversible: true, TargetId: f2), OperationResult.Ok(), t0.AddMinutes(1));

        var items = UndoCenter.Build(journal.Load(), Array.Empty<Tweak>());
        var google = items.Single(i => i.Entry.Title.EndsWith("Google"));
        var cloudflare = items.Single(i => i.Entry.Title.EndsWith("Cloudflare"));
        Assert.True(google.CanUndo);
        Assert.False(cloudflare.CanUndo);

        File.Delete(f2);
        Assert.False(UndoCenter.Build(journal.Load(), Array.Empty<Tweak>()).Single(i => i.Entry.Title.EndsWith("Google")).CanUndo);
    }
}
