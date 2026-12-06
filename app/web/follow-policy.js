// 自動換角色的優先級由兩端共用；外殼只提供當前前臺程序對應的角色和當前角色最近的姿態。
;(function (root) {
  // 當前角色最近這麼多秒內還在幹活，別的 AI 的事件就不搶她：兩個 AI 同時幹活時不再來回切
  const BUSY_HOLD = 20
  // 這些姿態說明她這輪沒在幹活（空閒、睡著、做完了、道別），別人可以接手
  const RESTING = ['idle', 'sleeping', 'happy', 'proud', 'bye']

  function currentBusy({ currentPose, currentAge }) {
    return !!currentPose && !RESTING.includes(currentPose) && typeof currentAge === 'number' && currentAge < BUSY_HOLD
  }

  // 不換的原因（日誌用），可以換就返回 null
  function eventSkip(input) {
    const { eventId, foregroundId, followApps, followEvents, characters, multiPets } = input
    // 多桌寵打開時，「跟隨事件」不再給主桌寵換角色：別的客戶端幹活就冒出它自己那隻（多桌寵的本意，不然又變回「誰動就換成誰」）
    if (multiPets) return 'multi-pets'
    if (!followEvents || !characters.includes(eventId)) return 'off'
    // 同時開啟時讓前臺 AI 優先，避免後臺每條事件把前臺剛選好的角色搶走。
    // 沒有對應角色的宿主、終端和普通程序仍由工作事件選擇角色。
    if (followApps && characters.includes(foregroundId)) return 'front-ai'
    if (currentBusy(input)) return 'current-busy'
    return null
  }

  function eventTarget(input) {
    return eventSkip(input) ? null : input.eventId
  }

  // 「跟隨前臺」要換成哪個角色（多桌寵打開時外殼換角色前先問這裡）；null = 不換。
  // - mainPet：設置裡固定了主桌寵，跟隨前臺也不換
  // - mainClaimed：主桌寵的角色已經有會話（佔著一個客戶端）：誰先來誰當主桌寵，切到別的 AI 不換，
  //   那個 AI 幹活時冒它自己那隻（11-03 loki 定：以前開著 Claude 再切到 Codex，主桌寵變成 GPT、Claude 反倒成了額外那隻）。
  //   主桌寵的角色最近沒有會話（比如昨天留下的角色，今天還沒用過；見 Companions.CLAIM_FRESH）才跟著前臺換
  // - 要換成的角色已經有一隻額外的站著：也換（11-09 改；10-19 起是不換）。主桌寵沒佔著客戶端時不換的話，
  //   你一直用的那個 AI 只能當額外那隻，主桌寵一直是不用的舊角色。換了之後頁面讓主桌寵佔走那個客戶端，那隻說 bye 走
  //   （集合來的那隻就地對調，見 Companions.swapMain）。外殼還傳著 standing，這裡不再用
  function foregroundTarget({ foregroundId, current, mainPet, mainClaimed }) {
    if (mainPet || mainClaimed) return null
    if (!foregroundId || foregroundId === current) return null
    return foregroundId
  }
  root.FollowPolicy = { eventTarget, eventSkip, currentBusy, BUSY_HOLD, foregroundTarget }
  if (typeof module !== 'undefined') module.exports = { eventTarget, eventSkip, currentBusy, BUSY_HOLD, foregroundTarget }
})(typeof window !== 'undefined' ? window : globalThis)
