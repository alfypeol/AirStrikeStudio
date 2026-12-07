using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AirstrikeStudio
{
    /// <summary>
    /// Describes a GitHub Release discovered by <see cref="AppUpdater"/>.
    /// </summary>
    public sealed class ReleaseInfo
    {
        public string TagName { get; set; } = "";
        public string Name { get; set; } = "";
        public string ReleaseNotes { get; set; } = "";
        public string HtmlUrl { get; set; } = "";
        public Version Version { get; set; }
        public string AssetName { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string ChecksumUrl { get; set; } = "";
        public string ExpectedSha256 { get; set; } = "";
        public long AssetSizeBytes { get; set; }
    }

    public sealed class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool UpdateAvailable { get; set; }
        public Version CurrentVersion { get; set; }
        public ReleaseInfo LatestRelease { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// Lightweight, zero-dependency GitHub Releases auto-updater for AirStrike Map Studio.
    /// Queries the GitHub Releases API, downloads the release zip with progress reporting,
    /// verifies the extracted payload, and applies the update safely after the app exits.
    /// </summary>
    public static class AppUpdater
    {
        public const string RepoOwner = "alfypeol";
        public const string RepoName = "AirStrikeStudio";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/" + RepoOwner + "/" + RepoName + "/releases";

        private static readonly HttpClient SharedHttp = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
                // Ignore if OS already enforces modern TLS.
            }

            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AirStrikeMapStudio/" + CurrentVersionString);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }

        public static Version CurrentVersion
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v ?? new Version(1, 0, 0, 0);
            }
        }

        public static string CurrentVersionString
        {
            get
            {
                var v = CurrentVersion;
                return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            }
        }

        /// <summary>
        /// Parses tags like "v1.4.0", "1.4.1", "v2.0-beta.1", or "v1.4.0.0" into a normalized 4-part <see cref="Version"/>.
        /// </summary>
        public static Version ParseVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1);

            int dash = s.IndexOfAny(new[] { '-', '+', ' ' });
            if (dash > 0) s = s.Substring(0, dash);

            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return null;

            int[] nums = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], out nums[i]) || nums[i] < 0)
                    return null;
            }
            return new Version(nums[0], nums[1], nums[2], nums[3]);
        }

        /// <summary>
        /// Returns true when <paramref name="candidate"/> is strictly newer than <paramref name="current"/>.
        /// Treats missing Build/Revision (-1) as 0.
        /// </summary>
        public static bool IsNewerVersion(Version current, Version candidate)
        {
            if (current == null || candidate == null) return false;
            var a = new Version(current.Major, current.Minor, Math.Max(0, current.Build), Math.Max(0, current.Revision));
            var b = new Version(candidate.Major, candidate.Minor, Math.Max(0, candidate.Build), Math.Max(0, candidate.Revision));
            return b > a;
        }

        /// <summary>
        /// Returns true only when <paramref name="url"/> uses HTTPS and points to a trusted GitHub release host.
        /// </summary>
        public static bool IsTrustedGitHubUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            string host = uri.Host ?? "";
            return host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Extracts a 64-character hex SHA-256 digest from a checksum file or release notes text.
        /// </summary>
        public static string ExtractSha256FromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var labeled = Regex.Match(text, @"(?i)\bsha-?256\s*[:=]\s*([0-9a-f]{64})\b");
            if (labeled.Success) return labeled.Groups[1].Value.ToLowerInvariant();
            var bare = Regex.Match(text.Trim(), @"^([0-9a-fA-F]{64})(?:\s|$)");
            return bare.Success ? bare.Groups[1].Value.ToLowerInvariant() : "";
        }

        /// <summary>
        /// Computes the lowercase hex SHA-256 hash of a local file.
        /// </summary>
        public static string ComputeFileSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>
        /// Parses the JSON payload returned by GitHub's <c>/releases/latest</c> endpoint.
        /// </summary>
        public static ReleaseInfo ParseReleaseJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            var root = serializer.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) return null;

            string tag = GetString(root, "tag_name");
            var version = ParseVersion(tag);
            if (version == null) return null;

            var info = new ReleaseInfo
            {
                TagName = tag,
                Name = GetString(root, "name"),
                ReleaseNotes = GetString(root, "body"),
                HtmlUrl = GetString(root, "html_url"),
                Version = version,
            };
            if (string.IsNullOrWhiteSpace(info.Name)) info.Name = tag;
            if (string.IsNullOrWhiteSpace(info.HtmlUrl)) info.HtmlUrl = ReleasesPageUrl;
            info.ExpectedSha256 = ExtractSha256FromText(info.ReleaseNotes);

            if (root.TryGetValue("assets", out object assetsObj) && assetsObj is object[] assets)
            {
                Dictionary<string, object> bestZip = null;
                var checksumUrls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in assets)
                {
                    if (!(item is Dictionary<string, object> asset)) continue;
                    string assetName = GetString(asset, "name");
                    string url = GetString(asset, "browser_download_url");
                    if (string.IsNullOrEmpty(assetName) || string.IsNullOrEmpty(url)) continue;
                    if (!IsTrustedGitHubUrl(url)) continue;

                    if (assetName.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)
                        || assetName.EndsWith(".sha256.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumUrls[assetName] = url;
                        continue;
                    }

                    if (!assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;

                    if (bestZip == null)
                    {
                        bestZip = asset;
                    }
                    else
                    {
                        string prevName = GetString(bestZip, "name");
                        bool prevIsX86 = prevName.IndexOf("x86", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool curIsX86 = assetName.IndexOf("x86", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (curIsX86 && !prevIsX86)
                            bestZip = asset;
                    }
                }

                if (bestZip != null)
                {
                    info.AssetName = GetString(bestZip, "name");
                    info.DownloadUrl = GetString(bestZip, "browser_download_url");
                    if (bestZip.TryGetValue("size", out object sizeObj) && sizeObj != null)
                    {
                        long.TryParse(sizeObj.ToString(), out long size);
                        info.AssetSizeBytes = size;
                    }
                    if (checksumUrls.TryGetValue(info.AssetName + ".sha256", out string exactShaUrl)
                        || checksumUrls.TryGetValue(info.AssetName + ".sha256.txt", out exactShaUrl))
                    {
                        info.ChecksumUrl = exactShaUrl;
                    }
                }
            }

            return info;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null)
                return val.ToString();
            return "";
        }

        /// <summary>
        /// Checks GitHub Releases asynchronously for a newer version.
        /// Never throws; errors are returned in <see cref="UpdateCheckResult.ErrorMessage"/>.
        /// </summary>
        public static async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
        {
            var current = CurrentVersion;
            try
            {
                using (var resp = await SharedHttp.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false))
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        return new UpdateCheckResult
                        {
                            Success = true,
                            UpdateAvailable = false,
                            CurrentVersion = current,
                        };
                    }

                    if (!resp.IsSuccessStatusCode)
                    {
                        return new UpdateCheckResult
                        {
                            Success = false,
                            CurrentVersion = current,
                            ErrorMessage = $"GitHub returned HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}).",
                        };
                    }

                    string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var release = ParseReleaseJson(json);
                    if (release == null)
                    {
                        return new UpdateCheckResult
                        {
                            Success = false,
                            CurrentVersion = current,
                            ErrorMessage = "Could not parse the latest release metadata from GitHub.",
                        };
                    }

                    return new UpdateCheckResult
                    {
                        Success = true,
                        UpdateAvailable = IsNewerVersion(current, release.Version),
                        CurrentVersion = current,
                        LatestRelease = release,
                    };
                }
            }
            catch (OperationCanceledException)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = current,
                    ErrorMessage = "Update check was cancelled.",
                };
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = current,
                    ErrorMessage = ex.Message,
                };
            }
        }

        /// <summary>
        /// Downloads the release zip, extracts and verifies it into a temp staging directory,
        /// and returns the path to the extracted payload directory containing <c>AirstrikeMapStudio.exe</c>.
        /// </summary>
        public static async Task<(string StagingRoot, string PayloadDir)> DownloadAndExtractAsync(
            ReleaseInfo release,
            IProgress<(long BytesRead, long TotalBytes)> progress,
            CancellationToken ct)
        {
            if (release == null || string.IsNullOrWhiteSpace(release.DownloadUrl))
                throw new InvalidOperationException("This release does not contain a downloadable .zip package.");
            if (!IsTrustedGitHubUrl(release.DownloadUrl))
                throw new InvalidOperationException("Blocked untrusted download URL (must be HTTPS on github.com or *.githubusercontent.com).");

            string safeTag = SanitizeFileName(string.IsNullOrWhiteSpace(release.TagName) ? "latest" : release.TagName);
            string stagingRoot = Path.Combine(Path.GetTempPath(), "AirStrikeMapStudio_Update_" + safeTag + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            string zipPath = Path.Combine(stagingRoot, "update.zip");
            string extractDir = Path.Combine(stagingRoot, "extracted");

            Directory.CreateDirectory(stagingRoot);

            string expectedSha = release.ExpectedSha256 ?? "";

            using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
            {
                dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("AirStrikeMapStudio/" + CurrentVersionString);

                if (string.IsNullOrEmpty(expectedSha) && !string.IsNullOrWhiteSpace(release.ChecksumUrl) && IsTrustedGitHubUrl(release.ChecksumUrl))
                {
                    try
                    {
                        string shaText = await dlClient.GetStringAsync(release.ChecksumUrl).ConfigureAwait(false);
                        expectedSha = ExtractSha256FromText(shaText);
                    }
                    catch (Exception ex)
                    {
                        AppLog.Warn(ex);
                    }
                }

                using (var resp = await dlClient.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? release.AssetSizeBytes;

                    using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var dst = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                    {
                        byte[] buffer = new byte[65536];
                        long readTotal = 0;
                        int read;
                        while ((read = await src.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                            readTotal += read;
                            progress?.Report((readTotal, total));
                        }
                    }
                }
            }

            ct.ThrowIfCancellationRequested();

            if (string.IsNullOrEmpty(expectedSha))
                throw new InvalidDataException($"Refusing to install {release.AssetName}: release is missing a SHA-256 checksum (.sha256 asset or SHA256 release note).");

            string actualSha = await Task.Run(() => ComputeFileSha256(zipPath), ct).ConfigureAwait(false);
            if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SHA-256 verification failed for {release.AssetName}. Expected {expectedSha}, got {actualSha}.");

            await Task.Run(() =>
            {
                ZipFile.ExtractToDirectory(zipPath, extractDir);
            }, ct).ConfigureAwait(false);

            string payloadDir = ResolvePayloadDirectory(extractDir);
            if (payloadDir == null)
                throw new InvalidDataException("Downloaded update archive does not contain AirstrikeMapStudio.exe.");

            return (stagingRoot, payloadDir);
        }

        /// <summary>
        /// Finds the directory containing <c>AirstrikeMapStudio.exe</c> inside an extracted archive
        /// (handles both flat zips and single-top-folder zips).
        /// </summary>
        public static string ResolvePayloadDirectory(string extractDir)
        {
            if (string.IsNullOrWhiteSpace(extractDir) || !Directory.Exists(extractDir))
                return null;

            if (File.Exists(Path.Combine(extractDir, "AirstrikeMapStudio.exe")))
                return extractDir;

            var subDirs = Directory.GetDirectories(extractDir);
            if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], "AirstrikeMapStudio.exe")))
                return subDirs[0];

            return null;
        }

        /// <summary>
        /// Generates the Windows batch script that waits for the current process to exit,
        /// copies the updated files over <paramref name="installDir"/> (preserving user preferences and recovery data),
        /// relaunches <c>AirstrikeMapStudio.exe</c>, and removes the temporary staging folder.
        /// </summary>
        public static string BuildUpdaterBatchScript(int currentPid, string payloadDir, string installDir, string stagingRoot, string exeName = "AirstrikeMapStudio.exe")
        {
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >NUL");
            sb.AppendLine("setlocal");
            sb.AppendLine($"set \"PID={currentPid}\"");
            sb.AppendLine($"set \"SRC={payloadDir.TrimEnd('\\')}\"");
            sb.AppendLine($"set \"DST={installDir.TrimEnd('\\')}\"");
            sb.AppendLine($"set \"STAGING={stagingRoot.TrimEnd('\\')}\"");
            sb.AppendLine($"set \"EXE={exeName}\"");
            sb.AppendLine("set \"LOG=%STAGING%\\update.log\"");
            sb.AppendLine("echo [%DATE% %TIME%] Starting update for PID %PID% > \"%LOG%\"");
            sb.AppendLine();
            sb.AppendLine("rem Wait up to 30 seconds for AirStrike Map Studio to exit cleanly");
            sb.AppendLine("set /a COUNT=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | find /I \"%PID%\" >NUL");
            sb.AppendLine("if \"%ERRORLEVEL%\"==\"0\" (");
            sb.AppendLine("    set /a COUNT+=1");
            sb.AppendLine("    if %COUNT% GEQ 60 (");
            sb.AppendLine("        echo [%DATE% %TIME%] ERROR: Process %PID% did not exit within timeout. >> \"%LOG%\"");
            sb.AppendLine("        goto :fail");
            sb.AppendLine("    )");
            sb.AppendLine("    ping 127.0.0.1 -n 2 >NUL");
            sb.AppendLine("    goto :waitloop");
            sb.AppendLine(")");
            sb.AppendLine();
            sb.AppendLine("rem Back up existing executable for rollback safety");
            sb.AppendLine("if exist \"%DST%\\%EXE%\" copy /Y \"%DST%\\%EXE%\" \"%DST%\\%EXE%.prev\" >> \"%LOG%\" 2>&1");
            sb.AppendLine();
            sb.AppendLine("rem Copy updated files over install folder (preserving user preferences and recovery)");
            sb.AppendLine("xcopy \"%SRC%\\*\" \"%DST%\\\" /E /Y /I /Q >> \"%LOG%\" 2>&1");
            sb.AppendLine("if errorlevel 1 (");
            sb.AppendLine("    echo [%DATE% %TIME%] ERROR: xcopy failed with code %ERRORLEVEL%. Rolling back executable. >> \"%LOG%\"");
            sb.AppendLine("    if exist \"%DST%\\%EXE%.prev\" copy /Y \"%DST%\\%EXE%.prev\" \"%DST%\\%EXE%\" >> \"%LOG%\" 2>&1");
            sb.AppendLine("    goto :fail");
            sb.AppendLine(")");
            sb.AppendLine();
            sb.AppendLine("if exist \"%DST%\\%EXE%.prev\" del /F /Q \"%DST%\\%EXE%.prev\" >NUL 2>&1");
            sb.AppendLine("echo [%DATE% %TIME%] Update applied successfully. Relaunching %EXE%. >> \"%LOG%\"");
            sb.AppendLine("start \"\" /D \"%DST%\" \"%DST%\\%EXE%\"");
            sb.AppendLine();
            sb.AppendLine("rem Clean up temporary staging folder on success");
            sb.AppendLine("ping 127.0.0.1 -n 3 >NUL");
            sb.AppendLine("rmdir /S /Q \"%STAGING%\" >NUL 2>&1");
            sb.AppendLine("endlocal");
            sb.AppendLine("exit /b 0");
            sb.AppendLine();
            sb.AppendLine(":fail");
            sb.AppendLine("copy /Y \"%LOG%\" \"%DST%\\last_update_error.log\" >NUL 2>&1");
            sb.AppendLine("start \"\" /D \"%DST%\" \"%DST%\\%EXE%\"");
            sb.AppendLine("endlocal");
            sb.AppendLine("exit /b 1");
            return sb.ToString();
        }

        /// <summary>
        /// Writes and launches the background updater script. The caller should exit the application immediately afterward.
        /// </summary>
        public static void LaunchUpdaterAndPrepareExit(string stagingRoot, string payloadDir)
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            string installDir = Path.GetDirectoryName(exePath);
            string exeName = Path.GetFileName(exePath);
            int pid = Process.GetCurrentProcess().Id;

            string scriptPath = Path.Combine(stagingRoot, "apply_update.cmd");
            string scriptText = BuildUpdaterBatchScript(pid, payloadDir, installDir, stagingRoot, exeName);
            File.WriteAllText(scriptPath, scriptText, new UTF8Encoding(false));

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/C \"\"{scriptPath}\"\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            Process.Start(psi);
        }

        private static string SanitizeFileName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                value = value.Replace(c, '_');
            return value;
        }
    }
}
