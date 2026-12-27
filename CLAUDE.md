# HexaDraw: instruções do projeto

Editor de estruturas químicas de código aberto, gratuito e livre. Pasta: `C:\Dev\chem-editor`.

**Comece pelo [CONTINUAR.md](CONTINUAR.md):** situação atual, combinados, mapa do código, testes, publicação, armadilhas e
o que falta. Ao terminar uma entrega, atualize as seções 1 e 7 dele no mesmo commit.
O plano inicial, de antes da 1.0, está em `docs/PLANEJAMENTO.md`.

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
   aparece na faixa da barra de título, no botão principal, na ferramenta
   ativa, nas abas e nos selos. Nem a interface toda verde, nem só botões verdes.
6. Não publicar nada no GitHub sem o usuário pedir.
7. **Relatar as licenças também é prioridade.** Toda dependência nova (pacote, ferramenta baixada, dado, fonte ou
   método publicado) entra em `licenses/THIRD-PARTY-NOTICES.txt`, com o texto completo na pasta `licenses/`, na lista
   `ThirdParty.All` (janela Sobre e licenças) e nas páginas `docs/legal/licencas.html` e `licenses.html`. A pasta vai
   para a saída do programa e para o instalador; o autoteste confere se os arquivos estão lá.
8. **Nada sobreposto nos modelos.** O autoteste mede átomos encostados e ligações cruzadas em todos os modelos da
   biblioteca e falha se algo se sobrepõe.
9. **Nenhum nome de produto concorrente** no código, nos comentários, na interface, nas notas ou nas páginas. Fala-se
   em "formato CDX" e "outros editores de estruturas". Os identificadores técnicos que o Windows e o Word exigem para
   a interoperabilidade ficam só em `Services/Ole/CdxInterop.cs`. Nada de copiar textos, ícones ou telas de outros
   programas: os termos técnicos de costume sim, o desenho é nosso.
10. **Nenhuma janela nossa esconde a janela principal.** Toda janela própria chama `WindowFit.KeepOwnerVisible(this)`:
    ao aparecer, a principal fica logo atrás dela; ao fechar, o foco volta à principal.
11. **Botão de menu suspenso: um clique abre, o seguinte fecha.** Todo menu ou painel que abre de um botão passa por
    `MenuToggle` (`Watch` e `JustClosed`, ou `Toggle`), para não fechar e reabrir no mesmo clique.
12. **Nome e autoria:** o programa se chama **HexaDraw** (sem espaço). O desenvolvimento é de **Thiago Anjos**.

## Versões

Começa em 1.0.0. A versão fica em `Directory.Build.props` e `VERSION.txt`, e as notas em
`release-notes/<versão>.pt.md` e `.en.md`. Cada entrega sobe o número.

## Compilar e rodar

```
dotnet build src\HexaDraw -c Debug
dotnet run --project src\HexaDraw
```

A compilação deve sair sem avisos. A bateria de testes é `tools\Testar.ps1` (detalhes no CONTINUAR.md).

## Idioma

Interface em português (pt-BR) e inglês, com `L.T("pt", "en")`. Textos para o usuário em pt-BR.
