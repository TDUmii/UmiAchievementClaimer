using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace UmiAchievementClaimer
{
    internal static class SteamPreflight
    {
        internal static List<string> Inspect(DetectedGame game, bool steamRunning, bool english)
        {
            var messages = new List<string>();
            messages.Add(steamRunning ? (english ? "[OK] Steam is running." : "[OK] Steam đang chạy.") :
                (english ? "[!] Start Steam in Online mode." : "[!] Hãy mở Steam ở chế độ trực tuyến."));
            if (game == null)
            {
                messages.Add(english ? "[!] Choose a game to scan." : "[!] Hãy chọn game để quét.");
                return messages;
            }
            messages.Add(Directory.Exists(game.RootDirectory)
                ? (english ? "[OK] Game folder found." : "[OK] Đã tìm thấy thư mục game.")
                : (english ? "[!] Game folder is missing." : "[!] Không tìm thấy thư mục game."));
            messages.Add(Regex.IsMatch(game.AppId ?? "", @"^[0-9]+$")
                ? "[OK] Steam AppID " + game.AppId : (english ? "[!] Invalid AppID." : "[!] AppID không hợp lệ."));
            messages.Add(File.Exists(game.SteamApiPath)
                ? (english ? "[OK] Steam API found." : "[OK] Đã tìm thấy Steam API.")
                : (english ? "[!] Missing Steam API file." : "[!] Thiếu tệp Steam API."));
            messages.Add(game.Architecture == "x64" || game.Architecture == "x86"
                ? "[OK] " + game.Architecture : (english ? "[!] Unsupported architecture." : "[!] Kiến trúc không hỗ trợ."));
            messages.Add(game.UsesCompatibilityProvider
                ? (english ? "[!] Compatibility mode. Support varies by game." : "[!] Chế độ tương thích. Khả năng hỗ trợ tùy game.")
                : (english ? "Game compatibility still depends on the Steam session." : "Khả năng tương thích còn tùy phiên đăng nhập Steam."));
            messages.Add(english ? "This check only reads local information." : "Bước kiểm tra này chỉ đọc thông tin trên máy.");
            return messages;
        }
    }
}
