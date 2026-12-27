using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace HexaDraw;

/// <summary>
/// Salvamento automático, como no Office: ligado o interruptor da barra de título, cada alteração vai para o arquivo
/// do documento sozinha. Documento que ainda não tem arquivo é salvo na hora de ligar (uma janela de salvar por
/// documento aberto); desligar é só clicar de novo. A opção vale só nesta sessão: ao abrir o programa de novo, ela
/// começa desligada — por isso não fica guardada nas configurações.
/// </summary>
public partial class MainWindow
{
    private bool _autoSave;
    private readonly DispatcherTimer _autoSaveTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _autoSaving;

    private void SetupAutoSave()
    {
        _autoSaveTimer.Tick += (_, _) => AutoSaveTick();
    }

    private void OnAutoSaveToggled(object sender, RoutedEventArgs e)
    {
        if (AutoSaveSwitch.IsChecked == true) TurnAutoSaveOn();
        else TurnAutoSaveOff(L.T("Salvamento automático desligado.", "AutoSave is off."));
    }

    /// <summary>A mesma chave, em Configurações › Arquivos: a da barra de cima some quando a janela está estreita.</summary>
    private void OnAutoSaveSetting(object sender, RoutedEventArgs e)
    {
        if (AutoSaveSetting.IsChecked == true) TurnAutoSaveOn();
        else TurnAutoSaveOff(L.T("Salvamento automático desligado.", "AutoSave is off."));
        AutoSaveSetting.IsChecked = _autoSave;
        FitTitleBar();
    }

    /// <summary>Documentos que ainda não têm arquivo (um conjunto conta como um só, porque o arquivo é um só).</summary>
    private List<DrawingDocument> NeedingFile() =>
        Workspace.Windows.Select(w => w.Document)
            .Where(d => d.Embedded is null && d.FilePath is null && (d.Set is null || d.Set.FilePath is null))
            .GroupBy(d => (object?)d.Set ?? d)
            .Select(g => g.First())
            .ToList();

    internal void TurnAutoSaveOn()
    {
        var pending = NeedingFile();
        if (Workspace.Windows.Count == 0)
        {
            AutoSaveSwitch.IsChecked = false;
            StatusText.Text = L.T("Abra um documento para ligar o salvamento automático.", "Open a document to turn AutoSave on.");
            return;
        }
        if (pending.Count > 1)
        {
            // Vários documentos sem arquivo: avisa antes, porque vai aparecer uma janela de salvar para cada um.
            var answer = Dialog.Show(this, L.T("Ligar o salvamento automático", "Turn AutoSave on"),
                L.T($"Para salvar sozinho, cada documento precisa de um arquivo seu. Há {pending.Count} documentos abertos sem arquivo: a janela de salvar vai aparecer uma vez para cada um, na ordem das abas.",
                    $"To save by itself, each document needs a file of its own. {pending.Count} open documents have no file: the save window will appear once for each of them, in tab order."),
                DialogKind.Question, [L.T("Salvar todos", "Save all"), L.T("Cancelar", "Cancel")], 0, 1);
            if (answer != 0) { AutoSaveSwitch.IsChecked = false; return; }
        }
        foreach (var doc in pending)
        {
            if (Workspace.Windows.FirstOrDefault(w => w.Document == doc) is { } w) Workspace.Activate(w);
            // Um conjunto gravado como vários CDX continua sem arquivo próprio: não há onde salvar sozinho.
            if (Save(askPath: true) && (doc.Set is not { FilePath: null })) continue;
            AutoSaveSwitch.IsChecked = false;
            _autoSave = false;
            _autoSaveTimer.Stop();
            StatusText.Text = L.T($"Salvamento automático não ligado: \"{doc.DisplayName}\" continua sem arquivo.",
                                  $"AutoSave not turned on: \"{doc.DisplayName}\" still has no file.");
            return;
        }
        _autoSave = true;
        AutoSaveSwitch.IsChecked = true;
        AutoSaveSetting.IsChecked = true;
        FitTitleBar();
        _autoSaveTimer.Start();
        AutoSaveTick();
        StatusText.Text = L.T("Salvamento automático ligado: cada alteração vai para o arquivo. Vale só até fechar o programa.",
                              "AutoSave is on: every change goes to the file. It lasts only until you close the program.");
    }

