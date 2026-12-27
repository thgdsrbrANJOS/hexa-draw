using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw;

/// <summary>
/// Conjunto de documentos: vários desenhos num arquivo .hxd só. A coluna da esquerda mostra as prévias, salvar grava
/// todos de uma vez e a coluna de formatação recolhe sozinha para sobrar espaço.
/// </summary>
public partial class MainWindow
{
    /// <summary>Todos os conjuntos abertos: cada um tem a sua aba, e a coluna da esquerda mostra o do documento ativo.</summary>
    private readonly List<DocumentSet> _sets = [];

    /// <summary>O conjunto do documento ativo (null quando o documento da frente é um desenho solto).</summary>
    private DocumentSet? _set => Workspace.Active?.Document.Set is { } s && _sets.Contains(s) ? s : null;

    private void SetupSets()
    {
        SetPanel.Chosen += doc =>
        {
            if (Workspace.Windows.FirstOrDefault(w => w.Document == doc) is not { } w) return;
            if (w.IsMinimized) Workspace.ToggleMinimize(w);
            Workspace.Activate(w);
            DrawTab.IsChecked = true;
        };
        SetPanel.AddRequested += SetPanelAdd;
        SetPanel.HasCopiedDocument = () => _docClip is not null;
        SetPanel.CopyRequested += CopyDocument;
        SetPanel.PasteRequested += () => PasteDocument(intoSet: true);
        SetPanel.PasteToTabRequested += () => PasteDocument(intoSet: false);
        SetPanel.DetachRequested += doc => DetachDocument(doc);
        SetPanel.CardMenuOpening += (doc, menu) => menu.Items.Add(ColorMenu(doc));
        SetPanel.CollapseRequested += () => ShowSetPanel(false);
        SetPanel.RenameRequested += doc =>
        {
            var name = Dialog.Prompt(this, L.T("Renomear o documento", "Rename the document"),
                L.T("Nome deste documento dentro do conjunto:", "Name of this document inside the set:"), doc.CustomName ?? "");
            if (name is null || name.Trim().Length == 0) return;
            doc.CustomName = name.Trim();
            doc.IsDirty = true;
            SyncSetPanel(rebuild: true);
            SyncDocTabs();
            OnDocumentChanged();
        };
        SetPanel.DeleteRequested += doc => AskDeleteFromSet(doc);
        SetPanel.JoinRequested += (doc, at) => JoinIntoSet(doc, at);
        // O trilho só abre a coluna: o desenho solto aparece nela como está, sem virar conjunto.
        SetPanel.ExpandRequested += () => ShowSetPanel(true);
        SetPanel.Reordered += (from, to) =>
        {
            if (_set is not { } set || from < 0 || to < 0 || from >= set.Documents.Count || to >= set.Documents.Count) return;
            var doc = set.Documents[from];
            set.Documents.RemoveAt(from);
            set.Documents.Insert(to, doc);
            foreach (var d in set.Documents) d.IsDirty = true;
            // As janelas do conjunto seguem a ordem da coluna, no lugar onde o conjunto já estava entre as abas.
            Workspace.Reorder(TabEntries().SelectMany(x => x is DocumentSet s
                ? s.Documents.Select(d => Workspace.Windows.First(w => w.Document == d))
                : WindowsOf(x)).ToList());
            SyncSetPanel(rebuild: true);
            SyncDocTabs();
        };
    }

