// Leitura de variáveis de ambiente com precedência do prefixo atual (CORVICODE_*)
// e retrocompatibilidade com o prefixo legado (PI_*).
namespace Contracts.Configuration;

public static class EnvVars
{
    public static string? Get(string name, string legacyName) =>
        Environment.GetEnvironmentVariable(name) ?? Environment.GetEnvironmentVariable(legacyName);
}
