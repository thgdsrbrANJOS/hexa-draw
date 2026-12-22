using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace HexaDraw.Drawing;

/// <summary>Ferramenta Texto: alvo fácil de acertar, rótulo que se lê como fórmula e a escolha de interpretar ou não.</summary>
public sealed partial class MoleculeCanvas
{
    /// <summary>Texto, elemento e cargas agem num átomo inteiro: não precisam da mira fina de quem desenha ligações.</summary>
    private bool EasyTarget => _tool is Tool.Note or Tool.Text or Tool.ChargePlus or Tool.ChargeMinus or Tool.ChargeOther;

    /// <summary>
    /// Átomo ou caixa de texto que a ferramenta pega em p. Vale quase meia ligação em volta do átomo (o mais perto ganha) e
    /// o rótulo escrito inteiro; a caixa de texto vale em toda a sua área, com uma folga.
    /// </summary>
    internal (Atom? Atom, Shape? Note) TextTarget(Point p)
    {
        if (Editing.AtomNear(Molecule, p, 0.3) is { } exact) return (exact, null);
        if (_tool == Tool.Note)
            for (var i = Molecule.Shapes.Count - 1; i >= 0; i--)
                if (Molecule.Shapes[i] is { Kind: ShapeKind.Text } t)
                {
                    var r = t.Rect;
                    r.Inflate(0.2, 0.2);
                    if (r.Contains(p)) return (null, t);
                }
        if (Editing.AtomNear(Molecule, p, 0.46) is { } near) return (near, null);
        return (Molecule.Atoms.FirstOrDefault(a => a.Element is not ("C" or "*") && LabelArea(a).Contains(p)), null);
    }

    /// <summary>Área aproximada do rótulo: começa no átomo e segue para o lado oposto ao das ligações.</summary>
    private Rect LabelArea(Atom a)
    {
        var letter = _document.Style.FontSize / _document.Style.BondLength * 0.58;
        var length = Math.Max(1, WrittenLabel(a, out _).Length) * letter;
        var toLeft = Molecule.Neighbors(a).Select(n => n.X - a.X).DefaultIfEmpty(0).Average() > 0.2;
        return new Rect(toLeft ? a.X - length + letter / 2 : a.X - letter / 2, a.Y - 0.35, length, 0.7);
    }

    /// <summary>O rótulo como o usuário o escreveria: "OH-", "NH3+", "CO2Et". <paramref name="charge"/>: a carga está escrita nele.</summary>
    private string WrittenLabel(Atom a, out bool charge)
    {
        charge = false;
        if (a.Interpret == false || !Elements.IsElement(a.Element)) return a.Element;
        if (a.Element == "C" && a.Charge == 0 && !a.ShowLabel) return "C";
        var h = Molecule.ImplicitHydrogens(a);
        var text = a.Element + (h == 0 ? "" : h == 1 ? "H" : $"H{h}");
        if (a.Charge == 0) return text;
        if (Math.Abs(a.Charge) > 1 && h > 0) return a.Element;
        charge = true;
        return text + (Math.Abs(a.Charge) > 1 ? Math.Abs(a.Charge).ToString() : "") + (a.Charge > 0 ? "+" : "-");
    }

