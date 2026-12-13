using MBExtreme.Core.Licensing;
using Xunit;

namespace MBExtreme.Core.Tests;

public class AtivacaoPorChaveTests
{
    [Theory]
    [InlineData("key:AbC123xyz", true)]
    [InlineData("uid123", false)]
    [InlineData("", false)]
    public void Licenca_de_chave_e_reconhecida(string sub, bool isKey) => Assert.Equal(isKey, new LicensePayload { Subject = sub }.IsKey);

    [Theory]
    [InlineData("mbxt abcd 1234 efgh 5678", "MBXT-ABCD-1234-EFGH-5678")]
    [InlineData("MBXTABCD1234EFGH5678", "MBXT-ABCD-1234-EFGH-5678")]
    public void Chave_digitada_de_qualquer_jeito(string typed, string expected) => Assert.Equal(expected, LicenseClient.NormalizeKey(typed));
}
