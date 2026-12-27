using HexaDraw.Chemistry;

namespace HexaDraw.Drawing;

/// <summary>Documento aberto: o desenho, o estilo, o arquivo e o histórico de desfazer/refazer.</summary>
public sealed class DrawingDocument
{
    private readonly Stack<Molecule> _undo = new();
    private readonly Stack<Molecule> _redo = new();
    private const int MaxHistory = 300;

    public Molecule Molecule { get; private set; } = new();
    public DrawingStyle Style { get; set; } = DrawingStyle.Acs1996;
    public string? FilePath { get; set; }
    public bool IsDirty { get; set; }

    /// <summary>Qualquer mudança no desenho (para redesenhar e atualizar as propriedades).</summary>
    public event Action? Changed;

    /// <summary>Número do documento sem nome ("Sem título-2").</summary>
    public int Number { get; set; } = 1;

    /// <summary>Chave do desenho na lista de recentes (tela inicial); nasce no primeiro salvamento automático.</summary>
    public string? RecoveryId { get; set; }

    /// <summary>Sobe a cada mudança: o salvamento automático só regrava quem mudou.</summary>
    public int Revision { get; private set; }

    /// <summary>Objeto do Word que este documento edita (clique duplo no Word); null nos desenhos comuns.</summary>
    public Services.Ole.EmbeddedObject? Embedded { get; set; }

    /// <summary>Nome mostrado para um objeto do Word ("Objeto em Documento1").</summary>
    public string? EmbeddedTitle { get; set; }

    /// <summary>Cor pastel da aba, escolhida no botão direito ("#FFE3E3"); null quando a aba está sem cor.</summary>
    public string? TabColor { get; set; }

    /// <summary>Conjunto (.hxd com vários documentos) a que este documento pertence; null nos desenhos soltos.</summary>
    public DocumentSet? Set { get; set; }

    /// <summary>Nome dado pelo usuário à aba de um desenho ainda sem arquivo (botão direito na aba, Renomear).</summary>
    public string? CustomName { get; set; }

    public string DisplayName => EmbeddedTitle is not null ? EmbeddedTitle
        // Dentro de um conjunto, a janela, a barra do Windows e a coluna mostram o mesmo nome.
        : Set is { } set && set.Documents.IndexOf(this) is >= 0 and var at ? DocumentSet.NameOf(this, at)
        : CustomName is not null && FilePath is null ? CustomName : FilePath is null
        ? Infrastructure.L.T("Sem título", "Untitled") + "-" + Number
        : System.IO.Path.GetFileNameWithoutExtension(FilePath);

    /// <summary>Guarda o estado atual antes de uma alteração.</summary>
    public void Checkpoint()
    {
        if (_group == 2) { _pushed = false; IsDirty = true; return; }   // mesmo arraste: já há um estado guardado
        if (_group == 1) _group = 2;
        _pushed = true;
        _before = ([.. _redo.Reverse()], IsDirty);
        _undo.Push(Molecule.Clone());
        if (_undo.Count > MaxHistory)
        {
            var keep = _undo.Take(MaxHistory).Reverse().ToList();
            _undo.Clear();
            foreach (var m in keep) _undo.Push(m);
        }
        _redo.Clear();
        IsDirty = true;
    }

    /// <summary>O refazer e a marca de alterado de antes do último <see cref="Checkpoint"/>.</summary>
    private (List<Molecule> Redo, bool Dirty)? _before;

    /// <summary>Desfaz o último <see cref="Checkpoint"/> quando a alteração não aconteceu (nada a alinhar, por exemplo).</summary>
    public void DropCheckpoint()
    {
        if (!_pushed) return;
        if (_undo.Count > 0) _undo.Pop();
        if (_group == 2) _group = 1;
        RestoreBefore();
    }

    private int _group;   // 0 sem grupo, 1 aberto, 2 aberto e com o estado já guardado
    private bool _pushed;

    /// <summary>As mudanças até <see cref="EndGroup"/> viram um passo só do desfazer (arrastar um controle de valor).</summary>
    public void BeginGroup() => _group = 1;

    public void EndGroup() => _group = 0;

    /// <summary>Volta o desenho ao último <see cref="Checkpoint"/> (gesto cancelado no meio), sem virar um passo do refazer.</summary>
    public void Rollback()
    {
        if (!CanUndo) return;
        var options = Molecule;
        Molecule = _undo.Pop();
        Molecule.TakeOptions(options);
        RestoreBefore();
        RaiseChanged();
    }

    private void RestoreBefore()
    {
        if (_before is not { } b) return;
        _redo.Clear();
        foreach (var m in b.Redo) _redo.Push(m);
        IsDirty = b.Dirty;
        _before = null;
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Undo()
    {
        if (!CanUndo) return;
        _redo.Push(Molecule);
        var options = Molecule;   // escolha do documento, fora do histórico
        Molecule = _undo.Pop();
        Molecule.TakeOptions(options);
        IsDirty = true;
        RaiseChanged();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _undo.Push(Molecule);
        var options = Molecule;
        Molecule = _redo.Pop();
        Molecule.TakeOptions(options);
        IsDirty = true;
        RaiseChanged();
    }

    public void Replace(Molecule molecule, string? path)
    {
        Molecule = molecule;
        FilePath = path;
        _undo.Clear();
        _redo.Clear();
        IsDirty = false;
        RaiseChanged();
    }

    public void RaiseChanged()
    {
        Coordination.Sync(Molecule);
        Revision++;
        Changed?.Invoke();
    }
}
