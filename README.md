# Monitor de Internet

Painel flutuante para Windows que mostra o ping de **cada conexão** do computador (cabo, Wi-Fi, celular roteado...) e avisa quando uma delas cai ou volta.

![Prévia do painel](docs/preview.png)

- **Um único .exe** de ~70 KB, sem instalação. Roda em qualquer Windows 10 ou 11 (usa o .NET Framework 4.8, que já vem no sistema).
- **Testa cada conexão separadamente**: o ping sai pela placa de rede daquela conexão, então dá para saber se é o cabo ou o Wi-Fi que caiu.
- **Feito para usar por cima de jogos**: fica sempre no topo, não rouba o foco, não aparece no Alt+Tab e pode deixar os cliques atravessarem o painel.

## Download

Baixe o `MonitorInternet.exe` na página de [Releases](../../releases/latest) e abra.

Na primeira vez o Windows pode mostrar "O Windows protegeu o computador", porque o executável não tem assinatura digital. Clique em **Mais informações → Executar assim mesmo**.

## Como usar

O app fica no ícone da bandeja, perto do relógio. A cor do ícone resume o estado: **verde** se tudo funciona, **vermelho** se alguma conexão caiu, **cinza** se não há conexão.

- **Clique esquerdo** no ícone: mostra ou esconde o painel.
- **Botão direito** no ícone (ou no painel, quando destravado): abre o menu.

| Opção do menu | O que faz |
|---|---|
| Mostrar painel | Liga ou desliga o painel flutuante |
| Lista horizontal | Mostra as conexões lado a lado, numa linha só, em vez de uma embaixo da outra |
| Travar painel (cliques atravessam) | Travado, o mouse passa direto pelo painel. Destrave para arrastar (aparece uma borda tracejada) |
| Tamanho | 75% a 200% |
| Opacidade do fundo | 0% (só o texto) a 100%. Com o fundo fraco, o texto ganha contorno para ler em cima de qualquer imagem |
| Endereço testado | Para onde vai o ping: Cloudflare + Google (padrão), Cloudflare, Google, Quad9, OpenDNS, AdGuard, ou **Outro endereço...** para digitar qualquer IP ou site |
| Velocidade do ping | De quanto em quanto tempo testa: 1, 2, 3 (padrão), 5, 10 ou 30 segundos |
| Iniciar com o Windows | Abre o app junto com o Windows (chave `Run` do usuário, sem precisar de administrador) |
| Notificações de queda | Avisa quando uma conexão cai ou volta |
| Voltar painel para o canto | Reposiciona no canto superior direito da tela principal |
| Esquecer conexões desconectadas | Remove do painel as conexões marcadas como DESCONECTADO |
| Abrir configurações | Abre o `config.ini` no Bloco de Notas |

Estados de cada conexão:

- **`12 ms`** (verde): funcionando, com o tempo de resposta.
- **`CAIU`** (vermelho): a placa está conectada, mas a internet não responde.
- **`DESCONECTADO`** (vermelho): cabo fora ou Wi-Fi desconectado.

## Configurações

Ficam em `%APPDATA%\MonitorInternet\config.ini`. Depois de editar, feche e abra o app.

| Chave | Padrão | Descrição |
|---|---|---|
| `Alvos` | `1.1.1.1,8.8.8.8` | IPs ou sites testados. A conexão só conta como caída se **nenhum** responder |
| `IntervaloSegundos` | `3` | Intervalo entre pings enquanto está tudo bem (1 a 60) |
| `FalhasParaCair` | `2` | Falhas seguidas antes de marcar como caída, para evitar alarme falso (1 a 10) |
| `Tamanho` | `100` | Tamanho do painel em % (50 a 300) |
| `FundoOpacidade` | `90` | Opacidade do fundo em % (0 a 100) |
| `Travado` | `0` | `1` = cliques atravessam o painel |
| `Horizontal` | `0` | `1` = conexões lado a lado, `0` = uma embaixo da outra |
| `MostrarPainel`, `Notificacoes` | `1` | Liga/desliga |
| `X`, `Y` | | Posição do painel (salva ao arrastar) |

## Como compilar

### No Windows

Precisa do [.NET SDK](https://dotnet.microsoft.com/download) 6 ou mais novo (ou do Visual Studio 2022):

```powershell
git clone https://github.com/Spliterr/monitor-internet.git
cd monitor-internet
dotnet build MonitorInternet.csproj -c Release
```

O executável sai em `bin\Release\net48\MonitorInternet.exe`. No Visual Studio, é só abrir o `MonitorInternet.csproj` e compilar.

### No Linux (sem Windows)

Com o Mono e o `windres` do MinGW:

```bash
sudo apt install mono-devel binutils-mingw-w64-x86-64
sh build.sh
```

O executável sai em `dist/MonitorInternet.exe`.

### Pelo GitHub Actions

Todo push na `main` compila o projeto num Windows e publica o `.exe` em [Releases](../../releases), na versão que está em `<Version>` no `MonitorInternet.csproj`. Para lançar uma versão nova, aumente esse número (por exemplo `1.0.1`) e faça o push. Se a versão não mudou, a release existente é atualizada com o novo `.exe`.

## Como funciona

- A cada segundo o app lista as placas de rede **ativas e com gateway IPv4**. Placas novas aparecem sozinhas no painel.
- Cada conexão é testada com o `ping.exe` do Windows usando `-S <IP da placa>`, o que força o ping a sair por aquela conexão. Os pings rodam em segundo plano, então o painel nunca trava.
- O painel é uma janela com transparência por pixel (`UpdateLayeredWindow`): o fundo tem opacidade própria e o texto continua 100% visível. Travado, ele usa `WS_EX_TRANSPARENT` para os cliques atravessarem.

| Arquivo | Conteúdo |
|---|---|
| `NetMonitor.cs` | Descoberta das conexões, pings e regras de queda/volta |
| `PanelForm.cs` | Painel flutuante: desenho, transparência, arrastar, travar |
| `TrayApp.cs` | Ícone da bandeja, menu e notificações |
| `Settings.cs` | Leitura e gravação do `config.ini` |
| `Startup.cs` | "Iniciar com o Windows" |

Limitações: só monitora o computador onde está rodando, e em redes que bloqueiam ping para fora ele mostra `CAIU` mesmo com a internet funcionando.
