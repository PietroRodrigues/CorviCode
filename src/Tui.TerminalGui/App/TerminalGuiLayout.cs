// Ancoragem única de todas as views da TUI na API v2.6.0.
// Finalidade: manter tab bar (linha 0), chat, aprovação, prompt e status
// (última linha) sem sobreposição nem altura zero, inclusive quando o painel
// de aprovação aparece/desaparece durante um turno.
using CorviCode.Tui.Views;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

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

        // Rodapé: status na última linha; prompt ancorado na linha imediatamente
        // acima via Pos.Top(status) - 1 (equivalente a Pos.AnchorEnd(2), mas
        // derivado do próprio status para não haver divergência de offset).
        status.X = Pos.Absolute(0);
        status.Y = Pos.AnchorEnd(1);
        status.Width = Dim.Fill();
        status.Height = Dim.Absolute(1);

        input.X = Pos.Absolute(0);
        input.Y = Pos.Top(status) - 1;
        input.Width = Dim.Fill();
        input.Height = Dim.Absolute(1);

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
        input.Y = Pos.Top(status) - (visible ? ApprovalView.PanelHeight + 1 : 1);
        approval.Y = Pos.Top(input) - ApprovalView.PanelHeight;
        root.SetNeedsLayout();
    }
}
