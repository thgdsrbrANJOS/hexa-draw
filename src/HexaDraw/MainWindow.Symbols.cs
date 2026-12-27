using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.IO;
using System.Windows;

namespace HexaDraw;

/// <summary>
/// Desenhos com símbolos que o CDX não guarda (sol, LEDs, ⇌, ₂…): não são salvos nesse formato, para o outro editor não
/// abrir um texto trocado sem ninguém perceber. O aviso oferece o formato do HexaDraw.
/// </summary>
public partial class MainWindow
{
    /// <summary>O caminho em que dá para salvar: o mesmo, o do HexaDraw (se a pessoa aceitar) ou null (cancelou).</summary>
    internal string? PathForSymbols(string path, DrawingDocument document)
    {
        var lost = LostIn(path, document.Molecule);
        if (lost.Count == 0) return path;
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        var answer = Dialog.Show(this, L.T($"Este desenho não pode ser salvo em {ext}", $"This drawing cannot be saved as {ext}"),
            L.T($"O formato {ext} não tem estes símbolos: {CdxSymbols.List(lost)}\n\nEm outros editores eles apareceriam trocados ou sumiriam. No formato do HexaDraw (.hxd) o desenho fica inteiro. Para usar {ext}, tire ou troque esses símbolos.",
                $"The {ext} format does not have these symbols: {CdxSymbols.List(lost)}\n\nOther editors would show them wrong or not at all. In HexaDraw's own format (.hxd) the drawing stays complete. To use {ext}, remove or replace these symbols."),
            DialogKind.Warning, [L.T("Salvar em .hxd", "Save as .hxd"), L.T("Cancelar", "Cancel")], 0, 1);
        if (answer != 0) return null;
        var own = Path.ChangeExtension(path, DocumentFile.Extension);
        if (File.Exists(own) && !ConfirmReplace(own)) return null;
        return OpenElsewhere(own, document, null) ? null : own;
    }

    private static List<string> LostIn(string path, Molecule mol) =>
        DocumentFormats.IsCdxml(path) ? CdxSymbols.Of(mol, cdxml: true) : DocumentFormats.IsCdx(path) ? CdxSymbols.Of(mol) : [];

    /// <summary>Exportar ou gravar vários arquivos: só avisa. Verdadeiro: há símbolos que o formato perderia.</summary>
    private bool WarnSymbols(string path, params IEnumerable<Molecule> drawings)
    {
        var lost = drawings.SelectMany(m => LostIn(path, m)).Distinct().ToList();
        if (lost.Count == 0) return false;
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        Dialog.Warn(this, L.T($"Há símbolos que o {ext} não tem", $"Some symbols do not exist in {ext}"),
            L.T($"O formato {ext} não tem estes símbolos: {CdxSymbols.List(lost)}\n\nSalve no formato do HexaDraw (.hxd), que guarda tudo, exporte como imagem, PDF ou SVG, ou troque esses símbolos.",
                $"The {ext} format does not have these symbols: {CdxSymbols.List(lost)}\n\nSave in HexaDraw's own format (.hxd), which keeps everything, export as an image, PDF or SVG, or replace these symbols."));
        return true;
    }

    /// <summary>Texto copiado do painel de símbolos e colado na página: vira uma caixa de texto (e não uma busca no PubChem).</summary>
    private bool PasteSymbol(string text)
    {
        if (Workspace.Active is null || !SymbolPicker.All.Contains(text)) return false;
        var mol = new Molecule();
        var shape = new Shape { Kind = ShapeKind.Text, Text = RichText.Write([[new TextPiece(text)]]), Interpret = false };
        var size = RichText.Measure(MoleculeRenderer.TextStyleOf(shape, _document.Style), shape.Text);
        (shape.X2, shape.Y2) = (size.Width / _document.Style.BondLength, size.Height / _document.Style.BondLength);
        mol.Shapes.Add(shape);
        Canvas.CommitEditors();
        Canvas.Insert(mol);
        StatusText.Text = L.T("Símbolo colado como texto: arraste para pôr no lugar.", "Symbol pasted as text: drag it into place.");
        return true;
    }
}
