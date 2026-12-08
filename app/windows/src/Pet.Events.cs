using System.Collections.Generic;
using System.IO;

namespace CrossPet
{
    sealed partial class Pet
    {
        // ---- 記錄（格式見 docs/架構.md「記錄」；以前給反饋用，DeskPet-Lite 拿掉反饋後留著查問題）----
        static string EventsDir => Path.Combine(Store.Data, "events");
        static string PetEventsFile => Path.Combine(EventsDir, "pet.jsonl");
        static string SwitchesFile => Path.Combine(Store.Data, "switches.jsonl");
        static void NotePet(string id, Dictionary<string, object> state, string result, string detail = "") =>
            Ledger.Append(PetEventsFile, new Dictionary<string, object> { ["char"] = id, ["ev"] = state != null && state.TryGetValue("event", out var e) ? e as string ?? "" : "",
                ["pose"] = state != null && state.TryGetValue("pose", out var p) ? p as string ?? "" : "", ["result"] = result, ["detail"] = detail });
    }
}
