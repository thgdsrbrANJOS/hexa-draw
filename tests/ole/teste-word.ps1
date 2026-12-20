# Teste do objeto do Hexa Draw no Word (roda no terminal normal, fora do ambiente isolado).
param([string]$Exe = "C:\Dev\chem-editor\artifacts\dev\HexaDraw.exe")
$ErrorActionPreference = "Continue"
$dir = "C:\Dev\chem-editor\tests\ole"
$log = "$dir\teste-word.txt"
"Teste $(Get-Date -Format s)" | Set-Content $log
function Log($t) { $t | Tee-Object -FilePath $log -Append }

& $Exe --ole-register | Out-Null; Start-Sleep 2
Log "Registro: LocalServer32 = $((Get-ItemProperty 'HKCU:\Software\Classes\CLSID\{6E3A8C52-4B7D-4F1E-9A63-2C8D5B71F0A4}\LocalServer32' -ErrorAction SilentlyContinue).'(default)')"

# 1. Copiar (a copia fica viva 60 s) e colar no Word
Start-Process $Exe -ArgumentList "--clip-hold","60"
Start-Sleep 6
$word = New-Object -ComObject Word.Application
$word.Visible = $false
try {
  $doc = $word.Documents.Add()
  $word.Selection.Paste()
  $s = $doc.InlineShapes.Item(1)
  Log "Colado: tipo $($s.Type) (1 = objeto), ProgID $($s.OLEFormat.ProgID)"
  $doc.SaveAs2("$dir\word-com-hexa.docx")
  $doc.Close($false)

  # 2. Clique duplo (DoVerb 0) com o teste automatico: ganha um carbono e fecha
  Remove-Item "$env:APPDATA\HexaDraw\ole-autotest.log" -ErrorAction SilentlyContinue
  Set-Content "$env:APPDATA\HexaDraw\ole-autotest.txt" "add"
  $doc = $word.Documents.Open("$dir\word-com-hexa.docx")
  $s = $doc.InlineShapes.Item(1)
  $t0 = Get-Date
  try { $s.OLEFormat.DoVerb(0); Log "DoVerb ok em $([int]((Get-Date)-$t0).TotalSeconds) s" } catch { Log "DoVerb erro: $($_.Exception.Message)" }
  Start-Sleep 15
  Log "Autoteste: $(Get-Content "$env:APPDATA\HexaDraw\ole-autotest.log" -ErrorAction SilentlyContinue)"
  $doc.SaveAs2("$dir\word-com-hexa-editado.docx")
  $doc.SaveAs2("$dir\word-com-hexa-editado.pdf", 17)
  $doc.Close($false)

  # 3. Objeto do ChemDraw com a compatibilidade ligada
  & $Exe --ole-chemdraw on | Out-Null; Start-Sleep 2
  Log "TreatAs ChemDraw: $((Get-ItemProperty 'HKCU:\Software\Classes\CLSID\{41BA6D21-A02E-11CE-8FD9-0020AFD1F20C}\TreatAs' -ErrorAction SilentlyContinue).'(default)')"
  Set-Content "$env:APPDATA\HexaDraw\ole-autotest.txt" "add"
  $doc = $word.Documents.Open("$dir\word-com-chemdraw.docx")
  $s = $doc.InlineShapes.Item(1)
  try { $s.OLEFormat.DoVerb(0); Log "DoVerb ChemDraw ok" } catch { Log "DoVerb ChemDraw erro: $($_.Exception.Message)" }
  Start-Sleep 15
  Log "Autoteste: $(Get-Content "$env:APPDATA\HexaDraw\ole-autotest.log" -ErrorAction SilentlyContinue)"
  Log "Depois de editar: ProgID $($doc.InlineShapes.Item(1).OLEFormat.ProgID)"
  $doc.SaveAs2("$dir\word-com-chemdraw-editado.docx")
  $doc.Close($false)
} catch { Log "Erro: $_" } finally { $word.Quit() }
& $Exe --ole-chemdraw off | Out-Null

# Extrai os objetos para conferir
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($f in "word-com-hexa-editado","word-com-chemdraw-editado") {
  $z = [IO.Compression.ZipFile]::OpenRead("$dir\$f.docx")
  foreach ($e in $z.Entries) { if ($e.FullName -like "word/embeddings/*") { [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$dir\$f.bin", $true) } }
  $z.Dispose()
}
Log "FIM"
