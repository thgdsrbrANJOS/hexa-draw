using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw.Views;

/// <summary>Conteúdo da janela de Ajuda (F1): como começar, as ferramentas e todos os atalhos.</summary>
public static class HelpContent
{
    public static List<SettingsWindow.Section> Sections() =>
    [
        new("start", "\uE768", L.T("Começar", "Getting started"), L.T("Do primeiro traço ao Word.", "From the first line to Word."), Page(
            Step(L.T("Desenhe", "Draw"), L.T("Escolha a ligação simples e clique na página: aparece uma ligação. Clique na ponta de um átomo para continuar, ou arraste para escolher a direção. Clicar no meio de uma ligação troca simples, dupla e tripla.",
                "Pick the single bond and click the page: a bond appears. Click the end of an atom to continue, or drag to choose the direction. Clicking the middle of a bond cycles single, double and triple.")),
            Step(L.T("Troque os átomos", "Change atoms"), L.T("Com o mouse sobre um átomo, tecle o elemento: O, N, S, F, L (cloro), B (bromo), I. Shift+S é selênio e Shift+T, telúrio. + e − mudam a carga.",
                "With the mouse over an atom, press the element key: O, N, S, F, L (chlorine), B (bromine), I. Shift+S is selenium and Shift+T is tellurium. + and − change the charge.")),
            Step(L.T("Escreva grupos", "Type groups"), L.T("Com a ferramenta Texto, clique num átomo e escreva OMe, CO2H, Boc, 13CH3, ou R1.", "With the Text tool, click an atom and type OMe, CO2H, Boc, 13CH3, or R1.")),
            Step(L.T("Busque pronto", "Look it up"), L.T("No campo do alto (Ctrl+K), escreva o nome em inglês, o número CAS ou o SMILES. A busca usa a internet; desenhar, ver em 3D e as propriedades, não.", "In the field at the top (Ctrl+K), type the English name, the CAS number or the SMILES. The search uses the internet; drawing, 3D and properties do not.")),
            Step(L.T("Leve para o Word", "Take it to Word"), L.T("Copie com Ctrl+C e cole no Word ou no PowerPoint. Um clique duplo no desenho colado abre o HexaDraw para editar.", "Copy with Ctrl+C and paste into Word or PowerPoint. Double-clicking the pasted drawing opens HexaDraw to edit it.")))),
        new("draw", "\uE70F", L.T("Desenhar", "Drawing"), L.T("Ligações, anéis, coordenação e estereoquímica.", "Bonds, rings, coordination and stereochemistry."), Page(
            Step(L.T("Ângulo livre", "Free angle"), L.T("Segure Alt ao arrastar para sair do encaixe de ângulos.", "Hold Alt while dragging to leave angle snapping.")),
            Step(L.T("Ligação perpendicular", "Perpendicular bond"), L.T("Com uma ferramenta de ligação, clique logo ao lado do meio de uma ligação de anel, dupla ou tripla. Com R1 na ponta, é um substituinte de posição variável; com um metal numa dupla ou tripla, é a coordenação η².",
                "With a bond tool, click just beside the middle of a ring, double or triple bond. With R1 on the tip it is a variable-position substituent; with a metal on a double or triple bond it is η² coordination.")),
            Step(L.T("Coordenação ηⁿ", "ηⁿ coordination"), L.T("Ferramenta Ligação háptica: arraste até o metal a partir do centro de um anel, do meio de uma dupla ou tripla (η²), do carbono do meio de uma alila (η³) ou da ligação do meio de um dieno (η⁴). Ou selecione os átomos e use o botão direito.",
                "Hapto bond tool: drag to the metal from the center of a ring, the middle of a double or triple bond (η²), the middle carbon of an allyl (η³) or the middle bond of a diene (η⁴). Or select the atoms and right-click.")),
            Step(L.T("Isótopos", "Isotopes"), L.T("Botão direito num átomo, Isótopo; ou escreva 13C, 18F, 15NH2. D e T são o hidrogênio 2 e 3. A massa e a fórmula levam em conta.",
                "Right-click an atom, Isotope; or type 13C, 18F, 15NH2. D and T are hydrogen 2 and 3. The mass and formula take them into account.")),
            Step(L.T("R/S e E/Z", "R/S and E/Z"), L.T("Os centros com cunha ou tracejada e as duplas aparecem em Propriedades. Para escrever no desenho, ligue Mostrar R/S e E/Z no menu Página e desenho.",
                "Centers with a wedge or hash and double bonds are listed in Properties. To write them on the drawing, turn on Show R/S and E/Z in the Page and drawing menu.")),
            Step(L.T("Apagar", "Erase"), L.T("Clique numa ligação e tecle Del: sai só a ligação. Com a borracha, clique ou arraste por cima do que quer apagar.",
                "Click a bond and press Del: only the bond goes away. With the eraser, click or drag over what you want to erase.")),
            Step(L.T("Arrumar", "Tidy up"), L.T("Selecione a molécula e use Otimizar 2D (Ctrl+Shift+K).", "Select the molecule and use Clean 2D (Ctrl+Shift+K).")))),
        new("docs", "\uE8F4", L.T("Documentos e conjuntos", "Documents and sets"), L.T("Abas, vários desenhos num arquivo só e salvamento automático.", "Tabs, several drawings in one file and AutoSave."), Page(
            Step(L.T("Abas", "Tabs"), L.T("Cada desenho abre numa aba. Arraste a aba para mudar de lugar, dê um clique duplo para renomear e use o botão direito para escolher uma cor.",
                "Each drawing opens in a tab. Drag the tab to move it, double-click to rename it and right-click to pick a color.")),
            Step(L.T("Conjunto de documentos", "Document set"), L.T("Vários desenhos num arquivo .hxd só, como os slides de uma apresentação. Abra a coluna à esquerda e clique em Novo documento, ou use o botão Conjunto. O conjunto ocupa uma aba, e a coluna mostra os documentos dele.",
                "Several drawings in a single .hxd file, like the slides of a presentation. Open the column on the left and click New document, or use the Set button. The set takes one tab, and the column shows its documents.")),
            Step(L.T("Na coluna", "In the column"), L.T("Clique num documento para abri-lo. Com ele selecionado, Ctrl+C e Ctrl+V copiam o documento inteiro e Delete o exclui do conjunto. Arraste para mudar a ordem, ou até as abas para virar um desenho solto.",
                "Click a document to open it. With it selected, Ctrl+C and Ctrl+V copy the whole document and Delete removes it from the set. Drag to change the order, or onto the tabs to make it a single drawing.")),
            Step(L.T("Salvamento automático", "AutoSave"), L.T("O interruptor da barra de cima grava cada alteração no arquivo. Ele vale até fechar o programa. Mesmo desligado, os desenhos ficam nos recentes da tela inicial, então dá para voltar a um que não foi salvo.",
                "The switch on the title bar writes every change to the file. It lasts until you close the program. Even when it is off, drawings stay in the recent list on the start screen, so you can go back to one that was not saved.")),
            Step(L.T("Segundo plano", "Background"), L.T("Em Configurações, Geral, dá para manter o HexaDraw ao lado do relógio depois de fechar a janela. Ele abre na hora na próxima vez; Sair fica no botão direito do ícone.",
                "In Settings, General, you can keep HexaDraw next to the clock after closing the window. It opens instantly next time; Quit is on the icon's right-click menu.")))),
        new("files", "\uE8B7", L.T("Arquivos e impressão", "Files and printing"), L.T("Abrir, salvar, exportar e imprimir.", "Open, save, export and print."), Page(
            Step(L.T("Abrir", "Open"), L.T("O formato do HexaDraw (.hxd), CDX, CDXML, MOL (V2000 e V3000) e SDF. Também dá para colar SMILES e MOL na página.", "HexaDraw's own format (.hxd), CDX, CDXML, MOL (V2000 and V3000) and SDF. You can also paste SMILES and MOL on the page.")),
            Step(L.T("Salvar", "Save"), L.T("O .hxd guarda tudo, inclusive conjuntos. O CDX e o CDXML abrem em outros editores de estruturas e, reabertos aqui, voltam inteiros.", "The .hxd keeps everything, including sets. CDX and CDXML open in other structure editors and, reopened here, come back complete.")),
            Step(L.T("Exportar", "Export"), L.T("PDF, PNG, SVG e EMF para figuras; MOL, SDF, SMILES, CDX e CDXML para outros programas.", "PDF, PNG, SVG and EMF for figures; MOL, SDF, SMILES, CDX and CDXML for other programs.")),
            Step(L.T("Imprimir", "Print"), L.T("Ctrl+P mostra a folha antes: a página toda ou só a seleção, no tamanho real ou ajustada ao papel.", "Ctrl+P shows the sheet first: the whole page or just the selection, at actual size or fitted to the paper.")),
            Step(L.T("Procurar", "Find"), L.T("Ctrl+F acha átomos, grupos e textos no desenho. N acha os nitrogênios; OMe, os grupos; uma palavra, os textos.", "Ctrl+F finds atoms, groups and text in the drawing. N finds nitrogens; OMe, the groups; a word, the text.")))),
        new("keys", "\uE765", L.T("Atalhos", "Shortcuts"), L.T("Todas as teclas do HexaDraw.", "Every HexaDraw key."), Keys()),
    ];

