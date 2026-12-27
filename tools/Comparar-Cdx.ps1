# Compara o desenho do HexaDraw com o que o outro editor de estruturas desenha do CDX que exportamos.
#   tools\Comparar-Cdx.ps1 -Pasta tests\p\b1122\dupla-lados
# A pasta tem pares nome.hexa e nome.cdx (o autoteste grava com Sample()). O outro editor precisa estar instalado.
# Saída em <pasta>-comparacao: volta\ (o que o outro editor desenhou), cmp\comparacao.tsv e folha.png (lado a lado).
# "semelhança" abaixo de 0,999 merece ser olhada na folha.
param([Parameter(Mandatory)][string]$Pasta, [string]$Nomes, [double]$Limite = 0.999)
$root = Split-Path $PSScriptRoot -Parent
$in = (Resolve-Path $Pasta -ErrorAction Stop).Path
$fora = "$in-comparacao"; $volta = "$fora\volta"; $cmp = "$fora\cmp"
if (Test-Path $fora) { Remove-Item $fora -Recurse -Force }
New-Item -ItemType Directory -Force $volta, $cmp | Out-Null

# O nome do outro editor só pode estar em CdxInterop.cs (regra 9 do CLAUDE.md): vem de lá.
$editor = [regex]::Match((Get-Content "$root\src\HexaDraw\Services\Ole\CdxInterop.cs" -Raw), 'ClipboardFormat = "(\w+)').Groups[1].Value
$antes = @(Get-Process $editor -ErrorAction SilentlyContinue | ForEach-Object Id)
$app = New-Object -ComObject "$editor.Application"
$meus = @(Get-Process $editor -ErrorAction SilentlyContinue | Where-Object { $antes -notcontains $_.Id })
foreach ($f in Get-ChildItem "$in\*.cdx") {
    $n = $f.BaseName; $doc = $null
    try {
        $doc = $app.Documents.Open($f.FullName)
        if ($null -eq $doc) { "$n NÃO ABRIU"; continue }
        foreach ($ext in 'emf', 'volta.cdx') { try { $doc.SaveAs("$volta\$n.$ext") } catch { "$n $ext $($_.Exception.Message)" } }
    } catch { "$n ERRO $($_.Exception.Message)" }
    finally { if ($doc) { try { $doc.Close($false) } catch {} } }
}
if ($meus.Count) { try { $app.Quit() } catch {} }   # só fecha se fui eu que abri
[void][Runtime.InteropServices.Marshal]::ReleaseComObject($app)

# Em até 3 partes ao mesmo tempo, cada uma com os seus .hexa.
$todos = @(Get-ChildItem "$in\*.hexa"); $partes = [Math]::Min(3, [Math]::Max(1, [int][Math]::Ceiling($todos.Count / 15)))
$procs = foreach ($i in 0..($partes - 1)) {
    $dir = "$fora\parte$i"; New-Item -ItemType Directory -Force "$dir\in" | Out-Null
    for ($j = $i; $j -lt $todos.Count; $j += $partes) { Copy-Item $todos[$j].FullName "$dir\in" }
    Start-Process "$root\artifacts\dev5\HexaDraw.exe" -ArgumentList '--native-compare', "`"$dir\in`"", "`"$volta`"", "`"$dir`"" -PassThru
}
$fim = (Get-Date).AddSeconds(170)
foreach ($p in $procs) {
    if (-not $p.WaitForExit([Math]::Max(1, [int]($fim - (Get-Date)).TotalMilliseconds))) { $procs | Where-Object { -not $_.HasExited } | ForEach-Object { $_.Kill() }; throw "a comparação passou do tempo" }
}
$linhas = @(0..($partes - 1) | ForEach-Object { Import-Csv "$fora\parte$_\comparacao.tsv" -Delimiter "`t" } | Sort-Object arquivo)
$linhas | Export-Csv "$cmp\comparacao.tsv" -Delimiter "`t" -UseQuotes AsNeeded
0..($partes - 1) | ForEach-Object { Move-Item "$fora\parte$_\*.*" $cmp -Exclude comparacao.tsv -Force }
$valor = { param($l) $x = 0.0; [void][double]::TryParse("$($l.'semelhança')".Replace(',', '.'), 'Float', [cultureinfo]::InvariantCulture, [ref]$x); $x }
$baixas = @($linhas | Where-Object { (& $valor $_) -lt $Limite })
"$($linhas.Count) comparados, $($baixas.Count) abaixo de $Limite"
$baixas | ForEach-Object { "  $($_.arquivo)  $($_.'semelhança')  $($_.'conteúdo')" }

Add-Type -AssemblyName System.Drawing
$lista = @($Nomes ? ($Nomes -split ',') : ($linhas.arquivo | Select-Object -First 18))
$lista = @($lista | Where-Object { (Test-Path "$volta\$_.emf") -and (Test-Path "$cmp\$_.hexadraw.emf") })
if (-not $lista.Count) { "sem pares para a folha"; return }
$w = 300; $h = 190; $cols = 6
$b = [Drawing.Bitmap]::new($w * $cols, $h * 2 * [int][Math]::Ceiling($lista.Count / $cols))
$g = [Drawing.Graphics]::FromImage($b); $g.Clear('White'); $g.SmoothingMode = 'AntiAlias'
$fonte = [Drawing.Font]::new('Arial', 10); $i = 0
foreach ($n in $lista) {
    $r = [Math]::Floor($i / $cols) * 2; $c = $i % $cols; $k = 0
    foreach ($f in "$volta\$n.emf", "$cmp\$n.hexadraw.emf") {
        $m = [Drawing.Imaging.Metafile]::new($f)
        $s = [Math]::Min(($w - 40) / $m.Width, ($h - 50) / $m.Height)
        $g.DrawImage($m, [Drawing.RectangleF]::new($c * $w + 20, ($r + $k) * $h + 30, $m.Width * $s, $m.Height * $s))
        $g.DrawString("$n " + ('outro', 'HexaDraw')[$k], $fonte, [Drawing.Brushes]::Gray, $c * $w + 4, ($r + $k) * $h + 4)
        $m.Dispose(); $k++
    }
    $i++
}
$b.Save("$fora\folha.png"); "$fora\folha.png"
