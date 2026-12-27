<div align="center">

<img src="docs/img/logo.png" width="96" alt="Logo do HexaDraw">

# HexaDraw

**Editor de estruturas químicas para Windows 11, grátis e de código aberto.**

Moléculas, mecanismos, ciclos catalíticos, vidraria de laboratório, nomes IUPAC, 3D e objetos editáveis no Word e no
PowerPoint. Abre e salva arquivos CDX, para trocar desenhos com quem usa outros editores de estruturas.

[**Baixar o HexaDraw**](https://github.com/thgdsrbrANJOS/hexa-draw/releases/latest/download/HexaDraw-win-Setup.exe) ·
[Página do projeto](https://thgdsrbranjos.github.io/hexa-draw/) ·
[Notas de versão](https://github.com/thgdsrbrANJOS/hexa-draw/releases) ·
[English](#english)

![Licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-1a8a4c)
![Windows 11](https://img.shields.io/badge/Windows-11-1a8a4c)
![.NET 10](https://img.shields.io/badge/.NET-10-1a8a4c)
![Português e inglês](https://img.shields.io/badge/idiomas-pt--BR%20%7C%20en-1a8a4c)

<img src="docs/img/janela-claro-pt.png" alt="Janela do HexaDraw com a síntese da aspirina e uma montagem de laboratório">

</div>

## Sumário

- [Destaques](#destaques)
- [Desenho de estruturas](#desenho-de-estruturas)
- [Artigos, aulas e provas](#artigos-aulas-e-provas)
- [Vidraria de laboratório](#vidraria-de-laboratório)
- [Luz e fotoquímica](#luz-e-fotoquímica)
- [Orbitais e resumo gráfico](#orbitais-e-resumo-gráfico)
- [Propriedades e perfil de fármaco](#propriedades-e-perfil-de-fármaco)
- [Documentos, conjuntos e salvamento](#documentos-conjuntos-e-salvamento)
- [3D](#3d)
- [Word, PowerPoint e arquivos CDX](#word-powerpoint-e-arquivos-cdx)
- [Fotos](#fotos)
- [Apoie o projeto](#apoie-o-projeto)
- [Instalar](#instalar)
- [Compilar a partir do código](#compilar-a-partir-do-código)
- [Licenças](#licenças)

## Destaques

| | |
|---|---|
| **Grátis e aberto** | Licença MIT: use, copie e modifique, inclusive em escolas e empresas. |
| **Funciona sem internet** | Desenho, nomes IUPAC, 3D e exportação são locais. O PubChem só é consultado quando você busca. |
| **Arquivos CDX** | Salva em CDX por padrão e abre arquivos `.cdx` de outros editores de estruturas. |
| **Word e PowerPoint** | Cola em vetor; com clique duplo, o desenho volta ao HexaDraw para editar. |
| **Nomes em inglês** | A nomenclatura segue a IUPAC/CAS, como nas publicações, mesmo com a interface em português. |
| **Atualização fácil** | O programa avisa quando há versão nova; um clique baixa só o que mudou. |
| **Vários documentos num arquivo** | Conjuntos `.hxd`: uma coluna à esquerda com as prévias, abas coloridas e tudo salvo de uma vez. |
| **Claro e escuro** | Temas claro e escuro, interface em português e inglês. |

## Desenho de estruturas

- Ligações simples, duplas, triplas, cunhas, tracejadas (também na dupla e na tripla), onduladas, dativas e de Haworth; anéis, cadeias, cargas,
  radicais, pares de elétrons e destaques.
- Equilíbrio deslocado para os produtos ou para os reagentes, com a seta menor no centro ou encostada num dos lados.
- Encaixe de ângulo, guias inteligentes e setas do teclado para mover a seleção bem de leve (Shift para passos maiores).
- **Tabela periódica completa** num clique, com os 118 elementos.
- **Otimizar 2D** (Ctrl+Shift+K): arruma comprimentos, ângulos, anéis e metais com anéis hápticos.
- **Nome IUPAC local**: botão direito › Nomear. Cadeias, anéis, ésteres, amidas, nitrilas, substituintes e nomes
  consagrados, sem consultar a internet.
- **Isótopos** de todos os elementos, com a massa certa, e **R/S e E/Z** pelas regras CIP, no painel, no nome e no desenho.
- **Coordenação η², η³ e η⁴** de duplas, triplas, alilas e dienos, com modelos prontos.
- **Imprimir** (Ctrl+P), **procurar no desenho** (Ctrl+F) e **ajuda** (F1).
- Busca por nome em inglês, CAS ou SMILES; leitor de SMILES próprio, com desenho 2D automático.
- Biblioteca de modelos: aromáticos, açúcares, aminoácidos, nucleotídeos, metalocenos, nanomateriais (grafeno, fulerenos e
  nanotubos, que crescem a cada clique), geometrias de coordenação e
  geometrias VSEPR (de CO₂ a IF₇), sem nada sobreposto (o autoteste confere).

## Artigos, aulas e provas

<table>
<tr>
<td width="50%"><img src="docs/img/r-variaveis.png" alt="7-azaindol com R1, R2 e R3 de posição variável"></td>
<td>

### Substituintes de posição variável

Botão direito numa ligação de anel › **Substituinte de posição variável (R)**. A ligação cruza o meio da ligação do anel,
que fica cortada por trás, e o R fica afastado da linha, como nas tabelas de escopo dos artigos de síntese. O 3D fica
desligado para essas estruturas, porque a posição do grupo não é definida.

</td>
</tr>
<tr>
<td><img src="docs/img/ciclo-catalitico.png" alt="Ciclo catalítico do paládio"></td>
<td>

### Ciclos catalíticos

Desenhe um círculo, ponha as espécies sobre a linha (moléculas ou caixas de texto) e escolha **Converter em ciclo
catalítico**. As setas seguem o círculo, param antes de cada espécie e continuam editáveis.

</td>
</tr>
<tr>
<td><img src="docs/img/colchetes.png" alt="Colchetes de estado de transição e de polímero"></td>
<td>

### Colchetes, texto e abreviações

- Colchetes e parênteses ajustáveis, com **n** embaixo para polímeros e **‡** em cima para estados de transição.
- Ferramenta **T** com barra de formatação: fonte, tamanho, alinhamento, negrito, itálico, sublinhado, índices, cor e
  fórmula química automática (CH2Cl2 vira CH₂Cl₂).
- Abreviações como Bn, Ph, OMe, CO2Et, Ts e Boc ficam abreviadas no desenho e viram a estrutura completa no 3D e nas
  propriedades. Rótulos que não podem virar estrutura (R, Ar, X) explicam o motivo.
- **Converter texto em estrutura** e **Expandir abreviação** transformam até complexos como `[Cp*RhCl2]2`.

</td>
</tr>
</table>

## Vidraria de laboratório

Mais de 170 peças desenhadas do zero, com pontos de conexão: o cone esmerilhado entra na boca, o balão assenta na placa,
as mangueiras se ligam sozinhas às saídas de água. Linha de Schlenk, borbulhador, funis com equalização de pressão,
suporte universal com garras e argolas, macaco ajustável, líquidos e vidros coloridos.

<p align="center">
<img src="docs/img/exemplo-montagem.png" width="49%" alt="Montagem com balão de três bocas, condensador e funil de adição">
<img src="docs/img/sinteses-atmosfera-inerte.png" width="49%" alt="Montagens em atmosfera inerte com linha de Schlenk">
</p>

## Luz e fotoquímica

Lâmpadas, LEDs, laser, sol, fotorreatores, filtros e lentes. O botão direito escolhe o comprimento de onda ou a cor, a
intensidade, o caminho da luz e o rótulo. Os tubos entram na estante com LEDs, os frascos assentam na base e a lâmpada
de imersão entra na boca do balão. O botão de símbolos traz letras gregas, matemática, setas, sol, lâmpadas e LEDs
coloridos para os textos, também pela cor do comprimento de onda (200 a 1100 nm); os que o formato CDX não tem são avisados ao salvar.

<p align="center"><img src="docs/img/fotoquimica.png" width="80%" alt="Peças de luz e fotoquímica encaixadas na vidraria"></p>

## Orbitais e resumo gráfico

Orbitais s, p, d, híbridos (sp, sp², sp³) e moleculares, com as fases em duas cores. Para o resumo gráfico: vírus,
bactérias, ribossomo, plasmídeo, membrana, DNA, anticorpo, receptor, camundongos, comprimidos, cápsulas, seringas e bolsa
de soro.

<p align="center"><img src="docs/img/orbitais-bioquimica.png" alt="Orbitais e peças de bioquímica"></p>

## Propriedades e perfil de fármaco

O painel direito mostra fórmula, massa molar, massa exata e análise elementar, e mais:

- **Elétrons de valência do metal** (a regra dos 18), estado de oxidação e configuração d, pelo método iônico, com ligantes
  em ponte e anéis η²–η⁷.
- **Perfil de fármaco sem internet:** logP e refratividade molar (Wildman–Crippen), área polar tPSA (Ertl), doadores e
  aceptores de hidrogênio, ligações que giram, e as regras de Lipinski e de Veber.
- **Copiar para o [Veenna Core](https://thgdsrbranjos.github.io/veenna-core-releases/)**, do mesmo autor, para prever ADMET
  com o ADMET-AI. A molécula vai pela área de transferência; o HexaDraw não envia nada pela rede.

## Documentos, conjuntos e salvamento

Cada desenho abre na sua janela, com uma aba em cima. As abas podem ser arrastadas para mudar a ordem e pintadas com
um tom pastel pelo botão direito — a cor vai junto no arquivo `.hxd`.

<p align="center">
<img src="docs/img/conjunto-claro-pt.png" alt="Conjunto de quatro documentos num arquivo .hxd, com a coluna de prévias à esquerda">
</p>

- **Conjunto de documentos:** vários desenhos num arquivo `.hxd` só, como uma pasta de trabalho. Cada conjunto é uma
  aba só, com o nome do arquivo: a troca entre os documentos é na coluna da esquerda, que mostra uma prévia de cada um.
  Salvar grava todos de uma vez. O botão **Conjunto** reúne os documentos abertos, acrescenta outros ou desfaz o
  conjunto. A coluna abre e fecha pelo chevron; num desenho solto ela mostra só esse desenho, e o conjunto começa
  quando você clica em **Novo documento**. Conjunto só existe em `.hxd`: ao salvar em CDX ou CDXML, o programa oferece
  um arquivo para cada documento ou o conjunto inteiro em `.hxd`.
- **Cada documento é uma peça:** na coluna, o cartão seleciona o documento inteiro para copiar e colar em outro
  conjunto ou numa aba nova (Ctrl+C e Ctrl+V), arrastar para mudar a ordem, renomear, pintar e **excluir do conjunto** —
  quem sai continua nos desenhos recentes. Fechar um documento do conjunto pergunta se é para fechar o conjunto inteiro
  ou só tirar aquele documento, e cancelar não mexe em nada.
- **Arrastar como num painel de slides:** enquanto você arrasta, a prévia do desenho acompanha o mouse e uma linha
  mostra o vão onde ele vai entrar — antes do primeiro cartão, entre dois quaisquer ou depois do último. Arrastar a
  **aba de um desenho solto** para a coluna (ou soltá-la em cima da aba do conjunto) põe esse desenho dentro do
  conjunto; arrastar o cartão de volta para as abas o tira de lá. Dois desenhos soltos viram um conjunto do mesmo jeito.
- **Renomear com clique duplo na aba**, para desenhos, documentos salvos e conjuntos; quando o arquivo já existe, ele é
  renomeado junto na pasta. **Ctrl+D** duplica o que está selecionado.
- **Formatos de arquivo:** `.hxd` (o do HexaDraw, que guarda tudo), **CDXML** (o CDX em XML, formato dos editores
  atuais), CDX, MOL/SDF e SMILES. O duplo clique num `.hxd` abre no HexaDraw, com ícone próprio de documento. Um CDXML
  salvo aqui leva o documento inteiro dentro de um comentário, então volta com vidraria, molduras e estilos, e continua
  sendo um CDXML comum para os outros programas.
- **Confirmação antes de sair:** fechar a janela pergunta se você quer mesmo sair, e cancelar — inclusive no "Salvar?" —
  mantém tudo aberto.
- **Desenho que mora no Word:** o objeto aberto a partir do Word ou do PowerPoint abre numa aba **Word — nome do
  arquivo**, com um selo "salvo direto no Word" na janela, para ninguém procurar um arquivo que não existe.
- **Salvamento automático:** o interruptor na barra de título salva cada alteração no arquivo, como no Office. Vale só
  enquanto o programa está aberto; ao abrir de novo, começa desligado.
- **Coluna de formatação recolhível:** o botão **Formatação** devolve o espaço ao desenho; ao abrir um conjunto com
  vários documentos, ela recolhe sozinha.
- **Manter aberto em segundo plano** (opcional, nas Configurações): fechar a janela deixa o HexaDraw carregado ao lado
  do relógio, sem documento aberto, e abrir um arquivo depois é instantâneo — sempre na mesma cópia do programa.

## 3D

Renderização própria com esferas e cilindros exatos, sombras suaves, oclusão ambiente e contorno. Bolas e varetas,
varetas, volumes e arame. Campo de força embutido (UFF) e cálculo opcional com xTB (GFN2 e GFN1) e PM7. Exporta MOL2, XYZ e PDBQT
(AutoDock e Vina).

<p align="center">
<img src="docs/img/janela-3d-light.png" width="49%" alt="Janela 3D com a aspirina">
<img src="docs/img/3d-cafeina-volumes.png" width="49%" alt="Cafeína em volumes">
</p>

## Word, PowerPoint e arquivos CDX

- **Copiar para o Word** (Ctrl+C) e colar no Word ou no PowerPoint: vai em vetor (EMF), nítido em qualquer zoom.
- **Clique duplo** no objeto abre o HexaDraw na frente do Word; cada mudança volta ao documento na hora.
- **Salvar em CDX** é o padrão (dá para trocar para `.hxd` em Configurações). O HexaDraw guarda o desenho completo dentro
  do CDX, então reabre caixas de texto, colchetes e vidraria como estavam, e os outros programas leem as estruturas.
- Desenhos CDX colados no Word por outros editores de estruturas também abrem no HexaDraw com clique duplo.

<p align="center"><img src="docs/img/office.gif" alt="Copiar, colar no Word, editar com clique duplo e levar ao PowerPoint"></p>

## Fotos

<p align="center">
<img src="docs/img/janela-escuro-pt.png" width="49%" alt="Tema escuro em português">
<img src="docs/img/janela-claro-en.png" width="49%" alt="Tema claro em inglês">
<img src="docs/img/conjunto-escuro-pt.png" width="49%" alt="Conjunto de documentos no tema escuro">
<img src="docs/img/modelos-light.png" width="49%" alt="Biblioteca de modelos">
<img src="docs/img/vidraria-galeria-light.png" width="49%" alt="Galeria de vidraria">
<img src="docs/img/janela-3d-light.png" width="49%" alt="Janela 3D com a aspirina">
</p>

## Apoie o projeto

O HexaDraw é gratuito, de código aberto e sem anúncio, sem conta e sem cobrança — e continua assim para quem não puder
apoiar. Quem puder ajuda a pagar o tempo de desenvolvimento e, um dia, a assinatura digital que tira o aviso do Windows
na instalação.

- No programa: o **botão com o coração** na barra de título (e outro na janela Sobre) abre a janela de apoio, com um
  código QR e o botão **Doe pelo PayPal**, em reais, além de "Copiar o endereço".
- O código QR é desenhado pelo próprio HexaDraw a partir da norma ISO/IEC 18004: sem pacote de terceiros, sem imagem
  pronta e sem internet.
- O pagamento acontece no site do PayPal, sob os termos dele. O HexaDraw não pede, não recebe e não guarda nenhum dado
  seu, e nada no programa muda depois de uma doação: não há versão paga, recurso trancado nem propaganda.
- Também ajuda muito, e não custa nada: [relatar um problema](https://github.com/thgdsrbrANJOS/hexa-draw/issues),
  sugerir o que falta, ou mostrar o programa para quem desenha estruturas.

## Instalar

1. Baixe o [HexaDraw-win-Setup.exe](https://github.com/thgdsrbrANJOS/hexa-draw/releases/latest/download/HexaDraw-win-Setup.exe).
2. Abra o instalador: ele instala em segundos, sem senha de administrador, e cria o atalho no menu Iniciar.
3. Se o Windows avisar "O Windows protegeu o computador", clique em **Mais informações › Executar assim mesmo** (o
   programa ainda não tem assinatura digital paga).
4. Quando há versão nova, o programa avisa: clique em Baixar e ela entra quando você reinicia. Dá para desligar em Configurações.

Requer Windows 11 de 64 bits (funciona no Windows 10 atualizado).

## Compilar a partir do código

Requer o SDK do .NET 10 no Windows.

```powershell
dotnet build src\HexaDraw -c Debug
dotnet run --project src\HexaDraw
```

Autoteste (gera prints e um relatório): `HexaDraw.exe --selftest <pasta>`.
Bateria completa: `tools\Testar.ps1`. Publicar uma versão: `tools\Publicar-Versao.ps1 -Publicar`.

Para continuar o desenvolvimento, comece pelo [CONTINUAR.md](CONTINUAR.md).

## Licenças

O HexaDraw usa a licença MIT ([LICENSE](LICENSE)). Os componentes de terceiros e os métodos publicados estão em
[licenses/THIRD-PARTY-NOTICES.txt](licenses/THIRD-PARTY-NOTICES.txt) e na
[página de licenças](https://thgdsrbranjos.github.io/hexa-draw/legal/licencas.html).

Desenvolvido por **Thiago Anjos**. Microsoft, Windows, Word e PowerPoint são marcas da Microsoft; o HexaDraw não tem
relação com a Microsoft.

---

## English

**HexaDraw** is a free, open-source chemical structure editor for Windows 11 (MIT license).

- Molecules, reactions, mechanisms and **catalytic cycles** (draw a circle, place the species on it, and convert it into
  curved arrows).
- **Variable-position substituents** (R across a ring bond, with the crossed bond cut behind it).
- Local **IUPAC naming**, SMILES reader with automatic 2D layout, **2D cleanup**, full periodic table, isotopes, R/S and E/Z.
- **η², η³ and η⁴ coordination** of alkenes, alkynes, allyls and dienes; MOL V3000; print, find and help.
- **Rich text** tool with a formatting bar, chemical formula subscripts, brackets for polymers and transition states.
- **Abbreviations** (Bn, OMe, Boc…) that stay abbreviated in 2D and expand in 3D; text to structure, even `[Cp*RhCl2]2`.
- More than 90 pieces of **lab glassware**, plus orbitals and biochemistry clip art for graphical abstracts.
- **3D viewer** with its own renderer, built-in force field and optional xTB (GFN2 and GFN1) and PM7.
- **Metal electron count** (the 18-electron rule), oxidation state and d configuration; **offline drug profile**: logP,
  tPSA, H donors and acceptors, rotatable bonds, Lipinski and Veber.
- **Document sets**: several drawings in one `.hxd` file, with previews in a left-hand column, draggable and colourable
  tabs, rename with a double click, copy and paste whole documents, and AutoSave.
- **CDXML** files that keep the whole HexaDraw document inside, while staying ordinary CDXML for other programs.
- **Runs in the background** by the clock (optional), opens files in the copy already running, and asks before quitting.
- **Support the project**: a heart button opens a window with a QR code drawn by HexaDraw itself and a PayPal button.
  Everything stays free and open source either way.
- **Vector PDF, SVG and EMF** export; document styles for ACS 1996, RSC, Nature, Wiley and theses.
- **CDX files**: saves CDX by default and opens `.cdx` files from other structure editors.
- **Word and PowerPoint** objects you edit with a double-click.
- Portuguese and English interface, light and dark themes, automatic updates. Chemical names are always in English.

Download: https://thgdsrbranjos.github.io/hexa-draw/en/
