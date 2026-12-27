using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;

namespace HexaDraw;

/// <summary>
/// Testes do segundo lote da 1.11.0: a coluna dos documentos que abre e fecha quando a pessoa quer (sem transformar o
/// desenho em conjunto por conta própria), copiar e colar documentos entre conjuntos, levar um documento para uma aba
/// própria, arrastar as abas para reordenar e renomear pela aba (inclusive o arquivo já salvo).
/// </summary>
public static partial class SelfTest
{
    /// <summary>A coluna abre e fecha; o conjunto só nasce quando a pessoa pede "Novo documento".</summary>
    private static (bool Ok, string Note) SetColumnTest(MainWindow main)
    {
        var note = "";
        var answered = Views.Dialog.AutoAnswer;
        var wasOpen = Settings.Current.SetPanelOpen;
        Views.Dialog.AutoAnswer = (_, _) => 0;
        try
        {
            var r = Checked(check =>
            {
                CloseAll(main);
                var w = main.NewDocument(Aspirin());
                main.ActivateDocumentForTest(w.Document);
                main.UpdateLayout();

                // Abrir a coluna num desenho solto: ela mostra o desenho e mais nada acontece.
                main.ExpandSetPanelForTest();
                main.UpdateLayout();
                check(main.SetPanelOpenForTest, "a coluna não abriu");
                check(main.SetForTest is null, "abrir a coluna transformou o desenho em conjunto");
                check(main.SetsForTest.Count == 0, $"{main.SetsForTest.Count} conjuntos existem depois de só abrir a coluna");
                check(w.Document.Set is null, "o documento entrou num conjunto sem a pessoa pedir");
                check(main.SetPanel.CardCount == 1, $"a coluna mostra {main.SetPanel.CardCount} cartões em vez de 1");
                check(Settings.Current.SetPanelOpen, "a coluna aberta não ficou guardada nas configurações");

                // Recolher e abrir de novo, a qualquer momento.
                main.CollapseSetPanelForTest();
                main.UpdateLayout();
                check(!main.SetPanelOpenForTest, "a coluna não recolheu");
                check(!Settings.Current.SetPanelOpen, "a coluna recolhida não ficou guardada");
                check(main.SetPanel.ActualWidth <= Views.DocumentSetPanel.RailWidth + 1, $"recolhida, a coluna ficou com {main.SetPanel.ActualWidth:0} px");
                main.ExpandSetPanelForTest();
                main.UpdateLayout();
                check(main.SetPanelOpenForTest && main.SetPanel.CardCount == 1, "a coluna não abriu de volta");
                check(main.SetForTest is null, "abrir e fechar a coluna acabou criando um conjunto");

                // "Novo documento" na coluna: agora sim o conjunto nasce, com os dois documentos.
                main.AddToSetForTest();
                main.UpdateLayout();
                var set = main.SetForTest;
                check(set is not null && set.Documents.Count == 2, $"o conjunto nasceu com {set?.Documents.Count ?? 0} documentos em vez de 2");
                check(main.SetPanel.CardCount == 2, "a coluna não mostra os dois documentos do conjunto");
                check(main.DocTabCountForTest == 1, $"{main.DocTabCountForTest} abas em vez de 1 (o conjunto é uma aba só)");
                if (set is null) return;

                // Copiar um documento e colar dentro do mesmo conjunto.
                main.CopyDocument(set.Documents[0]);
                check(main.HasCopiedDocumentForTest, "o documento não foi copiado");
                main.PasteDocument(intoSet: true);
                main.UpdateLayout();
                check(set.Documents.Count == 3, $"colar no conjunto deixou {set.Documents.Count} documentos em vez de 3");
                check(set.Documents[2].Molecule.Atoms.Count == Aspirin().Atoms.Count, "o documento colado não trouxe o desenho");
                check(main.DocTabCountForTest == 1, "colar no conjunto criou uma aba a mais");

                // Colar numa aba nova: vira um desenho solto, fora do conjunto.
                main.PasteDocument(intoSet: false);
                main.UpdateLayout();
                check(main.Workspace.Active?.Document.Set is null, "o documento colado numa aba nova ficou dentro do conjunto");
                check(set.Documents.Count == 3, "colar numa aba nova mexeu no conjunto");
                check(main.DocTabCountForTest == 2, $"{main.DocTabCountForTest} abas em vez de 2 (conjunto + desenho colado)");

                // Levar um documento do conjunto para uma aba própria (o mesmo que arrastá-lo para as abas).
                var moved = set.Documents[2];
                main.DropOnTabsForTest(moved, null);
                main.UpdateLayout();
                check(moved.Set is null, "o documento arrastado para as abas continuou no conjunto");
                check(set.Documents.Count == 2, $"o conjunto ficou com {set.Documents.Count} documentos depois de tirar um");
                check(main.DocTabCountForTest == 3, $"{main.DocTabCountForTest} abas em vez de 3 depois de soltar o documento nas abas");
                note = $"coluna abre/fecha sem criar conjunto, conjunto com {set.Documents.Count}, copiar, colar e soltar nas abas";
            }, "");
            return (r.Item1, r.Item1 ? note : r.Item2);
        }
        finally
        {
            Views.Dialog.AutoAnswer = answered;
            Settings.Current.SetPanelOpen = wasOpen;
            main.ShowSetPanel(wasOpen);
        }
    }

