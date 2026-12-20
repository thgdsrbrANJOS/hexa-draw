# Desregistra o Hexa Draw e abre o documento num Word visível (para ver o aviso do clique duplo).
& "C:\Dev\chem-editor\artifacts\dev\HexaDraw.exe" --ole-unregister | Out-Null; Start-Sleep 2
"Registrado: $(Test-Path 'HKCU:\Software\Classes\CLSID\{6E3A8C52-4B7D-4F1E-9A63-2C8D5B71F0A4}')"
$w = New-Object -ComObject Word.Application
$w.Visible = $true
$d = $w.Documents.Open("C:\Dev\chem-editor\tests\ole\word-sem-hexa.docx")
$w.Activate()
"Word aberto"