    /// <summary>
    /// Soltaram um documento na coluna: ele entra no conjunto bem no vão onde a linha estava. Serve para a aba de um
    /// desenho solto (um documento único passa a fazer parte do conjunto) e para um documento vindo de outro conjunto.
    /// Quando a coluna mostrava um desenho solto, o conjunto nasce agora, com os dois.
    /// </summary>
    internal void JoinIntoSet(DrawingDocument doc, int at, DocumentSet? into = null)
    {
        if (doc.Embedded is not null)
        {
            Dialog.Info(this, L.T("Conjunto de documentos", "Document set"),
                L.T("Este desenho é um objeto do Word: ele é salvo direto no documento do Word, e por isso não entra num conjunto.",
                    "This drawing is a Word object: it is saved straight into the Word document, so it cannot join a set."));
            return;
        }
        var target = into ?? _set;
        if (target is null)
        {
            // A coluna mostrava um desenho solto: é aqui que o conjunto nasce, com ele e com o que acabou de chegar.
            if (Workspace.Active?.Document == doc) return;
            target = StartSetWithCurrent();
            if (target is null) return;
            at = Math.Clamp(at, 0, target.Documents.Count);
        }
        if (doc.Set == target)
        {
            var was = target.Documents.IndexOf(doc);
            var goes = Math.Clamp(at > was ? at - 1 : at, 0, target.Documents.Count - 1);
            if (was >= 0 && was != goes)
            {
                target.Documents.RemoveAt(was);
                target.Documents.Insert(goes, doc);
                foreach (var d in target.Documents) d.IsDirty = true;
            }
        }
        else
        {
            if (doc.Set is { } old)
            {
                old.Documents.Remove(doc);
                foreach (var d in old.Documents) d.IsDirty = true;
                if (old.Documents.Count == 0) _sets.Remove(old);
            }
            // Dentro do conjunto o documento não tem arquivo próprio: o arquivo passa a ser o do conjunto.
            doc.CustomName ??= doc.FilePath is { } p ? Path.GetFileNameWithoutExtension(p) : L.T("Documento ", "Document ") + (target.Documents.Count + 1);
            doc.FilePath = null;
            target.RecoveryId ??= doc.RecoveryId;
            doc.RecoveryId = null;
            doc.Set = target;
            doc.IsDirty = true;
            target.Documents.Insert(Math.Clamp(at, 0, target.Documents.Count), doc);
            foreach (var d in target.Documents) d.IsDirty = true;
        }
        // As janelas seguem a ordem da coluna, com os documentos do conjunto juntos, onde o conjunto já estava.
        Workspace.Reorder(TabEntries().SelectMany(x => x is DocumentSet s
            ? s.Documents.Select(d => Workspace.Windows.First(w => w.Document == d))
            : WindowsOf(x)).ToList());
        if (Workspace.Windows.FirstOrDefault(w => w.Document == doc) is { } win)
        {
            Workspace.Activate(win);
            win.RefreshTitle();
            DrawTab.IsChecked = true;
        }
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
        OnDocumentChanged();
        var where = target.DisplayName;
        var who = DocumentSet.NameOf(doc, target.Documents.IndexOf(doc));
        StatusText.Text = L.T($"\"{who}\" agora faz parte de {where}. Tudo é salvo num arquivo .hxd só.",
                              $"\"{who}\" is now part of {where}. Everything is saved in a single .hxd file.");
    }

    /// <summary>Excluir pelo menu ou pela tecla Delete na coluna: pergunta antes, porque o documento sai do arquivo.</summary>
    private void AskDeleteFromSet(DrawingDocument doc)
    {
        if (doc.Set is not { } set) return;
        if (set.Documents.Count <= 1)
        {
            StatusText.Text = L.T("Este é o único documento do conjunto. Para fechar tudo, feche a aba do conjunto.", "This is the only document in the set. To close everything, close the set's tab.");
            return;
        }
        var name = doc.DisplayName;
        if (!doc.Molecule.IsEmpty && Dialog.Show(this, L.T($"Excluir \"{name}\" do conjunto?", $"Delete \"{name}\" from the set?"),
                L.T("O documento sai do arquivo do conjunto quando ele for salvo. O desenho continua nos recentes da tela inicial, se você precisar dele.",
                    "The document leaves the set's file when the set is saved. The drawing stays in the recent list on the start screen, in case you need it."),
                DialogKind.Question, [L.T("Excluir", "Delete"), L.T("Cancelar", "Cancel")], 0, 1) != 0) return;
        DeleteFromSet(doc);
    }

