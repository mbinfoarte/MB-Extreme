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
}
