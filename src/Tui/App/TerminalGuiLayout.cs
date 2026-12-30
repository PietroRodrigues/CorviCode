// Ancoragem única de todas as views da TUI na API v2.6.0.
// Finalidade: manter tab bar (linha 0), chat, menu integrado, aprovação,
// prompt e status (rodapé) em fluxo vertical real — sem sobreposição nem
// altura zero — inclusive quando o painel de aprovação aparece/desaparece
// durante um turno e quando o menu "/" abre/fecha (FIX_TUI_MENU §4: o menu
// não é mais overlay sobre o chat; o chat cede e recupera espaço).
using CorviCode.Tui.Views;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.App;

public static class TerminalGuiLayout
{
    /// <summary>
    /// Cromo fixo do menu: borda (2) + cabeçalho/pesquisa (MenuHeaderLines)
    /// + rodapé (1). As linhas de item são dinâmicas por cima disso.
    /// </summary>
    private const int MenuChromeRows =
        Cst.TuiLimits.MenuBorderRows + Cst.TuiLimits.MenuHeaderLines + Cst.TuiLimits.MenuFooterRows;

    /// <summary>Margem do toast em relação às bordas da tela (canto superior direito).</summary>
    private const int ToastMargin = 1;

    public static void Apply(
        Window root,
        TabBarView tabBar,
        ChatView chat,
        InputView input,
        StatusBarView status,
        ApprovalView approval,
        CommandMenuView menu,
        ToastView toast)
    {
        Theme.Apply(root);
        Theme.Apply(tabBar);
        Theme.Apply(input);
        Theme.Apply(status);

        root.X = Pos.Absolute(0);
        root.Y = Pos.Absolute(0);
        root.Width = Dim.Fill();
        root.Height = Dim.Fill();

        tabBar.X = Pos.Absolute(0);
        tabBar.Y = Pos.Absolute(0);
        tabBar.Width = Dim.Fill();
        tabBar.Height = Dim.Absolute(1);

        // Rodapé: status em 2 linhas; prompt como painel dedicado acima.
        status.X = Pos.Absolute(0);
        status.Y = Pos.AnchorEnd(Cst.TuiLimits.StatusBarHeight);
        status.Width = Dim.Fill();
        status.Height = Dim.Absolute(Cst.TuiLimits.StatusBarHeight);

        input.X = Pos.Absolute(0);
        input.Y = Pos.AnchorEnd(Cst.TuiLimits.InputPanelMinHeight + Cst.TuiLimits.StatusBarHeight);
        input.Width = Dim.Fill();
        input.Height = Dim.Absolute(Cst.TuiLimits.InputPanelMinHeight);

        // Aprovação fica acima do prompt e só ocupa linhas quando há decisão.
        // Oculta (estado inicial), o Y casa com o topo do input: sem gap
        // fantasma entre chat/menu e prompt (FIX_TUI_MENU §4). O invariant é
        // mantido por UpdateInputLayout quando o painel aparece/some.
        approval.X = Pos.Absolute(0);
        approval.Y = Pos.Top(input);
        approval.Width = Dim.Fill();
        approval.Height = Dim.Absolute(0);
        approval.Visible = false;

        // Fluxo vertical (FIX_TUI_MENU §4): tab bar → chat → menu (quando
        // aberto) → aprovação → prompt → status. O chat preenche da linha 1
        // até o topo do menu; fechado, o menu tem altura 0 ancorado logo
        // acima da aprovação/prompt e o chat ocupa todo o espaço disponível.
        chat.X = Pos.Absolute(0);
        chat.Y = Pos.Absolute(1);
        chat.Width = Dim.Fill();
        chat.Height = Dim.Fill(menu);

        menu.X = Pos.Absolute(0);
        menu.Width = Dim.Fill();
        AnchorMenu(root, approval, menu, visible: false, itemRows: 0);

        // Toast (FIX_TUI_MENU §8): independente do fluxo vertical — flutua
        // no canto superior direito (ShowToast posiciona), não ocupa espaço
        // do layout e não recebe foco. Adicionado por último: desenha por
        // cima de todas as views.
        toast.Visible = false;

        // Ordem de adição = z-order na v2; o menu já não sobrepõe o chat
        // (geometria real, não simulação por ordem de desenho).
        root.Add(tabBar, chat, status, approval, input, menu, toast);
    }

