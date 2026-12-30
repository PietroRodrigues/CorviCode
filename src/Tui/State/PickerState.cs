// Estado puro do seletor sobreposto (sessões, modelos, informações).
// Origem: sessionModal/providerCatalog da TUI OpenTUI (lista + filtro local).
// Finalidade: listar opções navegáveis sem depender de UI; o App consome a escolha.
namespace CorviCode.Tui.State;

public enum PickerKind
{
    None,
    Sessions,

    // FIX_TUI_MENU §6: o kind "Models" foi removido — a seleção de modelos
    // vive dentro do menu integrado (CommandMenu) e o PickerState continua
    // sendo o seletor independente apenas de SESSÕES (Ctrl+O), painéis de
    // informação e listas estáticas.
    Static,
    Info
}

public sealed record PickerItem(string Id, string Label, string Right);

public sealed record PickerState(
    bool Open,
    PickerKind Kind,
    string Title,
    string Query,
    int Index,
    IReadOnlyList<PickerItem> Items)
{
    public static PickerState Closed { get; } = new(
        false,
        PickerKind.None,
        string.Empty,
        string.Empty,
        0,
        []);

    public static PickerState OpenWith(
        string title,
        PickerKind kind,
        IReadOnlyList<PickerItem> items) =>
        new(true, kind, title, string.Empty, 0, items);

    /// <summary>Itens visíveis após o filtro digitado (info não filtra).</summary>
    public IReadOnlyList<PickerItem> VisibleItems =>
        Kind == PickerKind.Info
            ? Items
            : Filter(Items, Query);

    public static IReadOnlyList<PickerItem> Filter(
        IReadOnlyList<PickerItem> items,
        string query) =>
        string.IsNullOrEmpty(query)
            ? items
            : [
                .. items.Where(item =>
                    item.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    item.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            ];

    public PickerState WithQuery(string query) => this with { Query = query, Index = 0 };

    public PickerState Moved(int delta)
    {
        var count = VisibleItems.Count;
        if (count == 0)
        {
            return this with { Index = 0 };
        }

        var next = ((Index + delta) % count + count) % count;
        return this with { Index = next };
    }

    public PickerItem? Current
    {
        get
        {
            var items = VisibleItems;
            return items.Count == 0 ? null : items[Math.Min(Index, items.Count - 1)];
        }
    }
}