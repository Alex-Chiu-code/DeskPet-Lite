// DeskPet-Lite × OpenCode V2：只把事件元數據交給共同的 deskpet-lite-hook.py。
import { spawn } from "node:child_process"
import { existsSync } from "node:fs"
import { homedir } from "node:os"
import { join } from "node:path"

const HOST = "opencode"

function modelName(model) {
  if (!model) return ""
  if (typeof model === "string") return model
  const provider = String(model.providerID || model.provider || "")
  const id = String(model.modelID || model.id || "")
  return provider && id ? `${provider}/${id}` : id || provider
}

function sessionID(properties) {
  return String(properties?.sessionID || properties?.info?.id || properties?.id || "")
}

function createSender() {
  let chain = Promise.resolve()
  let closed = false
  let active = null

  function dispatch(event) {
    if (closed) return Promise.resolve()
    const root = process.env.DESKPET_LITE_DATA_DIR || (process.platform === "win32"
      ? join(process.env.LOCALAPPDATA || join(homedir(), "AppData", "Local"), "DeskPet-Lite")
      : join(homedir(), "Library", "Application Support", "DeskPet-Lite"))
    const hook = process.env.DESKPET_LITE_HOOK || join(root, "deskpet-lite-hook.py")
    if (!existsSync(hook)) return Promise.resolve()
    const python = process.env.DESKPET_LITE_PYTHON || (process.platform === "win32"
      ? join(process.env.LOCALAPPDATA || join(homedir(), "AppData", "Local"), "Programs", "DeskPet-Lite", "python", "python.exe")
      : "python3")

    return new Promise((resolve) => {
      let child
      try {
        child = spawn(python, [hook, HOST], { stdio: ["pipe", "ignore", "ignore"], windowsHide: true })
      } catch {
        resolve()
        return
      }
      active = child
      let finished = false
      const timer = setTimeout(() => {
        try { child.kill() } catch {}
        finish()
      }, 8000)
      function finish() {
        if (finished) return
        finished = true
        clearTimeout(timer)
        if (active === child) active = null
        resolve()
      }
      child.on("error", finish)
      child.on("exit", finish)
      child.stdin.on("error", () => {})
      child.stdin.end(JSON.stringify(event))
    })
  }

  function send(name, sid, fields = {}) {
    if (closed) return
    const event = { hook_event_name: name, session_id: String(sid || "") }
    for (const key of ["model", "tool_name", "notification_type", "trigger"]) {
      if (fields[key]) event[key] = String(fields[key])
    }
    chain = chain.then(() => dispatch(event)).catch(() => {})
  }
  send.close = () => {
    closed = true
    try { active?.kill() } catch {}
  }
  return send
}

const PROMPT_WAIT = 300   // 提問等 context 鉤子最多這麼久（毫秒），見 setup
const STOP_WAIT = 3000    // 子會話都結束後，父會話這麼久（毫秒）沒接著幹就補報完成，見 sessionTracker

