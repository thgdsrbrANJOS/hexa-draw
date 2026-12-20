# Hexa Draw: planejamento

> Nome escolhido: **Hexa Draw** (logo: hexágono com "HD" no centro). Versão atual: 1.0.0.
> Nada foi publicado no GitHub.

## 0. Decisões tomadas (2026-12-19)

- **Nomenclatura sempre em inglês.** Nomes IUPAC/CAS, buscas e interpretação de nomes são sempre em inglês, mesmo com a interface em português. Com isso, a camada de tradução de nomes em português (antiga seção 4.1) sai do plano.
- **Número CAS** (ex.: 50-78-2): o app reconhece o formato e confere o dígito verificador. Serve para desenhar a molécula e para abrir os detalhes do PubChem no navegador embutido.
- **Busca no PubChem para desenhar:** por nome em inglês, CAS, SMILES ou InChI. A molécula chega com coordenadas 2D.
- **Navegador embutido (WebView2)** mostra a página do composto no PubChem, dentro do app.
- **Pré-carregamento é prioridade permanente.** O app abre com uma tela de abertura que prepara tudo (telas, painéis, menus, navegador), no estilo do Veenna Core, para que cada clique abra na hora. Toda função nova precisa entrar nesse pré-carregamento (interface `IPreloadable`).
- **Barra de título estilo Word:** mais alta, ocupando a largura toda, numa faixa verde, com logo, acesso rápido (salvar, desfazer, refazer), nome do documento, busca no centro, tema, idioma e os botões da janela. Ao maximizar, a janela cabe exatamente na área útil (correção do Veenna Core com `WM_GETMINMAXINFO`).
- **Paleta inspirada no ChemDraw (verde), reimaginada:** a maior parte é branca (claro) ou escura (escuro), e o verde fica num meio-termo: faixa do título, botão principal, ferramenta ativa, abas e selos.
- **Interface em WPF**, em vez de WinUI 3. É a base já testada no RESONANT e no Veenna Core: a correção de maximizar, a tela de abertura com pré-carregamento e o WebView2 já funcionam nela. O visual Fluent do Windows 11 (cantos arredondados, menus, barras de rolagem, caixas de mensagem) é feito com estilos próprios em `Theme/Styles.xaml`, sem a biblioteca WPF-UI, para não depender de terceiros. O OLE com o Word também fica mais simples no WPF.

---

## 1. Ideias de nome

| Nome | Ideia | Observação |
|---|---|---|
| **Ligare** | Do latim *ligare*, "ligar". É de onde vem a palavra "ligação" | Curto e funciona igual em PT e EN. **É o que eu recomendo** |
| **Molde** | Mol + de, e "molde" em português | Simpático, mas pouco claro em inglês |
| **Valence Studio** | Valência | Termo comum; difícil de achar em buscas |
| **Hexa Draw** | O hexágono do benzeno | Marca visual fácil (ícone hexagonal) |
| **Orbital** | Orbitais | Muito usado por outros produtos |
| **OpenStruct** | Estrutura aberta | Deixa claro que é código aberto, mas soa técnico |

Antes de fechar o nome, falta conferir: repositório livre no GitHub, domínio, ausência de marca registrada (INPI/USPTO) e de software químico com nome parecido. Por exemplo, "Kekulé" fica de fora porque já existe a biblioteca *Kekule.js*.

---

## 2. Funções do ChemDraw (levantamento)

Lista feita a partir das edições Prime, Professional e Suite atuais (hoje da Revvity, antes PerkinElmer/CambridgeSoft). **P** = prioridade para o nosso app (1 = primeira versão, 2 = depois, 3 = futuro).

### 2.1 Desenho
| Função | P |
|---|---|
| Ligações: simples, dupla (centrada, à esquerda, à direita), tripla, cunha cheia, cunha tracejada, ondulada, em negrito, dativa, aromática (círculo), parcial/tracejada | 1 |
| Cadeia em zigue-zague arrastando o mouse, com contador de carbonos | 1 |
| Anéis prontos: C3 a C8, benzeno, ciclo-hexano em cadeira, ciclopentadieno | 1 |
| Rótulos de átomo com formatação automática (CH3 vira CH₃, subscritos, cargas), atalhos de teclado (o, n, s, c...) | 1 |
| Cargas, radicais, pares de elétrons, números de isótopo | 1 |
| Setas de reação: simples, equilíbrio, retrossíntese, ressonância, "sem reação", com texto acima e abaixo | 1 |
| Setas curvas de mecanismo (1 e 2 elétrons) com pontos de ancoragem | 1 |
| Colchetes, parênteses, polímeros (n), carga do complexo | 2 |
| Orbitais (s, p, d, híbridos), formas, caixas, tabelas | 2 |
| Modelos (templates): aminoácidos, açúcares, nucleotídeos, vidraria de laboratório (clipart), conformações, estereocentros | 2 |
| Placa de CCD (TLC) e cromatografia | 3 |
| Biopolímeros (peptídeos, DNA, HELM) | 3 |

