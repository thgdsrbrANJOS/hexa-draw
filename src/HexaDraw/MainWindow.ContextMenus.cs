using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw;

/// <summary>
/// Partes do menu do botão direito que dependem do que está selecionado: ligação dupla ou tripla (linhas tracejadas,
/// lado da segunda linha), setas (inverter, tipo, ponta e curva), formas (sombras) e átomos (destaque). Cada uma só
/// aparece quando faz sentido: com formas ou setas selecionadas, a vidraria some do menu.
/// </summary>
public partial class MainWindow
{
    private MenuItem? _bondMenu, _arrowMenu, _shapeMenu, _ratioMenu, _cycleMenu, _bracketMenu, _highlightMenu, _cleanItem, _nameItem, _expandItem, _convertItem, _variableItem, _stereoItem, _isotopeMenu, _coordinateItem, _shiftMenu, _symbolLightMenu, _aromaticMenu, _hydrogenMenu;

    private void BuildSelectionMenus(Func<string, string, string, RoutedEventHandler, string, MenuItem> item)
    {
        // Anel aromático: duplas alternadas ou o círculo no meio.
        _aromaticMenu = item("Anel aromático", "Aromatic ring", "", (_, _) => { }, "\uE9A9");
        _aromaticMenu.Items.Add(item("Duplas alternadas", "Alternating double bonds", "", (_, _) => { if (Canvas.SetRingCircles(false) > 0) StatusText.Text = L.T("Anel com as duplas alternadas.", "Ring drawn with alternating double bonds."); }, ""));
        _aromaticMenu.Items.Add(item("Círculo no meio", "Circle in the middle", "", (_, _) => { if (Canvas.SetRingCircles(true) > 0) StatusText.Text = L.T("Anel com o círculo no meio. A fórmula, o nome e o 3D continuam os mesmos.", "Ring drawn with the circle in the middle. Formula, name and 3D stay the same."); }, ""));

        _symbolLightMenu = SymbolLightMenu(item);

        // Hidrogênios dos átomos selecionados.
        _hydrogenMenu = item("Hidrogênios", "Hydrogens", "", (_, _) => { }, "\uE8D2");
        _hydrogenMenu.Items.Add(item("Mostrar no rótulo (CH, CH₂, CH₃)", "Show in the label (CH, CH₂, CH₃)", "", (_, _) => HydrogenEdit(MoleculeCanvas.HydrogenView.Labels), ""));
        _hydrogenMenu.Items.Add(item("Mostrar com a ligação (C–H)", "Show with the bond (C–H)", "", (_, _) => HydrogenEdit(MoleculeCanvas.HydrogenView.Bonds), ""));
        _hydrogenMenu.Items.Add(item("Esconder", "Hide", "", (_, _) => HydrogenEdit(MoleculeCanvas.HydrogenView.Hidden), ""));

        // Ligação: as opções mudam com a ordem (montadas na hora de abrir o menu).
        _bondMenu = item("Ligação", "Bond", "", (_, _) => { }, "\uE71B");

        // Seta: sentido, tipo, ponta e curva.
        _arrowMenu = item("Seta", "Arrow", "", (_, _) => { }, "\uE72A");
        _arrowMenu.Items.Add(item("Inverter o sentido", "Reverse direction", "", (_, _) => ArrowEdit(r =>
        {
            (r.X1, r.Y1, r.X2, r.Y2) = (r.X2, r.Y2, r.X1, r.Y1);
            r.Bend = -r.Bend;   // a curva continua do mesmo lado depois de trocar as pontas
            r.Anchor = -r.Anchor;   // e a seta menor do equilíbrio, no mesmo lugar
        }, "Sentido das setas invertido.", "Arrow direction reversed."), "\uE8CB"));
        _arrowMenu.Items.Add(item("Pontas nos dois lados", "Heads on both ends", "", (_, _) => ArrowEdit(r => r.Kind = ArrowKind.Resonance,
            "Setas com ponta nos dois lados.", "Arrows with heads on both ends."), "\uE8AB"));
        _arrowMenu.Items.Add(item("Marcar como não reação (X vermelho)", "Mark as no reaction (red X)", "", (_, _) => { if (Canvas.MarkArrowsCrossed(false) > 0) StatusText.Text = L.T("Seta marcada com o X de não reação. O X é um texto: clique nele para trocar cor, fonte e tamanho.", "Arrow marked with the no-reaction X. The X is text: click it to change color, font and size."); }, "\uE711"));
        _arrowMenu.Items.Add(item("Marcar como não equilíbrio (X vermelho)", "Mark as no equilibrium (red X)", "", (_, _) => { if (Canvas.MarkArrowsCrossed(true) > 0) StatusText.Text = L.T("Seta de equilíbrio marcada com o X. O X é um texto: clique nele para trocar cor, fonte e tamanho.", "Equilibrium arrow marked with the X. The X is text: click it to change color, font and size."); }, "\uE711"));
        _arrowMenu.Items.Add(item("Tirar o X", "Remove the X", "", (_, _) => { if (Canvas.RemoveArrowCross() > 0) StatusText.Text = L.T("X tirado da seta.", "X removed from the arrow."); }, ""));
        _arrowMenu.Items.Add(new Separator());
        var kinds = item("Tipo", "Type", "", (_, _) => { }, "");
        foreach (var (kind, pt, en) in new (ArrowKind, string, string)[]
        {
            (ArrowKind.Reaction, "Reação (→)", "Reaction (→)"), (ArrowKind.Half, "Meia seta, um elétron (⇀)", "Half arrow, one electron (⇀)"),
            (ArrowKind.Equilibrium, "Equilíbrio, meias setas (⇌)", "Equilibrium, half arrows (⇌)"), (ArrowKind.EquilibriumFull, "Equilíbrio, setas cheias (⇄)", "Equilibrium, full arrows (⇄)"),
            (ArrowKind.Resonance, "Ressonância (↔)", "Resonance (↔)"), (ArrowKind.Retrosynthesis, "Retrossíntese (⇒)", "Retrosynthesis (⇒)"),
            (ArrowKind.NoReaction, "Não ocorre (→ cortada)", "No reaction (crossed →)"),
            (ArrowKind.NoReactionHash, "Não ocorre (dois traços)", "No reaction (hashed)"), (ArrowKind.Dipole, "Dipolo (+→)", "Dipole (+→)"),
        })
            kinds.Items.Add(item(pt, en, "", (_, _) => ArrowEdit(r => { r.Kind = kind; if (!r.CanBend) r.Bend = 0; }, $"Tipo: {pt}.", $"Type: {en}."), ""));
        _arrowMenu.Items.Add(kinds);
        // Equilíbrio deslocado: quanto e para que lado, e onde fica a seta menor. O Tag diz o que marcar ao abrir.
        _shiftMenu = item("Deslocamento do equilíbrio", "Equilibrium shift", "", (_, _) => { }, "");
        void Ratio(double ratio, string pt, string en)
        {
            var choice = item(pt, en, "", (_, _) => ShiftEdit(r => r.Ratio = ratio, $"Equilíbrio: {pt}.", $"Equilibrium: {en}."), "");
            choice.Tag = ratio;
            _shiftMenu.Items.Add(choice);
        }
        Ratio(1, "Setas iguais", "Equal arrows");
        foreach (var n in new[] { 1.5, 2.5, 5, 10 }) Ratio(n, FormattableString.Invariant($"Para os produtos, {n}×").Replace('.', ','), FormattableString.Invariant($"Toward the products, {n}×"));
        foreach (var n in new[] { 1.5, 2.5, 5, 10 }) Ratio(1 / n, FormattableString.Invariant($"Para os reagentes, {n}×").Replace('.', ','), FormattableString.Invariant($"Toward the reactants, {n}×"));
        _shiftMenu.Items.Add(item("Personalizado…", "Custom…", "", (_, _) => AskShift(), ""));
        _shiftMenu.Items.Add(new Separator());
        foreach (var (side, pt, en) in new[] { (0, "Seta menor no centro", "Shorter arrow centered"), (-1, "Seta menor à esquerda", "Shorter arrow on the left"), (1, "Seta menor à direita", "Shorter arrow on the right") })
        {
            var choice = item(pt, en, "", (_, _) => ShiftEdit(r => r.ShortSide = side, $"{pt}.", $"{en}."), "");
            choice.Tag = side;
            _shiftMenu.Items.Add(choice);
        }
        _arrowMenu.Items.Add(_shiftMenu);
        var heads = item("Ponta", "Head", "", (_, _) => { }, "");
        foreach (var (head, pt, en) in new (ArrowHead, string, string)[]
        {
            (ArrowHead.Standard, "Cheia", "Solid"), (ArrowHead.Large, "Cheia grande", "Large solid"), (ArrowHead.Open, "Aberta (só os traços)", "Open (lines only)"), (ArrowHead.Hollow, "Vazada (contorno)", "Hollow (outline)"),
        })
            heads.Items.Add(item(pt, en, "", (_, _) => ArrowEdit(r => r.Head = head, $"Ponta: {pt}.", $"Head: {en}."), ""));
        _arrowMenu.Items.Add(heads);
        var curves = item("Curva", "Curve", "", (_, _) => { }, "");
        foreach (var bend in new[] { 0.0, 60, 90, 120, 180, 270 })
            curves.Items.Add(item(bend == 0 ? "Reta" : $"{bend:0}°", bend == 0 ? "Straight" : $"{bend:0}°", "", (_, _) => ArrowEdit(r => { if (r.CanBend) r.Bend = Math.Sign(r.Bend == 0 ? 1 : r.Bend) * bend; },
                bend == 0 ? "Setas retas." : $"Curva de {bend:0}°.", bend == 0 ? "Straight arrows." : $"{bend:0}° curve."), ""));
        curves.Items.Add(new Separator());
        curves.Items.Add(item("Curvar para o outro lado", "Curve to the other side", "", (_, _) => ArrowEdit(r => r.Bend = -r.Bend, "Curva para o outro lado.", "Curve flipped."), ""));
        _arrowMenu.Items.Add(curves);

        // Forma: sombras e preenchimento.
        _shapeMenu = item("Forma", "Shape", "", (_, _) => { }, "\uE91F");
        _shapeMenu.Items.Add(item("Sem sombra", "No shadow", "", (_, _) => ShapeEdit(s => s.Shadow = false, "Formas sem sombra.", "Shapes without shadow."), ""));
        foreach (var (style, pt, en) in new (ShadowStyle, string, string)[]
        {
            (ShadowStyle.Soft, "Sombra suave", "Soft shadow"), (ShadowStyle.Hard, "Sombra sólida", "Solid shadow"), (ShadowStyle.Long, "Sombra longa", "Long shadow"),
            (ShadowStyle.Glow, "Brilho em volta", "Outer glow"), (ShadowStyle.Inner, "Sombra interna", "Inner shadow"),
        })
            _shapeMenu.Items.Add(item(pt, en, "", (_, _) => ShapeEdit(s => { s.Shadow = true; s.ShadowStyle = style; }, $"{pt} nas formas.", $"{en} on the shapes."), ""));
        _shapeMenu.Items.Add(new Separator());
        _shapeMenu.Items.Add(item("Preencher com a cor da página", "Fill with the page color", "", (_, _) => ShapeEdit(s => s.Filled = !s.Filled, "Preenchimento trocado.", "Fill toggled."), ""));
        var kindsMenu = item("Trocar a forma", "Change the shape", "", (_, _) => { }, "");
        foreach (var (kind, pt, en) in new (ShapeKind, string, string)[]
        {
            (ShapeKind.Rectangle, "Retângulo", "Rectangle"), (ShapeKind.RoundedRectangle, "Retângulo arredondado", "Rounded rectangle"), (ShapeKind.Ellipse, "Elipse", "Ellipse"), (ShapeKind.Triangle, "Triângulo", "Triangle"),
        })
            kindsMenu.Items.Add(item(pt, en, "", (_, _) => ShapeEdit(s => { if (s.Kind != ShapeKind.Line) s.Kind = kind; }, $"Forma: {pt}.", $"Shape: {en}."), ""));
        _shapeMenu.Items.Add(kindsMenu);
        // Proporção (largura : altura): 1:1 faz o quadrado e o círculo.
        _ratioMenu = item("Proporção", "Aspect ratio", "", (_, _) => { }, "");
        foreach (var r in ShapeRatio.Presets)
        {
            var name = ShapeRatio.Text(r);
            _ratioMenu.Items.Add(item(r.W == r.H ? $"{name} (quadrado, círculo)" : name, r.W == r.H ? $"{name} (square, circle)" : name, "", (_, _) => RatioEdit(_ => r.W / r.H, name), ""));
        }
        _ratioMenu.Items.Add(new Separator());
        _ratioMenu.Items.Add(item("Trocar largura e altura", "Swap width and height", "", (_, _) => RatioEdit(s => s.Rect.Height / s.Rect.Width, null), ""));
        _ratioMenu.Items.Add(item("Personalizada…", "Custom…", "", (_, _) => AskRatio(), ""));
        _shapeMenu.Items.Add(_ratioMenu);

        // Ciclo catalítico: a forma vira setas que seguem o contorno dela, deixando espaço para as moléculas.
        _cycleMenu = item("Converter em ciclo catalítico", "Convert to catalytic cycle", "", (_, _) => { }, "\uE895");
        _cycleMenu.Items.Add(item("Setas entre as moléculas sobre a linha", "Arrows between the molecules on the outline", "", (_, _) => MakeCycle(0), ""));
        foreach (var n in new[] { 3, 4, 5, 6, 8 })
        {
            var equal = item($"{n} setas iguais", $"{n} equal arrows", "", (_, _) => MakeCycle(n), "");
            equal.Tag = n;
            _cycleMenu.Items.Add(equal);
        }

        // Colchetes e parênteses: texto embaixo (polímero) e em cima (intermediário, carga).
        _bracketMenu = item("Colchetes e parênteses", "Brackets and parentheses", "", (_, _) => { }, "\uE943");
        var below = item("Texto embaixo", "Text below", "", (_, _) => { }, "");
        foreach (var t in new[] { "n", "m", "x", "y" }) below.Items.Add(item(t, t, "", (_, _) => EnclosureEdit(s => s.Below = t), ""));
        below.Items.Add(item("Outro…", "Other…", "", (_, _) => AskEnclosureText(below: true), ""));
        below.Items.Add(item("Nenhum", "None", "", (_, _) => EnclosureEdit(s => s.Below = null), ""));
        var above = item("Texto em cima", "Text above", "", (_, _) => { }, "");
        foreach (var (t, pt, en) in new[] { ("‡", "‡ (estado de transição)", "‡ (transition state)"), ("+", "+", "+"), ("−", "−", "−"), ("•+", "•+ (cátion radical)", "•+ (radical cation)"), ("•−", "•− (ânion radical)", "•− (radical anion)"), ("2+", "2+", "2+"), ("2−", "2−", "2−") })
            above.Items.Add(item(pt, en, "", (_, _) => EnclosureEdit(s => s.Above = t), ""));
        above.Items.Add(item("Outro…", "Other…", "", (_, _) => AskEnclosureText(below: false), ""));
        above.Items.Add(item("Nenhum", "None", "", (_, _) => EnclosureEdit(s => s.Above = null), ""));
        _bracketMenu.Items.Add(below);
        _bracketMenu.Items.Add(above);
        _bracketMenu.Items.Add(new Separator());
        _bracketMenu.Items.Add(item("Trocar para colchetes [ ]", "Switch to brackets [ ]", "", (_, _) => EnclosureEdit(s => s.Kind = ShapeKind.Brackets), ""));
        _bracketMenu.Items.Add(item("Trocar para parênteses ( )", "Switch to parentheses ( )", "", (_, _) => EnclosureEdit(s => s.Kind = ShapeKind.Parens), ""));

        // Destaque dos átomos: esfera pastel atrás do átomo.
        _highlightMenu = item("Destacar átomo", "Highlight atom", "", (_, _) => { }, "\uE7E6");
        _highlightMenu.Items.Add(item("Sem destaque", "No highlight", "", (_, _) => AtomEdit(a => a.Highlight = null, "Destaque tirado.", "Highlight removed."), ""));
        foreach (var (hex, pt, en) in Views.FormatPanel.RingColors.Take(8))
        {
            var m = item(pt, en, "", (_, _) => AtomEdit(a => a.Highlight = hex, $"Destaque {pt.ToLowerInvariant()} atrás do átomo.", $"{en} highlight behind the atom."), "");
            m.Icon = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Fill = MoleculeRenderer.BrushOf(hex) };
            _highlightMenu.Items.Add(m);
        }

