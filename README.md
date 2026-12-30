# CorviCode

[![CI](https://github.com/PietroRodrigues/CorviCode/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/PietroRodrigues/CorviCode/actions/workflows/ci.yml) [![Latest Release](https://img.shields.io/github/v/release/PietroRodrigues/CorviCode?color=3FB950&label=Última%20versão)](https://github.com/PietroRodrigues/CorviCode/releases/latest)

**Status: em desenvolvimento ativo.** O núcleo de execução, a TUI e a CLI de terminal, as ferramentas locais, a persistência de sessões e a pipeline de validação estão implementados. Recursos e contratos ainda podem evoluir; este README e `Contracts` descrevem o comportamento implementado no repositório.

O CorviCode é um *ambiente de execução controlado* para um assistente de IA no terminal. A interface padrão é a **TUI `corvi`** (`src/Tui/`, Terminal.Gui v2): turnos em streaming, abas, menu `/`, aprovação de ferramentas e doctor. `corvi --mini` abre o **REPL** (`src/Cli/`). Sem terminal interativo (pipe/CI), a TUI cai automaticamente para o REPL. Não há protocolo NDJSON nem serviço local — a comunicação interface↔núcleo é in-process (decisões D1/D2 em `docs/BacklogTUI.md`).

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
- manter o agente preso a uma pasta de trabalho (`CORVICODE_WORKSPACE`) e a regras de segurança;
- salvar e recuperar conversas em `.corvicode/sessions/` (transcript append-only + metadados);
- inspecionar toda a comunicação entre interface e backend pelos logs locais.

Ele não é uma versão final de produto. Partes já estão estáveis e cobertas por testes; outras ainda são ilustrativas ou estão em planejamento, conforme a tabela [Estado atual e evoluções previstas](#estado-atual-e-evoluções-previstas).

## Arquitetura

As dependências apontam sempre para a camada interna:

```text
Cli / Tui ──> App (TurnService) ──> Infrastructure ──> Core ──> Contracts
```

| Camada | Responsabilidade |
|---|---|
| `src/Tui` | Interface padrão (`corvi`): views Terminal.Gui v2, estado puro, `TuiEventSink` e orquestração (`TuiApplication`). |
| `src/Cli` | Interface alternativa (REPL `corvi --mini`): parsing puro, render puro, adaptador UI→Core e sink de eventos Core→console. |
| `src/App` | `TurnService` compartilhado pelas duas frentes (decisão D2). |
| `CorviCode` (exe `corvi`) | Composition root, configuração, logging e ponto único de entrada (`Program.cs`). |
| `Infrastructure` | Ollama, ferramentas e persistência de sessões (transcript JSONL + metadados). |
| `Core` | Orçamento de contexto, orquestrador e políticas. Não conhece HTTP, disco, host ou terminal. |
| `Contracts` | Tipos de eventos, snapshot, metadados e constantes compartilhadas. É o único vocabulário comum. |

A fronteira entre interface e núcleo é o adaptador in-process (`TurnService` compartilhado + `CliEventSink`/`TuiEventSink`): comandos entram como chamadas de serviço e eventos chegam por `IEventSink`, sem serialização.

### O que ficou do fluxo antigo (limpeza)

A TUI em Bun/OpenTUI, a primeira TUI em Terminal.Gui, a coordenação de dois processos e todo o transporte NDJSON foram removidos. A TUI atual (`src/Tui/`, Terminal.Gui v2) foi reconstruída sobre a mesma composição in-process, guiada por `docs/BacklogTUI.md`. O que permanece é apenas o necessário para o fluxo in-process e para o empacotamento:

| Componente | Situação | Motivo |
|---|---|---|
| `src/Bridge/` (`CommandDispatcher`, `CommandRouter`, `NdjsonReader/Writer`) | Removido | O transporte NDJSON/stdio não tem mais consumidor; a CLI fala com o Core in-process. |
| `src/Server/` (`LocalHostServer`, `ClientConnection`, `ClientEventSink`, `HostEndpoint`) | Removido | O serviço local em loopback e o modo `--serve` foram eliminados; não há clientes externos. |
| `Process/PiRuntime`, `Process/TuiProcessSupervisor`, `Process/ProcessJob` | Removidos | A coordenação de dois processos (launcher → interface filha) morreu; `Program.cs` é o ponto único de entrada. `Process/GitBranchReader` permanece. |
| `--serve` / `--bridge stdio` | Removidos | Modos de compatibilidade extintos; `--migrate` virou flag da CLI. |
| `src/Tui.TerminalGui` | Removido | Substituído por `src/Tui/` (Terminal.Gui v2 — reconstrução concluída, guia de paridade em `docs/BacklogTUI.md`). |
| `corvi-service.cmd` / `corvi-attach.cmd` | Removidos | Eram artefatos da coordenação de dois processos; o empacotamento só gera `corvi.cmd`. |

### Decisões técnicas e trade-offs

- **C#/.NET no Core:** concentra orquestração, ferramentas, persistência e integração local em um runtime tipado e testável.
- **Frentes como módulos, não como projetos separados:** `src/Cli` e `src/Tui` compilam no mesmo assembly do composition root (`corvi.exe`); um sistema, um executável, um `Program.cs`. O dispatch é a decisão D1: `corvi` = TUI (padrão), `--mini` = REPL, fallback automático para o REPL sem terminal interativo.
- **Estado e render puros:** parsing (`CliOptions`) e formatação (`CliFormatter`) não tocam I/O; são testáveis sem console.
- **Sem protocolo externo:** o transporte NDJSON v1 (Bridge/Server, `--serve`, `--bridge stdio`) foi removido; tudo é uma linguagem (C#) e um processo. Contratos de eventos permanecem em `Contracts` como vocabulário interno Core↔interface.
- **Ollama local como provider atual:** permite executar modelos no próprio computador e manter as interações locais. Outros providers são uma possibilidade arquitetural, não uma funcionalidade implementada.
- **Workspace sandbox e aprovação:** restringem o escopo das ferramentas e exigem confirmação para operações sensíveis. A segurança depende também da configuração do workspace e das permissões concedidas pelo usuário.

## Modos de execução

Tudo passa pelo mesmo executável (`corvi`); o modo é escolhido pelas flags (decisão D1 em `docs/BacklogTUI.md`):

| Modo | Comando | Uso |
|---|---|---|
| **TUI** (padrão) | `corvi` | Interface rica em Terminal.Gui v2 (módulo `src/Tui/`): turnos em streaming, abas, menu `/`, aprovação de ferramentas, doctor. Sem terminal interativo (pipe/CI), cai automaticamente para o REPL. |
| **REPL** | `corvi --mini` | Conversa interativa de texto com o Core no mesmo processo (módulo `src/Cli/`). |
| **Modelo inicial** | `corvi -m <modelo>` | Inicia na frente padrão (TUI ou `--mini`) com o modelo escolhido. |
| **Listar modelos** | `corvi -m list` | Lista os modelos do Ollama e encerra. |
| **Settings** | `corvi -s` | Mostra a configuração resolvida e encerra. |
| **Ajuda** | `corvi -h` | Mostra o uso e encerra. |
| **Migração** | `corvi --migrate` | Executa migrações SQLite e encerra. |

`--mini` é modificador, não ação: one-shots (`-s`, `-m list`, `--migrate`, `-h`) vencem sem conflito.

### Ciclo de vida

1. `Program.cs` parseia os argumentos (`CliOptions`) e despacha: `Tui` → `TuiApplication.Run()` (módulo `src/Tui/`); demais → `CliApplication.Run`.
2. A frente interativa compõe o host in-process (Core + Ollama + ferramentas) via `HostConfigurationLoader` + extensões de DI; o Ollama sobe em background (best-effort).
3. As duas frentes executam turnos pelo `TurnService` compartilhado (`src/App/`, decisão D2) e renderizam eventos por sinks dedicados (`CliEventSink`/`TuiEventSink`, `IEventSink`).
4. Ao sair (`/sair` ou `/exit`; EOF no stdin ou Ctrl+C ocioso na frente mini), o processo encerra; o Ollama iniciado por ele para apenas com `OLLAMA_STOP_ON_EXIT=1` (padrão: continua aberto entre execuções).

## Como o projeto está sendo construído

O desenvolvimento é incremental e orientado por requisitos e critérios de aceite:

- cada entrega é pequena, implementada com testes e validada antes de ser integrada;
- números, textos e nomes compartilhados ficam em `Contracts/Constants`, para evitar valores duplicados;
- **guardrails** impedem deriva da arquitetura: `tests/Host.Tests/StructureTests.cs` (árvore e fronteiras) e `tests/Core.Tests/ConstantsTests.cs` (literais fora de `Constants`);
- a CI reproduz a validação local: build .NET, testes .NET e empacotamento com smoke test.

Fluxo recomendado para quem entra no projeto: escolher um item do backlog local → entender a camada afetada → implementar com teste → rodar os comandos de [Verificação](#verificação) → atualizar o status do item → commit.

## Estrutura

```text
CorviCode/
├── .github/workflows/ci.yml     build, testes e guardrails
├── .vscode/                     configurações de debug e tasks
├── src/
│   ├── Contracts/            eventos, snapshot, metadados e constantes
│   ├── Core/                 abstrações, orquestrador, budget e políticas
│   ├── Infrastructure/       Ollama, ferramentas e persistência (transcript + metadados)
 │   ├── Cli/                  REPL corvi (--mini): parsing, render e ponte in-process
 │   ├── Tui/                  TUI padrão (Terminal.Gui v2): views, estado e sink
 │   ├── App/                  TurnService compartilhado (REPL + TUI)
 │   ├── CorviCode.csproj            projeto do executável corvi
 │   ├── Program.cs               composition root (único entry point; despacha Tui padrão / REPL --mini)
│   ├── appsettings.json         configuração padrão do host
│   ├── Configuration/           carga de configuração e .env
│   ├── DependencyInjection/     registro de serviços
│   ├── Logging/                 logger de arquivo do host
 │   └── Process/                 GitBranchReader
├── tests/
│   ├── Core.Tests/
│   ├── Infrastructure.Tests/
│   └── Host.Tests/
├── Directory.Build.props        TFM, nullable e artifacts centralizados
├── Directory.Packages.props     versões centralizadas de pacotes
├── global.json                  versão fixa do .NET
├── .env.example                 modelo de configuração local
├── CorviCode.slnx                       solução .NET
└── README.md
```

`.corvicode/` (snapshots/transcripts), `artifacts/` (binários e logs), `BACKLOG.md` na raiz e os rascunhos em `docs/` (`ARCHITECTURE_PLAN.md`, `BacklogTUI.md`, `BACKLOG.md`) são ignorados pelo Git. A fonte de verdade dos literais compartilhados é `src/Contracts/Constants`.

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

O diretório atual do terminal é usado como workspace (`CORVICODE_WORKSPACE`), sem mudar o `cwd`. Antes de abrir a CLI, `bootstrap-ollama.ps1` garante o Ollama e o modelo padrão `qwen2.5:3b` (ou `$env:CORVICODE_MODEL`), baixando-o se necessário; configure `$env:OLLAMA_BASE_URL` para outro host. Use `/model` na CLI para listar e trocar entre os modelos baixados em runtime, e `$env:CORVICODE_NUM_CTX` para ajustar o `num_ctx` (padrão `4096`).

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
ollama pull qwen2.5:3b

# 2. (Opcional) copie a configuração e ajuste o que precisar
Copy-Item .env.example .env

# 3. Compile e inicie a CLI
dotnet build CorviCode.slnx --configuration Debug
dotnet run --project src/CorviCode.csproj
```

Saia com `/sair` ou `/exit`: o processo encerra; o Ollama continua aberto para a próxima execução, a menos que `OLLAMA_STOP_ON_EXIT=1`.

Para validar o ambiente sem abrir o REPL:

```powershell
dotnet run --project src/CorviCode.csproj -- -s   # mostra a configuração resolvida
dotnet run --project src/CorviCode.csproj -- -m list   # lista os modelos do Ollama
```

> **Tool calling:** o padrão `qwen2.5:3b` pertence à família `qwen2.5`, detectada como compatível com ferramentas. Outro exemplo: `CORVICODE_MODEL=qwen3:4b`. Na CLI, `/model` lista os modelos baixados no Ollama e `/model <nome>` (ou `/model <número>`) troca o modelo ativo da sessão sem reiniciar o host.

## Como funciona em execução

```text
corvi (ou dotnet run --project src/CorviCode.csproj)
  └─> Program.cs -> CliOptions.Parse -> dispatch (decisão D1)
        ├─> TUI (padrão): TuiApplication -> TurnService compartilhado (src/App)
        ├─> REPL (--mini): CliApplication -> TurnService compartilhado (src/App)
        ├─> eventos: TuiEventSink / CliEventSink (IEventSink) -> Terminal.Gui / console
        ├─> OllamaBootstrapper (provedor local, em background)
        └─> one-shot: -m list / -s / --migrate / -h
```

- Sem flags, `corvi` abre a TUI; sem terminal interativo, cai para o REPL.
- Com --migrate, executa as migrações SQLite e encerra.
- O stdout é reservado à interface; logs e diagnósticos vão para arquivos.
- O bootstrap reaproveita um Ollama já aberto e só inicia ollama serve quando não há instância respondendo (OLLAMA_AUTO_START=1).
- Eventos de um mesmo correlationId chegam em ordem; turnos diferentes podem intercalar, mas o agente executa um por vez.
## Depuração no VS Code

A configuração em .vscode/launch.json é **corvi (TUI)**, com console: integratedTerminal:

| Configuração (F5) | O que abre |
|---|---|
| **corvi (TUI)** | Depura a TUI (padrão do `corvi`) e o Core no mesmo processo; sem TTY, abre o REPL. |

- O preLaunchTask (uild-debug) encerra processos de depuração anteriores e compila a solution em Debug.
- Logs continuam em rtifacts/debug/.

## Solução de problemas

- **Acentos ou emoji aparecem como quadrado com “?”:** falta cobertura da fonte do terminal. Use o Windows Terminal (ou uma fonte com Cascadia/Nerd Font).
- **Ctrl+C não cancela o turno:** o cancelamento usa Console.CancelKeyPress; em consoles sem suporte (ex.: stdin redirecionado), use /sair para encerrar.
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
formato dos transcripts.

## Controles

### TUI (padrão)

| Comando | Ação |
|---|---|
| /sair ou /exit | Encerra a TUI. |
| / | Abre o menu de comandos (digite para filtrar). |
| /model ou /model <nome ou número> | Lista/troca o modelo ativo. |
| /clear | Limpa o contexto da conversa. |
| Y / N / Esc | Aprova ou nega uma ferramenta sensível (precedência absoluta). |
| Esc | Cancela o turno em geração. |
| Ctrl+C | Copia a seleção; sem seleção, cancela o turno; nunca encerra. |
| Ctrl+T / Ctrl+W | Nova aba / fecha a aba ativa. |
| Alt+1..9 · Ctrl+PgUp · Ctrl+PgDn | Ativa ou cicla as abas. |
| Ctrl+O | Picker de sessões salvas. |
| Ctrl+Y | Copia o ID da sessão ativa. |
| Ctrl+V · Ctrl+P · Ctrl+L | Colar · focar o prompt · limpar contexto. |
| PgUp / PgDn · Ctrl+End | Rola o histórico. |

O mapa completo de teclado da TUI está em `docs/BacklogTUI.md` (local, ignorado pelo Git).

### REPL (`--mini`)

| Comando | Ação |
|---|---|
| /sair ou /exit | Encerra o REPL. |
| /help | Mostra os comandos do REPL. |
| /model | Lista os modelos instalados. |
| /model <nome ou número> | Troca o modelo ativo. |
| /clear | Limpa o contexto da conversa. |
| Ctrl+C (turno ativo) | Cancela o turno em geração. |
| Ctrl+C (ocioso) ou EOF no stdin | Encerra o REPL. |
| Y / N / Esc | Aprova ou nega uma ferramenta sensível. Negar é o padrão. |
## Ferramentas e segurança

| Ferramenta | O que faz | Limite / decisão |
|---|---|---|
| `read_file` | Lê arquivos por faixa de linhas. | Respeita `CORVICODE_WORKSPACE` e limite de bytes. |
| `search_code` | Busca texto literal respeitando `.gitignore`. | Timeout e número máximo de resultados. |
| `list_directory` | Lista pastas e arquivos com profundidade limitada. | Respeita `.gitignore`, sandbox e limite de itens. |
| `edit_file` | Cria arquivos (`create_file`) e edita por trecho ou número de linha. | Exige aprovação; grava de forma atômica com backup em caso de falha. |
| `execute_shell` | Executa comando sem shell automático. | Desativada por padrão; habilite com `CORVICODE_ALLOW_SHELL=1`. |

Regras transversais:

- `WorkspaceSandboxPolicy` bloqueia `..`, caminhos absolutos fora da raiz e comandos destrutivos;
- ferramentas de escrita e shell emitem `tool_request`; sem resposta em 30 s, a decisão é negação;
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

- restore, build e testes da solução .NET;
- guardrails de arquitetura e de constantes;
- smoke test do empacotamento do pacote portátil;
- geração e validação do pacote portátil.

O status atual pode ser acompanhado pelo badge no início deste documento. A existência de uma etapa no workflow não substitui a leitura dos testes para entender exatamente os cenários cobertos.

## Verificação

```powershell
# CLI corvi (.NET)
dotnet build CorviCode.slnx -c Debug
dotnet test CorviCode.slnx -c Debug

# Empacotamento portátil (sem instalador)
pwsh scripts/package-release.ps1 -Version 0.1.0 -SkipInstaller -Zip
```


