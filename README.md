# CorviCode

[![CI](https://github.com/PietroRodrigues/CorviCode/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/PietroRodrigues/CorviCode/actions/workflows/ci.yml) [![Latest Release](https://img.shields.io/github/v/release/PietroRodrigues/CorviCode?color=3FB950&label=Última%20versão)](https://github.com/PietroRodrigues/CorviCode/releases/latest)

**Status: em desenvolvimento ativo.** O núcleo de execução, a interface de terminal, as ferramentas locais, a persistência de sessões e a pipeline de validação estão implementados. Recursos e contratos ainda podem evoluir; este README e `Contracts` descrevem o comportamento implementado no repositório.

O CorviCode é um *harness* — ambiente de execução controlado — para um assistente de IA no terminal. Ele separa a interface do agente:

- a **TUI** (`src/Tui.TerminalGui`, Terminal.Gui v2 / .NET) cuida do terminal, da digitação e da renderização;
- o **Core** (agente, ferramentas e persistência) roda **no mesmo processo** da interface;
- o launcher `CorviCode` só supervisiona o processo da TUI; o protocolo NDJSON v1 continua existindo em `Contracts` para o modo `--serve` e para clientes externos.

Hoje o único provider implementado é o **Ollama local**. A arquitetura foi preparada para receber outros providers, inclusive remotos com chave de API, mas isso ainda é evolução planejada — não é comportamento atual. Não há telemetria externa: diagnósticos e eventos ficam em arquivos locais em `artifacts/debug/`.

## Demonstração

<!-- MÍDIA:
- inserir GIF de 30–60 segundos em docs/media/corvicode-demo.gif, mostrando uma pergunta, a resposta em streaming e uma ferramenta sendo executada dentro do workspace.
Depois de enviar os arquivos para docs/media/, remova somente os delimitadores HTML que envolvem a galeria abaixo para exibi-la.
-->
<!--
<p align="center">
  <img src="docs/media/corvicode-demo.gif" alt="Demonstração do CorviCode" width="680">
</p>
-->

<!-- Alternativa: inserir aqui um link para vídeo curto hospedado no GitHub ou YouTube, caso o GIF prejudique a legibilidade do terminal. -->

## Visão geral

O CorviCode permite:

- conversar com um modelo rodando no computador, com resposta em streaming;
- cancelar um turno sem encerrar a sessão;
- usar ferramentas de leitura, busca, listagem e edição de arquivos, com aprovação para operações sensíveis;
- manter o agente preso a uma pasta de trabalho (`PI_WORKSPACE`) e a regras de segurança;
- salvar e recuperar conversas em `.corvicode/sessions/` (transcript append-only + metadados);
- inspecionar toda a comunicação entre interface e backend pelos logs locais.

Ele não é uma versão final de produto. Partes já estão estáveis e cobertas por testes; outras ainda são ilustrativas ou estão em planejamento, conforme a tabela [Estado atual e evoluções previstas](#estado-atual-e-evoluções-previstas).

## Arquitetura

As dependências apontam sempre para a camada interna:

```text
Tui.TerminalGui ──> CorviCode ──> Infrastructure ──> Core ──> Contracts
```

| Camada | Responsabilidade |
|---|---|
| `Tui.TerminalGui` | Interface de terminal (Terminal.Gui v2): views, estado puro, layout e ponte in-process com o Core. |
| `CorviCode` | Composition root, configuração, logging, serviço local opcional e supervisão do processo da TUI. |
| `Infrastructure` | Ollama, ferramentas e persistência de sessões (transcript JSONL + metadados). |
| `Core` | Orçamento de contexto, orquestrador e políticas. Não conhece HTTP, disco, host ou terminal. |
| `Contracts` | Envelope, comandos, eventos, snapshot, metadados e constantes compartilhadas. É o único vocabulário comum. |

A fronteira entre interface e núcleo é a ponte in-process (`LlmTurnBridge` + `TuiEventSink`): comandos entram como chamadas de serviço e eventos chegam por `IEventSink`, sem serialização.

### O que ficou do fluxo antigo (compatibilidade)

A TUI em Bun/OpenTUI e a coordenação de dois processos foram removidas. O que permanece no repositório é apenas o necessário para os modos alternativos e para o empacotamento:

| Componente | Situação | Motivo |
|---|---|---|
| `src/Bridge/` (`CommandDispatcher`, `NdjsonReader/Writer`) | Mantido | Serve aos modos `--bridge stdio` e `--serve`; coberto por `tests/Bridge.Tests`. |
| `src/Server/` (`LocalHostServer`, `ClientConnection`, `ClientEventSink`, `HostEndpoint`) | Mantido | Serviço local em loopback para depuração/clientes externos; a TUI não o usa. |
| `Process/TuiProcessSupervisor` | Mantido (reescrito) | É o launcher do modo Supervise: localiza e inicia o executável da TUI .NET (sem Bun, sem endpoint). |
| `Process/ProcessJob`, `ShutdownSequence` | Mantidos | Job Object e encerramento gracioso continuam válidos para qualquer processo filho. |
| `--serve` / `--bridge stdio` | Mantidos | Modos de compatibilidade/teste; não fazem parte do fluxo in-process. |
| `corvi-service.cmd` / `corvi-attach.cmd` | Removidos | Eram artefatos da coordenação de dois processos; o empacotamento só gera `corvi.cmd`. |

### Decisões técnicas e trade-offs

- **C#/.NET no Core:** concentra orquestração, ferramentas, persistência e integração local em um runtime tipado e testável.
- **Terminal.Gui v2 na TUI:** mantém a interface no mesmo processo e na mesma linguagem do núcleo; o estado é puro (`State/`) e testável sem driver de terminal.
- **NDJSON v1 como contrato opcional:** continua disponível para o modo `--serve` e clientes externos; a TUI não o usa. O custo de mantê-lo é apenas de manutenção do contrato.
- **Ollama local como provider atual:** permite executar modelos no próprio computador e manter as interações locais. Outros providers são uma possibilidade arquitetural, não uma funcionalidade implementada.
- **Workspace sandbox e aprovação:** restringem o escopo das ferramentas e exigem confirmação para operações sensíveis. A segurança depende também da configuração do workspace e das permissões concedidas pelo usuário.

## Modos de execução

| Modo | Comando | Uso |
|---|---|---|
| **TUI** (padrão) | `dotnet run --project src/Tui.TerminalGui` | Abre a interface com o Core no mesmo processo. |
| **Supervise** | `dotnet run --project src/CorviCode.csproj` | Launcher: localiza e inicia o executável da TUI. |
| **Serviço** | `dotnet run --project src/CorviCode.csproj -- --serve` | Sobe apenas o serviço local em loopback. |
| **Stdio** | `dotnet run --project src/CorviCode.csproj -- --bridge stdio` | Backend NDJSON sobre stdin/stdout (fallback/testes). |

### Ciclo de vida

1. O `PiRuntime` (modo Supervise) resolve o executável da TUI (instalação empacotada ou `artifacts/bin/Tui.TerminalGui`) e o inicia com `PI_WORKSPACE`.
2. A TUI compõe o próprio host (Core + Ollama + ferramentas) e renderiza com Terminal.Gui v2.
3. Ao sair (`/sair` ou `/exit`), o processo da TUI encerra o host, salva a sessão e para o Ollama iniciado por ele.
4. O Job Object do Windows garante que, mesmo com `Stop-Process` ou `Shift+F5`, o processo da TUI seja encerrado junto.

## Como o projeto está sendo construído

O desenvolvimento é incremental e orientado por requisitos e critérios de aceite:

- cada entrega é pequena, implementada com testes e validada antes de ser integrada;
- números, textos e nomes compartilhados ficam em `Contracts/Constants`, para evitar valores duplicados;
- **guardrails** impedem deriva da arquitetura: `tests/Bridge.Tests/StructureTests.cs` (árvore e fronteiras) e `tests/Core.Tests/ConstantsTests.cs` (literais fora de `Constants`);
- a CI reproduz a validação local: build .NET, testes .NET, smoke test do serviço e empacotamento.

Fluxo recomendado para quem entra no projeto: escolher um item do backlog local → entender a camada afetada → implementar com teste → rodar os comandos de [Verificação](#verificação) → atualizar o status do item → commit.

## Estrutura

```text
CorviCode/
├── .github/workflows/ci.yml     build, testes e guardrails
├── .vscode/                     configurações de debug e tasks
├── src/
│   ├── Contracts/            envelope, comandos, eventos, snapshot, metadados e constantes
│   ├── Core/                 abstrações, orquestrador, budget e políticas
│   ├── Infrastructure/       Ollama, ferramentas e persistência (transcript + metadados)
│   ├── Tui.TerminalGui/      TUI em Terminal.Gui v2 (App/State/Views/Services)
│   ├── CorviCode.csproj            projeto do launcher/host
│   ├── Program.cs               composition root (delega ao PiRuntime)
│   ├── appsettings.json         configuração padrão do host
│   ├── Bridge/                  leitura/escrita NDJSON e despacho de comandos
│   ├── Configuration/           carga de configuração e .env
│   ├── DependencyInjection/     registro de serviços
│   ├── Logging/                 logger de arquivo do host
│   ├── Process/                 supervisor, Job Object, PiRuntime e ShutdownSequence
│   └── Server/                  serviço local NDJSON em loopback
├── tests/
│   ├── Core.Tests/
│   ├── Infrastructure.Tests/
│   ├── Bridge.Tests/
│   └── Tui.Tests/
├── Directory.Build.props        TFM, nullable e artifacts centralizados
├── Directory.Packages.props     versões centralizadas de pacotes
├── global.json                  versão fixa do .NET
├── .env.example                 modelo de configuração local
├── CorviCode.slnx                       solução .NET
└── README.md
```

`.corvicode/` (snapshots/transcripts), `artifacts/` (binários e logs), `BACKLOG.md` na raiz e os rascunhos em `docs/` (`ARCHITECTURE_PLAN.md`, `protocol-v1.md`, `BACKLOG.md`) são ignorados pelo Git. A fonte de verdade dos literais compartilhados é `src/Contracts/Constants`.

## Versões publicadas e executável

O instalador mais recente para Windows (`CorviCode-setup-<versão>-win-x64.exe`) está disponível na [página de releases](https://github.com/PietroRodrigues/CorviCode/releases/latest). O instalador contém o backend e os arquivos necessários para iniciar a aplicação; o Ollama e o modelo de linguagem continuam sendo dependências externas.

### Instalação como CLI global (Windows)

O instalador (`CorviCode-setup-<versão>-win-x64.exe`) instala em `%LOCALAPPDATA%\Programs\CorviCode` e adiciona essa pasta ao `PATH` do usuário; a desinstalação remove a entrada. Para instalar diretamente o payload gerado por `scripts/package-release.ps1 -SkipInstaller` (`artifacts/release/payload`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/install.ps1
```

Depois, em uma **nova** janela do `cmd.exe`, PowerShell ou Windows Terminal, abra o agente de qualquer pasta digitando:

```cmd
corvi
```

O diretório atual do terminal é usado como workspace (`PI_WORKSPACE`), sem mudar o `cwd`. Antes de abrir a TUI, `bootstrap-ollama.ps1` garante o Ollama e o modelo padrão `qwen3:4b` (ou `$env:PI_MODEL`), baixando-o se necessário; configure `$env:OLLAMA_BASE_URL` para outro host. Use `/model` na TUI para listar e trocar entre os modelos baixados em runtime, e `$env:PI_NUM_CTX` para ajustar o `num_ctx` (padrão `4096`).

<!-- MÍDIA:

Depois de enviar os arquivos para docs/media/, remova somente os delimitadores HTML que envolvem a galeria abaixo para exibi-la.
-->
<!--
<p align="center">
  <img src="docs/media/corvicode-release.png" alt="Captura da versão publicada do CorviCode" width="680">
</p>
-->

## Requisitos

| Requisito | Observação |
|---|---|
| [.NET SDK 10.0.400](https://dotnet.microsoft.com/download) | Versão fixada em `global.json`. |
| [Ollama](https://ollama.com/download) | Precisa estar instalado; o Pi não instala o Ollama. |
| Git | Usado para ler a branch exibida no snapshot. |

## Primeira execução

```powershell
# 1. Instale o modelo padrão no Ollama (o bootstrap também faz isso automaticamente ao abrir o CorviCode)
ollama pull qwen3:4b

# 2. (Opcional) copie a configuração e ajuste o que precisar
Copy-Item .env.example .env

# 3. Compile e inicie tudo
dotnet build CorviCode.slnx --configuration Debug
dotnet run --project src/Tui.TerminalGui
```

Saia com `/sair` ou `/exit`: o processo da TUI encerra o host e a árvore; o Ollama continua aberto para a próxima execução, a menos que `OLLAMA_STOP_ON_EXIT=1`.

Para validar o ambiente sem abrir o terminal:

```powershell
$env:PI_SKIP_TUI = '1'
dotnet run --project src/CorviCode.csproj
```

> **Tool calling:** o padrão `qwen3:4b` pertence à família `qwen3`, detectada como compatível com ferramentas. Outro exemplo: `PI_MODEL=qwen3-6b-iq2-local`. Na TUI, `/model` lista os modelos baixados no Ollama e `/model <nome>` (ou `/model <índice>`) troca o modelo ativo da sessão sem reiniciar o harness.

## Como funciona em execução

```text
dotnet run --project src/Tui.TerminalGui
  └─> CorviCode.Tui (Terminal.Gui v2)
        ├─> SessionOrchestratorRegistry + ToolExecutionCoordinator (Core)
        ├─> OllamaBootstrapper (provedor local)
        └─> TuiEventSink ──> SessionStore ──> Views

dotnet run --project src/CorviCode.csproj
  └─> PiRuntime (supervise)
        └─> TuiProcessSupervisor ──> CorviCode.Tui (mesmo executável acima)
```

- Sem flags, o `PiRuntime` apenas localiza e inicia o executável da TUI.
- Com `--serve`, o `PiRuntime` sobe apenas o serviço local em loopback.
- Com `--bridge stdio`, o `PiRuntime` vira o backend NDJSON sobre stdin/stdout (fallback).
- O `stdout` é reservado à interface; logs e diagnósticos vão para arquivos.
- O backend reaproveita um Ollama já aberto e só inicia `ollama serve` quando não há instância respondendo (`OLLAMA_AUTO_START=1`).
- Eventos de um mesmo `correlationId` chegam em ordem; turnos diferentes podem intercalar, mas o agente executa um por vez.

## Depuração no VS Code

As configurações em `.vscode/launch.json` são **TUI (.NET in-process)** e **Supervisor (launcher + TUI)**, ambas com `console: integratedTerminal`:

| Configuração (F5) | O que abre |
|---|---|
| **TUI (.NET in-process)** | Depura a interface e o Core no mesmo processo. |
| **Supervisor (launcher + TUI)** | Depura o launcher que inicia o executável da TUI. |

- O `preLaunchTask` (`build-debug`) encerra processos de depuração anteriores e compila a solution em Debug.
- Logs continuam em `artifacts/debug/`.

## Solução de problemas

- **Acentos ou emoji aparecem como quadrado com “?”:** falta cobertura da fonte do terminal. Use o Windows Terminal (ou uma fonte com Cascadia/Nerd Font) para emojis; as marcas internas da interface (`+`, `x`, `*`) já usam ASCII para funcionar em terminais legados.
- **Ctrl+C não copia:** a TUI escreve no clipboard do driver Terminal.Gui e só confirma quando a escrita é aceita; sem suporte do terminal, o status mostra a falha.

## Persistência estruturada

Cada sessão tem seu próprio diretório em `.corvicode/sessions/<id>/`:

| Arquivo | Conteúdo |
|---|---|
| `transcript.jsonl` | Mensagens append-only (uma linha JSON por mensagem). |
| `metadata.json` | Metadados atômicos (id, model, agent, cwd, branch, timestamps). |

O transcript é tolerante a linha final corrompida (ex.: crash durante escrita). O contexto derivado é calculado a partir do transcript + metadados na inicialização.

O banco SQLite também é criado em `<diretório>/sessions.db`, com migrações versionadas
e validação de schema. Nesta fase de transição, JSONL/JSON continuam sendo a fonte
canônica das sessões; o SQLite não substitui nem remove esses arquivos. Isso permite
migrar índices e consultas gradualmente sem perder histórico legível ou alterar o
contrato NDJSON.

## Controles

| Tecla | Ação |
|---|---|
| `Ctrl+P` | Foca o campo de texto. |
| `Ctrl+L` | Limpa o contexto da conversa. |
| `Esc` ou `Ctrl+C` durante a geração | Cancela o turno atual. |
| `Ctrl+C` com seleção ou TUI ociosa | Copia a seleção ou mostra como sair; **nunca encerra**. |
| `Y` / `N` / `Esc` | Aprova ou nega uma ferramenta sensível. Negar é o padrão. |
| `/sair` ou `/exit` | Encerra TUI e backend. |
| Mouse na área de mensagens | Rolagem; `Jump to latest ↓` reaparece no fim. |

## Ferramentas e segurança

| Ferramenta | O que faz | Limite / decisão |
|---|---|---|
| `read_file` | Lê arquivos por faixa de linhas. | Respeita `PI_WORKSPACE` e limite de bytes. |
| `search_code` | Busca texto literal respeitando `.gitignore`. | Timeout e número máximo de resultados. |
| `list_directory` | Lista pastas e arquivos com profundidade limitada. | Respeita `.gitignore`, sandbox e limite de itens. |
| `edit_file` | Cria arquivos (`create_file`) e edita por trecho ou número de linha. | Exige aprovação; grava de forma atômica com backup em caso de falha. |
| `execute_shell` | Executa comando sem shell automático. | Desativada por padrão; habilite com `PI_ALLOW_SHELL=1`. |

Regras transversais:

- `WorkspaceSandboxPolicy` bloqueia `..`, caminhos absolutos fora da raiz e comandos destrutivos;
- ferramentas de escrita e shell emitem `tool_request`; sem resposta em 30 s, a decisão é negação;
- linhas NDJSON acima de 1 MiB são rejeitadas com `invalid_message`;
- comandos têm timeout próprio e a árvore de processos filha é encerrada quando necessário;
- transcripts e metadados são gravados com arquivo temporário e substituição atômica.

## Publicando uma versão

A tag `vX.Y.Z` é a fonte oficial da versão. O workflow `CI` roda em push, pull request e execução manual; quando a ref é uma tag `v*`, o job `release` publica automaticamente o pacote portátil no GitHub Release.

```powershell
# Cria a tag v0.3.1, gera o zip local e envia branch + tag
pwsh scripts/release.ps1 -Version 0.3.1

# Ou calcula a próxima versão a partir da última tag
pwsh scripts/release.ps1 -Bump patch   # 0.3.0 -> 0.3.1
pwsh scripts/release.ps1 -Bump minor   # 0.3.1 -> 0.4.0
pwsh scripts/release.ps1 -Bump major   # 0.4.0 -> 1.0.0
```

Se você não tem o PowerShell 7 (`pwsh`), use `powershell -NoProfile -ExecutionPolicy Bypass -File` no lugar de `pwsh`.

O script exige working tree limpa e branch `main`/`master` sincronizada com o `origin`, roda os testes, gera o pacote portátil (sem instalador) e só então cria e envia a tag. O mesmo zip é anexado ao GitHub Release:

```text
artifacts/release/CorviCode-0.3.1-win-x64.zip
```

Use `-SkipTests` ou `-SkipBuild` para pular etapas específicas. Para gerar apenas o pacote local:

```powershell
pwsh scripts/package-release.ps1 -Version 0.3.1 -SkipInstaller -Zip
```

## Testes e qualidade

A GitHub Actions executa a validação em Windows a cada push, pull request e execução manual. O workflow cobre:

- restore, build e testes da solução .NET (incluindo `tests/Tui.Tests`);
- guardrails de arquitetura e de constantes;
- smoke test do serviço local sem iniciar o Ollama;
- geração e validação do pacote portátil.

O status atual pode ser acompanhado pelo badge no início deste documento. A existência de uma etapa no workflow não substitui a leitura dos testes para entender exatamente os cenários cobertos.

## Verificação

```powershell
# Backend + TUI (.NET)
dotnet build CorviCode.slnx -c Debug
dotnet test CorviCode.slnx -c Debug

# Empacotamento portátil (sem instalador)
pwsh scripts/package-release.ps1 -Version 0.1.0 -SkipInstaller -Zip
```


