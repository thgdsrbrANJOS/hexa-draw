using System.IO;

namespace HexaDraw.Chemistry;

/// <summary>
/// Um objeto do formato CDX guardado sem perder nada: as propriedades na ordem original, os filhos e os bytes
/// originais. Ao regravar, o que não foi mexido sai byte a byte igual ao que veio; só os objetos alterados são
/// reescritos. É a base do modo de compatibilidade: o desenho que veio de outro editor volta para ele inteiro.
/// </summary>
public sealed class CdxObject
{
    public ushort Tag;
    public uint Id;
    public readonly List<(ushort Tag, byte[] Value)> Props = [];
    public readonly List<CdxObject> Children = [];
    public CdxObject? Parent;
    /// <summary>Bytes originais do objeto inteiro (cabeçalho, propriedades, filhos e o fim); null para objetos novos.</summary>
    public byte[]? Raw;
    /// <summary>Mexido nesta sessão: é reescrito (os filhos intactos continuam copiados como vieram).</summary>
    public bool Dirty;
    /// <summary>Só na raiz: os bytes depois do último objeto (o fim do arquivo), copiados como vieram.</summary>
    public byte[]? Trailing;

    /// <summary>Na raiz: o arquivo acabou antes de fechar os objetos.</summary>
    public bool Truncated { get; set; }

    public byte[]? Get(ushort tag)
    {
        foreach (var (t, v) in Props) if (t == tag) return v;
        return null;
    }

    public bool Has(ushort tag) => Get(tag) is not null;
    public int Int16(ushort tag, int fallback) => Get(tag) is { Length: >= 2 } v ? BitConverter.ToInt16(v, 0) : fallback;
    public int UInt16(ushort tag, int fallback) => Get(tag) is { Length: >= 2 } v ? BitConverter.ToUInt16(v, 0) : fallback;
    public int Byte(ushort tag, int fallback) => Get(tag) is { Length: >= 1 } v ? v[0] : fallback;
    public uint? UInt32(ushort tag) => Get(tag) is { Length: >= 4 } v ? BitConverter.ToUInt32(v, 0) : null;

    /// <summary>Troca (ou acrescenta no fim) uma propriedade e marca o objeto como mexido.</summary>
    public void Set(ushort tag, byte[] value)
    {
        for (var i = 0; i < Props.Count; i++)
            if (Props[i].Tag == tag)
            {
                if (Props[i].Value.AsSpan().SequenceEqual(value)) return;
                Props[i] = (tag, value);
                Touch();
                return;
            }
        Props.Add((tag, value));
        Touch();
    }

    public void Remove(ushort tag)
    {
        if (Props.RemoveAll(p => p.Tag == tag) > 0) Touch();
    }

    /// <summary>Marca este objeto e os que o contêm: todos precisam ser reescritos (os irmãos intactos não).</summary>
    public void Touch()
    {
        for (var o = this; o is not null; o = o.Parent) o.Dirty = true;
    }

    public void Add(CdxObject child)
    {
        child.Parent = this;
        Children.Add(child);
        Touch();
    }

    /// <summary>Põe o filho num lugar certo da ordem de desenho (o que vem antes fica atrás no outro editor).</summary>
    public void Insert(int index, CdxObject child)
    {
        child.Parent = this;
        Children.Insert(Math.Clamp(index, 0, Children.Count), child);
        Touch();
    }

    public bool RemoveChild(CdxObject child)
    {
        if (!Children.Remove(child)) return false;
        Touch();
        return true;
    }

    public IEnumerable<CdxObject> Descendants() => Children.SelectMany(c => c.Descendants().Prepend(c));

    public CdxObject? Ancestor(ushort tag)
    {
        for (var p = Parent; p is not null; p = p.Parent) if (p.Tag == tag) return p;
        return null;
    }
}

public static class CdxTree
{
    /// <summary>Lê o arquivo inteiro numa árvore (a raiz tem Tag 0 e guarda o cabeçalho em Raw).</summary>
    public static CdxObject Parse(byte[] data)
    {
        var header = CdxFile.HeaderSize(data);
        var root = new CdxObject { Tag = 0, Raw = data[..Math.Min(header, data.Length)] };
        var current = root;
        var starts = new Stack<int>();
        var pos = header;
        root.Truncated = true;   // até chegar ao fim com tudo fechado
        while (pos + 2 <= data.Length)
        {
            var start = pos;
            var tag = BitConverter.ToUInt16(data, pos);
            pos += 2;
            if (tag == 0)
            {
                if (current == root) { root.Trailing = data[start..]; root.Truncated = false; break; }
                current.Raw = data[starts.Pop()..pos];
                current = current.Parent!;
                if (current == root) root.Trailing = data[pos..];
                continue;
            }
            if ((tag & 0x8000) != 0)
            {
                if (pos + 4 > data.Length) break;
                var o = new CdxObject { Tag = tag, Id = BitConverter.ToUInt32(data, pos), Parent = current };
                pos += 4;
                current.Children.Add(o);
                starts.Push(start);
                if (starts.Count > CdxFile.MaxDepth) throw new FormatException("CDX");
                current = o;
                continue;
            }
            if (pos + 2 > data.Length) break;
            int len = BitConverter.ToUInt16(data, pos);
            pos += 2;
            if (len == 0xFFFF && pos + 4 <= data.Length) { len = BitConverter.ToInt32(data, pos); pos += 4; }
            if (len < 0 || pos + len > data.Length) break;
            current.Props.Add((tag, data[pos..(pos + len)]));
            pos += len;
        }
        if (current == root && pos >= data.Length) root.Truncated = false;   // sem o zero final, mas inteiro
        // Arquivo truncado: o que ficou aberto é reescrito (sem bytes originais completos).
        while (current != root) { current.Raw = null; current.Dirty = true; current = current.Parent!; }
        return root;
    }

    public static byte[] Write(CdxObject root)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(root.Raw is { Length: 22 or 28 } h ? h : [.. "VjCD0100"u8, 0x04, 0x03, 0x02, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        foreach (var c in root.Children) WriteObject(w, c);
        if (root.Trailing is { Length: >= 2 } t) w.Write(t);
        else w.Write((ushort)0);
        return ms.ToArray();
    }

    private static void WriteObject(BinaryWriter w, CdxObject o)
    {
        if (!o.Dirty && o.Raw is not null) { w.Write(o.Raw); return; }
        w.Write(o.Tag);
        w.Write(o.Id);
        foreach (var (tag, value) in o.Props)
        {
            w.Write(tag);
            if (value.Length < 0xFFFF) w.Write((ushort)value.Length);
            else { w.Write((ushort)0xFFFF); w.Write(value.Length); }
            w.Write(value);
        }
        foreach (var c in o.Children) WriteObject(w, c);
        w.Write((ushort)0);
    }

    public static uint MaxId(CdxObject root) => root.Descendants().Select(o => o.Id).DefaultIfEmpty(0u).Max();
}
