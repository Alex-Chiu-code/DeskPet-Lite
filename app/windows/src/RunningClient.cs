namespace CrossPet
{
    static class RunningClient
    {
        /// <summary>在跑的程序（exe 名，小寫）算哪個客戶端，要和鉤子在會話裡寫的 client 對得上（不然「程序開著就在」時同一個 AI 出兩隻）。
        /// Claude 桌面（有窗口的 claude.exe）是 claude-desktop，沒窗口的是終端裡的 Claude Code，不算（返回 null）；
        /// Codex 和 ChatGPT 都是 codex：OpenAI 把 Codex 程序改名成了 ChatGPT（macOS 上包名還是 com.openai.codex、可執行文件叫 ChatGPT），鉤子寫的 client 是 codex；
        /// 舊的聊天版（ChatGPT Classic）也算 codex，和 Codex 算同一只（1.3.10-test.1：ChatGPT 開著時多出一隻不動的 GPT）；
        /// Antigravity 是 antigravity；其餘用它在對照表裡的名字（多模型宿主是宿主名，其餘是角色名，和鉤子寫的接入名一致）</summary>
        public static string Of(string exe, string mapped, bool hasWindow)
        {
            switch (exe)
            {
                case "claude.exe": return hasWindow ? "claude-desktop" : null;
                case "codex.exe":
                case "chatgpt.exe": return "codex";
                case "antigravity.exe": return "antigravity";
                default: return mapped;
            }
        }
    }
}
