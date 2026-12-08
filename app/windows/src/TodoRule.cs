using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossPet
{
    /// <summary>一條待辦（Todo.cs 存在 todos.json）。At = 下次提醒的時間（Unix 毫秒；0 = 不提醒，只是記著）</summary>
    sealed class TodoItem
    {
        public string Id, Text, Who;        // Who：由哪個角色提醒（角色 id）
        public string Repeat = "none";      // none 不重複／daily 每天／weekdays 平日（一到五）／weekly 每週
        public long At;
        public bool Fired;                  // 不重複的那種：已經提醒過了（還沒勾完成，清單上顯示「到了」）
        public bool Done;
        public long DoneAt;
    }

    /// <summary>
    /// 待辦的時間規則（純函數，LogicTests 測）：重複的下一次、到點了沒、勾完成之後怎麼辦、完成的留多久。
    /// 時間一律用本機時間算重複（「每天 8 點」跨過夏令時間也是 8 點），存檔用 Unix 毫秒。
    /// </summary>
    static class TodoRule
    {
        public static readonly string[] Repeats = { "none", "daily", "weekdays", "weekly" };
        public static readonly TimeSpan KeepDone = TimeSpan.FromDays(3);   // 完成的留三天再自己清掉

        public static DateTime Local(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
        public static long Ms(DateTime local) => new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Local)).ToUnixTimeMilliseconds();

        static bool Weekend(DateTime d) => d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;

        /// <summary>新增時：選了「平日」但那天是週末 → 挪到下一個平日同一時間</summary>
        public static DateTime First(DateTime at, string repeat)
        {
            if (repeat == "weekdays") while (Weekend(at)) at = at.AddDays(1);
            return at;
        }

        /// <summary>從 at 照重複規則往後走，第一個比 after 晚的時間（不重複：原樣）</summary>
        public static DateTime Next(DateTime at, string repeat, DateTime after)
        {
            switch (repeat)
            {
                case "daily":
                case "weekdays":
                    if (at <= after) at = at.AddDays(Math.Max(1, Math.Floor((after - at).TotalDays)));
                    while (at <= after || (repeat == "weekdays" && Weekend(at))) at = at.AddDays(1);
                    return at;
                case "weekly":
                    if (at <= after) at = at.AddDays(7 * Math.Max(1, Math.Floor((after - at).TotalDays / 7)));
                    while (at <= after) at = at.AddDays(7);
                    return at;
                default: return at;
            }
        }

        /// <summary>到點的：回傳要提醒的那幾條（照時間先後），並把它們改好——重複的排到下一次、不重複的記成「提醒過了」</summary>
        public static List<TodoItem> Due(IEnumerable<TodoItem> items, DateTime now)
        {
            var nowMs = Ms(now);
            var due = items.Where(i => !i.Done && !i.Fired && i.At > 0 && i.At <= nowMs).OrderBy(i => i.At).ToList();
            foreach (var i in due)
            {
                if (i.Repeat == "none" || !Repeats.Contains(i.Repeat)) i.Fired = true;
                else i.At = Ms(Next(Local(i.At), i.Repeat, now));
            }
            return due;
        }

        /// <summary>勾完成：不重複的就完成了；重複的是「這一次做完了」→ 排到下一次（還沒到點先做完，也跳過這一次）</summary>
        public static void Complete(TodoItem i, DateTime now)
        {
            if (i.Repeat != "none" && Repeats.Contains(i.Repeat) && i.At > 0)
            {
                var at = Local(i.At);
                i.At = Ms(Next(at, i.Repeat, at > now ? at : now));
                i.Fired = false;
                return;
            }
            i.Done = true; i.DoneAt = Ms(now);
        }

        /// <summary>完成的留 KeepDone 那麼久；回傳有沒有清掉東西</summary>
        public static bool Prune(List<TodoItem> items, DateTime now)
        {
            var cut = Ms(now - KeepDone);
            return items.RemoveAll(i => i.Done && i.DoneAt < cut) > 0;
        }
    }
}
