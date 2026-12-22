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

    /// <summary>Nome dado pelo usuário à aba de um desenho ainda sem arquivo (botão direito na aba, Renomear).</summary>
    public string? CustomName { get; set; }

    public string DisplayName => EmbeddedTitle is not null ? EmbeddedTitle : CustomName is not null && FilePath is null ? CustomName : FilePath is null
        ? Infrastructure.L.T("Sem título", "Untitled") + "-" + Number
        : System.IO.Path.GetFileNameWithoutExtension(FilePath);

    /// <summary>Guarda o estado atual antes de uma alteração.</summary>
    public void Checkpoint()
    {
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

    /// <summary>Desfaz o último <see cref="Checkpoint"/> quando a alteração não aconteceu (nada a alinhar, por exemplo).</summary>
    public void DropCheckpoint()
    {
        if (_undo.Count > 0) _undo.Pop();
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Undo()
    {
        if (!CanUndo) return;
        _redo.Push(Molecule);
        var raw = Molecule.KeepTextRaw;   // escolha do documento, fora do histórico
        Molecule = _undo.Pop();
        Molecule.KeepTextRaw = raw;
        IsDirty = true;
        RaiseChanged();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _undo.Push(Molecule);
        var raw = Molecule.KeepTextRaw;
        Molecule = _redo.Pop();
        Molecule.KeepTextRaw = raw;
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
        Revision++;
        Changed?.Invoke();
    }
}