// 這份插件認得哪些會話（實測 OpenCode 2.3.2）：
// - 服務端給每個打開過的項目各加載一份全局插件（實測 3 份），事件流每份都收到全部事件。
//   session.execution.* 之類不帶 location，按項目過濾攔不住，每份都轉發就成了 3 條 Stop。
//   所以只轉發認得的會話：帶本項目 location 的 session.created 裡看到的，或本份插件的鉤子裡出現過的
//   （prompt / context / tool 鉤子只在會話所在項目那份插件裡觸發）。沒有 location 的舊版本（拿不到目錄）照舊全轉發。
// - 子會話（task 派出去的）：父會話一直演「派小幫手」，到子會話結束（SubagentStop）為止。
//   子會話自己的提問、模型、工具都不報：它的提問不是用戶發的，它的讀寫一報就把「派小幫手」蓋掉了。
//   OpenCode 的 task 是異步的：派出去後父會話這一輪馬上就「完成」了（execution.succeeded），子會話的結果之後再送回來、
//   父會話接著幹。所以父會話還有子會話在跑時，它的完成先壓著；子會話都結束後父會話 STOP_WAIT 內沒接著幹，才補報 Stop。
function sessionTracker(locationDirectory) {
  const owned = new Set()
  const parents = new Map()
  const heldStops = new Map()   // 父會話 → 壓著的完成（true）或補報的計時器
  const trim = (set) => { if (set.size > 1000) set.delete(set.values().next().value) }
  return {
    own(sid) { if (sid) { owned.add(sid); trim(owned) } },
    owns(sid) { return !locationDirectory || owned.has(sid) },
    addChild(sid, parent) { parents.set(sid, parent); if (parents.size > 1000) parents.delete(parents.keys().next().value) },
    parentOf(sid) { return parents.get(sid) },
    dropChild(sid) { parents.delete(sid) },
    hasChildren(parent) { for (const p of parents.values()) if (p === parent) return true; return false },
    holdStop(parent) { heldStops.set(parent, true) },
    // 子會話都結束了：父會話 STOP_WAIT 內沒接著幹就補報
    releaseStop(parent, send) {
      if (heldStops.get(parent) !== true) return
      heldStops.set(parent, setTimeout(() => { heldStops.delete(parent); send("Stop", parent) }, STOP_WAIT))
    },
    // 父會話自己接著幹了 / 真的完成了：不用補報
    cancelStop(parent) { const t = heldStops.get(parent); if (t !== undefined) { clearTimeout(t); heldStops.delete(parent) } },
    close() { for (const t of heldStops.values()) clearTimeout(t); heldStops.clear() },
  }
}

function v2Events(send, locationDirectory, sessions = sessionTracker(locationDirectory)) {
  const seen = new Set()
  return (event) => {
    if (!event) return
    // 共享服務端可能給多個項目各裝一份全局插件：只處理當前實例所在項目的事件。
    if (locationDirectory && event.location?.directory && event.location.directory !== locationDirectory) return
    if (event.id) {
      if (seen.has(event.id)) return
      seen.add(event.id)
      if (seen.size > 1000) seen.delete(seen.values().next().value)
    }
    const p = event.data || event.properties || {}
    const sid = event.type?.startsWith("form.") && p.form ? String(p.form.sessionID || "") : sessionID(p)
    if (event.location?.directory) sessions.own(sid)
    else if (!sessions.owns(sid)) return
    switch (event.type) {
      case "session.created":
        if (p.parentID) {
          sessions.addChild(sid, String(p.parentID))
          send("SubagentStart", p.parentID, { model: modelName(p.model) })
        } else {
          send("SessionStart", sid, { model: modelName(p.model) })
        }
        break
      case "session.model.selected":
        if (!sessions.parentOf(sid)) send("ModelChanged", sid, { model: modelName(p.model) })
        break
      case "session.execution.succeeded":
      case "session.execution.failed":
      case "session.execution.interrupted": {
        const parent = sessions.parentOf(sid)
        if (parent) {
          sessions.dropChild(sid)
          send("SubagentStop", parent)
          if (!sessions.hasChildren(parent)) sessions.releaseStop(parent, send)
          break
        }
        sessions.cancelStop(sid)
        if (event.type === "session.execution.succeeded" && sessions.hasChildren(sid)) {
          sessions.holdStop(sid)
          break
        }
        send(event.type === "session.execution.succeeded" ? "Stop"
          : event.type === "session.execution.failed" ? "StopFailure" : "Interrupt", sid)
        break
      }
      case "session.deleted": {
        const parent = sessions.parentOf(sid)
        sessions.dropChild(sid)
        send(parent ? "SubagentStop" : "SessionEnd", parent || sid)
        break
      }
      case "session.compaction.started":
        send("PreCompact", sid)
        break
      case "session.compaction.ended":
        send("PostCompact", sid, { trigger: p.reason || "auto" })
        break
      case "session.compaction.failed":
        send("PostToolUseFailure", sid)
        break
      case "permission.asked":
        send("Notification", sid, { notification_type: "permission_prompt" })
        break
      case "permission.replied":
        send("PermissionResult", sid)
        break
      case "form.created": {
        const formSession = String(p.form?.sessionID || "")
        if (formSession && formSession !== "global") {
          send("Notification", formSession, { notification_type: "permission_prompt" })
        }
        break
      }
      case "form.replied":
      case "form.cancelled":
        send("PermissionResult", sid)
        break
    }
  }
}

