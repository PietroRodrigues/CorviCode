// Formatação pura da saída da CLI: recebe dados, devolve strings.
// Origem: telas do programa corvi (ajuda, settings, lista de modelos, REPL).
// Finalidade: manter todo o texto/render fora do I/O, testável sem console.
// Observação: nenhum literal de UI vive aqui — tudo vem de Constants.Cli.
using Contracts.Protocol;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Cli;

public static class CliFormatter
{
    public static string Help() => Cst.Cli.HelpText;

    public static string UsageError(string reason) =>
        string.Join(Environment.NewLine,
            Cst.Cli.UsageErrorTitle,
            reason,
            Cst.Cli.UsageHint);

    public static string Banner(string model, string workspace) =>
        string.Format(Cst.Cli.BannerTemplate, Cst.Cli.AppName, model, workspace);

    /// <summary>Rótulo do emissor do turno: "corvi (modelo): " antes do texto.</summary>
    public static string AssistantLabel(string model) =>
        string.Format(Cst.Cli.AssistantLabelTemplate, Cst.Cli.AppName, model);

    public static string Farewell() => Cst.Cli.Farewell;

    public static string SlashHelp() => Cst.Cli.SlashHelpText;

    public static string UnknownSlashCommand(string command) =>
        string.Format(Cst.Cli.UnknownSlashTemplate, command);

    public static string ContextCleared() => Cst.Cli.ContextCleared;

    public static string TurnCancelled() => Cst.Cli.TurnCancelled;

    public static string ModelSwitched(string model) =>
        string.Format(Cst.Cli.ModelSwitchedTemplate, model);

    public static string ModelNotFound(string model) =>
        string.Format(Cst.Cli.ModelNotFoundTemplate, model);

    public static string ModelIndexOutOfRange(int count) =>
        string.Format(Cst.Cli.ModelIndexOutOfRangeTemplate, count);

    public static string RunModelFirst() => Cst.Cli.RunModelFirst;

    public static string SettingsView(
        string workspace,
        string model,
        string serverUrl,
        string sessionDirectory,
        string logPath,
        bool allowShell) =>
        string.Join(Environment.NewLine,
            Cst.Cli.SettingsTitle,
            Row(Cst.Cli.SettingsWorkspace, workspace),
            Row(Cst.Cli.SettingsModel, model),
            Row(Cst.Cli.SettingsServer, serverUrl),
            Row(Cst.Cli.SettingsSessions, sessionDirectory),
            Row(Cst.Cli.SettingsLog, logPath),
            Row(
                Cst.Cli.SettingsShell,
                allowShell ? Cst.Cli.SettingsShellOn : Cst.Cli.SettingsShellOff));

    public static string ModelList(IReadOnlyList<ModelListEntry> models)
    {
        if (models.Count == 0)
        {
            return Cst.Cli.ModelListEmpty;
        }

        var lines = new List<string> { Cst.Cli.ModelListHeader };
        for (var index = 0; index < models.Count; index++)
        {
            lines.Add(string.Format(
                Cst.Cli.ModelRowTemplate,
                index + 1,
                ModelRow(models[index])));
        }

        return string.Join(Environment.NewLine, lines);
    }

    public static string ModelListError(string reason) =>
        string.Format(Cst.Cli.ModelListErrorTemplate, reason);

    public static string ToolRequestLine(ToolRequest request) =>
        string.Format(Cst.Cli.ToolRunningTemplate, request.Name);

    public static string ToolResultLine(ToolResult result) =>
        string.Format(
            Cst.Cli.ToolResultTemplate,
            result.Ok ? Cst.Cli.ToolOkMarker : Cst.Cli.ToolFailMarker,
            result.Name);

    public static string ApprovalPrompt(ToolRequest request)
    {
        var input = request.Input.Length > Cst.Cli.ApprovalInputChars
            ? request.Input[..Cst.Cli.ApprovalInputChars] + Cst.Cli.TruncationSuffix
            : request.Input;

        return string.Format(
            Cst.Cli.ApprovalPromptTemplate,
            request.Name,
            RiskLabel(request.Risk),
            input);
    }

    public static string ErrorLine(string code, string message) =>
        string.Format(Cst.Cli.ErrorLineTemplate, code, message);

    public static string GenericFailure(string message) =>
        string.Format(Cst.Cli.GenericFailureTemplate, message);

    public static string ServerUnavailable() => Cst.Cli.ServerUnavailableMessage;

    public static string MigrationsRunning() => Cst.Cli.MigrationsRunning;

    public static string MigrationsCompleted() => Cst.Cli.MigrationsCompleted;

    public static string MigrationsFailed(string reason) =>
        string.Format(Cst.Cli.MigrationsFailedTemplate, reason);

    private static string Row(string label, string value) =>
        string.Format(Cst.Cli.SettingsRowTemplate, label, value);

    private static string ModelRow(ModelListEntry model)
    {
        var parts = new List<string> { model.Name };

        if (model.Active)
        {
            parts.Add(Cst.Cli.ModelActiveSuffix);
        }

        var details = new List<string>();
        if (model.SizeBytes is { } size && size > 0)
        {
            details.Add(
                string.Format(
                    "{0:N1} {1}",
                    size / Cst.Cli.BytesPerGigabyte,
                    Cst.Cli.GigabyteSuffix));
        }

        if (!string.IsNullOrWhiteSpace(model.Quantization))
        {
            details.Add(model.Quantization);
        }

        if (details.Count > 0)
        {
            parts.Add(Cst.Cli.EmDash + string.Join(Cst.Cli.DetailSeparator, details));
        }

        return string.Concat(parts);
    }

    private static string RiskLabel(string risk) => risk switch
    {
        Cst.Cli.RiskReadOnlyName => Cst.Cli.RiskReadOnly,
        Cst.Cli.RiskWriteName => Cst.Cli.RiskWrite,
        Cst.Cli.RiskShellName => Cst.Cli.RiskShell,
        _ => Cst.Cli.RiskUnknown
    };
}