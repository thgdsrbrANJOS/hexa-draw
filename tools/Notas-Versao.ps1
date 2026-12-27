# Junta as notas das últimas versões, em português e inglês, num arquivo só. O empacotador o guarda no releases.win.json,
# e a janela de atualização do programa mostra dali as novidades de tudo o que entrou desde a versão do usuário.
#   tools\Notas-Versao.ps1 -Saida publish\notas.md
param([Parameter(Mandatory)][string]$Saida, [int]$Versoes = 10)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$atual = [version](Get-Content "$root\VERSION.txt").Trim()
$lista = Get-ChildItem "$root\release-notes" -Filter "*.pt.md" | ForEach-Object { [version]($_.Name -replace '\.pt\.md$') } |
    Where-Object { $_ -le $atual } | Sort-Object -Descending | Select-Object -First $Versoes
if ($lista[0] -ne $atual) { throw "faltam as notas da versão $atual em release-notes" }
$texto = foreach ($v in $lista) {
    foreach ($idioma in 'pt', 'en') {
        "<!-- $idioma $v -->"
        (Get-Content "$root\release-notes\$v.$idioma.md" -Raw -Encoding utf8).Trim()
        ""
    }
}
[IO.File]::WriteAllText($Saida, ($texto -join "`n"), [Text.UTF8Encoding]::new($false))
