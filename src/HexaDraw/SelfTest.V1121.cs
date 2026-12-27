using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Views;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw;

/// <summary>
/// Testes do arrastar e soltar documentos (1.12.1): pôr um documento em primeiro lugar, a linha que mostra onde ele
/// entra, a prévia que acompanha o mouse e o desenho de uma aba solta que passa a fazer parte de um conjunto.
/// </summary>
public static partial class SelfTest
{
    private static void RunDragAndDrop(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Arrastar na coluna: primeiro lugar, meio e fim", () => ReorderTest(main));
        Try(report, "Linha de inserção: aparece no vão certo e some ao soltar", () => DropLineTest(main));
        Try(report, "Desenho de uma aba entra no conjunto (e dois soltos viram conjunto)", () => JoinSetTest(main));
        Try(report, "Prévia que acompanha o mouse", DragGhostTest);
        Try(report, "Botão Apoie o Projeto: a escrita não encosta na borda", () => DonateRoomTest(main));
        Try(report, "Fotos do arraste: a linha e a prévia", () => DragLookTest(main, folder));
    }

    /// <summary>Tira as fotos do arraste para conferência: a linha de inserção na coluna e a prévia que vai no mouse.</summary>
    private static (bool Ok, string Note) DragLookTest(MainWindow main, string folder) => Checked(check =>
    {
        var set = ThreeDocs(main);
        var panel = main.SetPanelForTest;
        panel.UpdateLayout();
        panel.ShowLineForTest(1);
        main.Root.UpdateLayout();
        Snapshot(main, System.IO.Path.Combine(folder, "arrasto-linha.png"));
        check(panel.LineAtForTest == 1, "a linha não ficou no segundo vão para a foto");
        var bounds = panel.CardBoundsForTest;
        var top = panel.LineTopForTest;
        check(bounds.Count == 3 && top > bounds[0].Top + bounds[0].Height - 2 && top < bounds[1].Top + 2,
            $"a linha ficou em {top:0.#}, fora do vão entre {bounds[0].Top + bounds[0].Height:0.#} e {bounds[1].Top:0.#}");
        panel.HideLineForTest();
        var ghost = DragGhost.Show(DocumentSetPanel.PreviewOf(set.Documents[0]), "Etapa 1");
        check(ghost is not null, "a prévia do arraste não abriu");
        if (ghost is not null)
        {
            ghost.Card.UpdateLayout();
            SnapshotVisual(ghost.Card, System.IO.Path.Combine(folder, "arrasto-previa.png"));
            ghost.Close();
        }
        CloseAll(main);
    }, "linha de inserção e prévia fotografadas");

    /// <summary>Monta um conjunto de três documentos para os testes de arraste.</summary>
    private static DocumentSet ThreeDocs(MainWindow main)
    {
        CloseAll(main);
        main.NewDocument(SmilesReader.Read("CCO"));
        main.AddToSetForTest();                      // nasce o conjunto, com dois documentos
        main.AddToSetForTest();                      // e um terceiro
        var set = main.SetForTest!;
        for (var i = 0; i < set.Documents.Count; i++) set.Documents[i].CustomName = $"Etapa {i + 1}";
        main.SyncSetPanel(rebuild: true);
        return set;
    }

    private static string Order(DocumentSet set) => string.Join(", ", set.Documents.Select(d => d.CustomName));

    private static (bool Ok, string Note) ReorderTest(MainWindow main) => Checked(check =>
    {
        var set = ThreeDocs(main);
        check(set.Documents.Count == 3, $"o conjunto de teste tem {set.Documents.Count} documentos");
        if (set.Documents.Count != 3) return;
        var third = set.Documents[2];

        // O que não funcionava: largar o último documento acima do primeiro cartão (vão 0).
        main.JoinIntoSetForTest(third, 0);
        check(Order(set) == "Etapa 3, Etapa 1, Etapa 2", $"para o primeiro lugar: {Order(set)}");

        // Do primeiro para o fim (vão 3, depois do último cartão).
        main.JoinIntoSetForTest(set.Documents[0], 3);
        check(Order(set) == "Etapa 1, Etapa 2, Etapa 3", $"para o fim: {Order(set)}");

        // Para o meio, vindo de cima e vindo de baixo: o vão é sempre onde a linha estava.
        main.JoinIntoSetForTest(set.Documents[0], 2);
        check(Order(set) == "Etapa 2, Etapa 1, Etapa 3", $"de cima para o meio: {Order(set)}");
        main.JoinIntoSetForTest(set.Documents[2], 1);
        check(Order(set) == "Etapa 2, Etapa 3, Etapa 1", $"de baixo para o meio: {Order(set)}");

        // Soltar no mesmo lugar não mexe em nada.
        var same = Order(set);
        main.JoinIntoSetForTest(set.Documents[1], 1);
        main.JoinIntoSetForTest(set.Documents[1], 2);
        check(Order(set) == same, $"soltar no mesmo lugar mudou a ordem: {Order(set)}");

        // As janelas seguem a coluna, senão as abas e a cascata mostrariam outra ordem.
        check(main.Workspace.Windows.Select(w => w.Document).SequenceEqual(set.Documents), "as janelas não seguiram a ordem da coluna");
        CloseAll(main);
    }, "primeiro, meio e fim, com as janelas na mesma ordem");

