using MBExtreme.Core.Licensing;
using MBExtreme.Core.Operations;
using Xunit;

namespace MBExtreme.Core.Tests;

public class IndicacoesTests
{
    [Theory]
    [InlineData(" ab-12 cd ", "AB12CD")]
    [InlineData("mbx7k2", "MBX7K2")]
    [InlineData("ÀB12", "B12")]
    [InlineData("ABCDEFGHIJKLMNOP", "ABCDEFGHIJKL")]
    public void Codigo_fica_so_com_letras_e_numeros(string typed, string expected) => Assert.Equal(expected, InviteClient.NormalizeCode(typed));

    [Fact]
    public void Avaliacao_aparece_depois_da_primeira_melhoria_e_uma_vez()
    {
        var now = new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(RatingPrompt.ShouldShow(now, false, null, false, true));            // ainda não melhorou nada
        Assert.True(RatingPrompt.ShouldShow(now, true, null, false, true));              // primeira melhoria, mesmo no primeiro dia
        Assert.False(RatingPrompt.ShouldShow(now, true, null, true, true));              // já respondeu
        Assert.False(RatingPrompt.ShouldShow(now, true, now.AddDays(1), false, true));   // "agora não"
        Assert.True(RatingPrompt.ShouldShow(now, true, now.AddMinutes(-1), false, true));
        Assert.False(RatingPrompt.ShouldShow(now, true, null, false, false));            // sem conta
    }

    [Theory]
    [InlineData(OperationKind.Cleanup, OperationState.Succeeded, false, true)]
    [InlineData(OperationKind.Tweak, OperationState.RebootRequired, false, true)]
    [InlineData(OperationKind.Tweak, OperationState.Succeeded, true, false)]          // desfeito
    [InlineData(OperationKind.Tweak, OperationState.Failed, false, false)]
    [InlineData(OperationKind.TweakRestore, OperationState.Succeeded, false, false)]
    [InlineData(OperationKind.Setting, OperationState.Succeeded, false, false)]
    public void So_melhoria_que_deu_certo_abre_a_avaliacao(OperationKind kind, OperationState state, bool rolledBack, bool expected) =>
        Assert.Equal(expected, RatingPrompt.IsImprovement(new JournalEntry { EntryId = "1", OperationId = "x", Title = "x", Kind = kind, State = state, RolledBack = rolledBack }));

    [Fact]
    public void Precos_trocam_quando_o_Natal_acaba()
    {
        var after = PlanPrices.NewPricesAt;
        Assert.Equal("R$ 24,90/mês", PlanPrices.MonthlyText(FeaturePolicy.Essencial, after.AddSeconds(-1)));
        Assert.Equal("R$ 14,90/mês", PlanPrices.MonthlyText(FeaturePolicy.Essencial, after));
        Assert.Equal(new[] { 14.9m, 24.9m, 39.9m, 79.9m }, new[] { FeaturePolicy.Essencial, FeaturePolicy.Gamer, FeaturePolicy.Creator, FeaturePolicy.Tecnico }.Select(p => PlanPrices.Monthly(p, after)));
        Assert.NotNull(MBExtreme.Core.Notices.BlackFriday.Active(after.AddSeconds(-1)));
        Assert.Null(MBExtreme.Core.Notices.BlackFriday.Active(after));
    }

    [Fact]
    public void Mensagem_pronta_leva_o_link_e_os_dias()
    {
        var me = new InviteSummary("AB12", "https://x/i/AB12", 0, 0, 0, 0, 7, 7, new());
        Assert.Contains("https://x/i/AB12", me.ShareText);
        Assert.Contains("7 dias", me.ShareText);
    }
}

public class LoginContaTests
{
    [Theory]
    [InlineData("{\"error\":{\"message\":\"INVALID_LOGIN_CREDENTIALS\"}}", "E-mail ou senha incorretos.")]
    [InlineData("{\"error\":{\"message\":\"EMAIL_EXISTS\"}}", "Já existe uma conta com este e-mail. Use Entrar (ou Esqueci a senha).")]
    [InlineData("{\"error\":{\"message\":\"WEAK_PASSWORD : Password should be at least 6 characters\"}}", "A senha precisa ter pelo menos 8 caracteres.")]
    [InlineData("{\"error\":{\"message\":\"PASSWORD_LOGIN_DISABLED\"}}", "Entrar com e-mail e senha está temporariamente indisponível. Use Continuar com o Google.")]
    public void Erros_da_conta_em_portugues(string json, string expected)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal(expected, MBExtreme.Core.Licensing.AccountAuth.Translate(doc.RootElement).Message);
    }
}