    internal void TurnAutoSaveOff(string? message = null)
    {
        _autoSave = false;
        _autoSaveTimer.Stop();
        AutoSaveSwitch.IsChecked = false;
        AutoSaveSetting.IsChecked = false;
        FitTitleBar();
        if (message is not null) StatusText.Text = message;
    }

    /// <summary>Grava os documentos alterados que já têm arquivo. Quem ainda não tem pede a janela de salvar uma vez.</summary>
    internal void AutoSaveTick()
    {
        if (!_autoSave || _autoSaving) return;
        // No meio de um arraste a posição final ainda não existe (salvar agora marcaria o desenho como salvo com a posição
        // antiga); escrevendo, salvar fecharia a caixa de texto; com uma pergunta na tela, seria outra por cima. Fica para já.
        if (System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed || Canvas.IsPressed || Canvas.IsEditingText
            || _closingNow || (System.Windows.Interop.ComponentDispatcher.IsThreadModal && !SelfTesting)) return;
        _autoSaving = true;
        try
        {
            // Conjuntos: um arquivo só para todos os documentos de cada um. Sem arquivo ainda, pede um, uma vez.
            foreach (var set in _sets.ToList())
            {
                if (set.Documents.Count == 0 || !set.IsDirty || (set.FilePath is null && set.Documents.All(d => d.Molecule.IsEmpty))) continue;
                if (SaveSet(false, set) && set.FilePath is not null) continue;
                TurnAutoSaveOff(L.T($"Salvamento automático desligado: o conjunto \"{set.DisplayName}\" não foi salvo.",
                                    $"AutoSave turned off: the set \"{set.DisplayName}\" was not saved."));
                return;
            }
            foreach (var w in Workspace.Windows.ToList())
            {
                var doc = w.Document;
                if (doc.Embedded is not null || doc.Set is not null || !doc.IsDirty) continue;
                if (doc.FilePath is null)
                {
                    if (doc.Molecule.IsEmpty) continue;
                    // Documento novo criado com o salvamento automático ligado: precisa de um arquivo para continuar.
                    Workspace.Activate(w);
                    if (!Save(askPath: true))
                    {
                        TurnAutoSaveOff(L.T($"Salvamento automático desligado: \"{doc.DisplayName}\" ficou sem arquivo.",
                                            $"AutoSave turned off: \"{doc.DisplayName}\" has no file."));
                        return;
                    }
                    continue;
                }
                AutoSaveOne(doc);
            }
        }
        finally { _autoSaving = false; }
    }

    internal void AutoSaveOne(DrawingDocument doc)
    {
        if (LostIn(doc.FilePath!, doc.Molecule) is { Count: > 0 } lost)
        {
            // Sem janela no meio do desenho: o documento continua como não salvo, e "Salvar" explica e oferece o .hxd.
            StatusText.Text = L.T($"Não salvo sozinho: este arquivo é CDX, que não tem {Chemistry.CdxSymbols.List(lost)}. Use Salvar para guardar em .hxd.",
                                  $"Not saved by itself: this file is CDX, which does not have {Chemistry.CdxSymbols.List(lost)}. Use Save to keep it as .hxd.");
            return;
        }
        try
        {
            Chemistry.DocumentFormats.Write(doc.FilePath!, doc.Molecule, doc.Style, doc.TabColor);
            doc.IsDirty = false;
            RecentDrawings.Save(doc);
            _autosaved[doc] = doc.Revision;
            OnDocumentChanged();
            StatusText.Text = L.T("Salvo sozinho em ", "Saved by itself to ") + Path.GetFileName(doc.FilePath!) + DateTime.Now.ToString(" HH:mm:ss");
        }
        catch (Exception ex)
        {
            // Pen drive tirado, arquivo somente leitura: avisa uma vez e desliga, para não insistir a cada 2 s.
            TurnAutoSaveOff(null);
            Dialog.Warn(this, L.T("Salvamento automático desligado", "AutoSave turned off"),
                L.T($"Não foi possível salvar \"{doc.DisplayName}\" sozinho:\n\n{ex.Message}", $"Could not save \"{doc.DisplayName}\" by itself:\n\n{ex.Message}"));
        }
    }

    internal bool AutoSaveOnForTest => _autoSave;
}
