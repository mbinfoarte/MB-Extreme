using MBExtreme.Core.Tweaks;
using Xunit;

namespace MBExtreme.Core.Tests;

public class MoldeAjustesTests
{
    [Theory]
    [InlineData(1, "1 mudança")]
    [InlineData(2, "2 mudanças")]
    [InlineData(0, "0 mudanças")]
    public void Barra_de_aplicar_conta_as_mudancas(int count, string expected) => Assert.Equal(expected, TweakSelection.PendingText(count));

    [Fact]
    public void Cada_nivel_tem_nome_e_dica_curta()
    {
        foreach (var level in Enum.GetValues<TweakLevel>())
        {
            Assert.False(string.IsNullOrWhiteSpace(TweakSelection.LevelTitle(level)));
            string hint = TweakSelection.LevelHint(level);
            Assert.StartsWith(TweakSelection.LevelTitle(level), hint);
            Assert.InRange(hint.Length, 10, 48);
        }
    }

    [Fact]
    public void Nenhum_nivel_marca_gosto_pessoal()
    {
        var all = TweakCatalog.Create(new TweakStore(Path.Combine(Path.GetTempPath(), $"mbx-p-{Guid.NewGuid():N}.json"))).ToList();
        // todo id da lista existe no catálogo: nome trocado voltaria a ser marcado sem ninguém notar
        Assert.Empty(TweakTypes.PreferenceIds.Except(all.Select(t => t.Id)));
        foreach (var t in all.Where(TweakTypes.IsPreference))
        {
            Assert.All(Enum.GetValues<TweakLevel>(), level => Assert.False(TweakTypes.Marks(level, t)));
            Assert.False(TweakSelection.InGroup(t, TweakGroup.Recommended));
            Assert.True(TweakSelection.InGroup(t, TweakGroup.All));
        }
        // o que é de desempenho continua marcado, inclusive o visual que pesa
        foreach (var id in new[] { "visual-animations", "visual-transparency", "visual-menu-delay", "game-dvr" })
            Assert.True(TweakTypes.Marks(TweakLevel.Basic, all.Single(t => t.Id == id)));
    }

    [Theory]
    [InlineData(480, 1)]
    [InlineData(700, 2)]
    [InlineData(880, 3)]
    [InlineData(1640, 4)]
    [InlineData(2600, 4)]
    public void Lista_usa_tres_colunas_na_janela_e_quatro_na_tela_cheia(double width, int expected) => Assert.Equal(expected, TweakSelection.Columns(width));

    [Theory]
    [InlineData(0, "Aplicar")]
    [InlineData(1, "Aplicar 1 ajuste")]
    [InlineData(5, "Aplicar 5 ajustes")]
    public void Botao_de_aplicar_mostra_quantos_ajustes(int count, string expected) => Assert.Equal(expected, TweakSelection.ApplyText(count));
}
