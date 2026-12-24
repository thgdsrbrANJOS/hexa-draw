using HexaDraw.Drawing;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw.Views;

/// <summary>
/// Área de trabalho cinza onde ficam as janelas de documento. Cuida de empilhar (a ativa fica por
/// cima), maximizar (ocupa a área toda), minimizar (vira uma barrinha embaixo, à esquerda) e posicionar as novas em
/// cascata.
/// </summary>
public sealed class DocumentWorkspace : Canvas
{
    private const double Cascade = 28;
    private const double MinimizedWidth = 240;
    private readonly List<DocumentWindow> _windows = [];
    private int _z;
    private int _nextNumber = 1;

    public DocumentWorkspace()
    {
        ClipToBounds = true;
        SetResourceReference(BackgroundProperty, "B.Workspace");
        SizeChanged += (_, _) => Relayout();
    }

    public IReadOnlyList<DocumentWindow> Windows => _windows;
    public DocumentWindow? Active { get; private set; }

    /// <summary>Muda a janela ativa (a que recebe as ferramentas, o zoom e o painel de propriedades).</summary>
    public event Action<DocumentWindow?>? ActiveChanged;

    /// <summary>Uma janela entrou ou saiu (as abas de documento se refazem).</summary>
    public event Action? WindowsChanged;

    /// <summary>A janela pediu para fechar; quem decide (e pergunta se quer salvar) é a janela principal.</summary>
    public event Action<DocumentWindow>? CloseRequested;

    public DocumentWindow Add(DrawingDocument document, double zoom)
    {
        if (document.FilePath is null) document.Number = _nextNumber++;
        var w = new DocumentWindow(document);
        w.Canvas.Zoom = zoom;
        w.ActivateRequested += Activate;
        w.CloseRequested += x => CloseRequested?.Invoke(x);
        w.MinimizeRequested += ToggleMinimize;
        w.MaximizeRequested += ToggleMaximize;
        w.DragMoved += OnDragMoved;
        w.Resized += OnResized;
        _windows.Add(w);
        Children.Add(w);

        // Nova janela: maximizada se a ativa estiver, senão em cascata a partir do canto.
        var free = _windows.Count(x => !x.IsMinimized) - 1;
        var width = Math.Max(420, ActualWidth - 2 * Cascade - free * Cascade);
        var height = Math.Max(300, ActualHeight - 2 * Cascade - free * Cascade);
        if (ActualWidth <= 0) { width = 1000; height = 640; }
        w.RestoreBounds = new Rect(Cascade * (1 + free % 6) - 12, Cascade * (1 + free % 6) - 12, width, height);
        Place(w, w.RestoreBounds);
        if (Active is { IsMaximized: true } || _windows.Count == 1) Maximize(w);
        Activate(w);
        WindowsChanged?.Invoke();
        return w;
    }

    public void Remove(DocumentWindow w)
    {
        _windows.Remove(w);
        Children.Remove(w);
        if (Active == w)
        {
            Active = null;
            var next = _windows.Where(x => !x.IsMinimized).OrderByDescending(GetZIndex).FirstOrDefault()
                       ?? _windows.OrderByDescending(GetZIndex).FirstOrDefault();
            if (next is not null) Activate(next);
            else ActiveChanged?.Invoke(null);
        }
        Relayout();
        WindowsChanged?.Invoke();
    }

    public void Activate(DocumentWindow w)
    {
        SetZIndex(w, ++_z);
        if (Active == w) return;
        Active?.Canvas.CommitEditors();
        Active?.SetActive(false);
        Active = w;
        w.SetActive(true);
        ActiveChanged?.Invoke(w);
    }

    public void ToggleMaximize(DocumentWindow w)
    {
        if (w.IsMaximized) Restore(w);
        else if (w.IsMinimized) { Restore(w); }
        else Maximize(w);
        Activate(w);
    }

    public void ToggleMinimize(DocumentWindow w)
    {
        if (w.IsMinimized) { Restore(w); Activate(w); return; }
        if (!w.IsMaximized) w.RestoreBounds = Bounds(w);
        w.SetMaximized(false);
        w.SetMinimized(true);
        Relayout();
        // A ativa passa para a próxima janela aberta.
        var next = _windows.Where(x => x != w && !x.IsMinimized).OrderByDescending(GetZIndex).FirstOrDefault();
        if (next is not null) Activate(next);
    }

