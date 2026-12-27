# Gera o instalador e a atualização da versão atual (VERSION.txt) e, com -Publicar, sobe para o GitHub.
#   tools\Publicar-Versao.ps1            -> gera em publish\releases (para conferir)
#   tools\Publicar-Versao.ps1 -Publicar  -> gera e cria a versão no GitHub
# Requer: SDK do .NET 10, vpk (dotnet tool install -g vpk --version 1.2.161) e gh autenticado.
# Só o instalador e os arquivos de atualização vão para o GitHub (sem .zip portátil).
param([switch]$Publicar)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$v = (Get-Content "$root\VERSION.txt").Trim()
$repo = "https://github.com/thgdsrbrANJOS/hexa-draw"
$pub = "$root\publish\app-$v"
$out = "$root\publish\releases"
$env:PATH += ";$env:USERPROFILE\.dotnet\tools"

Remove-Item $pub, $out -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish "$root\src\HexaDraw" -c Release -r win-x64 --self-contained true -o $pub
if ($LASTEXITCODE) { throw "dotnet publish falhou" }

# O desinstalador fica ao lado do programa, dentro de current: é o mesmo executável com outro nome (ele se
# reconhece e abre a janela de remoção). Assim não há atalho .lnk num idioma só na pasta raiz.
Copy-Item "$pub\HexaDraw.exe" "$pub\uninstall.exe" -Force

# A versão anterior publicada, para o vpk gerar o delta (atualização só com o que mudou).
# Pelo gh, e não por "vpk download": este também enxerga os rascunhos e pegava uma versão antiga como base.
New-Item -ItemType Directory -Force $out | Out-Null
gh release download --repo $repo --pattern "*-full.nupkg" --dir $out
if ($LASTEXITCODE) { throw "não baixou a versão anterior" }
# Notas das últimas versões nos dois idiomas: a janela de atualização do programa as mostra em "Novidades".
& "$PSScriptRoot\Notas-Versao.ps1" -Saida "$root\publish\notas-$v.md"
vpk pack --releaseNotes "$root\publish\notas-$v.md" -u HexaDraw -v $v -p $pub -e HexaDraw.exe --packTitle "HexaDraw" --packAuthors "Thiago Anjos" `
    -i "$root\src\HexaDraw\Assets\hexadraw.ico" -o $out
if ($LASTEXITCODE) { throw "vpk pack falhou" }

$files = @("$out\HexaDraw-win-Setup.exe", "$out\releases.win.json", "$out\RELEASES") +
    (Get-ChildItem $out -Filter "HexaDraw-$v-*.nupkg").FullName
$guardadas = (Get-Content "$out\releases.win.json" -Raw | ConvertFrom-Json).Assets | Where-Object { $_.Version -eq $v -and $_.Type -eq "Full" }
if ("$($guardadas.NotesMarkdown)" -notmatch [regex]::Escape("<!-- pt $v -->")) { throw "as notas não entraram no releases.win.json" }
"Arquivos da versão ${v}:"; $files | ForEach-Object { "  " + (Split-Path $_ -Leaf) + "  " + [int]((Get-Item $_).Length / 1KB) + " KB" }

if ($Publicar) {
    gh release create "v$v" @files --repo $repo --title "HexaDraw $v" --notes-file "$root\release-notes\$v.pt.md"
    if ($LASTEXITCODE) { throw "gh release create falhou" }
    "Publicado: $repo/releases/tag/v$v"
}