        _expandItem = item("Expandir abreviação", "Expand abbreviation", "", (_, _) => { var n = Canvas.ExpandSelectedAbbreviations(); StatusText.Text = L.N(n, "abreviação expandida", "abreviações expandidas", "abbreviation expanded", "abbreviations expanded") + L.T(". Ctrl+Z desfaz.", ". Ctrl+Z undoes."); }, "\uE8A3");
        _convertItem = item("Converter texto em estrutura", "Convert text to structure", "", (_, _) => ConvertTexts(), "\uE8AB");
        _variableItem = item("Substituinte de posição variável (R)", "Variable-position substituent (R)", "", (_, _) => AddVariable(), "\uE8C8");
        _coordinateItem = item("Coordenar a um metal (ηⁿ)", "Coordinate to a metal (ηⁿ)", "", (_, _) => CoordinateMetal(), "\uE71B");
        _cleanItem = item("Otimizar a geometria 2D", "Clean up 2D geometry", "Ctrl+Shift+K", (_, _) => Clean2D(), "\uE9D5");
        _stereoItem = item("Mostrar R/S e E/Z", "Show R/S and E/Z", "", (_, _) => ToggleStereo(), "\uE8AC");
        _isotopeMenu = item("Isótopo", "Isotope", "", (_, _) => { }, "\uE9D9");
        _isotopeMenu.Items.Add(item("Nenhum", "None", "", (_, _) => { }, ""));   // trocado ao abrir
        _nameItem = item("Nomear a estrutura (IUPAC)", "Name the structure (IUPAC)", "", (_, _) => NameSelection(), "\uE8EC");
    }

    private void FillIsotopes(Func<string, string, string, RoutedEventHandler, string, MenuItem> item, string element)
    {
        var menu = _isotopeMenu!;
        menu.Items.Clear();
        var now = Canvas.SelectedAtoms.Select(a => a.Element == "D" ? 2 : a.Element == "T" ? 3 : a.Isotope).Distinct().ToList();
        void Add(string pt, string en, int mass)
        {
            var m = item(pt, en, "", (_, _) => SetIsotope(element, mass), "");
            m.IsChecked = now.Count == 1 && now[0] == mass;
            menu.Items.Add(m);
        }
        Add("Natural (sem marca)", "Natural (unlabelled)", 0);
        menu.Items.Add(new Separator());
        foreach (var mass in Isotopes.Common.GetValueOrDefault(element) ?? []) Add($"{mass}{element}", $"{mass}{element}", mass);
        menu.Items.Add(item("Outro…", "Other…", "", (_, _) =>
        {
            var known = Isotopes.Of(element);
            var text = Dialog.Prompt(this, L.T("Isótopo", "Isotope"), L.T($"Número de massa do isótopo de {element} (de {known[0]} a {known[^1]}):", $"Mass number of the {element} isotope ({known[0]} to {known[^1]}):"),
                now.Count == 1 && now[0] > 0 ? now[0].ToString() : "");
            if (text is null) return;
            if (int.TryParse(text.Trim(), out var mass) && (mass == 0 || Isotopes.Exists(element, mass))) SetIsotope(element, mass);
            else Dialog.Warn(this, L.T("Isótopo não encontrado", "Isotope not found"), L.T($"Não há um isótopo conhecido de {element} com o número de massa \"{text.Trim()}\".", $"There is no known {element} isotope with mass number \"{text.Trim()}\"."));
        }, ""));
    }

    private void SetIsotope(string element, int mass) => AtomEdit(a =>
    {
        // Hidrogênio 2 e 3 têm símbolo próprio.
        if (element == "H") { a.Element = mass == 2 ? "D" : mass == 3 ? "T" : "H"; if (mass is not (2 or 3)) a.Isotope = mass; }
        else a.Isotope = mass;
    }, mass == 0 ? "Marca de isótopo tirada." : $"Isótopo {mass}{element} marcado.", mass == 0 ? "Isotope label removed." : $"{mass}{element} labelled.");

    private void ToggleStereo()
    {
        if (Workspace.Active is not { } w) return;
        var on = w.Document.Molecule.ShowStereo = !w.Document.Molecule.ShowStereo;
        w.Document.IsDirty = true;
        w.Document.RaiseChanged();
        StereoSwitch.IsChecked = on;
        var found = Stereo.Of(w.Document.Molecule);
        StatusText.Text = !on ? L.T("R/S e E/Z escondidos.", "R/S and E/Z hidden.")
            : found.IsEmpty ? L.T("R/S e E/Z ligados. Ainda não há centro com cunha ou tracejada nem dupla com geometria definida.", "R/S and E/Z on. There is no center with a wedge or hash, nor a double bond with defined geometry, yet.")
            : L.T("R/S e E/Z à vista: ", "R/S and E/Z shown: ") + StereoText(w.Document.Molecule, w.Document.Molecule.Atoms) + ".";
    }

    private void OnStereoSwitch(object sender, RoutedEventArgs e)
    {
        if (Workspace.Active is null) { StereoSwitch.IsChecked = false; return; }
        ToggleStereo();
    }

    /// <summary>Descritores dos átomos dados, para o painel e as janelas ("R, S; E"); vazio se não houver.</summary>
    internal static string StereoText(Molecule mol, IEnumerable<Atom> atoms)
    {
        var found = Stereo.Of(mol);
        if (found.IsEmpty) return "";
        var set = atoms as IReadOnlyCollection<Atom> == mol.Atoms ? null : atoms.ToHashSet();
        var centers = mol.Atoms.Where(a => found.Centers.ContainsKey(a) && set?.Contains(a) != false).Select(a => found.Centers[a]).ToList();
        var bonds = mol.Bonds.Where(b => found.Bonds.ContainsKey(b) && (set is null || set.Contains(b.A) && set.Contains(b.B))).Select(b => found.Bonds[b]).ToList();
        static string List(List<char> l) => l.Count > 6 ? string.Join(", ", l.GroupBy(c => c).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}")) : string.Join(", ", l);
        return string.Join("; ", new[] { List(centers), List(bonds) }.Where(t => t.Length > 0));
    }

    /// <summary>Monta as opções da ligação conforme a ordem da ligação selecionada.</summary>
    /// <summary>Itens do menu da ligação selecionada que escolhem as linhas tracejadas (para o autoteste).</summary>
    internal List<MenuItem> DashItems()
    {
        CanvasMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
        return [.. _bondMenu!.Items.OfType<MenuItem>().Where(i => i.Tag is DashLook)];
    }

    private void FillBondMenu(Func<string, string, string, RoutedEventHandler, string, MenuItem> item)
    {
        var menu = _bondMenu!;
        menu.Items.Clear();
        var bonds = Canvas.SelectedBonds.ToList();
        var order = bonds.Count == 0 ? 0 : bonds.Max(b => b.Order);
        void Dash(string pt, string en, int mask)
        {
            var i = item(pt, en, "", (_, _) => BondEdit(b => { if (b.Order == order) b.Dashes = mask; }, pt + ".", en + "."), "");
            i.Tag = new DashLook(order, mask, pt, en);
            i.IsChecked = bonds.Where(b => b.Order == order).All(b => b.Dashes == mask);
            menu.Items.Add(i);
        }
        // "Dupla: só a π tracejada" → "Só a π tracejada": o menu já diz qual é a ligação.
        static string Short(string t) => t[(t.IndexOf(':') + 2)..] is var rest ? char.ToUpperInvariant(rest[0]) + rest[1..] : t;
        foreach (var (o, pt, en) in new[] { (1, "Simples", "Single"), (2, "Dupla", "Double"), (3, "Tripla", "Triple") })
            menu.Items.Add(item(pt, en, o.ToString(), (_, _) => BondEdit(b => { b.Order = o; b.Stereo = BondStereo.None; b.Dashes = 0; Editing.StraightenTriple(Canvas.Molecule, b); }, $"Ligação {pt.ToLowerInvariant()}.", $"{en} bond."), ""));
        if (order == 2)
        {
            menu.Items.Add(new Separator());
            Dash("Duas linhas cheias", "Both lines solid", 0);
            foreach (var l in DashLook.All.Where(l => l.Order == 2)) Dash(Short(l.Pt), Short(l.En), l.Mask);
            menu.Items.Add(new Separator());
            menu.Items.Add(item("Segunda linha do outro lado", "Second line on the other side", "", (_, _) => BondEdit(b =>
            {
                // Dentro de um anel, ou com o lado já escolhido, guarda o lado oposto ao que se vê.
                if (b.Side is null && Canvas.Molecule.SmallestRing(b) is null) b.FlipSide = !b.FlipSide;
                else b.Side = MoleculeRenderer.SideOf(Canvas.Molecule, b) == 2 ? 1 : 2;
            }, "Lado da segunda linha trocado.", "Second line side flipped."), ""));
        }
        else if (order == 3)
        {
            menu.Items.Add(new Separator());
            Dash("Três linhas cheias", "All three lines solid", 0);
            foreach (var l in DashLook.All.Where(l => l.Order == 3)) Dash(Short(l.Pt), Short(l.En), l.Mask);
        }
    }

    private void EnclosureEdit(Action<Shape> change)
    {
        if (Canvas.ApplyFormat(shape: s => { if (s.Kind is ShapeKind.Brackets or ShapeKind.Parens) change(s); }))
            StatusText.Text = L.T("Colchetes alterados.", "Brackets changed.");
    }

    private void AskEnclosureText(bool below)
    {
        var current = Canvas.SelectedShapes.FirstOrDefault(s => s.Kind is ShapeKind.Brackets or ShapeKind.Parens);
        var text = Dialog.Prompt(this, below ? L.T("Texto embaixo", "Text below") : L.T("Texto em cima", "Text above"),
            below ? L.T("Escreva o n, embaixo à direita: uma letra (n, m, x) ou um número. Com número em volta de carbonos, como (CH2)5, o programa entende a molécula inteira (fórmula, massa e 3D).", "Type the n, below on the right: a letter (n, m, x) or a number. With a number around carbons, such as (CH2)5, the program understands the whole molecule (formula, mass and 3D).")
                  : L.T("Escreva o que vai em cima, à direita (por exemplo ‡, 2+ ou •+).", "Type what goes above, on the right (for example ‡, 2+ or •+)."),
            (below ? current?.Below : current?.Above) ?? "");
        if (text is null) return;
        var value = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        EnclosureEdit(s => { if (below) s.Below = value; else s.Above = value; });
    }

    private void ConvertTexts()
    {
        var (done, failed) = Canvas.ConvertTextToStructure();
        if (failed.Count > 0)
            Dialog.Warn(this, L.T("Texto não reconhecido", "Text not recognized"),
                L.T($"Não deu para entender: {string.Join(", ", failed)}.\n\nEntendo fórmulas de complexos ([Cp*RhCl2]2, Cp2Fe, RhCl(PPh3)3), abreviações (Bn, Ph, OMe, Boc, Ts…) e SMILES (por exemplo CCO). Grupos genéricos como R e Ar não têm estrutura.",
                    $"Could not understand: {string.Join(", ", failed)}.\n\nI understand complex formulas ([Cp*RhCl2]2, Cp2Fe, RhCl(PPh3)3), abbreviations (Bn, Ph, OMe, Boc, Ts…) and SMILES (for example CCO). Generic groups such as R and Ar have no structure."));
        if (done > 0) StatusText.Text = L.N(done, "texto convertido em estrutura", "textos convertidos em estrutura", "text converted to structure", "texts converted to structure") + L.T(". Ctrl+Z desfaz.", ". Ctrl+Z undoes.");
    }

    private void CoordinateMetal()
    {
        if (Coordination.FromSelection(Canvas.Molecule, Canvas.SelectedAtoms) is not { } found) return;
        string? metal = null;
        if (found.Metal is null)
        {
            metal = Dialog.Prompt(this, L.T("Coordenar a um metal", "Coordinate to a metal"), L.T("Símbolo do metal (Pd, Pt, Fe…) ou M para um metal qualquer:", "Metal symbol (Pd, Pt, Fe…) or M for any metal:"), "Pd")?.Trim();
            if (string.IsNullOrEmpty(metal)) return;
            if (!Coordination.IsMetalLabel(metal))
            {
                Dialog.Warn(this, L.T("Metal não reconhecido", "Metal not recognized"), L.T($"\"{metal}\" não é o símbolo de um metal.", $"\"{metal}\" is not a metal symbol."));
                return;
            }
        }
        var n = Canvas.CoordinateSelection(metal);
        if (n > 0) StatusText.Text = L.T($"Coordenação η{Superscript(n)} ao metal adicionada. Ctrl+Z desfaz.", $"η{Superscript(n)} coordination to the metal added. Ctrl+Z undoes.");
    }

    private static char Superscript(int n) => "⁰¹²³⁴⁵⁶⁷⁸⁹"[n];

    private void AddVariable()
    {
        var label = Canvas.AddVariableSubstituent();
        StatusText.Text = label is null
            ? L.T("Selecione uma ligação de anel, dupla ou tripla (clique nela) para pôr o substituinte de posição variável.", "Select a ring, double or triple bond (click it) to add the variable-position substituent.")
            : L.T($"{label} de posição variável adicionado. Use T no R para trocar o rótulo (R1, R², Ar, X…); com um metal numa dupla ou tripla, vira a coordenação η². Com R não há 3D.",
                  $"Variable-position {label} added. Use T on the R to change the label (R1, Ar, X…); with a metal on a double or triple bond it becomes η² coordination. With an R there is no 3D.");
    }

    private void MakeCycle(int count)
    {
        var made = Canvas.ConvertToCycle(count);
        StatusText.Text = made > 0
            ? L.T($"Ciclo catalítico com {made} setas. Clique numa seta para trocar o tipo, a ponta ou a curva; arraste as pontas para ajustar.",
                  $"Catalytic cycle with {made} arrows. Click an arrow to change its type, head or curve; drag the ends to adjust.")
            : L.T("Selecione um círculo, elipse, triângulo, quadrado ou retângulo maior para converter.", "Select a larger circle, ellipse, triangle, square or rectangle to convert.");
    }

    private void RatioEdit(Func<Shape, double> ratio, string? name)
    {
        if (Canvas.SetShapeRatio(ratio) == 0) return;
        StatusText.Text = name is null ? L.T("Largura e altura trocadas.", "Width and height swapped.") : L.T($"Proporção {name}.", $"Aspect ratio {name}.");
    }

    private void AskRatio()
    {
        var text = Dialog.Prompt(this, L.T("Proporção personalizada", "Custom aspect ratio"), L.T("Largura e altura, como 5:2 ou 1,5:1:", "Width and height, such as 5:2 or 1.5:1:"), "5:2");
        if (text is null) return;
        if (ShapeRatio.Parse(text) is { } r) RatioEdit(_ => r.W / r.H, ShapeRatio.Text(r));
        else Dialog.Warn(this, L.T("Proporção não reconhecida", "Aspect ratio not recognized"), L.T("Escreva dois números maiores que zero separados por dois-pontos, como 5:2.", "Type two numbers greater than zero separated by a colon, such as 5:2."));
    }

    /// <summary>Tipo da ligação pelo menu. As perpendiculares e os apoios delas ficam como estão: não são duplas nem cunhas.</summary>
    private void BondEdit(Action<Bond> change, string pt, string en) { if (Canvas.ApplyFormat(bond: b => { if (b.Stereo is not (BondStereo.Variable or BondStereo.Hidden)) change(b); })) StatusText.Text = L.T(pt, en); }
    private void HydrogenEdit(MoleculeCanvas.HydrogenView view)
    {
        var n = Canvas.ShowHydrogens(view);
        StatusText.Text = n == 0 ? L.T("Nada mudou nos átomos selecionados.", "Nothing changed in the selected atoms.")
            : view == MoleculeCanvas.HydrogenView.Hidden ? L.T("Hidrogênios escondidos.", "Hydrogens hidden.") : L.T("Hidrogênios à vista.", "Hydrogens shown.");
    }

    private void ShiftEdit(Action<Arrow> change, string pt, string en) => ArrowEdit(r => { if (r.IsEquilibrium) change(r); }, pt, en);

    internal MenuItem ShiftMenuForTest => _shiftMenu!;

    private void AskShift()
    {
        var text = Dialog.Prompt(this, L.T("Deslocamento do equilíbrio", "Equilibrium shift"), L.T("Seta de ida e seta de volta, como 3:1 (para os produtos) ou 1:3 (para os reagentes), até 10:1:", "Forward and reverse arrows, such as 3:1 (toward the products) or 1:3 (toward the reactants), up to 10:1:"), "3:1");
        if (text is null) return;
        if (ShapeRatio.Parse(text) is { } p) ShiftEdit(r => r.Ratio = Math.Clamp(p.W / p.H, 0.1, 10), $"Equilíbrio: {ShapeRatio.Text(p)}.", $"Equilibrium: {ShapeRatio.Text(p)}.");
        else Dialog.Warn(this, L.T("Proporção não reconhecida", "Ratio not recognized"), L.T("Escreva dois números maiores que zero separados por dois-pontos, como 3:1.", "Type two numbers greater than zero separated by a colon, such as 3:1."));
    }

    private void ArrowEdit(Action<Arrow> change, string pt, string en) { if (Canvas.ApplyFormat(arrow: change)) StatusText.Text = L.T(pt, en); }
    private void ShapeEdit(Action<Shape> change, string pt, string en) { if (Canvas.ApplyFormat(shape: s => { if (!Glassware.IsApparatus(s) && !Hoses.IsHose(s)) change(s); })) StatusText.Text = L.T(pt, en); }
    private void AtomEdit(Action<Atom> change, string pt, string en) { if (Canvas.ApplyFormat(atom: change)) StatusText.Text = L.T(pt, en); }

    /// <summary>Mostra no menu só o que vale para a seleção atual.</summary>
    private void UpdateSelectionMenus(Func<string, string, string, RoutedEventHandler, string, MenuItem> item, MenuItem glass)
    {
        var c = Canvas;
        var bonds = c.SelectedBonds.ToList();
        var plainShapes = c.SelectedShapes.Any(s => !Glassware.IsApparatus(s) && !Hoses.IsHose(s) && s.Kind is not (ShapeKind.Brackets or ShapeKind.Parens));
        var glassware = c.SelectionHasApparatus || c.SelectedShapes.Any(Hoses.IsHose);
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        FillBondMenu(item);
        var aromatic = c.SelectedAromaticRings();
        _aromaticMenu!.Visibility = V(aromatic.Count > 0);
        var circled = aromatic.Count(r => RingCircles.Of(c.Molecule, r) is not null);
        if (_aromaticMenu.Items[0] is MenuItem alternating) alternating.IsChecked = aromatic.Count > 0 && circled == 0 && !aromatic.Any(r => RingCircles.IsDelocalized(c.Molecule, r));
        if (_aromaticMenu.Items[1] is MenuItem withCircle) withCircle.IsChecked = aromatic.Count > 0 && circled == aromatic.Count;
        var (canShow, canHide) = (Hydrogens.CanShow(c.Molecule, c.SelectedAtoms), Hydrogens.CanHide(c.Molecule, c.SelectedAtoms));
        _hydrogenMenu!.Visibility = V(canShow || canHide);
        if (_hydrogenMenu.Items[2] is MenuItem hide) hide.IsEnabled = canHide;
        _bondMenu!.Visibility = V(bonds.Count > 0 && c.SelectedArrows.Count == 0 && c.SelectedShapes.Count == 0);
        _arrowMenu!.Visibility = V(c.SelectedArrows.Count > 0);
        var balances = c.SelectedArrows.Where(r => r.IsEquilibrium).ToList();
        _shiftMenu!.Visibility = V(balances.Count > 0);
        foreach (var m in _shiftMenu.Items.OfType<MenuItem>())
        {
            if (m.Tag is double ratio) m.IsChecked = balances.Count > 0 && balances.All(r => Math.Abs(r.Shift / ratio - 1) < 0.01);
            // Com as duas iguais não há seta menor para mudar de lugar.
            if (m.Tag is int side) (m.IsEnabled, m.IsChecked) = (balances.Any(r => r.Shift != 1), balances.Any(r => r.Shift != 1) && balances.All(r => r.ShortSide == side));
        }
        _symbolLightMenu!.Visibility = V(c.SelectedShapes.Any(HasLightSymbol));
        _shapeMenu!.Visibility = V(plainShapes);
        _bracketMenu!.Visibility = V(c.SelectedShapes.Any(s => s.Kind is ShapeKind.Brackets or ShapeKind.Parens));
        var cycle = c.SelectedShapes.Count == 1 && CatalyticCycle.Converts(c.SelectedShapes.First()) ? c.SelectedShapes.First() : null;
        _cycleMenu!.Visibility = V(cycle is not null);
        // Menos setas do que lados cortaria os cantos.
        foreach (var m in _cycleMenu.Items.OfType<MenuItem>().Where(m => m.Tag is int)) m.Visibility = V(cycle is not null && (int)m.Tag >= CatalyticCycle.MinArrows(cycle));
        _ratioMenu!.Visibility = V(c.SelectedShapes.Any(s => ShapeRatio.Applies(s.Kind)));
        _highlightMenu!.Visibility = V(c.SelectedAtoms.Count > 0);
        // Personalizar peça: só com vidraria ou mangueira selecionada.
        glass.Visibility = V(glassware);
        _cleanItem!.Visibility = V(c.SelectedAtoms.Count > 1);
        _variableItem!.Visibility = V(bonds.Count == 1 && c.SelectedAtoms.Count == 2 && Editing.CrossDirection(c.Molecule, bonds[0]) is not null);
        _coordinateItem!.Visibility = V(Coordination.FromSelection(c.Molecule, c.SelectedAtoms) is not null);
        _expandItem!.Visibility = V(c.SelectedAbbreviations.Any());
        _convertItem!.Visibility = V(c.HasConvertibleText);
        _stereoItem!.IsChecked = c.Molecule.ShowStereo;
        var element = c.SelectedAtoms.Select(a => a.Element is "D" or "T" ? "H" : a.Element).Distinct().Take(2).ToList();
        _isotopeMenu!.Visibility = V(element.Count == 1 && Elements.IsElement(element[0]) && Isotopes.Of(element[0]).Count > 0);
        if (_isotopeMenu.Visibility == Visibility.Visible) FillIsotopes(item, element[0]);
        _nameItem!.IsEnabled = c.SelectedAtoms.Count > 0 || c.Molecule.Atoms.Count > 0;
    }
}