    /// <summary>Organiza as janelas abertas em cascata.</summary>
    public void CascadeAll()
    {
        var i = 0;
        foreach (var w in _windows.OrderBy(GetZIndex))
        {
            if (w.IsMinimized) continue;
            w.SetMaximized(false);
            var width = Math.Max(420, ActualWidth * 0.7);
            var height = Math.Max(300, ActualHeight * 0.75);
            w.RestoreBounds = new Rect(16 + i * Cascade, 16 + i * Cascade, width, height);
            Place(w, w.RestoreBounds);
            i++;
        }
        Relayout();
    }

    private void Maximize(DocumentWindow w)
    {
        if (!w.IsMaximized && !w.IsMinimized) w.RestoreBounds = Bounds(w);
        w.SetMinimized(false);
        w.SetMaximized(true);
        Relayout();
    }

    private void Restore(DocumentWindow w)
    {
        w.SetMinimized(false);
        w.SetMaximized(false);
        Place(w, Fit(w.RestoreBounds));
        Relayout();
    }

    private void Relayout()
    {
        var minimized = 0;
        var bottomReserve = _windows.Any(x => x.IsMinimized) ? DocumentWindow.TitleHeight + 10 : 0;
        foreach (var w in _windows)
        {
            if (w.IsMinimized)
            {
                Place(w, new Rect(8 + minimized * (MinimizedWidth + 6), ActualHeight - DocumentWindow.TitleHeight - 6, MinimizedWidth, DocumentWindow.TitleHeight + 2));
                minimized++;
            }
            else if (w.IsMaximized)
                Place(w, new Rect(0, 0, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight - bottomReserve)));
            else
                Place(w, Fit(Bounds(w)));
        }
    }

    /// <summary>Mantém a barra de título dentro da área, para a janela nunca se perder fora da tela.</summary>
    private Rect Fit(Rect r)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return r;
        var width = Math.Min(r.Width, Math.Max(260, ActualWidth));
        var height = Math.Min(r.Height, Math.Max(160, ActualHeight));
        var x = Math.Clamp(r.X, -width + 120, Math.Max(0, ActualWidth - 120));
        var y = Math.Clamp(r.Y, 0, Math.Max(0, ActualHeight - DocumentWindow.TitleHeight));
        return new Rect(x, y, width, height);
    }

    private static Rect Bounds(DocumentWindow w) =>
        new(GetLeft(w) is var x && double.IsNaN(x) ? 0 : x, GetTop(w) is var y && double.IsNaN(y) ? 0 : y,
            double.IsNaN(w.Width) ? w.ActualWidth : w.Width, double.IsNaN(w.Height) ? w.ActualHeight : w.Height);

    private static void Place(DocumentWindow w, Rect r)
    {
        SetLeft(w, r.X);
        SetTop(w, r.Y);
        w.Width = Math.Max(w.MinWidth, r.Width);
        w.Height = Math.Max(w.MinHeight, r.Height);
    }

    private void OnDragMoved(DocumentWindow w, Vector delta)
    {
        if (w.IsMaximized || w.IsMinimized) return;
        Place(w, Fit(Bounds(w) with { X = GetLeft(w) + delta.X, Y = GetTop(w) + delta.Y }));
    }

    /// <summary>Arrasta uma borda ou um canto: dx e dy dizem qual (−1 esquerda ou cima, 1 direita ou baixo, 0 não mexe). A borda oposta fica parada.</summary>
    internal void OnResized(DocumentWindow w, Vector delta, int dx, int dy)
    {
        if (w.IsMaximized || w.IsMinimized) return;
        var b = Bounds(w);
        var width = Math.Max(w.MinWidth, b.Width + delta.X * dx);
        var height = Math.Max(w.MinHeight, b.Height + delta.Y * dy);
        // A barra de título não passa do alto da área de trabalho.
        if (dy < 0) height = Math.Max(w.MinHeight, Math.Min(height, Math.Max(b.Height, b.Bottom)));
        Place(w, new Rect(dx < 0 ? b.Right - width : b.X, dy < 0 ? b.Bottom - height : b.Y, width, height));
    }
}
