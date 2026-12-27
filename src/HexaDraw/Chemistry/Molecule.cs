using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Estilo da ligação simples: cunhas (estereoquímica), ondulada, tracejada (ligação parcial, de hidrogênio ou
/// de coordenação fraca), negrito e dativa (seta do doador para o aceptor, comum em complexos).
/// </summary>
/// <para>Variable: ligação de posição variável (substituinte R que cruza a ligação do anel, sem posição definida).
/// Hidden: ligação invisível que só prende a âncora da ligação variável ao anel (não é desenhada nem clicável).</para>
public enum BondStereo { None, Wedge, Hash, Wavy, Dashed, Bold, Dative, Variable, Hidden }

/// <summary>Átomo. As coordenadas são em "comprimentos de ligação" (1,0 = uma ligação), com o y para baixo.</summary>
public sealed class Atom
{
    private string _element = "C";
    public string Element
    {
        get => _element;
        set
        {
            // Trocou o elemento: as escolhas de escrita do rótulo antigo não valem mais.
            if (_element != value) { ShowLabel = false; Interpret = null; Isotope = 0; }
            _element = value;
        }
    }
    /// <summary>Número de massa do isótopo marcado (13 em ¹³C); 0 = composição natural. Deutério e trítio têm símbolo próprio (D, T).</summary>
    public int Isotope { get; set; }
    /// <summary>Carbono com o rótulo à vista (CH3, CH2), escrito pelo usuário; os hidrogênios seguem as ligações.</summary>
    public bool ShowLabel { get; set; }
    /// <summary>
    /// Interpretar o que foi escrito no rótulo (CH3 é metila, OH- tem carga). Falso: o texto fica exatamente como o usuário
    /// digitou, sem hidrogênios, índices nem estrutura. Null = ainda não escolhido (interpreta).
    /// </summary>
    public bool? Interpret { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public int Charge { get; set; }
    /// <summary>Elétrons desemparelhados (pontos): 1 = radical; com carga vira cátion ou ânion radical (•+, •−).</summary>
    public int Radicals { get; set; }
    /// <summary>Pares de elétrons livres desenhados (dois pontos cada) em volta do átomo.</summary>
    public int LonePairs { get; set; }
    /// <summary>Carga desenhada dentro de um círculo (⊕, ⊖), como nos mecanismos.</summary>
    public bool CircledCharge { get; set; }
    /// <summary>Esfera colorida atrás do átomo, para destacá-lo (#RRGGBB ou #AARRGGBB); null = sem destaque.</summary>
    public string? Highlight { get; set; }

    /// <summary>Grupo (Ctrl+G): objetos com o mesmo número se selecionam, movem e alinham juntos. 0 = sem grupo.</summary>
    public int Group { get; set; }
    /// <summary>Cor do rótulo em #RRGGBB; null = cor da página (ou do elemento, com cores ligadas).</summary>
    public string? Color { get; set; }
    /// <summary>Fonte do rótulo; null = a do estilo do documento.</summary>
    public string? Font { get; set; }
    /// <summary>Tamanho do rótulo em pontos; null = o do estilo do documento.</summary>
    public double? FontSize { get; set; }

    /// <summary>Objeto do CDX de onde o átomo veio (modo de compatibilidade); null = criado no HexaDraw.</summary>
    public uint? CdxId { get; set; }
    /// <summary>
    /// Rótulo como veio do outro editor (texto com marcação), desenhado do jeito que está, sem as regras do HexaDraw
    /// (hidrogênios, ordem, carga). "" = o átomo não mostra rótulo. Vale enquanto elemento e carga forem os de
    /// <see cref="LabelFor"/>: trocando o elemento, o HexaDraw volta a montar o rótulo.
    /// </summary>
    public string? Label { get; set; }
    /// <summary>Caixa do rótulo em relação ao átomo, em comprimentos de ligação (a posição exata do outro editor).</summary>
    public Rect? LabelBox { get; set; }
    /// <summary>Elemento e carga para os quais o rótulo original vale ("N|0").</summary>
    public string? LabelFor { get; set; }

    /// <summary>
    /// Rótulo formatado à mão pelo usuário: vale acima da interpretação enquanto o elemento for o mesmo, mesmo que o átomo
    /// ganhe ligações ou carga.
    /// </summary>
    public bool HasUserLabel => Label is not null && LabelFor == "user|" + Element;

    public void SetUserLabel(string? markup)
    {
        if (markup is null) { if (HasUserLabel) { Label = null; LabelFor = null; LabelBox = null; } return; }
        Label = markup;
        LabelFor = "user|" + Element;
        LabelBox = null;
    }

    /// <summary>O rótulo original ainda vale (elemento e carga não mudaram).</summary>


    public Point Position
    {
        get => new(X, Y);
        set { X = value.X; Y = value.Y; }
    }
}

public sealed class Bond
{
    public Bond(Atom a, Atom b, int order = 1)
    {
        A = a;
        B = b;
        Order = order;
    }

    public Atom A { get; set; }
    public Atom B { get; set; }
    /// <summary>Cor em #RRGGBB; null = cor da página.</summary>
    public string? Color { get; set; }
    /// <summary>Grossura do traço em relação ao estilo do documento (1 = normal); null = normal.</summary>
    public double? Width { get; set; }
    /// <summary>Espessura do negrito e da cunha relativa à do estilo (vinda do CDX); sem valor, acompanha a raiz de <see cref="Width"/>.</summary>
    public double? Bold { get; set; }
    /// <summary>1, 2 ou 3.</summary>
    public int Order { get; set; }
    /// <summary>Cunha e tracejado começam em <see cref="A"/> (o estereocentro).</summary>
    public BondStereo Stereo { get; set; }
    /// <summary>
    /// Linhas tracejadas de duplas e triplas (bits): na dupla, 1 = a linha principal e 2 = a segunda; na tripla, 1 = a
    /// do meio, 2 e 4 = as de fora. 0 = todas cheias.
    /// </summary>
    public int Dashes { get; set; }
    /// <summary>Pedaços brancos que mostram o tracejado desta ligação no CDX de origem (modo de compatibilidade).</summary>
    public List<uint>? CdxCovers { get; set; }
    /// <summary>Dupla fora do anel: a segunda linha vai para o outro lado.</summary>
    public bool FlipSide { get; set; }
    /// <summary>Objeto do CDX de onde a ligação veio (modo de compatibilidade).</summary>
    public uint? CdxId { get; set; }
    /// <summary>Lado da segunda linha da dupla como veio do CDX: 0 = centrada, 1 = à direita, 2 = à esquerda (de A para B); null = o HexaDraw decide.</summary>
    public int? Side { get; set; }

    public Atom Other(Atom atom) => atom == A ? B : A;
    public bool Has(Atom atom) => atom == A || atom == B;
}

/// <summary>
/// Tipo da seta. Reação (→), equilíbrio com meias setas (⇌), equilíbrio com setas cheias (⇄), retrossíntese (⇒),
/// ressonância (↔), meia seta (⇀, movimento de um elétron) e "não ocorre" (→ cortada).
/// </summary>
public enum ArrowKind { Reaction, Equilibrium, Retrosynthesis, Resonance, Half, EquilibriumFull, NoReaction, Dipole, NoReactionHash }

/// <summary>Ponta da seta: cheia (padrão), cheia grande, aberta (só os traços) ou vazada (contorno).</summary>
public enum ArrowHead { Standard, Large, Open, Hollow }

/// <summary>
/// Seta, em coordenadas de comprimento de ligação. <see cref="Bend"/> é o ângulo do arco em graus (0 = reta; 90, 180,
/// 270… = curva; o sinal diz para que lado ela abre), o mesmo número que aparece ao arrastar a alça do meio.
/// </summary>
public sealed class Arrow
{
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public ArrowKind Kind { get; set; }
    public ArrowHead Head { get; set; }
    public double Bend { get; set; }
    /// <summary>
    /// Equilíbrio deslocado: comprimento da seta de ida dividido pelo da volta. 1 = iguais; 2 = a ida tem o dobro (para os
    /// produtos); 0,5 = a volta tem o dobro (para os reagentes). A mais longa ocupa o comprimento todo.
    /// </summary>
    public double Ratio { get; set; } = 1;
    /// <summary>Onde fica a seta menor do equilíbrio deslocado: 0 = no meio, −1 = junto da cauda da ida, 1 = junto da ponta dela.</summary>
    public int Anchor { get; set; }
    public int Group { get; set; }
    public string? Color { get; set; }
    public double? Width { get; set; }
    /// <summary>Objeto do CDX de onde a seta veio (modo de compatibilidade).</summary>
    public uint? CdxId { get; set; }
    /// <summary>
    /// Tamanho da ponta gravado no CDX, em grossuras da linha da seta: comprimento, meia largura e recuo do meio.
    /// Null usa o tamanho do HexaDraw, que acompanha o comprimento da ligação.
    /// </summary>
    public ArrowHeadSize? HeadSize { get; set; }
    /// <summary>Tamanho da ponta do arquivo, enquanto combina com o tipo de ponta escolhido (grande ou não).</summary>
    public ArrowHeadSize? OwnHead => HeadSize is { } h && (Head == ArrowHead.Large) == (h.Length >= 15) ? h : null;

    /// <summary>
    /// Ponta que o HexaDraw desenha e grava: a do arquivo, ou a de costume do formato CDX, medida pela grossura da linha
    /// (comprimento 10, meia largura 2,5 e recuo 8,75 grossuras; a grande, 16, 4 e 14).
    /// </summary>
    public ArrowHeadSize EffectiveHead => OwnHead ?? (Head == ArrowHead.Large ? new ArrowHeadSize(16, 4, 14) : new ArrowHeadSize(10, 2.5, 8.75));

    public bool IsEquilibrium => Kind is ArrowKind.Equilibrium or ArrowKind.EquilibriumFull;

    /// <summary>Deslocamento que vale: só no equilíbrio e até 10 vezes para cada lado.</summary>
    public double Shift => IsEquilibrium && double.IsFinite(Ratio) && Ratio > 0 ? Math.Clamp(Ratio, 0.1, 10) : 1;

    /// <summary>A posição da seta menor como se vê na página: −1 = à esquerda (ou em cima, na vertical), 0 = no centro, 1 = à direita.</summary>
    public int ShortSide
    {
        get => Shift == 1 ? 0 : Math.Sign(Anchor) * (PointsRight ? 1 : -1);
        set => Anchor = Math.Sign(value) * (PointsRight ? 1 : -1);
    }

    private bool PointsRight => Math.Abs(X2 - X1) > 1e-6 ? X2 > X1 : Y2 >= Y1;

    /// <summary>Setas duplas (equilíbrio, retrossíntese) ficam retas: a curva vale para as simples.</summary>
    public bool CanBend => Kind is ArrowKind.Reaction or ArrowKind.Half or ArrowKind.Resonance or ArrowKind.NoReaction or ArrowKind.NoReactionHash or ArrowKind.Dipole;

    public Arrow Clone() => new()
    {
        X1 = X1, Y1 = Y1, X2 = X2, Y2 = Y2, Kind = Kind, Head = Head, Bend = Bend, Ratio = Ratio, Anchor = Anchor, Group = Group, Color = Color, Width = Width, CdxId = CdxId, HeadSize = HeadSize,
    };
}

/// <summary>Ponta de seta medida em grossuras da linha (como no formato CDX): comprimento, meia largura e recuo do meio.</summary>
public readonly record struct ArrowHeadSize(double Length, double Half, double Center);

/// <summary>Fundo colorido de um anel (por exemplo, benzeno em verde-pastel), com a cor em #RRGGBB.</summary>
public sealed class RingFill(IEnumerable<Atom> atoms, string color)
{
    public List<Atom> Atoms { get; } = atoms.ToList();
    public string Color { get; set; } = color;
    /// <summary>Id da área colorida no CDX de origem (modo de compatibilidade).</summary>
    public uint? CdxId { get; set; }
}

public enum ShapeKind { Rectangle, RoundedRectangle, Ellipse, Line, Triangle, Apparatus, Hose, Brackets, Parens, Text, Brace, Curve }

/// <summary>Estilo da sombra de uma forma: suave, sólida, longa, brilho em volta ou interna.</summary>
public enum ShadowStyle { Soft, Hard, Long, Glow, Inner }

/// <summary>Forma geométrica (moldura, destaque, caixa de texto), com ou sem preenchimento e sombra.</summary>
public sealed class Shape
{
    public ShapeKind Kind { get; set; }
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public bool Shadow { get; set; }
    public ShadowStyle ShadowStyle { get; set; }
    public bool Filled { get; set; }
    public int Group { get; set; }
    /// <summary>Cor do contorno; null = cor da página.</summary>
    public string? Color { get; set; }
    /// <summary>Cor do preenchimento; null = cor da página (quando Filled).</summary>
    public string? Fill { get; set; }
    public double? Width { get; set; }
    /// <summary>Traço tracejado (linhas, contornos e curvas).</summary>
    public bool Dashed { get; set; }
    /// <summary>Linha ondulada.</summary>
    public bool Wavy { get; set; }
    /// <summary>Colchetes e parênteses: texto embaixo, à direita (polímero: "n") e em cima, à direita (intermediário: "‡").</summary>
    public string? Below { get; set; }
    public string? Above { get; set; }
    /// <summary>Caixa de texto (Kind = Text): texto com marcação simples (&lt;b&gt;, &lt;i&gt;, &lt;u&gt;, &lt;sub&gt;, &lt;sup&gt;), fonte, tamanho (pt) e alinhamento (0 esquerda, 1 centro, 2 direita).</summary>
    public string? Text { get; set; }
    public string? Font { get; set; }
    public double? FontSize { get; set; }
    public int Align { get; set; }
    /// <summary>Caixa de texto: interpretar fórmulas e cargas (CH3 → CH₃, OH- → OH⁻). Falso: fica como foi digitado. Null = texto de antes desta escolha.</summary>
    public bool? Interpret { get; set; }

    // Vidraria e equipamentos (Kind = Apparatus): a caixa X1..X2 é o retângulo da peça já girada.
    /// <summary>Identificador da peça na biblioteca de vidraria (por exemplo "rbf-1").</summary>
    public string? Part { get; set; }
    /// <summary>Rotação em graus, no sentido horário, em torno do centro da caixa.</summary>
    public double Rotation { get; set; }
    public bool FlipX { get; set; }
    public double Scale { get; set; } = 1;
    /// <summary>Cor do líquido dentro da vidraria; null = vazia.</summary>
    public string? Liquid { get; set; }
    /// <summary>Altura do líquido, de 0 a 1.</summary>
    public double Level { get; set; } = 0.45;
    /// <summary>Cor do sólido (pó ou cristais) dentro da vidraria; null = sem sólido.</summary>
    public string? Solid { get; set; }
    /// <summary>Quantidade de sólido, de 0 a 1 da altura de dentro.</summary>
    public double SolidLevel { get; set; } = 0.3;
    /// <summary>Funil com papel de filtro.</summary>
    public bool Paper { get; set; }
    /// <summary>Líquido caindo pela saída: 0 nada, 1 gotas, 2 filete.</summary>
    public int Flow { get; set; }
    /// <summary>Torneiras abertas (manípulo na direção do tubo); fechadas por padrão.</summary>
    public bool Open { get; set; }
    /// <summary>Torneiras meio abertas (manípulo a 45°).</summary>
    public bool Half { get; set; }
    /// <summary>Peça com várias torneiras (linha de Schlenk): o estado de cada uma, "o" aberta, "h" meio aberta, "c" fechada. Null = todas iguais.</summary>
    public string? Taps { get; set; }
    /// <summary>Lâmpada, LED ou fotorreator: comprimento de onda ou cor, intensidade e rótulo (<see cref="Drawing.LightSpec"/>). Null = a luz de fábrica da peça.</summary>
    public string? Light { get; set; }
    /// <summary>Barra magnética no fundo.</summary>
    public bool Stir { get; set; }

    // Mangueira (Kind = Hose): X1,Y1 e X2,Y2 são as pontas; cada ponta pode estar presa a uma espiga ("id#junta").
    /// <summary>Identificador estável da peça (as mangueiras apontam para ele).</summary>
    public string? Id { get; set; }
    public string? LinkA { get; set; }
    public string? LinkB { get; set; }
    /// <summary>Direção de saída de cada ponta (graus), vinda da espiga; null = livre.</summary>
    public double? DirA { get; set; }
    public double? DirB { get; set; }

    // Caminho escolhido para a mangueira (calculado, não vai para o arquivo): quanto cai, quanto sai da espiga, desvio
    // para o lado e se ficou por trás da vidraria por não haver caminho livre.
    public double RouteSag { get; set; } = 1;
    public double RouteReach { get; set; } = 1;
    public double RouteSide { get; set; }
    public int RouteKind { get; set; }
    public bool RouteBehind { get; set; }
    public int RouteKey { get; set; }

    /// <summary>Objeto do CDX de onde a forma veio (modo de compatibilidade).</summary>
    public uint? CdxId { get; set; }

    public Rect Rect => Kind == ShapeKind.Hose ? Drawing.Hoses.Bounds(this) : new(new Point(X1, Y1), new Point(X2, Y2));
}

/// <summary>
/// Ligação háptica (multicêntrica): um anel ou cadeia π inteiro ligado a um metal, como o η⁵ do Cp no ferroceno ou
/// no [Cp*RhCl2]2. É desenhada do centro dos átomos até o metal e não conta na valência de cada carbono.
/// </summary>
public sealed class HaptoBond
{
    public HaptoBond(IEnumerable<Atom> atoms, Atom metal)
    {
        Atoms = atoms.ToList();
        Metal = metal;
    }

    public List<Atom> Atoms { get; }
    public Atom Metal { get; set; }
    /// <summary>Círculo aromático dentro do anel (Cp, areno), em perspectiva como o anel.</summary>
    public bool Circle { get; set; }
    /// <summary>Anel lido de um arquivo só com ligações simples: aromático como o de círculo (um H por CH), sem desenhar o círculo.</summary>
    public bool Delocalized { get; set; }
    /// <summary>Id do nó de ligação múltipla no CDX de origem (a ligação comum vai do metal até ele).</summary>
    /// <summary>Ligação de posição variável (o substituinte em qualquer átomo do anel): corta as linhas do anel que cruza.</summary>
    public bool Variable { get; set; }
    /// <summary>Nasceu da ligação perpendicular: se o metal virar um R, volta a ser a ligação de posição variável.</summary>
    public bool Crossed { get; set; }
    public uint? CdxId { get; set; }
    public int Hapticity => Atoms.Count;

    public Point Center => new(Atoms.Average(a => a.X), Atoms.Average(a => a.Y));
}

/// <summary>
/// Um desenho: átomos, ligações e setas. Pode ter várias moléculas separadas (fragmentos).
/// </summary>
public sealed class Molecule
{
    public List<Atom> Atoms { get; } = [];
    public List<Bond> Bonds { get; } = [];
    public List<Arrow> Arrows { get; } = [];
    public List<Shape> Shapes { get; } = [];

    /// <summary>
    /// Arquivo CDX de onde o desenho veio (modo de compatibilidade). Na gravação ele é a base: o que não mudou sai igual.
    /// Não vai para o arquivo .hxd; volta a ser preenchido ao abrir o CDX de novo.
    /// </summary>
    public byte[]? CdxSource { get; set; }

    /// <summary>Quanto o desenho foi deslocado na página em relação ao <see cref="CdxSource"/> (objetos do Word são centralizados).</summary>
    public Vector CdxOffset { get; set; }
    public List<HaptoBond> Haptos { get; } = [];

    /// <summary>Anéis com o fundo pintado (painel de formatação), desenhados por baixo das ligações.</summary>
    public List<RingFill> RingFills { get; } = [];
    /// <summary>Anéis aromáticos desenhados com o círculo no meio.</summary>
    public List<RingCircle> RingCircles { get; } = [];

    public bool IsEmpty => Atoms.Count == 0 && Arrows.Count == 0 && Shapes.Count == 0;

    public Atom AddAtom(double x, double y, string element = "C")
    {
        var a = new Atom { X = x, Y = y, Element = element };
        Atoms.Add(a);
        return a;
    }

    public Bond? FindBond(Atom a, Atom b) => Bonds.FirstOrDefault(x => x.Has(a) && x.Has(b));

    public Bond AddBond(Atom a, Atom b, int order = 1)
    {
        if (FindBond(a, b) is { } existing) return existing;
        var bond = new Bond(a, b, order);
        Bonds.Add(bond);
        return bond;
    }

    // Índice átomo → ligações, válido só dentro de Indexed() (desenho, propriedades): sem ele, achar os vizinhos de um
    // átomo percorre todas as ligações, e o desenho de um documento grande fica quadrático.
    private Dictionary<Atom, List<Bond>>? _index;
    private int _indexDepth;

    /// <summary>
    /// Enquanto o objeto devolvido não for descartado, vizinhos, ligações do átomo e grau vêm de um índice montado uma
    /// vez. Só para trechos que leem a molécula sem mudar átomos nem ligações.
    /// </summary>
    public IDisposable Indexed()
    {
        if (_indexDepth++ == 0)
        {
            var ix = new Dictionary<Atom, List<Bond>>(Atoms.Count);
            foreach (var b in Bonds)
            {
                if (!ix.TryGetValue(b.A, out var la)) ix[b.A] = la = new List<Bond>(4);
                la.Add(b);
                if (b.B == b.A) continue;
                if (!ix.TryGetValue(b.B, out var lb)) ix[b.B] = lb = new List<Bond>(4);
                lb.Add(b);
            }
            _index = ix;
        }
        return new IndexScope(this);
    }

    private sealed class IndexScope(Molecule m) : IDisposable
    {
        private bool _done;
        public void Dispose()
        {
            if (_done) return;
            _done = true;
            if (--m._indexDepth == 0) m._index = null;
        }
    }

    public IEnumerable<Bond> BondsOf(Atom a) =>
        _index is { } ix ? (ix.TryGetValue(a, out var l) ? l : []) : Bonds.Where(b => b.Has(a));

    public IEnumerable<Atom> Neighbors(Atom a) =>
        _index is { } ix ? (ix.TryGetValue(a, out var l) ? l.Select(b => b.Other(a)) : []) : Bonds.Where(b => b.Has(a)).Select(b => b.Other(a));

    public int Degree(Atom a) => _index is { } ix ? (ix.TryGetValue(a, out var l) ? l.Count : 0) : Bonds.Count(b => b.Has(a));

    /// <summary>
    /// Vizinhos que aparecem no desenho. O apoio invisível da ligação perpendicular não conta: ele fica em cima da ligação
    /// cruzada e, contado como vizinho, encurtava a linha de dentro da dupla e mudava o lado dela e dos H.
    /// </summary>
    public IEnumerable<Atom> DrawnNeighbors(Atom a) => BondsOf(a).Where(b => b.Stereo != BondStereo.Hidden).Select(b => b.Other(a));

    public int DrawnDegree(Atom a) => BondsOf(a).Count(b => b.Stereo != BondStereo.Hidden);

    public void RemoveAtom(Atom a)
    {
        // Apoios invisíveis de ligações perpendiculares que perdem o anel ou a ponta: saem junto, senão ficariam no
        // desenho (e na fórmula) sem ninguém ver.
        var anchors = a.Element == "*" ? [] : Bonds.Where(b => b.Has(a) && b.Stereo is BondStereo.Variable or BondStereo.Hidden).Select(b => b.Other(a)).Where(x => x.Element == "*").ToList();
        Bonds.RemoveAll(b => b.Has(a));
        Haptos.RemoveAll(h => h.Metal == a || h.Atoms.Contains(a));
        RingFills.RemoveAll(f => f.Atoms.Contains(a));
        RingCircles.RemoveAll(c => c.Atoms.Contains(a));
        Atoms.Remove(a);
        foreach (var x in anchors) RemoveAnchor(x);
    }

    /// <summary>Tira o apoio invisível de uma ligação perpendicular e a ponta dela, se for só um carbono que ficou solto.</summary>
    public void RemoveAnchor(Atom anchor)
    {
        var tips = Bonds.Where(b => b.Has(anchor) && b.Stereo == BondStereo.Variable).Select(b => b.Other(anchor)).ToList();
        Bonds.RemoveAll(b => b.Has(anchor));
        Atoms.Remove(anchor);
        foreach (var t in tips) if (t.Element == "C" && t.Charge == 0 && Degree(t) == 0) Atoms.Remove(t);
    }

    /// <summary>Remove a ligação e os carbonos que ficaram soltos.</summary>
    public void RemoveBond(Bond bond)
    {
        Bonds.Remove(bond);
        // A coordenação perpendicular a uma dupla não existe sem a dupla.
        Haptos.RemoveAll(h => h.Crossed && h.Atoms.Count == 2 && h.Atoms.Contains(bond.A) && h.Atoms.Contains(bond.B));
        if (bond.Stereo == BondStereo.Variable && (bond.A.Element == "*" ? bond.A : bond.B.Element == "*" ? bond.B : null) is { } anchor)
        {
            RemoveAnchor(anchor);
            if (bond.Other(anchor) is { Element: "C", Charge: 0 } tip && Degree(tip) == 0) Atoms.Remove(tip);
            return;
        }
        foreach (var end in new[] { bond.A, bond.B })
            if (end.Element == "C" && end.Charge == 0 && Degree(end) == 0) Atoms.Remove(end);
    }

    /// <summary>Escolha do documento: nada do que for escrito nele é interpretado (fórmulas, cargas, grupos).</summary>
    public bool KeepTextRaw { get; set; }

    /// <summary>Escolha do documento: escrever (R), (S), (E) e (Z) ao lado dos centros e das duplas.</summary>
    public bool ShowStereo { get; set; }

    /// <summary>Escolhas do documento, que ficam fora do histórico de desfazer.</summary>
    public void TakeOptions(Molecule from) { KeepTextRaw = from.KeepTextRaw; ShowStereo = from.ShowStereo; }

    public int BondOrderSum(Atom a) => BondsOf(a).Sum(b => b.Order);

    /// <summary>Chave do rótulo original: elemento, carga e soma das ligações. Mudou algo, o rótulo volta às regras do HexaDraw.</summary>
    public string LabelKey(Atom a) => $"{a.Element}|{a.Charge}|{BondOrderSum(a)}{(a.Isotope > 0 ? "|" + a.Isotope : "")}";

    /// <summary>Rótulo vindo de um arquivo CDX que ainda vale (o átomo não foi alterado desde a leitura).</summary>
    public bool HasVerbatimLabel(Atom a) => a.HasUserLabel || (a.Interpret is null && !a.ShowLabel && a.Label is not null && a.LabelFor == LabelKey(a));

    /// <summary>
    /// Ligação de coordenação: com um metal ou desenhada como dativa. A dativa não gasta valência (aqua, amin,
    /// carbonil). A ligação comum com o metal só ocupa a valência que sobrou no ligante: o Cl terminal ou em ponte (μ-Cl) fica sem H, e o P da PPh3 ou o N da piridina ligados ao metal não
    /// viram "erro de valência". É como os químicos inorgânicos desenham, e a verificação passa a aceitar.
    /// </summary>
    public bool IsCoordination(Bond b) =>
        b.Stereo == BondStereo.Dative || Elements.IsMetal(b.A.Element) || Elements.IsMetal(b.B.Element);

    private (int Covalent, int Coordination) Usage(Atom a)
    {
        int covalent = a.Radicals, coordination = 0;
        foreach (var b in BondsOf(a))
        {
            // Dativa: o par de elétrons é do doador, então não gasta valência de ninguém (H2O→M continua H2O).
            if (b.Stereo == BondStereo.Dative) continue;
            if (IsCoordination(b)) coordination += b.Order;
            else covalent += b.Order;
        }
        return (covalent, coordination);
    }

    /// <summary>Anel (de 5 átomos ou mais) preso ao metal e desenhado só com ligações simples: só pode ser aromático.</summary>
    internal bool IsBareHaptoRing(IReadOnlyCollection<Atom> ring, Atom metal) =>
        ring.Count >= 5 && Elements.IsMetal(metal.Element) && ring.All(a => a.Element == "C" && BondsOf(a).All(b => b.Order == 1))
        && Bonds.Count(b => ring.Contains(b.A) && ring.Contains(b.B)) == ring.Count;

    public bool InHapto(Atom a) => Haptos.Any(h => h.Atoms.Contains(a));

    /// <summary>O átomo "sp3" de um anel háptico ímpar: o primeiro do anel sem dupla com outro átomo do anel.</summary>
    private bool InCircleRing(Atom a) =>
        Haptos.Any(h => (h.Circle || h.Delocalized) && h.Atoms.Contains(a)) && !BondsOf(a).Any(b => b.Order >= 2);

    private bool IsHaptoRadical(Atom a) =>
        Haptos.Any(h => !h.Circle && !h.Delocalized && h.Atoms.Count % 2 == 1 && h.Atoms.Contains(a)
            && h.Atoms.FirstOrDefault(x => !BondsOf(x).Any(b => b.Order >= 2 && h.Atoms.Contains(b.Other(x)))) == a);

    /// <summary>
    /// Hidrogênios implícitos pela valência, levando a carga em conta (N⁺ faz 4 ligações, O⁻ faz 1). Metais não
    /// recebem H automático. Num anel háptico de tamanho ímpar (Cp, Cp*, C7H7, alila) desenhado com duplas
    /// localizadas, o único carbono sem dupla tem a valência que faltava completada pelo metal: o Cp fica C5H5 e o
    /// Cp* fica C5Me5. Arenos (η⁶, anel par) são ligantes neutros e não perdem H.
    /// </summary>
    public int ImplicitHydrogens(Atom a)
    {
        var info = Elements.Get(a.Element);
        if (info is null || info.Valences.Length == 0) return 0;
        var (covalent, coordination) = Usage(a);
        foreach (var baseValence in info.Valences)
        {
            var valence = AdjustForCharge(a.Element, baseValence, a.Charge);
            if (valence < covalent) continue;
            var free = valence - covalent - Math.Min(coordination, valence - covalent);
            if (free > 0 && IsHaptoRadical(a)) free--;
            // Anel com círculo aromático (Cp, areno em perspectiva): cada carbono põe um elétron π no círculo, como
            // se tivesse "meia dupla" de cada lado. Fica um H por CH (C5H5, C6H5R), sem duplas localizadas.
            if (free > 0 && InCircleRing(a)) free--;
            return Math.Max(0, free);
        }
        return 0;
    }

    /// <summary>Átomo com mais ligações do que o elemento permite (mostrado em vermelho na verificação).</summary>
    public bool HasValenceError(Atom a)
    {
        var info = Elements.Get(a.Element);
        if (info is null || info.Valences.Length == 0) return false;
        var top = info.Valences.Max();
        var max = AdjustForCharge(a.Element, top, a.Charge);
        // Ânions hipervalentes (PF6⁻, SbCl6⁻, SiF6²⁻): do terceiro período em diante, cada carga negativa é mais um ligante.
        if (a.Charge < 0 && info.Number >= 14 && top >= 4) max = Math.Max(max, top - a.Charge);
        // O apoio invisível da ligação perpendicular não é uma ligação deste átomo.
        return Usage(a).Covalent - BondsOf(a).Count(b => b.Stereo == BondStereo.Hidden) > max;
    }

    private static int AdjustForCharge(string element, int valence, int charge)
    {
        if (charge == 0) return valence;
        return element switch
        {
            // Grupos 15 e 16: a carga positiva acrescenta uma ligação (amônio, oxônio); a negativa tira uma.
            "N" or "P" or "As" or "O" or "S" or "Se" or "Te" => Math.Max(0, valence + charge),
            // Boro: o ânion faz quatro ligações (borato).
            "B" or "Al" => Math.Max(0, valence - charge),
            // Carbono e silício: carbocátion e carbânion fazem três ligações.
            _ => Math.Max(0, valence - Math.Abs(charge)),
        };
    }

    /// <summary>Fragmentos conectados (cada molécula separada do desenho).</summary>
    public List<List<Atom>> Fragments()
    {
        var seen = new HashSet<Atom>();
        var result = new List<List<Atom>>();
        foreach (var start in Atoms)
        {
            if (!seen.Add(start)) continue;
            var group = new List<Atom> { start };
            var queue = new Queue<Atom>([start]);
            while (queue.Count > 0)
                foreach (var n in LinkedAtoms(queue.Dequeue()))
                    if (seen.Add(n)) { group.Add(n); queue.Enqueue(n); }
            result.Add(group);
        }
        return result;
    }

    /// <summary>Vizinhos por ligação comum ou háptica (o metal e o anel do Cp fazem parte da mesma molécula).</summary>
    public IEnumerable<Atom> LinkedAtoms(Atom a)
    {
        foreach (var n in Neighbors(a)) yield return n;
        foreach (var h in Haptos)
        {
            if (h.Metal == a) foreach (var r in h.Atoms) yield return r;
            else if (h.Atoms.Contains(a)) yield return h.Metal;
        }
    }

    public HashSet<Atom> FragmentOf(Atom atom) =>
        Fragments().FirstOrDefault(f => f.Contains(atom))?.ToHashSet() ?? [atom];

    /// <summary>
    /// Menor anel que passa pela ligação (busca em largura sem usar a própria ligação). Usado para pôr a segunda linha
    /// da ligação dupla do lado de dentro do anel.
    /// </summary>
    public List<Atom>? SmallestRing(Bond bond, int maxSize = 8, IReadOnlySet<Atom>? avoid = null)
    {
        var parent = new Dictionary<Atom, Atom?> { [bond.A] = null };
        var depth = new Dictionary<Atom, int> { [bond.A] = 0 };
        var queue = new Queue<Atom>([bond.A]);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (depth[current] >= maxSize - 1) continue;
            foreach (var b in BondsOf(current))
            {
                if (b == bond) continue;
                var next = b.Other(current);
                if (parent.ContainsKey(next) || avoid?.Contains(next) == true) continue;
                parent[next] = current;
                depth[next] = depth[current] + 1;
                if (next == bond.B)
                {
                    var path = new List<Atom>();
                    for (Atom? p = next; p is not null; p = parent[p]) path.Add(p);
                    return path.Count <= maxSize ? path : null;
                }
                queue.Enqueue(next);
            }
        }
        return null;
    }

    public Molecule Clone() => Clone(out _);

    public Molecule Clone(out Dictionary<Atom, Atom> map)
    {
        var copy = new Molecule();
        map = new Dictionary<Atom, Atom>();
        foreach (var a in Atoms)
        {
            var c = CopyAtom(a);
            map[a] = c;
            copy.Atoms.Add(c);
        }
        foreach (var b in Bonds)
            copy.Bonds.Add(new Bond(map[b.A], map[b.B], b.Order) { Stereo = b.Stereo, Color = b.Color, Width = b.Width, Bold = b.Bold, Dashes = b.Dashes, FlipSide = b.FlipSide, CdxId = b.CdxId, Side = b.Side, CdxCovers = b.CdxCovers?.ToList() });
        foreach (var r in Arrows)
            copy.Arrows.Add(r.Clone());
        foreach (var s in Shapes) copy.Shapes.Add(CopyShape(s));
        var m = map;
        foreach (var h in Haptos) copy.Haptos.Add(new HaptoBond(h.Atoms.Select(x => m[x]), m[h.Metal]) { Circle = h.Circle, Delocalized = h.Delocalized, CdxId = h.CdxId, Crossed = h.Crossed, Variable = h.Variable });
        foreach (var f in RingFills) copy.RingFills.Add(new RingFill(f.Atoms.Select(x => m[x]), f.Color) { CdxId = f.CdxId });
        foreach (var c in RingCircles) copy.RingCircles.Add(new RingCircle(c.Atoms.Select(x => m[x])) { Size = c.Size, CdxId = c.CdxId });
        copy.CdxSource = CdxSource;
        copy.CdxOffset = CdxOffset;
        copy.TakeOptions(this);
        return copy;
    }

    internal static Shape CopyShape(Shape s) =>
        new()
        {
            Kind = s.Kind, X1 = s.X1, Y1 = s.Y1, X2 = s.X2, Y2 = s.Y2, Shadow = s.Shadow, ShadowStyle = s.ShadowStyle, Filled = s.Filled, Group = s.Group, Color = s.Color, Fill = s.Fill, Width = s.Width, Dashed = s.Dashed, Wavy = s.Wavy, Below = s.Below, Above = s.Above, Text = s.Text, Font = s.Font, FontSize = s.FontSize, Align = s.Align, Interpret = s.Interpret,
            Part = s.Part, Rotation = s.Rotation, FlipX = s.FlipX, Scale = s.Scale, Liquid = s.Liquid, Level = s.Level, Solid = s.Solid, SolidLevel = s.SolidLevel, Paper = s.Paper, Flow = s.Flow, Open = s.Open, Half = s.Half, Taps = s.Taps, Light = s.Light, Stir = s.Stir,
            Id = s.Id, LinkA = s.LinkA, LinkB = s.LinkB, DirA = s.DirA, DirB = s.DirB, CdxId = s.CdxId,
        };

    private static Atom CopyAtom(Atom a) =>
        new() { Element = a.Element, Isotope = a.Isotope, ShowLabel = a.ShowLabel, Interpret = a.Interpret, X = a.X, Y = a.Y, Charge = a.Charge, Radicals = a.Radicals, LonePairs = a.LonePairs, CircledCharge = a.CircledCharge, Highlight = a.Highlight, Group = a.Group, Color = a.Color, Font = a.Font, FontSize = a.FontSize,
            CdxId = a.CdxId, Label = a.Label, LabelBox = a.LabelBox, LabelFor = a.LabelFor };

    /// <summary>Cópia só dos átomos escolhidos e das ligações entre eles.</summary>
    public Molecule Subset(IReadOnlySet<Atom> atoms, IEnumerable<Arrow>? arrows = null, IEnumerable<Shape>? shapes = null)
    {
        var copy = new Molecule();
        var map = new Dictionary<Atom, Atom>();
        foreach (var a in Atoms.Where(atoms.Contains))
        {
            var c = CopyAtom(a);
            map[a] = c;
            copy.Atoms.Add(c);
        }
        foreach (var b in Bonds.Where(b => atoms.Contains(b.A) && atoms.Contains(b.B)))
            copy.Bonds.Add(new Bond(map[b.A], map[b.B], b.Order) { Stereo = b.Stereo, Color = b.Color, Width = b.Width, Bold = b.Bold, Dashes = b.Dashes, FlipSide = b.FlipSide, CdxId = b.CdxId, Side = b.Side, CdxCovers = b.CdxCovers?.ToList() });
        foreach (var r in arrows ?? [])
            copy.Arrows.Add(r.Clone());
        foreach (var s in shapes ?? []) copy.Shapes.Add(CopyShape(s));
        foreach (var h in Haptos.Where(h => atoms.Contains(h.Metal) && h.Atoms.All(atoms.Contains)))
            copy.Haptos.Add(new HaptoBond(h.Atoms.Select(x => map[x]), map[h.Metal]) { Circle = h.Circle, Delocalized = h.Delocalized, CdxId = h.CdxId, Crossed = h.Crossed, Variable = h.Variable });
        foreach (var f in RingFills.Where(f => f.Atoms.All(atoms.Contains)))
            copy.RingFills.Add(new RingFill(f.Atoms.Select(x => map[x]), f.Color) { CdxId = f.CdxId });
        foreach (var c in RingCircles.Where(c => c.Atoms.All(atoms.Contains)))
            copy.RingCircles.Add(new RingCircle(c.Atoms.Select(x => map[x])) { Size = c.Size, CdxId = c.CdxId });
        // Copiar parte de um esquema vindo de um CDX: o original é a base, e só o que foi copiado fica.
        copy.CdxSource = CdxSource;
        copy.CdxOffset = CdxOffset;
        copy.TakeOptions(this);
        return copy;
    }

    /// <summary>Junta outro desenho a este (colar, importar).</summary>
    public void Merge(Molecule other)
    {
        var next = NextGroup();
        var remap = new Dictionary<int, int>();
        int Map(int g) => g == 0 ? 0 : remap.TryGetValue(g, out var n) ? n : remap[g] = next++;
        foreach (var a in other.Atoms) a.Group = Map(a.Group);
        foreach (var r in other.Arrows) r.Group = Map(r.Group);
        foreach (var s in other.Shapes) s.Group = Map(s.Group);
        Atoms.AddRange(other.Atoms);
        Bonds.AddRange(other.Bonds);
        Arrows.AddRange(other.Arrows);
        Shapes.AddRange(other.Shapes);
        Haptos.AddRange(other.Haptos);
        RingFills.AddRange(other.RingFills);
        RingCircles.AddRange(other.RingCircles);
    }

    public int NextGroup() => Atoms.Select(a => a.Group).Concat(Arrows.Select(r => r.Group)).Concat(Shapes.Select(s => s.Group)).DefaultIfEmpty(0).Max() + 1;

    public Rect Bounds()
    {
        if (IsEmpty) return Rect.Empty;
        var xs = Atoms.Select(a => a.X).Concat(Arrows.SelectMany(r => ArrowPath.Points(r).Select(p => p.X))).Concat(Shapes.SelectMany(s => new[] { s.Rect.Left, s.Rect.Right })).ToList();
        var ys = Atoms.Select(a => a.Y).Concat(Arrows.SelectMany(r => ArrowPath.Points(r).Select(p => p.Y))).Concat(Shapes.SelectMany(s => new[] { s.Rect.Top, s.Rect.Bottom })).ToList();
        return new Rect(new Point(xs.Min(), ys.Min()), new Point(xs.Max(), ys.Max()));
    }

    public void Translate(double dx, double dy)
    {
        foreach (var a in Atoms) { a.X += dx; a.Y += dy; }
        foreach (var r in Arrows) { r.X1 += dx; r.Y1 += dy; r.X2 += dx; r.Y2 += dy; }
        foreach (var s in Shapes) { s.X1 += dx; s.Y1 += dy; s.X2 += dx; s.Y2 += dy; }
    }

    /// <summary>Normaliza o comprimento médio das ligações para 1,0 (desenhos vindos de MOL e do PubChem).</summary>
    public void NormalizeBondLength()
    {
        if (Bonds.Count == 0) return;
        var lengths = Bonds.Select(b => (b.A.Position - b.B.Position).Length).Where(l => l > 1e-6).OrderBy(l => l).ToList();
        if (lengths.Count == 0) return;
        var median = lengths[lengths.Count / 2];
        var factor = 1.0 / median;
        foreach (var a in Atoms) { a.X *= factor; a.Y *= factor; }
    }
}
