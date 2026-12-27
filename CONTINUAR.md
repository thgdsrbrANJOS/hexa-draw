# HexaDraw: guia para continuar o trabalho

Este arquivo é o ponto de partida de uma conversa nova com o Claude, ou de qualquer pessoa que pegue o projeto. Ele diz
em que pé está, onde fica cada coisa, como testar e publicar, e o que falta. As regras fixas estão no
[CLAUDE.md](CLAUDE.md), que o Claude lê sozinho ao abrir a pasta. O histórico do que mudou está em
[release-notes](release-notes).

**Para começar uma conversa nova:** abra a pasta `C:\Dev\chem-editor` no Claude e escreva, por exemplo:
"leia o CONTINUAR.md e vamos continuar o HexaDraw". Depois é só dizer o que quer fazer.

**Para quem atualiza o projeto:** ao terminar uma entrega, atualize as seções 1 e 7 deste arquivo no mesmo commit.

## 1. Situação atual (27/12/2026)

| Item | Estado |
|---|---|
| Versão no código | 1.12.9 |
| Versão publicada | 1.12.9 (Latest). A 1.12.8, a 1.12.7, a 1.12.6, a 1.12.5, a 1.12.4 e a 1.12.3 continuam disponíveis; 1.12.2 e 1.12.0 estão como rascunho |
| Repositório | https://github.com/thgdsrbrANJOS/hexa-draw (branch `main`) |
| Página | https://thgdsrbranjos.github.io/hexa-draw/ e `/en/` (GitHub Pages, servindo a pasta `docs/`) |
| Download | o botão da página usa `releases/latest/download/HexaDraw-win-Setup.exe`: entrega sempre a versão Latest |
| Google | propriedade verificada no Search Console em 27/12/2026, com o endereço da página |

O que entrou por último:

- **1.12.9:** LEDs nos textos (`TextIcons`, `LightKind`): o comprimento de onda fica no texto como número em subscrito
  depois do símbolo (🚨₄₅₀), e o menu do botão direito troca a cor (`SymbolLightMenu`). O clique em cima das letras de um texto
  aberto chega em nome de um `Run`, que não é `Visual`: usar sempre `ElementTree.Inside`, nunca `IsAncestorOf`. Avisos do
  CDX somem com a compatibilidade desligada (`CdxMarks.Watch`). Passos do usuário no relato (`Services/UserSteps.cs`): só
  nomes fixos do programa, nunca o que foi digitado, posições, elementos ou nomes de arquivo; mudou o que é anotado, mudam
  também `licenses/PRIVACY.*.txt` e as páginas de privacidade.
- **1.12.8:** equilíbrio deslocado (`Arrow.Ratio` e `Arrow.Anchor`; a geometria fica em
  `ArrowPath.Equilibrium`, medida no outro editor), 12 modelos no painel e submenu no botão direito; o texto em edição
  continua aberto ao usar a caixa de ferramentas (`InToolbox`, `TextEditorBox.PanelOpen`); bolinha laranja e legenda na
  vidraria; ferramentas cinza fora de um desenho (`UpdateToolbox`).
- **1.12.7:** luz e fotoquímica (`Glassware.Light.cs`, 42 peças; a luz fica em `Shape.Light`: comprimento de onda ou
  cor, intensidade, caminho e rótulo, pelo botão direito em `MainWindow.Light.cs`), tubos de ensaio que entram na
  estante (`TubeSlot`/`TubeFit`), botão de símbolos (`SymbolPicker`, ícones coloridos em `TextIcons`) e o aviso dos
  símbolos que o CDX não guarda (`CdxSymbols`, `MainWindow.Symbols.cs`).
- **1.12.6:** arrastar a ponta ou a cauda de uma seta curva desliza sobre o mesmo arco; a janela de atualização mostra
  as novidades de todas as versões que o usuário ainda não tem; as torneiras da vidraria acendem no mouse e mudam no
  clique, e as quatro da linha de Schlenk são independentes (`Shape.Taps`).
- **1.12.5:** proporção das formas (lista e digitada; 1:1 dá o quadrado e o círculo), ciclo catalítico em qualquer forma
  fechada, todas as formas conferidas no CDX (chaves, linha ondulada, linha grossa, tracejados) e ícone certo na barra
  de tarefas durante a atualização.
- **1.12.4:** os painéis das ferramentas abrem num clique e fecham no seguinte, como o botão das três listras; a
  ferramenta de dupla alterna a segunda linha entre dentro, fora e meio.