    /// <summary>Escreve o rótulo num átomo (ou num átomo novo), interpretado ou exatamente como foi digitado.</summary>
    internal void WriteLabel(Atom? atom, Point at, string text, bool interpret)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        var target = atom is not null && Molecule.Atoms.Contains(atom) ? atom : null;
        var chargeWritten = false;
        // Confirmou sem mudar nada: o átomo fica como está.
        if (target is not null && (target.Interpret != false) == interpret && text == WrittenLabel(target, out chargeWritten)) return;
        _document.Checkpoint();
        target ??= Molecule.AddAtom(at.X, at.Y);
        if (!interpret)
        {
            target.Element = text;
            target.Charge = 0;
            target.ShowLabel = text == "C";
            target.Interpret = false;
            _document.RaiseChanged();
            return;
        }
        if (target.Interpret == false) { target.Interpret = null; target.Charge = 0; }
        var (element, charge, showCarbon) = ChemText.Label(text);
        var signed = text[^1] is '+' or '-' or '−';
        // Carga que não cabia no texto mostrado continua no átomo; a que estava escrita segue o que foi digitado.
        var keep = !signed && !chargeWritten && target.Element == element;
        target.Element = element;
        if (!keep) target.Charge = charge;
        target.ShowLabel = showCarbon;
        _document.RaiseChanged();
        if (!Elements.IsElement(element) && !Abbreviations.IsKnown(element))
            Hint?.Invoke(L.T($"\"{element}\" ficou como rótulo livre. Para o 3D e o nome, use um elemento ou uma abreviação conhecida.",
                             $"\"{element}\" was kept as a free label. For 3D and naming, use an element or a known abbreviation."));
    }

    /// <summary>Interpretar ou não o que for escrito neste documento daqui em diante (fica guardado no arquivo).</summary>
    internal void SetInterpretDocument(bool on)
    {
        if (Molecule.KeepTextRaw == !on) return;
        Molecule.KeepTextRaw = !on;
        _document.RaiseChanged();
        Hint?.Invoke(on ? L.T("O que for escrito neste documento volta a ser interpretado (CH3 → CH₃, OH- → OH⁻).", "What is typed in this document is interpreted again (CH3 → CH₃, OH- → OH⁻).")
                        : L.T("O que for escrito neste documento fica como digitado. O que já estava escrito não muda.", "What is typed in this document stays as typed. What was already written does not change."));
    }

    private Views.InterpretToggles? _labelToggles;
    private Popup? _labelPopup;

    /// <summary>As chaves de interpretar, num cartão embaixo do editor de rótulo.</summary>
    private void ShowLabelToggles(FrameworkElement host, Atom? atom)
    {
        var toggles = new Views.InterpretToggles(atom?.Interpret != false, !Molecule.KeepTextRaw);
        toggles.Changed += () => SetInterpretDocument(toggles.Document);
        _labelToggles = toggles;
        _labelPopup = new Popup
        {
            AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Bottom, PlacementTarget = host, VerticalOffset = 2,
            Child = Views.TextEditorBox.Card(toggles),
        };
        host.Loaded += (_, _) => { if (_labelPopup is { } p) p.IsOpen = true; };
    }

    /// <summary>Fecha o cartão e devolve se o rótulo deve ser interpretado.</summary>
    private bool HideLabelToggles()
    {
        if (_labelPopup is { } p) p.IsOpen = false;
        _labelPopup = null;
        var active = _labelToggles?.Active ?? !Molecule.KeepTextRaw;
        _labelToggles = null;
        return active;
    }

    // ------------------------------------------------------------------ vidraria: a mesma peça, só uma por lugar

    private static bool Stacked(Shape a, Shape b, double tolerance) =>
        a != b && a.Kind == ShapeKind.Apparatus && b.Kind == ShapeKind.Apparatus && a.Part == b.Part && a.FlipX == b.FlipX
        && (Glassware.Center(a) - Glassware.Center(b)).Length < tolerance
        && Math.Abs(((a.Rotation - b.Rotation) % 360 + 540) % 360 - 180) < 2;

    /// <summary>Já existe a mesma peça exatamente ali?</summary>
    private bool OccupiedBySame(Shape piece) => Molecule.Shapes.Any(s => Stacked(piece, s, 0.25));

    /// <summary>
    /// Depois de arrastar ou colar: se uma peça da seleção parou exatamente em cima de outra igual, a seleção anda um pouco
    /// para o lado. Sobrepor continua valendo; esconder uma embaixo da outra, não.
    /// </summary>
    private bool Unstack()
    {
        var mine = _selectedShapes.Where(s => s.Kind == ShapeKind.Apparatus).ToList();
        if (mine.Count == 0) return false;
        var others = Molecule.Shapes.Where(s => s.Kind == ShapeKind.Apparatus && !_selectedShapes.Contains(s) && !_carry.Contains(s)).ToList();
        var moved = false;
        for (var i = 0; i < 40 && mine.Any(m => others.Any(o => Stacked(m, o, 0.15))); i++) { MoveSelection(new Vector(0.6, 0.6)); moved = true; }
        if (moved) Hint?.Invoke(L.T("Já havia uma peça igual exatamente nesse lugar: esta ficou um pouco ao lado.", "An identical piece was already in that exact place: this one was moved slightly aside."));
        return moved;
    }
}
