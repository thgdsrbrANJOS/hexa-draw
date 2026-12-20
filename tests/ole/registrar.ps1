# Registra o objeto do Hexa Draw para o Word (roda no terminal normal).
& "C:\Dev\chem-editor\artifacts\dev\HexaDraw.exe" --ole-register | Out-Null
Start-Sleep 2
$k = 'HKCU:\Software\Classes\CLSID\{6E3A8C52-4B7D-4F1E-9A63-2C8D5B71F0A4}\LocalServer32'
"Registrado: " + (Get-ItemProperty -LiteralPath $k -ErrorAction SilentlyContinue).'(default)'
