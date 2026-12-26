# CorviCode — primeiros passos

Este pacote já contém o launcher e a TUI em .NET self-contained. **Você não precisa instalar .NET.**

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
   ollama pull qwen3:4b
   ```

3. (Opcional) copie `.env.example` para `.env` na pasta da instalação e ajuste `PI_MODEL`, `OLLAMA_BASE_URL` ou outros parâmetros.

Para usar ferramentas como `read_file` com chamadas de função, escolha um modelo com suporte a tool calling, por exemplo:

```powershell
PI_MODEL=qwen3-6b-iq2-local
```

## Durante o uso

| Comando | Ação |
|---|---|
| `/sair` ou `/exit` | Encerra o CorviCode. |
| `Ctrl+P` | Foca o campo de texto. |
| `Ctrl+L` | Limpa o contexto da conversa. |
| `Ctrl+C` | Copia seleção ou cancela o turno; não encerra o programa. |
| `Y` / `N` / `Esc` | Aprova ou nega uma ferramenta sensível. |

Conversas ficam em `.corvicode/sessions/` dentro do diretório de trabalho (`PI_WORKSPACE`). Logs de diagnóstico ficam em `artifacts/debug/`.

## Se algo aparecer estranho ao abrir

Se você ver uma tela com texto de erro (stack trace) em vez do título **Pi — Assistente local**, o pacote pode estar desatualizado. Baixe a versão mais recente da página de releases e substitua a pasta (zip portátil) ou execute o instalador novamente.

## Pasta da instalação ou extração

```text
%LOCALAPPDATA%\CorviCode\
├── corvi.cmd              launcher padrão (TUI + Core no mesmo processo)
├── corvi-service.cmd      inicia só o serviço local (--serve)
├── backend\              launcher .NET self-contained
├── tui\                  TUI .NET self-contained (Core embutido)
├── .env.example          modelo de configuração
├── README.md             documentação do projeto
└── START_HERE.md         este guia
```

## Modos de execução

| Script | Uso |
|---|---|
| `corvi.cmd` | Padrão: abre a TUI com o Core no mesmo processo. |
| `corvi-service.cmd` | Sobe apenas o serviço local em loopback (`--serve`). Útil para depuração ou anexar depois. |

Para desinstalar o instalador, use **Adicionar ou remover programas** no Windows. No zip portátil, basta apagar a pasta extraída. Os logs gerados em `artifacts/` são removidos junto.

