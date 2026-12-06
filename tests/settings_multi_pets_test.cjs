// 設置頁「角色」頁的多桌寵設置：開關、主桌寵、什麼時候去休息、她們的友誼。
// 跑的是 app/web/settings.html 裡整段真實腳本（加上它引的幾個輔助腳本），DOM 是這裡手寫的小假頁面；不開窗口、不聯網。
//   node tests/settings_multi_pets_test.cjs
'use strict'
const fs = require('fs'), path = require('path'), vm = require('vm')
const WEB = path.join(__dirname, '..', 'app', 'web')
const HTML = fs.readFileSync(path.join(WEB, 'settings.html'), 'utf8')

// ---- 小假 DOM：夠這一頁用就行 ----
const VOID = new Set(['input', 'br', 'meta', 'img', 'link', 'hr'])
const camel = s => s.replace(/-([a-z])/g, (_, c) => c.toUpperCase())
class ClassList {
  constructor() { this.set = new Set() }
  add(...a) { a.forEach(x => this.set.add(x)) }
  remove(...a) { a.forEach(x => this.set.delete(x)) }
  contains(x) { return this.set.has(x) }
  toggle(x, force) { const on = force === undefined ? !this.set.has(x) : !!force; if (on) this.set.add(x); else this.set.delete(x); return on }
  toString() { return [...this.set].join(' ') }
}
class Text { constructor(t) { this.nodeType = 3; this.data = String(t); this.parentNode = null } get textContent() { return this.data } }
class El {
  constructor(tag) {
    this.nodeType = 1; this.tagName = String(tag).toUpperCase(); this.attrs = {}; this.dataset = {}
    this.classList = new ClassList(); this.children = []; this.childNodes = []; this.parentNode = null
    this.style = { setProperty() {} }; this.checked = false; this.disabled = false; this._value = ''
  }
  get id() { return this.attrs.id || '' } set id(v) { this.attrs.id = String(v) }
  get className() { return this.classList.toString() } set className(v) { this.classList.set = new Set(String(v).split(/\s+/).filter(Boolean)) }
  get type() { return (this.attrs.type || '').toLowerCase() } set type(v) { this.attrs.type = v }
  get name() { return this.attrs.name || '' }
  setAttribute(k, v) {
    v = String(v); this.attrs[k] = v
    if (k === 'class') this.className = v
    if (k.startsWith('data-')) this.dataset[camel(k.slice(5))] = v
    if (k === 'checked') this.checked = true
    if (k === 'disabled') this.disabled = true
    if (k === 'value') this._value = v
  }
  getAttribute(k) { return k === 'class' ? this.className : k in this.attrs ? this.attrs[k] : null }
  hasAttribute(k) { return k === 'class' ? this.classList.set.size > 0 : k in this.attrs }
  get value() {
    if (this.tagName === 'SELECT') { const o = this.options.find(o => o.selected) || this.options[0]; return o ? o.value : '' }
    if (this.tagName === 'OPTION') return 'value' in this.attrs ? this.attrs.value : this.textContent
    return this._value
  }
  set value(v) {
    v = String(v)
    if (this.tagName === 'SELECT') { for (const o of this.options) o.selected = o.value === v; return }
    if (this.tagName === 'OPTION') { this.attrs.value = v; return }
    this._value = v
  }
  get options() { return this.querySelectorAll('option') }
  _add(n) {
    if (typeof n === 'string') n = new Text(n)
    if (n.parentNode) n.parentNode._remove(n)
    n.parentNode = this; this.childNodes.push(n); if (n.nodeType === 1) this.children.push(n)
    return n
  }
  _remove(n) { this.childNodes = this.childNodes.filter(x => x !== n); this.children = this.children.filter(x => x !== n); n.parentNode = null }
  append(...ns) { ns.forEach(n => this._add(n)) }
  appendChild(n) { return this._add(n) }
  remove() { if (this.parentNode) this.parentNode._remove(this) }
  replaceChildren(...ns) { for (const n of [...this.childNodes]) this._remove(n); this.append(...ns) }
  get textContent() { return this.childNodes.map(n => n.textContent).join('') }
  set textContent(v) { this.replaceChildren(); if (v !== '' && v != null) this._add(String(v)) }
  get innerHTML() { return this._html || '' }
  set innerHTML(v) { this._html = String(v); this.replaceChildren(); parseInto(this, String(v)) }
  get offsetWidth() { return 0 }
  scrollIntoView() {} focus() {} select() {}
  descendants() { const out = []; const walk = e => { for (const c of e.children) { out.push(c); walk(c) } }; walk(this); return out }
  matches(sel) { return sel.split(',').some(s => matchChain(this, s.trim())) }
  querySelectorAll(sel) { return this.descendants().filter(e => e.matches(sel)) }
  querySelector(sel) { return this.querySelectorAll(sel)[0] || null }
  closest(sel) { for (let e = this; e && e.nodeType === 1; e = e.parentNode) if (e.matches(sel)) return e; return null }
}
// 一節簡單選擇器：tag#id.cls[attr][attr=val]
function matchSimple(el, s) {
  const re = /^([a-zA-Z][\w-]*)|#([\w-]+)|\.([\w-]+)|\[([\w-]+)(?:=["']?([^"'\]]*)["']?)?\]/g
  let m, used = 0
  while ((m = re.exec(s)) && m[0]) {
    used += m[0].length
    if (m[1] && el.tagName !== m[1].toUpperCase()) return false
    if (m[2] && el.id !== m[2]) return false
    if (m[3] && !el.classList.contains(m[3])) return false
    if (m[4]) { const v = el.getAttribute(m[4]); if (v === null) return false; if (m[5] !== undefined && v !== m[5]) return false }
  }
  if (used !== s.length) throw Error('假 DOM 不認識這個選擇器：' + s)
  return true
}
function matchChain(el, sel) {
  const parts = sel.split(/\s+/)
  if (!matchSimple(el, parts.pop())) return false
  let e = el.parentNode
  while (parts.length) {
    const p = parts[parts.length - 1]
    while (e && e.nodeType === 1 && !matchSimple(e, p)) e = e.parentNode
    if (!e || e.nodeType !== 1) return false
    parts.pop(); e = e.parentNode
  }
  return true
}
function parseInto(root, html) {
  const re = /<!--[\s\S]*?-->|<(\/?)([a-zA-Z][\w-]*)((?:[^>"']|"[^"]*"|'[^']*')*)>|([^<]+)/g
  let m, cur = root
  while ((m = re.exec(html))) {
    if (m[4] !== undefined) { const t = m[4].replace(/&nbsp;/g, ' ').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&'); cur._add(t); continue }
    if (!m[2]) continue
    const tag = m[2].toLowerCase()
    if (m[1]) { for (let e = cur; e && e !== root; e = e.parentNode) if (e.tagName === tag.toUpperCase()) { cur = e.parentNode; break } continue }
    const el = new El(tag)
    const ar = /([\w-:]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+)))?/g
    let a
    while ((a = ar.exec(m[3]))) if (a[1] !== '/') el.setAttribute(a[1], a[2] ?? a[3] ?? a[4] ?? '')
    if (tag === 'option' && el.hasAttribute('selected')) el.selected = true
    cur._add(el)
    if (!VOID.has(tag) && !/\/\s*$/.test(m[3])) cur = el
  }
}

function makePage() {
  const posted = [], store = new Map()
  const bodyHtml = HTML.slice(HTML.indexOf('<body>') + 6, HTML.indexOf('<script'))
  const body = new El('body'); parseInto(body, bodyHtml)
  const document = {
    body, activeElement: null,
    documentElement: { style: { setProperty() {} } },
    getElementById: id => body.querySelector('#' + id),
    querySelector: s => body.querySelector(s), querySelectorAll: s => body.querySelectorAll(s),
    createElement: t => new El(t), execCommand: () => false,
  }
  function Option(text, value, defSel, sel) { const o = new El('option'); o.textContent = text; o.value = value; o.selected = !!sel; return o }
  const ctx = vm.createContext({
    document, Option, console, navigator: {},
    setTimeout: () => 0, clearTimeout() {},
    localStorage: { getItem: k => store.has(k) ? store.get(k) : null, setItem: (k, v) => store.set(k, String(v)), removeItem: k => store.delete(k) },
    chrome: { webview: { postMessage: m => posted.push(JSON.parse(JSON.stringify(m))) } },
  })
  ctx.window = ctx
  for (const [, src] of HTML.matchAll(/<script src="([^"]+)"><\/script>/g))
    vm.runInContext(fs.readFileSync(path.join(WEB, src), 'utf8'), ctx, { filename: src })
  const inline = HTML.match(/<script>([\s\S]*?)<\/script>/)[1]
  vm.runInContext(inline, ctx, { filename: 'settings.html' })
  return {
    posted, store, document,
    $: id => document.getElementById(id),
    q: s => document.querySelector(s), qa: s => document.querySelectorAll(s),
    push(extra) { ctx.__s = { ...BASE, ...extra }; vm.runInContext('setState(__s)', ctx) },
    sets: key => posted.filter(m => m.cmd === 'set' && m.key === key).map(m => m.value),
  }
}
const BASE = {
  version: '1.4.0', size: 1, textSize: 1, textLinked: true, aura: 'auto', peakStyle: 'bar', quotaStyle: 'text',
  followApps: true, followEvents: true, eggs: true,
  character: 'claude',
  characters: [{ id: 'claude', name: 'Claude' }, { id: 'gpt', name: 'GPT' }, { id: 'deepseek', name: '小鯨' }],
}
const ROWS = [{ a: 'claude', b: 'gpt', label: 'Claude ♥ GPT', hearts: 5 }, { a: 'deepseek', b: 'gpt', label: '小鯨 ♥ GPT', hearts: 2 }]

function assert(cond, detail) { if (!cond) throw Error(detail) }
const hidden = el => { for (let e = el; e && e.nodeType === 1; e = e.parentNode) if (e.classList.contains('hidden')) return true; return false }
const sw = p => p.q('input[data-key=multiPets]')
const click = el => { if (el.type === 'radio' || el.type === 'checkbox') el.checked = el.type === 'radio' ? true : !el.checked; (el.onchange || el.onclick)?.() }

const cases = [
  ['開關在「角色」頁，文案照設計稿', p => {
    const s = sw(p); assert(s, '沒有 data-key=multiPets 的開關')
    const card = s.closest('.card'); assert(card && card.dataset.tab === 'character', '開關不在「角色」頁')
    const label = s.closest('.item').querySelector('.label').textContent
    assert(label.includes('幾個 AI 各顯示一隻'), '開關標題不對：' + label)
    assert(label.includes('同時開著幾個 AI 時，每個各來一隻'), '開關說明不對：' + label)
    const main = p.$('mainPetRow').textContent, rest = p.$('petsRestRow').textContent
    for (const t of ['主桌寵', '先來的當', '固定為']) assert(main.includes(t), '主桌寵一行缺：' + t)
    for (const t of ['她們什麼時候在', '幹活時出來，閒下來就走', '幹活時出來，程序關了才走', '程序開著就在，關了才走']) assert(rest.includes(t), '休息一行缺：' + t)
    assert(p.$('friendship').closest('.card').dataset.tab === 'character' && p.$('friendship').textContent.includes('她們的友誼'), '友誼區不在「角色」頁')
  }],
  ['開關關著：兩個選項收起，友誼區不顯示', p => {
    p.push({ multiPets: false, friendship: ROWS })
    assert(!sw(p).checked, '開關該是關的')
    assert(hidden(p.$('mainPetRow')) && hidden(p.$('petsRestRow')), '關著時兩個選項該收起')
    assert(hidden(p.$('friendship')), '從沒打開過開關，友誼區不該顯示')
  }],
  ['沒推 multiPets（老外殼）：按默認關', p => {
    p.push({})
    assert(!sw(p).checked && hidden(p.$('mainPetRow')) && hidden(p.$('petsRestRow')) && hidden(p.$('friendship')), '默認該是關的、選項收起')
  }],
  ['點開關發 set multiPets true（和現有開關同一種消息）', p => {
    p.push({ multiPets: false })
    click(sw(p))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'multiPets', value: true }), '發的消息不對：' + JSON.stringify(p.posted.at(-1)))
    click(sw(p))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'multiPets', value: false }), '再點該發 false')
  }],
  ['開關開著：兩個選項出來', p => {
    p.push({ multiPets: true })
    assert(sw(p).checked, '開關該是開的')
    assert(!hidden(p.$('mainPetRow')) && !hidden(p.$('petsRestRow')), '開著時兩個選項該顯示')
  }],
  ['友誼兩行：兩個頭像框、名字和關係、10 顆像素心', p => {
    p.push({ multiPets: true, friendship: ROWS, characters: [{ id: 'claude', name: 'Claude', images: { avatar: 'file:///c/avatar.webp' } }, { id: 'gpt', name: 'GPT', images: { idle: 'file:///g/idle.webp' } }] })
    assert(!hidden(p.$('friendship')), '開著、有記錄時友誼區該顯示')
    const rows = p.$('friendRows').querySelectorAll('.friend')
    assert(rows.length === 2, '該有兩行，實際 ' + rows.length)
    const name = r => r.querySelector('.friend-name').textContent
    assert(name(rows[0]) === 'Claude & GPT好朋友' && name(rows[1]) === '小鯨 & GPT認識了', '名字 / 關係不對（名字用 label，改過的名字也跟著）：' + JSON.stringify([name(rows[0]), name(rows[1])]))
    const faces = rows[0].querySelectorAll('.friend-face')
    assert(faces.length === 2, '每行兩個頭像框')
    assert(faces[0].querySelector('img').getAttribute('src') === 'file:///c/avatar.webp' || faces[0].querySelector('img').src === 'file:///c/avatar.webp', '有探頭頭像用頭像')
    assert((faces[1].querySelector('img').src || faces[1].querySelector('img').getAttribute('src')) === 'file:///g/idle.webp', '沒有頭像退到待機圖')
    assert(!rows[1].querySelectorAll('.friend-face')[0].querySelector('img'), '外殼沒給圖的角色只留空框')
    const on = r => r.querySelectorAll('.pixel-heart.on').length
    assert(rows[0].querySelectorAll('.pixel-heart').length === 10 && on(rows[0]) === 5, '5 顆心該是 10 顆裡亮 5 顆')
    assert(rows[1].querySelectorAll('.pixel-heart').length === 10 && on(rows[1]) === 2, '2 顆心該亮 2 顆')
    assert(!/\d/.test(p.$('friendRows').textContent), '不顯示數字')
  }],
  ['滿心、1 顆都畫 10 個位置', p => {
    p.push({ multiPets: true, friendship: [{ a: 'claude', b: 'gpt', label: 'Claude ♥ GPT', hearts: 10 }, { a: 'claude', b: 'deepseek', label: 'Claude ♥ 小鯨', hearts: 1 }] })
    const rows = p.$('friendRows').querySelectorAll('.friend')
    assert(rows[0].querySelectorAll('.pixel-heart.on').length === 10 && rows[0].textContent.includes('摯友'), '10 顆心該全亮、摯友')
    assert(rows[1].querySelectorAll('.pixel-heart.on').length === 1 && rows[1].querySelectorAll('.pixel-heart').length === 10, '1 顆心該亮 1 顆')
  }],
  ['友誼：正在攢的那顆按 ¼ ½ ¾ 塗一部分，鼠標提示寫幾分之幾；滿 10 顆不塗', p => {
    p.push({ multiPets: true, friendship: [{ a: 'claude', b: 'gpt', label: 'Claude ♥ GPT', hearts: 4, partial: 0.75 }, { a: 'claude', b: 'deepseek', label: 'Claude ♥ 小鯨', hearts: 0, partial: 0.5 },
                                           { a: 'deepseek', b: 'gpt', label: '小鯨 ♥ GPT', hearts: 10, partial: 0.5 }] })
    const rows = [...p.$('friendRows').querySelectorAll('.friend')]
    const hearts = r => [...r.querySelectorAll('.pixel-heart')].map(h => h.className.replace('pixel-heart', '').trim())
    assert(JSON.stringify(hearts(rows[0])) === JSON.stringify(['on', 'on', 'on', 'on', 'q3', '', '', '', '', '']), '4¾：' + JSON.stringify(hearts(rows[0])))
    assert(rows[0].querySelector('.pixel-hearts').title === '4¾ / 10', '提示：' + rows[0].querySelector('.pixel-hearts').title)
    assert(hearts(rows[1])[0] === 'q2' && rows[1].querySelector('.pixel-hearts').title === '½ / 10', '½：' + JSON.stringify(hearts(rows[1])))
    assert(hearts(rows[2]).every(c => c === 'on') && rows[2].querySelector('.pixel-hearts').title === '10 / 10', '滿 10 顆')
  }],
  ['友誼：0 心的對摺疊成一行，點開才顯示', p => {
    p.push({ multiPets: true, friendship: [...ROWS, { a: 'claude', b: 'deepseek', label: 'Claude ♥ 小鯨', hearts: 0, partial: 0 }] })
    const seen = () => p.$('friendRows').querySelectorAll('.friend').filter(r => !hidden(r)).length
    assert(seen() === 2, '默認該只看得見有心的 2 行，實際 ' + seen())
    const t = p.$('friendZeroToggle')
    assert(t && !hidden(t) && t.textContent.includes('還有 1 對'), '該有一行「還有 1 對……」：' + (t && t.textContent))
    click(t)
    assert(seen() === 3 && t.textContent.includes('收起'), '點開後該看得見 3 行、這一行變「收起」')
    click(t)
    assert(seen() === 2, '再點收回去')
    p.push({ multiPets: true, friendship: [{ a: 'claude', b: 'gpt', label: 'Claude ♥ GPT', hearts: 0 }] })
    assert(seen() === 0 && !hidden(p.$('friendZeroToggle')) && p.$('friendZeroToggle').textContent.includes('還有 1 對'), '全是 0 心時只顯示那一行')
  }],
  ['友誼：沒有 0 心的對時沒有摺疊那一行', p => {
    p.push({ multiPets: true, friendship: ROWS })
    const t = p.$('friendZeroToggle')
    assert(!t || hidden(t), '全部有心時不該有「還有 N 對」')
  }],
  ['友誼：整張卡片收起記得住', p => {
    p.push({ multiPets: true, friendship: ROWS })
    const t = p.$('friendToggle')
    assert(t && t.textContent.includes('她們的友誼') && t.getAttribute('aria-expanded') === 'true', '標題該是能點的按鈕、默認展開')
    click(t)
    assert(hidden(p.$('friendRows')) && t.getAttribute('aria-expanded') === 'false', '點了該收起')
    p.push({ multiPets: true, friendship: ROWS })
    assert(hidden(p.$('friendRows')), '重新推數據後照舊收著')
    const again = makePage()
    for (const [k, v] of p.store) again.store.set(k, v)
    again.push({ multiPets: true, friendship: ROWS })
    assert(hidden(again.$('friendRows')), '重開設置窗口後照舊收著')
    click(again.$('friendToggle'))
    assert(!hidden(again.$('friendRows')), '再點展開')
  }],
  ['沒有記錄：整塊不顯示', p => {
    p.push({ multiPets: true, friendship: [] })
    assert(hidden(p.$('friendship')), '空數組時友誼區該藏起來')
    p.push({ multiPets: true })
    assert(hidden(p.$('friendship')), '沒推 friendship 時友誼區該藏起來')
  }],
  ['打開過再關上：友誼區還在但灰掉，選項收起', p => {
    p.push({ multiPets: true, friendship: ROWS })
    p.push({ multiPets: false, friendship: ROWS })
    assert(!hidden(p.$('friendship')), '打開過開關，關上後友誼區還該顯示')
    assert(p.$('friendship').classList.contains('dim'), '關著時友誼區該灰掉')
    assert(hidden(p.$('mainPetRow')) && hidden(p.$('petsRestRow')), '關著時選項該收起')
    p.push({ multiPets: true, friendship: ROWS })
    assert(!p.$('friendship').classList.contains('dim'), '開著時不灰')
  }],
  ['「打開過」記得住：重開設置窗口，開關關著也顯示友誼', p => {
    p.push({ multiPets: true, friendship: ROWS })
    const again = makePage()
    for (const [k, v] of p.store) again.store.set(k, v)
    again.push({ multiPets: false, friendship: ROWS })
    assert(!hidden(again.$('friendship')) && again.$('friendship').classList.contains('dim'), '重開後該記得打開過')
  }],
  ['主桌寵：下拉列出外殼給的角色；"" = 先來的當', p => {
    p.push({ multiPets: true, mainPet: '' })
    const sel = p.$('mainPetSelect')
    assert(sel.options.map(o => o.value).join() === 'claude,gpt,deepseek', '下拉角色不對：' + sel.options.map(o => o.value).join())
    assert(sel.options.map(o => o.textContent).join() === 'Claude,GPT,小鯨', '下拉名字不對')
    assert(p.q('input[name=mainPet][value=rule]').checked && !p.q('input[name=mainPet][value=fixed]').checked, '"" 該選中先來的當')
    p.push({ multiPets: true })
    assert(p.q('input[name=mainPet][value=rule]').checked, '沒推 mainPet 時按先來的當')
  }],
  ['兩個選項行不帶 .sub（頁頭版本號那一行的灰色小字樣式）', p => {
    p.push({ multiPets: true })
    for (const id of ['mainPetRow', 'petsRestRow']) assert(!p.$(id).classList.contains('sub') && !p.$(id).closest('.sub'), id + ' 撞上了 .sub 樣式')
  }],
  ['沒有角色可選：「固定為」灰掉', p => {
    p.push({ multiPets: true, characters: [] })
    assert(p.q('input[name=mainPet][value=fixed]').disabled && p.$('mainPetSelect').disabled, '下拉是空的，「固定為」該灰掉')
    p.push({ multiPets: true })
    assert(!p.q('input[name=mainPet][value=fixed]').disabled && !p.$('mainPetSelect').disabled, '有角色時不灰')
  }],
  ['心的顏色用頁面的配色變量，深淺色各一份', () => {
    assert(!/\.heart[^{]*\{[^}]*#[0-9a-f]{3,6}/i.test(HTML), '.heart 裡不該寫死顏色')
    assert((HTML.match(/--heart:\s*#[0-9a-f]{6}/gi) || []).length === 2, '淺色、深色各該定義一份 --heart')
  }],
  ['主桌寵：固定為某個角色', p => {
    p.push({ multiPets: true, mainPet: 'gpt' })
    assert(p.q('input[name=mainPet][value=fixed]').checked && p.$('mainPetSelect').value === 'gpt', '該選中固定為 GPT')
  }],
  ['主桌寵：點選項、換下拉發 set mainPet', p => {
    p.push({ multiPets: true, mainPet: '' })
    p.$('mainPetSelect').value = 'deepseek'
    click(p.q('input[name=mainPet][value=fixed]'))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'mainPet', value: 'deepseek' }), '點「固定為」該發下拉里的角色：' + JSON.stringify(p.posted.at(-1)))
    p.push({ multiPets: true, mainPet: 'deepseek' })
    click(p.q('input[name=mainPet][value=rule]'))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'mainPet', value: '' }), '點「先來的當」該發 ""')
    p.push({ multiPets: true, mainPet: '' })
    p.$('mainPetSelect').value = 'gpt'; p.$('mainPetSelect').onchange()
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'mainPet', value: 'gpt' }), '換下拉該直接固定為那個角色')
  }],
  ['主桌寵：固定 GPT → 點「先來的當」→ 再點「固定為」：還是 GPT，不落回第一個（Claude）', p => {
    p.push({ multiPets: true, mainPet: 'gpt' })
    click(p.q('input[name=mainPet][value=rule]'))
    p.push({ multiPets: true, mainPet: '' })
    assert(p.$('mainPetSelect').value === 'gpt', '先來的當時下拉該留著 gpt：' + p.$('mainPetSelect').value)
    click(p.q('input[name=mainPet][value=fixed]'))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'mainPet', value: 'gpt' }), '再點固定為該發 gpt：' + JSON.stringify(p.posted.at(-1)))
  }],
  ['主桌寵：固定的角色不在了（刪掉了）還列著，免得悄悄換掉', p => {
    p.push({ multiPets: true, mainPet: 'grok' })
    assert(p.$('mainPetSelect').value === 'grok', '下拉該顯示 grok')
  }],
  ['休息：默認 auto；點「一直留著」發 stay', p => {
    p.push({ multiPets: true })
    assert(p.q('input[name=petsRest][value=auto]').checked && !p.q('input[name=petsRest][value=stay]').checked, '默認該選幹完活就休息')
    click(p.q('input[name=petsRest][value=stay]'))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'petsRest', value: 'stay' }), '該發 stay')
    p.push({ multiPets: true, petsRest: 'stay' })
    assert(p.q('input[name=petsRest][value=stay]').checked, '推回 stay 該選中')
    click(p.q('input[name=petsRest][value=auto]'))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'petsRest', value: 'auto' }), '該發 auto')
  }],
  ['什麼時候在：「AI 程序開著就在」發 open，推回 open 選中；不認得的值當 auto', p => {
    p.push({ multiPets: true })
    click(p.q('input[name=petsRest][value=open]'))
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'petsRest', value: 'open' }), '該發 open')
    p.push({ multiPets: true, petsRest: 'open' })
    assert(p.q('input[name=petsRest][value=open]').checked && !p.q('input[name=petsRest][value=auto]').checked, '推回 open 該選中')
    p.push({ multiPets: true, petsRest: 'whatever' })
    assert(p.q('input[name=petsRest][value=auto]').checked, '不認得的值該當 auto')
  }],
  ['新功能頁：QQ 群一直在最下面，不跟著某一版（舊版本收起來也看得到）', p => {
    p.push({ appVersion: '1.3.9', whatsNewSeen: '1.3.9' })
    const list = p.$('newsList')
    const qq = list.querySelector('.news-qq')
    assert(qq && qq.textContent.includes('QQ 交流群') && qq.querySelector('button.qq-copy'), '沒有 QQ 群那一行')
    assert(list.querySelectorAll('button.qq-copy').length === 1, 'QQ 群按鈕不止一個')
    const kids = list.children
    assert(kids[kids.length - 2] === qq && kids[kids.length - 1].classList.contains('news-more'), 'QQ 群該在「更早的更新記錄」上面')
  }],
  ['現有開關照舊', p => {
    p.push({ followApps: true })
    const f = p.q('input[data-key=followApps]')
    assert(f.checked, 'followApps 該是開的')
    click(f)
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'followApps', value: false }), 'followApps 消息變了')
  }],
  // 久坐、喝水提醒（「通用」頁；設計見 docs/superpowers/specs/2026-11-17-break-reminders-design.md）
  ['久坐、喝水提醒：兩行在「通用」頁，下拉選項 30–120 分鐘，按 state 顯示', p => {
    for (const [sw, sel] of [['sitRemind', 'sitEvery'], ['waterRemind', 'waterEvery']]) {
      const box = p.q(`input[data-key=${sw}]`); assert(box, '沒有開關 ' + sw)
      assert(box.closest('.card').dataset.tab === 'general', sw + ' 不在「通用」頁')
      assert(box.closest('.item') === p.$(sel)?.closest('.item'), sel + ' 下拉和開關不在同一行')
      const opts = p.$(sel).children.map(o => o.value)
      assert(JSON.stringify(opts) === JSON.stringify(['30', '45', '60', '90', '120']), sel + ' 選項不對：' + opts)
    }
    p.push({ sitRemind: false, sitEvery: 45, waterRemind: true, waterEvery: 90 })
    assert(p.$('sitEvery').value === '45' && p.$('waterEvery').value === '90', '下拉沒按 state 顯示：' + p.$('sitEvery').value + ' ' + p.$('waterEvery').value)
    assert(!p.q('input[data-key=sitRemind]').checked && p.q('input[data-key=waterRemind]').checked, '開關沒按 state 顯示')
  }],
  ['久坐、喝水提醒：換間隔發數字', p => {
    p.push({ waterRemind: true, waterEvery: 60 })
    p.$('waterEvery').value = '30'; p.$('waterEvery').onchange()
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'waterEvery', value: 30 }), '該發數字 30：' + JSON.stringify(p.posted.at(-1)))
    p.$('sitEvery').value = '120'; p.$('sitEvery').onchange()
    assert(JSON.stringify(p.posted.at(-1)) === JSON.stringify({ cmd: 'set', key: 'sitEvery', value: 120 }), '該發數字 120')
  }],
  ['久坐、喝水提醒：外殼沒給間隔時顯示默認 45 / 60', p => {
    p.push({})
    assert(p.$('sitEvery').value === '45' && p.$('waterEvery').value === '60', '默認值不對：' + p.$('sitEvery').value + ' ' + p.$('waterEvery').value)
  }],
]

let failed = 0
for (const [name, run] of cases) {
  try { run(makePage()); console.log('ok  ', name) }
  catch (e) { failed++; console.log('FAIL', name, '—', e.message) }
}
console.log(`${cases.length - failed}/${cases.length} 通過`)
process.exit(failed ? 1 : 0)