### 2.2 Edição e organização
| Função | P |
|---|---|
| Selecionar com retângulo ou laço, mover, girar, espelhar, redimensionar | 1 |
| Desfazer e refazer ilimitados | 1 |
| Alinhar, distribuir, agrupar, trazer para frente e enviar para trás | 1 |
| **Clean Structure**: corrige ângulos e comprimentos de ligação | 1 |
| **Check Structure**: destaca em vermelho valências impossíveis | 1 |
| Cores, espessuras e fontes por objeto | 2 |
| Documento com várias páginas, grade, réguas, guias | 2 |
| Numeração automática de compostos (**1**, **2a**...) num esquema | 2 |

### 2.3 Química e análise
| Função | P |
|---|---|
| Fórmula molecular, massa molar, massa exata, m/z, análise elementar (%C, %H...) | 1 |
| **Nome para estrutura** e **estrutura para nome** (ver seção 4) | 1 |
| Estereoquímica: mostrar R/S e E/Z (regras CIP) | 2 |
| Propriedades: logP, tPSA, doadores e aceptores de H, regra de Lipinski | 2 |
| Previsão de RMN de ¹H e ¹³C | 3 |
| Fragmentação em espectrometria de massas | 3 |
| Mapeamento atômico em reações, balanço de reação | 3 |
| Visualização 3D (o equivalente ao Chem3D) | 3 |

### 2.4 Integração e arquivos
| Função | P |
|---|---|
| **Copiar e colar no Word e editar com clique duplo (OLE)** | **1 (é a função principal)** |
| Abrir arquivos .cdx e .cdxml do ChemDraw, para aproveitar os desenhos antigos | 1 |
| MOL, SDF, SMILES, InChI e InChIKey (importar e exportar) | 1 |
| Exportar PNG, SVG, EMF e PDF em alta resolução | 1 |
| Colar SMILES ou nome direto no canvas, que vira estrutura | 1 |
| RXN, RDF e CML | 2 |
| Buscar no PubChem (opcional, online) | 2 |
| Suplemento para Excel e tabelas de compostos | 3 |

### 2.5 Estilos de documento (modelos de revista)
O ChemDraw traz "Document Settings" prontos, como *ACS Document 1996*, *RSC*, *Wiley* e *Nature*. No nosso app, isso vira o menu **Estilo**, aplicado ao documento todo ou só à seleção (ver seção 5).

---

## 3. Copiar e colar no Word com edição por clique duplo

É o ponto mais técnico do projeto. O Word não "conhece" o app: ele conversa com qualquer programa que siga o padrão **OLE / COM** do Windows. O ChemDraw faz exatamente isso.

### Como funciona
1. **Ao copiar**, o app coloca vários formatos na área de transferência ao mesmo tempo:
   - `Embed Source` e `Object Descriptor`: avisam ao Word que aquilo é um **objeto incorporado** do nosso app;
   - `CF_ENHMETAFILE` (EMF, vetorial): a imagem que o Word mostra e imprime, mesmo em computadores sem o app;
   - PNG: para programas que não aceitam vetor;
   - os formatos de texto `MDLCT`/Molfile, `SMILES` e CDXML, para que outros programas químicos (inclusive o próprio ChemDraw) entendam a colagem.
2. **O Word guarda dentro do .docx** um `oleObject.bin` com os dados nativos da molécula (o nosso formato, baseado em XML) e a imagem EMF.
3. **No clique duplo**, o Word procura no Registro o identificador (CLSID) do objeto e inicia o app com o parâmetro `-Embedding`. O app abre uma janela de edição com o desenho. Ao salvar ou fechar, ele devolve os dados e uma imagem EMF nova, e o Word atualiza a figura.

