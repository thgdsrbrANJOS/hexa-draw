# Instala neste computador a versão gerada em publish\releases (VERSION.txt), por cima da instalada.
# Rodar num terminal de verdade (o painel Terminal do app do Claude serve). As ferramentas Bash e PowerShell do Claude
# gravam %LOCALAPPDATA% numa cópia particular: por elas a instalação parece certa e não é.
$v = (Get-Content "$PSScriptRoot\..\VERSION.txt").Trim()
$r = "$env:LOCALAPPDATA\HexaDraw"
$abertos = Get-Process HexaDraw -ErrorAction SilentlyContinue
if ($abertos) { $abertos | ForEach-Object { "ABERTO: $($_.Id) [$($_.MainWindowTitle)]" }; "Não instalei: salve e feche o HexaDraw antes."; exit 1 }
$origem = "$PSScriptRoot\..\publish\releases\HexaDraw-$v-full.nupkg"
if (-not (Test-Path $origem)) { throw "gere os pacotes antes: tools\Publicar-Versao.ps1" }
if (-not (Test-Path "$r\Update.exe")) { throw "o HexaDraw não está instalado aqui: use publish\releases\HexaDraw-win-Setup.exe" }
$p = "$r\packages\HexaDraw-$v-full.nupkg"
Copy-Item $origem $p -Force
& "$r\Update.exe" apply --norestart -s -p $p 2>&1 | Select-String "applied successfully|error" | Select-Object -Last 2
Start-Sleep 3
"versão agora: " + (Get-Item "$r\current\HexaDraw.exe").VersionInfo.FileVersion
"igual ao pacote: " + ((Get-FileHash "$r\current\HexaDraw.dll").Hash -eq (Get-FileHash "$PSScriptRoot\..\publish\app-$v\HexaDraw.dll").Hash)