    /// <summary>
    /// Posiciona e exibe o toast no canto superior direito (FIX_TUI_MENU
    /// §8): flutuante — não ocupa espaço do chat/menu/input e não os move;
    /// a largura adapta-se à mensagem e ao espaço disponível e o tamanho
    /// nunca excede os limites da tela. O temporizador de expiração é do
    /// TuiApplication (referência ShowNotice).
    /// </summary>
    public static void ShowToast(
        Window root,
        ToastView toast,
        string title,
        string message)
    {
        var screenWidth = Math.Max(1, root.Frame.Width);
        var screenHeight = Math.Max(1, root.Frame.Height);

        var maxText = Math.Max(8, screenWidth - 2 * ToastMargin) - ToastView.HorizontalChrome;
        var (width, height) = toast.Render(title, message, maxText);

        // Nunca excede a tela: a largura respeita as margens e a altura
        // preserva a linha da tab bar (0).
        width = Math.Min(width, Math.Max(8, screenWidth - 2 * ToastMargin));
        height = Math.Min(height, Math.Max(3, screenHeight - 1));

        toast.X = Pos.AnchorEnd(width + ToastMargin);
        toast.Y = Pos.Absolute(1);
        toast.Width = Dim.Absolute(width);
        toast.Height = Dim.Absolute(height);
        toast.Visible = true;
        root.SetNeedsLayout();
    }

    /// <summary>Oculta o toast (expiração); o fluxo vertical não é afetado.</summary>
    public static void HideToast(ToastView toast) => toast.Visible = false;

    /// <summary>
    /// Ancora o menu integrado ao fluxo vertical: altura dinâmica (cromo +
    /// <paramref name="itemRows"/>), imediatamente acima da aprovação/prompt;
    /// fechado, altura 0 (não ocupa espaço e o chat o preenche até o topo).
    /// O Y referencia Pos.Top(approval), que por sua vez referencia o input —
    /// a cadeia resolve sozinha em redimensionamento do terminal.
    /// </summary>
    public static void AnchorMenu(
        Window root,
        ApprovalView approval,
        CommandMenuView menu,
        bool visible,
        int itemRows)
    {
        var menuHeight = visible ? MenuChromeRows + Math.Max(0, itemRows) : 0;

        menu.Visible = visible;
        menu.Height = Dim.Absolute(menuHeight);
        menu.Y = Pos.Top(approval) - menuHeight;
        root.SetNeedsLayout();
    }

    /// <summary>
    /// Linhas de item que cabem no menu respeitando o piso do chat:
    /// tela − tab(1) − status − input − aprovação − cromo − chat mínimo.
    /// Sem altura de tela montada (boot, antes do primeiro layout), devolve
    /// o teto padrão — mesmas linhas do overlay antigo, sem regressão.
    /// </summary>
    public static int MenuRowsForHeight(
        Window root,
        InputView input,
        ApprovalView approval,
        int itemCount)
    {
        var ceiling = Math.Min(Math.Max(0, itemCount), Cst.TuiLimits.MenuMaxItemRows);

        var screenHeight = root.Frame.Height;
        if (screenHeight <= 0)
        {
            return ceiling;
        }

        var inputHeight = input.Frame.Height > 0
            ? input.Frame.Height
            : Cst.TuiLimits.InputPanelMinHeight;
        var approvalHeight = approval.Visible ? ApprovalView.PanelHeight : 0;

        var available = screenHeight
            - 1 /* tab bar */
            - Cst.TuiLimits.StatusBarHeight
            - inputHeight
            - approvalHeight
            - MenuChromeRows
            - Cst.TuiLimits.MenuChatMinHeight;

        return Math.Clamp(available, 0, ceiling);
    }

    /// <summary>Ajusta prompt/aprovação e recalcula o layout quando a decisão muda.</summary>
    public static void SetApprovalVisible(
        Window root,
        InputView input,
        StatusBarView status,
        ApprovalView approval,
        bool visible)
    {
        approval.Visible = visible;
        approval.Height = Dim.Absolute(visible ? ApprovalView.PanelHeight : 0);
        UpdateInputLayout(root, input, status, approval, input.DesiredHeight);
    }

    public static void UpdateInputLayout(
        Window root,
        InputView input,
        StatusBarView status,
        ApprovalView approval,
        int desiredHeight)
    {
        var approvalHeight = approval.Visible ? ApprovalView.PanelHeight : 0;
        var min = Cst.TuiLimits.InputPanelMinHeight;
        var max = Cst.TuiLimits.InputPanelMaxHeight;
        var height = Math.Clamp(desiredHeight <= 0 ? min : desiredHeight, min, max);

        // Garante espaço mínimo para chat+tab em telas pequenas.
        var maxByWindow = Math.Max(min, root.Frame.Height - Cst.TuiLimits.StatusBarHeight - approvalHeight - 2);
        height = Math.Clamp(height, min, Math.Min(max, maxByWindow));

        input.Height = Dim.Absolute(height);
        input.Y = Pos.AnchorEnd(height + Cst.TuiLimits.StatusBarHeight + approvalHeight);

        // Aprovação oculta não deixa gap fantasma (Y casa com o topo do
        // input e Height=0): o menu, ancorado em Pos.Top(approval), fecha
        // direto sobre o prompt quando não há decisão pendente.
        approval.Y = Pos.Top(input) - approvalHeight;
        root.SetNeedsLayout();
    }
}
