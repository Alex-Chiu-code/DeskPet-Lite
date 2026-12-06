// 介面語言（DeskPet-Lite）。程式裡的文字都是繁體；設定切到简体時，把畫面上「顯示出來的字」逐字換成简体
// （對照表 lang-t2s.js，只換顯示，不動程式裡的字串，所以判斷邏輯不受影響）。切回繁體時把換過的字還原，不用重新載入。
// 繁體（預設）時什麼都不裝，沒有額外成本。
//
// 語言記在 localStorage（同一個 WebView2 資料夾裡的頁面共用），頁面一載入就能照著顯示，不會先閃一下繁體；
// 外殼（Lang.cs）是正本：切換時對每個開著的視窗呼叫 setLang()，每個頁面載完也會再對一次。
// 每個頁面要在 <head> 最前面依序載入 lang-t2s.js、lang.js。
(function () {
  if (window.setLang) return
  const MAP = window.__deskpetT2S || {}
  const KEY = 'deskpet-lang'
  const ATTRS = ['title', 'placeholder', 'aria-label', 'alt']
  const SKIP_TAGS = new Set(['SCRIPT', 'STYLE', 'TEXTAREA', 'INPUT', 'NOSCRIPT'])
  // 简体模式的系統字型：繁體時用 CSS 裡 var(--cjk-ui, 正黑體) 的預設值，简体時換成雅黑
  const SC_STYLE = ':root{--cjk-ui:"PingFang SC","Microsoft YaHei UI"}'
  const textOrig = new WeakMap()   // 文字節點 → { t: 繁體原文, s: 換成的简体 }
  const attrOrig = new WeakMap()   // 元素 → { 屬性名: { t, s } }
  let lang = 'zh-Hant', observer = null, style = null

  const t2s = (str) => {
    let out = '', changed = false
    for (const ch of str) { const r = MAP[ch]; if (r) { out += r; changed = true } else out += ch }
    return changed ? out : str
  }
  // 使用者自己打的字（輸入框、可編輯區）和標了 data-keep-lang 的（例如「繁體／简体」切換鈕本身）不換
  const kept = (node) => {
    for (let e = node.nodeType === 1 ? node : node.parentElement; e; e = e.parentElement) {
      if (SKIP_TAGS.has(e.tagName) || e.isContentEditable || e.hasAttribute('data-keep-lang')) return true
    }
    return false
  }
  function convertText(node) {
    const v = node.nodeValue
    if (!v || kept(node)) return
    const s = t2s(v)
    if (s === v) return
    textOrig.set(node, { t: v, s })
    node.nodeValue = s
  }
  function convertAttr(el, name) {
    const v = el.getAttribute(name)
    if (!v || kept(el)) return
    const s = t2s(v)
    if (s === v) return
    const rec = attrOrig.get(el) || {}
    rec[name] = { t: v, s }
    attrOrig.set(el, rec)
    el.setAttribute(name, s)
  }
  function convertTree(root) {
    if (root.nodeType === 3) return convertText(root)
    if (root.nodeType !== 1 && root.nodeType !== 9) return
    const w = document.createTreeWalker(root, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT)
    for (let n = root.nodeType === 1 ? root : w.nextNode(); n; n = w.nextNode()) {
      if (n.nodeType === 3) convertText(n)
      else for (const a of ATTRS) if (n.hasAttribute(a)) convertAttr(n, a)
    }
  }
  function restoreTree() {
    const w = document.createTreeWalker(document, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT)
    for (let n = w.nextNode(); n; n = w.nextNode()) {
      if (n.nodeType === 3) {
        const rec = textOrig.get(n)
        if (rec && n.nodeValue === rec.s) n.nodeValue = rec.t   // 之後被程式改掉的（已經是新的繁體字）就不動
        textOrig.delete(n)
      } else {
        const rec = attrOrig.get(n)
        if (!rec) continue
        for (const [a, r] of Object.entries(rec)) if (n.getAttribute(a) === r.s) n.setAttribute(a, r.t)
        attrOrig.delete(n)
      }
    }
  }
  function markRoot() {
    const root = document.documentElement
    if (root && root.lang !== lang) root.lang = lang   // 小本子的字型、系統字型的退回選擇都看這個
  }
  function start() {
    if (observer) return
    observer = new MutationObserver((list) => {
      markRoot()
      for (const m of list) {
        if (m.type === 'characterData') convertText(m.target)
        else if (m.type === 'attributes') convertAttr(m.target, m.attributeName)
        else for (const n of m.addedNodes) convertTree(n)
      }
    })
    // 頁面還在解析時就開始看：解析器加進來的節點也會經過這裡，所以不會先閃一下繁體
    observer.observe(document, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ATTRS })
    if (!style) { style = document.createElement('style'); style.textContent = SC_STYLE }
    const put = () => { if (!style.isConnected) (document.head || document.documentElement).appendChild(style) }
    if (document.documentElement) put(); else document.addEventListener('DOMContentLoaded', put, { once: true })
    convertTree(document)
  }
  function stop() {
    if (observer) { observer.disconnect(); observer = null }
    if (style) style.remove()
    restoreTree()
  }
  window.setLang = (next) => {
    next = next === 'zh-Hans' ? 'zh-Hans' : 'zh-Hant'
    try { localStorage.setItem(KEY, next) } catch {}
    if (next === lang) return
    lang = next
    markRoot()
    if (lang === 'zh-Hans') start(); else stop()
  }
  window.langT2S = t2s   // 給需要自己換字的地方用（例如畫在 canvas 上的字）
  let saved = 'zh-Hant'
  try { saved = localStorage.getItem(KEY) || 'zh-Hant' } catch {}
  if (saved === 'zh-Hans') {
    lang = 'zh-Hans'
    if (document.documentElement) markRoot(); else document.addEventListener('DOMContentLoaded', markRoot, { once: true })
    start()
    document.addEventListener('DOMContentLoaded', () => { markRoot(); convertTree(document) }, { once: true })
  }
})()