### O que é preciso implementar
- Um **servidor COM local** (o próprio .exe) com as interfaces `IOleObject`, `IDataObject` e `IPersistStorage`, registrado com `CoRegisterClassObject`;
- As chaves de Registro (`CLSID`, `ProgID` como `Ligare.Document.1`, `LocalServer32`, `Insertable`), gravadas pelo instalador. Por causa do `Insertable`, o app também aparece em **Inserir > Objeto** no Word;
- Funciona no Word, PowerPoint, Excel, OneNote e LibreOffice (que também suporta OLE no Windows).

> Isso se faz em C#/.NET com interoperabilidade COM, sem depender da Microsoft. O Office na web e o Word para Mac não suportam OLE, então lá aparece só a imagem. O ChemDraw tem a mesma limitação.

---

## 4. Nome para estrutura e estrutura para nome

### 4.1 Nome para estrutura (o problema resolvido)
- Usaremos o **OPSIN** (Universidade de Cambridge, licença MIT). Ele lê nomes IUPAC, nomes CAS e muitos nomes triviais ("aspirin", "caffeine") e devolve a estrutura.
- Roda **offline**, dentro do app: o OPSIN é Java, mas dá para convertê-lo em biblioteca .NET com o **IKVM**, sem exigir Java instalado.
- **Idioma:** nomes sempre em inglês, como o OPSIN e o PubChem esperam (decisão de 2026-12-19). Não haverá tradução de nomes para o português.
- **Na versão 1.0**, antes do OPSIN, a busca por nome usa o PubChem (só quando o usuário pede).
- Quando o nome não for reconhecido offline, o app oferece consultar o **PubChem**. Só depois que o usuário confirma, porque isso envia dados pela internet.

### 4.2 Estrutura para nome (o problema difícil)
Não existe gerador de nomes IUPAC completo e de código aberto. O do ChemDraw é proprietário. A proposta combina três camadas:

1. **Consulta local e online.** Calculamos o InChIKey da estrutura e buscamos no PubChem, que tem cerca de 120 milhões de compostos com nome IUPAC. Funciona para tudo que já é conhecido. É opcional e avisado na política de privacidade.
2. **Gerador próprio baseado em regras**, construído aos poucos: cadeias, ramificações, grupos funcionais principais, anéis simples e benzenos substituídos, estereodescritores. Isso cobre a maior parte do que se desenha em artigos de química orgânica.
3. **Verificação de ida e volta (o diferencial).** Todo nome gerado é lido de novo pelo OPSIN, e comparamos o InChI da molécula desenhada com o do nome. Se forem iguais, o nome aparece com um selo **✓ verificado**. Se não, aparece **⚠ não verificado** e o app sugere a consulta online. Assim o app nunca mostra um nome errado como se fosse certo.

Uma opção futura é um modelo de IA para tradução de nomes (como o **STOUT**, de código aberto) para os casos que as regras não cobrem, sempre passando pela mesma verificação.

Os nomes saem sempre em inglês.

---

## 5. Estilos de revista

Os valores abaixo são os do *ACS Document 1996*, padrão exigido pelas revistas da ACS (JACS, J. Org. Chem., Org. Lett....):

| Parâmetro | ACS 1996 |
|---|---|
| Comprimento de ligação | 14,4 pt (0,508 cm) |
| Espaçamento da ligação dupla | 18% do comprimento |
| Espessura da linha | 0,6 pt |
| Espessura em negrito / cunha | 2,0 pt |
| Margem do rótulo | 1,6 pt |
| Espaçamento do tracejado | 2,5 pt |
| Ângulo da cadeia | 120° |
| Fonte | Arial (ou Helvetica), 10 pt |

Outros estilos previstos, cada um em seu próprio arquivo JSON (`styles/*.json`), para que qualquer pessoa possa contribuir com novos:
- **ACS 1996** (padrão);
- **RSC** (Royal Society of Chemistry);
- **Wiley / Angewandte Chemie**;
- **Elsevier**;
- **Nature / Springer Nature**;
- **Thieme** (Synthesis, Synlett);
- **Apresentação** (linhas mais grossas para slides).

> Os valores de ACS vêm das instruções aos autores da ACS. Os das outras editoras precisam ser conferidos nas instruções de cada revista antes da implementação.

Também haverá um botão **"Preparar para submissão"** que aplica o estilo, confere a fonte, exporta em TIFF ou EPS a 600 dpi e avisa se alguma estrutura tem erro de valência.

---

## 6. Arquitetura proposta

