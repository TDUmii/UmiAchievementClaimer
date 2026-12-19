using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    internal sealed class AppRelease
    {
        public Version Version;
        public string Tag;
        public string ReleaseUrl;
        public string DownloadUrl;
        public string DownloadName;
        public string ExpectedSha256;
        public string Notes;

        public bool IsNewerThanCurrent
        {
            get { return Version != null && Version > Assembly.GetExecutingAssembly().GetName().Version; }
        }
    }

    // Official, opt-in updater. It never runs a downloaded file until the
    // GitHub release asset and its published SHA-256 value have been checked.
    internal static class AppUpdate
    {
        private const string LatestReleaseUrl = "https://api.github.com/repos/TDUmii/UmiAchievementClaimer/releases/latest";
        private const string ReleasePageUrl = "https://github.com/TDUmii/UmiAchievementClaimer/releases/latest";
        private const string ProductUserAgent = "UmiAchievementClaimer/1.x (official updater)";

        static AppUpdate()
        {
            // GitHub requires modern HTTPS. Keep this explicit on older Windows
            // .NET Framework installations where the process default can be TLS 1.0.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }

        internal static string CurrentVersionText()
        {
            return "v" + Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        }

        internal static async Task<AppRelease> CheckAsync()
        {
            return await Task.Run(() => ReadLatestRelease());
        }

        private static AppRelease ReadLatestRelease()
        {
            Dictionary<string, object> release = ReadJson(LatestReleaseUrl);
            string tag = GetString(release, "tag_name");
            Version version;
            if (!Version.TryParse((tag ?? string.Empty).TrimStart('v', 'V'), out version))
                return null;

            AppRelease result = new AppRelease
            {
                Version = version,
                Tag = tag,
                ReleaseUrl = GetString(release, "html_url") ?? ReleasePageUrl,
                Notes = GetString(release, "body") ?? string.Empty
            };

            if (!result.IsNewerThanCurrent) return result;

            object assetsValue;
            if (!release.TryGetValue("assets", out assetsValue))
                return result;
            object[] assets = assetsValue as object[];
            if (assets == null)
                return result;
            foreach (object value in assets)
            {
                Dictionary<string, object> asset = value as Dictionary<string, object>;
                if (asset == null) continue;
                string name = GetString(asset, "name");
                if (string.Equals(name, "UmiAchievementClaimer.exe", StringComparison.OrdinalIgnoreCase))
                {
                    result.DownloadName = name;
                    result.DownloadUrl = GetString(asset, "browser_download_url");
                }
            }

            foreach (object value in assets)
            {
                Dictionary<string, object> asset = value as Dictionary<string, object>;
                if (asset == null) continue;
                string name = GetString(asset, "name");
                if (string.Equals(name, "SHA256SUMS.release.txt", StringComparison.OrdinalIgnoreCase))
                {
                    string checksumUrl = GetString(asset, "browser_download_url");
                    if (!string.IsNullOrEmpty(checksumUrl) && !string.IsNullOrEmpty(result.DownloadName))
                    {
                        string checksums = ReadText(checksumUrl);
                        result.ExpectedSha256 = ParseChecksum(checksums, result.DownloadName);
                    }
                    break;
                }
            }
            return result;
        }

        internal static async Task<string> DownloadAndStageAsync(AppRelease release)
        {
            if (release == null || !release.IsNewerThanCurrent || string.IsNullOrEmpty(release.DownloadUrl))
                throw new InvalidOperationException("The official release does not contain a newer executable asset.");
            if (string.IsNullOrEmpty(release.ExpectedSha256))
                throw new InvalidOperationException("The release is missing its published SHA-256 checksum.");
            string staged = Path.Combine(Path.GetTempPath(), "UmiAchievementClaimer-update-" + Guid.NewGuid().ToString("N") + ".exe");
            await Task.Run(() => DownloadFile(release.DownloadUrl, staged));
            string actual = Sha256(staged);
            if (!string.Equals(actual, release.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(staged); } catch { }
                throw new InvalidDataException("The downloaded release failed its SHA-256 check.");
            }
            return staged;
        }

        internal static void InstallAfterExit(string stagedPath)
        {
            if (string.IsNullOrEmpty(stagedPath) || !File.Exists(stagedPath))
                throw new FileNotFoundException("The staged update is missing.", stagedPath);
            string target = ApplicationExecutablePath();
            string script = Path.Combine(Path.GetTempPath(), "UmiAchievementClaimer-update-" + Process.GetCurrentProcess().Id + ".cmd");
            string body = "@echo off\r\n" +
                "timeout /t 2 /nobreak >nul\r\n" +
                "copy /y " + Quote(stagedPath) + " " + Quote(target) + " >nul\r\n" +
                "start \"\" " + Quote(target) + "\r\n" +
                "del /q " + Quote(stagedPath) + " >nul 2>nul\r\n" +
                "del /q %~f0 >nul 2>nul\r\n";
            File.WriteAllText(script, body, Encoding.ASCII);
            Process.Start(new ProcessStartInfo
            {
                FileName = script,
                WorkingDirectory = Path.GetDirectoryName(target),
                UseShellExecute = true,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        internal static void OpenReleasePage(string url)
        {
            Process.Start(new ProcessStartInfo { FileName = url ?? ReleasePageUrl, UseShellExecute = true });
        }

        private static string ApplicationExecutablePath()
        {
            return Application.ExecutablePath;
        }

        private static Dictionary<string, object> ReadJson(string url)
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = ProductUserAgent;
                request.Accept = "application/vnd.github+json";
                request.Timeout = 10000;
                using (WebResponse response = request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
            }
            catch (WebException)
            {
                // Some older .NET Framework builds cannot negotiate GitHub's TLS
                // chain even though the Windows curl client can. Keep the updater
                // usable without weakening certificate validation.
                return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(ReadWithCurl(url));
            }
        }

        private static string ReadText(string url)
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = ProductUserAgent;
                request.Timeout = 10000;
                using (WebResponse response = request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return reader.ReadToEnd();
            }
            catch (WebException) { return ReadWithCurl(url); }
        }

        private static void DownloadFile(string url, string path)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = ProductUserAgent;
            request.Timeout = 30000;
            string temporary = path + ".download";
            try
            {
                try
                {
                    using (WebResponse response = request.GetResponse())
                    using (Stream source = response.GetResponseStream())
                    using (FileStream destination = File.Create(temporary))
                        source.CopyTo(destination);
                }
                catch (WebException) { DownloadWithCurl(url, temporary); }
                if (File.Exists(path)) File.Delete(path);
                File.Move(temporary, path);
            }
            finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch { } }
        }

        private static string ReadWithCurl(string url)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = "curl.exe",
                Arguments = "-fsSL --max-time 20 -A " + Quote(ProductUserAgent) + " " + Quote(url),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (Process process = Process.Start(startInfo))
            {
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(25000) || process.ExitCode != 0)
                    throw new InvalidOperationException("GitHub request failed through Windows curl. " + error.Trim());
                return output;
            }
        }

        private static void DownloadWithCurl(string url, string path)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = "curl.exe",
                Arguments = "-fL --retry 2 --max-time 60 -A " + Quote(ProductUserAgent) + " -o " + Quote(path) + " " + Quote(url),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (Process process = Process.Start(startInfo))
            {
                string error = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(65000) || process.ExitCode != 0)
                    throw new InvalidOperationException("GitHub download failed through Windows curl. " + error.Trim());
            }
        }

        private static string ParseChecksum(string contents, string assetName)
        {
            foreach (string line in (contents ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && string.Equals(Path.GetFileName(parts[1].TrimStart('*')), assetName, StringComparison.OrdinalIgnoreCase)
                    && System.Text.RegularExpressions.Regex.IsMatch(parts[0], @"\A[0-9a-fA-F]{64}\z"))
                    return parts[0];
            }
            return null;
        }

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder result = new StringBuilder(hash.Length * 2);
                foreach (byte value in hash) result.Append(value.ToString("x2"));
                return result.ToString();
            }
        }

        private static string GetString(Dictionary<string, object> values, string key)
        {
            object value;
            return values != null && values.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : null;
        }

        private static string Quote(string value) { return "\"" + value.Replace("\"", "\"\"") + "\""; }
    }
}
