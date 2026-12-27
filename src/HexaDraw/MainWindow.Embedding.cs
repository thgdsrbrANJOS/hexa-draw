using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Services.Ole;
using HexaDraw.Views;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace HexaDraw;

/// <summary>
/// Edição de objetos do Word (clique duplo num desenho do HexaDraw ou, com a compatibilidade ligada, num objeto CDX).
/// O objeto abre numa janela de documento comum; cada mudança volta ao Word depois de uma pausa curta, e fechar a
/// janela devolve o desenho final sem perguntar nada (ele já está salvo dentro do documento do Word).
/// </summary>
public partial class MainWindow : IEmbeddingHost
{
    private readonly DispatcherTimer _olePush = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly HashSet<DrawingDocument> _olePending = [];

    /// <summary>A janela já apareceu (aberta pelo Word, ela fica encoberta até haver um objeto para editar).</summary>
    public bool Revealed { get; set; }

    private void SetupEmbedding() => _olePush.Tick += (_, _) => FlushEmbedded();

    private void FlushEmbedded()
    {
        _olePush.Stop();
        foreach (var d in _olePending.ToList()) if (PushEmbedded(d)) _olePending.Remove(d);
        // O Word recusa chamadas enquanto mostra uma caixa de diálogo: o que ele não guardou é mandado de novo daqui a pouco.
        if (_olePending.Count == 0) return;
        _olePush.Interval = TimeSpan.FromSeconds(3);
        _olePush.Start();
    }

    /// <summary>Manda o desenho ao Word. Falso: o Word não guardou, e o documento continua marcado como alterado.</summary>
    private bool PushEmbedded(DrawingDocument d)
    {
        if (d.Embedded is not { } o) return true;
        var stored = o.PushChanges();
        if (stored) d.IsDirty = false;
        if (ReferenceEquals(d, _document)) OnDocumentChanged();
        // Objeto CDX que já estava no Word: o desenho completo fica guardado junto, mas só o HexaDraw o lê.
        if (stored && o.Drawing.IsCdxObject && Chemistry.CdxSymbols.Of(d.Molecule) is { Count: > 0 } lost)
            StatusText.Text = L.T($"Guardado no {o.HostApp}. O CDX não tem {Chemistry.CdxSymbols.List(lost)}: em outros editores esses símbolos aparecem trocados; edite pelo HexaDraw.",
                                  $"Stored in {o.HostApp}. CDX does not have {Chemistry.CdxSymbols.List(lost)}: other editors show these symbols wrong; edit it in HexaDraw.");
        return stored;
    }

    public void ShowEmbedded(EmbeddedObject obj)
    {
        var w = Workspace.Windows.FirstOrDefault(x => x.Document.Embedded == obj);
        if (w is null)
        {
            var drawing = obj.Drawing;
            if (Workspace.Active is { } active && IsBlank(active))
            {
                active.Document.Style = drawing.Style;
                active.Document.Replace(drawing.Molecule, null);
                active.Canvas.UpdateSize();
                w = active;
            }
            else w = NewDocument(drawing.Molecule, null, drawing.Style);
            var doc = w.Document;
            doc.Embedded = obj;
            doc.EmbeddedTitle = obj.Title;
            obj.Document = doc;
            doc.Changed += () =>
            {
                if (doc.Embedded is null) return;
                _olePending.Add(doc);
                _olePush.Stop();
                _olePush.Interval = TimeSpan.FromMilliseconds(700);
                _olePush.Start();
            };
            if (drawing.Cdx is { HiddenCount: > 0 } cdx)
                StatusText.Text = cdx.HiddenCount == 1
                    ? L.T("1 item do CDX (legenda, colchete) não aparece aqui, mas é mantido ao salvar.", "1 CDX item (caption, bracket) is not shown here, but it is kept when saving.")
                    : L.T($"{cdx.HiddenCount} itens do CDX (legendas, colchetes) não aparecem aqui, mas são mantidos ao salvar.",
                    $"{cdx.HiddenCount} CDX items (captions, brackets) are not shown here, but they are kept when saving.");
        }
        EnsureRevealed();
        Workspace.Activate(w);
        DrawTab.IsChecked = true;
        OnActiveWindowChanged(w);
        var target = w;
        Dispatcher.BeginInvoke(target.ShowContent, DispatcherPriority.Loaded);
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        // O pedido vem do Word ou do PowerPoint: sem isto a janela abria atrás deles, só piscando na barra de tarefas.
        WindowFit.BringToFront(this);
        RunOleAutotest(w);
    }

    public void CloseEmbedded(EmbeddedObject obj)
    {
        var w = Workspace.Windows.FirstOrDefault(x => x.Document.Embedded == obj);
        if (w is null) return;
        _olePending.Remove(w.Document);
        w.Document.Embedded = null;
        w.Document.IsDirty = false;
        Workspace.Remove(w);
    }

