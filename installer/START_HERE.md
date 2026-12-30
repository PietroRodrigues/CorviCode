# CorviCode — primeiros passos

Este pacote contém o CorviCode em .NET self-contained (TUI + REPL no mesmo processo). **Você não precisa instalar .NET.**

Você ainda precisa ter o **Ollama** instalado no computador, porque é ele que executa o modelo de IA. O CorviCode não instala o Ollama.

Este guia vale tanto para o **zip portátil** quanto para o **instalador**.

## Como abrir

**Zip portátil:** extraia o arquivo para uma pasta (por exemplo, `C:\CorviCode`) e execute:

```text
corvi.cmd
```

**Instalador:** use o atalho **CorviCode** no Menu Iniciar (ou o atalho na área de trabalho, se você habilitou essa opção). Também é possível executar:

```text
corvi
```

O diretório atual do terminal é usado como workspace.

## Primeira execução

1. Instale o Ollama: https://ollama.com/download
2. Baixe o modelo padrão abrindo um terminal e executando (o `corvi` também instala/inicia o Ollama e baixa o modelo automaticamente se faltarem):

   ```powershell
   ollama pull qwen2.5:3b
   ```

3. (Opcional) copie `.env.example` para `.env` na pasta da instalação e ajuste `CORVICODE_MODEL`, `OLLAMA_BASE_URL` ou outros parâmetros.

Para usar ferramentas como `read_file` com chamadas de função, escolha um modelo com suporte a tool calling, por exemplo:

```powershell
CORVICODE_MODEL=qwen3-6b-iq2-local
```

## Durante o uso

| Comando | Ação |
|---|---|
| `/sair` ou `/exit` | Encerra o CorviCode. |
| `/` | Abre o menu de comandos da TUI. |
| `/model` | Lista os modelos instalados. |
| `/model <nome ou número>` | Troca o modelo ativo. |
| `/clear` | Limpa o contexto da conversa. |
| `Y` / `N` / `Esc` | Aprova ou nega uma ferramenta sensível. |
| `Esc` | Cancela o turno em geração. |
| `Ctrl+C` | Copia a seleção; cancela o turno; nunca encerra (use `/sair`). |
| `Ctrl+T` / `Ctrl+W` | Nova aba / fecha a aba ativa. |
| `Ctrl+O` | Abre as sessões salvas. |

No REPL (`corvi --mini`), `Ctrl+C` ocioso encerra o programa.

Conversas ficam em `.corvicode/sessions/` dentro do diretório de trabalho (`CORVICODE_WORKSPACE`). Logs de diagnóstico ficam em `artifacts/debug/`.

## Se algo aparecer estranho ao abrir

Se você ver uma tela com texto de erro (stack trace) em vez da tela inicial do **CorviCode**, o pacote pode estar desatualizado. Baixe a versão mais recente da página de releases e substitua a pasta (zip portátil) ou execute o instalador novamente.

## Pasta da instalação ou extração

```text
%LOCALAPPDATA%\Programs\CorviCode\
├── corvi.cmd              launcher padrão (TUI/REPL + Core no mesmo processo)
├── backend\              CorviCode .NET self-contained (Core embutido)

├── .env.example          modelo de configuração
├── README.md             documentação do projeto
└── START_HERE.md         este guia
```

## Modos de execução

| Script | Uso |
|---|---|
| `corvi.cmd` | Padrão: abre a TUI (Terminal.Gui); sem terminal interativo, cai para o REPL. |

Para desinstalar o instalador, use **Adicionar ou remover programas** no Windows. No zip portátil, basta apagar a pasta extraída. Os logs gerados em `artifacts/` são removidos junto.