    /// <summary>Conjunto em CDX (um arquivo por documento), ordem das abas pelo arrasto e renomear pela aba.</summary>
    private static (bool Ok, string Note) SetSaveAndTabsTest(MainWindow main, string folder)
    {
        var note = "";
        var answered = Views.Dialog.AutoAnswer;
        var asked = new List<string>();
        Views.Dialog.AutoAnswer = (title, _) => { asked.Add(title); return 0; };   // sempre o primeiro botão
        try
        {
            var r = Checked(check =>
            {
                CloseAll(main);
                var path = Path.Combine(folder, "conjunto-cdx.hxd");
                File.WriteAllText(path, DocumentFile.SerializeSet(
                [
                    new("Etapa A", Aspirin(), DrawingStyle.Acs1996, null),
                    new("Etapa B", SmilesReader.Read("c1ccccc1O"), DrawingStyle.Acs1996, null),
                ]));
                main.OpenFile(path);
                main.UpdateLayout();
                var set = main.SetForTest;
                check(set is not null && set.Documents.Count == 2, "o conjunto não abriu com dois documentos");
                if (set is null) return;

                // CDX não guarda conjunto: sai um arquivo por documento, com o nome de cada um.
                var cdx = Path.Combine(folder, "saida.cdx");
                check(main.SaveSetFilesForTest(set, cdx), "não foi possível gravar um CDX por documento");
                var a = Path.Combine(folder, "saida - Etapa A.cdx");
                var b = Path.Combine(folder, "saida - Etapa B.cdx");
                check(File.Exists(a) && File.Exists(b), "os arquivos CDX de cada documento não apareceram");
                check(!File.Exists(cdx), "gravou também um CDX com o nome do conjunto, que não teria todos os documentos");
                if (File.Exists(a))
                {
                    var back = DocumentFormats.ReadCdx(File.ReadAllBytes(a));
                    check(back.Molecule.Atoms.Count == Aspirin().Atoms.Count, $"o CDX do primeiro documento voltou com {back.Molecule.Atoms.Count} átomos");
                }
                check(set.FilePath == path, "gravar os CDX mudou o arquivo do conjunto");

                // Arrastar as abas: o conjunto e um desenho solto trocam de lugar.
                var solto = main.NewDocument(SmilesReader.Read("CCO"));
                main.UpdateLayout();
                var entries = main.TabEntriesForTest;
                check(entries.Count == 2, $"{entries.Count} abas em vez de 2");
                if (entries.Count != 2) return;
                check(ReferenceEquals(entries[0], set) && ReferenceEquals(entries[1], solto), "as abas não começaram na ordem esperada");
                main.DropOnTabsForTest(solto, set);                      // solta a aba do desenho sobre a do conjunto
                main.UpdateLayout();
                entries = main.TabEntriesForTest;
                check(ReferenceEquals(entries[0], solto) && ReferenceEquals(entries[1], set), "arrastar a aba não mudou a ordem");
                main.DropOnTabsForTest(solto, set);                      // e de volta
                main.UpdateLayout();
                check(ReferenceEquals(main.TabEntriesForTest[0], set), "arrastar a aba de volta não funcionou");

                // Renomear pela aba um desenho já salvo: o arquivo na pasta muda de nome junto.
                var single = Path.Combine(folder, "desenho-velho.hxd");
                File.WriteAllText(single, DocumentFile.Serialize(Aspirin(), DrawingStyle.Acs1996));
                main.OpenFile(single);
                main.UpdateLayout();
                var doc = main.Workspace.Active!.Document;
                check(doc.FilePath == single, "o desenho não abriu do arquivo");
                asked.Clear();
                check(main.RenameDocument(doc, "desenho-novo"), "não foi possível renomear o desenho");
                var renamed = Path.Combine(folder, "desenho-novo.hxd");
                check(File.Exists(renamed) && !File.Exists(single), "o arquivo salvo não foi renomeado junto");
                check(Path.GetFileName(doc.FilePath) == "desenho-novo.hxd", $"o documento aponta para {doc.FilePath}");
                check(asked.Count == 1, $"{asked.Count} avisos sobre o arquivo renomeado em vez de 1");

                // Renomear o conjunto pela aba: o .hxd também muda de nome.
                asked.Clear();
                check(main.RenameSet(set, "conjunto-novo"), "não foi possível renomear o conjunto");
                var setRenamed = Path.Combine(folder, "conjunto-novo.hxd");
                check(File.Exists(setRenamed) && !File.Exists(path), "o arquivo do conjunto não foi renomeado");
                check(Path.GetFileName(set.FilePath) == "conjunto-novo.hxd" && set.DisplayName == "conjunto-novo", $"o conjunto aponta para {set.FilePath} e se chama {set.DisplayName}");
                check(asked.Count == 1, $"{asked.Count} avisos ao renomear o conjunto em vez de 1");

                // Um conjunto ainda sem arquivo guarda o nome para o salvamento.
                var fresh = new DocumentSet();
                check(main.RenameSet(fresh, "sem arquivo ainda"), "não foi possível nomear um conjunto novo");
                check(fresh.DisplayName == "sem arquivo ainda", "o nome dado ao conjunto sem arquivo não ficou");
                note = "um CDX por documento, abas reordenadas e arquivos renomeados junto com a aba";
            }, "");
            return (r.Item1, r.Item1 ? note : r.Item2);
        }
        finally { Views.Dialog.AutoAnswer = answered; }
    }
}
