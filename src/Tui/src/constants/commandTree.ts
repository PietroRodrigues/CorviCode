// Árvore visual do menu "/" da TUI.
// Origem: menu de comandos exibido no terminal
// Finalidade: navegação local; ações reais são despachadas pelo controlador.
// Convenção: "description" é o rótulo claro à esquerda; o lado direito da
// linha exibe o segmento técnico (ou o estado ativo, calculado no reducer).
export const COMMAND_TREE = [
  {
    segment: "modelos",
    command: "/modelos",
    description: "Modelos & Provedores",
    kind: "group",
    children: [
      {
        segment: "model",
        command: "/modelos/model",
        description: "Modelo ativo",
        kind: "group",
        children: [
          {
            segment: "select",
            command: "/modelos/model/select",
            description: "Selecionar modelo (/api/tags)",
            kind: "selection",
            source: "ollamaModels"
          },
          {
            segment: "params",
            command: "/modelos/model/params",
            description: "Parâmetros de execução (num_ctx / think)",
            kind: "info",
            source: "modelParams"
          },
          {
            segment: "default",
            command: "/modelos/model/default",
            description: "Definir como padrão",
            kind: "action",
            action: "modelDefault"
          }
        ]
      },
      {
        segment: "providers",
        command: "/modelos/providers",
        description: "Provedores",
        kind: "group",
        children: [
          {
            segment: "list",
            command: "/modelos/providers/list",
            description: "Ver provedores disponíveis",
            kind: "selection",
            source: "providers"
          },
          {
            segment: "connect",
            command: "/modelos/providers/connect",
            description: "Conectar um provedor",
            kind: "connect",
            source: "providers"
          },
          {
            segment: "status",
            command: "/modelos/providers/status",
            description: "Status dos provedores",
            kind: "info",
            source: "providerStatus"
          }
        ]
      },
      {
        segment: "local-models",
        command: "/modelos/local-models",
        description: "Modelos locais (Ollama)",
        kind: "group",
        children: [
          {
            segment: "list",
            command: "/modelos/local-models/list",
            description: "Modelos baixados no PC",
            kind: "selection",
            source: "localModels"
          },
          {
            segment: "pull",
            command: "/modelos/local-models/pull",
            description: "Baixar novo modelo (ollama pull)",
            kind: "local-add"
          },
          {
            segment: "endpoint",
            command: "/modelos/local-models/endpoint",
            description: "Endpoint do Ollama",
            kind: "info",
            source: "ollamaEndpoint"
          }
        ]
      }
    ]
  },
  {
    segment: "agents",
    command: "/agents",
    description: "Agentes",
    kind: "group",
    children: [
      {
        segment: "switch",
        command: "/agents/switch",
        description: "Trocar agente ativo",
        kind: "selection",
        source: "agents"
      },
      {
        segment: "subagents",
        command: "/agents/subagents",
        description: "Subagentes",
        kind: "selection",
        source: "subagents"
      },
      {
        segment: "rules",
        command: "/agents/rules",
        description: "Comportamento & Regras",
        kind: "group",
        children: [
          {
            segment: "prompt",
            command: "/agents/rules/prompt",
            description: "Ver prompt de sistema",
            kind: "info",
            source: "agentPrompt"
          },
          {
            segment: "permissions",
            command: "/agents/rules/permissions",
            description: "Permissões de ferramentas",
            kind: "info",
            source: "toolSafety"
          },
          {
            segment: "steps",
            command: "/agents/rules/steps",
            description: "Limite de passos do loop",
            kind: "info",
            source: "agentSteps"
          }
        ]
      }
    ]
  },
  {
    segment: "session",
    command: "/session",
    description: "Sessões",
    kind: "group",
    children: [
      {
        segment: "new",
        command: "/session/new",
        description: "Nova sessão",
        kind: "action",
        action: "new"
      },
      {
        segment: "resume",
        command: "/session/resume",
        description: "Retomar sessão salva",
        kind: "action",
        action: "open"
      },
      {
        segment: "rename",
        command: "/session/rename",
        description: "Renomear sessão atual",
        kind: "action",
        action: "rename"
      },
      {
        segment: "clear",
        command: "/session/clear",
        description: "Limpar mensagens da conversa",
        kind: "action",
        action: "clear"
      },
      {
        segment: "context",
        command: "/session/context",
        description: "Inspecionar contexto e tokens",
        kind: "info",
        source: "sessionContext"
      }
    ]
  },
  {
    segment: "system",
    command: "/system",
    description: "Sistema",
    kind: "group",
    children: [
      {
        segment: "theme",
        command: "/system/theme",
        description: "Aparência",
        kind: "group",
        children: [
          {
            segment: "colors",
            command: "/system/theme/colors",
            description: "Tema / cores da TUI",
            kind: "selection",
            source: "appearances"
          },
          {
            segment: "density",
            command: "/system/theme/density",
            description: "Densidade do HUD",
            kind: "info",
            source: "hudDensity"
          }
        ]
      },
      {
        segment: "keys",
        command: "/system/keys",
        description: "Atalhos de teclado",
        kind: "group",
        children: [
          {
            segment: "help",
            command: "/system/keys/help",
            description: "Ver mapa de teclas",
            kind: "info",
            source: "keymap"
          }
        ]
      },
      {
        segment: "doctor",
        command: "/system/doctor",
        description: "Diagnóstico do Harness",
        kind: "group",
        children: [
          {
            segment: "backend",
            command: "/system/doctor/backend",
            description: "Status do backend .NET 11",
            kind: "info",
            source: "systemHealth"
          },
          {
            segment: "logs",
            command: "/system/doctor/logs",
            description: "Logs recentes / versão",
            kind: "info",
            source: "systemLogs"
          }
        ]
      }
    ]
  },
  {
    segment: "exit",
    command: "/exit",
    description: "Sair",
    kind: "group",
    children: [
      {
        segment: "quit",
        command: "/exit/quit",
        description: "Encerrar CorviCode",
        kind: "action",
        action: "quit"
      }
    ]
  }
] as const