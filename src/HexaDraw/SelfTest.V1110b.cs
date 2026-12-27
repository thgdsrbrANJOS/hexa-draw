using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Threading;
using System.Windows;

namespace HexaDraw;

/// <summary>
/// Testes do segundo lote da 1.11.0: CDXML (o CDX em XML), registro dos arquivos .hxd no Windows, a coluna de
/// formatação que lembra como foi deixada, a conferência do que o programa precisa do computador e o desinstalador.
/// </summary>
public static partial class SelfTest
{
    /// <summary>Escrever e ler CDXML: átomos, cargas, isótopos, ordens de ligação, cunhas e legendas.</summary>
    private static (bool Ok, string Note) CdxmlTest(string folder)
    {
        var note = "";
        var r = Checked(check =>
        {
            var mol = Aspirin();
            var wedge = mol.Bonds.First(b => b.Order == 1);
            wedge.Stereo = BondStereo.Wedge;
            mol.Atoms[0].Charge = -1;
            mol.Atoms[1].Isotope = 13;
            mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 1, Y1 = 1, X2 = 3, Y2 = 1.5, Text = "Esquema 1" });

            var xml = CdxmlFile.Write(mol, DrawingStyle.Acs1996);
            check(xml.StartsWith("<?xml", StringComparison.Ordinal) && xml.Contains("<CDXML", StringComparison.Ordinal), "o CDXML não saiu como XML");
            check(CdxmlFile.LooksLikeCdxml(xml), "o CDXML escrito não é reconhecido na leitura");
            check(System.Xml.Linq.XDocument.Parse(xml).Descendants("n").Count() == mol.Atoms.Count, "o número de átomos no XML não bate");

            var back = CdxmlFile.Read(xml);
            check(back.Atoms.Count == mol.Atoms.Count, $"voltaram {back.Atoms.Count} átomos de {mol.Atoms.Count}");
            check(back.Bonds.Count == mol.Bonds.Count, $"voltaram {back.Bonds.Count} ligações de {mol.Bonds.Count}");
            check(back.Bonds.Count(b => b.Order == 2) == mol.Bonds.Count(b => b.Order == 2), "as duplas não voltaram");
            check(back.Bonds.Any(b => b.Stereo == BondStereo.Wedge), "a cunha não voltou");
            check(back.Atoms.Any(a => a.Charge == -1), "a carga não voltou");
            check(back.Atoms.Any(a => a.Isotope == 13), "o isótopo não voltou");
            check(back.Shapes.Any(s => s.Kind == ShapeKind.Text && s.Text == "Esquema 1"), "a legenda não voltou");
            // As posições voltam onde estavam (o CDXML grava em pontos, o HexaDraw em comprimentos de ligação).
            var dx = Math.Abs(back.Atoms[0].X - mol.Atoms[0].X) + Math.Abs(back.Atoms[0].Y - mol.Atoms[0].Y);
            check(dx < 0.02, $"o primeiro átomo voltou {dx:0.###} fora do lugar");

            // Pelo caminho normal de gravar e abrir um arquivo.
            var path = Path.Combine(folder, "desenho.cdxml");
            DocumentFormats.Write(path, mol, DrawingStyle.Acs1996);
            check(File.Exists(path) && DocumentFormats.IsCdxml(path), "o arquivo .cdxml não foi gravado");
            check(CdxmlFile.Read(File.ReadAllText(path)).Atoms.Count == mol.Atoms.Count, "o arquivo gravado não reabriu igual");
            check(Services.PageExport.Formats.Any(f => f.Ext == ".cdxml"), "o CDXML não está na lista de exportação");
            note = $"{mol.Atoms.Count} átomos, {mol.Bonds.Count} ligações, cunha, carga, isótopo e legenda";
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>Os arquivos .hxd abrem com um duplo clique: registro em HKCU, ícone próprio e "Abrir com".</summary>
    private static (bool Ok, string Note) FileTypeTest()
    {
        var note = "";
        var r = Checked(check =>
        {
            check(Services.FileTypes.Register(), "não deu para registrar a extensão .hxd");
            check(Services.FileTypes.Registered, "depois de registrar, a extensão .hxd continua sem o HexaDraw");
            using (var ext = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\.hxd"))
                check(ext?.GetValue(null) as string == Services.FileTypes.ProgId, "a extensão não aponta para o programa");
            using (var icon = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\Classes\{Services.FileTypes.ProgId}\DefaultIcon"))
                check(icon?.GetValue(null) is string s && s.Length > 0, "a extensão ficou sem ícone");
            using (var open = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Applications\HexaDraw.exe\shell\open\command"))
                check(open?.GetValue(null) is string s && s.Contains("%1", StringComparison.Ordinal), "o HexaDraw não entrou em \"Abrir com\"");
            // O ícone do documento vai junto do programa (o Windows lê o .ico do disco).
            var ico = Path.Combine(AppContext.BaseDirectory, "documento.ico");
            check(File.Exists(ico) && new FileInfo(ico).Length > 2000, "o ícone documento.ico não está na pasta do programa");
            note = "extensão, ícone e \"Abrir com\" registrados";
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>A coluna de formatação lembra como foi deixada, e o que o programa precisa do computador é conferido.</summary>
    private static (bool Ok, string Note) PanelMemoryAndDepsTest(MainWindow main)
    {
        var note = "";
        var r = Checked(check =>
        {
            var before = Settings.Current.RightPanelOpen;
            main.ShowRightPanel(true);
            main.ToggleRightPanelForTest();
            check(!main.RightPanelOpenForTest, "o botão não recolheu a coluna");
            check(!Settings.Current.RightPanelOpen, "a coluna recolhida não ficou guardada nas configurações");
            main.ToggleRightPanelForTest();
            check(main.RightPanelOpenForTest && Settings.Current.RightPanelOpen, "a coluna aberta não ficou guardada");
            Settings.Current.RightPanelOpen = before;

            // Dependências: nesta máquina o WebView2 existe; o importante é a conferência responder e os textos saírem.
            var ok = Dependencies.WebViewOk;
            check(ok == Dependencies.Recheck(), "a conferência deu respostas diferentes em duas chamadas seguidas");
            check(!ok || Dependencies.WebViewVersion is { Length: > 0 }, "o WebView2 foi encontrado mas sem versão");
            check(Dependencies.MissingName.Length > 0 && Dependencies.MissingWhy.Length > 10, "falta o texto do aviso de dependência");
            main.CheckDependencies();
            check(main.DepBanner.Visibility == (ok ? Visibility.Collapsed : Visibility.Visible), "a faixa do aviso não combina com o que foi encontrado");
            main.RefreshDepSetting();
            check(main.DepStateText.Text.Length > 0, "a linha das Configurações ficou vazia");

            // A janela da instalação não volta numa atualização: só quem nunca aceitou os termos a vê.
            var terms = Settings.Current.TermsAccepted;
            Settings.Current.TermsAccepted = Views.SetupWindow.TermsVersion - 1;
            check(!Views.SetupWindow.Needed, "a janela da instalação voltaria depois de atualizar");
            check(Views.SetupWindow.TermsChanged, "os termos novos não geram nem o aviso da faixa");
            Settings.Current.TermsAccepted = 0;
            check(Views.SetupWindow.Needed, "quem nunca aceitou os termos não veria a janela da instalação");
            Settings.Current.TermsAccepted = terms;
            note = "coluna guardada, dependências conferidas e instalação só na primeira vez";
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>O menu do ícone ao lado do relógio: abre, a escolha roda depois de fechar e nada estoura.</summary>
    private static (bool Ok, string Note) TrayMenuTest(MainWindow main)
    {
        var note = "";
        var r = Checked(check =>
        {
            var ran = 0;
            Exception? boom = null;
            // A ação mexe em janelas (como "Abrir o HexaDraw"): se rodasse durante o fechamento do menu, o WPF
            // recusaria com "não será possível definir Visibility como Visible ... enquanto uma Janela estiver sendo fechada".
            void Open() { try { ran++; main.RestoreFromTray(); } catch (Exception ex) { boom = ex; } }
            Views.TrayMenu.Show([(L.T("Abrir o HexaDraw", "Open HexaDraw"), Open), (null, null), (L.T("Sair", "Quit"), () => ran += 10)]);
            var menu = Views.TrayMenu.OpenForTest;
            check(menu is not null, "o menu do ícone não abriu");
            if (menu is null) return;
            check(menu.IsVisible, "o menu abriu escondido");

            // Sem clique nenhum, o menu fica de pé: ele chegou a fechar sozinho no primeiro décimo de segundo,
            // quando o programa estava só na bandeja e o primeiro plano era de outro programa.
            for (var i = 0; i < 8; i++) { Pump(); Thread.Sleep(80); }
            check(menu.IsVisible && ReferenceEquals(Views.TrayMenu.OpenForTest, menu), "o menu fechou sozinho, sem clique nenhum");


            // Com a janela do HexaDraw aberta, ela puxa o foco de volta: o menu tem de continuar lá.
            main.Activate();
            Pump();
            check(menu.IsVisible && ReferenceEquals(Views.TrayMenu.OpenForTest, menu),
                  "o menu sumiu quando a janela do HexaDraw tomou o foco de volta");

            // Um clique em qualquer outro lugar fecha (quem fecha é o mouse, não o foco).
            menu.ClickOutsideForTest();
            Pump();
            check(Views.TrayMenu.OpenForTest is null, "o menu não fechou com o clique fora");

            Views.TrayMenu.Show([(L.T("Abrir o HexaDraw", "Open HexaDraw"), Open), (null, null), (L.T("Sair", "Quit"), () => ran += 10)]);
            menu = Views.TrayMenu.OpenForTest;
            check(menu is not null, "o menu não abriu de novo");
            if (menu is null) return;

            // Abrir de novo não deixa dois menus na tela.
            Views.TrayMenu.Show([("x", null)]);
            check(!menu.IsVisible, "o menu antigo continuou aberto ao abrir outro");
            Views.TrayMenu.OpenForTest?.ClickItemForTest(0);
            Pump();

            Views.TrayMenu.Show([(L.T("Abrir o HexaDraw", "Open HexaDraw"), Open), (null, null), (L.T("Sair", "Quit"), () => ran += 10)]);
            var m2 = Views.TrayMenu.OpenForTest;
            check(m2 is not null, "o menu não abriu da segunda vez");
            m2?.ClickItemForTest(0);
            Pump();
            check(ran == 1, $"a escolha do menu rodou {ran} vez(es) em vez de 1");
            check(boom is null, "a escolha do menu deu erro: " + (boom?.Message ?? ""));
            check(Views.TrayMenu.OpenForTest is null, "o menu continuou aberto depois da escolha");
            check(main.IsVisible, "a janela principal não ficou visível depois de \"Abrir o HexaDraw\"");
            note = "abre, fecha, a escolha roda depois e a janela vem para a frente";
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>Documento novo criado com a área de trabalho ainda sem tamanho: nasce grande assim que ela aparece.</summary>
    private static (bool Ok, string Note) NewDocumentSizeTest(MainWindow main)
    {
        var note = "";
        var r = Checked(check =>
        {
            var before = main.Workspace.Windows.Count;
            // Como ao vir da bandeja ou ao criar um desenho com a aba Início na frente: a área ainda não tem medida.
            main.Workspace.Visibility = Visibility.Collapsed;
            main.UpdateLayout();
            var w = main.NewDocument();
            main.Workspace.Visibility = Visibility.Visible;
            main.UpdateLayout();
            Pump();
            check(main.Workspace.Windows.Count == before + 1, "o documento novo não entrou na área de trabalho");
            check(w.ActualWidth > 600 && w.ActualHeight > 380,
                  $"o documento novo nasceu com {w.ActualWidth:0}x{w.ActualHeight:0}, pequeno demais");
            main.CloseForTest(w);

            // E pelo caminho de todo dia: a aba Início na frente e um clique em "Novo".
            main.StartTabForTest();
            main.UpdateLayout();
            Pump();
            var w2 = main.NewDocument();
            main.UpdateLayout();
            Pump();
            check(w2.ActualWidth > 600 && w2.ActualHeight > 380,
                  $"o documento novo pelo botão Novo nasceu com {w2.ActualWidth:0}x{w2.ActualHeight:0}, pequeno demais");
            note = $"{w.ActualWidth:0}x{w.ActualHeight:0} e {w2.ActualWidth:0}x{w2.ActualHeight:0} numa área de " +
                   $"{main.Workspace.ActualWidth:0}x{main.Workspace.ActualHeight:0}";
            main.CloseForTest(w2);
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>
    /// "Apoie o projeto": o código QR tem de ser legível de verdade. O teste desenha o código do endereço, lê de volta
    /// o quadriculado como uma câmera leria (tira a máscara, desfaz a intercalação dos blocos) e confere que sai o
    /// mesmo endereço. Confere também os quadrados de canto, as marcas de tempo e o tamanho da versão.
    /// </summary>
    private static (bool Ok, string Note) QrCodeTest()
    {
        var note = "";
        var r = Checked(check =>
        {
            var url = Views.DonateWindow.Url;
            var m = Services.QrCode.Matrix(url);
            var size = m.GetLength(0);
            check(size == 61, $"tamanho {size} (esperado 61, versão 11)");
            // Os três quadrados de canto, com o anel claro no meio.
            foreach (var (r0, c0) in new[] { (0, 0), (0, size - 7), (size - 7, 0) })
            {
                var ok = true;
                for (var i = 0; i < 7; i++)
                    for (var j = 0; j < 7; j++)
                    {
                        var ring = i is 0 or 6 || j is 0 or 6;
                        var core = i is >= 2 and <= 4 && j is >= 2 and <= 4;
                        if (m[r0 + i, c0 + j] != (ring || core)) ok = false;
                    }
                check(ok, $"quadrado de canto errado em {r0},{c0}");
            }
            for (var i = 8; i < size - 8; i++) check(m[6, i] == (i % 2 == 0) && m[i, 6] == (i % 2 == 0), $"marca de tempo errada em {i}");
            // Lê de volta, como um leitor faria.
            var read = ReadQr(m);
            check(read == url, read == url ? "" : "o leitor devolveu outro endereço: " + (read ?? "nada"));
            note = $"{size}x{size}, {url.Length} letras lidas de volta";
            // Um endereço curto cabe numa versão pequena e também volta inteiro.
            var small = Services.QrCode.Matrix("https://hexadraw.app");
            check(small.GetLength(0) < 41, $"endereço curto gerou {small.GetLength(0)}x{small.GetLength(0)}");
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    /// <summary>Lê um código QR do jeito que uma câmera lê: acha a máscara no formato, tira a máscara, percorre em
    /// zigue-zague, desfaz a intercalação dos blocos e devolve o texto (só modo byte, que é o que geramos).</summary>
    private static string? ReadQr(bool[,] m)
    {
        var size = m.GetLength(0);
        var version = (size - 17) / 4;
        (int R, int C)[] format =
        [
            (8, 0), (8, 1), (8, 2), (8, 3), (8, 4), (8, 5), (8, 7), (8, 8),
            (7, 8), (5, 8), (4, 8), (3, 8), (2, 8), (1, 8), (0, 8),
        ];
        var info = 0;
        foreach (var (r, c) in format) info = (info << 1) | (m[r, c] ? 1 : 0);
        info ^= 0b101010000010010;
        var mask = (info >> 10) & 0b111;
        var used = new bool[size, size];
        void Box(int r, int c, int h, int w)
        {
            for (var i = r; i < r + h; i++)
                for (var j = c; j < c + w; j++)
                    if (i >= 0 && i < size && j >= 0 && j < size) used[i, j] = true;
        }
        Box(0, 0, 9, 9); Box(0, size - 8, 9, 8); Box(size - 8, 0, 8, 9);
        for (var i = 0; i < size; i++) { used[6, i] = true; used[i, 6] = true; }
        var centres = Services.QrCode.AlignmentForTest(version);
        foreach (var r in centres)
            foreach (var c in centres)
            {
                if ((r <= 8 && c <= 8) || (r <= 8 && c >= size - 9) || (r >= size - 9 && c <= 8)) continue;
                Box(r - 2, c - 2, 5, 5);
            }
        if (version >= 7)
            for (var r = 0; r < 6; r++)
                for (var c = 0; c < 3; c++) { used[r, size - 11 + c] = true; used[size - 11 + c, r] = true; }
        static bool Masked(int mask, int r, int c) => mask switch
        {
            0 => (r + c) % 2 == 0, 1 => r % 2 == 0, 2 => c % 3 == 0, 3 => (r + c) % 3 == 0,
            4 => (r / 2 + c / 3) % 2 == 0, 5 => r * c % 2 + r * c % 3 == 0,
            6 => (r * c % 2 + r * c % 3) % 2 == 0, _ => ((r + c) % 2 + r * c % 3) % 2 == 0,
        };
        var bits = new List<bool>();
        var col = size - 1;
        var up = true;
        while (col > 0)
        {
            if (col == 6) col = 5;
            for (var k = 0; k < size; k++)
            {
                var r = up ? size - 1 - k : k;
                foreach (var c in new[] { col, col - 1 })
                {
                    if (used[r, c]) continue;
                    var b = m[r, c];
                    if (Masked(mask, r, c)) b = !b;
                    bits.Add(b);
                }
            }
            up = !up;
            col -= 2;
        }
        var stream = new List<byte>();
        for (var i = 0; i + 8 <= bits.Count; i += 8)
        {
            var x = 0;
            for (var k = 0; k < 8; k++) x = (x << 1) | (bits[i + k] ? 1 : 0);
            stream.Add((byte)x);
        }
        // Desfaz a intercalação: os blocos de dados da versão 11, nível M.
        var sizes = Services.QrCode.BlockSizesForTest(version);
        var blocks = sizes.Select(_ => new List<byte>()).ToArray();
        var at = 0;
        for (var pos = 0; pos < sizes.Max(); pos++)
            for (var b = 0; b < sizes.Length; b++)
                if (pos < sizes[b] && at < stream.Count) blocks[b].Add(stream[at++]);
        var data = blocks.SelectMany(b => b).ToArray();
        if (data.Length < 3 || data[0] >> 4 != 4) return null;          // só modo byte
        var count = ((data[0] & 0xF) << 12) | (data[1] << 4) | (data[2] >> 4);
        if (count <= 0 || 3 + count >= data.Length) return null;
        var text = new byte[count];
        for (var i = 0; i < count; i++) text[i] = (byte)(((data[2 + i] & 0xF) << 4) | (data[3 + i] >> 4));
        return System.Text.Encoding.UTF8.GetString(text);
    }

    /// <summary>
    /// O botão "Apoie o Projeto" fica ao lado do GitHub, e junto com o aviso de atualização não pode espremer a busca:
    /// em tela estreita o botão fica só com o coração e o aviso encurta. A janela de apoio abre pronta, com o código.
    /// </summary>
    private static (bool Ok, string Note) DonateTest(MainWindow main, string folder)
    {
        var note = "";
        var r = Checked(check =>
        {
            var bar = main.TitleBarForTest;
            var before = main.Width;
            main.ShowUpdateBadgeForTest(true);
            var seen = new List<string>();
            foreach (var wanted in new double[] { 1100, 1200, 1366, 1500 })
            {
                main.Width = wanted;
                main.UpdateLayout();
                var width = bar.ActualWidth;
                Rect At(int i) { var e = (FrameworkElement)bar.Children[i]; return e.TransformToAncestor(bar).TransformBounds(new Rect(e.RenderSize)); }
                var (left, search, right) = (At(0), At(2), At(3));
                check(search.Left - left.Right >= 10 && right.Left - search.Right >= 10,
                    $"{width:0}: espremido (esquerda {search.Left - left.Right:0}, direita {right.Left - search.Right:0})");
                check(search.Width >= 150, $"{width:0}: a busca ficou com {search.Width:0} px");
                seen.Add($"{width:0}: busca {search.Width:0}, folga {right.Left - search.Right:0}, coração{(main.DonateText.Visibility == Visibility.Visible ? "+texto" : " só")}");
            }
            main.ShowUpdateBadgeForTest(false);
            main.UpdateLayout();
            check(main.DonateText.Visibility == Visibility.Visible, "sem o aviso de atualização o botão de apoio continuou só com o coração");
            Snap(main, Path.Combine(folder, "barra-apoio.png"));
            main.Width = before;
            main.UpdateLayout();
            // A janela de apoio: já montada na abertura, com o código desenhado e o endereço certo.
            var donate = Views.DonateWindow.Shared;
            check(main.Preloadables().Contains(donate), "a janela de apoio ficou de fora do pré-carregamento");
            donate.PreloadAsync().Wait();
            check(donate.IsMeasureValid, "a janela de apoio não ficou pronta depois do pré-carregamento");
            var qr = FindChild<Views.QrView>(donate);
            check(qr is not null && qr.Modules == 61, $"o código QR da janela saiu com {qr?.Modules ?? 0} quadradinhos");
            check(Views.DonateWindow.Url.StartsWith("https://www.paypal.com/donate/", StringComparison.Ordinal), "o endereço de apoio mudou de lugar");
            // Um retrato da janela aberta, para conferir o desenho do código e o texto.
            donate.ShowOver(main);
            main.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            donate.UpdateLayout();
            Snap(donate, Path.Combine(folder, "apoie-o-projeto.png"));
            donate.Hide();
            note = string.Join(" | ", seen);
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T hit) return hit;
        var n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < n; i++)
        {
            var found = FindChild<T>(System.Windows.Media.VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        if (root is System.Windows.Controls.ContentControl { Content: DependencyObject c }) return FindChild<T>(c);
        return null;
    }
}
