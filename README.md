# HexaDraw

Editor de estruturas químicas para Windows 11, grátis e de código aberto (licença MIT).

**Download e fotos:** https://thgdsrbranjos.github.io/hexa-draw/

![HexaDraw](docs/img/janela-claro-pt.png)

## O que faz

- Desenho de moléculas e reações: ligações simples, duplas, triplas, cunhas, tracejadas, dativas e de Haworth; anéis, cargas, rótulos e setas.
- Busca por nome em inglês, CAS ou SMILES (o PubChem só é consultado quando você pede).
- Vidraria de laboratório: mais de 90 peças que se encaixam sozinhas, com mangueiras e líquidos coloridos.
- Visualização em 3D com campo de força embutido; GFN2-xTB e PM7 opcionais.
- Cópia para o Word em vetor. Clique duplo no Word abre o desenho no HexaDraw, e desenhos CDX de outros editores também podem abrir nele.
- Copia e cola com outros editores pelo formato CDX; exporta PNG, MOL, SDF, SMILES, MOL2, XYZ e PDBQT.
- Instalador com atualização automática (Velopack): as versões novas baixam sozinhas, só o que mudou.
- Interface em português e inglês, temas claro e escuro. Os nomes químicos ficam sempre em inglês (IUPAC/CAS).

## Compilar

Requer o SDK do .NET 10 no Windows.

```
dotnet build src\HexaDraw -c Debug
dotnet run --project src\HexaDraw
```

Autoteste (gera prints e um relatório): `HexaDraw.exe --selftest <pasta>`.

## Licenças

O HexaDraw usa a licença MIT ([LICENSE](LICENSE)). Os componentes de terceiros e os métodos publicados estão em
[licenses/THIRD-PARTY-NOTICES.txt](licenses/THIRD-PARTY-NOTICES.txt) e na
[página de licenças](https://thgdsrbranjos.github.io/hexa-draw/legal/licencas.html).

Microsoft, Windows e Word são marcas da Microsoft. O HexaDraw não tem relação com a Microsoft.

---

# HexaDraw (English)

A free, open-source chemical structure editor for Windows 11 (MIT license): molecules, reactions, lab glassware, 3D view,
and Word objects you edit with a double-click, with compatibility for CDX drawings from other editors.
Download: https://thgdsrbranjos.github.io/hexa-draw/

Publicar uma versão: `tools\Publicar-Versao.ps1 -Publicar` (gera o instalador e a atualização com o vpk e cria a versão no GitHub).
