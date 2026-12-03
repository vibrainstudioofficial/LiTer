// LiTer Windows — Full Portable Ollama Engine & Local Model Manager
// Keeps ollama.exe + GPU runtime libs + OLLAMA_MODELS inside <DataDir>\ollama\ so everything moves with LiTer.
// License: GNU GPLv3.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LiTerWindows
{
    internal sealed class OllamaSettings
    {
        public bool AutoSyncWithLiTer = true;
        public bool ExposeNetwork = true;
    }

    internal sealed class OllamaModelInfo
    {
        public string Name;
        public string SizeText;
        public bool IsLoaded;
    }

    internal sealed class OllamaCatalogItem
    {
        public string Name;
        public string Description;
        public string ParamsText;
        public string Capabilities;
        public string DownloadsText;
        public string UpdatedText;
        public bool IsCloud;
    }

    internal sealed class OllamaTagItem
    {
        public string FullName;
        public string SizeText;
        public long SizeBytes;
        public string ContextText;
        public bool IsCloud;
        public bool IsInstalled;
    }

    internal sealed class OllamaStatus
    {
        public bool Installed;
        public bool Running;
        public string Version = "";
        public string ModelsSizeText = "0 MB";
        public int ModelCount;
        public int LoadedCount;
        public string EndpointUrl = "http://localhost:11434";
        public string ContainerUrl = "http://host.docker.internal:11434";
    }

    internal static class OllamaEngine
    {
        private const string FallbackZipUrl =
            "https://github.com/ollama/ollama/releases/latest/download/ollama-windows-amd64.zip";

        public static OllamaSettings LoadSettings()
        {
            var cfg = new OllamaSettings();
            try
            {
                if (!File.Exists(Program.SettingsIniPath)) return cfg;
                foreach (string raw in File.ReadAllLines(Program.SettingsIniPath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k.Equals("OllamaAutoSync", StringComparison.OrdinalIgnoreCase))
                        cfg.AutoSyncWithLiTer = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k.Equals("OllamaExpose", StringComparison.OrdinalIgnoreCase))
                        cfg.ExposeNetwork = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }
            return cfg;
        }

        public static void SaveSettings(OllamaSettings cfg)
        {
            Directory.CreateDirectory(Program.DataDir);
            var sb = new StringBuilder();
            sb.AppendLine("# LiTer Portable Configuration");
            sb.AppendLine("OllamaAutoSync=" + (cfg.AutoSyncWithLiTer ? "1" : "0"));
            sb.AppendLine("OllamaExpose=" + (cfg.ExposeNetwork ? "1" : "0"));
            File.WriteAllText(Program.SettingsIniPath, sb.ToString(), new UTF8Encoding(false));
        }

        public static bool IsInstalled()
        {
            return File.Exists(Program.OllamaExe);
        }

        public static void EnsurePortableLayout()
        {
            Directory.CreateDirectory(Program.OllamaDir);
            Directory.CreateDirectory(Program.OllamaModelsDir);
            if (IsInstalled())
            {
                string cmdPath = Path.Combine(Program.OllamaDir, "ollama-cli.cmd");
                string cmdText =
                    "@echo off\r\n" +
                    "set \"OLLAMA_MODELS=%~dp0models\"\r\n" +
                    "set \"OLLAMA_HOST=127.0.0.1:11434\"\r\n" +
                    "\"%~dp0ollama.exe\" %*\r\n";
                if (!File.Exists(cmdPath))
                    File.WriteAllText(cmdPath, cmdText, new UTF8Encoding(false));
            }
        }

        public static OllamaStatus GetStatus()
        {
            var st = new OllamaStatus();
            st.Installed = IsInstalled();
            if (!st.Installed) return st;

            string ver;
            if (TryGetApiVersion(out ver))
            {
                st.Running = true;
                st.Version = ver;
            }
            else
            {
                st.Running = IsManagedProcessAlive();
            }

            long modelBytes = GetDirectorySizeSafe(Program.OllamaModelsDir);
            st.ModelsSizeText = FormatSize(modelBytes);
            var models = ListModels(st.Running);
            st.ModelCount = models.Count;
            foreach (var m in models) if (m.IsLoaded) st.LoadedCount++;
            return st;
        }

        public static bool StartServer(Action<string> log, out string statusMessage)
        {
            if (!IsInstalled())
            {
                statusMessage = "Ollama Portable belum terpasang.";
                return false;
            }

            EnsurePortableLayout();
            string ver;
            if (TryGetApiVersion(out ver))
            {
                statusMessage = "Ollama sudah aktif (v" + (string.IsNullOrEmpty(ver) ? "?" : ver) + ") di port 11434.";
                return true;
            }

            var cfg = LoadSettings();
            var psi = new ProcessStartInfo
            {
                FileName = Program.OllamaExe,
                Arguments = "serve",
                WorkingDirectory = Program.OllamaDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.EnvironmentVariables["OLLAMA_MODELS"] = Program.OllamaModelsDir;
            psi.EnvironmentVariables["OLLAMA_HOST"] = cfg.ExposeNetwork ? "0.0.0.0:11434" : "127.0.0.1:11434";
            psi.EnvironmentVariables["OLLAMA_ORIGINS"] = "*";

            Log(log, "Menyalakan Ollama Portable (" + psi.EnvironmentVariables["OLLAMA_HOST"] + ", models: " + Program.OllamaModelsDir + ")...");
            var proc = Process.Start(psi);
            if (proc == null)
            {
                statusMessage = "Gagal menjalankan ollama.exe.";
                return false;
            }

            try
            {
                File.WriteAllText(Program.OllamaPidFile, proc.Id.ToString(), Encoding.ASCII);
            }
            catch { }

            string logFile = Path.Combine(Program.OllamaDir, "ollama-server.log");
            ThreadPool.QueueUserWorkItem(_ => DrainToLogFile(proc.StandardOutput, logFile));
            ThreadPool.QueueUserWorkItem(_ => DrainToLogFile(proc.StandardError, logFile));

            for (int i = 0; i < 30; i++)
            {
                if (proc.HasExited)
                {
                    statusMessage = "Ollama berhenti tak terduga (kode " + proc.ExitCode + "). Cek " + logFile;
                    return false;
                }
                if (TryGetApiVersion(out ver))
                {
                    statusMessage = "Ollama Portable v" + ver + " aktif & siap di http://localhost:11434 (Container: http://host.docker.internal:11434)";
                    Log(log, statusMessage);
                    return true;
                }
                Thread.Sleep(350);
            }

            statusMessage = "Ollama berjalan (PID " + proc.Id + "), menunggu API :11434 siap...";
            Log(log, statusMessage);
            return true;
        }

        public static void StopServer(Action<string> log)
        {
            bool stoppedAny = false;
            try
            {
                if (File.Exists(Program.OllamaPidFile))
                {
                    int pid;
                    if (int.TryParse(File.ReadAllText(Program.OllamaPidFile).Trim(), out pid) && pid > 0)
                    {
                        KillProcessTree(pid);
                        stoppedAny = true;
                    }
                    try { File.Delete(Program.OllamaPidFile); } catch { }
                }
            }
            catch { }

            // Also terminate any runner / ollama.exe originating from this portable OllamaDir
            try
            {
                string targetDir = Path.GetFullPath(Program.OllamaDir).TrimEnd('\\') + "\\";
                foreach (var p in Process.GetProcessesByName("ollama"))
                {
                    try
                    {
                        string path = p.MainModule != null ? p.MainModule.FileName : "";
                        if (!string.IsNullOrEmpty(path) && path.StartsWith(targetDir, StringComparison.OrdinalIgnoreCase))
                        {
                            KillProcessTree(p.Id);
                            stoppedAny = true;
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }

            if (stoppedAny)
                Log(log, "Ollama Portable dihentikan bersih (RAM & VRAM dibebaskan ke 0 MB).");
        }

        public static List<OllamaModelInfo> ListModels(bool serverRunning)
        {
            var list = new List<OllamaModelInfo>();
            var loadedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (serverRunning)
            {
                try
                {
                    string psJson = HttpGetString("http://127.0.0.1:11434/api/ps", 1200);
                    if (!string.IsNullOrEmpty(psJson))
                    {
                        foreach (Match m in Regex.Matches(psJson, @"""name""\s*:\s*""([^""]+)"""))
                            loadedSet.Add(m.Groups[1].Value.Trim());
                    }

                    string tagsJson = HttpGetString("http://127.0.0.1:11434/api/tags", 1500);
                    if (!string.IsNullOrEmpty(tagsJson))
                    {
                        foreach (Match m in Regex.Matches(tagsJson, @"\{[^{}]*""name""\s*:\s*""([^""]+)""[^{}]*""size""\s*:\s*(\d+)"))
                        {
                            string name = m.Groups[1].Value.Trim();
                            long sz = 0;
                            long.TryParse(m.Groups[2].Value, out sz);
                            list.Add(new OllamaModelInfo
                            {
                                Name = name,
                                SizeText = FormatSize(sz),
                                IsLoaded = loadedSet.Contains(name)
                            });
                        }
                        return list;
                    }
                }
                catch { }
            }

            // Offline fallback: read portable manifests folder directly (works when Ollama is Stopped / 0 MB)
            try
            {
                string libDir = Path.Combine(Program.OllamaModelsDir, "manifests", "registry.ollama.ai", "library");
                if (Directory.Exists(libDir))
                {
                    foreach (string modelDir in Directory.GetDirectories(libDir))
                    {
                        string modelName = Path.GetFileName(modelDir);
                        foreach (string tagFile in Directory.GetFiles(modelDir))
                        {
                            string tagName = Path.GetFileName(tagFile);
                            long totalBytes = EstimateManifestSize(tagFile);
                            list.Add(new OllamaModelInfo
                            {
                                Name = modelName + ":" + tagName,
                                SizeText = totalBytes > 0 ? FormatSize(totalBytes) : "—",
                                IsLoaded = false
                            });
                        }
                    }
                }
            }
            catch { }

            return list;
        }

        public static string ResolveLatestPortableZipUrl(out string assetName, out long expectedBytes)
        {
            assetName = "ollama-windows-amd64.zip";
            expectedBytes = 0;
            try
            {
                string json = HttpGetString("https://api.github.com/repos/ollama/ollama/releases/latest", 8000);
                if (!string.IsNullOrEmpty(json))
                {
                    Match m = Regex.Match(json,
                        @"""name""\s*:\s*""(ollama-windows-amd64\.zip)"".*?""size""\s*:\s*(\d+).*?""browser_download_url""\s*:\s*""([^""]+)""",
                        RegexOptions.Singleline);
                    if (m.Success)
                    {
                        assetName = m.Groups[1].Value;
                        long.TryParse(m.Groups[2].Value, out expectedBytes);
                        return m.Groups[3].Value;
                    }
                }
            }
            catch { }
            return FallbackZipUrl;
        }

        public static void DownloadAndInstallPortable(
            Action<int, string> progress,
            Action<string> log,
            CancellationToken cancel)
        {
            Directory.CreateDirectory(Program.CacheDir);
            Directory.CreateDirectory(Program.OllamaDir);

            string assetName;
            long apiSize;
            Log(log, "Mencari rilis Ollama Portable terbaru dari GitHub...");
            string url = ResolveLatestPortableZipUrl(out assetName, out apiSize);
            string zipPath = Path.Combine(Program.CacheDir, assetName);
            string partPath = zipPath + ".part";

            Log(log, "Mengunduh " + assetName + (apiSize > 0 ? " (" + FormatSize(apiSize) + ")" : "") + "...");
            DownloadFileStreaming(url, partPath, apiSize, progress, cancel);
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(partPath, zipPath);

            Log(log, "Mengekstrak paket Ollama Portable ke " + Program.OllamaDir + "...");
            if (progress != null) progress(95, "Mengekstrak ollama.exe & runtime GPU/CPU...");
            ExtractPortableZip(zipPath, Program.OllamaDir, log);

            try { File.Delete(zipPath); } catch { }
            if (!IsInstalled())
                throw new InvalidOperationException("Ekstrak selesai namun ollama.exe tidak ditemukan di " + Program.OllamaDir);

            EnsurePortableLayout();
            if (progress != null) progress(100, "Selesai! Ollama Portable siap digunakan.");
            Log(log, "Ollama Portable berhasil dipasang di " + Program.OllamaDir);
        }

        public static void InstallFromLocalZip(string zipPath, Action<int, string> progress, Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
                throw new FileNotFoundException("File ZIP tidak ditemukan.", zipPath);

            StopServer(log);
            Directory.CreateDirectory(Program.OllamaDir);
            if (progress != null) progress(35, "Mengekstrak " + Path.GetFileName(zipPath) + "...");
            Log(log, "Mengekstrak " + zipPath + " ke " + Program.OllamaDir + "...");
            ExtractPortableZip(zipPath, Program.OllamaDir, log);
            if (!IsInstalled())
                throw new InvalidOperationException("ollama.exe tidak ditemukan di dalam ZIP tersebut.");

            EnsurePortableLayout();
            if (progress != null) progress(100, "Ollama Portable siap digunakan.");
            Log(log, "Import Ollama Portable selesai.");
        }

        public static string FindSystemOllamaDir()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = {
                Path.Combine(local, "Programs", "Ollama"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ollama")
            };
            foreach (string c in candidates)
            {
                if (File.Exists(Path.Combine(c, "ollama.exe"))) return c;
            }
            return null;
        }

        public static void CopyFromSystemOllama(string sourceDir, Action<int, string> progress, Action<string> log)
        {
            if (string.IsNullOrEmpty(sourceDir) || !File.Exists(Path.Combine(sourceDir, "ollama.exe")))
                throw new DirectoryNotFoundException("Instalasi Ollama sistem tidak ditemukan.");

            StopServer(log);
            Directory.CreateDirectory(Program.OllamaDir);
            Log(log, "Menyalin runtime Ollama dari " + sourceDir + " ke folder portable " + Program.OllamaDir + "...");
            CopyDirectoryRecursive(sourceDir, Program.OllamaDir, progress);
            EnsurePortableLayout();
            if (progress != null) progress(100, "Ollama Portable siap digunakan.");
            Log(log, "Salin runtime Ollama selesai.");
        }

        public static int PullModel(string modelName, Action<string> log)
        {
            return PullModel(modelName, log, CancellationToken.None);
        }

        public static int PullModel(string modelName, Action<string> log, CancellationToken cancel)
        {
            string startMsg;
            if (!StartServer(log, out startMsg))
                throw new InvalidOperationException(startMsg);

            Log(log, "Menarik model '" + modelName + "' ke " + Program.OllamaModelsDir + " ...");
            return RunOllamaCli("pull " + modelName.Trim(), log, cancel);
        }

        public static int DeleteModel(string modelName, Action<string> log)
        {
            string startMsg;
            if (!StartServer(log, out startMsg))
                throw new InvalidOperationException(startMsg);

            Log(log, "Menghapus model '" + modelName + "'...");
            return RunOllamaCli("rm " + modelName.Trim(), log, CancellationToken.None);
        }

        public static void OpenChatTerminal(string modelName)
        {
            EnsurePortableLayout();
            string dummy;
            StartServer(null, out dummy);

            string arg = string.IsNullOrWhiteSpace(modelName)
                ? "list"
                : ("run " + modelName.Trim());
            string cmdArgs = "/k \"set OLLAMA_MODELS=" + Program.OllamaModelsDir +
                " && set OLLAMA_HOST=127.0.0.1:11434 && title LiTer Ollama Chat (" + modelName +
                ") && \"" + Program.OllamaExe + "\" " + arg + "\"";

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = cmdArgs,
                WorkingDirectory = Program.OllamaDir,
                UseShellExecute = true
            });
        }

        private static int RunOllamaCli(string args, Action<string> log, CancellationToken cancel)
        {
            var psi = new ProcessStartInfo
            {
                FileName = Program.OllamaExe,
                Arguments = args,
                WorkingDirectory = Program.OllamaDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.EnvironmentVariables["OLLAMA_MODELS"] = Program.OllamaModelsDir;
            psi.EnvironmentVariables["OLLAMA_HOST"] = "127.0.0.1:11434";

            using (var p = Process.Start(psi))
            {
                p.OutputDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, CleanAnsi(e.Data)); };
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, CleanAnsi(e.Data)); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                while (!p.WaitForExit(250))
                {
                    if (cancel.IsCancellationRequested)
                    {
                        KillProcessTree(p.Id);
                        throw new OperationCanceledException(cancel);
                    }
                }
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        private static void DownloadFileStreaming(
            string url,
            string destPath,
            long expectedBytes,
            Action<int, string> progress,
            CancellationToken cancel)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "LiTer-Windows/" + Program.AppVersion;
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;

            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var input = resp.GetResponseStream())
            using (var output = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920))
            {
                long total = resp.ContentLength > 0 ? resp.ContentLength : expectedBytes;
                byte[] buf = new byte[65536];
                long downloaded = 0;
                int lastTick = Environment.TickCount;
                int read;
                while ((read = input.Read(buf, 0, buf.Length)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    output.Write(buf, 0, read);
                    downloaded += read;

                    int now = Environment.TickCount;
                    if (now - lastTick >= 250)
                    {
                        lastTick = now;
                        int pct = total > 0 ? Math.Min(92, (int)((downloaded * 92L) / total)) : 30;
                        string msg = total > 0
                            ? string.Format("Mengunduh {0} / {1} ({2}%)", FormatSize(downloaded), FormatSize(total), (int)((downloaded * 100L) / total))
                            : string.Format("Mengunduh {0}...", FormatSize(downloaded));
                        if (progress != null) progress(pct, msg);
                    }
                }
            }
        }

        private static void ExtractPortableZip(string zipPath, string targetDir, Action<string> log)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                // Detect if zip wraps everything inside a single top directory (unless that folder is 'lib')
                string commonPrefix = null;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string norm = entry.FullName.Replace('\\', '/');
                    int slash = norm.IndexOf('/');
                    if (slash <= 0) { commonPrefix = null; break; }
                    string top = norm.Substring(0, slash + 1);
                    if (top.Equals("lib/", StringComparison.OrdinalIgnoreCase)) { commonPrefix = null; break; }
                    if (commonPrefix == null) commonPrefix = top;
                    else if (!commonPrefix.Equals(top, StringComparison.OrdinalIgnoreCase)) { commonPrefix = null; break; }
                }

                string fullTarget = Path.GetFullPath(targetDir).TrimEnd('\\') + "\\";
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string rel = entry.FullName.Replace('\\', '/');
                    if (commonPrefix != null && rel.StartsWith(commonPrefix, StringComparison.OrdinalIgnoreCase))
                        rel = rel.Substring(commonPrefix.Length);
                    if (string.IsNullOrEmpty(rel)) continue;

                    // Skip Windows desktop tray app if present so Ollama stays pure CLI/engine
                    if (rel.Equals("ollama app.exe", StringComparison.OrdinalIgnoreCase)) continue;

                    string outPath = Path.GetFullPath(Path.Combine(targetDir, rel.Replace('/', '\\')));
                    if (!outPath.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase)) continue;

                    if (rel.EndsWith("/"))
                    {
                        Directory.CreateDirectory(outPath);
                    }
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                        entry.ExtractToFile(outPath, true);
                    }
                }
            }
            Log(log, "Ekstrak selesai (folder lib/ & ollama.exe terpasang).");
        }

        private static void CopyDirectoryRecursive(string srcDir, string dstDir, Action<int, string> progress)
        {
            Directory.CreateDirectory(dstDir);
            string[] files = Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories);
            string baseSrc = Path.GetFullPath(srcDir).TrimEnd('\\') + "\\";
            for (int i = 0; i < files.Length; i++)
            {
                string srcFile = files[i];
                string rel = Path.GetFullPath(srcFile).Substring(baseSrc.Length);
                if (rel.Equals("ollama app.exe", StringComparison.OrdinalIgnoreCase)) continue;
                string dstFile = Path.Combine(dstDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                File.Copy(srcFile, dstFile, true);
                if (progress != null && (i % 10 == 0 || i == files.Length - 1))
                {
                    int pct = Math.Min(98, (int)(((i + 1) * 95L) / Math.Max(1, files.Length)));
                    progress(pct, "Menyalin file " + (i + 1) + "/" + files.Length + "...");
                }
            }
        }

        private static bool TryGetApiVersion(out string version)
        {
            version = "";
            try
            {
                string json = HttpGetString("http://127.0.0.1:11434/api/version", 700);
                if (!string.IsNullOrEmpty(json))
                {
                    Match m = Regex.Match(json, @"""version""\s*:\s*""([^""]+)""");
                    if (m.Success) version = m.Groups[1].Value.Trim();
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsManagedProcessAlive()
        {
            try
            {
                if (!File.Exists(Program.OllamaPidFile)) return false;
                int pid;
                if (!int.TryParse(File.ReadAllText(Program.OllamaPidFile).Trim(), out pid) || pid <= 0) return false;
                using (var p = Process.GetProcessById(pid))
                    return !p.HasExited;
            }
            catch { return false; }
        }

        private static void KillProcessTree(int pid)
        {
            try
            {
                using (var killer = Process.Start(new ProcessStartInfo
                {
                    FileName = "taskkill.exe",
                    Arguments = "/F /T /PID " + pid,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }))
                {
                    if (killer != null) killer.WaitForExit(3000);
                }
            }
            catch { }
        }

        private static string HttpGetString(string url, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Proxy = null;
            req.UserAgent = "LiTer-Windows/" + Program.AppVersion;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static void DrainToLogFile(StreamReader reader, string logFile)
        {
            try
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    try { File.AppendAllText(logFile, line + Environment.NewLine, Encoding.UTF8); } catch { }
                }
            }
            catch { }
        }

        private static long EstimateManifestSize(string manifestPath)
        {
            long sum = 0;
            try
            {
                string text = File.ReadAllText(manifestPath);
                foreach (Match m in Regex.Matches(text, @"""size""\s*:\s*(\d+)"))
                {
                    long v;
                    if (long.TryParse(m.Groups[1].Value, out v)) sum += v;
                }
            }
            catch { }
            return sum;
        }

        private static long GetDirectorySizeSafe(string dir)
        {
            long total = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        private static string CleanAnsi(string s)
        {
            return Regex.Replace(s ?? "", @"\x1B\[[0-9;?]*[A-Za-z]", "").Trim();
        }

        private static void Log(Action<string> log, string msg)
        {
            if (log != null) log(msg);
        }

        public static HashSet<string> GetInstalledModelNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool running;
            string dummy;
            running = TryGetApiVersion(out dummy);
            foreach (var m in ListModels(running))
            {
                if (!string.IsNullOrEmpty(m.Name)) set.Add(m.Name);
            }
            return set;
        }

        public static List<OllamaCatalogItem> FetchCatalog(string query, string filterKey, bool localOnly, out string sourceInfo)
        {
            string q = (query ?? "").Trim();
            string fk = (filterKey ?? "popular").Trim().ToLowerInvariant();
            string url = "https://ollama.com/search?o=popular";
            if (fk == "newest") url = "https://ollama.com/search?o=newest";
            else if (fk == "vision" || fk == "tools" || fk == "embedding" || fk == "thinking")
                url = "https://ollama.com/search?o=popular&c=" + Uri.EscapeDataString(fk);
            else if (fk == "coding")
                url = "https://ollama.com/search?o=popular&q=" + Uri.EscapeDataString(string.IsNullOrEmpty(q) ? "coder" : q);

            if (!string.IsNullOrEmpty(q) && fk != "coding")
                url += "&q=" + Uri.EscapeDataString(q);

            string cachePath = Path.Combine(Program.CacheDir, "ollama-catalog.tsv");
            var results = new List<OllamaCatalogItem>();

            try
            {
                string html = HttpGetString(url, 9000);
                results = ParseSearchCards(html);
                if (results.Count > 0 && string.IsNullOrEmpty(q) && fk == "popular")
                    SaveCatalogCache(cachePath, results);
                sourceInfo = "Live dari ollama.com (" + results.Count + " model)";
            }
            catch
            {
                results = LoadCatalogCache(cachePath);
                if (results.Count > 0)
                    sourceInfo = "Cache offline (" + results.Count + " model)";
                else
                {
                    results = GetBuiltInCatalog();
                    sourceInfo = "Katalog bawaan offline (" + results.Count + " model)";
                }
                if (!string.IsNullOrEmpty(q))
                {
                    var filtered = new List<OllamaCatalogItem>();
                    foreach (var item in results)
                    {
                        if (item.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            item.Description.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                            filtered.Add(item);
                    }
                    results = filtered;
                }
            }

            if (localOnly)
            {
                var locals = new List<OllamaCatalogItem>();
                foreach (var item in results)
                {
                    if (!item.IsCloud || !string.IsNullOrEmpty(item.ParamsText))
                        locals.Add(item);
                }
                if (locals.Count > 0) return locals;
            }
            return results;
        }

        public static List<OllamaTagItem> FetchModelTags(string modelName, HashSet<string> installedNames)
        {
            var list = new List<OllamaTagItem>();
            if (string.IsNullOrWhiteSpace(modelName)) return list;

            string slug = modelName.Trim();
            string url = "https://ollama.com/library/" + Uri.EscapeDataString(slug) + "/tags";
            string html = HttpGetString(url, 9000);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(html, @"<a\s+href=""/library/([^""]+)""\s+class=""md:hidden[^>]*>(.*?)</a>", RegexOptions.Singleline))
            {
                string fullTag = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                if (!fullTag.Contains(":") || !seen.Add(fullTag)) continue;

                string body = Regex.Replace(m.Groups[2].Value, @"<[^>]+>", " ");
                body = Regex.Replace(WebUtility.HtmlDecode(body), @"\s+", " ").Trim();

                string sizeText = "—";
                long sizeBytes = 0;
                bool isCloud = body.IndexOf("cloud", StringComparison.OrdinalIgnoreCase) >= 0 &&
                               !Regex.IsMatch(body, @"\b\d+(?:\.\d+)?\s*(?:GB|MB|KB)\b", RegexOptions.IgnoreCase);

                Match ms = Regex.Match(body, @"\b(\d+(?:\.\d+)?)\s*(GB|MB|KB)\b", RegexOptions.IgnoreCase);
                if (ms.Success)
                {
                    double val;
                    if (double.TryParse(ms.Groups[1].Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out val))
                    {
                        string unit = ms.Groups[2].Value.ToUpperInvariant();
                        sizeText = ms.Groups[1].Value + " " + unit;
                        if (unit == "GB") sizeBytes = (long)(val * 1024L * 1024L * 1024L);
                        else if (unit == "MB") sizeBytes = (long)(val * 1024L * 1024L);
                        else sizeBytes = (long)(val * 1024L);
                    }
                }
                else if (isCloud || fullTag.EndsWith(":cloud", StringComparison.OrdinalIgnoreCase))
                {
                    sizeText = "Cloud";
                    isCloud = true;
                }

                string ctxText = "";
                Match mc = Regex.Match(body, @"(\d+[KM]?\s*context\s*window)", RegexOptions.IgnoreCase);
                if (mc.Success) ctxText = mc.Groups[1].Value.Replace("context window", "ctx").Trim();

                list.Add(new OllamaTagItem
                {
                    FullName = fullTag,
                    SizeText = sizeText,
                    SizeBytes = sizeBytes,
                    ContextText = ctxText,
                    IsCloud = isCloud,
                    IsInstalled = installedNames != null && installedNames.Contains(fullTag)
                });
            }

            // Fallback generic :latest if HTML didn't expose md:hidden blocks
            if (list.Count == 0)
            {
                string defTag = slug + ":latest";
                list.Add(new OllamaTagItem
                {
                    FullName = defTag,
                    SizeText = "—",
                    SizeBytes = 0,
                    ContextText = "",
                    IsCloud = false,
                    IsInstalled = installedNames != null && installedNames.Contains(defTag)
                });
            }
            return list;
        }

        private static List<OllamaCatalogItem> ParseSearchCards(string html)
        {
            var items = new List<OllamaCatalogItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match m in Regex.Matches(html, @"<a\s+href=""/library/([^""/?]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline))
            {
                string slug = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                if (string.IsNullOrEmpty(slug) || slug.Contains(":") || !seen.Add(slug)) continue;

                string inner = m.Groups[2].Value;
                string desc = "";
                Match md = Regex.Match(inner, @"<p[^>]*>(.*?)</p>", RegexOptions.Singleline);
                if (md.Success)
                    desc = Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(md.Groups[1].Value, @"<[^>]+>", " ")), @"\s+", " ").Trim();

                var caps = new List<string>();
                var parms = new List<string>();
                bool hasCloud = false;

                foreach (Match mb in Regex.Matches(inner, @"<span[^>]*rounded-md[^>]*>([^<]+)</span>", RegexOptions.IgnoreCase))
                {
                    string tok = WebUtility.HtmlDecode(mb.Groups[1].Value).Trim();
                    if (string.IsNullOrEmpty(tok)) continue;
                    if (tok.Equals("cloud", StringComparison.OrdinalIgnoreCase))
                    {
                        hasCloud = true;
                        caps.Add("cloud");
                    }
                    else if (Regex.IsMatch(tok, @"^(?:[0-9.]+[bm]|e[0-9]+[bm])$", RegexOptions.IgnoreCase))
                    {
                        if (!parms.Contains(tok)) parms.Add(tok);
                    }
                    else
                    {
                        if (!caps.Contains(tok)) caps.Add(tok);
                    }
                }

                string downloads = "";
                Match mdl = Regex.Match(inner, @"title=""([\d,]+\s*downloads)""[^>]*>.*?<span[^>]*>([^<]+)</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                if (mdl.Success) downloads = mdl.Groups[2].Value.Trim() + " pulls";

                string updated = "";
                Match mup = Regex.Match(inner, @"title=""Updated[^""]*""[^>]*>([^<]+)</span>", RegexOptions.IgnoreCase);
                if (mup.Success) updated = mup.Groups[1].Value.Trim();

                items.Add(new OllamaCatalogItem
                {
                    Name = slug,
                    Description = desc,
                    ParamsText = string.Join(", ", parms.ToArray()),
                    Capabilities = string.Join(", ", caps.ToArray()),
                    DownloadsText = downloads,
                    UpdatedText = updated,
                    IsCloud = hasCloud && parms.Count == 0
                });
            }
            return items;
        }

        private static void SaveCatalogCache(string path, List<OllamaCatalogItem> items)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var sb = new StringBuilder();
                foreach (var it in items)
                {
                    sb.Append(SanitizeTsv(it.Name)).Append('\t')
                      .Append(SanitizeTsv(it.ParamsText)).Append('\t')
                      .Append(SanitizeTsv(it.Capabilities)).Append('\t')
                      .Append(SanitizeTsv(it.DownloadsText)).Append('\t')
                      .Append(SanitizeTsv(it.UpdatedText)).Append('\t')
                      .Append(it.IsCloud ? "1" : "0").Append('\t')
                      .AppendLine(SanitizeTsv(it.Description));
                }
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static List<OllamaCatalogItem> LoadCatalogCache(string path)
        {
            var list = new List<OllamaCatalogItem>();
            try
            {
                if (!File.Exists(path)) return list;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string[] p = raw.Split('\t');
                    if (p.Length < 7 || string.IsNullOrWhiteSpace(p[0])) continue;
                    list.Add(new OllamaCatalogItem
                    {
                        Name = p[0],
                        ParamsText = p[1],
                        Capabilities = p[2],
                        DownloadsText = p[3],
                        UpdatedText = p[4],
                        IsCloud = p[5] == "1",
                        Description = p[6]
                    });
                }
            }
            catch { }
            return list;
        }

        private static string SanitizeTsv(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static List<OllamaCatalogItem> GetBuiltInCatalog()
        {
            return new List<OllamaCatalogItem>
            {
                new OllamaCatalogItem { Name = "qwen2.5-coder", ParamsText = "0.5b, 1.5b, 3b, 7b, 14b", Capabilities = "coding", DownloadsText = "Popular", Description = "Model spesialis coding & pemrograman ringan hingga kuat dari Alibaba Qwen." },
                new OllamaCatalogItem { Name = "llama3.2", ParamsText = "1b, 3b", Capabilities = "tools", DownloadsText = "Popular", Description = "Model Meta Llama 3.2 ultra-ringan (1B & 3B) cepat untuk laptop." },
                new OllamaCatalogItem { Name = "qwen2.5", ParamsText = "0.5b, 1.5b, 3b, 7b, 14b", Capabilities = "tools", DownloadsText = "Popular", Description = "Model serba guna multibahasa (termasuk Bahasa Indonesia) yang efisien." },
                new OllamaCatalogItem { Name = "deepseek-r1", ParamsText = "1.5b, 7b, 8b, 14b", Capabilities = "thinking", DownloadsText = "Popular", Description = "Model reasoning & pemecahan masalah logika bertahap." },
                new OllamaCatalogItem { Name = "gemma2", ParamsText = "2b, 9b, 27b", Capabilities = "general", DownloadsText = "Popular", Description = "Model ringan Google Gemma 2 dengan kualitas teks & ringkasan bagus." },
                new OllamaCatalogItem { Name = "phi4", ParamsText = "14b", Capabilities = "reasoning", DownloadsText = "Popular", Description = "Model Microsoft Phi-4 ringkas dengan kemampuan logika tinggi." },
                new OllamaCatalogItem { Name = "nomic-embed-text", ParamsText = "137m", Capabilities = "embedding", DownloadsText = "Popular", Description = "Model embedding teks ringan untuk RAG & pencarian vektor (n8n / Open WebUI)." }
            };
        }

        public static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "0 MB";
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 1024.0) return string.Format("{0:F2} GB", mb / 1024.0);
            return string.Format("{0:F0} MB", mb);
        }
    }
}