    /// <summary>Tira o documento do conjunto e fecha a janela dele. O desenho fica nos recentes, como desenho solto.</summary>
    internal bool DeleteFromSet(DrawingDocument doc)
    {
        if (doc.Set is not { } set || Workspace.Windows.FirstOrDefault(x => x.Document == doc) is not { } w) return false;
        var at = set.Documents.IndexOf(doc);
        var name = doc.DisplayName;
        w.Canvas.CommitEditors();
        set.Documents.Remove(doc);
        doc.Set = null;
        doc.CustomName = name;
        doc.IsDirty = true;
        foreach (var d in set.Documents) d.IsDirty = true;
        CloseNow(w);
        if (set.Documents.Count == 0) _sets.Remove(set);
        else if (Workspace.Windows.FirstOrDefault(x => x.Document == set.Documents[Math.Clamp(at, 0, set.Documents.Count - 1)]) is { } next) Workspace.Activate(next);
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
        if (Workspace.Active is not null) OnDocumentChanged();
        StatusText.Text = L.T($"\"{name}\" saiu do conjunto. Ele continua nos desenhos recentes, na tela inicial.", $"\"{name}\" left the set. It is still in the recent drawings, on the start screen.");
        return true;
    }

    /// <summary>
    /// A coluna da esquerda acompanha o conjunto aberto. Num desenho solto ela mostra só esse desenho — e nada mais
    /// acontece: o documento continua solto até a pessoa pedir "Novo documento".
    /// </summary>
    internal void SyncSetPanel(bool rebuild = false)
    {
        var loose = _set is null ? Workspace.Active?.Document : null;
        SetPanel.Show(_set, Workspace.Active?.Document, loose, force: rebuild);
    }

    /// <summary>Abre ou recolhe a coluna dos documentos, a qualquer momento, e guarda a escolha.</summary>
    internal void ShowSetPanel(bool open)
    {
        SetPanel.SetOpen(open);
        Settings.Current.SetPanelOpen = open;
        Settings.Save();
        QueueFit();
    }

    /// <summary>
    /// Faz um conjunto com o documento da frente. É o primeiro passo de "Novo documento" num desenho solto: só aí o
    /// desenho vira conjunto, nunca por abrir a coluna.
    /// </summary>
    private DocumentSet? StartSetWithCurrent()
    {
        if (Workspace.Active is not { } w) { StatusText.Text = L.T("Abra um desenho para começar um conjunto.", "Open a drawing to start a set."); return null; }
        if (w.Document.Embedded is not null)
        {
            Dialog.Info(this, L.T("Conjunto de documentos", "Document set"),
                L.T("Este desenho é um objeto do Word: ele é salvo direto no documento do Word, e por isso não entra num conjunto.",
                    "This drawing is a Word object: it is saved straight into the Word document, so it cannot join a set."));
            return null;
        }
        var set = new DocumentSet();
        w.Document.CustomName ??= w.Document.FilePath is { } p ? Path.GetFileNameWithoutExtension(p) : L.T("Documento 1", "Document 1");
        set.FilePath = w.Document.FilePath is { } file && file.EndsWith(DocumentFile.Extension, StringComparison.OrdinalIgnoreCase) ? file : null;
        if (set.FilePath is null && w.Document.FilePath is { } other) set.CustomName = Path.GetFileNameWithoutExtension(other);
        // O cartão de recuperação do desenho solto passa a ser o do conjunto; o de um desenho com arquivo continua dele.
        if (w.Document.FilePath is null) set.RecoveryId = w.Document.RecoveryId;
        w.Document.RecoveryId = null;
        w.Document.FilePath = null;
        w.Document.Set = set;
        set.Documents.Add(w.Document);
        _sets.Add(set);
        return set;
    }

    // ================================================================== abrir

