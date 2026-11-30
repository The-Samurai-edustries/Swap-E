// E-Dustries Ship-E shared code: "Report a problem" + opt-in "new version available".
// Canonical copy: E-Dustries Ship-E\lib\EDustriesShip.cs. Products keep their own copy in src\ (so their public repo
// builds on its own); `ship-e.py` checks the copy is up to date. Keep this file C# 7.3 + .NET Framework 4.8 friendly
// (Install-E-r builds with plain csc), and .NET 10 (Swap-E).
//
// Privacy rules this file keeps:
//  - Report: nothing is sent. It only opens a GitHub "new issue" page in the browser, pre-filled; the person reads it
//    and presses Submit themselves. User-folder path, Windows user name and PC name are blanked out first.
//  - Update check: only when the person said yes. One plain GET to api.github.com/repos/<owner>/<repo>/releases/latest,
//    no query string, no IDs, no cookies, nothing about the PC. Never downloads anything: "Download" opens the
//    release page in the browser.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace EDustries
{
    public sealed class LatestRelease
    {
        public string Tag;       // "v1.0.1"
        public string Version;   // "1.0.1"
        public string Url;       // release page
    }

    public static class Ship
    {
        public const string ShipVersion = "1";

        // ---------- version ----------

        /// "1.0.1+abc123" / "v1.0.1" / "1.0.1.0" -> "1.0.1"
        public static string CleanVersion(string v)
        {
            if (string.IsNullOrEmpty(v)) return "0.0.0";
            v = v.Trim();
            int plus = v.IndexOf('+'); if (plus >= 0) v = v.Substring(0, plus);
            if (v.StartsWith("v") || v.StartsWith("V")) v = v.Substring(1);
            var parts = v.Split('.');
            if (parts.Length == 4 && parts[3] == "0") v = parts[0] + "." + parts[1] + "." + parts[2];
            return v;
        }

        /// The running exe's version (from -p:Version at build time), cleaned.
        public static string AppVersion()
        {
            var a = System.Reflection.Assembly.GetEntryAssembly();
            if (a == null) return "0.0.0";
            var info = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                a, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            return CleanVersion(info != null ? info.InformationalVersion : a.GetName().Version.ToString());
        }

        /// true when `latest` is a higher version than `current` (numeric, missing parts = 0; "-beta" ignored).
        public static bool IsNewer(string latest, string current)
        {
            int[] a = Nums(CleanVersion(latest)), b = Nums(CleanVersion(current));
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        static int[] Nums(string v)
        {
            int dash = v.IndexOf('-'); if (dash >= 0) v = v.Substring(0, dash);
            var p = v.Split('.'); var n = new int[p.Length];
            for (int i = 0; i < p.Length; i++) { int k; int.TryParse(p[i], out k); n[i] = k; }
            return n;
        }

        // ---------- privacy ----------

        /// Blank out the user-folder path, Windows user name and PC name. Run on anything that goes in a report.
        public static string Scrub(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) text = ReplaceNoCase(text, home, "%USERPROFILE%");
            string shortHome = ShortPath(home);
            if (!string.IsNullOrEmpty(shortHome) && shortHome != home) text = ReplaceNoCase(text, shortHome, "%USERPROFILE%");
            if (Environment.UserName.Length >= 3) text = ReplaceNoCase(text, Environment.UserName, "<user>");
            if (Environment.MachineName.Length >= 3) text = ReplaceNoCase(text, Environment.MachineName, "<pc>");
            // e-mail addresses, just in case one ends up in a log line
            text = Regex.Replace(text, @"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", "<email>");
            return text;
        }

        static string ReplaceNoCase(string s, string find, string with)
        {
            return Regex.Replace(s, Regex.Escape(find), with.Replace("$", "$$"), RegexOptions.IgnoreCase);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetShortPathName(string longPath, StringBuilder shortPath, int size);

        static string ShortPath(string p)
        {
            try { var sb = new StringBuilder(300); return GetShortPathName(p, sb, sb.Capacity) > 0 ? sb.ToString() : null; }
            catch { return null; }
        }

        // ---------- report a problem ----------

        /// Run Install-E-r (next to the product, or one folder up from app\) in --scan mode and return its result lines,
        /// scrubbed. Empty when there's no Install-E-r. Takes a few seconds; call it off the UI thread.
        public static string InstallErScan(string productRoot)
        {
            try
            {
                string exe = Path.Combine(productRoot, "Install-E-r.exe");
                if (!File.Exists(exe)) return "";
                string tmp = Path.Combine(Path.GetTempPath(), "e-dustries-scan-" + Guid.NewGuid().ToString("N") + ".txt");
                var psi = new ProcessStartInfo(exe, "--scan \"" + tmp + "\"") { WorkingDirectory = productRoot, UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi))
                {
                    if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } return "(Install-E-r took too long)"; }
                }
                string s = File.Exists(tmp) ? File.ReadAllText(tmp) : "";
                try { File.Delete(tmp); } catch { }
                return Scrub(s.Trim());
            }
            catch (Exception e) { return "(couldn't run Install-E-r: " + e.GetType().Name + ")"; }
        }

        /// GitHub "new issue" link for the repo's bug.yml form, with fields filled in. Nothing is sent by this.
        /// Field ids match Ship-E's templates\github\ISSUE_TEMPLATE\bug.yml.
        public static string ReportUrl(string repo, string product, string version, string checker, string details)
        {
            string windows = Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " 64-bit" : " 32-bit");
            checker = Scrub(checker ?? "");
            details = Scrub(details ?? "");
            if (checker.Length > 1800) checker = checker.Substring(0, 1800) + "\n...(cut short)";
            if (details.Length > 1800) details = details.Substring(details.Length - 1800);
            var sb = new StringBuilder("https://github.com/" + repo + "/issues/new?template=bug.yml");
            Add(sb, "title", "[" + product + " " + version + "] ");
            Add(sb, "version", product + " " + version);
            Add(sb, "windows", windows);
            if (checker.Length > 0) Add(sb, "checker", checker);
            if (details.Length > 0) Add(sb, "log", details);
            return sb.ToString();
        }

        static void Add(StringBuilder sb, string key, string value)
        {
            sb.Append('&').Append(key).Append('=').Append(Uri.EscapeDataString(value));
        }

        /// Open a link in the default browser.
        public static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        // ---------- update check (opt-in) ----------

        /// Ask GitHub for the newest release. Returns null when there's nothing newer, no network, or anything goes
        /// wrong (an update check must never bother anyone). One plain GET, 5-second timeout.
        public static LatestRelease CheckLatest(string repo, string currentVersion)
        {
            try
            {
                string url = "https://api.github.com/repos/" + repo + "/releases/latest";
                string json = Get(url);
                if (json == null) return null;
                var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                var page = Regex.Match(json, "\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/tag/[^\"]+)\"");
                if (!tag.Success) return null;
                var r = new LatestRelease
                {
                    Tag = tag.Groups[1].Value,
                    Version = CleanVersion(tag.Groups[1].Value),
                    Url = page.Success ? page.Groups[1].Value : "https://github.com/" + repo + "/releases/latest",
                };
                return IsNewer(r.Version, currentVersion) ? r : null;
            }
            catch { return null; }
        }

        public static Task<LatestRelease> CheckLatestAsync(string repo, string currentVersion)
        {
            return Task.Run(() => CheckLatest(repo, currentVersion));
        }

#if NETCOREAPP
        static readonly System.Net.Http.HttpClient http = MakeClient();
        static System.Net.Http.HttpClient MakeClient()
        {
            var h = new System.Net.Http.HttpClientHandler { UseCookies = false, AllowAutoRedirect = true };
            var c = new System.Net.Http.HttpClient(h) { Timeout = TimeSpan.FromSeconds(5) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("E-Dustries-update-check/" + ShipVersion);   // GitHub requires one; no version or PC info
            c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return c;
        }
        static string Get(string url)
        {
            using (var resp = http.GetAsync(url).GetAwaiter().GetResult())
                return resp.IsSuccessStatusCode ? resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() : null;
        }
#else
        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 5000; req.ReadWriteTimeout = 5000;
            req.UserAgent = "E-Dustries-update-check/" + ShipVersion;
            req.Accept = "application/vnd.github+json";
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return r.ReadToEnd();
            }
            catch (WebException) { return null; }
        }
#endif
    }
}