export default {
  id: "deskpet-lite",

  async setup(ctx) {
    const send = createSender()
    const sessions = sessionTracker(ctx.location?.directory)
    const onEvent = v2Events(send, ctx.location?.directory, sessions)
    const controller = new AbortController()

    // 子會話的 prompt 鉤子比它的 session.created 事件先到（實測差幾十毫秒），當時還認不出是子會話。
    // 所以提問先壓著：等到這個會話的 context 鉤子（帶模型，緊跟著就來）再決定，PROMPT_WAIT 內沒等到也照發
    const pending = new Map()
    function flushPrompt(sid, model) {
      clearTimeout(pending.get(sid))
      pending.delete(sid)
      if (!sessions.parentOf(sid)) send("UserPromptSubmit", sid, { model })
    }
    // context 鉤子每一步都來（每個工具做完緊跟著一次，實測只隔二三十毫秒）。每次都報 BeforeModel 的話，
    // 桌寵 0.3 秒讀一次狀態，剛報的讀文件、跑命令、派小幫手就被「思考」蓋掉，一個都看不到。
    // 工具做完本來就會回到思考（PostToolUse），所以只在一輪開頭（剛提問）和換了模型時報
    const lastModel = new Map()
    await ctx.session.hook("prompt", (event) => {
      const sid = String(event?.sessionID || "")
      sessions.own(sid)
      sessions.cancelStop(sid)
      lastModel.delete(sid)
      clearTimeout(pending.get(sid))
      pending.set(sid, setTimeout(() => flushPrompt(sid, ""), PROMPT_WAIT))
    })
    await ctx.session.hook("context", (event) => {
      const sid = String(event?.sessionID || "")
      sessions.own(sid)
      const model = modelName(event?.model)
      if (pending.has(sid)) flushPrompt(sid, model)
      if (sessions.parentOf(sid)) return   // 子會話：父會話在演派小幫手，它的模型也不能把父會話的角色換掉
      sessions.cancelStop(sid)
      if (lastModel.has(sid) && lastModel.get(sid) === model) return
      lastModel.set(sid, model)
      if (lastModel.size > 1000) lastModel.delete(lastModel.keys().next().value)
      send("BeforeModel", sid, { model })
    })
    const tool = (name) => (event) => {
      const sid = String(event?.sessionID || "")
      sessions.own(sid)
      if (sessions.parentOf(sid)) return   // 子會話的工具：不蓋掉父會話的派小幫手
      sessions.cancelStop(sid)
      send(name, sid, { tool_name: String(event?.tool || "") })
    }
    const before = tool("PreToolUse"), after = tool("PostToolUse"), failed = tool("PostToolUseFailure")
    await ctx.tool.hook("execute.before", before)
    await ctx.tool.hook("execute.after", (event) => (event?.status === "error" ? failed : after)(event))

    void (async () => {
      try {
        for await (const event of ctx.event.subscribe({ signal: controller.signal })) onEvent(event)
      } catch {
        if (!controller.signal.aborted) {
          // 事件流斷開不能讓插件的其他鉤子失效；OpenCode 重載插件時會重新訂閱。
        }
      }
    })()

    return () => {
      controller.abort()
      for (const timer of pending.values()) clearTimeout(timer)
      pending.clear()
      sessions.close()
      send.close()
    }
  },
}