- **1.12.3:** triângulo nos sete botões que abrem opções; cargas + e − lado a lado, com a tabela periódica embaixo.
- **1.12.2:** formatação completa no CDX, nanomateriais que crescem, tracejadas em duplas e triplas, círculo
  aromático, hidrogênios pelo botão direito.
- **1.12.1 e 1.12.0:** conjuntos de documentos, arrastar e soltar, salvamento automático, segundo plano.

## 2. Combinados com o Thiago

- Conversa sempre em **português (pt-BR)**, inclusive avisos curtos e listas de tarefas.
- **Nada vai para o GitHub sem ele pedir** (commit, push, release, página). Publicar uma versão não autoriza a próxima.
- Cada entrega sobe o número da versão. Só três números (1.12.5): o empacotador recusa quatro.
- Ao publicar, **a versão anterior continua disponível**: não apagar nem passar para rascunho.
- Só o instalador com atualização automática é distribuído: nada de .zip nem versão portátil.
- Perguntas, avisos e erros usam `Views/Dialog.cs`, nunca `MessageBox`. Menus com a cara do Windows 11.
- Página de desenho escura em grafite (#3A3F3D), não preta, por causa das cores dos átomos.
- O desenho tem de abrir igual no outro editor que ele usa, em qualquer escala, espessura e fonte, não só no estilo ACS.
- Não controlar a tela do computador dele sem ele liberar. Quando liberar, **minimizar antes a janela do Claude**
  (`tools\Minimizar-Claude.ps1`): ela tapa o programa e não aparece nos prints.
- Prints, GIFs, documentos de teste e arquivos do repositório não podem ter dados pessoais: nome de usuário em
  caminhos, conta do Office, lista de recentes, documentos dele. Os commits usam o e-mail noreply do GitHub.
- O nome do outro editor só aparece em `docs/index.html` e `docs/en/index.html` (pedido dele, para a busca do Google)
  e em `Services/Ole/CdxInterop.cs`.

## 3. Mapa do código

C# com .NET 10 e WPF, só Windows. Tudo em `src/HexaDraw`:

| Pasta ou arquivo | O que tem |
|---|---|
| `App.xaml.cs` | abertura e opções de linha de comando (`--selftest`, `--native-compare`, `--props`, `--update-check`...) |
| `Preload/` | tela de abertura: `IPreloadable` e `PreloadPipeline`. Função nova entra aqui |
| `MainWindow*.cs` | janela principal, dividida por assunto: abas, conjuntos, ferramentas, bandeja, atualização, Office |
| `Chemistry/` | `Molecule`, SMILES, MOL, CDX (`CdxCompat`, `CdxFile`, `CdxTree`), CDXML, nomes IUPAC, propriedades, 3D |
| `Drawing/` | `MoleculeCanvas*` (mouse e edição), `MoleculeRenderer*` (desenho), modelos, vidraria, ciclos, estilos |
| `Views/` | janelas e painéis. `ToolFlyouts.cs` tem os painéis das ferramentas |
| `Services/` | EMF, PDF, impressão, PubChem, atualização (`Updater.cs`). `Services/Ole/` é a integração com o Office |
| `Infrastructure/` | idioma (`L.T`), tema, configurações, `MenuToggle`, `WindowFit` |
| `Theme/Styles.xaml` | todos os estilos visuais |
| `SelfTest*.cs` | autoteste, um arquivo por versão |

Outras pastas: `docs/` é a página pública (o que entra ali vai para o ar), `licenses/` os textos das licenças, `tools/`
os scripts, `release-notes/` as notas. `tests/`, `artifacts/` e `publish/` são saídas locais e ficam fora do git.
O `docs/PLANEJAMENTO.md` é o plano inicial, de antes da 1.0: serve de histórico, não de estado atual.

## 4. Testar

Use o PowerShell 7. A compilação tem de sair com **0 avisos**.

```powershell
tools\Testar.ps1
```

Compila em `artifacts\dev5` e roda todos os modos com as janelas escondidas: os leves em paralelo e os pesados (19, 198
e 198n) um por vez. Para um modo só, `tools\Testar.ps1 -Modos 1122`
(vários, sempre entre aspas: `-Modos '17,198n'`); para pular os pesados, `-Rapidos`. Relatório e
prints de cada modo ficam em `tests\p\b<modo>`.

Contagem de testes certos na 1.12.9, com zero falhas (e o modo 1125, com 9, e o 1127, com 13, que inclui os da 1.12.8 e da 1.12.9):

| Modo | Certos | | Modo | Certos | | Modo | Certos |
|---|---|---|---|---|---|---|---|
| base1 | 16 | | 195 | 9 | | 1122 | 15 |
| base2 | 22 | | 196 | 6 | | 19 | 66 |
| 17 | 12 | | 197 | 3 | | 198 | 32 |
| 18 | 12 | | 112 | 15 | | 198n | 26 |

Os leves levam uns 2 minutos e meio. O 19 já inclui os modos 195 a 198, que também existem separados para repetir
rápido. O número pode crescer quando entram testes novos; não pode cair.

Outros modos de `HEXADRAW_SELFTEST`: `site` (prints da página), `perf` (desempenho) e `menu` (menu da bandeja).

No programa empacotado, rode o modo 1127 sozinho: cópias ao mesmo tempo disputam o foco do teclado, mesmo escondidas, e o
teste do texto em edição falha à toa (aconteceu na 1.12.8 e na 1.12.9).

Para imitar um clique, use `Mouse.PreviewMouseDownEvent`, que passa pela janela: `PreviewMouseLeftButtonDownEvent` só
chega ao próprio botão e esconde defeitos (foi o que aconteceu com o texto em edição na 1.12.7).

Para testar uma função nova, acrescente um `Try(report, "nome", () => ...)` no `SelfTest.V<versão>.cs` mais recente. Para
um defeito, escreva primeiro o teste que falha. O arquivo `perguntas.txt` na pasta do modo quer dizer que o programa
abriu uma pergunta que o teste não esperava.

**Comparar o CDX com o outro editor** (ele precisa estar instalado). O autoteste grava pares `.hexa` e `.cdx` com
`Sample()`:

```powershell
tools\Comparar-Cdx.ps1 -Pasta tests\p\b1122\dupla-lados
```

Mostra o que ficou abaixo de 0,999 de semelhança e monta uma folha com os desenhos lado a lado.

## 5. Lançar uma versão

1. Trocar o número em `VERSION.txt`, `Directory.Build.props`, `docs/legal/licencas.html` e `docs/legal/licenses.html`.
2. Escrever `release-notes/<versão>.pt.md` e `.en.md`, com a seção do que passou a ser pré-carregado. O usuário lê essas
   notas na janela de atualização: frases curtas, sem termos internos.
3. Dependência nova: seguir a regra 7 do CLAUDE.md (licenças).
4. Rodar `tools\Testar.ps1` até sair "TUDO CERTO".
5. Fazer o commit e gerar os pacotes, para conferir em `publish\releases`:

   ```powershell
   tools\Publicar-Versao.ps1
   ```

6. **Só com o pedido do Thiago:** enviar o commit e criar o release `v<versão>` com os cinco arquivos (`Setup.exe`,
   `releases.win.json`, `RELEASES`, `-full.nupkg` e `-delta.nupkg`). O comando
   `tools\Publicar-Versao.ps1 -Publicar` gera tudo de novo e já cria o release.
7. Baixar os arquivos por `releases/latest/download/` e comparar com os locais. Conferir a página no ar.
8. Função visível nova: atualizar a página nos dois idiomas, com prints no claro e no escuro.
9. Atualizar este arquivo.

Precisa do SDK do .NET 10, do `gh` com login feito e do `vpk` 1.2.161 (`dotnet tool install -g vpk --version 1.2.161`).

## 6. Armadilhas já conhecidas

- **Instalar no computador do Thiago:** as ferramentas Bash e PowerShell do Claude gravam `%LOCALAPPDATA%`, `%APPDATA%` e
  o registro HKCU numa cópia particular. A conferência parece certa e a instalação real não muda. Instalar e abrir só
  pelo painel Terminal do app, com `tools\Instalar-Local.ps1`, que se recusa a instalar com o programa aberto.
- **Botão que abre painel:** ligar com `MenuToggle.Bind`. Abrir no soltar do mouse faz o painel reabrir ao fechar.
- **Pacote de atualização (delta):** a versão anterior vem do `gh release download`. O `vpk download` também enxerga
  rascunhos e já usou uma versão antiga como base.
- **Atualização dentro do programa:** lê `releases/latest/download/`, não a API do GitHub, que limita as consultas sem
  login. Para testar com uma pasta local, use a variável `HEXADRAW_UPDATE_SOURCE`.
- **Novidades na atualização:** `tools\Notas-Versao.ps1` junta as notas das últimas dez versões, nos dois idiomas, e o
  `Publicar-Versao.ps1` as guarda no `releases.win.json` (campo `NotesMarkdown`), que o programa já baixa ao procurar
  atualização. As da própria versão vão dentro do programa; no `.csproj` elas precisam de `WithCulture="false"`, senão o
  `.pt.md` e o `.en.md` viram arquivos de tradução separados.
- **Ícone de janela feita em código:** usar `WindowFit.AppIcon`. Um `BitmapImage` do `.ico` guarda só o quadro de 16
  pixels, e o ícone fica pequeno na barra de tarefas.
- **Medidas das formas no CDX:** foram tiradas do desenho do outro editor. A chave tem largura presa à altura
  (`BraceWidth`); a onda da linha tem raio de metade do negrito; linha com grossura própria vai como seta sem ponta; o
  tracejado das curvas começa um passo antes do lado esquerdo (`DashLead`).
- **Arquivos CDX** podem guardar o caminho local de onde foram salvos: não publicar CDX de terceiros nem os regravados
  pelo outro editor.
- **Símbolos no CDX:** o formato só tem o Windows-1252 e a fonte Symbol (`CdxCompat.BuildSymbolMap`). Caractere novo que
  estiver na Symbol entra no mapa; o resto é apontado por `CdxSymbols` e o desenho não é gravado em CDX. No CDXML só os
  emojis ficam de fora.
- **Endereço de apoio (PayPal):** está em `DonateWindow.Url`, na seção "Apoie o projeto" das duas páginas e no código QR
  `docs/img/apoie-qr.svg`. Se mudar, mudar nos quatro lugares.
- **Search Console:** o arquivo `docs/google63fd4297ef7b7f73.html` e a tag `google-site-verification` em
  `docs/index.html` precisam continuar na página, senão a verificação cai. O endereço certo é o da página, não o do
  repositório.

## 7. O que falta

Para conferir:

- Clique de verdade, no computador do Thiago, nos painéis das ferramentas, na dupla da 1.12.4 e na
  proporção das formas da 1.12.5, e arrastar as pontas da seta curva da 1.12.6: até aqui, só o autoteste, que imita os
  eventos do mouse.
- Painel de símbolos com cliques de verdade: escolher com um texto aberto (corrigido na 1.12.8), e colar no Word um desenho com sol
  ou LED (tem de ir como desenho do HexaDraw).
- Clique duplo de verdade em cima das letras de um texto aberto (o erro do relato de 27/12, corrigido na 1.12.9).
- As novidades na janela de atualização aparecem ao passar da 1.12.6 para a seguinte: conferir nessa hora.
- Atualização automática de ponta a ponta numa instalação real.
- Copiar e colar (Ctrl+C e Ctrl+V) direto entre o HexaDraw e o outro editor.
- No Search Console: enviar o `sitemap.xml` e pedir a indexação de `/hexa-draw/` e `/hexa-draw/en/`. Não se sabe se já
  foi feito. Para ver se entrou, buscar `site:thgdsrbranjos.github.io/hexa-draw`.

Melhorias sugeridas, ainda sem o pedido dele:

- Link para o HexaDraw na página do Catalisa, que o Google já conhece; tópicos no repositório; `lastmod` no sitemap.
- Galeria de vidraria e GIF do Office na página: são de versões anteriores (os prints das janelas são da 1.12.9).
- Assinatura de código: sem certificado, o Windows pode avisar na primeira instalação.

Limites conhecidos do CDX:

- Não existe tripla tracejada nem dupla só com a σ tracejada: os vãos vão como pedaços brancos por cima da ligação e
  aparecem sobre fundo colorido.
- Vidraria e mangueiras não existem no formato.
- O equilíbrio deslocado tem propriedade própria (0x0A34, centésimos), só para a seta menor no centro e meias setas. Com
  ela encostada num lado, ou com setas cheias, vão duas setas simples (`ArrowPath.Pair`).
- O CDXML ainda não leva destaques, fundo de anel, círculo aromático, triângulo nem o preenchimento das formas.
- Triângulo, e chave mais larga que a de costume (só em desenhos antigos), vão para o CDX como curva.
- Um nanotubo girado ou redimensionado depois de colocado não é mais reconhecido para continuar crescendo.