| Camada | Tecnologia | Por quê |
|---|---|---|
| Interface | **C# + .NET 10 + WPF**, com estilos Fluent próprios (decisão de 2026-12-19; antes era WinUI 3) | Visual do Windows 11 (cantos arredondados, sombras, menus e mensagens próprios), base já testada no RESONANT e no Veenna Core |
| Canvas de desenho | **DrawingVisual do WPF** | Desenho vetorial com exportação para PNG, XPS/PDF e EMF |
| Navegador embutido | **WebView2** | Página do PubChem dentro do app, aquecido na abertura |
| Núcleo químico | **RDKit** (licença BSD), pela API C | SMILES, InChI, valência, aromaticidade, CIP, propriedades e limpeza 2D |
| Nome para estrutura | **OPSIN** (MIT) via IKVM | Offline |
| InChI | Biblioteca oficial da IUPAC/InChI Trust | Padrão |
| OLE / Word | Servidor COM local em C# | Seção 3 |
| Instalador e atualização | **Velopack** (MIT) | Gera o instalador .exe e busca atualizações automaticamente nos **GitHub Releases**, com atualização delta (baixa só o que mudou) |
| Idiomas | Arquivos `.resw` em pt-BR e en-US | Segue o idioma do Windows, com troca manual nas Configurações |
| Política de privacidade e termos | Páginas Markdown/HTML em `docs/legal/` publicadas pelo **GitHub Pages**, em PT e EN, também acessíveis dentro do app | Seção 8 |
| Licença do código | **MIT** | Compatível com RDKit, OPSIN e Velopack. Open Babel fica de fora, porque a licença GPL obrigaria o projeto inteiro a ser GPL |

### Por que C# e não outra linguagem
| Opção | Vantagens | Desvantagens |
|---|---|---|
| **C# + WinUI 3** (recomendada) | Visual 100% nativo do Windows 11; COM/OLE bem suportado; bom desempenho; instalador e atualização simples | Só Windows |
| C# + WPF + biblioteca **WPF-UI** | Mais madura, mais exemplos de OLE e de canvas; visual Fluent muito próximo do Windows 11 | O efeito Mica e as animações são imitados, não nativos |
| C++ + Qt | Rápido e multiplataforma | Visual do Windows 11 imitado; desenvolvimento bem mais lento |
| Electron / Tauri (JS/TS) | Interface web fácil | OLE com o Word fica muito difícil; app pesado (Electron); visual não nativo |
| Python + Qt | Prototipagem rápida, RDKit nativo | Instalador grande, lento para desenhar, OLE frágil |

**Versão do .NET:** usar o **.NET 10** (LTS, suporte até 2028), e não o .NET 8, cujo suporte terminou em novembro de 2026.
**OLE:** começar em C# com `ComWrappers`. Se aparecerem problemas de compatibilidade com o Word, isolar só essa parte num módulo pequeno em C++.

### Estrutura de pastas (prevista)
```
chem-editor/
├─ src/
│  ├─ App/              (interface WinUI 3)
│  ├─ Core/             (modelo da molécula, desfazer/refazer, estilos)
│  ├─ Chemistry/        (RDKit, OPSIN, nomenclatura)
│  ├─ Rendering/        (Win2D, EMF, SVG, PDF)
│  ├─ Ole/              (servidor COM para Word)
│  └─ Formats/          (CDX, CDXML, MOL, SMILES...)
├─ styles/              (ACS.json, RSC.json...)
├─ docs/                (planejamento, legal/ PT e EN)
├─ installer/           (Velopack)
├─ tests/
└─ .github/workflows/   (compila e publica Releases)
```

### Atualizações automáticas pelo GitHub
1. Ao criar uma tag `v1.2.0`, o GitHub Actions compila, assina (opcional) e publica o Release com os pacotes do Velopack.
2. Ao abrir, o app consulta discretamente o Release mais recente. Se houver versão nova, mostra uma notificação "Atualização disponível", baixa em segundo plano e aplica ao reiniciar.
3. Nas Configurações, o usuário escolhe entre atualizar automaticamente, só avisar, ou nunca, e entre os canais Estável e Beta.

> **Assinatura de código:** sem certificado, o Windows SmartScreen mostra um aviso na primeira instalação. Para projetos de código aberto existem opções gratuitas, como a SignPath Foundation. Vale decidir isso antes do lançamento.

---

## 7. Layout da interface

O protótipo navegável está em [`docs/mockup/index.html`](mockup/index.html). Ele tem tema claro e escuro e troca de idioma PT/EN.

