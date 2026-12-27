# Compila e roda a bateria do autoteste, com as janelas escondidas. Use o PowerShell 7 (pwsh).
#   tools\Testar.ps1                      -> compila e roda a bateria completa
#   tools\Testar.ps1 -Modos 1122          -> só um modo (vários, com aspas: -Modos 'base1,17,198n')
#   tools\Testar.ps1 -Rapidos             -> sem os três modos pesados
#   tools\Testar.ps1 -SemCompilar         -> usa o que já está em artifacts\dev5
# Cada modo é um processo com HEXADRAW_SELFTEST=<modo>; relatório e prints ficam em tests\p\b<modo> (fora do git).
param([string[]]$Modos, [switch]$Rapidos, [switch]$SemCompilar)
$root = Split-Path $PSScriptRoot -Parent
$app = "$root\artifacts\dev5"
$leves = 'base1', 'base2', '17', '18', '195', '196', '197', '112', '1122', '1125', '1127'
$pesados = '19', '198', '198n'   # um por vez: juntos disputam a máquina e estouram o tempo
if ($Modos) {
    $Modos = @($Modos -split ',' | ForEach-Object { $_.Trim() })
    # Sem aspas, o PowerShell lê 198n numa lista como o número 198 (n é sufixo de inteiro grande).
    if (@($Modos | Select-Object -Unique).Count -ne $Modos.Count) { throw "modo repetido: escreva a lista entre aspas, como -Modos '19,198,198n'" }
    $a = @($Modos | Where-Object { $_ -notin $pesados }); $b = @($Modos | Where-Object { $_ -in $pesados })
}
else { $a = $leves; $b = $Rapidos ? @() : $pesados }

if (-not $SemCompilar) {
    $saida = dotnet build "$root\src\HexaDraw" -c Debug -o $app 2>&1
    $codigo = $LASTEXITCODE
    $saida | Select-String ' error |warning|Aviso\(s\)|Warning\(s\)' | ForEach-Object { "$_".Trim() } | Sort-Object -Unique
    if ($codigo) { throw "a compilação falhou" }
}

$rodar = {
    param($m, $root, $app)
    $pasta = "$root\tests\p\b$m"
    if (Test-Path $pasta) { Remove-Item $pasta -Recurse -Force }
    $env:HEXADRAW_SELFTEST = $m   # vale para o processo filho; em paralelo, cada modo tem o seu pwsh
    $t = [Diagnostics.Stopwatch]::StartNew()
    & "$root\tools\Rodar-Escondido.ps1" 280 "$app\HexaDraw.exe --selftest $pasta"
    $codigo = $LASTEXITCODE
    $linhas = @(Get-Content "$pasta\relatorio.txt" -ErrorAction SilentlyContinue)
    $ruins = @($linhas | Where-Object { $_ -cmatch 'FALH|falhou|CONFERIR' })
    "{0,-6} OK={1,-3} falhas={2} {3:0}s{4}" -f $m, @($linhas | Where-Object { $_ -cmatch ' OK' }).Count, $ruins.Count, $t.Elapsed.TotalSeconds, ($codigo ? "  CÓDIGO $codigo (124 = passou do tempo)" : "")
    if ($linhas.Count -eq 0) { "  SEM RELATÓRIO: falhou" }
    $ruins | ForEach-Object { "  $_" }
    # O programa abriu uma pergunta que ninguém respondeu: quase sempre é um defeito do teste ou do programa.
    if (Test-Path "$pasta\perguntas.txt") { "  PERGUNTAS:"; Get-Content "$pasta\perguntas.txt" }
}
$texto = $rodar.ToString()
$tudo = @()
if ($a.Count) {
    $a | ForEach-Object -ThrottleLimit 5 -Parallel { pwsh -NoProfile -Command "& { $($using:texto) } '$_' '$($using:root)' '$($using:app)'" } | Tee-Object -Variable parte
    $tudo += $parte
}
foreach ($m in $b) { pwsh -NoProfile -Command "& { $texto } '$m' '$root' '$app'" | Tee-Object -Variable parte; $tudo += $parte }
if ($tudo -match 'falhas=[1-9]|CÓDIGO|SEM RELATÓRIO|PERGUNTAS') { "HÁ FALHAS"; exit 1 }
"TUDO CERTO"
