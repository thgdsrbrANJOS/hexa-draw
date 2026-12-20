# Depois de editado no Hexa Draw: o ChemDraw continua lendo? (compatibilidade desligada)
$dir = "C:\Dev\chem-editor\tests\ole"
$cd = New-Object -ComObject ChemDraw.Application
try {
  $cd.Visible = $false
  $d = $cd.Documents.Open("$dir\chemdraw-editado-contents.cdx")
  "ChemDraw le o CONTENTS editado: atomos $($d.Objects.Atoms.Count), formula $($d.Objects.Formula)"
  $d.Close()
} catch { "ChemDraw erro: $_" } finally { $cd.Quit() }
$word = New-Object -ComObject Word.Application
$word.Visible = $false
try {
  $doc = $word.Documents.Open("$dir\word-com-chemdraw-editado.docx")
  "Word (compatibilidade desligada): ProgID $($doc.InlineShapes.Item(1).OLEFormat.ProgID)"
  $doc.Close($false)
} catch { "Word erro: $_" } finally { $word.Quit() }
"FIM"