    /// <summary>Abre um conjunto (arquivo .hxd ou cópia dos recentes): cada documento na sua janela, todos no mesmo conjunto.</summary>
    private DocumentSet OpenSet(List<DocumentFile.SetItem> items, string? path)
    {
        var set = new DocumentSet { FilePath = path };
        DocumentWindow? first = null;
        foreach (var item in items)
        {
            var w = NewDocument(item.Molecule, null, item.Style);
            w.Document.CustomName = item.Name;
            w.Document.TabColor = item.TabColor;
            w.Document.Set = set;
            w.Document.IsDirty = false;
            set.Documents.Add(w.Document);
            w.RefreshTitle();
            first ??= w;
        }
        _sets.Add(set);
        // Com vários documentos na tela, a coluna de formatação recolhe sozinha para sobrar espaço ao desenho.
        if (items.Count > 1) ShowRightPanel(false);
        ShowSetPanel(true);
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
        if (first is not null) Workspace.Activate(first);
        DrawTab.IsChecked = true;
        if (path is not null)
            StatusText.Text = items.Count == 1
                ? L.T($"1 documento aberto de {Path.GetFileName(path)}.", $"1 document opened from {Path.GetFileName(path)}.")
                : L.T($"{items.Count} documentos abertos de {Path.GetFileName(path)}.", $"{items.Count} documents opened from {Path.GetFileName(path)}.");
        return set;
    }

    /// <summary>Desfaz um conjunto: os documentos continuam abertos, agora soltos, cada um com a sua aba.</summary>
    private void CloseSet(DocumentSet? set = null)
    {
        set ??= _set;
        if (set is null) return;
        // Cada documento fica com o nome que tinha na coluna. Soltos, eles não têm arquivo: contam como não salvos.
        var names = set.Documents.Select(DocumentSet.NameOf).ToList();
        for (var i = 0; i < names.Count; i++)
        {
            var d = set.Documents[i];
            d.Set = null;
            d.CustomName = names[i];
            if (!d.Molecule.IsEmpty) d.IsDirty = true;
        }
        _sets.Remove(set);
        foreach (var w in Workspace.Windows) w.RefreshTitle();
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
    }

    // ================================================================== salvar

    /// <summary>Grava o conjunto inteiro num arquivo .hxd só.</summary>
    internal bool SaveSet(bool askPath, DocumentSet? which = null)
    {
        if ((which ?? _set) is not { Documents.Count: > 0 } set) return false;
        foreach (var w in Workspace.Windows.Where(x => x.Document.Set == set)) w.Canvas.CommitEditors();
        var path = set.FilePath;
        if (askPath || path is null)
        {
            var dialog = new SaveFileDialog
            {
                Filter = L.T("Conjunto do HexaDraw (*.hxd)|*.hxd|CDX, um arquivo por documento (*.cdx)|*.cdx|CDXML, um arquivo por documento (*.cdxml)|*.cdxml",
                             "HexaDraw set (*.hxd)|*.hxd|CDX, one file per document (*.cdx)|*.cdx|CDXML, one file per document (*.cdxml)|*.cdxml"),
                FileName = set.FilePath is null && set.CustomName is not { Length: > 0 } ? L.T("Conjunto", "Set") : CleanName(set.DisplayName),
                DefaultExt = DocumentFile.Extension,
                AddExtension = true,
            };
            if (dialog.ShowDialog(this) != true) return false;
            path = dialog.FileName;
            if (WithKnownExtension(path, DocumentFile.Extension) is not { } known) return false;
            path = known;
            // Um conjunto não cabe em CDX: lá vai um desenho por arquivo. Ou .hxd, ou um CDX para cada documento.
            if (!path.EndsWith(DocumentFile.Extension, StringComparison.OrdinalIgnoreCase))
            {
                var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
                if (ext.Length == 0) ext = "CDX";
                var answer = Dialog.Show(this, L.T($"Um conjunto não cabe num arquivo {ext}", $"A set does not fit in one {ext} file"),
                    L.T($"O formato {ext} guarda um desenho por arquivo, e este conjunto tem {set.Documents.Count} {(set.Documents.Count == 1 ? "documento" : "documentos")}. Dá para gravar um arquivo {ext} para cada documento, ou guardar o conjunto inteiro no formato do HexaDraw (.hxd), que mantém tudo junto.",
                        $"The {ext} format keeps one drawing per file, and this set has {set.Documents.Count} {(set.Documents.Count == 1 ? "document" : "documents")}. You can write one {ext} file per document, or keep the whole set in HexaDraw's own format (.hxd), which holds everything together."),
                    DialogKind.Warning,
                    [L.T($"Salvar um {ext} para cada documento", $"Save one {ext} per document"), L.T("Salvar o conjunto em .hxd", "Save the set as .hxd"), L.T("Cancelar", "Cancel")], 0, 2);
                if (answer == 2) return false;
                if (answer == 0) return SaveSetAsSeparateFiles(set, path);
                path = Path.ChangeExtension(path, DocumentFile.Extension);
                if (!ConfirmReplace(path)) return false;   // a janela de salvar perguntou pelo .cdx, não por este
            }
            if (OpenElsewhere(path, null, set)) return false;
        }
        try
        {
            var items = set.Documents.Select((d, i) => new DocumentFile.SetItem(DocumentSet.NameOf(d, i), d.Molecule, d.Style, d.TabColor)).ToList();
            SafeFile.WriteText(path, DocumentFile.SerializeSet(items));
            set.FilePath = path;
            foreach (var d in set.Documents)
            {
                d.IsDirty = false;
                _autosaved[d] = d.Revision;
            }
            RecentDrawings.SaveSet(set);
            OnDocumentChanged();
            SyncSetPanel(rebuild: true);
            SyncDocTabs();
            StatusText.Text = L.T("Conjunto salvo em ", "Set saved to ") + path;
            return true;
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível salvar o conjunto", "Could not save the set"), ex.Message);
            return false;
        }
    }

