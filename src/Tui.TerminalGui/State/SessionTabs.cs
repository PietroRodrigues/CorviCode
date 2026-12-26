// Abas de sessão, equivalente a src/Tui/src/state/sessionTabs.ts.
// Origem: estado puro da TUI OpenTUI.
// Finalidade: gerenciar abas, rótulos e drafts sem depender de UI.
using System.Text.RegularExpressions;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.State;

public sealed record SessionTabsState(
    IReadOnlyList<string> Tabs,
    string? ActiveId,
    IReadOnlyDictionary<string, string> Labels,
    IReadOnlyList<string> Drafts)
{
    public static SessionTabsState Empty { get; } = new(
        [],
        null,
        new Dictionary<string, string>(),
        []);

    public string? LabelOf(string sessionId) =>
        Labels.TryGetValue(sessionId, out var label) ? label : null;

    public string TabAt(int index) => Tabs[index];

    public bool IsDraft(string sessionId) => Drafts.Contains(sessionId);
}

public static partial class SessionTabs
{
    private const int SessionIdMaxChars = 64;

    [GeneratedRegex("^[\\w.-]+$")]
    private static partial Regex SessionIdPattern();

    public static SessionTabsState CreateDraft(
        SessionTabsState state,
        string sessionId,
        string label = Cst.TuiText.NewSessionLabel)
    {
        var labels = new Dictionary<string, string>(state.Labels) { [sessionId] = label };
        var drafts = state.Drafts.Contains(sessionId)
            ? state.Drafts
            : [.. state.Drafts, sessionId];

        return new SessionTabsState(
            [.. state.Tabs, sessionId],
            sessionId,
            labels,
            drafts);
    }

    public static SessionTabsState OpenSession(
        SessionTabsState state,
        string sessionId,
        string label)
    {
        var labels = new Dictionary<string, string>(state.Labels) { [sessionId] = label };
        var tabs = state.Tabs.Contains(sessionId)
            ? state.Tabs
            : [.. state.Tabs, sessionId];

        return new SessionTabsState(tabs, sessionId, labels, state.Drafts);
    }

    public static SessionTabsState Activate(SessionTabsState state, string sessionId) =>
        state.Tabs.Contains(sessionId)
            ? state with { ActiveId = sessionId }
            : state;

    public static SessionTabsState Close(SessionTabsState state, string sessionId)
    {
        var tabs = state.Tabs.Where(id => id != sessionId).ToList();
        var labels = state.Labels
            .Where(pair => pair.Key != sessionId)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var drafts = state.Drafts.Where(id => id != sessionId).ToList();

        if (tabs.Count == 0)
        {
            return new SessionTabsState(tabs, null, labels, drafts);
        }

        var activeId = state.ActiveId == sessionId
            ? tabs[Math.Min(state.Tabs.ToList().IndexOf(sessionId), tabs.Count - 1)]
            : state.ActiveId;

        return new SessionTabsState(tabs, activeId, labels, drafts);
    }

    public static SessionTabsState Cycle(SessionTabsState state, int delta)
    {
        if (state.Tabs.Count < 2)
        {
            return state;
        }

        var index = Math.Max(0, state.Tabs.ToList().IndexOf(state.ActiveId ?? string.Empty));
        var count = state.Tabs.Count;
        var next = ((index + delta) % count + count) % count;

        return state with { ActiveId = state.Tabs[next] };
    }

    public static SessionTabsState MaterializeDraft(
        SessionTabsState state,
        string sessionId,
        string title)
    {
        if (!state.Tabs.Contains(sessionId))
        {
            return state;
        }

        var labels = new Dictionary<string, string>(state.Labels)
        {
            [sessionId] = string.IsNullOrWhiteSpace(title) ? sessionId : title
        };

        return new SessionTabsState(
            state.Tabs,
            state.ActiveId,
            labels,
            state.Drafts.Where(id => id != sessionId).ToList());
    }

    public static string? NormalizeSessionId(string raw)
    {
        var id = raw.Trim();
        return id.Length is > 0 and <= SessionIdMaxChars && SessionIdPattern().IsMatch(id)
            ? id
            : null;
    }

    public static string ShortSessionId(
        string id,
        int maxChars = Cst.TuiLimits.SessionTabLabelChars) =>
        id.Length <= maxChars ? id : $"{id[..maxChars]}…";
}