# Painel Cheat · Euro Truck Simulator 2

Editor de save para o Euro Truck Simulator 2, com interface em português. Ajusta dinheiro, XP, habilidades,
mapa, concessionárias, agências de recrutamento e garagens, e pode transformar o perfil num **perfil veterano**:
frota grande, motoristas experientes e histórico de fretes.

![Mapa e cidades](docs/mapa.png)

## O que faz

| Seção | O que muda no save |
|---|---|
| Dinheiro e XP | saldo do banco e experiência |
| Habilidades | longa distância, carga pesada, frágil, urgente, direção econômica e as classes ADR |
| Mapa e cidades | cidades visitadas, mapa revelado, concessionárias e agências liberadas |
| Garagens | compra garagens em qualquer cidade, no tamanho escolhido |
| Perfil veterano | todas as garagens grandes, um caminhão em cada vaga, motoristas contratados e 14 dias de histórico |
| Backups | volta o save para qualquer ponto anterior |
| Pasta do jogo | de onde o painel lê cidades, agências, concessionárias e o mapa |

![Perfil veterano](docs/veterano.png)

## Como funciona

- **Só o save é alterado.** O painel grava apenas o `game.sii` do perfil, em
  `Documentos\Euro Truck Simulator 2\profiles`. Os arquivos do jogo são só lidos.
- **Dados vindos do próprio jogo.** O painel lê `def.scs`, `base.scs` e os `.scs` das DLCs de mapa para saber
  quais cidades têm agência de recrutamento e concessionária e quais trechos o mapa tem. Assim ele se adapta à
  versão e às DLCs instaladas. Liberar uma agência numa cidade que não tem uma faz o jogo travar ao abrir a lista
  de motoristas; o painel evita isso e corrige saves que já estão nesse estado.
- **Backup antes de gravar.** Cada aplicação confere a integridade do resultado e copia o save para
  `backups_painel`, dentro da pasta do perfil. Um backup nunca é escrito por cima de outro.
- **Gravação sem meio-termo.** O arquivo novo é escrito ao lado e só então trocado. Se algo falhar, o save de antes
  continua inteiro.
- **Não apaga progresso.** Se o jogo salvou depois que o save foi aberto no painel, nada é gravado e a versão nova é
  carregada.
- Aceita saves em texto (`SiiNunit`), criptografados (`ScsC`) ou não; grava em texto puro, que o jogo também carrega.
  O formato binário (`BSII`) não é aceito: veja abaixo.

## Baixar

Pegue o `Painel Cheat ETS2.exe` na [última versão](https://github.com/guxta-lima/ets2-painel/releases/latest). Precisa do
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) no Windows de 64 bits. O programa não é
assinado, então o Windows pode mostrar um aviso ao abrir; se preferir, compile a partir do código.

## Antes do primeiro uso

O jogo vem configurado para salvar em formato binário, que o painel não lê. Com o jogo fechado, abra
`Documentos\Euro Truck Simulator 2\config.cfg` no Bloco de Notas, troque a linha do `g_save_format` por esta e salve
de novo dentro do jogo:

```
uset g_save_format "2"
```

## Uso

1. Feche o jogo (ele grava por cima do save ao sair).
2. Abra o painel, escolha o perfil e o save.
3. Ajuste o que quiser nas seções; um ponto laranja marca onde há mudança.
4. Clique em **APLICAR NO SAVE** e carregue o save no jogo.

Na primeira vez, se o painel não achar o jogo sozinho (Steam ou jogo aberto), escolha a pasta em **Pasta do jogo**:
a que contém `base.scs` e `def.scs`.

## Compilar

Requer o [.NET 10 SDK](https://dotnet.microsoft.com/) no Windows.

```powershell
dotnet publish Ets2Painel.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

## Testes

```powershell
dotnet run --project testes
```

Usam um save inventado e cobrem leitura, gravação, backup, falha no meio da gravação e cada tipo de alteração. Rodam
sozinhos no GitHub a cada mudança.

Para conferir com um save de verdade (o original nunca é alterado):

```powershell
& ".\publish\Painel Cheat ETS2.exe" --dados "<pasta do jogo>" dados.txt
& ".\publish\Painel Cheat ETS2.exe" --teste "<game.sii>" saida.sii "<pasta do jogo>"
& ".\publish\Painel Cheat ETS2.exe" --veterano "<game.sii>" saida.sii 365 "<pasta do jogo>"
```

## Aviso

Projeto de fã, sem ligação com a SCS Software. *Euro Truck Simulator 2* é marca da SCS Software. Nenhum arquivo do
jogo é distribuído aqui. Use por sua conta: faça backup dos seus perfis. Testado com a versão 1.30.

## Licença

[MIT](LICENSE)