    /// <summary>
    /// Grava um arquivo por documento do conjunto, no formato escolhido (CDX, CDXML…). O nome de cada arquivo é o
    /// nome escolhido mais o do documento; o conjunto em si continua sem arquivo .hxd.
    /// </summary>
    private bool SaveSetAsSeparateFiles(DocumentSet set, string path)
    {
        if (WarnSymbols(path, set.Documents.Select(d => d.Molecule))) return false;
        var folder = Path.GetDirectoryName(path) ?? "";
        var baseName = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        var files = new List<(string Path, DrawingDocument Doc)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < set.Documents.Count; i++)
        {
            var name = Clean(DocumentSet.NameOf(set.Documents[i], i));
            var file = set.Documents.Count == 1 ? baseName : $"{baseName} - {name}";
            if (!used.Add(file)) file = $"{file} ({i + 1})";
            files.Add((Path.Combine(folder, file + ext), set.Documents[i]));
        }
        var exists = files.Count(f => File.Exists(f.Path));
        if (exists > 0)
        {
            var answer = Dialog.Show(this, L.T("Substituir os arquivos?", "Replace the files?"),
                L.T($"{exists} {(exists == 1 ? "arquivo já existe" : "arquivos já existem")} nesta pasta com esses nomes.",
                    $"{exists} {(exists == 1 ? "file already exists" : "files already exist")} in this folder with these names."),
                DialogKind.Warning, [L.T("Substituir", "Replace"), L.T("Cancelar", "Cancel")], 0, 1);
            if (answer != 0) return false;
        }
        try
        {
            foreach (var (file, doc) in files) DocumentFormats.Write(file, doc.Molecule, doc.Style, doc.TabColor);
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível salvar", "Could not save"), ex.Message);
            return false;
        }
        StatusText.Text = set.FilePath is null
            ? L.T($"{files.Count} {(files.Count == 1 ? "arquivo gravado" : "arquivos gravados")} em {folder}. O conjunto em si continua sem um arquivo .hxd.",
                  $"{files.Count} {(files.Count == 1 ? "file written" : "files written")} to {folder}. The set itself still has no .hxd file.")
            : L.T($"{files.Count} {(files.Count == 1 ? "arquivo gravado" : "arquivos gravados")} em {folder}.",
                  $"{files.Count} {(files.Count == 1 ? "file written" : "files written")} to {folder}.");
        return true;

