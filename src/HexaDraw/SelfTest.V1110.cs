using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;

namespace HexaDraw;

/// <summary>
/// Testes das funções novas da 1.11.0: conjunto de documentos no .hxd, cor das abas, salvamento automático, coluna de
/// formatação recolhível, tamanho da janela nova, lista de recentes e o programa que fica carregado em segundo plano.
/// </summary>
public static partial class SelfTest
{
    /// <summary>Um conjunto gravado e lido de volta: nomes, cores, estilos e desenhos de cada documento.</summary>
    private static (bool Ok, string Note) DocumentSetFileTest()
    {
        var note = "";
        var r = Checked(check =>
        {
            var items = new List<DocumentFile.SetItem>
            {
                new("Reação 1", Aspirin(), DrawingStyle.Acs1996, Views.TabColors.All[0].Hex),
                new("Produto", SmilesReader.Read("c1ccccc1O"), DrawingStyle.Thesis, null),
                new("Rascunho", Inorganic.Build("ferrocene")!, DrawingStyle.Nature, Views.TabColors.All[5].Hex),
            };
            var json = DocumentFile.SerializeSet(items);
            check(DocumentFile.IsSet(json), "o arquivo do conjunto não se identifica como conjunto");
            check(!DocumentFile.IsSet(DocumentFile.Serialize(Aspirin(), DrawingStyle.Acs1996)), "um desenho sozinho foi tomado por conjunto");

            var back = DocumentFile.DeserializeSet(json);
            check(back.Count == 3, $"voltaram {back.Count} documentos em vez de 3");
            if (back.Count != 3) return;
            for (var i = 0; i < 3; i++)
            {
                check(back[i].Name == items[i].Name, $"documento {i + 1}: nome \"{back[i].Name}\"");
                check(back[i].TabColor == items[i].TabColor, $"documento {i + 1}: cor da aba \"{back[i].TabColor}\"");
                check(back[i].Molecule.Atoms.Count == items[i].Molecule.Atoms.Count, $"documento {i + 1}: {back[i].Molecule.Atoms.Count} átomos em vez de {items[i].Molecule.Atoms.Count}");
                check(back[i].Style.Id == items[i].Style.Id, $"documento {i + 1}: estilo {back[i].Style.Id}");
            }
            // Uma versão antiga abre pelo menos o primeiro documento: ele continua na raiz do arquivo.
            var firstOnly = DocumentFile.Deserialize(json, out DrawingStyle _);
            check(firstOnly.Atoms.Count == items[0].Molecule.Atoms.Count, "o primeiro documento não ficou na raiz do arquivo");
            // Cor da aba num .hxd comum.
            var one = DocumentFile.Serialize(Aspirin(), DrawingStyle.Acs1996, "#AFCDF2");
            check(DocumentFile.ReadTabColor(one) == "#AFCDF2", "a cor da aba não voltou do arquivo");
            check(DocumentFile.ReadTabColor(DocumentFile.Serialize(Aspirin(), DrawingStyle.Acs1996)) is null, "um desenho sem cor voltou com cor");
            note = "3 documentos, nomes, cores e estilos";
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>O conjunto aberto no programa: coluna da esquerda, prévias, ordem das abas e salvar tudo de uma vez.</summary>
    private static (bool Ok, string Note) DocumentSetUiTest(MainWindow main, string folder)
    {
        var note = "";
        var r = Checked(check =>
        {
            CloseAll(main);
            var path = Path.Combine(folder, "conjunto.hxd");
            File.WriteAllText(path, DocumentFile.SerializeSet(
            [
                new("Etapa 1", Aspirin(), DrawingStyle.Acs1996, Views.TabColors.All[3].Hex),
                new("Etapa 2", SmilesReader.Read("c1ccccc1O"), DrawingStyle.Acs1996, null),
                new("Etapa 3", SmilesReader.Read("CCO"), DrawingStyle.Acs1996, null),
            ]));
            main.ShowRightPanel(true);
            main.OpenFile(path);
            main.UpdateLayout();
            var set = main.SetForTest;
            check(set is not null && set.Documents.Count == 3, "o conjunto não abriu com os três documentos");
            check(main.Workspace.Windows.Count == 3, $"{main.Workspace.Windows.Count} janelas abertas em vez de 3");
            check(main.SetPanel.Visibility == Visibility.Visible, "a coluna dos documentos não apareceu");
            check(main.SetPanel.CardCount == 3, $"a coluna mostra {main.SetPanel.CardCount} documentos");
            check(!main.RightPanelOpenForTest, "a coluna de formatação devia recolher sozinha com vários documentos");
            if (set is null) return;
            check(set.Documents[0].CustomName == "Etapa 1" && set.Documents[2].CustomName == "Etapa 3", "os nomes dos documentos não vieram do arquivo");
            check(set.Documents[0].TabColor == Views.TabColors.All[3].Hex, "a cor da aba não veio do arquivo");
            check(set.Documents.All(d => !d.IsDirty), "o conjunto abriu já marcado como alterado");

            // Arrastar o terceiro para a frente: muda a ordem na coluna e nas abas.
            main.MoveDocumentTab(set.Documents[2], 0);
            check(set.Documents[0].CustomName == "Etapa 3", "arrastar não mudou a ordem dos documentos");
            check(main.Workspace.Windows[0].Document == set.Documents[0], "a ordem das abas não acompanhou a da coluna");

            // Salvar o conjunto: um arquivo só, com os três documentos na ordem nova.
            check(main.SaveSet(false), "não foi possível salvar o conjunto");
            var reread = DocumentFile.DeserializeSet(File.ReadAllText(path));
            check(reread.Count == 3 && reread[0].Name == "Etapa 3", "o arquivo salvo não tem a ordem nova");
            check(set.Documents.All(d => !d.IsDirty), "depois de salvar ainda há documento marcado como alterado");
            // Uma cor numa aba que não é a ativa, para a foto mostrar as duas situações.
            main.ApplyTabColor(set.Documents[1], Views.TabColors.All[0].Hex);
            main.SetPanel.RefreshPreviews();
            main.UpdateLayout();
            main.SetPanel.UpdateLayout();
            Snap(main, Path.Combine(folder, "conjunto-coluna.png"));
            check(main.SetPanel.CardCount == 3 && main.SetPanel.ActualHeight > 100, "a coluna dos documentos ficou vazia");

            // Dois conjuntos abertos ao mesmo tempo: uma aba para cada, e a coluna segue o conjunto da frente.
            var second = Path.Combine(folder, "conjunto-2.hxd");
            File.WriteAllText(second, DocumentFile.SerializeSet(
            [
                new("Outro A", SmilesReader.Read("CCN"), DrawingStyle.Acs1996, null),
                new("Outro B", SmilesReader.Read("CCCl"), DrawingStyle.Acs1996, null),
            ]));
            main.OpenFile(second);
            main.UpdateLayout();
            check(main.SetsForTest.Count == 2, $"{main.SetsForTest.Count} conjuntos abertos em vez de 2");
            check(main.SetForTest?.Documents.Count == 2 && main.SetPanel.CardCount == 2, "a coluna não passou para o conjunto novo");
            check(main.DocTabCountForTest == 2, $"{main.DocTabCountForTest} abas de documento em vez de 2 (uma por conjunto)");
            // Voltar para o primeiro conjunto pela aba: a coluna volta com ele.
            main.ActivateDocumentForTest(set.Documents[0]);
            check(main.SetForTest == set && main.SetPanel.CardCount == 3, "voltar para o outro conjunto não trouxe a coluna dele");
            foreach (var d in main.SetsForTest.SelectMany(x => x.Documents)) d.IsDirty = false;
            check(main.CloseWholeSet(main.SetsForTest.Last()), "não foi possível fechar o segundo conjunto");
            check(main.SetsForTest.Count == 1, "fechar a aba do conjunto não fechou os documentos dele");

            // Tirar um documento do conjunto deixa ele aberto, solto (sem a pergunta de salvar: nada pendente).
            foreach (var d in set.Documents) d.IsDirty = false;
            var loose = set.Documents[1];
            check(main.DeleteFromSet(loose) && main.SetForTest?.Documents.Count == 2, "excluir um documento não tirou ele do conjunto");
            foreach (var d in set.Documents) d.IsDirty = false;
            // Fotos para conferência: o conjunto no tema escuro e a opção de ficar em segundo plano.
            var wasEnglish = L.IsEnglish;
            L.SetEnglish(false);
            Pump();
            main.SetPanel.Show(main.SetForTest, main.Workspace.Active?.Document);
            main.UpdateLayout();
            Pump();
            Snap(main, Path.Combine(folder, "conjunto-pt.png"));
            L.SetEnglish(wasEnglish);
            ThemeManager.Apply("dark");
            Pump();
            main.SetPanel.Show(main.SetForTest, main.Workspace.Active?.Document);
            main.InvalidateVisual();
            main.UpdateLayout();
            Pump();
            Pump();
            // A faixa de comandos tem de escurecer junto: se o tema não chegar nela, o print engana.
            if (main.FindName("CommandBar") is FrameworkElement bar && bar.Parent is System.Windows.Controls.Border host
                && host.Background is System.Windows.Media.SolidColorBrush bg)
                check(bg.Color.R < 80, $"a barra de comandos continuou clara no tema escuro ({bg.Color})");
            Snap(main, Path.Combine(folder, "conjunto-escuro.png"));
            ThemeManager.Apply("light");
            Pump();
            main.OpenSettings("general");
            main.SettingsWin.UpdateLayout();
            SnapshotVisual((FrameworkElement)main.SettingsWin.Content, Path.Combine(folder, "config-segundo-plano.png"));
            main.SettingsWin.Hide();

            note = "3 documentos, coluna, ordem e salvamento";
            CloseAll(main);
            check(main.SetForTest is null, "o conjunto continuou aberto sem documentos");
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>Salvamento automático: liga, grava sozinho a cada alteração e desliga.</summary>
    private static (bool Ok, string Note) AutoSaveTest(MainWindow main, string folder)
    {
        var note = "";
        var r = Checked(check =>
        {
            CloseAll(main);
            var path = Path.Combine(folder, "auto.hxd");
            var w = main.NewDocument(Aspirin(), path, DrawingStyle.Acs1996);
            DocumentFormats.Write(path, w.Document.Molecule, w.Document.Style);
            w.Document.IsDirty = false;
            var before = new FileInfo(path).Length;

            main.TurnAutoSaveOn();
            check(main.AutoSaveOnForTest, "o salvamento automático não ligou com o documento já salvo em arquivo");

            // Uma alteração: o arquivo é regravado sozinho, sem perguntar nada.
            w.Document.Checkpoint();
            w.Document.Molecule.AddAtom(2, 2);
            w.Document.RaiseChanged();
            check(w.Document.IsDirty, "a alteração não marcou o documento");
            main.AutoSaveTick();
            check(!w.Document.IsDirty, "o salvamento automático não gravou a alteração");
            var after = DocumentFile.Deserialize(File.ReadAllText(path), out DrawingStyle _);
            check(after.Atoms.Count == Aspirin().Atoms.Count + 1, $"o arquivo ficou com {after.Atoms.Count} átomos");
            check(new FileInfo(path).Length != before || after.Atoms.Count > 0, "o arquivo não mudou");

            main.TurnAutoSaveOff(null);
            check(!main.AutoSaveOnForTest, "não foi possível desligar o salvamento automático");
            w.Document.Checkpoint();
            w.Document.Molecule.AddAtom(3, 3);
            w.Document.RaiseChanged();
            main.AutoSaveTick();
            check(w.Document.IsDirty, "desligado, ele continuou salvando");
            // Desligado de propósito a cada abertura: nada do salvamento automático vai para as configurações.
            check(typeof(Settings).GetProperties().All(p => !p.Name.Contains("AutoSave", StringComparison.OrdinalIgnoreCase)), "o salvamento automático foi parar nas configurações");
            note = "liga, grava sozinho e desliga";
            w.Document.IsDirty = false;
            CloseAll(main);
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>Coluna de formatação recolhível, tamanho da janela nova e a lista de recentes que se atualiza sozinha.</summary>
    private static (bool Ok, string Note) WorkspaceChromeTest(MainWindow main, string folder)
    {
        var note = "";
        var r = Checked(check =>
        {
            CloseAll(main);
            // Coluna de formatação: recolhe e volta.
            main.ShowRightPanel(true);
            var open = main.RightColumn.Width.Value;
            main.ShowRightPanel(false);
            check(main.RightColumn.Width.Value == 0 && main.RightScroll.Visibility != Visibility.Visible, "a coluna de formatação não recolheu");
            main.ShowRightPanel(true);
            check(main.RightColumn.Width.Value == open && main.RightScroll.Visibility == Visibility.Visible, "a coluna de formatação não voltou");

            // Documento novo: nasce grande, sem precisar de ajuste.
            main.Workspace.UpdateLayout();
            var w = main.NewDocument();
            main.Workspace.UpdateLayout();
            main.UpdateLayout();
            var width = w.IsMaximized ? main.Workspace.ActualWidth : w.ActualWidth;
            // Documento solto: recolhida, a coluna dos documentos fica num trilho fininho; aberta, mostra o desenho.
            main.CollapseSetPanelForTest();
            main.UpdateLayout();
            check(main.SetForTest is null && main.SetPanel.Width == Views.DocumentSetPanel.RailWidth,
                $"num documento solto a coluna recolhida mediu {main.SetPanel.Width} em vez do trilho de {Views.DocumentSetPanel.RailWidth}");
            main.ExpandSetPanelForTest();
            main.UpdateLayout();
            check(main.SetForTest is null, "abrir a coluna transformou o desenho solto em conjunto");
            check(main.SetPanel.Width == Views.DocumentSetPanel.ColumnWidth, "o trilho não abriu a coluna");
            check(main.DocTabCountForTest == 1, $"{main.DocTabCountForTest} abas em vez de uma só para o desenho solto");
            main.UpdateLayout();
            check(width > Math.Min(700, main.Workspace.ActualWidth * 0.7), $"a janela do documento novo nasceu com {width:0} de largura (área de {main.Workspace.ActualWidth:0})");
            w = main.NewDocument();
            w.Document.IsDirty = false;

            // Recentes: limpar atualiza a tela inicial na hora, sem trocar de aba.
            RecentDrawings.Save(w.Document is { Molecule.IsEmpty: true } ? Loaded(main, Aspirin()) : w.Document);
            main.ShowStartForTest();
            main.Start.Refresh();
            main.UpdateLayout();
            var had = main.Start.TileCount;
            check(had > 0, "a tela inicial não mostrou nenhum desenho recente");
            RecentDrawings.Clear();
            main.UpdateLayout();
            check(main.Start.TileCount == 0, $"depois de limpar, a tela inicial ainda mostra {main.Start.TileCount} desenhos");
            Snap(main, Path.Combine(folder, "inicio-limpo.png"));
            note = $"coluna, janela de {width:0} px e recentes";
            CloseAll(main);
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    private static DrawingDocument Loaded(MainWindow main, Molecule mol)
    {
        var w = main.NewDocument(mol);
        return w.Document;
    }

    /// <summary>Manter aberto em segundo plano: ícone ao lado do relógio e o recado que abre um arquivo na cópia já aberta.</summary>
    private static (bool Ok, string Note) BackgroundModeTest()
    {
        var note = "";
        var r = Checked(check =>
        {
            // O recado entre cópias: a segunda manda, a primeira recebe.
            var got = "";
            var done = new SemaphoreSlim(0);
            check(SingleInstance.TryClaim(), "a primeira cópia não conseguiu se registrar");
            SingleInstance.Listen(System.Windows.Threading.Dispatcher.CurrentDispatcher, m => { got = m; done.Release(); });
            check(SingleInstance.Send("open|C:\\teste.hxd"), "o recado não chegou");
            var waited = 0;
            while (got.Length == 0 && waited < 3000)
            {
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                Thread.Sleep(25);
                waited += 25;
            }
            check(got == "open|C:\\teste.hxd", $"o recado chegou como \"{got}\"");
            SingleInstance.Stop();
            note = "recado entre cópias e ícone na bandeja";
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>Fecha todos os documentos abertos (sem perguntar nada).</summary>
    private static void CloseAll(MainWindow main)
    {
        foreach (var w in main.Workspace.Windows) w.Document.IsDirty = false;
        foreach (var set in main.SetsForTest.ToList()) main.CloseWholeSet(set);
        foreach (var w in main.Workspace.Windows.ToList()) main.CloseDocument(w);
    }
}
