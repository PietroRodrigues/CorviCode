// Ancoragem única de todas as views da TUI na API v2.6.0.
// Finalidade: manter tab bar (linha 0), chat, aprovação, prompt e status
// (rodapé) sem sobreposição nem altura zero, inclusive quando o painel
// de aprovação aparece/desaparece durante um turno.
using CorviCode.Tui.Views;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.App;

public static class TerminalGuiLayout
{
    public static void Apply(
        Window root,
        TabBarView tabBar,
        ChatView chat,
        InputView input,
        StatusBarView status,
        ApprovalView approval,
        CommandMenuView overlay)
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
        approval.X = Pos.Absolute(0);
        approval.Y = Pos.Top(input) - ApprovalView.PanelHeight;
        approval.Width = Dim.Fill();
        approval.Height = Dim.Absolute(0);
        approval.Visible = false;

        // Chat e overlay terminam antes do prompt: Dim.Fill(input) preenche
        // da linha 1 até o topo do input, sem sobrepor a barra de entrada.
        chat.X = Pos.Absolute(0);
        chat.Y = Pos.Absolute(1);
        chat.Width = Dim.Fill();
        chat.Height = Dim.Fill(input);

        overlay.X = Pos.Absolute(0);
        overlay.Y = Pos.Absolute(1);
        overlay.Width = Dim.Fill();
        overlay.Height = Dim.Fill(input);

        // Ordem de adição = z-order na v2 (o último desenha por cima): o menu
        // sobreposto fica acima do chat e do prompt, e o prompt acima do status.
        root.Add(tabBar, chat, status, approval, input, overlay);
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
        approval.Y = Pos.Top(input) - ApprovalView.PanelHeight;
        root.SetNeedsLayout();
    }
}
