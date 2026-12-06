// 由 tools/integrate.py 在接入時填寫本機路徑。僅通過官方 SDK 觀察事件和執行本地橋接。
// 契約：CC GUI SDK >= 0.3.24，不訪問對話、工具參數、命令正文、錯誤正文或憑據。
const CONFIG = null

export default function activate(ctx) {
  if (!CONFIG) throw new Error('請在 DeskPet-Lite 的「設置 → 接入 AI」中接入 CC GUI')
  const runs = new Map(), selections = new Map()
  let activeSelection = null, disposed = false, queue = Promise.resolve()
  const keyOf = (engine, session) => JSON.stringify([engine, session])
  const quotePS = value => "'" + String(value).replaceAll("'", "''") + "'"
  // SDK 的工具顯示名可能是「Read · 正在讀取某路徑」；只轉發開頭的工具標識。
  const toolId = value => {
    const name = String(value || '').split(/[·\s]/, 1)[0]
    return /^[-a-zA-Z0-9_.:]+$/.test(name) ? name.slice(0, 60) : ''
  }

  function selection(e) {
    if (!e || typeof e.engine !== 'string') return
    activeSelection = e
    const model = typeof e.model === 'string' ? e.model : ''
    selections.set(keyOf(e.engine, e.sessionId), model)
    if (selections.size > 200) selections.delete(selections.keys().next().value)
    const next = model || e.engine
    for (const run of runs.values()) {
      if (run.done || run.engine !== e.engine) continue
      // null 也可能代表另一個新建標籤，不能覆蓋已有明確會話的輪次。
      if (run.sessionId && run.sessionId !== e.sessionId) continue
      if (!run.sessionId && e.sessionId) run.sessionId = e.sessionId
      if (run.model === next) continue
      // 只讓舊角色退場；不帶 turn_id，避免把仍在進行的輪次記成已結束。
      send(run, 'SessionEnd', '', true)
      run.model = next
    }
  }
  ctx.events.on('session://activated', selection)
  ctx.events.on('session://selection-changed', selection)

  function send(run, name, tool = '', closing = false) {
    const payload = { hook_event_name: name, session_id: run.sid, model: run.model, tool_name: tool.slice(0, 60) }
    if (!closing) payload.turn_id = run.turnId
    // 串行交給同一份鉤子：快速的命令完成、輪次完成不能越過工具開始事件。
    queue = queue.then(async () => {
      if (disposed) return
      // Windows PowerShell 5.1 還會在調用原生程序時剝掉 JSON 的雙引號；
      // 即便命令本身用了 EncodedCommand，事件參數也必須單獨用 UTF-8 base64 編碼。
      const encoded = btoa(String.fromCharCode(...new TextEncoder().encode(JSON.stringify(payload))))
      let bin = 'python3', args = [CONFIG.hook, 'ccgui', '--event-base64', encoded]
      if (CONFIG.windows) {
        // SDK 的 exec 授權只接受裸命令名；PowerShell 調用隨 DeskPet-Lite 安裝的 Python，
        // 不要求用戶另裝 Python 或 Node。單引號轉義後再用 UTF-16LE EncodedCommand 保留中文路徑。
        const script = '& ' + [CONFIG.python, ...args].map(quotePS).join(' ') + '; exit $LASTEXITCODE'
        let bytes = ''
        for (let i = 0; i < script.length; i++) {
          const n = script.charCodeAt(i)
          bytes += String.fromCharCode(n & 255, n >> 8)
        }
        bin = 'powershell'
        args = ['-NoProfile', '-NonInteractive', '-EncodedCommand', btoa(bytes)]
      }
      const result = await ctx.bridge.invoke('plugin_exec_run', {
        bin, args, env: { DESKPET_LITE_DATA_DIR: CONFIG.data, DESKPET_LITE_STATE_DIR: CONFIG.state,
          DESKPET_LITE_CCGUI_TOKEN: CONFIG.token, PYTHONUTF8: '1' }, timeoutMs: 5000,
      })
      if (result.code !== 0) throw new Error('DeskPet-Lite 橋接未完成（退出碼 ' + result.code + '）')
    }).catch(() => {
      // 不把宿主 / CLI 的錯誤正文帶入日誌，也不讓橋接故障影響 AI 的輪次。
      if (!disposed) console.warn('[DeskPet-Lite] 橋接未完成，請在 DeskPet-Lite 接入頁更新 CC GUI')
    })
  }

  function current(e) {
    const run = runs.get(e.runId)
    if (!run || run.done || run.turnId !== e.turnId || run.engine !== e.engine) return null
    if (e.sessionId) run.sessionId = e.sessionId
    return run
  }
  function finish(e, name) {
    const run = current(e)
    if (!run) return
    run.done = true
    send(run, name)
  }

  ctx.hooks.registerTurnHooks({
    onTurnStarted(e) {
      if (disposed || !e.runId || !e.turnId || !e.engine || runs.has(e.runId)) return
      const model = selections.get(keyOf(e.engine, e.sessionId))
        ?? (activeSelection?.engine === e.engine && activeSelection.sessionId === null ? activeSelection.model : '')
      const run = { engine: e.engine, sessionId: e.sessionId, turnId: e.turnId,
        sid: 'ccgui:' + keyOf(e.engine, e.sessionId || e.runId), model: model || e.engine, done: false }
      runs.set(e.runId, run)
      // 只裁剪已經結束的輪次；正在工作的會話不能被裁掉。
      if (runs.size > 200) for (const [id, old] of runs) {
        if (old.done) runs.delete(id)
        if (runs.size <= 200) break
      }
      send(run, 'UserPromptSubmit')
    },
    onRuntimeEvent(e) {
      if (disposed) return
      const run = current(e)
      if (!run) return
      switch (e.kind) {
        case 'command-started': send(run, 'PreToolUse', 'Bash'); break
        case 'file-changed': send(run, 'PreToolUse', 'Edit'); break
        case 'command-finished':
          send(run, e.status === 'failed' ? 'PostToolUseFailure' : 'PostToolUse', 'Bash'); break
        case 'tool-finished':
          send(run, e.status === 'failed' ? 'PostToolUseFailure' : 'PostToolUse', toolId(e.toolName)); break
        case 'permission-requested': send(run, 'PermissionRequest', toolId(e.tool)); break
        case 'assistant-completed': finish(e, 'Stop'); break
        case 'turn-cancelled': finish(e, 'Interrupt'); break
        case 'turn-failed': finish(e, 'StopFailure'); break
        case 'runtime-exited': finish(e, e.exitCode === 0 ? 'Stop' : 'StopFailure'); break
      }
    },
    afterTurn(e) {
      if (!disposed) finish(e, e.status === 'failed' ? 'StopFailure' : e.status === 'cancelled' ? 'Interrupt' : 'Stop')
    },
  })
  ctx.hooks.registerSessionHooks({
    onClosed(e) {
      if (disposed || !e.sessionId) return
      const closed = new Map()
      for (const [id, run] of runs) if (run.engine === e.engine && run.sessionId === e.sessionId) {
        // 每個角色都要關閉；最近用過的模型最後發送，保留正確的宿主映射。
        const key = keyOf(run.sid, run.model)
        closed.delete(key)
        closed.set(key, run)
        runs.delete(id)
      }
      for (const run of closed.values()) send(run, 'SessionEnd', '', true)
      selections.delete(keyOf(e.engine, e.sessionId))
    },
  })
  // SDK 自動回收註冊的 hooks / events；阻止尚未發出的異步橋接。
  return () => { disposed = true; runs.clear(); selections.clear() }
}
