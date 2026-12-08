using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace CrossPet
{
    /// <summary>
    /// 設定搬家檔的外殼（Migrate.cs 用）：AES-256-CBC，金鑰寫死在程式裡，哪台電腦、哪個帳號都打得開。
    /// 只是讓人打開看不懂（防君子不防小人），不是安全保護。格式：「DLMV1」+ 16 位元組 IV + 密文（UTF-8 JSON）。
    /// </summary>
    static class MoveFile
    {
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("DLMV1");
        static byte[] Key { get { using (var h = SHA256.Create()) return h.ComputeHash(Encoding.UTF8.GetBytes("DeskPet-Lite/move/v1")); } }

        public static byte[] Seal(string json)
        {
            using (var aes = Aes.Create())
            {
                aes.Key = Key; aes.GenerateIV();
                using (var enc = aes.CreateEncryptor())
                {
                    var plain = Encoding.UTF8.GetBytes(json);
                    return Magic.Concat(aes.IV).Concat(enc.TransformFinalBlock(plain, 0, plain.Length)).ToArray();
                }
            }
        }

        /// <summary>解不開（不是搬家檔、壞了）回傳 null</summary>
        public static string Open(byte[] data)
        {
            if (data == null || data.Length < Magic.Length + 32 || !data.Take(Magic.Length).SequenceEqual(Magic)) return null;
            try
            {
                using (var aes = Aes.Create())
                {
                    aes.Key = Key; aes.IV = data.Skip(Magic.Length).Take(16).ToArray();
                    using (var dec = aes.CreateDecryptor())
                    {
                        var off = Magic.Length + 16;
                        return Encoding.UTF8.GetString(dec.TransformFinalBlock(data, off, data.Length - off));
                    }
                }
            }
            catch (CryptographicException) { return null; }
        }
    }
}