    private static (bool Ok, string Note) DropLineTest(MainWindow main) => Checked(check =>
    {
        var set = ThreeDocs(main);
        var panel = main.SetPanelForTest;
        panel.UpdateLayout();
        var cards = Cards(panel);
        check(cards.Count == 3, $"a coluna mostra {cards.Count} cartões");
        if (cards.Count != 3) { CloseAll(main); return; }

        // Em cima do primeiro cartão a linha vai para o vão 0; no pé do último, para o vão 3.
        double Middle(int i) => cards[i].TranslatePoint(new Point(0, 0), cards[0]).Y + cards[i].ActualHeight / 2;
        check(main.LineAtForTest(Middle(0) - 10) == 0, "acima do primeiro cartão a linha não foi para o primeiro vão");
        check(main.LineAtForTest(Middle(0) + 10) == 1, "abaixo da metade do primeiro cartão a linha não desceu um vão");
        check(main.LineAtForTest(Middle(2) + 40) == 3, "no pé da lista a linha não foi para o fim");

        panel.ShowLineForTest(0);
        check(panel.LineAtForTest == 0, "a linha não apareceu no primeiro vão");
        check(LineTop(panel) < cards[0].TranslatePoint(new Point(0, 0), cards[0].Parent as UIElement ?? panel).Y + 1, "a linha do primeiro vão ficou abaixo do primeiro cartão");
        panel.ShowLineForTest(2);
        check(panel.LineAtForTest == 2, "a linha não andou até o terceiro vão");
        panel.HideLineForTest();
        check(panel.LineAtForTest == -1, "a linha não sumiu ao soltar");
        CloseAll(main);
    }, "o vão certo pela altura do mouse, e a linha some no fim");

    private static List<Border> Cards(DocumentSetPanel panel) =>
        Descendants(panel).OfType<Border>().Where(b => b.Child is StackPanel s && s.Children.Count == 2 && s.Children[0] is Border { Child: Image }).ToList();

    private static double LineTop(DocumentSetPanel panel) =>
        Descendants(panel).OfType<Border>().Where(b => b.Height == 3).Select(Canvas.GetTop).DefaultIfEmpty(double.NaN).First();

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    private static (bool Ok, string Note) JoinSetTest(MainWindow main) => Checked(check =>
    {
        // Um conjunto de três e um desenho solto na sua própria aba: o solto entra no meio do conjunto.
        var set = ThreeDocs(main);
        var loose = main.NewDocument(SmilesReader.Read("c1ccccc1O"));
        loose.Document.CustomName = "Fenol";
        main.SyncSetPanel(rebuild: true);
        check(loose.Document.Set is null && main.TabEntriesForTest.Count == 2, "o desenho solto não ficou numa aba própria");

        main.JoinIntoSet(loose.Document, 1, set);
        check(ReferenceEquals(loose.Document.Set, set), "o documento da aba não entrou no conjunto");
        check(Order(set) == "Etapa 1, Fenol, Etapa 2, Etapa 3", $"entrou no lugar errado: {Order(set)}");
        check(loose.Document.FilePath is null, "o documento que entrou continuou com arquivo próprio");
        check(set.IsDirty, "o conjunto não ficou marcado como alterado");
        check(main.TabEntriesForTest.Count == 1, "a aba do desenho solto não sumiu depois de ele entrar no conjunto");
        check(main.Workspace.Windows.Select(w => w.Document).SequenceEqual(set.Documents), "as janelas não seguiram a ordem do conjunto");

        // E volta para fora pelo mesmo caminho (arrastar para as abas).
        main.DropOnTabsForTest(loose.Document, null);
        check(loose.Document.Set is null && main.TabEntriesForTest.Count == 2, "arrastar de volta para as abas não soltou o documento");

        // Dois desenhos soltos: soltar um na coluna do outro começa um conjunto com os dois.
        CloseAll(main);
        var a = main.NewDocument(SmilesReader.Read("CCO"));
        a.Document.CustomName = "Um";
        var b = main.NewDocument(SmilesReader.Read("CCN"));
        b.Document.CustomName = "Dois";
        main.ActivateDocumentForTest(a.Document);
        main.SyncSetPanel(rebuild: true);
        check(main.SetForTest is null, "havia conjunto antes de soltar");
        main.JoinIntoSet(b.Document, 1);
        var born = main.SetForTest;
        check(born is { Documents.Count: 2 }, "soltar um desenho na coluna de outro não começou o conjunto");
        if (born is not null) check(Order(born) == "Um, Dois", $"o conjunto nasceu fora de ordem: {Order(born)}");
        CloseAll(main);
    }, "entra no vão certo, sai pela aba e dois soltos viram conjunto");

    private static (bool Ok, string Note) DragGhostTest() => Checked(check =>
    {
        var ghost = DragGhost.Show(null, "Etapa 1");
        check(ghost is not null && ReferenceEquals(DragGhost.Current, ghost), "a prévia do arraste não apareceu");
        ghost?.Follow();
        ghost?.Close();
        check(DragGhost.Current is null, "a prévia não sumiu no fim do arraste");
        // Fechar duas vezes (soltar e cancelar no mesmo arraste) não pode estourar.
        ghost?.Close();
    }, "aparece, acompanha o cursor e some no fim");

    private static (bool Ok, string Note) DonateRoomTest(MainWindow main) => Checked(check =>
    {
        var button = main.DonateButtonForTest;
        var text = main.DonateTextForTest;
        main.UpdateLayout();
        button.UpdateLayout();
        check(button.ActualWidth > 0 && text.ActualWidth > 0, "o botão de apoio não foi medido");
        if (button.ActualWidth <= 0) return;
        var right = button.TranslatePoint(new Point(button.ActualWidth, 0), button).X
                  - text.TranslatePoint(new Point(text.ActualWidth, 0), button).X;
        var left = text.TranslatePoint(new Point(0, 0), button).X;
        check(right >= 10, $"a escrita termina a {right:0.#} px da borda direita");
        check(left >= 10, $"o ícone começa a {left:0.#} px da borda esquerda");
    }, "folga dos dois lados entre a escrita e a borda");
}
