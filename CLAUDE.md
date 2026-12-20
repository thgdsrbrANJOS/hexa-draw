# Hexa Draw: instruções do projeto

Editor de estruturas químicas de código aberto, alternativa ao ChemDraw. Pasta: `C:\Dev\chem-editor`.
O planejamento completo está em `docs/PLANEJAMENTO.md`.

## Regras que não mudam

1. **Pré-carregamento é prioridade.** Tudo o que abre com um clique (telas, painéis, menus, janelas,
   o navegador embutido, serviços pesados) precisa ser preparado na tela de abertura, para abrir na
   hora. Toda função nova implementa `IPreloadable` (`src/HexaDraw/Preload/`) e entra no
   `PreloadPipeline`. As notas de versão dizem o que passou a ser pré-carregado.
2. **Nomenclatura química sempre em inglês** (IUPAC/CAS), mesmo com a interface em português. Nomes,
   buscas e interpretação de nomes usam o inglês. Só a interface é traduzida.
3. **Maximizar cabe na área útil.** A janela desenha a própria barra de título. `WindowFit` limita o
   tamanho maximizado com `WM_GETMINMAXINFO`, a mesma solução do Veenna Core. Não remover.
4. **Rede só quando o usuário pede.** A abertura não acessa a internet. O navegador embutido é
   aquecido com uma página local, e o PubChem só é consultado quando o usuário busca algo. A exceção, pedida pelo
   usuário, é a atualização automática: consulta o GitHub depois da abertura (nunca no splash) e pode ser desligada em
   Configurações.
5. **Paleta:** a maior parte da interface é branca (tema claro) ou escura (tema escuro). O verde,
   inspirado no ChemDraw, aparece na faixa da barra de título, no botão principal, na ferramenta
   ativa, nas abas e nos selos. Nem a interface toda verde, nem só botões verdes.
6. Não publicar nada no GitHub sem o usuário pedir.
7. **Relatar as licenças também é prioridade.** Toda dependência nova (pacote, ferramenta baixada, dado, fonte ou
   método publicado) entra em `licenses/THIRD-PARTY-NOTICES.txt`, com o texto completo na pasta `licenses/`, na lista
   `ThirdParty.All` (janela Sobre e licenças) e nas páginas `docs/legal/licencas.html` e `licenses.html`. A pasta vai
   para a saída do programa e para o instalador; o autoteste confere se os arquivos estão lá.
8. **Nada sobreposto nos modelos.** O autoteste mede átomos encostados e ligações cruzadas em todos os modelos da
   biblioteca; só os desenhos em perspectiva (cadeira, cubano) ficam de fora.

## Versões

Começa em 1.0.0. A versão fica em `Directory.Build.props` e `VERSION.txt`, e as notas em
`release-notes/<versão>.pt.md` e `.en.md`. Cada entrega sobe o número.

## Compilar e rodar

```
dotnet build src\HexaDraw -c Debug
dotnet run --project src\HexaDraw
```

A compilação deve sair sem avisos.

## Idioma

Interface em português (pt-BR) e inglês, com `L.T("pt", "en")`. Textos para o usuário em pt-BR.
