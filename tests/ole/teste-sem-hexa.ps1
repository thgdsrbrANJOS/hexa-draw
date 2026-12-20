# Como fica o objeto num PC sem o Hexa Draw: cola com o registro, depois desregistra e tenta o clique duplo.
param([string]$Exe = "C:\Dev\chem-editor\artifacts\dev\HexaDraw.exe")
$dir = "C:\Dev\chem-editor\tests\ole"
& $Exe --ole-register | Out-Null; Start-Sleep 2
$hold = Start-Process $Exe -ArgumentList "--clip-hold","12" -PassThru
Start-Sleep 6
$word = New-Object -ComObject Word.Application
$word.Visible = $false
try {
  $doc = $word.Documents.Add(); $word.Selection.Paste()
  "Colado: ProgID $($doc.InlineShapes.Item(1).OLEFormat.ProgID)"
  $doc.SaveAs2("$dir\word-sem-hexa.docx"); $doc.Close($false)
  $hold.WaitForExit(30000) | Out-Null
  & $Exe --ole-unregister | Out-Null; Start-Sleep 2
  "Registro depois de desregistrar: $(Test-Path 'HKCU:\Software\Classes\CLSID\{6E3A8C52-4B7D-4F1E-9A63-2C8D5B71F0A4}')"
  $doc = $word.Documents.Open("$dir\word-sem-hexa.docx")
  $o = $doc.InlineShapes.Item(1).OLEFormat
  "ProgID sem registro: $($o.ProgID); ClassType: $($o.ClassType)"
  try { $o.DoVerb(0); "DoVerb abriu (não devia)" } catch { "Mensagem do Word: $($_.Exception.Message)" }
  $doc.Close($false)
} finally { $word.Quit(); & $Exe --ole-register | Out-Null }
"FIM"
