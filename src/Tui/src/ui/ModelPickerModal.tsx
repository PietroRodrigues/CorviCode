// Seletor de modelos instalados no Ollama. A lista é enviada pelo backend via
// model_list_result; Enter ou /model <nome|índice> troca o modelo da sessão.
import { createMemo, For, Show } from "solid-js"
import { COLORS, COMMANDS, LAYOUT, LIMITS, TEXT } from "../constants"
import type { ModelListEntryPayload } from "../protocol/schema"
import { windowBounds } from "./menuLayout"
import {
  formatModelDetail,
  modelPickerRows,
  modelPickerWarning,
  type ModelPickerState
} from "./modelPicker"
import { markerOf } from "./theme"

interface ModelPickerModalProps {
  readonly state: ModelPickerState
  readonly onType: (value: string) => void
  readonly onSubmit: () => void
  readonly onCancel: () => void
  readonly onPick: (name: string) => void
}

export function ModelPickerModal(props: ModelPickerModalProps) {
  const rows = createMemo(() => modelPickerRows(props.state))
  const bounds = createMemo(() =>
    windowBounds(props.state.index, rows().length, LAYOUT.sessionModalMaxRows)
  )
  const visible = createMemo(() => rows().slice(bounds().start, bounds().end))
  const warning = createMemo(() => modelPickerWarning(props.state))
  const height = () =>
    LAYOUT.sessionModalHeaderLines +
    Math.max(LIMITS.minimumRows, visible().length, warning().length > LIMITS.zero ? LIMITS.one : LIMITS.zero) +
    LAYOUT.sessionModalFooterLines

  const label = (entry: ModelListEntryPayload, position: number, selected: boolean) =>
    `${markerOf(entry.active, selected)}${TEXT.common.separator}${position}${TEXT.common.separator}${entry.name}`

  return (
    <box
      border
      borderStyle={COMMANDS.apiValues.single}
      borderColor={COLORS.accent}
      style={{
        width: LAYOUT.fullWidth,
        height: height(),
        flexDirection: COMMANDS.apiValues.column,
        backgroundColor: COLORS.background,
        paddingLeft: LAYOUT.one,
        paddingRight: LAYOUT.one
      }}
    >
      <box
        style={{
          width: LAYOUT.fullWidth,
          height: LAYOUT.lineHeight,
          flexDirection: COMMANDS.apiValues.row
        }}
      >
        <text content={TEXT.modelPicker.title} fg={COLORS.accent} />
        <box style={{ flexGrow: LAYOUT.one }} />
        <box
          style={{ width: LAYOUT.searchBoxWidth, height: LAYOUT.lineHeight }}
          onMouseDown={props.onCancel}
        >
          <text content={TEXT.modelPicker.close} fg={COLORS.muted} />
        </box>
      </box>

      <box
        style={{
          width: LAYOUT.fullWidth,
          height: LAYOUT.lineHeight,
          flexDirection: COMMANDS.apiValues.row
        }}
      >
        <Show when={props.state.activeModel.length > LIMITS.zero}>
          <text content={TEXT.modelPicker.activePrefix} fg={COLORS.muted} />
          <text content={props.state.activeModel} fg={COLORS.success} />
        </Show>
      </box>

      <box
        style={{
          width: LAYOUT.fullWidth,
          height: LAYOUT.lineHeight,
          flexDirection: COMMANDS.apiValues.row
        }}
      >
        <text content={TEXT.modelPicker.label} fg={COLORS.muted} />
        <input
          value={props.state.query}
          focused
          placeholder={TEXT.modelPicker.placeholder}
          placeholderColor={COLORS.muted}
          style={{
            flexGrow: LAYOUT.one,
            backgroundColor: COLORS.panelAlt,
            textColor: COLORS.text
          }}
          onInput={props.onType}
          onSubmit={props.onSubmit}
        />
      </box>

      <box style={{ height: LAYOUT.one }} />

      <Show when={warning().length === LIMITS.zero}>
        <For each={visible()}>
          {(row, offset) => {
            const selected = () => bounds().start + offset() === props.state.index
            return (
              <box
                style={{
                  width: LAYOUT.fullWidth,
                  height: LAYOUT.lineHeight,
                  flexDirection: COMMANDS.apiValues.row,
                  backgroundColor: selected() ? COLORS.panelAlt : COLORS.panel,
                  paddingLeft: LAYOUT.one,
                  paddingRight: LAYOUT.one
                }}
                onMouseDown={() => props.onPick(row.entry.name)}
              >
                <box style={{ width: LAYOUT.labelWidth, height: LAYOUT.lineHeight }}>
                  <text
                    content={label(row.entry, row.position, selected())}
                    fg={row.entry.active || selected() ? COLORS.accent : COLORS.text}
                  />
                </box>
                <box style={{ flexGrow: LAYOUT.one, height: LAYOUT.lineHeight }}>
                  <text
                    content={formatModelDetail(row.entry)}
                    fg={COLORS.muted}
                    textAlign={COMMANDS.apiValues.right}
                    style={{ width: LAYOUT.fullWidth }}
                  />
                </box>
              </box>
            )
          }}
        </For>
      </Show>
      <Show when={warning().length > LIMITS.zero}>
        <text
          content={warning()}
          fg={props.state.ok ? COLORS.muted : COLORS.error}
        />
      </Show>

      <box style={{ height: LAYOUT.one }} />
      <text content={TEXT.modelPicker.hint} fg={COLORS.muted} />
    </box>
  )
}