```
┌──────────────────────────────────────────────────────────────────────┐
│ ⬡ Ligare   Arquivo Editar Exibir Estrutura Estilo Ajuda   🔍  ─ ☐ ✕ │ ← barra de título com Mica
├──────────────────────────────────────────────────────────────────────┤
│ [Novo][Abrir][Salvar] │ ↶ ↷ │ [Copiar p/ Word] │ Limpar  Verificar │ │ ← CommandBar
│                                 Estilo: [ACS 1996 ▾]   ☀/☾  PT/EN    │
├────┬────────────────────────────────────────────┬────────────────────┤
│ ⬚  │  Esquema 1 ×  │ Aspirina ×  │ +           │ PROPRIEDADES       │
│ ／ │                                            │ Nome  ✓ verificado │
│ ═  │                                            │ ácido 2-acetoxi... │
│ ≡  │            (canvas branco = página)        │ Fórmula C₉H₈O₄     │
│ ◢  │                                            │ MM 180,16 g/mol    │
│ ⋰  │                                            │ SMILES  [copiar]   │
│ ⬡  │                                            │ ────────────────── │
│ A  │                                            │ NOME ⇄ ESTRUTURA   │
│ →  │                                            │ [ digite um nome ] │
│ ⌒  │                                            │ [Gerar estrutura]  │
│ ⊕  │                                            │                    │
├────┴────────────────────────────────────────────┴────────────────────┤
│ Ligação simples · 1 molécula selecionada · 100%   ━━●━━   ACS 1996   │ ← barra de status
└──────────────────────────────────────────────────────────────────────┘
```

Princípios do layout:
- **Caixa de ferramentas à esquerda**, vertical, com submenus nos ícones que têm variações (a ligação abre dupla, tripla, cunha...), como no ChemDraw, mas com ícones Fluent e dicas de atalho.
- **Painel direito recolhível**, com propriedades ao vivo da seleção e a ferramenta Nome ⇄ Estrutura sempre à mão.
- **Abas de documento** no estilo do Bloco de Notas do Windows 11.
- **Canvas como "página"** com sombra suave, sempre branco (é o que vai para a revista), mesmo no tema escuro.
- **Paleta de comandos** (Ctrl+K): digite "benzeno", "ACS" ou "exportar SVG" e execute.
- **Colar inteligente:** colar um texto (SMILES, InChI ou nome) no canvas desenha a molécula.

---

## 8. Política de privacidade e termos de uso (diretrizes)

- O app funciona **100% offline** e **não coleta telemetria**.
- As únicas conexões de rede são: (a) a verificação de atualizações no GitHub, que pode ser desligada; (b) a consulta ao PubChem, opcional e só com confirmação, que envia a estrutura ou o nome pesquisado ao NCBI (EUA).
- Termos de uso: licença MIT, software fornecido "como está", sem garantia da exatidão de nomes ou propriedades calculadas, marcas citadas (ChemDraw, Word) pertencem aos seus donos e não há afiliação com a Revvity.
- Textos em PT e EN, adequados à LGPD e ao GDPR (mesmo sem coletar dados, convém dizer isso explicitamente).

---

## 9. Etapas sugeridas

| Fase | Entrega |
|---|---|
| **0, protótipo** | Janela WinUI 3 com Mica, canvas, ligações e anéis, desfazer, tema claro/escuro, PT/EN |
| **1, MVP** | Ferramentas de desenho da prioridade 1, estilo ACS, fórmula e massa, SMILES/MOL, **OLE com o Word**, exportação PNG/SVG/EMF |
| **2** | Abrir .cdx/.cdxml, nome para estrutura (OPSIN e tradução PT), Clean e Check, setas de mecanismo, instalador e atualização automática, páginas legais |
| **3** | Estrutura para nome (PubChem, regras e verificação), R/S e E/Z, mais estilos de revista, modelos |
| **4** | Propriedades avançadas, RMN, 3D, Excel |

---

## 10. Decisões pendentes
1. **Nome do app.**
2. Interface em **WinUI 3** (só Windows 10/11, visual mais fiel ao Windows 11) ou multiplataforma (Avalonia: roda no Mac e no Linux, mas o visual do Windows 11 fica imitado, e o OLE continua só no Windows).
3. Nome do usuário/organização no GitHub e licença (sugestão: MIT).
4. Investir ou não em certificado de assinatura de código.
