// RF-09/BT-07: rótulo de ambiente "cwd · git: <branch> · ADM|Usuário padrão"
// com dependências injetáveis (padrão do ui/environment.ts da OpenTUI).
using CorviCode.Tui.Services;
using Xunit;
using Cst = Contracts.Constants.Constants;

namespace Host.Tests;

public class EnvironmentLabelProviderTests
{
    private static EnvironmentLabelProvider Provider(
        string cwd = @"E:\repo",
        string branch = "main",
        bool? elevated = true) =>
        new()
        {
            CwdProvider = _ => cwd,
            BranchProvider = _ => branch,
            ElevationProvider = _ => elevated
        };

    [Fact]
    public void Build_Completo_CwdGitEAdmin()
    {
        var label = Provider().Build(@"E:\repo");

        Assert.Equal(
            $@"E:\repo · {Cst.TuiText.GitBranchLabel}main · {Cst.TuiText.AdminLabel}",
            label);
    }

    [Fact]
    public void Build_SemElevacao_UsuarioPadrao()
    {
        var label = Provider(elevated: false).Build(@"E:\repo");

        Assert.EndsWith(Cst.TuiText.UserLabel, label, StringComparison.Ordinal);
        Assert.DoesNotContain(Cst.TuiText.AdminLabel, label, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ElevacaoDesconhecida_UsuarioPadrao()
    {
        var label = Provider(elevated: null).Build(@"E:\repo");

        Assert.EndsWith(Cst.TuiText.UserLabel, label, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_BranchDesconhecida_OmiteSegmentoGit()
    {
        var label = Provider(branch: Cst.Protocol.UnknownBranch).Build(@"E:\repo");

        Assert.DoesNotContain("git:", label, StringComparison.Ordinal);
        Assert.StartsWith(@"E:\repo · ", label, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_CwdFalha_CaiNoWorkspace()
    {
        var provider = Provider();
        provider.CwdProvider = _ => throw new InvalidOperationException("falha");

        var label = provider.Build(@"E:\workspace");

        Assert.StartsWith(@"E:\workspace", label, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_BranchFalha_OmiteGitSemDerrubar()
    {
        var provider = Provider();
        provider.BranchProvider = _ => throw new InvalidOperationException("falha");

        var label = provider.Build(@"E:\repo");

        Assert.DoesNotContain("git:", label, StringComparison.Ordinal);
        Assert.Contains(Cst.TuiText.AdminLabel, label, StringComparison.Ordinal);
    }
}