    /// <summary>Fecha a janela de um objeto aberto pelo usuário (botão fechar da janela de documento).</summary>
    private bool CloseEmbeddedWindow(DocumentWindow w)
    {
        w.Canvas.CommitEditors();
        var o = w.Document.Embedded!;
        // Devolve o desenho final ao Word. Se ele não aceitar e houver mudança por guardar, a pessoa decide.
        while (!o.Closed(force: !w.Document.IsDirty))
        {
            var answer = _installing || _sessionEnding ? 1 : Dialog.Show(this, L.T($"O {o.HostApp} não guardou o desenho", $"{o.HostApp} did not store the drawing"),
                L.T($"O {o.HostApp} pode estar com uma caixa de diálogo aberta ou com o documento protegido. Feche a caixa lá e tente de novo. Fechando mesmo assim, o desenho fica nos recentes da tela inicial.",
                    $"{o.HostApp} may have a dialog open or the document may be protected. Close the dialog there and try again. If you close anyway, the drawing stays in the recent list on the start screen."),
                DialogKind.Warning, [L.T("Tentar de novo", "Try again"), L.T("Fechar mesmo assim", "Close anyway"), L.T("Cancelar", "Cancel")], 0, 2);
            if (answer == 0) continue;
            if (answer != 1) return false;
            o.Closed(force: true);
            w.Document.Embedded = null;
            RecentDrawings.Save(w.Document);   // só aqui o desenho ainda existe
            break;
        }
        _olePending.Remove(w.Document);
        w.Document.Embedded = null;
        w.Document.IsDirty = false;
        Workspace.Remove(w);
        return true;
    }

    public void EmbeddingFinished()
    {
        if (!OleServer.LaunchedForEmbedding) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (OleServer.Objects.Count > 0) return;
            // Se o usuário começou outro desenho nesta janela, o programa continua aberto.
            if (Revealed && Workspace.Windows.Any(x => x.Document.Embedded is null && !x.Document.Molecule.IsEmpty)) return;
            Close();
        }, DispatcherPriority.Background);
    }

    private void EnsureRevealed()
    {
        if (Revealed) return;
        Revealed = true;
        if (Left < -10000)
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + Math.Max(0, (area.Width - Width) / 2);
            Top = area.Top + Math.Max(0, (area.Height - Height) / 2);
        }
        ShowInTaskbar = true;
        WindowFit.Cloak(this, false);
    }

    /// <summary>Antes de fechar o programa: devolve ao Word os objetos abertos.</summary>
    private bool CloseAllEmbedded()
    {
        foreach (var w in Workspace.Windows.Where(x => x.Document.Embedded is not null).ToList())
            if (!CloseEmbeddedWindow(w)) return false;
        return true;
    }

    /// <summary>
    /// Teste automático da edição pelo Word: se existir ole-autotest.txt na pasta de configurações, o objeto aberto
    /// ganha um carbono e a janela fecha sozinha, devolvendo o desenho ao Word. Usado só pelos testes.
    /// </summary>
    private void RunOleAutotest(DocumentWindow w)
    {
        var flag = Path.Combine(Settings.Folder, "ole-autotest.txt");
        if (!File.Exists(flag)) return;
        try { File.Delete(flag); } catch { return; }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var doc = w.Document;
            var mol = doc.Molecule;
            var before = mol.Atoms.Count;
            doc.Checkpoint();
            var anchor = mol.Atoms.FirstOrDefault(a => mol.Degree(a) == 1) ?? mol.Atoms.FirstOrDefault();
            // Em zigue-zague (60° da ligação anterior), para a mudança aparecer na imagem.
            var from = anchor is null ? null : mol.Neighbors(anchor).FirstOrDefault();
            var dx = 0.87; var dy = -0.5;
            if (anchor is not null && from is not null)
            {
                var (ux, uy) = (anchor.X - from.X, anchor.Y - from.Y);
                var len = Math.Sqrt(ux * ux + uy * uy);
                (ux, uy) = (ux / len, uy / len);
                (dx, dy) = (ux * 0.5 + uy * 0.866, -ux * 0.866 + uy * 0.5);
            }
            var added = mol.AddAtom((anchor?.X ?? 20) + dx, (anchor?.Y ?? 15) + dy);
            if (anchor is not null) mol.AddBond(anchor, added);
            doc.RaiseChanged();
            try { File.AppendAllText(Path.Combine(Settings.Folder, "ole-autotest.log"), $"[{DateTime.Now:s}] {doc.EmbeddedTitle}: {before} -> {mol.Atoms.Count} atomos{Environment.NewLine}"); } catch { }
            var close = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            close.Tick += (_, _) => { close.Stop(); if (w.Document.Embedded is not null) CloseEmbeddedWindow(w); };
            close.Start();
        };
        timer.Start();
    }
}