        static string Clean(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
            return name.Trim().Length == 0 ? L.T("Documento", "Document") : name.Trim();
        }
    }

    /// <summary>Botão "Conjunto": cria um com os documentos abertos ou cuida do que já está aberto.</summary>
    private void OnSetMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        MenuToggle.Toggle(button, () => SetMenu(button));
    }

    private ContextMenu SetMenu(Button button)
    {
        var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (_set is null)
        {
            var make = new MenuItem { Header = L.T("Reunir os documentos abertos num conjunto…", "Gather the open documents into a set…") };
            make.Click += (_, _) => MakeSetFromOpenDocuments();
            menu.Items.Add(make);
            var about = new MenuItem
            {
                Header = L.T("O que é um conjunto?", "What is a set?"),
            };
            about.Click += (_, _) => Dialog.Info(this, L.T("Conjunto de documentos", "Document set"),
                L.T("Um conjunto guarda vários desenhos num arquivo .hxd só, como uma pasta de trabalho. Os documentos aparecem numa coluna à esquerda, com prévias, e são salvos todos de uma vez.",
                    "A set keeps several drawings in a single .hxd file, like a workbook. The documents appear in a column on the left, with previews, and are all saved at once."));
            menu.Items.Add(about);
        }
        else
        {
            var add = new MenuItem { Header = L.T("Novo documento no conjunto", "New document in the set") };
            add.Click += (_, _) => SetPanelAdd();
            var save = new MenuItem { Header = L.T("Salvar o conjunto", "Save the set") };
            save.Click += (_, _) => SaveSet(false);
            var saveAs = new MenuItem { Header = L.T("Salvar o conjunto como…", "Save the set as…") };
            saveAs.Click += (_, _) => SaveSet(true);
            var close = new MenuItem { Header = L.T("Desfazer o conjunto (os documentos continuam abertos)", "Break up the set (the documents stay open)") };
            close.Click += (_, _) => { CloseSet(); OnDocumentChanged(); };
            menu.Items.Add(add);
            menu.Items.Add(new Separator());
            menu.Items.Add(save);
            menu.Items.Add(saveAs);
            menu.Items.Add(new Separator());
            menu.Items.Add(close);
        }
        return menu;
    }

    /// <summary>Acrescenta um documento ao conjunto da frente. O conjunto é guardado antes: a janela nova passa a ser
    /// a ativa, e com ela <see cref="_set"/> (que vem do documento ativo) ficaria vazio no meio do caminho.</summary>
    private void SetPanelAdd()
    {
        // Num desenho solto, é aqui (e só aqui) que o conjunto nasce: com o desenho da frente mais o documento novo.
        var born = false;
        if (_set is null)
        {
            if (StartSetWithCurrent() is null) return;
            born = true;
        }
        if (_set is not { } set) return;
        var w = NewDocument();
        w.Document.Set = set;
        w.Document.CustomName = L.T("Documento ", "Document ") + (set.Documents.Count + 1);
        set.Documents.Add(w.Document);
        w.Document.IsDirty = true;
        w.RefreshTitle();
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
        OnDocumentChanged();
        if (born)
            StatusText.Text = L.T("Conjunto começado com os dois documentos. Tudo é salvo num arquivo .hxd só.",
                                  "Set started with both documents. Everything is saved in a single .hxd file.");
    }

    // ================================================================== copiar, colar e tirar do conjunto

    /// <summary>Documento copiado na coluna (Ctrl+C): vai para outro conjunto ou para uma aba nova.</summary>
    private (Molecule Molecule, DrawingStyle Style, string Name, string? TabColor)? _docClip;

    internal bool HasCopiedDocumentForTest => _docClip is not null;

    /// <summary>Copia o documento inteiro (desenho, estilo, nome e cor), como quem copia um slide.</summary>
    internal void CopyDocument(DrawingDocument doc)
    {
        Canvas.CommitEditors();
        var name = doc.Set is { } s ? DocumentSet.NameOf(doc, s.Documents.IndexOf(doc)) : doc.DisplayName;
        _docClip = (doc.Molecule.Clone(), doc.Style, name, doc.TabColor);
        StatusText.Text = L.T($"\"{name}\" copiado. Cole em outro conjunto ou numa aba nova pelo botão direito.",
                              $"\"{name}\" copied. Paste it into another set or into a new tab with the right button.");
    }

    /// <summary>Cola o documento copiado: dentro do conjunto da frente ou como desenho solto, na sua aba.</summary>
    internal void PasteDocument(bool intoSet)
    {
        if (_docClip is not { } clip) return;
        var copy = L.T("cópia", "copy");
        var name = clip.Name.EndsWith($" ({copy})", StringComparison.Ordinal) ? clip.Name : $"{clip.Name} ({copy})";
        // O conjunto de destino é o da frente agora: a janela nova vira a ativa, e depois dela _set já seria outro.
        var target = _set;
        var w = NewDocument(clip.Molecule.Clone(), null, clip.Style);
        w.Document.TabColor = clip.TabColor;
        w.Document.CustomName = name;
        w.Document.IsDirty = true;
        if (intoSet && target is { } set)
        {
            w.Document.Set = set;
            set.Documents.Add(w.Document);
            StatusText.Text = L.T($"\"{name}\" colado no conjunto.", $"\"{name}\" pasted into the set.");
        }
        else
        {
            StatusText.Text = L.T($"\"{name}\" colado numa aba nova.", $"\"{name}\" pasted into a new tab.");
        }
        w.RefreshTitle();
        Workspace.Activate(w);
        DrawTab.IsChecked = true;
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
        OnDocumentChanged();
    }

    /// <summary>Tira o documento do conjunto e o deixa solto, com aba própria (o mesmo que arrastá-lo para as abas).</summary>
    internal void DetachDocument(DrawingDocument doc)
    {
        if (doc.Set is not { } set) return;
        var name = DocumentSet.NameOf(doc, set.Documents.IndexOf(doc));
        set.Documents.Remove(doc);
        doc.Set = null;
        doc.CustomName ??= name;
        doc.IsDirty = true;
        foreach (var d in set.Documents) d.IsDirty = true;
        if (set.Documents.Count == 0) _sets.Remove(set);
        if (Workspace.Windows.FirstOrDefault(x => x.Document == doc) is { } w)
        {
            w.RefreshTitle();
            Workspace.Activate(w);
            DrawTab.IsChecked = true;
        }
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
        OnDocumentChanged();
        StatusText.Text = L.T($"\"{name}\" agora é um documento à parte, na sua própria aba.",
                              $"\"{name}\" is now a document of its own, in its own tab.");
    }

    /// <summary>Junta todos os documentos abertos num conjunto novo e pede onde salvar.</summary>
    internal void MakeSetFromOpenDocuments()
    {
        // Os documentos que já estão em outro conjunto ficam onde estão: o arquivo deles é o daquele conjunto.
        var docs = Workspace.Windows.Select(w => w.Document).Where(d => d.Embedded is null && d.Set is null).ToList();
        if (docs.Count == 0)
        {
            StatusText.Text = L.T("Abra pelo menos um documento para fazer um conjunto.", "Open at least one document to make a set.");
            return;
        }
        var before = docs.Select(d => (Doc: d, d.FilePath, d.CustomName, d.IsDirty)).ToList();
        var set = new DocumentSet();
        for (var i = 0; i < docs.Count; i++)
        {
            docs[i].CustomName ??= docs[i].FilePath is { } p ? Path.GetFileNameWithoutExtension(p) : L.T("Documento ", "Document ") + (i + 1);
            docs[i].FilePath = null;
            docs[i].Set = set;
            set.Documents.Add(docs[i]);
        }
        _sets.Add(set);
        if (docs.Count > 1) ShowRightPanel(false);
        SyncDocTabs();
        if (!SaveSet(true, set))
        {
            // Desistiu da janela de salvar: desfaz o conjunto e deixa tudo como estava, inclusive o arquivo de cada um.
            CloseSet(set);
            foreach (var b in before) (b.Doc.FilePath, b.Doc.CustomName, b.Doc.IsDirty) = (b.FilePath, b.CustomName, b.IsDirty);
            foreach (var w in Workspace.Windows) w.RefreshTitle();
            SyncDocTabs();
            SyncSetPanel(rebuild: true);
            OnDocumentChanged();
            return;
        }
        foreach (var d in docs) d.RecoveryId = null;   // daqui em diante o cartão dos recentes é o do conjunto
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
    }

    // ================================================================== coluna de formatação

    private bool _rightPanelOpen = true;

    /// <summary>O clique no botão fica guardado: é a escolha da pessoa, e vale para as próximas aberturas.</summary>
    private void OnToggleRightPanel(object sender, RoutedEventArgs e)
    {
        ShowRightPanel(!_rightPanelOpen);
        Settings.Current.RightPanelOpen = _rightPanelOpen;
        Settings.Save();
    }

    /// <summary>Recolhe ou mostra a coluna da direita (formatação, propriedades e PubChem).</summary>
    internal void ShowRightPanel(bool open)
    {
        _rightPanelOpen = open;
        RightColumn.Width = open ? new GridLength(310) : new GridLength(0);
        RightScroll.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        PanelButtonIcon.Text = open ? "\uE76C" : "\uE76B";
        PanelButton.ToolTip = open
            ? L.T("Recolher a coluna de formatação e propriedades", "Collapse the formatting and properties column")
            : L.T("Mostrar a coluna de formatação e propriedades", "Show the formatting and properties column");
        QueueFit();
    }

    internal bool RightPanelOpenForTest => _rightPanelOpen;

    /// <summary>Põe a aba Início na frente (como quem acaba de abrir o programa).</summary>
    internal void StartTabForTest() => StartTab.IsChecked = true;

    /// <summary>O mesmo que clicar no botão Formatação (inclusive guardando a escolha).</summary>
    internal void ToggleRightPanelForTest() => OnToggleRightPanel(PanelButton, new RoutedEventArgs());
    /// <summary>Traz o documento para a frente (como um clique na coluna ou na aba do conjunto).</summary>
    internal void ActivateDocumentForTest(DrawingDocument doc)
    {
        if (Workspace.Windows.FirstOrDefault(w => w.Document == doc) is not { } w) return;
        Workspace.Activate(w);
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
    }

    internal void ExpandSetPanelForTest() => SetPanel.RaiseExpandForTest();
    internal void CollapseSetPanelForTest() => SetPanel.RaiseCollapseForTest();
    internal bool SetPanelOpenForTest => SetPanel.IsOpen;
    internal void SetPanelOpenForSite(bool open) => ShowSetPanel(open);
    internal void CloseAllForTest()
    {
        foreach (var w in Workspace.Windows) w.Document.IsDirty = false;
        foreach (var set in _sets.ToList()) CloseWholeSet(set);
        foreach (var w in Workspace.Windows.ToList()) CloseDocument(w);
    }
    internal void AddToSetForTest() => SetPanelAdd();
    internal void JoinIntoSetForTest(DrawingDocument doc, int at) => SetPanel.DropAtForTest(doc, at);
    internal int LineAtForTest(double y) => SetPanel.IndexAtForTest(y);
    internal DocumentSetPanel SetPanelForTest => SetPanel;
    internal bool SaveSetFilesForTest(DocumentSet set, string path) => SaveSetAsSeparateFiles(set, path);
    internal bool SaveSetForTest(bool askPath, DocumentSet? which = null) => SaveSet(askPath, which);

    internal DocumentSet? SetForTest => _set;
    internal IReadOnlyList<DocumentSet> SetsForTest => _sets;
}
