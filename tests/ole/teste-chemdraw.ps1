# Clique duplo num objeto do ChemDraw com a compatibilidade ligada (roda no terminal normal).
param([string]$Exe = "C:\Dev\chem-editor\artifacts\dev\HexaDraw.exe", [int]$Wait = 25)
$dir = "C:\Dev\chem-editor\tests\ole"
$cfg = "$env:APPDATA\HexaDraw"
Remove-Item "$cfg\ole-autotest.log" -ErrorAction SilentlyContinue
Set-Content "$cfg\ole.log" ""
& $Exe --ole-register | Out-Null
& $Exe --ole-chemdraw on | Out-Null
Start-Sleep 2
Set-Content "$cfg\ole-autotest.txt" "add"
$word = New-Object -ComObject Word.Application
$word.Visible = $false
try {
  $doc = $word.Documents.Open("$dir\word-com-chemdraw.docx")
  $s = $doc.InlineShapes.Item(1)
  "Antes: ProgID $($s.OLEFormat.ProgID)"
  $job = Start-Job { Start-Sleep 1 }
  try { $s.OLEFormat.DoVerb(0); "DoVerb ok" } catch { "DoVerb erro: $($_.Exception.Message)" }
  Start-Sleep $Wait
  "Autoteste: $(Get-Content "$cfg\ole-autotest.log" -ErrorAction SilentlyContinue)"
  "Depois: ProgID $($doc.InlineShapes.Item(1).OLEFormat.ProgID)"
  $doc.SaveAs2("$dir\word-com-chemdraw-editado.docx")
  $doc.SaveAs2("$dir\word-com-chemdraw-editado.pdf", 17)
  $doc.Close($false)
} catch { "Erro: $_" } finally { $word.Quit() }
& $Exe --ole-chemdraw off | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [IO.Compression.ZipFile]::OpenRead("$dir\word-com-chemdraw-editado.docx")
foreach ($e in $z.Entries) { if ($e.FullName -like "word/embeddings/*") { [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$dir\word-com-chemdraw-editado.bin", $true) } }
$z.Dispose()
"--- ole.log"; Get-Content "$cfg\ole.log" -ErrorAction SilentlyContinue
"FIM"