    /// <summary>Os atalhos, em grupos (também usados pelo autoteste, que confere se cada um funciona).</summary>
    public static IReadOnlyList<(string Title, (string Keys, string What)[] Items)> Shortcuts() =>
    [
        (L.T("Arquivo", "File"),
        [
            ("Ctrl+N", L.T("Novo desenho", "New drawing")), ("Ctrl+O", L.T("Abrir", "Open")), ("Ctrl+S", L.T("Salvar", "Save")), ("Ctrl+Shift+S", L.T("Salvar como", "Save as")),
            ("Ctrl+P", L.T("Imprimir", "Print")), ("Ctrl+W", L.T("Fechar o documento", "Close the document")), ("Ctrl+Tab", L.T("Próximo documento", "Next document")), ("F1", L.T("Esta ajuda", "This help")),
        ]),
        (L.T("Editar", "Edit"),
        [
            ("Ctrl+Z", L.T("Desfazer", "Undo")), ("Ctrl+Y", L.T("Refazer", "Redo")), ("Ctrl+C", L.T("Copiar para o Word", "Copy to Word")), ("Ctrl+X", L.T("Recortar", "Cut")), ("Ctrl+V", L.T("Colar", "Paste")), ("Ctrl+D", L.T("Duplicar a seleção", "Duplicate the selection")),
            ("Ctrl+A", L.T("Selecionar tudo", "Select all")), ("Del", L.T("Excluir (ou Backspace)", "Delete (or Backspace)")), ("Esc", L.T("Cancelar ou voltar a Selecionar", "Cancel or go back to Select")),
            ("Ctrl+F", L.T("Procurar no desenho", "Find in the drawing")), ("F3", L.T("Próximo achado (Shift+F3, o anterior)", "Next match (Shift+F3, the previous one)")),
            ("Ctrl+K", L.T("Buscar por nome, CAS ou SMILES", "Search by name, CAS or SMILES")),
        ]),
        (L.T("Sobre um átomo ou ligação", "Over an atom or bond"),
        [
            ("C N O S P F I H", L.T("Troca o elemento", "Changes the element")), ("L  B", L.T("Cloro e bromo", "Chlorine and bromine")), ("+  −", L.T("Muda a carga", "Changes the charge")), ("1  2  3", L.T("Ordem da ligação", "Bond order")),
        ]),
        (L.T("Organizar", "Arrange"),
        [
            (L.T("Setas", "Arrow keys"), L.T("Mover um pouco (com Shift, mais)", "Nudge (with Shift, more)")), ("Ctrl+G", L.T("Agrupar", "Group")), ("Ctrl+Shift+G", L.T("Desagrupar", "Ungroup")),
            ("Ctrl+]", L.T("Avançar (com Shift, para frente de tudo)", "Bring forward (with Shift, to front)")), ("Ctrl+[", L.T("Recuar (com Shift, para trás de tudo)", "Send backward (with Shift, to back)")),
            ("Ctrl+Alt+→ ←", L.T("Girar 90°", "Rotate 90°")), ("Ctrl+Alt+H", L.T("Espelhar na horizontal", "Flip horizontally")),
            ("Ctrl+Alt+Shift+L C R", L.T("Alinhar à esquerda, ao centro, à direita", "Align left, center, right")), ("Ctrl+Alt+Shift+T M B", L.T("Alinhar em cima, no meio, embaixo", "Align top, middle, bottom")),
            ("Ctrl+Alt+Shift+H V", L.T("Distribuir na horizontal, na vertical", "Distribute horizontally, vertically")), ("Ctrl+Shift+K", L.T("Otimizar 2D", "Clean 2D")),
        ]),
        (L.T("Ver", "View"),
        [
            ("Ctrl++  Ctrl+−", L.T("Aproximar e afastar (ou Ctrl e a roda do mouse)", "Zoom in and out (or Ctrl and the mouse wheel)")), ("Ctrl+0", L.T("Zoom padrão", "Default zoom")), ("Ctrl+3", L.T("Ver em 3D", "View in 3D")),
            ("Ctrl+R", L.T("Régua", "Ruler")), ("Ctrl+Alt+G", L.T("Grade", "Grid")), ("Ctrl+H", L.T("Guias inteligentes", "Smart guides")), ("Ctrl+Shift+E", L.T("Encaixe de ângulos", "Angle snapping")),
        ]),
    ];

    private static StackPanel Page(params UIElement[] parts)
    {
        var p = new StackPanel();
        foreach (var e in parts) p.Children.Add(e);
        return p;
    }

    private static StackPanel Step(string title, string text)
    {
        var p = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        p.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) });
        p.Children.Add(new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        return p;
    }

    private static StackPanel Keys()
    {
        var p = new StackPanel();
        foreach (var (title, items) in Shortcuts())
        {
            p.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, p.Children.Count == 0 ? 0 : 18, 0, 6) });
            foreach (var (keys, what) in items)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 1), MinHeight = 28 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var k = new Border
                {
                    CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Padding = new Thickness(7, 2, 7, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = keys, FontSize = 12 },
                };
                k.SetResourceReference(Border.BackgroundProperty, "B.Surface");
                k.SetResourceReference(Border.BorderBrushProperty, "B.Border");
                var t = new TextBlock { Text = what, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(t, 1);
                row.Children.Add(k);
                row.Children.Add(t);
                p.Children.Add(row);
            }
        }
        return p;
    }
}
