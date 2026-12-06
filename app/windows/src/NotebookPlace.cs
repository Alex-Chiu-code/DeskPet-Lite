using System;

namespace CrossPet
{
    /// <summary>小本子的小窗放哪：純計算（tests/windows/LogicTests 測），物理像素、y 向下。
    /// 規則同 macOS 的 App.notebookFrame（那邊 y 向上）：放她右邊、壓著她 overlap、上沿對齊她的上沿；右邊放不下放左邊；再夾進工作區</summary>
    static class NotebookPlace
    {
        public static CompanionPlace.Rect Place(CompanionPlace.Rect pet, CompanionPlace.Size panel, CompanionPlace.Rect work, double overlap)
        {
            var x = pet.Right - overlap;
            if (x + panel.W > work.Right) x = pet.X - panel.W + overlap;
            x = Math.Max(Math.Min(x, work.Right - panel.W), work.X);
            var y = Math.Max(Math.Min(pet.Y, work.Bottom - panel.H), work.Y);
            return new CompanionPlace.Rect(x, y, panel.W, panel.H);
        }
    }
}
